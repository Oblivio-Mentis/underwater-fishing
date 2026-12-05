#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.IO;
using System.Linq;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        internal void CheckWaitingDay(float duration) => TickAdaptiveFeeding(duration);
    }
}

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable ShipOnboardingProof()
        {
            await Wait(()=>world.TutorialProfileReceived,20);
            int participants=mode=="tut02-fleet" ? int.Parse(Arg("-tut-count")) : 1;
            await Wait(()=>ui.Context.Players.Count==participants,135);
            var team=world.Team;
            var chamber=NereidAirlock.Active;
            await Delay(1.3f);
            Photo("initial-hud");
            Check(!team.shipOnboardingReleased && !team.firstFeedingClockStarted &&
                world.Airlock.Phase==AirlockPhase.OnboardingLocked,"A01 A03 physical onboarding lock");
            float elapsed=team.dayElapsed, deadline=team.dayMaxTime;
            world.CheckWaitingDay(deadline+60);
            Check(team.dayElapsed==elapsed && team.dayMaxTime==deadline && team.gamePhase==GameCyclePhase.Day,
                "A02 server feeding tick past full day leaves timers and phase intact");
            for(byte id=0;id<4;id++)world.RequestAirlockPad(id,diver.AimDirection);
            world.ReadTutorialStep("H05");
            world.ReadTutorialStep("tour.hud");
            await Delay(.7f);
            Check(!ui.Tutorial.Done("H05") && world.Airlock.Inner==0 && world.Airlock.Outer==0,
                "A04 premature RPCs refused");
            var deck=diver.transform.position;
            diver.Teleport(chamber.PassagePoint(false,false));
            diver.LookAtConsole(chamber.transform.TransformPoint(new Vector3(0,2.27f,0)));
            await Delay(.8f);
            Photo("locked-door");
            var portal=chamber.PassagePoint(false,false);
            Check(Physics.Raycast(portal,chamber.transform.right,out var doorHit,1.7f,~0,QueryTriggerInteraction.Ignore) &&
                doorHit.collider.GetComponentInParent<DiverMotor>()==null,"A03 physical inner leaf intercepts the passage");
            var lockPad=chamber.GetPad(2);
            // Stage a viewpoint inside the chamber to verify server refusal even for a valid button ray.
            diver.Teleport(chamber.transform.TransformPoint(new Vector3(6.69f,1,-1.62f)));
            var eye=diver.GetComponentInChildren<Camera>();
            await Wait(()=>
            {
                diver.LookAtConsole(lockPad.GetComponent<Collider>().bounds.center);
                return chamber.ValidatePress(diver,2,eye.transform.forward,out _);
            },6);
            world.RequestAirlockPad(2,eye.transform.forward);
            await Delay(.35f);
            Check(world.Airlock.Phase==AirlockPhase.OnboardingLocked && !ui.Tutorial.Done("practice.flood"),
                "A04 correctly aimed panel is rejected at the authoritative gate");
            diver.Teleport(deck);
            if (participants>1)
            {
                var station=ShipConsole.Stations.First(s=>s && s.kind==ShipConsoleKind.Feed);
                foreach(var other in DiverMotor.ServerDivers)
                    if(other && !other.IsOwner)
                        other.Teleport(station.screenAnchor.position-station.screenAnchor.forward*1.52f-Vector3.up*.6f);
            }
            await ShipStationWalk();
            Check(!ui.Tutorial.Done("H01") && !ui.Tutorial.ShowTourFeeding,"vitals wait for the airlock and feeding remains hidden");
            diver.Teleport(chamber.PassagePoint(false,false));
            await ObserveStationHint("H01",12);
            await Wait(()=>ui.Tutorial.Done("tour.hud"),45);
            Check(world.Team.Player(world.ProgressKey(diver)).ShipIntroCompleted,"H02 accepted at the airlock for this player");
            if (participants>1)
            {
                Check(!team.shipOnboardingReleased && !team.firstFeedingClockStarted,"A17 A42 unfinished peers keep doors closed");
                diver.Teleport(chamber.PassagePoint(false,false));
                diver.LookAtConsole(chamber.transform.TransformPoint(new Vector3(0,2.27f,0)));
                await Delay(.8f);
                Photo("ready-player-waiting");
                File.WriteAllText(Path.Combine(Arg("-tut-shared"),"leave"),"ok");
            }
            await Wait(()=>team.shipOnboardingReleased && world.Airlock.Phase==AirlockPhase.InnerOpen,40);
            Check(!team.firstFeedingClockStarted,"A18 released dry gate before departure");
            await CycleAirlock(chamber,true);
            Check(!team.firstFeedingClockStarted && ui.Tutorial.Done("practice.flood"),"A20 accepted flood credits operator, clock stays frozen");
            diver.Teleport(chamber.PassagePoint(true,false));
            await Wait(()=>ui.Tutorial.Done("practice.exit"),8);
            Check(!team.firstFeedingClockStarted && Mathf.Approximately(team.dayElapsed,elapsed) && !ui.Tutorial.ShowTourFeeding,
                "first sea-side passage preserves the full fishing day and hides counters");
            if(mode=="tut02-ship") await SeaPracticeProof();
        }

        async Awaitable SeaPracticeProof()
        {
            await Wait(()=>world.TutorialProfileReceived && world.View.shipOnboardingReleased,15);
            var chamber=NereidAirlock.Active;
            if (world.Airlock.Phase==AirlockPhase.InnerOpen)
            {
                await CycleAirlock(chamber,true);
                diver.Teleport(chamber.PassagePoint(true,false));
                await Wait(()=>ui.Tutorial.Done("practice.exit"),8);
            }
            await GuidedCatchProof();
            var tool=ui.Context.Harpoon;
            var control=world.container.GetComponentInChildren<CargoDispatch>();
            int count=world.Team.tank.Count;
            tool.SelectSlot(tool.FindCatchSlot(tool.LastLandedCatch));
            diver.Teleport(control.Frame.TransformPoint(new Vector3(5,1,1)));
            diver.LookAtConsole(control.Frame.position);
            await Delay(.7f);
            Photo("cage-entrance");
            foreach(var offset in new[]{new Vector3(1.12f,-.30f,-.35f),new Vector3(2.14f,-.18f,-.4f), Vector3.zero})
            {
                diver.Teleport(control.Frame.TransformPoint(offset));
                diver.LookAtConsole(control.Frame.position);
                await Delay(.4f);
                if(CargoDispatch.CanLoad(world,diver) && tool.QaPrimaryOwned()) break;
            }
            await Wait(()=>ui.Tutorial.Done("practice.cage") && world.Team.cargo.Count>0,7);
            foreach(var offset in new[]{new Vector3(1.05f,-.6f,0),new Vector3(.85f,-.6f,-.72f),new Vector3(.9f,-.05f,-.45f)})
            {
                diver.Teleport(control.transform.position+control.Frame.TransformDirection(offset));
                diver.LookAtConsole(control.transform.position);
                await Delay(.6f);
                if(CargoDispatch.CanUse(diver)) { Photo("cage-dispatch"); world.Command(WorldAction.Hoist,0); break; }
            }
            await Wait(()=>ui.Tutorial.Done("practice.dispatch") && world.Team.tank.Count>count,55);
            Check(true,"A24 personal cargo load and dispatch delivered the landed fish");
            diver.Teleport(chamber.PassagePoint(true,true));
            await Delay(.4f);
            await CycleAirlock(chamber,false);
            diver.Teleport(chamber.PassagePoint(false,false));
            await Wait(()=>ui.Tutorial.Done("practice.return"),8);
            await ApproachStation(ShipConsoleKind.Reservoir);
            var tile=ui.terminal.TutorialFishTile();
            await ClickStationControl(tile.button);
            await ClickStationControl(ui.terminal.increment);
            await Wait(()=>ui.Tutorial.Done("practice.reservoir"),8);
            Photo("real-catch-draft");
            await ApproachStation(ShipConsoleKind.Process);
            Photo("real-processor");
            Check(ui.QaClickReticle(),"A28 physical batch launch");
            await Wait(()=>ui.Tutorial.Done("practice.process"),8);
            await ObserveStationHint("Processing.Pipe",6);
            await Delay(1.05f);
            Photo("processing-pipe");
            if (mode == "tut02-ship") Check(!world.Team.firstFeedingClockStarted, "no feeding clock on dispatch");
            await Wait(()=>world.Team.tank.Count==count,world.Team.ProcessingSeconds+FishFlow.DeliverySeconds+12);
            if (mode == "tut02-ship")
            {
                await Wait(()=>world.Team.firstFeedingClockStarted && world.Team.dayElapsed > .1f && ui.Tutorial.Done("practice.processed"),8);
                await ObserveStationHint("H03",12);
                Photo("first-clock-after-payout");
                await Wait(()=>ui.Tutorial.Done("H03"),12);
                diver.Teleport(chamber.PassagePoint(true,false));
                await Delay(2f);
                Check(ui.Tutorial.VisibleId != "practice.lock.approach" && ui.Tutorial.VisibleId != "AfterProcess.Swim",
                    "no post-processing trip back to the submarine");
            }
            Check(!world.Team.Treasury.IsEmpty,"A28 processor finished and credited materials");
        }

        async Awaitable StairsProof()
        {
            await Wait(()=>world.TutorialProfileReceived,12);
            // Isolate the last destination; the separate ship walk exercises real station completion.
            foreach(var key in new[]{"tour.stock","tour.floor","tour.skills","tour.feed","tour.process"}) world.LearnTutorial(diver,key);
            var deck=NereidDeckNavigation.Active;
            var hull=NereidVessel.Active.transform;
            var foot=hull.TransformPoint(deck.bridgeStairFoot);
            var top=hull.TransformPoint(deck.bridgeStairLanding);
            var along=(top-foot).normalized;
            diver.Teleport(foot - Vector3.ProjectOnPlane(along,hull.up).normalized*2.7f + hull.up*.7f);
            await Wait(()=>ui.Tutorial.VisibleId=="tour.stairs" && Vector3.Distance(ui.Tutorial.ReviewHint.Position,foot)<1.5f,10);
            Photo("approach-stair-foot");
            diver.Teleport(Vector3.Lerp(foot,top,.38f)+hull.up*.65f);
            await Wait(()=>ui.Tutorial.VisibleId=="tour.stairs" && Vector3.Distance(ui.Tutorial.ReviewHint.Position,top)<1.5f,10);
            Photo("stair-to-landing");
            await ApproachStation(ShipConsoleKind.Depths);
            await ObserveStationHint("tour.N01",10);
            Check(true,"A06 physical staircase routes from lower deck up the flight to the navigation table");
        }

        async Awaitable ShipObserverProof()
        {
            string shared=Arg("-tut-shared");
            await Wait(()=>world.TutorialProfileReceived,20);
            var station=ShipConsole.Stations.First(s=>s && s.kind==ShipConsoleKind.Feed);
            await Wait(()=>
            {
                diver.LookAtConsole(station.dispatchButton ? station.dispatchButton.palmContact.position : station.screenAnchor.position);
                return ui.Tutorial.Done("tour.feed");
            },150);
            Check(!ui.Tutorial.Done("tour.stock") && !world.View.shipOnboardingReleased,"A05 independent peer station");
            Photo("peer-station");
            await Wait(()=>File.Exists(Path.Combine(shared,"leave")),420);
            Check(!ui.Tutorial.Done("tour.hud") && !world.View.shipOnboardingReleased,"A17 A42 peer unfinished after host tour");
            Photo("peer-waiting");
        }
    }
}
#endif
