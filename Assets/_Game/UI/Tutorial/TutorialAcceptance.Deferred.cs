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
            Check(!ui.terminal.DemoCatalog && !ui.terminal.TutorialFishTile(), "no example in practice");
            await LeaveDeferredMonitor();

            const long id = 9130901;
            Check(team.Deposit(new CatchItem(id, 80, 40, 1, 1, 1, 30, 20, "Bristlefish"), world.progression),
                "a crew catch arrives after the walkthrough");
            await Wait(() => world.View.tank.Count == 1, 6);
            Check(!ui.Tutorial.Done("practice.reservoir") && !ui.Tutorial.Done("practice.process"),
                "shared stock did not teach either personal action");
            await ApproachStation(ShipConsoleKind.Reservoir);
            await ObserveStationHint("practice.card", 9);
            await SelectOneTestFish();
            await Wait(() => ui.Tutorial.Done("practice.reservoir"), 8);
            Check(!ui.Tutorial.Done("practice.process") && team.Treasury.IsEmpty, "allocation alone does not dispatch or pay");
            await ApproachStation(ShipConsoleKind.Process);
            Check(ui.QaClickReticle(), "activated the physical processor for the new catch");
            await Wait(() => ui.Tutorial.Done("practice.process"), 8);
            await Wait(() => world.View.tank.Count == 0 && world.View.Treasury.biomass == 80, FishFlow.DeliverySeconds + team.ProcessingSeconds + 8);
            await ApproachStation(ShipConsoleKind.SkillTree);
            await OpenDeferredHarpoon();
            await ObserveStationHint("22.buy", 9);
            var card = ui.skills.TutorialUpgrade(true);
            var price = SkillTreeDefinition.Get(card.skill).Cost;
            var prior = team.Treasury;
            await PurchaseStationRank(card);
            Check(ui.Tutorial.Done("22") && team.Treasury.Equals(prior.Subtract(price)),
                "hold purchase used exactly the real quoted price");
        }
    }
}
#endif
