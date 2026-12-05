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
            await StageFleetPosition(point - face.forward * (station.IsMonitor ? 1.65f : 1.52f) - Vector3.up * .60f);
            Log("approach " + kind);
            float acquiredAt = -1;
            await Wait(() =>
            {
                diver.LookAtConsole(point);
                ui.QaPointAtMonitor();
                bool acquired = ui.PhysicalStation == station && (station.IsMonitor
                    ? ui.Context.SelectedConsole == station && ui.Page == (kind == ShipConsoleKind.SkillTree ? UiPage.SkillTree : UiPage.Terminal)
                    : ui.Page == UiPage.None);
                if (!acquired) acquiredAt = -1;
                else if (acquiredAt < 0) acquiredAt = Time.unscaledTime;
                return acquiredAt >= 0 && Time.unscaledTime-acquiredAt >= .4f;
            }, 12);
        }

        async Awaitable ClickStationControl(Button control, bool hold = false)
        {
            Check(control && control.isActiveAndEnabled && control.IsInteractable(), "available control " + control?.name);
            Log("aim at " + control.name);
            await Wait(() =>
            {
                diver.LookAtConsole(UiQaProbe.ReticleTarget(control));
                ui.QaScrollReticle(0);
                return ui.QaPointsAt(control);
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
                    if (!centered || !ui.QaPointsAt(control) || ui.PhysicalStation?.kind != ShipConsoleKind.SkillTree)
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
            var treasury = world.View.Treasury;
            int depth = world.CurrentDepth;
            await ObserveStationHint("tour.inspect", 10);
            Check(world.View.tank.Count == 0 && !world.View.firstFeedingClockStarted, "A01–A03 new campaign, no fake stock or hunger");
            var visit = new[] { ShipConsoleKind.Process, ShipConsoleKind.Reservoir, ShipConsoleKind.SkillTree, ShipConsoleKind.Depths, ShipConsoleKind.Feed };
            for (int i=0; i<visit.Length; i++)
            {
                var kind=visit[(i+fleetIndex)%visit.Length];
                string key = kind switch
                {
                    ShipConsoleKind.Process => "tour.process", ShipConsoleKind.Feed => "tour.feed",
                    ShipConsoleKind.SkillTree => "tour.skills", ShipConsoleKind.Reservoir => "tour.stock", _ => "tour.depths"
                };
                await ApproachStation(kind);
                var station=ui.PhysicalStation;
                bool pressed=false, observed=false;
                float retryAt=0;
                await Wait(() =>
                {
                    if (ui.Tutorial.Done(key)) return true;
                    // The client camera follows the interpolated replicated diver. Track
                    // the physical face while reading as the owning player would.
                    var face=station.dispatchButton ? station.dispatchButton.palmContact : station.screenAnchor;
                    diver.LookAtConsole(face.position);
                    ui.QaPointAtMonitor();
                    if (ui.PhysicalStation!=station) return false;
                    if (ui.Tutorial.VisibleId=="tour.button" && station.dispatchButton && Time.unscaledTime>=retryAt)
                    {
                        pressed |= ui.QaClickReticle();
                        retryAt=Time.unscaledTime+.6f;
                    }
                    if (ui.Tutorial.VisibleId==key && !observed)
                    {
                        Photo("station-"+key);
                        if (kind==ShipConsoleKind.Reservoir)
                            Check(!ui.terminal.TutorialFishTile() && ui.terminal.emptyState.isActiveAndEnabled,
                                "A05 real empty catalog, without example catches");
                        observed=true;
                    }
                    return false;
                }, 45);
                Check(observed && (!station.dispatchButton || pressed), "A04 local explanation and physical interaction completed at "+kind);
                Check(!world.FeedingRoute.active && !world.ProcessingRoute.active &&
                    world.View.Treasury.Equals(treasury) && depth == world.CurrentDepth,
                    "inspection changed no simulation state at " + kind);
                if (fleetSize > 2 && fleetIndex < fleetSize-1)
                {
                    // The last operator waits for the proof of the closed gate. The others
                    // rotate between distinct stations and vacate their actual sight rays.
                    await FleetPark();
                    string round = "station-round-" + i;
                    FleetSignal(round);
                    for (int other=0; other<fleetSize-1; other++) await FleetWait(round,other,50);
                }
            }
            Check(ui.Tutorial.StationsRead, "all five real station receipts");
            await LeaveDeferredMonitor();
        }

        async Awaitable R2ProcessOneProof()
        {
            long catchId = await R2PlanOneProof();
            await R2DispatchOneProof(catchId);
        }

        async Awaitable<long> R2PlanOneProof()
        {
            await Wait(()=>world.View.tutorialStockReady && ui.Tutorial.Done("H.Stock"),30);
            await ApproachStation(ShipConsoleKind.Reservoir);
            var terminal=ui.terminal;
            string selectedSpecies=null;
            for (int attempt=0;attempt<4 && selectedSpecies==null;attempt++)
            {
                // A competing player's claim and the list painted on this monitor can
                // arrive on adjacent frames. Inspect the remaining real species.
                terminal.Refresh();
                var tile=terminal.TutorialFishTile();
                Check(tile,"C06 available real catch card on the physical monitor");
                string species=tile.species;
                await ClickStationControl(tile.button);
                await Wait(()=>terminal.cardPage.gameObject.activeInHierarchy && terminal.cardName.text==ReelReadout.Species(species),5);
                terminal.Refresh();
                Log("inspected "+species+" free="+world.AvailableSpecies(species).Count+" slider="+terminal.quantitySlider.maxValue);
                if (terminal.increment.IsInteractable() && world.AvailableSpecies(species).Count>0)
                    selectedSpecies=species;
                else
                {
                    await ClickStationControl(terminal.backButton);
                    await Delay(.3f);
                }
            }
            Check(selectedSpecies!=null && terminal.quantitySlider.maxValue==1,"C07 first allocation slider capped at one for available "+selectedSpecies);
            await ClickStationControl(ui.terminal.increment);
            await Wait(()=>!ui.CommandPending && ui.Tutorial.Done("practice.reservoir") && world.View.tank.Count(world.InLocalDraft)==1,10);
            var chosen=world.View.tank.Single(world.InLocalDraft);
            Photo("r2-one-real-fish");
            return chosen.id;
        }

        async Awaitable R2DispatchOneProof(long catchId)
        {
            await ApproachStation(ShipConsoleKind.Process);
            await ObserveStationHint("practice.send",8);
            Check(ui.QaClickReticle(),"C09 physical processing button accepted click");
            await Wait(()=>ui.Tutorial.Done("practice.process") && world.ProcessingRoute.active &&
                world.View.tank.Exists(f=>f.id==catchId && f.dispatchCommitted),10);
            Check(world.View.tank.Exists(f=>f.id==catchId && f.dispatchCommitted) &&
                !world.View.firstFeedingClockStarted,"C10–C12 real one-fish batch; no payment or second dive required");
        }

        async Awaitable R2FeedProof()
        {
            await Wait(()=>world.View.firstFeedingClockStarted && world.View.SecondDiveFoodReady(world.progression),15);
            await ApproachStation(ShipConsoleKind.Reservoir);
            int required=world.View.CurrentFoodRequirement(world.progression);
            long Prepared() => world.View.tank.Where(world.InLocalDraft).Sum(f=>(long)world.View.FoodValue(f,world.progression));
            while (Prepared()<required)
            {
                var tile=ui.terminal.TutorialFishTile(forFeed:true);
                Check(tile,"E02 a real feeding stock card is available");
                await ClickStationControl(tile.button);
                int revision=world.LocalDraftRevision;
                await ClickStationControl(ui.terminal.selectAll);
                await Wait(()=>!ui.CommandPending && world.LocalDraftRevision!=revision,9);
                if (Prepared()<required)
                {
                    await ApproachStation(ShipConsoleKind.Reservoir);
                    if (ui.terminal.cardPage.gameObject.activeInHierarchy)
                        await ClickStationControl(ui.terminal.backButton);
                    await Wait(()=>ui.terminal.catalogPage.gameObject.activeInHierarchy,8);
                }
            }
            await ApproachStation(ShipConsoleKind.Feed);
            if (world.IsServerInitialized && world.View.gamePhase==GameCyclePhase.Day)
                world.CheckWaitingDay(world.View.dayMaxTime);
            await Wait(()=>world.View.gamePhase==GameCyclePhase.Feeding && world.View.feedingStartRemaining>0,15);
            Check(ui.QaClickReticle(),"E03 used real feeding button while hunger window open");
            await Wait(()=>world.FeedingRoute.active && world.View.tutorialFed,8);
            Photo("r2-feed-dispatch");
        }
    }
}
#endif
