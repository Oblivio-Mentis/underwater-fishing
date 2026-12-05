#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.IO;
using System.Linq;
using Raid.Nereid;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable RespawnFromRealDamage(string name)
        {
            diver.DamageFromFaceLatch(10000f);
            await Wait(() => diver.IsDead && ui.Tutorial.VisibleId == null, 5);
            Photo(name + "-death");
            await Wait(() => diver.CanRespawn, 6);
            diver.RequestRespawn();
            await Wait(() => !diver.IsDead && diver.IsInside && !NereidAirlock.Active.Contains(diver.transform.position), 7);
            Check(diver.Health > 0, name + " server respawn on the safe inner deck");
            Photo(name + "-respawn");
        }

        async Awaitable ConfirmPersonalReset()
        {
            ui.ShowPage(UiPage.Pause);
            ui.ShowPage(UiPage.Settings);
            await Delay(.35f);
            var row = ui.menu.settings.scroll.content.Find("Прогресс обучения").GetComponent<UiSettingRowView>();
            row.value.GetComponent<Button>().onClick.Invoke();
            Check(ui.HasDialog, "reset requires the existing settings confirmation");
            ui.confirmationView.accept.onClick.Invoke();
            await Wait(() => world.LocalProgress.tutorialSteps.Count == 0, 7);
            ui.ShowPage(UiPage.None);
        }

        async Awaitable RestartLocalHost()
        {
            var session = ui.Context.Session;
            session.Disconnect();
            await Wait(() => session.CanStartConnection && !ui.Context.Connected, 25);
            session.HostLocal();
            await Wait(() =>
            {
                ui = UiRoot.Instance;
                world = ui?.Context.World;
                diver = ui?.Context.Player;
                return session.Connected && world && diver && world.View != null && world.TutorialProfileReceived &&
                    world.TravelRemaining <= 0 && !UiInputGate.WorldLoading;
            }, 120);
            if (ui.Page == UiPage.Pause) ui.ShowPage(UiPage.None);
        }

        async Awaitable PersonalCheckpointProof()
        {
            await Wait(() => world.IsServerInitialized && world.TutorialProfileReceived, 15);
            Check(!world.View.shipOnboardingReleased, "fresh closed-gate campaign");
            await ApproachStation(ShipConsoleKind.Feed);
            await Wait(() => ui.Tutorial.Done("tour.feed"), 10);
            await ApproachStation(ShipConsoleKind.Reservoir);
            await ObserveStationHint("tour.R02", 9);
            var terminal = ui.terminal;
            var tile = terminal.DemoTile.GetComponent<Button>();
            await Wait(() => tile.IsInteractable(), 3);
            await ClickStationControl(tile);
            await ObserveStationHint("tour.R03", 8);
            await RespawnFromRealDamage("station");
            Check(ui.Tutorial.Done("tour.feed") && ui.Tutorial.Done("tour.R02") && !ui.Tutorial.Done("tour.R03") &&
                !world.View.shipOnboardingReleased && !world.View.firstFeedingClockStarted,
                "death preserved the finished station and click, and interrupted reading");
            await ApproachStation(ShipConsoleKind.Reservoir);
            await ObserveStationHint("tour.R03", 8);
            Check(terminal.cardPage.gameObject.activeInHierarchy && terminal.DemoQuantity == 5,
                "respawn restored the example card");
            await LeaveDeferredMonitor();
            await ConfirmPersonalReset();
            Check(!ui.Tutorial.Done("tour.feed") && !world.View.shipOnboardingReleased &&
                world.Airlock.Phase == AirlockPhase.OnboardingLocked, "pre-release reset keeps gate and clock locked");

            ui.Tutorial.EnableHints(false);
            await ShipStationWalk();
            diver.Teleport(NereidAirlock.Active.PassagePoint(false,false));
            await ObserveStationHint("H02",25);
            await RespawnFromRealDamage("hud");
            Check(!ui.Tutorial.HintsEnabled && ui.Tutorial.Done("H01") && !ui.Tutorial.Done("H02") &&
                !world.View.shipOnboardingReleased,"A33 A36 mandatory HUD resumed from its private page even with hints disabled");
            diver.Teleport(NereidAirlock.Active.PassagePoint(false,false));
            await ObserveStationHint("H02",7);
            await Wait(() => ui.Tutorial.Done("tour.hud") && world.View.shipOnboardingReleased, 70);
            await Delay(.7f);
            Check(ui.Tutorial.VisibleId==null && !ui.Tutorial.HintsEnabled,"A36 shared release restored optional-hints preference");
            ui.Tutorial.EnableHints(true);
            var chamber = NereidAirlock.Active;
            await CycleAirlock(chamber,true);
            diver.Teleport(chamber.PassagePoint(true,false));
            await Wait(() => ui.Tutorial.Done("practice.exit") && !world.View.firstFeedingClockStarted, 9);
            await RespawnFromRealDamage("practice");
            Check(ui.Tutorial.Done("practice.exit") && ui.Tutorial.Done("tour.hud") && world.View.shipOnboardingReleased,
                "practice death retains own checkpoint and released crew gate");

            // Restart the LAN host from the same named save and profile after a normal disconnect.
            float elapsed = world.Team.dayElapsed;
            await RestartLocalHost();
            Check(ui.Tutorial.Done("practice.exit") && ui.Tutorial.StationsRead && ui.Tutorial.Done("tour.hud") &&
                world.View.shipOnboardingReleased && !world.View.firstFeedingClockStarted && Mathf.Approximately(world.View.dayElapsed,elapsed),
                "reloaded campaign and player identity preserve exit, HUD, gate and first-day clock");
            await ConfirmPersonalReset();
            float resetAt = world.Team.dayElapsed;
            await Delay(.4f);
            Check(!ui.Tutorial.StationsRead && !ui.Tutorial.Done("practice.exit") && world.View.shipOnboardingReleased &&
                !world.View.firstFeedingClockStarted && Mathf.Approximately(world.Team.dayElapsed,resetAt) && world.Airlock.Phase != AirlockPhase.OnboardingLocked,
                "post-release reset clears the learner only; the campaign still waits for processing");
            Photo("after-open-gate-reset");
        }

        async Awaitable PersonalReconnectProof()
        {
            string shared = Arg("-tut-shared");
            Directory.CreateDirectory(shared);
            string learned = Path.Combine(shared, "peer-read");
            string offline = Path.Combine(shared, "host-saw-disconnect");
            string online = Path.Combine(shared, "peer-rejoined");
            await Wait(() => world.TutorialProfileReceived && ui.Context.Players.Count == 2, 120);
            var station = ShipConsole.Stations.First(s => s && s.kind == ShipConsoleKind.Feed);
            var point = station.dispatchButton.palmContact.position;
            if (mode == "tut02-rejoin-host")
            {
                var peer = DiverMotor.ServerDivers.First(player => player && !player.IsOwner);
                await Wait(()=>world.ProgressKey(peer)!=null,15);
                string identity = world.ProgressKey(peer);
                peer.Teleport(point - station.screenAnchor.forward * 1.52f - Vector3.up * .60f);
                await Wait(() => File.Exists(learned), 45);
                await Wait(() => ui.Context.Players.Count == 1, 25);
                Check(!ui.Tutorial.Done("tour.feed") && world.Team.Player(identity).tutorialSteps.Contains("tour.feed"),
                    "host and disconnected peer have distinct station receipts");
                File.WriteAllText(offline, "ready");
                await Wait(() => File.Exists(online) && ui.Context.Players.Count == 2, 120);
                Check(!world.View.shipOnboardingReleased && !world.View.firstFeedingClockStarted && !ui.Tutorial.Done("tour.feed"),
                    "unfinished peers and frozen clock survive a real client reconnect");
                return;
            }

            await Wait(() =>
            {
                diver.LookAtConsole(point);
                return ui.Tutorial.Done("tour.feed");
            }, 45);
            Check(!ui.Tutorial.Done("tour.process") && !ui.Tutorial.Done("tour.hud"), "peer checkpoint is partial");
            Photo("before-rejoin");
            var session = ui.Context.Session;
            File.WriteAllText(learned, "ready");
            session.Disconnect();
            await Wait(() => session.CanStartConnection && File.Exists(offline), 40);
            session.JoinLocal();
            await Wait(() =>
            {
                diver = ui.Context.Player;
                world = ui.Context.World;
                return session.Connected && diver && world && world.View != null && world.TutorialProfileReceived &&
                    world.LocalProgress.tutorialSteps.Contains("tour.feed") && !UiInputGate.WorldLoading;
            }, 120);
            Check(!ui.Tutorial.Done("tour.process") && !ui.Tutorial.Done("tour.hud") && !world.View.shipOnboardingReleased &&
                world.Airlock.Phase == AirlockPhase.OnboardingLocked,
                "rejoined client restored only its own learned station and cannot bypass the gate");
            Photo("after-rejoin");
            File.WriteAllText(online, "ready");
            await Delay(1.5f);
        }
    }
}
#endif
