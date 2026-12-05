#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using Raid.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Raid
{
    public sealed partial class FishingTrial
    {
        IEnumerator ChooseReservoirRoutes(long[] catches,bool exerciseFeeder=false)
        {
            var ui=UiRoot.Instance;
            Phase("Select multiple species at the aquarium; dispatch only at a physical switch");
            var terminal = ShipConsole.Stations.First(s => s.kind == ShipConsoleKind.Reservoir);
            var processor = ShipConsole.Stations.First(s => s.kind == ShipConsoleKind.Process);
            var feeder = ShipConsole.Stations.First(s => s.kind == ShipConsoleKind.Feed);
            var before = world.Team.Treasury;
            IEnumerator Approach(ShipConsole station)
            {
                var face = station.screenAnchor;
                Vector3 contact = station.dispatchButton && station.dispatchButton.palmContact
                    ? station.dispatchButton.palmContact.position : face.position;
                float distance = station.IsMonitor ? 1.65f : 1.52f;
                host.Motor.Teleport(contact - face.forward * distance - Vector3.up * .60f);
                yield return Wait(() => {
                    host.Motor.LookAtConsole(contact);
                    return ShipConsole.CanUseKind(host.Motor, station.kind) &&
                        (!station.IsMonitor || ui.QaPointAtMonitor() && ui.Page == UiPage.Terminal);
                }, 7, "Could not reach the " + station.kind + " console.");
                yield return Pause(.4f);
            }

            IEnumerator AddOne(string species)
            {
                if (ui.GetComponentsInChildren<UiReticleSlider>().Any()) yield return ClickReservoirControl("Back");
                yield return ClickReservoirControl(species, tile: true);
                int revision = world.Team.reservoirSelectionRevision;
                yield return ClickReservoirControl("Increase quantity");
                yield return Wait(() => world.Team.reservoirSelectionRevision != revision && !ui.CommandPending,
                    6, "The monitor did not save the selected quantity of " + species + ": " + ui.LastCommandReason);
            }

            yield return Approach(terminal);
            var stock = world.Team.tank.Where(f => catches.Contains(f.id)).ToArray();
            Require(stock.Length == 4, "Expected four delivered catches.");
            yield return AddOne(stock[3].species);
            long obsolete = world.SelectionQuote(CatchDestination.Process);
            yield return AddOne(stock[0].species);
            yield return Shot("reservoir-selected.png");
            var batch = world.Team.tank.Where(f => FishRouteQuote.IsDraft(f)).ToArray();
            Require(batch.Length == 2 && !world.FishRoute.active && world.Team.Treasury.Equals(before),
                "Moving the sliders must only mark fish.");
            var projection = world.Team.PublicView();
            foreach (var fish in batch) projection.CreditProcessedCatch(fish.id, world.progression, out _);
            yield return Approach(processor);
            ui.Send(WorldAction.SendProcessingDraft, obsolete);
            yield return Wait(() => !ui.CommandPending, 5, "No reply to the stale physical quote.");
            Require(!ui.LastCommandSucceeded && ui.LastCommandReason == "changed" && !world.FishRoute.active,
                "The processor accepted a stale batch.");
            int processPresses = ReadClient().processingPresses;
            Require(ui.QaClickReticle(), "The processing switch did not accept LMB.");
            yield return Wait(() => world.FishRoute.active && !world.FishRoute.feeding &&
                batch.All(f => f.dispatchCommitted && f.destination == CatchDestination.Process), 6,
                "The processor did not commit the shared batch.");
            yield return Wait(() => ReadClient()?.processingPresses == processPresses + 1, 5, "Remote processor press missing.");
            yield return Wait(() => !world.ProcessingRoute.active && batch.All(f => world.Team.tank.All(x => x.id != f.id)),
                batch.Length * (world.Team.ProcessingSeconds + FishFlow.DeliverySeconds + 2),
                "A marked fish failed to reach the processor.");
            Require(world.Team.Treasury.Equals(projection.Treasury), "The processor credited the wrong amount.");
            Check("Processor took the complete selected batch; a stale selection was rejected.");

            yield return Approach(terminal);
            var retained = world.Team.tank.Where(f => catches.Contains(f.id)).ToArray();
            Require(retained.Length == 2, "Unselected catches left the tank.");
            yield return AddOne(retained[0].species);
            if (exerciseFeeder) yield return AddOne(retained[1].species);
            var meal = world.Team.tank.Where(f => FishRouteQuote.IsDraft(f)).ToArray();
            yield return ApproachReservoirFeedingWindow();
            int cycle = world.Team.feedingCycle;
            int food = world.Team.offeringPoints + meal.Sum(f => world.Team.FoodValue(f, world.progression));
            yield return Approach(feeder);
            var hardware = feeder.GetComponent<Nereid.NereidDispatchButton>();
            var released = hardware.cap.localPosition;
            int feedPresses = ReadClient().feedingPresses;
            Require(ui.QaClickReticle(), "The feeding switch did not accept LMB.");
            yield return Wait(() => world.FishRoute.active && world.FishRoute.feeding && meal.All(f =>
                f.dispatchCommitted && f.destination == CatchDestination.Feed), 5, "The feeding switch lost part of the batch.");
            yield return Wait(() => ReadClient()?.feedingPresses == feedPresses + 1 && hardware.cap.localPosition == released,
                5, "The remote feeding switch did not reset.");
            yield return Wait(() => world.Team.feedingCycle == cycle + 1 && world.Team.gamePhase == GameCyclePhase.Night, 40,
                "The meal was not recorded after the pipe drained.");
            Require(world.Team.feedingHistory.Last().actualFed == food && world.Team.Treasury.Equals(projection.Treasury),
                "Feeding altered the wrong balance.");
            Check("The feeder consumed the same neutral selection and the remote peer saw the physical press.");
            yield return ReservoirDawn();
        }

        IEnumerator ApproachReservoirFeedingWindow()
        {
            var team=world.Team;
            if(team.gamePhase==GameCyclePhase.Night)yield return ReservoirDawn();
            // Advance the QA clock. The authoritative tick opens the gameplay window and replicates it to the monitor.
            if(team.gamePhase==GameCyclePhase.Day)team.dayElapsed=team.dayMaxTime;
            yield return Wait(()=>world.View.gamePhase==GameCyclePhase.Feeding && !world.View.feedingStarted &&
                world.View.feedingStartRemaining>0,5,"The aquarium did not receive an open feeding window.");
        }
        IEnumerator ReservoirDawn()
        {
            world.Team.nightRemaining=.05f;
            yield return Wait(()=>world.Team.gamePhase==GameCyclePhase.Day && world.View.gamePhase==GameCyclePhase.Day,
                5,"The crew and wild fish were not returned to daylight.");
        }
        IEnumerator ClickReservoirControl(string name, bool tile = false)
        {
            var ui=UiRoot.Instance;
            yield return Wait(()=>
            {
                // Catalog tiles are pooled. Resolve the visible species on each attempt.
                var control = tile
                    ? ui.GetComponentsInChildren<UiFishTileView>().FirstOrDefault(view => view.species == name)?.button
                    : ui.GetComponentsInChildren<Button>().FirstOrDefault(button => button.name == name && button.interactable);
                if(!control)return false;
                var rect=(RectTransform)control.transform;
                var list=control.GetComponentInParent<ScrollRect>();
                if(list)
                {
                    Canvas.ForceUpdateCanvases();
                    float overflow=list.content.rect.height-list.viewport.rect.height;
                    if(overflow>0)
                    {
                        float depth=list.content.rect.yMax-list.content.InverseTransformPoint(rect.TransformPoint(rect.rect.center)).y;
                        list.StopMovement();
                        list.verticalNormalizedPosition=1-Mathf.Clamp01((depth-list.viewport.rect.height*.5f)/overflow);
                        Canvas.ForceUpdateCanvases();
                    }
                }
                host.Motor.LookAtConsole(UiQaProbe.ReticleTarget(control));
                ui.QaScrollReticle(0);
                return ui.ReticleControl==control.name;
            },5,"The owned camera could not centre the physical reticle on "+name);
            Require(ui.QaClickReticle(),"The real reticle could not activate "+name);
        }
    }
}
#endif
