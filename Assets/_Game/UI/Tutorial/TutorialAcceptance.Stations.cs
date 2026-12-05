#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable ObserveStationHint(string id, float timeout)
        {
            Log("wait for visible " + id);
            await Wait(() => ui.Tutorial.VisibleId == id, timeout * 2);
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
            if (hold)
            {
                // Looking at the centre changes yaw/pitch on the following frame. The old
                // ray may already hit an edge of this same card, which would start a graph drag.
                var eye = diver.GetComponentInChildren<Camera>();
                float settledSince = -1;
                await Wait(() =>
                {
                    var target = UiQaProbe.ReticleTarget(control);
                    diver.LookAtConsole(target);
                    var screen = eye.WorldToScreenPoint(target);
                    bool centered = screen.z > 0 && Vector2.Distance((Vector2)screen, eye.pixelRect.center) <= 2;
                    if (!centered || ui.ReticleControl != control.name || !ShipConsole.CanUseKind(diver, ShipConsoleKind.SkillTree))
                        settledSince = -1;
                    else if (settledSince < 0) settledSince = Time.unscaledTime;
                    return settledSince >= 0 && Time.unscaledTime - settledSince >= .35f;
                }, 7);
                Check(ui.QaBuyReticle(), "pressed centred purchase card " + control.name);
            }
            else Check(ui.QaClickReticle(), "clicked " + control.name);
        }

        async Awaitable PurchaseStationRank(UiSkillNodeView card)
        {
            var purchase = card.skill;
            bool submitted = false, replied = false, accepted = false;
            string reply = "";
            float peakCharge = 0;
            var button = card.button;
            var purchaseAction = button.Purchase;
            Action observed = () =>
            {
                submitted = true;
                Log("hold completed; invoking the real purchase for " + SkillTreeDefinition.Get(purchase).Key);
                purchaseAction();
            };
            void OnReply(bool ok, string explanation)
            {
                replied = true;
                accepted = ok;
                reply = explanation;
                Log("skill server reply " + ok + " " + explanation);
            }
            button.Purchase = observed;
            world.SkillResponded += OnReply;
            try
            {
                await ClickStationControl(button, true);
                await Wait(() =>
                {
                    if (!submitted) diver.LookAtConsole(UiQaProbe.ReticleTarget(button));
                    if (button.charge) peakCharge = Mathf.Max(peakCharge, button.charge.fillAmount);
                    if (replied && !accepted) throw new InvalidOperationException("Purchase rejected by host: " + reply);
                    return accepted && ui.Tutorial.Done("22") && world.LocalProgress.skills.Contains(purchase);
                }, 9);
            }
            finally
            {
                world.SkillResponded -= OnReply;
                if (button && button.Purchase == observed) button.Purchase = purchaseAction;
                var hostBuyer = world.Team.Player(world.ProgressKey(diver));
                Log($"purchase submitted={submitted} reply={replied} accepted={accepted} peakCharge={peakCharge:F2} " +
                    $"reticle={ui.ReticleControl} page={ui.Page} serverSight={ShipConsole.CanUseKind(diver, ShipConsoleKind.SkillTree)} " +
                    $"hostRank={hostBuyer?.skills.Contains(purchase)} ownerRank={world.LocalProgress?.skills.Contains(purchase)} learned={ui.Tutorial.Done("22")}");
            }
        }

        async Awaitable SelectOneTestFish()
        {
            if (!ui.terminal.cardPage.gameObject.activeInHierarchy)
            {
                var tile = ui.terminal.TutorialFishTile();
                Check(tile && tile.species == "Bristlefish", "stock card represents the delivered fish");
                await ClickStationControl(tile.button);
            }
            int revision = world.LocalDraftRevision;
            await ClickStationControl(ui.terminal.increment);
            await Wait(() => world.LocalDraftRevision != revision && !ui.CommandPending, 8);
            Check(world.View.tank.Count(world.InLocalDraft) == 1 && !world.FeedingRoute.active && !world.ProcessingRoute.active,
                "adjustment saved one fish without dispatch");
        }

        async Awaitable StationsProof() => await ShipStationWalk();

        async Awaitable ShipStationWalk()
        {
            await Wait(() => world.TutorialProfileReceived && diver.IsInside, 15);
            Check(!ui.Tutorial.StationsRead, "personal ship walkthrough needs unfinished stations");
            int stock = world.View.tank.Count, revision = world.View.reservoirSelectionRevision;
            var wallet = world.View.Treasury;
            int food = world.View.offeringPoints, depth = world.CurrentDepth;
            int personalRank = world.LocalProgress.skills?.Count ?? 0;
            int teamRank = world.View.teamSkills.Count;

            // Visit a physical button first to prove that there is no fixed route.
            await ApproachStation(ShipConsoleKind.Process);
            await ObserveStationHint("tour.process", 12);
            await Wait(() => ui.Tutorial.Done("tour.process"), 14);
            Check(!world.ProcessingRoute.active, "reading the processor does not launch a batch");

            await ApproachStation(ShipConsoleKind.Reservoir);
            var terminal = ui.terminal;
            await ObserveStationHint("tour.R01", 12);
            var examples = terminal.gridContent.GetComponentsInChildren<UiFishTileView>();
            Check(terminal.DemoCatalog && examples.Length == 2 &&
                examples.Any(tile => tile.species == TerminalView.DemoSpecies && tile.count.text == "25") &&
                examples.Any(tile => tile.species == "Lanternfish" && tile.count.text == "15"),
                "exactly two local example species with stock 25 and 15");
            terminal.OpenCard(TerminalView.DemoSpecies);
            Check(!terminal.cardPage.gameObject.activeInHierarchy,"early card activation ignored");
            await ObserveStationHint("tour.R02", 9);
            terminal.OpenCard("Lanternfish");
            Check(!terminal.cardPage.gameObject.activeInHierarchy,"other card cannot skip required walk");
            var target = terminal.DemoTile.GetComponent<Button>();
            await Wait(() => target.IsInteractable(), 3);
            await ClickStationControl(target);
            foreach (var id in new[] {"tour.R03", "tour.R04", "tour.R05", "tour.R06", "tour.R07", "tour.R08", "tour.R09"})
            {
                await ObserveStationHint(id, 10);
                terminal.backButton.onClick.Invoke();
                terminal.quantitySlider.value = 19;
                Check(terminal.cardPage.gameObject.activeInHierarchy && terminal.DemoQuantity == 5,
                    "timed page retained its stock and sample quantity " + id);
            }
            await ObserveStationHint("tour.R10", 10);
            await Wait(() => terminal.increment.IsInteractable(), 3);
            await ClickStationControl(terminal.increment);
            await ObserveStationHint("tour.R11", 8);
            Check(terminal.DemoQuantity == 6, "real button changed example quantity");
            await LeaveDeferredMonitor();
            await ApproachStation(ShipConsoleKind.Reservoir);
            await ObserveStationHint("tour.R11", 8);
            Check(terminal.DemoQuantity == 6 && terminal.cardPage.gameObject.activeInHierarchy,
                "returning restored the local card and selected quantity");
            await Wait(() => terminal.backButton.IsInteractable(), 3);
            await ClickStationControl(terminal.backButton);
            await Wait(() => ui.Tutorial.Done("tour.stock") && terminal.DemoCatalog && terminal.catalogPage.gameObject.activeInHierarchy, 8);
            Check(world.View.tank.Count == stock && world.View.reservoirSelectionRevision == revision &&
                world.View.offeringPoints == food && world.View.Treasury.Equals(wallet) && !ui.CommandPending,
                "example left stock, selection, wallet and satiety unchanged");
            Check(terminal.TutorialFishTile(), "examples remain on this diver's monitor until departure");
            terminal.OpenCard("Lanternfish");
            Check(terminal.quantitySlider.maxValue == 15, "independent second example uses its actual example stock");
            terminal.quantitySlider.value = 3;
            await LeaveDeferredMonitor();
            await ApproachStation(ShipConsoleKind.Reservoir);
            Check(terminal.cardPage.gameObject.activeInHierarchy && terminal.DemoQuantity == 3 && terminal.quantitySlider.maxValue == 15,
                "free example page and its personal quantity survived reopening");
            Photo("station-persistent-catalog");
            await LeaveDeferredMonitor();
            var glass = Nereid.NereidReservoirGlass.Surface;
            var center = glass.bounds.center;
            diver.Teleport(center + Vector3.up + glass.transform.right * .7f);
            await Wait(() =>
            {
                diver.LookAtConsole(center);
                return ui.Tutorial.VisibleId == "tour.floor";
            }, 10);
            Photo("station-reservoir-floor");
            await Wait(() => ui.Tutorial.Done("tour.floor"), 18);

            await ApproachStation(ShipConsoleKind.SkillTree);
            await ObserveStationHint("tour.U01", 10);
            ui.skills.TutorialCategory("team").GetComponent<Button>().onClick.Invoke();
            Check(ui.skills.TutorialCategory("personal"), "early skill category click ignored");
            await ObserveStationHint("tour.U02", 8);
            await ClickStationControl(ui.skills.TutorialCategory("personal").GetComponent<Button>());
            await ObserveStationHint("tour.U03", 9);
            await ObserveStationHint("tour.U04.back", 10);
            await ClickStationControl(ui.skills.hubBack);
            await ObserveStationHint("tour.U04", 9);
            await ClickStationControl(ui.skills.TutorialCategory("team").GetComponent<Button>());
            await ObserveStationHint("tour.U05", 9);
            await ObserveStationHint("tour.U06", 10);
            await ClickStationControl(ui.skills.TutorialCategory("technology").GetComponent<Button>());
            await ObserveStationHint("tour.U07", 9);
            await Wait(() => ui.Tutorial.Done("tour.skills"), 15);
            Check(world.View.Treasury.Equals(wallet) && (world.LocalProgress.skills?.Count ?? 0) == personalRank &&
                world.View.teamSkills.Count == teamRank, "no skill purchase during walkthrough");

            await ApproachStation(ShipConsoleKind.Depths);
            foreach (var id in new[] {"tour.N01", "tour.N02", "tour.N03", "tour.N04"})
            {
                await ObserveStationHint(id, 10);
                terminal.diveButton.onClick.Invoke();
                Check(world.CurrentDepth == depth && world.TravelRemaining <= 0, "route stays read-only " + id);
            }
            await Wait(() => ui.Tutorial.Done("tour.depths"), 18);
            await ApproachStation(ShipConsoleKind.Feed);
            await ObserveStationHint("tour.feed", 10);
            await Wait(() => ui.Tutorial.StationsRead, 16);
            Check(!world.FeedingRoute.active && !world.ProcessingRoute.active, "all stations read, neither route was launched");
            await LeaveDeferredMonitor();
        }
    }
}
#endif
