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
            await Wait(() => world.LocalProgress != null && diver.IsInside, 12);
            var team = world.Team;
            Check(world.IsServerInitialized && team.gamePhase == GameCyclePhase.Day && team.tank.Count == 0 &&
                team.Treasury.IsEmpty && world.LocalProgress.skills.Count == 0 && !ui.Tutorial.Done("11"),
                "deferred fixture starts in daylight with an empty reservoir, wallet and profile");
            ui.Tutorial.StagePreviouslyLearnedFishing(true);
            await ApproachStation(ShipConsoleKind.Reservoir);
            await ObserveStationHint("14.empty", 14);
            Check(ui.terminal.TutorialFishTile() == null && !ui.Tutorial.Done("14") && !ui.Tutorial.Done("16"),
                "no fish card is targeted and no allocation is credited for empty stock");
            await LeaveDeferredMonitor();
            await ObserveStationHint("19.monitor", 8);

            await ApproachStation(ShipConsoleKind.SkillTree);
            await ObserveStationHint("21.personal", 12);
            await OpenDeferredHarpoon();
            await ObserveStationHint("22.materials", 8);
            Check(!ui.skills.TutorialUpgrade(true) && team.Treasury.IsEmpty && !ui.Tutorial.Done("22"),
                "an empty wallet defers the first purchase in daylight");

            await LeaveDeferredMonitor();
            await ObserveStationHint("23.monitor", 7);
            await ApproachStation(ShipConsoleKind.Depths);
            await ObserveStationHint("25", 36);
            await Wait(() => ui.Tutorial.Done("25"), 7);
            Check(ui.Tutorial.Done("23") && ui.Tutorial.Done("24") && !ui.Tutorial.Done("22") &&
                !ui.Tutorial.Done("22.return") && team.Treasury.IsEmpty && world.CurrentDepth == 1,
                "navigation and the global goal finish without buying an upgrade or travelling");
            await LeaveDeferredMonitor();
            await Delay(1.2f);
            Check(ui.Tutorial.VisibleId != "22.return" && ui.Tutorial.VisibleId != "22.buy",
                "there is no purchase invitation while the crew still has no funds");

            const long id = 9130901;
            Check(team.Deposit(new CatchItem(id, 80, 40, 1, 1, 1, 30, 20, "Bristlefish"), world.progression),
                "crew delivered a catch after the introductory route ended");
            await Wait(() => world.View.tank.Count == 1, 6);
            await ApproachStation(ShipConsoleKind.Reservoir);
            await SelectOneTestFish();
            await ApproachStation(ShipConsoleKind.Process);
            Check(ui.QaClickReticle(), "activated the physical processor for the new catch");
            await Wait(() => world.ProcessingRoute.active, 5);
            await Wait(() => world.View.tank.Count == 0 && world.View.Treasury.biomass == 80, FishFlow.DeliverySeconds + team.ProcessingSeconds + 8);
            await ObserveStationHint("22.return", 10);
            Check(ui.Tutorial.Done("18") && !ui.Tutorial.Done("22") && team.Treasury.biomass == 80,
                "confirmed earnings restore the deferred invitation after the route has ended");

            await ApproachStation(ShipConsoleKind.SkillTree);
            await OpenDeferredHarpoon();
            await ObserveStationHint("22.buy", 7);
            var card = ui.skills.TutorialUpgrade(true);
            var price = SkillTreeDefinition.Get(card.skill).Cost;
            var prior = team.Treasury;
            await PurchaseStationRank(card);
            Check(ui.Tutorial.Done("22") && ui.Tutorial.Done("25") && team.Treasury.Equals(prior.Subtract(price)),
                "the delayed purchase finished once at its quoted price and preserved navigation progress");
        }
    }
}
#endif
