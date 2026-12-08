#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using Raid.World;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Editor
{
    [InitializeOnLoad]
    public static class SeabedSalvageCapture
    {
        const string Key = "RAID.World01.Capture.";
        static SeabedSalvageCapture()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key + "active", false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode) Run();
                else if (state == PlayModeStateChange.EnteredEditMode)
                {
                    RaidWorld.EditorReviewSavePath = null;
                    SessionState.EraseBool(Key + "active");
                    EditorApplication.Exit(SessionState.GetInt(Key + "exit", 0));
                }
            };
        }

        public static void StartReview() => StartReview("Docs/WORLD-01/screens", 424242);

        public static void StartReview(string outputDirectory, int seed = 424242)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Start from Edit Mode.");
            Directory.CreateDirectory(outputDirectory);
            SessionState.SetString(Key + "output", Path.GetFullPath(outputDirectory));
            SessionState.SetInt(Key + "seed", seed);
            SessionState.SetInt(Key + "exit", 0);
            SessionState.SetBool(Key + "active", true);
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_Game/Scenes/InterfaceVerticalSlice.unity");
            EditorApplication.EnterPlaymode();
        }

        static async void Run()
        {
            string output = SessionState.GetString(Key + "output", "");
            try
            {
                int seed = SessionState.GetInt(Key + "seed", 424242);
                Screen.SetResolution(1280, 720, false);
                string campaign = Path.Combine(output, "campaign.json");
                TeamSave.Save(campaign, new TeamProgress { worldSeed = seed });
                RaidWorld.EditorReviewSavePath = campaign;
                var session = Object.FindAnyObjectByType<RaidSession>();
                if (!session) throw new InvalidOperationException("Open InterfaceVerticalSlice before the WORLD-01 review.");
                using (var probe = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0)))
                    session.localTransport.SetPort((ushort)((System.Net.IPEndPoint)probe.Client.LocalEndPoint).Port);
                session.HostLocal();
                double deadline = EditorApplication.timeSinceStartup + 120;
                while (EditorApplication.timeSinceStartup < deadline)
                {
                    var world = RaidWorld.Instance;
                    var reef = Nereid.ProceduralReef.Active;
                    if (world?.Team != null && world.PublishedDepth == 1 && reef?.CompletedSeed == seed &&
                        SeabedSalvageActor.Spawned.Count > 0 && DiverMotor.ServerDivers.Any(diver => diver.IsOwner)) break;
                    await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                }
                var diver = DiverMotor.ServerDivers.FirstOrDefault(item => item.IsOwner);
                if (!diver) throw new TimeoutException("The WORLD-01 host did not produce a diver and seabed salvage.");
                UI.UiRoot.Instance?.LoadingForReview.Hide();
                UI.UiRoot.Instance?.ShowPage(UI.UiPage.None);
                var report = new StringBuilder();
                report.AppendLine("seed=" + seed).AppendLine("spawned=" + SeabedSalvageActor.Spawned.Count);
                foreach (var actor in SeabedSalvageActor.Spawned.Take(4))
                    Debug.Log($"[WORLD-01 QA] actor '{actor.StableId}' available={actor.IsAvailable} resource={actor.Resource} variant={actor.Variant} active={actor.isActiveAndEnabled} position={actor.transform.position}");
                foreach (var group in SeabedSalvageActor.Spawned.GroupBy(actor => actor.Resource).OrderBy(group => group.Key))
                    report.AppendLine(group.Key + "=" + group.Count());

                var fish = Object.FindObjectsByType<FishActor>();
                foreach (SeabedSalvageResource resource in Enum.GetValues(typeof(SeabedSalvageResource)))
                {
                    var actor = SeabedSalvageActor.Spawned.Where(item => item.Resource == resource)
                        .OrderByDescending(item => CaptureClearance(item, fish)).First();
                    var obscuring = resource == SeabedSalvageResource.Biomass
                        ? fish.Where(item => (item.transform.position - actor.transform.position).sqrMagnitude < 100).ToArray()
                        : Array.Empty<FishActor>();
                    foreach (var item in obscuring) item.gameObject.SetActive(false);
                    try
                    {
                        await Place(diver, actor);
                        await Shot(output, resource.ToString().ToLowerInvariant() + ".png");
                    }
                    finally { foreach (var item in obscuring) if (item) item.gameObject.SetActive(true); }
                    report.AppendLine("captured " + resource + " " + actor.StableId);
                }
                await Overview(output, diver, report);
                await CollectionChecks(output, campaign, diver, report);
                File.WriteAllText(Path.Combine(output, "report.txt"), report.ToString());
                SessionState.SetInt(Key + "exit", 0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString());
                SessionState.SetInt(Key + "exit", 1);
            }
            finally { EditorApplication.isPlaying = false; }
        }

        static float CaptureClearance(SeabedSalvageActor actor, FishActor[] fish)
        {
            float nearestFish = fish.Length == 0 ? 30 : fish.Min(item => Vector3.Distance(item.transform.position, actor.transform.position));
            float nearestPile = SeabedSalvageActor.Spawned.Where(item => item != actor)
                .Select(item => Vector3.Distance(item.transform.position, actor.transform.position)).DefaultIfEmpty(10).Min();
            return Mathf.Min(nearestFish, 30) + Mathf.Min(nearestPile, 10);
        }

        static async Awaitable Place(DiverMotor diver, SeabedSalvageActor actor)
        {
            var target = actor.InteractionPoint;
            for (int i = 0; i < 8; i++)
            {
                var direction = Quaternion.Euler(0, i * 45f, 0) * Vector3.forward;
                var root = target + direction * 1.45f + Vector3.up * .72f;
                diver.Teleport(root);
                diver.QaAimAt(target);
                await Frames(3);
                var camera = diver.GetComponentInChildren<Camera>();
                if (SeabedSalvageActor.TryAim(diver, camera, out var aimed) && aimed == actor) return;
                if (i == 7)
                {
                    bool hitSomething = Physics.Raycast(camera.transform.position, camera.transform.forward, out var diagnostic, 5f,
                        diver.GetComponent<HarpoonTool>().tuning.hitMask, QueryTriggerInteraction.Ignore);
                    Debug.Log($"[WORLD-01 QA] aim failed actor='{actor.StableId}' available={actor.IsAvailable} helpless={diver.IsHelpless} " +
                        $"camera={camera.transform.position} forward={camera.transform.forward} hit={(hitSomething ? diagnostic.collider.name : "none")} " +
                        $"distance={(hitSomething ? diagnostic.distance : -1)}");
                }
            }
            throw new InvalidOperationException("No readable interaction viewpoint for " + actor.StableId);
        }

        static async Awaitable Shot(string output, string name)
        {
            await Awaitable.EndOfFrameAsync(Application.exitCancellationToken);
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name));
            await Frames(3);
        }

        static async Awaitable Overview(string output, DiverMotor diver, StringBuilder report)
        {
            var actors = SeabedSalvageActor.Spawned.OrderBy(actor => actor.StableId, StringComparer.Ordinal).ToArray();
            var first = actors.First(actor => actors.Count(other => (other.transform.position - actor.transform.position).sqrMagnitude < 64) >= 2);
            var second = actors.Last(actor => (actor.transform.position - first.transform.position).sqrMagnitude > 625 &&
                actors.Count(other => (other.transform.position - actor.transform.position).sqrMagnitude < 100) >= 2);
            var diverCamera = diver.GetComponentInChildren<Camera>();
            var cameraObject = new GameObject("WORLD-01 distribution camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.CopyFrom(diverCamera);
            camera.fieldOfView = 62;
            cameraObject.tag = "MainCamera";
            diverCamera.enabled = false;
            try
            {
                await OverviewShot(first, "distribution-01.png");
                await OverviewShot(second, "distribution-02.png");
            }
            finally
            {
                diverCamera.enabled = true;
                Object.Destroy(cameraObject);
            }
            report.AppendLine("captured two distribution views");

            async Awaitable OverviewShot(SeabedSalvageActor actor, string name)
            {
                var target = actor.InteractionPoint;
                camera.transform.position = target + new Vector3(12, 15, 12);
                camera.transform.rotation = Quaternion.LookRotation(target - camera.transform.position);
                await Frames(3);
                await Shot(output, name);
            }
        }

        static async Awaitable CollectionChecks(string output, string campaign, DiverMotor diver, StringBuilder report)
        {
            var world = RaidWorld.Instance;
            var actor = SeabedSalvageActor.Spawned.OrderBy(item => item.StableId, StringComparer.Ordinal).First();
            await Place(diver, actor);
            var before = world.Team.Treasury;
            long lifetime = world.Team.lifetimeCatch;
            int food = world.Team.offeringPoints, fish = world.Team.tank.Count;
            string id = actor.StableId;
            var reward = SeabedSalvageDefinition.Reward(actor.Resource);
            actor.RequestCollect();
            actor.RequestCollect();
            await Frames(18);
            Require(world.Team.Treasury.Equals(before.Add(reward)), "Simultaneous RPCs did not credit exactly one resource.");
            Require(world.Team.seabedSalvageSlots.Any(slot => !slot.active && slot.InstanceId(world.WorldSeed) == id),
                "Collected ID is missing from the team slots.");
            Require(world.Team.lifetimeCatch == lifetime && world.Team.offeringPoints == food && world.Team.tank.Count == fish,
                "Collection changed fish or feeding state.");
            Require(TeamSave.Load(campaign).seabedSalvageSlots.Any(slot => !slot.active && slot.InstanceId(world.WorldSeed) == id),
                "Collected ID was not saved.");
            report.AppendLine("PASS single credit, duplicate RPC, unchanged catch/feeding, immediate save");

            actor = SeabedSalvageActor.Spawned.OrderBy(item => item.StableId, StringComparer.Ordinal).First();
            before = world.Team.Treasury;
            diver.Teleport(actor.InteractionPoint + Vector3.up * 8 + Vector3.right * 8);
            diver.QaAimAt(actor.InteractionPoint);
            await Frames(8);
            actor.RequestCollect();
            await Frames(12);
            Debug.Log($"[WORLD-01 QA] distant id={actor.StableId} available={actor.IsAvailable} before={before} after={world.Team.Treasury} spawned={SeabedSalvageActor.Spawned.Count}");
            Require(actor && actor.IsAvailable && world.Team.Treasury.Equals(before), "A distant pile was collected.");
            report.AppendLine("PASS distant collection rejected");

            await Place(diver, actor);
            var target = actor.InteractionPoint;
            var eye = diver.transform.position + Vector3.up * .6f;
            var wall = new GameObject("WORLD-01 occlusion check", typeof(BoxCollider));
            wall.transform.position = Vector3.Lerp(eye, target, .55f);
            wall.transform.rotation = Quaternion.LookRotation(target - eye);
            wall.GetComponent<BoxCollider>().size = new Vector3(2, 2, .15f);
            Physics.SyncTransforms();
            actor.RequestCollect();
            await Frames(12);
            Require(actor && actor.IsAvailable && world.Team.Treasury.Equals(before), "A pile was collected through a wall.");
            Object.Destroy(wall);
            report.AppendLine("PASS occluded collection rejected");
            await Shot(output, "collection-confirmed.png");
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static async Awaitable Frames(int count)
        {
            for (int i = 0; i < count; i++) await Awaitable.NextFrameAsync(Application.exitCancellationToken);
        }
    }
}
#endif
