#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable LeaveDeferredMonitor()
        {
            var eye = diver.GetComponentInChildren<Camera>();
            diver.LookAtConsole(eye.transform.position + Vector3.up * 3);
            await Wait(() => ui.Page == UiPage.None && !UiInputGate.MonitorLook, 5);
        }

        async Awaitable OpenDeferredHarpoon()
        {
            await ClickStationControl(ui.skills.TutorialCategory("personal").GetComponent<Button>());
            await ClickStationControl(ui.skills.TutorialCategory("harpoon").GetComponent<Button>());
        }

        async Awaitable DeferredProof()
        {
            await ShipStationWalk();
            var chamber = Nereid.NereidAirlock.Active;
            diver.Teleport(chamber.PassagePoint(false,false));
            await Wait(() => ui.Tutorial.Done("tour.hud") && world.View.shipOnboardingReleased, 55);
            await CycleAirlock(chamber,true);
            diver.Teleport(chamber.PassagePoint(true,false));
            await Wait(()=>ui.Tutorial.Done("practice.exit"),8);
            var team = world.Team;
            Check(world.IsServerInitialized && team.tank.Count == 0 && team.Treasury.IsEmpty,
                "deferred practice starts with a genuinely empty reservoir and wallet");
            await ApproachStation(ShipConsoleKind.Reservoir);
            Check(!ui.terminal.TutorialFishTile(), "no example in practice");
            await LeaveDeferredMonitor();

            const long id = 9130901;
            Check(team.Deposit(new CatchItem(id, 80, 40, 1, 1, 1, 30, 20, "Bristlefish"), world.progression),
                "a crew catch arrives after the walkthrough");
            await Wait(() => world.View.tank.Count == 1, 6);
            Check(!ui.Tutorial.Done("practice.reservoir") && !ui.Tutorial.Done("practice.process"),
                "shared stock did not teach either personal action");
            await ApproachStation(ShipConsoleKind.Reservoir);
            var tile = ui.terminal.TutorialFishTile();
            Check(tile, "shared catch appears on the real monitor before the owner's first return");
            await ClickStationControl(tile.button);
            Check(!ui.terminal.increment.IsInteractable() && !ui.terminal.selectAll.IsInteractable(),
                "early shared delivery cannot start a personal allocation lesson");
            await ApproachStation(ShipConsoleKind.Process);
            Check(ui.QaClickReticle(),"pressed processor without a personal allocation");
            await Delay(.7f);
            Check(!world.ProcessingRoute.active && !ui.Tutorial.Done("practice.process") && team.Treasury.IsEmpty &&
                !world.View.firstFeedingClockStarted, "no batch, resource payout or hunger from premature interaction");
        }
    }
}
#endif
