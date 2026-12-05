#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Raid.UI;

namespace Raid
{
    // CLI peer: -raid-process-peer "<shared empty review directory>" -raid-client -raid-local-port 29831
    public sealed class ProcessingReview : MonoBehaviour
    {
        [Serializable] sealed class Evidence
        {
            public string status = "running", phase, error;
            public int peerMode;
            public float baseCycleSeconds, baseCycleWallSeconds;
            public long baselineFish, stolenFish;
            public List<string> checks = new();
        }

        const ushort DefaultPort = 29831;
        ushort port = DefaultPort;
        const long FirstId = 810001;
        readonly Evidence report = new();
        string folder;
        bool host, latePeer;
        Action<string> workshopCapture;
        RaidWorld world;
        DiverMotor diver;
        UiRoot ui => UiRoot.Instance;
        string Result => Path.Combine(folder, host ? "host.json" : latePeer ? "late-peer.json" : "peer.json");

        public static void CheckNewFolder(string folder)
        {
            if (!Path.IsPathRooted(folder) || Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
                throw new ArgumentException("Choose a new, empty evidence directory for this review.");
        }

        public static void StartHost(string folder, int peerMode, Action<string> capture, ushort port = DefaultPort)
        {
            CheckNewFolder(folder);
            if (peerMode < 0 || peerMode > 2) throw new ArgumentOutOfRangeException(nameof(peerMode));
            Directory.CreateDirectory(folder);
#if UNITY_EDITOR
            RaidWorld.EditorReviewSavePath = Path.Combine(folder, "campaign.json");
#endif
            var review = new GameObject("PROCESS-01 host review").AddComponent<ProcessingReview>();
            review.folder = folder;
            review.host = true;
            review.port = port;
            review.report.peerMode = peerMode;
            review.workshopCapture = capture;
            review.Run();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartFromArguments()
        {
            var args = Environment.GetCommandLineArgs();
            string Argument(string key)
            {
                int at = Array.IndexOf(args,key);
                return at >= 0 && at + 1 < args.Length ? args[at+1] : null;
            }
            string hostFolder = Argument("-raid-process-host");
            if (hostFolder != null)
            {
                // Start the server only after validating the isolated path. RaidSession starts
                // the transport automatically with -raid-host, which would race this check.
                string output = Path.GetFullPath(hostFolder);
                if (args.Contains("-raid-host") || args.Contains("-raid-client") || args.Contains("-raid-new-campaign") ||
                    !string.Equals(Path.GetFullPath(Argument("-raid-save") ?? "."), Path.Combine(output,"campaign.json"),
                        StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Supply only -raid-process-host and its own -raid-save <folder>/campaign.json.");
                int mode = int.Parse(Argument("-raid-process-mode") ?? "2");
                ushort hostPort = ushort.Parse(Argument("-raid-local-port") ?? "29831");
                StartHost(output,mode,Nereid.Editor.ProcessorEvidence.StartCapture,hostPort);
                return;
            }
            bool late = args.Contains("-raid-process-late-peer");
            int index = Array.IndexOf(args, late ? "-raid-process-late-peer" : "-raid-process-peer");
            if (index < 0 || index + 1 >= args.Length || !args.Contains("-raid-client") || args.Contains("-raid-host")) return;
            var review = new GameObject("PROCESS-01 client review").AddComponent<ProcessingReview>();
            review.latePeer = late;
            review.folder = Path.GetFullPath(args[index + 1]);
            review.Run();
        }

        async void Run()
        {
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true;
            try
            {
                if (host)
                {
                    if (!Path.GetFullPath(RaidWorld.ActiveCampaignPath()).Equals(Path.Combine(folder, "campaign.json"), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("The selected campaign is not the isolated review save.");
                    var session = FindAnyObjectByType<RaidSession>();
                    await Until("LAN transport ready", () => session && session.CanStartConnection, 45);
                    session.localTransport.SetPort(port);
                    session.HostLocal();
                }
                await Until("Connected diver and campaign", () =>
                {
                    world = RaidWorld.Instance;
                    diver = ui?.Context?.Player;
                    return diver && diver.IsOwner && world && world.LocalProgress != null && world.View != null && world.TravelRemaining == 0;
                }, 180);
                if (host) await VerifyHost();
                else if (latePeer)
                {
                    await Until("Join with partial repair and two assigned lanes", () =>
                        world.View.WorkingProcessorLanes == 2 && Busy == 2, 35);
                    var a = world.ProcessorLane(0);
                    var b = world.ProcessorLane(1);
                    Check("Late join restores two distinct in-progress fish and their FIFO",
                        a.fishId != b.fishId && a.progress > 0 && b.progress > 0 &&
                        world.ProcessingQueueCount > 0 && !world.View.processingQueue.Contains(a.fishId) &&
                        !world.View.processingQueue.Contains(b.fishId));
                }
                else await VerifyPeer();
                report.status = "passed";
            }
            catch (Exception ex) { report.status = "failed"; report.error = ex.ToString(); Debug.LogException(ex); }
            Write();
            Debug.Log("[PROCESS-01] " + Result + " " + report.status);
            if (!Application.isEditor) Application.Quit(report.status == "passed" ? 0 : 1);
            Destroy(gameObject);
        }

        void Write()
        {
            // The other player polls this file while this process publishes its next phase.
            string temporary = Result + ".tmp";
            File.WriteAllText(temporary, JsonUtility.ToJson(report, true));
            if (File.Exists(Result)) File.Replace(temporary, Result, null);
            else File.Move(temporary, Result);
        }
        void Check(string name, bool pass)
        {
            if (!pass) throw new InvalidOperationException(name);
            report.checks.Add(name);
            Write();
        }

        async Awaitable Until(string phase, Func<bool> test, float timeout)
        {
            report.phase = phase;
            Write();
            double end = Time.realtimeSinceStartupAsDouble + timeout;
            while (!test())
            {
                if (Time.realtimeSinceStartupAsDouble >= end) throw new TimeoutException(phase);
                await Awaitable.NextFrameAsync();
            }
        }

        int Busy => Enumerable.Range(0, TeamProgress.ProcessorCount).Count(i => world.ProcessorLane(i).fishId > 0);
        bool ParallelPipes => world.FeedingRoute.active && Enumerable.Range(0, TeamProgress.ProcessorCount)
            .Any(i => world.ProcessorLane(i).stage == ProcessorStage.Transport);

        async Awaitable VerifyPeer()
        {
            await Until("Client observes both pipes and shared queue", () => ParallelPipes && world.ProcessingQueueCount >= 7, 180);
            long id = world.ProcessorLane(0).fishId;
            Check("Client sees independent processing and feeding IDs",
                id == FirstId && world.ActiveRouteId(0) > 0 && world.ActiveRouteId(0) != id);
            await Until("Client receives purchases and concurrent work", () => world.View.WorkingProcessorLanes == 4 &&
                world.View.ProcessingSeconds == 45 && Busy == 4, 240);
            Check("Four distinct replicated fish", Enumerable.Range(0, 4).Select(i => world.ProcessorLane(i).fishId).Distinct().Count() == 4);
        }

        async Awaitable Face(ShipConsoleKind kind)
        {
            var station = ShipConsole.Stations.First(s => s && s.kind == kind && s.gameObject.scene == diver.gameObject.scene);
            var screen = station.screenAnchor;
            diver.Teleport(screen.position - screen.forward * 1.65f - Vector3.up * .60f);
            await Until("Aim at " + kind, () =>
            {
                diver.LookAtConsole(screen.position);
                return ui.QaPointAtMonitor() && ui.Context.SelectedConsole == station && ShipConsole.CanUseKind(diver, kind);
            }, 15);
        }

        void Photo(string name) => UiQaProbe.CapturePeerCamera(Path.Combine(folder, name + ".png"), 1280);

        async Awaitable CaptureProcessingTree()
        {
            await Face(ShipConsoleKind.SkillTree);
            var station = ui.Context.SelectedConsole;
            var instrument = station.GetComponent<Nereid.NereidInstrument>();
            var tree = ui.skills;
            var corners = new Vector3[4];
            var eye = diver.GetComponentInChildren<Camera>();

            bool Visible(UiSkillNodeView node)
            {
                if (!node || !node.isActiveAndEnabled || node.icon.color.b <= node.icon.color.r) return false;
                ((RectTransform)node.transform).GetWorldCorners(corners);
                foreach (var corner in corners)
                {
                    if (!tree.graphViewport.rect.Contains(tree.graphViewport.InverseTransformPoint(corner))) return false;
                    var point = eye.WorldToViewportPoint(corner);
                    if (point.z <= 0 || point.x <= 0 || point.x >= 1 || point.y <= 0 || point.y >= 1) return false;
                }
                return true;
            }

            async Awaitable Capture(bool detail)
            {
                bool framed = false;
                float visibleSince = -1;
                await Until(detail ? "Visible processor rank details" : "Visible blue processor ranks", () =>
                {
                    diver.LookAtConsole(station.screenAnchor.position);
                    if (!ui.QaPointAtMonitor() || ui.Page != UiPage.SkillTree || ui.Context.SelectedConsole != station ||
                        !ShipConsole.CanUseKind(diver, ShipConsoleKind.SkillTree))
                    {
                        visibleSince = -1;
                        framed = false;
                        return false;
                    }
                    if (!tree.branchPage.gameObject.activeInHierarchy)
                    {
                        var category = tree.TutorialCategory("process") ?? tree.TutorialCategory("team");
                        if (category) category.GetComponent<Button>().onClick.Invoke();
                        framed = false;
                        visibleSince = -1;
                        return false;
                    }
                    var speed = tree.graph.Find("process.speed")?.GetComponent<UiSkillNodeView>();
                    var repair = tree.graph.Find("process.repair")?.GetComponent<UiSkillNodeView>();
                    if (!speed || !repair) return false;
                    if (!framed)
                    {
                        if (detail)
                        {
                            // Use the ordinary board pan and zoom controls. Both cards must fit without clipping.
                            tree.GrabGraph();
                            for (float scale = tree.graph.localScale.x; scale < 1f; scale *= 1.22f)
                                tree.zoomIn.onClick.Invoke();
                        }
                        else tree.centerGraph.onClick.Invoke();
                        framed = true;
                    }
                    if (detail && tree.graph.localScale.x >= .98f)
                    {
                        var middle = (speed.transform.position + repair.transform.position) * .5f;
                        tree.Drag(tree.graphViewport.rect.center - (Vector2)tree.graphViewport.InverseTransformPoint(middle));
                    }
                    bool ready = (!instrument || !instrument.readout || !instrument.readout.gameObject.activeInHierarchy) &&
                        Visible(speed) && Visible(repair) && (!detail || (speed.descriptionGroup.alpha > .95f && repair.descriptionGroup.alpha > .95f));
                    if (!ready) visibleSince = -1;
                    else if (visibleSince < 0) visibleSince = Time.unscaledTime;
                    return visibleSince >= 0 && Time.unscaledTime - visibleSince >= .25f;
                }, 20);
                UiQaProbe.CapturePeerCamera(Path.Combine(folder,detail ? "processing-tree-detail.png" : "processing-tree.png"),1920,false);
            }

            await Capture(false);
            await Capture(true);
        }

        async Awaitable VerifyHost()
        {
            var team = world.Team;
            Check("Dedicated fresh host campaign", world.IsServerInitialized && world.ProcessingReviewOwns(folder) &&
                team.tank.Count == 0 && team.Treasury.IsEmpty && team.teamSkills.Count == 0);
            if (report.peerMode > 0)
                await Until("LAN peer spawned with its own diver", () => DiverMotor.ServerDivers.Any(d => d && !d.IsOwner), 240);
            workshopCapture?.Invoke(folder);
            await CaptureProcessingTree();
            await Face(ShipConsoleKind.Reservoir);
            var batch = new List<CatchItem>();
            for (int i = 0; i < 10; i++)
            {
                var fish = new CatchItem(FirstId+i, 4, 1, 1, 1, 1, 1, 1, "Bristlefish");
                if (!team.Deposit(fish, world.progression)) throw new InvalidOperationException("Reservoir seed failed.");
                batch.Add(team.tank.Single(f => f.id == fish.id));
            }
            var food = new CatchItem(FirstId+10, 4, 1, team.cycleRequiredFood, 1, 1, species: "Lanternfish");
            Check("Independent feeding specimen deposited", team.Deposit(food, world.progression));
            team.Treasury = new MaterialCost(1000, 1000, 1000, 1000);
            team.dayElapsed = team.dayMaxTime;
            await Until("Normal feeding window opens", () => team.gamePhase == GameCyclePhase.Feeding, 8);
            Check("Ten confirmed waiting assignments", world.ReviewDispatch(CatchDestination.Process,batch));
            Check("Feed pipe accepts its own batch", world.ReviewDispatch(CatchDestination.Feed,
                new List<CatchItem> { team.tank.Single(f => f.id == food.id) }));
            await Until("First lane dispatched", () => ParallelPipes && world.ProcessorLane(0).fishId == FirstId &&
                team.InFeedPipe(food.id), 7);
            report.baselineFish = FirstId;
            Check("Base slot protects exactly one of ten, nine remain exposed", Busy == 1 && team.ReservoirCount == 9 &&
                world.ProcessingQueueCount == 9 && world.ReviewExposedStock() == 9);
            Photo("parallel-pipes-and-queue");
            int limit = world.DefenseLossLimit(1, world.threats.defenseTuning);
            Check("Breach has a positive loss budget", limit > 0);
            team.ongoingDefense = new DefenseRecord { seed = 43, appetite = 1, budget = 1, deficit = 1,
                breached = true, lossLimit = limit, initialStock = 9, initialStockValid = true };
            var haul = world.TakeDefenseCatch(1);
            Check("Server moves a queued fish to breached-defense transit", haul?.Count == 1 && batch.Contains(haul[0]) &&
                !team.processingQueue.Contains(haul[0].id) && team.ongoingDefense.inTransit.Contains(haul[0]) &&
                haul[0].id != FirstId && world.ProcessingQueueCount == 8);
            report.stolenFish = haul[0].id;
            File.WriteAllText(Path.Combine(folder, "theft-state.json"), JsonUtility.ToJson(team, true));
            await Awaitable.NextFrameAsync();
            Photo("queued-catch-stolen");
            Check("Rescue returns the original fish unassigned", world.ResolveDefenseCatch(haul,false) && team.tank.Contains(haul[0]) &&
                haul[0].destination == CatchDestination.Hold && !haul[0].dispatchCommitted && team.ongoingDefense.rescuedIds.Contains(haul[0].id));
            team.ongoingDefense = null;

            await Until("Arrival at base processor", () => world.ProcessorLane(0).stage == ProcessorStage.Processing, 30);
            float spent = world.ProcessorLane(0).progress * team.ProcessingSeconds;
            double start = Time.fixedTimeAsDouble - spent;
            double wallStart = Time.realtimeSinceStartupAsDouble - spent;
            var balance = team.Treasury;
            Check("No credit on delivery", balance.biomass == 1000 && team.WorkingProcessorLanes == 1 && team.ProcessingSeconds == 60);
            await Until("First processing receipt", () => !team.tank.Exists(f => f.id == FirstId), 210);
            report.baseCycleSeconds = (float)(Time.fixedTimeAsDouble - start);
            report.baseCycleWallSeconds = (float)(Time.realtimeSinceStartupAsDouble - wallStart);
            Check("60 game seconds after delivery and one four-material payout", report.baseCycleSeconds >= 59.9f &&
                report.baseCycleSeconds < 61f && report.baseCycleWallSeconds >= 59f &&
                team.Treasury.Equals(balance.Add(new MaterialCost(4,1,1,1))));
            await Face(ShipConsoleKind.SkillTree);
            for (int rank = 1; rank <= 3; rank++)
            {
                await Purchase(SkillLine.ProcessorRepair, rank);
                await Until("Repaired lane fills independently", () => Busy == rank + 1, 12);
                if (rank == 1 && Environment.GetCommandLineArgs().Contains("-raid-process-wait-late"))
                    await Until("Late peer may join the partially repaired workshop", () => ReadPeerResult("late-peer.json"), 90);
                await Awaitable.WaitForSecondsAsync(2);
            }
            await Until("Four processing timers running", () => Enumerable.Range(0,4)
                .All(i => world.ProcessorLane(i).stage == ProcessorStage.Processing), 30);
            var fractions = Enumerable.Range(0,4).Select(i => world.ProcessorLane(i).progress).ToArray();
            await Purchase(SkillLine.ProcessingSpeed,1);
            Check("Speed purchase preserves all four progress fractions", Enumerable.Range(0,4).All(i =>
                world.ProcessorLane(i).progress >= fractions[i] && world.ProcessorLane(i).progress - fractions[i] < .05f));
            if (workshopCapture != null)
                await Until("Comparable workshop images and four seconds of parallel work", () =>
                    File.Exists(Path.Combine(folder,"parallel-work","0031.jpg")) && File.Exists(Path.Combine(folder,"workshop-4.png")), 45);
            if (report.peerMode == 2)
                await Until("Verified peer snapshot report", () => ReadPeerResult(), 40);
        }

        bool ReadPeerResult(string reportFile = "peer.json")
        {
            string path = Path.Combine(folder, reportFile);
            if (!File.Exists(path)) return false;
            Evidence peer;
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(file);
                peer = JsonUtility.FromJson<Evidence>(reader.ReadToEnd());
            }
            catch (IOException) { return false; }
            catch (ArgumentException) { return false; }
            if (peer?.status == "failed") throw new InvalidOperationException(peer.error);
            return peer?.status == "passed";
        }

        async Awaitable Purchase(SkillLine line, int rank)
        {
            var team = world.Team;
            var id = SkillTreeDefinition.Id(line,rank);
            var price = SkillTreeDefinition.Get(id).Cost;
            var before = team.Treasury;
            int revision = team.teamRevision;
            world.RequestSkill(id,revision,world.LocalProgress.revision);
            await Until("Server confirms " + line + " " + rank, () => team.teamSkills.Contains(id), 10);
            Check("Exact price and revision for " + id, team.teamRevision == revision + 1 && team.Treasury.Equals(before.Subtract(price)));
        }
    }

    public sealed partial class RaidWorld
    {
        internal bool ProcessingReviewOwns(string folder) => CanSave && string.Equals(Path.GetFullPath(savePath),
            Path.Combine(folder, "campaign.json"), StringComparison.OrdinalIgnoreCase);
        internal int ReviewExposedStock() => team.tank.Count(ExposedStock);
        internal bool ReviewDispatch(CatchDestination direction,List<CatchItem> batch)
        {
            if (!CommitFishDispatch(direction,batch)) return false;
            Publish();
            return true;
        }
    }
}
#endif
