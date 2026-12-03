#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed partial class TutorialDirector
    {
        // Only the ten prerequisites are preloaded into the dedicated acceptance profile.
        internal void StagePreviouslyLearnedFishing()
        {
            for (int i = 1; i <= 10; i++) Complete(i.ToString("00"));
        }
    }

    internal sealed partial class TutorialAcceptance
    {
        async Awaitable ObserveStationHint(string id, float timeout)
        {
            Log("wait for visible " + id);
            await Wait(() => ui.Tutorial.VisibleId == id, timeout);
            Photo("station-" + id);
        }

        async Awaitable ApproachStation(ShipConsoleKind kind)
        {
            var station = ShipConsole.Stations.Single(s => s && s.kind == kind && s.gameObject.scene == diver.gameObject.scene);
            var face = station.screenAnchor;
            Vector3 point = station.dispatchButton ? station.dispatchButton.palmContact.position : face.position;
            diver.Teleport(point - face.forward * (station.IsMonitor ? 1.65f : 1.52f) - Vector3.up * .60f);
            Log("approach " + kind);
            await Wait(() =>
            {
                diver.LookAtConsole(point);
                bool monitor = ui.QaPointAtMonitor();
                return ShipConsole.CanUseKind(diver, kind) && (station.IsMonitor
                    ? monitor && ui.Context.SelectedConsole == station
                    : ui.Page == UiPage.None && ui.PhysicalStation == station);
            }, 10);
            await Delay(.3f);
        }

        async Awaitable ClickStationControl(Button control, bool hold = false)
        {
            Check(control && control.isActiveAndEnabled && control.IsInteractable(), "available control " + control?.name);
            Log("aim at " + control.name);
            await Wait(() =>
            {
                diver.LookAtConsole(UiQaProbe.ReticleTarget(control));
                ui.QaScrollReticle(0);
                return ui.ReticleControl == control.name;
            }, 6);
            Check(hold ? ui.QaBuyReticle() : ui.QaClickReticle(), (hold ? "held " : "clicked ") + control.name);
        }

        async Awaitable SelectOneTestFish()
        {
            if (!ui.terminal.cardPage.gameObject.activeInHierarchy)
            {
                var tile = ui.terminal.TutorialFishTile();
                Check(tile && tile.species == "Bristlefish", "stock card represents the delivered fish");
                await ClickStationControl(tile.button);
            }
            int revision = world.Team.reservoirSelectionRevision;
            await ClickStationControl(ui.terminal.increment);
            await Wait(() => world.View.reservoirSelectionRevision != revision && !ui.CommandPending, 8);
            Check(world.Team.tank.Count(item => FishRouteQuote.IsDraft(item)) == 1 && !world.FishRoute.active,
                "adjustment saved one fish without dispatch");
        }

        async Awaitable PressDispatch(ShipConsoleKind kind)
        {
            await ApproachStation(kind);
            var hardware = ui.PhysicalStation.dispatchButton;
            int pushes = hardware.PressCount;
            await ObserveStationHint(kind == ShipConsoleKind.Feed ? "17.switch" : "18.switch", 13);
            Check(ui.QaClickReticle(), "physical click " + kind);
            await Wait(() => hardware.PressCount > pushes && world.FishRoute.active &&
                world.FishRoute.feeding == (kind == ShipConsoleKind.Feed), 6);
            Check(world.FishRoute.total == 1, "only the selected fish entered " + kind);
        }

        async Awaitable StationsProof()
        {
            await Wait(() => world.LocalProgress != null && diver.IsInside, 12);
            Check(world.IsServerInitialized && world.Team.tank.Count == 0 && world.Team.feedingCycle == 0 &&
                world.Team.gamePhase == GameCyclePhase.Day && !ui.Tutorial.Done("11"), "fresh host campaign and station profile");
            ui.Tutorial.StagePreviouslyLearnedFishing();
            var team = world.Team;
            int mealSize = Mathf.CeilToInt(team.CurrentFoodRequirement(world.progression) / (float)TeamProgress.FoodScale);
            const long first = 9130801;
            // Fixtures model two catches delivered before this player came aboard. Their
            // materials can only reach the wallet by going through the real processor.
            foreach (long id in new[] { first, first + 1 })
                Check(team.Deposit(new CatchItem(id, 80, 40, mealSize, 1, 1, 30, 20, "Bristlefish"), world.progression),
                    "fixture deposited catch " + id);
            await Wait(() => world.View.tank.Count == 2, 6);
            await ObserveStationHint("11.monitor", 9);
            await ApproachStation(ShipConsoleKind.Reservoir);
            await ObserveStationHint("12.kraken", 8);
            await ObserveStationHint("14.card", 23);
            await ClickStationControl(ui.terminal.TutorialFishTile().button);
            await ObserveStationHint("14.yield", 10);
            await ObserveStationHint("15.feed", 18);
            await ObserveStationHint("16.plan", 13);
            var initial = team.Treasury;
            await SelectOneTestFish();
            await ObserveStationHint("16.forecast", 7);
            Check(ui.Tutorial.Done("11") && ui.Tutorial.Done("12") && ui.Tutorial.Done("13") &&
                ui.Tutorial.Done("14") && ui.Tutorial.Done("15") && ui.Tutorial.Done("16"), "reservoir lessons 11–16 complete");

            await PressDispatch(ShipConsoleKind.Process);
            await ObserveStationHint("18.flow", 6);
            await ObserveStationHint("18", 13);
            Check(world.View.tank.Count == 1 && world.View.Treasury.biomass > initial.biomass, "processing credited the crew wallet");
            await Wait(() => ui.Tutorial.Done("18"), 7);

            await ApproachStation(ShipConsoleKind.Reservoir);
            await SelectOneTestFish();
            // End the test day. The server opens its real feeding window and evaluates the actual delivery.
            team.dayElapsed = team.dayMaxTime;
            await Wait(() => world.View.gamePhase == GameCyclePhase.Feeding, 5);
            await ObserveStationHint("17.satiety", 6);
            await PressDispatch(ShipConsoleKind.Feed);
            await ObserveStationHint("17.full", 17);
            Check(team.feedingHistory.Last().actualFed >= team.cycleRequiredFood && world.View.tank.Count == 0 &&
                world.View.gamePhase == GameCyclePhase.Night, "server accepted the meal and opened the night shop");
            await Wait(() => ui.Tutorial.Done("17"), 7);

            await ApproachStation(ShipConsoleKind.SkillTree);
            await ObserveStationHint("20.personal", 8);
            await ObserveStationHint("21.personal", 21);
            await ClickStationControl(ui.skills.TutorialCategory("personal").GetComponent<Button>());
            await ClickStationControl(ui.skills.TutorialCategory("harpoon").GetComponent<Button>());
            await ObserveStationHint("21.price", 12);
            await ObserveStationHint("22.buy", 20);
            var card = ui.skills.TutorialUpgrade(true);
            var purchase = card.skill;
            var price = SkillTreeDefinition.Get(purchase).Cost;
            var prior = team.Treasury;
            Check(!world.LocalProgress.skills.Contains(purchase) && !ui.Tutorial.Done("22"), "first purchase starts unowned");
            await ClickStationControl(card.button, true);
            await Wait(() => ui.Tutorial.Done("22") && world.LocalProgress.skills.Contains(purchase), 9);
            Check(team.Treasury.Equals(prior.Subtract(price)) && ui.Tutorial.Done("19") &&
                ui.Tutorial.Done("20") && ui.Tutorial.Done("21"), "physical purchase debited exactly the quoted price");
            await Delay(.35f);
            Photo("station-22-purchased");
            await ApproachStation(ShipConsoleKind.Depths);
            await ObserveStationHint("23.current", 9);
            await ObserveStationHint("23.unlock", 17);
            await ObserveStationHint("25", 19);
            await Wait(() => ui.Tutorial.Done("25"), 7);
            Check(ui.Tutorial.Done("23") && ui.Tutorial.Done("24") && world.CurrentDepth == 1 && !world.HasFishDispatch,
                "navigation and goal completed without starting a dive");
        }
    }
}
#endif
