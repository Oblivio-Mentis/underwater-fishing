#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Raid.Nereid;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // An opt-in development player, a dedicated campaign and a unique diver identity.
    // The test arranges viewpoints; the ordinary server still decides shots, cargo and raids.
    internal sealed partial class TutorialAcceptance : MonoBehaviour
    {
        string directory, mode;
        UiRoot ui;
        DiverMotor diver;
        RaidWorld world;
        bool play;
        string last;
        readonly HashSet<string> captured = new();
        string Arg(string key)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, key);
            return i < 0 || i + 1 >= args.Length ? null : args[i + 1];
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-tut-review") < 0) return;
            new GameObject("TUT-01 acceptance").AddComponent<TutorialAcceptance>();
        }
        async void Start()
        {
            directory = Arg("-tut-review"); mode = Arg("-tut-case");
            if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(Arg("-raid-save")) ||
                !Guid.TryParse(Arg("-raid-profile"), out _)) { enabled = false; return; }
            Directory.CreateDirectory(directory);
            try
            {
                await Wait(() => { ui = UiRoot.Instance; diver = ui?.Context.Player; world = ui?.Context.World;
                    return diver && world && world.View != null && !UiInputGate.WorldLoading && world.TravelRemaining <= 0; }, 135);
                if (ui.Page == UiPage.Pause) ui.ShowPage(UiPage.None);
                play = true;
                Log("ready owner=" + diver.OwnerId + " players=" + ui.Context.Players.Count);
                File.WriteAllText(Path.Combine(directory,"ready"), "ok");
                if (mode=="manual-pair") await ManualPairProof();
                else if (mode=="tut02-r2-fleet") await R2FleetProof();
                else if (mode=="tut02-r2-line") await GuidedCatchProof();
                else if (mode=="tut02-r2-haul") await R2HaulCheckpointProof();
                else if (mode=="tut02-r2") await R2CampaignProof();
                else if (mode=="tut02-ship" || mode=="tut02-fleet") await ShipOnboardingProof();
                else if (mode=="tut02-sea") await SeaPracticeProof();
                else if (mode=="tut02-parallel") await ParallelFishingProof();
                else if (mode=="tut02-crew") await CrewPracticeProof();
                else if (mode=="tut02-stairs") await StairsProof();
                else if (mode=="tut02-restored") await RestoredCatchProof();
                else if (mode=="tut02-clock-crew") await CrewClockProof();
                else if (mode=="tut02-duo") await GuidedDuoProof();
                else if (mode=="tut02-trio") await LateCrewProof();
                else if (mode=="tut02-interrupt") await FishingInterruptProof();
                else if (mode=="tut02-checkpoints") await PersonalCheckpointProof();
                else if (mode is "tut02-rejoin-host" or "tut02-rejoin-peer") await PersonalReconnectProof();
                else if (mode=="tut02-observer") await ShipObserverProof();
                else if (mode == "solo" || mode == "crew-fish") await Solo();
                else if (mode == "crew" || mode == "porter") await Crew();
                else if (mode == "stations") await StationsProof();
                else if (mode == "defense") await DefenseProof();
                else if (mode == "context") await ContextProof();
                else if (mode == "deferred") await DeferredProof();
                else if (mode == "edges") await EdgesProof();
                else if (mode == "layout") await LayoutProof();
                else if (mode == "resume") await Resume();
                else throw new ArgumentException("Unknown TUT-01 test case.");
                Log("PASS");
                File.WriteAllText(Path.Combine(directory,"result"), "PASS");
            }
            catch(Exception e)
            {
                Log(e.ToString()); File.WriteAllText(Path.Combine(directory,"result"),e.ToString());
            }
            play = false;
            Application.Quit();
        }
        void Log(string message) => File.AppendAllText(Path.Combine(directory,"events.txt"),
            Time.realtimeSinceStartup.ToString("F2") + " " + message + Environment.NewLine);
        void Check(bool yes,string label) { Log((yes ? "OK " : "FAIL ") + label); if (!yes) throw new InvalidOperationException(label); }
        static async Awaitable Wait(Func<bool> test, float timeout)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (!test()) { if (Time.realtimeSinceStartup > end) throw new TimeoutException("Timed out waiting for tutorial scenario."); await Awaitable.NextFrameAsync(); }
        }
        static async Awaitable Delay(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            do { await Awaitable.NextFrameAsync(); } while (Time.realtimeSinceStartup < end);
        }
        // Run both instances with the same isolated LAN profile to cover the guest regression.
        async Awaitable ManualPairProof()
        {
            string shared = Arg("-tut-shared");
            Directory.CreateDirectory(shared);
            await Wait(() => world.TutorialProfileReceived, 60);
            ui.ShowPage(UiPage.None);
            var hud = ui.hud.instruments;
            await Wait(() => ui.Tutorial.VisibleId == "manual.exit", 30);
            Check(diver.IsInside && !ui.Tutorial.Done("manual.oxygenAtSea") && !world.Gosha.Active, "dry spawn without oxygen prompt or Gosha");
            await Wait(() => ui.Context.Players.Count == 2, 90);
            Check(!world.View.manualCycle.started && !hud.normalFeeding.gameObject.activeSelf &&
                !world.container.gameObject.activeInHierarchy, "first trip has no feeding HUD or cargo cage");
            if (!world.IsServerInitialized)
            {
                File.WriteAllText(Path.Combine(shared, "client-ready"), "ok");
                await Wait(() => ui.Tutorial.Done("fish.solo"), 30);
                ui.Tutorial.EnableHints(false);
                ui.Tutorial.ResetProgress();
                await Wait(() => ui.Tutorial.HintsEnabled && !ui.Tutorial.Done("fish.solo") &&
                    world.LocalProgress.tutorialSteps.Contains("guide.replay") && ui.Tutorial.VisibleId == "manual.exit", 25);
                File.WriteAllText(Path.Combine(shared, "client-reset"), "ok");

                await Wait(() => ui.Tutorial.VisibleId == "manual.oxygenAtSea", 45);
                Check(!diver.IsInside && ui.Tutorial.ReviewHint.Target == hud.oxygenValue.rectTransform.parent &&
                    ui.Tutorial.ReviewHint.SpotlightUI, "first swim highlights oxygen on guest");
                File.WriteAllText(Path.Combine(shared, "client-at-sea"), "ok");
                var tool = diver.GetComponent<HarpoonTool>();
                await Wait(() => tool.HeldCargoId == 71001 && hud.stock.text == "2" && !world.View.manualCycle.started, 40);
                Check(!hud.normalFeeding.gameObject.activeSelf, "both inventories counted; clock hidden before upgrade");
                var belt = world.TutorialCatchSink(false, diver.transform.position);
                await Wait(() =>
                {
                    diver.LookAtConsole(belt.position);
                    return tool.DirectTarget(out int target, out _, out string label) && target > 0 && label == "Положить рыбу";
                }, 12);
                await Delay(.7f);
                Check(tool.QaPressCargoAtReticle() && !tool.WindingFish, "one reticle press at belt skips wind-up");
                await Wait(() => tool.HeldCargoId == 0 && hud.stock.text == "1", 10);
                File.WriteAllText(Path.Combine(shared, "client-processed"), "ok");
                await Wait(() => ui.Tutorial.VisibleId == "manual.feedingIntro", 30);
                Check(hud.normalFeeding.gameObject.activeSelf && ui.Tutorial.ReviewHint.Target == hud.minimum.transform &&
                    ui.Tutorial.ReviewHint.Text == "Успейте покормить кракена" && ui.Tutorial.ReviewHint.Duration == 2, "two-second timer lesson");
                await Wait(() => ui.Tutorial.VisibleId == "manual.feedingQuota", 30);
                Check(ui.Tutorial.ReviewHint.Text.Contains("2 рыбы") && ui.Tutorial.ReviewHint.Target == hud.foodIcon.transform && ui.Tutorial.ReviewHint.Duration == 6 &&
                    ui.Tutorial.ReviewHint.FocusEnd == hud.foodReserve.rectTransform, "second lesson highlights the two-fish quota");
                File.WriteAllText(Path.Combine(shared, "client-quota"), "ok");
                await Wait(() => ui.Tutorial.VisibleId == "manual.missed.1", 45);
                Check(ui.Tutorial.ReviewHint.Text.Contains("не докормили") && ui.Tutorial.ReviewHint.Duration == 3, "three-second partial feeding warning");
                File.WriteAllText(Path.Combine(shared, "client-finished"), "ok");
                return;
            }
            await Wait(() => File.Exists(Path.Combine(shared, "client-ready")), 60);
            var peer = DiverMotor.ServerDivers.Single(d => d && d != diver);
            var peerProfile = world.Team.Player(world.ProgressKey(peer));
            Check(peerProfile != world.Team.Player(world.ProgressKey(diver)) && world.FirstPractice && !world.threats.Reef.Active,
                "separate owners and a safe first trip");
            world.LearnTutorial(diver, "fish.solo");
            world.LearnTutorial(peer, "fish.solo");
            await Wait(() => File.Exists(Path.Combine(shared, "client-reset")), 35);
            var chamber = NereidAirlock.Active;
            await CycleAirlock(chamber, true);
            void LeaveShip(DiverMotor swimmer)
            {
                swimmer.Teleport(chamber.PassagePoint(true, false) + chamber.transform.right);
                world.RecordTutorialSeaExit(swimmer);
            }
            LeaveShip(peer);
            await Wait(() => File.Exists(Path.Combine(shared, "client-at-sea")), 30);
            var landing = world.TutorialCatchSink(false, peer.transform.position);
            var lane = FindAnyObjectByType<Factory.FactoryVisuals>().processingLanes.First(l => l.landing == landing);
            peer.Teleport(landing.position + (landing.position - lane.intake.position).normalized * 1.15f);
            void GiveCatch(DiverMotor owner, long id)
            {
                var loose = new LooseCatch { fish = new CatchItem(id, 4, 0, 1, 1, 1, species:"Lanternfish"),
                    position=owner.transform.position, depth=world.CurrentDepth, handDropped=true };
                world.Team.looseCatches.Add(loose);
                world.ProjectLooseCatch(loose);
                Check(owner.GetComponent<HarpoonTool>().TakeLooseFish(loose), "staged held fish " + id);
            }
            GiveCatch(peer, 71001);
            GiveCatch(diver, 71003);
            await Wait(() => File.Exists(Path.Combine(shared, "client-processed")), 60);
            Check(world.Team.deliveredIds.Contains(71001) && peerProfile.carriedCatch.Count == 0 && hud.stock.text == "1",
                "server consumed client fish exactly once; host still holds its own fish");
            Check(world.Team.TryPurchase(peerProfile, SkillTreeDefinition.Id(SkillLine.Fins,1), world.Team.teamRevision,
                peerProfile.revision, world.progression, world.PersistCatch, out var reason), "first upgrade " + reason);
            world.RefreshCrewProfilesForTrial();
            // Stage a paid charge at the cabinet, then collect through its real reticle and server transaction.
            world.Team.biomass += 100;
            Check(world.Team.TryBuyTech("charge", "unlock"), "charge available from vending machine");
            var rack = world.InventionRackTransform;
            diver.Teleport(rack.position + rack.forward * 1.15f - Vector3.up * .65f);
            await Wait(() =>
            {
                diver.LookAtConsole(world.RackProductPosition("charge"));
                return world.TryRackProduct(diver, true, out var item) && item.id == "charge" &&
                    world.TryRackProduct(diver, false, out item) && item.id == "charge" && world.View.TechRank("charge","unlock") == 1;
            }, 15);
            Check(ui.QaClickReticle(), "pressed vending cell");
            await Wait(() => world.TryGetRackParcel(diver.OwnerId, out int id, out _, out _) && world.ParcelAnchor(id), 8);
            var buyer = world.Team.Player(world.ProgressKey(diver));
            Check(world.RackParcelInFlight("charge") && buyer.pocketStacks.All(s => s.kind != "charge" || s.count == 0),
                "dynamite in flight before inventory credit");
            await Wait(() => world.RackParcelCount == 0, 5);
            Check(world.Team.Player(world.ProgressKey(diver)).pocketStacks.Sum(s => s.kind == "charge" ? s.count : 0) == 1,
                "dispenser delivered exactly one charge");
            await Wait(() => File.Exists(Path.Combine(shared, "client-quota")), 65);
            Check(!world.Team.manualCycle.started,"upgrade and quota lesson leave the clock stopped");
            world.RecordFirstReturn(peer);
            LeaveShip(peer);
            await Wait(()=>world.Team.manualCycle.started,5);
            var mouth = world.TutorialCatchSink(true, diver.transform.position);
            void ThrowAtMouth(long id)
            {
                var meal = new LooseCatch { fish = new CatchItem(id, 2, 0, 1, 1, 1, species:"Lanternfish"),
                    position=mouth.position - mouth.forward * 1.4f, depth=world.CurrentDepth, handDropped=true };
                world.Team.looseCatches.Add(meal);
                world.ProjectLooseCatch(meal);
                world.LaunchFish(diver.GetComponent<HarpoonTool>(), meal.fish.id, mouth.forward * 9, Guid.NewGuid().ToString("N"));
            }
            ThrowAtMouth(71002);
            await Wait(() => world.Team.manualCycle.fedFish == 1, 8);
            Check(hud.stock.text == "1" && world.Team.manualCycle.requiredFish == 2, "fed fish excluded from stock");
            world.Team.manualCycle.remainingSeconds = .05f;
            await Wait(() => File.Exists(Path.Combine(shared, "client-finished")), 45);
            Check(world.Team.manualCycle.lastQuotaPartiallyFed && world.Team.manualCycle.krakenAngry, "partial quota increases danger");
            int quota = world.Team.manualCycle.requiredFish;
            for (int i = 0; i < quota; i++) ThrowAtMouth(72000 + i);
            await Wait(() => world.Team.manualCycle.satisfied, 10);
            bool OnDeck(long id) => Enumerable.Range(0,world.DroppedCount).Any(i => world.DroppedAt(i).id == id);
            ThrowAtMouth(73001);
            await Wait(() => !OnDeck(73001), 5);
            await Delay(.45f);
            ThrowAtMouth(73002);
            await Wait(() => !OnDeck(73002), 5);
            await Delay(.75f);
            Check(!OnDeck(73001) && !OnDeck(73002), "full kraken holds both extra fish until throwing stops");
            await Wait(() => OnDeck(73001) && OnDeck(73002), 5);
            await Delay(.5f);
            var returned = world.Team.looseCatches.Where(row => row.fish.id is 73001 or 73002).ToArray();
            Check(returned.Length == 2 && Vector3.Distance(returned[0].position, returned[1].position) > .5f &&
                returned.All(row => !world.Team.deliveredIds.Contains(row.fish.id)) && world.Team.manualCycle.fedFish == quota,
                "same two fish ejected separately without changing quota");
            foreach (var perk in SkillTreeDefinition.Perks.Where(p => string.IsNullOrEmpty(p.blocker) && p.unit != "ability"))
                Check(perk.MaxRank == 3, perk.title + " has three ranks");
            var personal = world.Team.Player(world.ProgressKey(diver));
            for (int rank = 1; rank <= 3; rank++)
                Check(world.Team.TryPurchase(personal,SkillTreeDefinition.Id(SkillLine.Fins,rank),world.Team.teamRevision,
                    personal.revision,world.progression,world.PersistCatch,out var purchaseReason),"fins rank " + rank + " " + purchaseReason);
            var cabin = diver.transform.position;
            for (int trip = 1; trip <= 3; trip++)
            {
                LeaveShip(diver);
                Check(world.Gosha.Active == (trip == 3), "Gosha gate at personal departure " + trip);
                if (trip < 3) { diver.Teleport(cabin); world.RecordFirstReturn(diver); }
            }
        }

        async Awaitable Resume()
        {
            await Delay(3);
            Check(ui.Tutorial.Done("01"), "profile survives process restart at the fresh campaign spawn");
            ui.ShowPage(UiPage.Pause);
            ui.ShowPage(UiPage.Settings);
            await Delay(.35f);
            var reset = ui.menu.settings.scroll.content.Find("Прогресс обучения").GetComponent<UiSettingRowView>();
            reset.value.GetComponent<Button>().onClick.Invoke();
            Check(ui.HasDialog, "reset confirmation shown");
            ui.confirmationView.accept.onClick.Invoke();
            Check(!ui.Tutorial.Done("01") && !ui.Tutorial.Done("06"), "confirmed reset cleared personal milestones");
            ui.ShowPage(UiPage.None);
            await Wait(() => ui.Tutorial.VisibleId == "01", 15);
        }

        async Awaitable Crew()
        {
            // The controller waits for these signals to stage late joins and reconnections.
            bool dispatched = false, verified = false;
            float retryAt = 0;
            var camera = diver.GetComponentInChildren<Camera>();
            for (float end=Time.realtimeSinceStartup+240; Time.realtimeSinceStartup < end;)
            {
                if (File.Exists(Path.Combine(directory,"finish"))) return;
                if (!diver || !world || world.View == null)
                {
                    if (verified || mode == "crew") return;
                    throw new InvalidOperationException("Peer disconnected before verifying delivery.");
                }
                if (ui.Page == UiPage.Pause) ui.ShowPage(UiPage.None);
                if (mode == "porter" && world.View.hoistPhase == HoistPhase.Loading && world.View.cargo.Count > 0)
                {
                    var control = world.container.GetComponentInChildren<CargoDispatch>();
                    diver.LookAtConsole(control.transform.position);
                    if (Time.unscaledTime >= retryAt && CargoDispatch.Aimed(diver, camera) == control)
                    {
                        world.Command(WorldAction.Hoist, 0);
                        retryAt = Time.unscaledTime + .8f;
                        dispatched = true;
                        Log("peer requested shared cage hoist");
                    }
                }
                if (dispatched && !verified && world.View.tank.Count > 0)
                {
                    Check(world.View.tank.Count == 1 && !ui.Tutorial.Done("06") && !ui.Tutorial.Done("08"),
                        "another player's catch arrived once, personal landing and deposit remain incomplete");
                    verified = true;
                    File.WriteAllText(Path.Combine(directory,"shared-delivery"),"ok");
                }
                if (world.IsServerInitialized && File.Exists(Path.Combine(directory,"enter-lock")))
                {
                    File.Delete(Path.Combine(directory,"enter-lock"));
                    diver.Teleport(NereidAirlock.Active.transform.TransformPoint(new Vector3(3,1,0)));
                }
                var own = ui.Context.Player;
                if (own) File.WriteAllText(Path.Combine(directory,"roster"),
                    $"{ui.Context.Players.Count} {own.OwnerId} {ui.Tutorial.Done("01")} {ui.Tutorial.Done("06")} {ui.Tutorial.VisibleId}");
                await Delay(.3f);
            }
            throw new TimeoutException("Fleet controller");
        }
        async Awaitable Solo()
        {
            if (mode == "crew-fish") await Wait(() => ui.Context.Players.Count == 4, 90);
            await Wait(()=>ui.Tutorial.VisibleId!=null,35);
            Check(!ui.Tutorial.Done("06"),"new diver has no confirmed first catch");
            await Delay(.65f);
            var airlock = NereidAirlock.Active;
            var pad = airlock.GetPad(0);
            diver.LookAtConsole(diver.transform.position + (diver.transform.position - pad.transform.position));
            await Delay(.5f); Photo("behind");
            var deck = diver.transform.position;
            ui.ShowPage(UiPage.Pause); await Delay(.3f);
            Check(ui.Tutorial.VisibleId==null,"pause hides guidance");
            ui.ShowPage(UiPage.Settings); await Delay(.35f);
            var row = ui.menu.settings.scroll.content.Find("Обучающие подсказки").GetComponent<UiSettingRowView>();
            row.value.GetComponent<Button>().onClick.Invoke();
            Check(!ui.Tutorial.HintsEnabled,"in-game settings toggle");
            row.value.GetComponent<Button>().onClick.Invoke();
            ui.menu.settings.scroll.content.Find("Прогресс обучения").GetComponent<UiSettingRowView>().value.GetComponent<Button>().onClick.Invoke();
            Check(ui.HasDialog,"reset requires confirmation");
            ui.CancelConfirmation();
            ui.ShowPage(UiPage.None);
            diver.Teleport(airlock.transform.TransformPoint(new Vector3(3,1,0)));
            diver.LookAtConsole(airlock.GetPad(2).transform.position);
            await Wait(()=>ui.Tutorial.Done("01"),8);
            await Delay(1.6f); Photo("chamber");
            if (mode == "solo") await CycleAirlock(airlock, true);
            FishActor fish = null;
            await Wait(() => (fish = AccessibleCandidate()) != null, 25);
            Check(fish, "shelf contains a free solo species");
            if (!TryCatchView(fish, ui.Context.Harpoon.FishingRange + 3, out var initialEye))
                Check(TryCatchView(fish, 9, out initialEye), "clear underwater sight line");
            diver.Teleport(initialEye - Vector3.up*.6f);
            diver.LookAtConsole(fish.transform.position);
            await Delay(5);
            var tool = ui.Context.Harpoon;
            for(int i=0;i<20 && !tool.HookedFish;i++)
            {
                if (!TryCatchView(fish, 4, out var pos)) { await Delay(.15f); continue; }
                diver.Teleport(pos-Vector3.up*.6f);
                diver.LookAtConsole(fish.transform.position);
                await Delay(.24f);
                if(tool.QaFireOwned(true)) await Delay(.65f);
            }
            Check(tool.HookedFish==fish || ui.Tutorial.Done("06"),"authoritative harpoon hit");
            if (tool.HookedFish) await CatchProof(fish,tool);
            Check(tool.CatchCount>0, "fish physically landed in inventory");
            await Wait(()=>ui.Tutorial.Done("06"),5);
            await Delay(4);
            var control=world.container.GetComponentInChildren<CargoDispatch>();
            for(int slot=TechSlot.FirstPocket;slot<tool.SlotCount;slot++)
                if(tool.FishInSlot(slot)) { tool.SelectSlot(slot); break; }
            foreach(var offset in new[]{new Vector3(1.12f,-.30f,-.35f),new Vector3(2.14f,-.18f,-.4f), Vector3.zero})
            {
                diver.Teleport(control.Frame.TransformPoint(offset));
                diver.LookAtConsole(control.Frame.position);
                await Delay(.3f);
                if(CargoDispatch.CanLoad(world,diver) && tool.QaPrimaryOwned()) break;
            }
            await Wait(()=>world.Team.cargo.Count>0,6);
            Check(ui.Tutorial.Done("08") || tool.CatchCount==0,"real cage deposit");
            await Delay(.8f);
            if (mode == "crew-fish")
            {
                var porter = DiverMotor.ServerDivers.Where(d => d && !d.IsOwner).OrderBy(d => d.OwnerId).First();
                Log("only the peer can initiate this hoist");
                var views = new[] { new Vector3(1.05f,-.6f,0), new Vector3(.85f,-.6f,-.72f), new Vector3(.9f,-.05f,-.45f) };
                for (int attempt = 0; attempt < 9 && world.Team.hoistPhase == HoistPhase.Loading && world.Team.tank.Count == 0; attempt++)
                {
                    porter.Teleport(control.transform.position + control.Frame.TransformDirection(views[attempt % views.Length]));
                    await Delay(2.4f);
                }
            }
            else foreach(var offset in new[]{new Vector3(1.05f,-.6f,0),new Vector3(.85f,-.6f,-.72f),new Vector3(.9f,-.05f,-.45f)})
            {
                diver.Teleport(control.transform.position+control.Frame.TransformDirection(offset));
                diver.LookAtConsole(control.transform.position); await Delay(.35f);
                if(CargoDispatch.CanUse(diver)) {world.Command(WorldAction.Hoist,0); break;}
            }
            await Wait(()=>world.Team.tank.Count>0,45);
            await Wait(()=>ui.Tutorial.Done("09"),6);
            Check(world.Team.tank.Count == 1 && ui.Tutorial.Done("09"), "one catch delivered and shared hoist recognised by its owner");
            diver.Teleport(airlock.transform.TransformPoint(new Vector3(3,1,0)));
            await Delay(.7f);
            if (mode == "solo") await CycleAirlock(airlock, false);
            diver.Teleport(deck);
            await Delay(2);
            if (mode == "crew-fish")
            {
                Check(ui.Tutorial.Done("10"), "catch owner returned to the deck");
                await Delay(5);
                return;
            }
            foreach(var kind in new[]{ShipConsoleKind.Reservoir,ShipConsoleKind.SkillTree,ShipConsoleKind.Depths})
            {
                var station=ShipConsole.Stations.First(s=>s && s.kind==kind);
                var face=station.screenAnchor;
                diver.Teleport(face.position-face.forward*1.6f-Vector3.up*.6f);
                diver.LookAtConsole(face.position); await Delay(1.2f);
                ui.QaPointAtMonitor(); await Delay(7);
                Photo(kind.ToString()); ui.ShowPage(UiPage.None);
            }
            diver.Teleport(deck);
            Check(world.threats.DefenseFixtureBegin(.8f,4),"underfed raid starts");
            await Delay(5);
            world.threats.DefenseFixtureForceAssault(); await Delay(6);
            world.threats.DefenseFixtureSetIntegrity(0); await Delay(6);
            world.threats.DefenseFixtureEnd(); await Delay(5);
            Check(ui.Tutorial.Done("06"),"raid preserved fishing progress");
        }
        async Awaitable CycleAirlock(NereidAirlock chamber, bool toSea)
        {
            var camera = diver.GetComponentInChildren<Camera>();
            var pad = chamber.GetPad(toSea ? 2 : 1);
            var station = toSea ? new Vector3(6.69f,1,-1.62f) : new Vector3(2.31f,1,1.60f);
            var target = pad.GetComponent<Collider>().bounds.center;
            await StageFleetPosition(chamber.transform.TransformPoint(station));
            // Owner look comes from the live camera. The authoritative pitch/yaw
            // against which the press is validated exists only on the server.
            float retryAt = 0;
            await Wait(() =>
            {
                if (world.Airlock.Busy) return true;
                diver.LookAtConsole(target);
                ui.QaPointAtMonitor();
                if (ui.AimedPad == pad && AirlockPad.Aimed(diver,camera) == pad && Time.unscaledTime >= retryAt)
                {
                    ui.QaClickReticle();
                    retryAt = Time.unscaledTime + .45f;
                }
                return world.Airlock.Busy;
            }, 12);
            await Delay(.5f);
            Check(ui.Tutorial.VisibleId != (toSea ? "02" : "10"), "busy airlock does not request another button press");
            await Wait(() => world.Airlock.Phase == (toSea ? AirlockPhase.OuterOpen : AirlockPhase.InnerOpen), 28);
            Check(true, toSea ? "real sea gate opened after flooding" : "real deck gate opened after draining");
        }

        void LateUpdate()
        {
            if (!play || !ui) return;
            if (mode == "manual-pair") ui.Tutorial.ReadBackgroundReviewFrame();
            var id=ui.Tutorial.VisibleId;
            if (id==last) return;
            last=id;
            Log("hint " + id);
            if (id!=null && (mode=="solo" || mode=="defense" || mode=="stations" || mode.StartsWith("tut02-")) && captured.Add(id)) Photo("stage-"+id);
        }
        void Photo(string name) => UiQaProbe.CapturePeerCamera(Path.Combine(directory,name+".png"),1280);
    }
}
#endif
