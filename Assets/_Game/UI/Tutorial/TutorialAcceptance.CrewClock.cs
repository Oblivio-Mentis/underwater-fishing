#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.IO;
using System.Linq;
using UnityEngine;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        const long ClockCrewCatchId = 940002517;
        string ClockCrewFile(string name) => Path.Combine(Arg("-tut-shared"), "crew-clock-" + name);
        void ClockCrewSignal(string name) => File.WriteAllText(ClockCrewFile(name), "ok");

        async Awaitable CrewClockProof()
        {
            Directory.CreateDirectory(Arg("-tut-shared"));
            await Wait(() => world.TutorialProfileReceived && ui.Context.Players.Count == 2, 120);
            if (world.IsServerInitialized) await CrewClockHost();
            else await CrewClockGuest();
        }

        async Awaitable CrewClockHost()
        {
            var team = world.Team;
            var peer = ui.Context.Players.Single(p => p != diver);
            await Wait(() => world.ProgressKey(peer) != null && File.Exists(ClockCrewFile("ready")), 30);
            string hostKey = world.ProgressKey(diver), peerKey = world.ProgressKey(peer);
            var first = team.Player(hostKey);
            var second = team.Player(peerKey);
            Check(first != null && second != null && first != second && !team.shipOnboardingReleased &&
                !team.firstFeedingClockStarted, "two distinct profiles in a fresh campaign");
            float frozen = team.dayElapsed;

            // Seed earned receipts through the same authoritative player-progress path as the tour,
            // sea crossing and actual landing. Their physical interactions have separate player proofs.
            foreach (var owner in new[] {diver, peer}) world.LearnTutorial(owner, "tour.hud");
            await Wait(() => team.shipOnboardingReleased, 8);
            foreach (var owner in new[] {diver, peer})
            {
                world.LearnTutorial(owner, "practice.exit");
                world.LearnTutorial(owner, "practice.landing");
            }
            world.LearnTutorial(diver, "practice.processed");
            await Delay(.35f);
            world.CheckWaitingDay(5f);
            Check(first.FirstFishingCycleComplete && !second.FirstFishingCycleComplete && !team.firstFeedingClockStarted &&
                Mathf.Approximately(team.dayElapsed, frozen), "one completed owner cannot start the crew clock");

            // The guest really launches someone else's selected catch. A dispatch receipt alone
            // cannot be mistaken for an owned processing payout.
            var catchItem = new CatchItem(ClockCrewCatchId, 2, 0, 1, 1, 1, species: "Bristlefish") { caughtBy = new[] {hostKey} };
            Check(team.Deposit(catchItem, world.progression), "added first owner's fish to the actual reservoir");
            world.PublishFisheryTrial();
            var reservoir = ShipConsole.Stations.Single(s => s && s.kind == ShipConsoleKind.Reservoir && s.gameObject.scene == diver.gameObject.scene);
            peer.Teleport(reservoir.screenAnchor.position - reservoir.screenAnchor.forward * 1.65f - Vector3.up * .60f);
            ClockCrewSignal("select");
            await Wait(() => second.reservoirDraft.Contains(ClockCrewCatchId) && File.Exists(ClockCrewFile("planned")), 26);
            Check(!first.reservoirDraft.Contains(ClockCrewCatchId), "the guest selected the catch in a private reservoir draft");
            var station = ShipConsole.Stations.Single(s => s && s.kind == ShipConsoleKind.Process && s.gameObject.scene == diver.gameObject.scene);
            peer.Teleport(station.dispatchButton.palmContact.position - station.screenAnchor.forward * 1.52f - Vector3.up * .60f);
            ClockCrewSignal("dispatch");
            await Wait(() => second.tutorialSteps.Contains("practice.process") && File.Exists(ClockCrewFile("dispatched")), 24);
            world.CheckWaitingDay(5f);
            Check(!second.tutorialSteps.Contains("practice.processed") && !team.firstFeedingClockStarted &&
                Mathf.Approximately(team.dayElapsed, frozen), "accepted guest dispatch still waits for the guest's owned payout");

            world.LearnTutorial(peer, "practice.processed");
            await Wait(() => team.firstFeedingClockStarted && team.dayElapsed > frozen, 6);
            Check(first.FirstFishingCycleComplete && second.FirstFishingCycleComplete, "the second owned receipt released the clock");
            ClockCrewSignal("running");
            float beforeDisconnect = team.dayElapsed;
            await Wait(() => ui.Context.Players.Count == 1, 25);
            await Wait(() => team.dayElapsed > beforeDisconnect, 3);
            Check(team.firstFeedingClockStarted, "clock continued through real guest disconnect");
            ClockCrewSignal("offline");
            await Wait(() => ui.Context.Players.Count == 2 && File.Exists(ClockCrewFile("reset")), 140);
            float beforeResetCheck = team.dayElapsed;
            await Delay(.4f);
            Check(team.Player(peerKey).tutorialSteps.Count == 0 && team.Player(hostKey).FirstFishingCycleComplete &&
                team.firstFeedingClockStarted && team.dayElapsed > beforeResetCheck,
                "same peer identity rejoined and reset; the running campaign clock stayed monotonic");
            ClockCrewSignal("finished");
        }

        async Awaitable CrewClockGuest()
        {
            ClockCrewSignal("ready");
            await Wait(() => File.Exists(ClockCrewFile("select")) && ui.Tutorial.Done("practice.exit") &&
                ui.Tutorial.Done("practice.landing") && world.View.tank.Any(i => i.id == ClockCrewCatchId), 45);
            await ApproachStation(ShipConsoleKind.Reservoir);
            await SelectOneTestFish();
            await Wait(() => world.LocalProgress.reservoirDraft.Contains(ClockCrewCatchId) &&
                ui.Tutorial.Done("practice.reservoir"), 8);
            ClockCrewSignal("planned");
            await Wait(() => File.Exists(ClockCrewFile("dispatch")), 10);
            await ApproachStation(ShipConsoleKind.Process);
            Check(ui.QaClickReticle(), "guest pressed the actual processing button");
            await Wait(() => ui.Tutorial.Done("practice.process") && !ui.Tutorial.Done("practice.processed"), 8);
            ClockCrewSignal("dispatched");
            await Wait(() => File.Exists(ClockCrewFile("running")) && world.View.firstFeedingClockStarted && ui.Tutorial.Done("practice.processed"), 10);
            var session = ui.Context.Session;
            session.Disconnect();
            await Wait(() => session.CanStartConnection && File.Exists(ClockCrewFile("offline")), 35);
            session.JoinLocal();
            await Wait(() =>
            {
                world = ui.Context.World;
                diver = ui.Context.Player;
                return session.Connected && world && diver && world.View != null && world.TutorialProfileReceived &&
                    world.View.firstFeedingClockStarted && ui.Tutorial.Done("practice.processed") && !UiInputGate.WorldLoading;
            }, 120);
            if (ui.Page == UiPage.Pause) ui.ShowPage(UiPage.None);
            await ConfirmPersonalReset();
            Check(world.View.firstFeedingClockStarted && !ui.Tutorial.Done("practice.processed"), "reset cleared only the guest's receipts");
            ClockCrewSignal("reset");
            await Wait(() => File.Exists(ClockCrewFile("finished")), 10);
        }
    }
}
#endif
