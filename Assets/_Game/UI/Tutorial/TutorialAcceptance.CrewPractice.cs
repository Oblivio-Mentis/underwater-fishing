#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.IO;
using System.Linq;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        // Stage only the contact. Removing the remora still needs a second diver's
        // server-validated harpoon hit and a successful pull on the attached line.
        internal int StageTutorialRemora(DiverMotor victim, DiverMotor rescuer)
        {
            var site = TrialSite(DefenseSpecies.Remora, 2);
            victim.Teleport(site);
            rescuer.Teleport(site + Vector3.right * 3);
            Physics.SyncTransforms();
            var actor = SpawnOceanPredator(defenseTuning.For(DefenseSpecies.Remora), CaptiveChest(victim) + Vector3.forward * 1.5f);
            if (!TryCapture(actor, victim)) return 0;
            SetPose(actor, AttackerPose.Latch, 0);
            SetFaceLatch(actor, victim);
            PublishAttackers();
            return actor.data.id;
        }
    }
}

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable CrewPracticeProof()
        {
            string shared = Arg("-tut-shared");
            Directory.CreateDirectory(shared);
            await Wait(() => world.TutorialProfileReceived && ui.Context.Players.Count == 2, 120);
            Check(world.View.shipOnboardingReleased && !ui.Tutorial.MandatoryTour, "migrated or seeded shared campaign ready");
            if (!world.IsServerInitialized) { await CrewPracticePeer(shared); return; }

            var peer = DiverMotor.ServerDivers.Single(d => d && !d.IsOwner);
            var team = world.Team;
            await Wait(()=>world.ProgressKey(peer)!=null,15);
            var peerProfile = team.Player(world.ProgressKey(peer));
            Check(peerProfile != null && !ui.Tutorial.Done("practice.flood") && !ui.Tutorial.Done("practice.blocked") &&
                !peerProfile.tutorialSteps.Contains("practice.dispatch"), "distinct fresh personal receipts");
            var chamber = NereidAirlock.Active;
            var pad = chamber.GetPad(2);
            var eye = diver.GetComponentInChildren<Camera>();
            peer.Teleport(chamber.transform.TransformPoint(new Vector3(0, 1, 0)));
            diver.Teleport(chamber.transform.TransformPoint(new Vector3(6.69f, 1, -1.62f)));
            await Wait(() =>
            {
                diver.LookAtConsole(pad.GetComponent<Collider>().bounds.center);
                return AirlockPad.Aimed(diver, eye) == pad && chamber.ValidatePress(diver, 2, eye.transform.forward, out _);
            }, 8);
            world.RequestAirlockPad(2, -eye.transform.forward);
            await Delay(.3f);
            Check(world.Airlock.Phase == AirlockPhase.InnerOpen && !ui.Tutorial.Done("practice.blocked"),
                "unrelated invalid aim does not claim a crewmate is blocking");
            pad.Press(diver);
            await Wait(() => world.Airlock.Phase == AirlockPhase.ClosingInner && ui.Tutorial.Done("practice.flood"), 5);
            Check(chamber.CrewBlockingDoor(diver, false), "crew capsule physically occupies closing inner door");
            pad.Press(diver);
            await Wait(() => ui.Tutorial.Done("practice.blocked") && ui.Tutorial.VisibleId == "airlock.obstructed", 4);
            Photo("operator-blocked");
            Check(!peerProfile.tutorialSteps.Contains("practice.pad") && !peerProfile.tutorialSteps.Contains("practice.blocked"),
                "only operator earned pad use and received obstruction notice");
            peer.Teleport(chamber.transform.TransformPoint(new Vector3(5, 1, .6f)));
            await Wait(() => world.Airlock.Phase == AirlockPhase.OuterOpen, 30);
            await Delay(.3f);
            var outside = chamber.PassagePoint(true,false);
            diver.Teleport(outside + Vector3.forward * .4f);
            peer.Teleport(outside - Vector3.forward * .4f);
            await Wait(() => ui.Tutorial.Done("practice.exit") && peerProfile.tutorialSteps.Contains("practice.exit"), 7);
            Check(!peerProfile.tutorialSteps.Contains("practice.flood"), "passenger exits through the open gate without operating it");

            diver.Teleport(NereidDeckNavigation.CrewSpawn(diver.OwnerId, Vector3.up));
            peer.Teleport(diver.transform.position + Vector3.right * 1.35f);
            peer.Trap();
            await ContextShown("Rescue.Crew",peer.transform);
            File.WriteAllText(Path.Combine(shared,"victim-trapped"),"ready");
            await Wait(() => File.Exists(Path.Combine(shared,"victim-saw-trap")), 4);
            ui.Context.Rescue.QaPressF(diver.tuning.rescueSeconds + 1.5f, true);
            await Wait(() => ui.Tutorial.Done("Rescue.Crew") && !peer.CanBeRescued, 9);
            Check(!peerProfile.tutorialSteps.Contains("Rescue.Crew"), "ordinary rescue credited to the rescuer only");

            int id = world.threats.StageTutorialRemora(peer, diver);
            Check(id > 0, "live ocean remora captured peer");
            await Wait(() => peer.RemoraOnFace && ui.Tutorial.VisibleId == "Rescue.Predator", 7);
            Photo("rescuer-remora");
            File.WriteAllText(Path.Combine(shared,"victim-latched"),"ready");
            await Wait(() => File.Exists(Path.Combine(shared,"victim-saw-mouth")), 5);
            ui.Context.Harpoon.DefenseFixtureSelect(0);
            Check(await DefenseHook(id,false), "server validated harpoon against the actual attached remora");
            await DefenseReel(id,false);
            await Wait(() => !peer.RemoraOnFace && ui.Tutorial.Done("Rescue.Predator"), 9);
            Check(!peerProfile.tutorialSteps.Contains("Rescue.Predator"), "harpoon rescue credited only to the angler");

            var control = world.container.GetComponentInChildren<CargoDispatch>();
            const long catchId = 940002501;
            Check(team.LoadCargo(new CatchItem(catchId,2,0,1,1,1,species:"Needlefish"),world.progression),
                "seeded one genuine cargo item for dispatch");
            File.WriteAllText(Path.Combine(shared,"porter"),"ready");
            var offsets = new[] {new Vector3(1.05f,-.6f,0), new Vector3(.85f,-.6f,-.72f), new Vector3(.9f,-.05f,-.45f)};
            for (int attempt=0; attempt<12 && !peerProfile.tutorialSteps.Contains("practice.dispatch"); attempt++)
            {
                peer.Teleport(control.transform.position + control.Frame.TransformDirection(offsets[attempt % offsets.Length]));
                await Delay(1.5f);
            }
            await Wait(() => team.tank.Exists(f => f.id == catchId) && File.Exists(Path.Combine(shared,"porter-receipt")), 50);
            Check(peerProfile.tutorialSteps.Contains("practice.dispatch") && !ui.Tutorial.Done("practice.dispatch"),
                "one accepted peer dispatch delivered the fish without awarding the host");
            Photo("shared-catch-delivered");
            await ApproachStation(ShipConsoleKind.Reservoir);
            var tile=ui.terminal.TutorialFishTile();
            await ClickStationControl(tile.button);
            await ClickStationControl(ui.terminal.increment);
            await Wait(()=>ui.Tutorial.Done("practice.reservoir") && !ui.CommandPending,10);
            long hostQuote=world.SelectionQuote(CatchDestination.Process);
            var stock=world.View.tank.Single(f=>f.id==catchId);
            Check(hostQuote!=0 && world.InLocalDraft(stock) && !peerProfile.reservoirDraft.Contains(catchId) &&
                !peerProfile.tutorialSteps.Contains("practice.reservoir"), "host selection is private and does not reserve shared stock");
            var reservoir=ui.Context.SelectedConsole;
            var face=reservoir.screenAnchor;
            peer.Teleport(face.position-face.forward*1.65f-Vector3.up*.6f+face.right*.72f);
            File.WriteAllText(Path.Combine(shared,"peer-plan"),"ready");
            await Wait(()=>File.Exists(Path.Combine(shared,"peer-planned")),35);
            Check(peerProfile.reservoirDraft.Contains(catchId) && peerProfile.tutorialSteps.Contains("practice.reservoir") &&
                world.SelectionQuote(CatchDestination.Process)==hostQuote && !team.tank.Single(f=>f.id==catchId).dispatchCommitted,
                "both owners selected the same available fish independently and neither launched it");
            var processor=ShipConsole.Stations.First(s=>s && s.kind==ShipConsoleKind.Process);
            peer.Teleport(processor.dispatchButton.palmContact.position-processor.screenAnchor.forward*1.52f-Vector3.up*.6f);
            File.WriteAllText(Path.Combine(shared,"peer-processor"),"ready");
            await Wait(()=>world.ProcessingRoute.active && peerProfile.tutorialSteps.Contains("practice.process"),15);
            await Wait(()=>!world.LocalProgress.reservoirDraft.Contains(catchId) &&
                world.SelectionQuote(CatchDestination.Process)==0 && ui.terminal.quantitySlider.maxValue==0 &&
                ui.terminal.quantitySlider.value==0 && ui.Tutorial.VisibleId is not ("practice.send" or "practice.card" or "practice.quantity"),8);
            Check(!ui.Tutorial.Done("practice.process") && !ui.terminal.DemoCatalog && ui.terminal.cardPage.gameObject.activeInHierarchy &&
                !ui.terminal.increment.IsInteractable(), "peer launched their own batch and host's open stock card cleared the lost selection");
            Photo("batch-taken-by-peer");
            peer.Teleport(NereidDeckNavigation.CrewSpawn(peer.OwnerId, Vector3.up));
            await ApproachStation(ShipConsoleKind.Process);
            ui.Send(WorldAction.SendProcessingDraft,hostQuote);
            await Wait(()=>!ui.CommandPending,8);
            Check(!ui.LastCommandSucceeded && ui.LastCommandReason=="changed" && !ui.Tutorial.Done("practice.process"),
                "host cannot launch the fish a second time with the stale quote");
            File.WriteAllText(Path.Combine(shared,"crew-done"),"ok");
        }

        async Awaitable CrewPracticePeer(string shared)
        {
            await Wait(() => File.Exists(Path.Combine(shared,"victim-trapped")) && diver.CanBeRescued, 80);
            Check(ui.Tutorial.Done("practice.exit") && !ui.Tutorial.Done("practice.pad"), "passenger saw exit without panel credit");
            Photo("victim-before-rescue");
            File.WriteAllText(Path.Combine(shared,"victim-saw-trap"),"ok");
            await Wait(() => File.Exists(Path.Combine(shared,"victim-latched")) && diver.RemoraOnFace, 35);
            Check(!ui.Tutorial.Done("Rescue.Crew"), "victim did not earn rescuer credit");
            Photo("victim-remora-mouth");
            File.WriteAllText(Path.Combine(shared,"victim-saw-mouth"),"ok");
            await Wait(() => !diver.RemoraOnFace && File.Exists(Path.Combine(shared,"porter")) && world.View.cargo.Count > 0, 65);
            Check(!ui.Tutorial.Done("Rescue.Predator"), "harpoon victim did not earn rescue");
            var control = world.container.GetComponentInChildren<CargoDispatch>();
            float retry = 0;
            await Wait(() =>
            {
                diver.LookAtConsole(control.transform.position);
                if (ui.PhysicalStation == null && CargoDispatch.Aimed(diver, diver.GetComponentInChildren<Camera>()) == control &&
                    Time.unscaledTime >= retry && !ui.CommandPending)
                {
                    ui.QaClickReticle();
                    retry = Time.unscaledTime + .5f;
                }
                return ui.Tutorial.Done("practice.dispatch");
            }, 26);
            Photo("porter-dispatched");
            File.WriteAllText(Path.Combine(shared,"porter-receipt"),"ok");
            await Wait(()=>File.Exists(Path.Combine(shared,"peer-plan")),65);
            var reservoir=ShipConsole.Stations.Single(s=>s && s.kind==ShipConsoleKind.Reservoir && s.gameObject.scene==diver.gameObject.scene);
            await Wait(()=>
            {
                diver.LookAtConsole(reservoir.screenAnchor.position);
                return ui.QaPointAtMonitor() && ui.Context.SelectedConsole==reservoir;
            },10);
            Check(!ui.terminal.DemoCatalog && !ui.Tutorial.Done("practice.reservoir") &&
                world.SelectionQuote(CatchDestination.Process)==0, "peer starts with an empty private draft");
            if (!ui.terminal.cardPage.gameObject.activeInHierarchy)
            {
                var tile=ui.terminal.TutorialFishTile();
                Check(tile && tile.species=="Needlefish","peer can inspect the same delivered stock");
                await ClickStationControl(tile.button);
            }
            await Wait(()=>ui.terminal.increment.IsInteractable() && ui.terminal.quantitySlider.maxValue==1,5);
            Check(ui.terminal.quantitySlider.value==0,"peer's physical card opens with no host selection");
            await ClickStationControl(ui.terminal.increment);
            await Wait(()=>!ui.CommandPending && ui.Tutorial.Done("practice.reservoir") && world.SelectionQuote(CatchDestination.Process)!=0,8);
            Photo("peer-own-draft");
            File.WriteAllText(Path.Combine(shared,"peer-planned"),"ok");
            await Wait(()=>File.Exists(Path.Combine(shared,"peer-processor")),25);
            var processor=ShipConsole.Stations.First(s=>s && s.kind==ShipConsoleKind.Process);
            await Wait(()=>
            {
                diver.LookAtConsole(processor.dispatchButton.palmContact.position);
                if(ui.PhysicalStation==processor && Time.unscaledTime>=retry)
                {
                    ui.QaClickReticle();
                    retry=Time.unscaledTime+.5f;
                }
                return ui.Tutorial.Done("practice.process");
            },12);
            await Wait(() => File.Exists(Path.Combine(shared,"crew-done")), 40);
        }
    }
}
#endif
