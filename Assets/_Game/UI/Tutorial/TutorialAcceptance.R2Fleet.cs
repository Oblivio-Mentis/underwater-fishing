#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        // Only a development host explicitly launched for the fleet acceptance can
        // move a QA camera operator. Buttons, slides, doors and inventory use normal RPCs.
        static readonly bool fleetReview = FleetReviewRequested();
        static bool FleetReviewRequested()
        {
            var args = Environment.GetCommandLineArgs();
            int key = Array.IndexOf(args, "-tut-case");
            return key >= 0 && key + 1 < args.Length && args[key+1] == "tut02-r2-fleet" &&
                args.Contains("-tut-review") && args.Contains("-tut-shared") && args.Contains("-raid-save");
        }

        [ServerRpc(RequireOwnership=false)]
        internal void PlaceFleetReviewer(Vector3 position, NetworkConnection sender=null)
        {
            if (!fleetReview || sender?.IsAuthenticated != true || sender.FirstObject == null ||
                !float.IsFinite(position.sqrMagnitude)) return;
            var reviewer = sender.FirstObject.GetComponent<DiverMotor>();
            if (reviewer && !reviewer.IsDead) reviewer.Teleport(position);
        }
    }
}

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        int fleetIndex, fleetSize;
        string fleetShared;

        async Awaitable StageFleetPosition(Vector3 position)
        {
            if (mode != "tut02-r2-fleet" || world.IsServerInitialized) diver.Teleport(position);
            else
            {
                world.PlaceFleetReviewer(position);
                await Wait(()=>Vector3.Distance(diver.transform.position,position)<.85f,12);
            }
        }

        string FleetFile(string stage,int slot) => Path.Combine(fleetShared,stage+"-"+slot);
        void FleetSignal(string stage) => File.WriteAllText(FleetFile(stage,fleetIndex),"ok");
        async Awaitable FleetWait(string stage,int slot,float timeout=260)
        {
            Log("wait for "+stage+" from participant "+slot);
            await Wait(()=>File.Exists(FleetFile(stage,slot)),timeout);
        }
        async Awaitable FleetBarrier(string stage,float timeout=260)
        {
            FleetSignal(stage);
            for (int i=0;i<fleetSize;i++) await FleetWait(stage,i,timeout);
        }
        async Awaitable FleetTurn(string stage)
        {
            if (fleetIndex>0) await FleetWait(stage,fleetIndex-1);
        }

        Vector3 FleetPassage(NereidAirlock chamber,bool sea,bool inside) =>
            chamber.PassagePoint(sea,inside) + chamber.transform.forward * ((fleetIndex-(fleetSize-1)*.5f)*.84f);
        async Awaitable FleetPark()
        {
            await StageFleetPosition(NereidDeckNavigation.CrewSpawn(fleetIndex,Vector3.up));
            diver.LookAtConsole(diver.transform.position+Vector3.up*3);
        }

        async Awaitable FleetCheckpoint(string label)
        {
            if (world.IsServerInitialized)
            {
                string target=Path.Combine(fleetShared,label+".json");
                File.Copy(Arg("-raid-save"),target);
                FleetSignal(label+"-saved");
            }
            await FleetWait(label+"-saved",0,15);
        }

        // Personal receipts survive reconnect. A fish still in the shared cage or
        // pocket is reused. A missing physical catch must be replaced by real fishing.
        async Awaitable<long[]> FleetRemainingCatches()
        {
            var profile=world.LocalProgress;
            int missing=2-(profile.firstDiveDeliveredIds?.Count ?? 0);
            if (missing<=0) return Array.Empty<long>();
            if (!ui.Tutorial.Done("fish.solo")) return await R2CatchPairProof();
            var tool=ui.Context.Harpoon;
            var ids=new List<long>();
            foreach (long id in profile.firstDiveCatchIds)
            {
                if (ids.Count==missing) break;
                if (tool.FindCatchSlot(id)>=0 || world.View.cargo.Exists(f=>f.id==id)) ids.Add(id);
            }
            while (ids.Count<missing)
            {
                var fish=await HookPracticeFish(tool,FishLessonStage.None,true);
                long id=fish.CargoId;
                await FinishOrdinaryCatch(tool,fish);
                await Wait(()=>profile.firstDiveCatchIds.Contains(id),8);
                ids.Add(id);
            }
            return ids.ToArray();
        }

        async Awaitable FleetStartPanels(NereidAirlock chamber)
        {
            if (fleetIndex==fleetSize-1) await FleetWait("start-last",0);
            await ShipStationWalk();
            await FleetPark();
            FleetSignal("panels");
            if (world.IsServerInitialized)
            {
                for (int i=0;i<fleetSize-1;i++) await FleetWait("panels",i);
                Check(!world.View.shipOnboardingReleased && world.Airlock.Phase==AirlockPhase.OnboardingLocked,
                    "A07 early finishers cannot open the sea door for an unread teammate");
                Photo("r2-wait-for-final-stations");
                FleetSignal("start-last");
            }
            await FleetBarrier("panels-finished");
            await Wait(()=>world.View.shipOnboardingReleased && world.Airlock.Phase==AirlockPhase.InnerOpen,15);
            Check(!ui.Tutorial.Done("H02"),"A10 vitals lesson waits for local approach");
            await StageFleetPosition(FleetPassage(chamber,false,false));
            await Wait(()=>ui.Tutorial.Done("tour.hud"),40);
            Photo("r2-local-vitals");
            await FleetBarrier("vitals");
        }

        async Awaitable FleetShipFirstStock(NereidAirlock chamber,bool resume,float initialElapsed)
        {
            bool ashore=ui.Tutorial.Done("practice.return");
            if (!ashore) FleetSignal("active-angler");
            await FleetBarrier("first-crew");
            int operatorSlot=Enumerable.Range(0,fleetSize).First(i=>File.Exists(FleetFile("active-angler",i)));
            if (!ashore) await StageFleetPosition(FleetPassage(chamber,true,true));
            await FleetBarrier("in-chamber");
            if (fleetIndex==operatorSlot) await CycleAirlock(chamber,true);
            await Wait(()=>world.Airlock.Phase==AirlockPhase.OuterOpen,45);
            if (!ashore)
            {
                await StageFleetPosition(FleetPassage(chamber,true,true));
                await Delay(.5f);
                await StageFleetPosition(FleetPassage(chamber,true,false));
                await Wait(()=>ui.Tutorial.Done("practice.exit"),12);
            }
            await FleetBarrier("first-sea");
            if (!resume) await FleetCheckpoint("first-sea");
            await FleetTurn("caught");
            if (!resume) Check(!ui.Tutorial.Done("practice.catch2"),"another angler did not credit this owner");
            long[] catches=resume ? await FleetRemainingCatches() : await R2CatchPairProof();
            Check(catches.Distinct().Count()==catches.Length && ui.Tutorial.Done("practice.catch2"),
                "B05 two genuinely landed IDs for this owner");
            if (!ashore) await StageFleetPosition(FleetPassage(chamber,true,false));
            FleetSignal("caught");
            await FleetWait("caught",fleetSize-1);
            await FleetTurn("loaded");
            foreach (long id in catches) await R2LoadFishProof(id);
            if (!ashore) await StageFleetPosition(FleetPassage(chamber,true,false));
            FleetSignal("loaded");
            await FleetBarrier("cargo-ready");
            if (fleetIndex==operatorSlot)
            {
                if (!resume) Check(world.View.cargo.Count==2*fleetSize && world.View.tank.Count==0,
                    "B09 one genuinely mixed shared cage, no stock credited in advance");
                if (world.View.cargo.Count>0) await R2DispatchProof();
            }
            await R2WaitForFirstDelivery();
            await Wait(()=>world.View.tank.Count>=2*fleetSize,45);
            Check(world.View.dayElapsed==initialElapsed && !world.View.firstFeedingClockStarted,
                "B11 entire first shared trip leaves hunger frozen");
            if (!ashore) await StageFleetPosition(FleetPassage(chamber,true,true));
            await FleetBarrier("return-chamber");
            if (fleetIndex==operatorSlot) await CycleAirlock(chamber,false);
            await Wait(()=>world.Airlock.Phase==AirlockPhase.InnerOpen,45);
            if (!ashore) await StageFleetPosition(FleetPassage(chamber,false,false));
            await Wait(()=>ui.Tutorial.Done("practice.return"),12);
            await FleetPark();
        }

        async Awaitable R2FleetProof()
        {
            fleetIndex = int.Parse(Arg("-tut-index"));
            fleetSize = int.Parse(Arg("-tut-count"));
            fleetShared = Arg("-tut-shared");
            Check(fleetSize is >=2 and <=4 && fleetIndex>=0 && fleetIndex<fleetSize &&
                (fleetIndex==0)==world.IsServerInitialized,"unique LAN host and valid participant slot");
            Directory.CreateDirectory(fleetShared);
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=30;
            await Wait(()=>world.TutorialProfileReceived && ui.Context.Players.Count==fleetSize,150);
            var chamber=NereidAirlock.Active;
            float initialElapsed=world.View.dayElapsed;
            bool resume=Arg("-tut-resume")!=null;
            Check(world.View.r2Tutorial && !world.View.firstFeedingClockStarted &&
                (resume ? ui.Tutorial.Done("practice.exit") : !world.View.shipOnboardingReleased),
                resume ? "restored the real personal first-exit receipt" : "fresh crew sees locked first campaign and inactive hunger");
            await FleetPark();
            await FleetBarrier("present");
            if (!resume) await FleetStartPanels(chamber);
            if (!world.View.tutorialStockReady) await FleetShipFirstStock(chamber,resume,initialElapsed);
            await Wait(()=>ui.Tutorial.Done("H.Stock"),30);
            Check((resume ? world.View.ReservoirCount>=fleetSize : world.View.ReservoirCount==2*fleetSize) &&
                world.View.ReservoirCapacity(world.progression)==24,"C03 genuine shared starting reservoir stock");
            Photo("r2-stock-"+world.View.ReservoirCount);
            await FleetBarrier("stock-read");
            await FleetCheckpoint("first-stock");
            await FleetTurn("planned");
            long selected = ui.Tutorial.Done("practice.process") ? 0 : await R2PlanOneProof();
            await FleetPark();
            FleetSignal("planned");
            await FleetWait("planned",fleetSize-1);
            if (world.IsServerInitialized)
            {
                var operators=DiverMotor.ServerDivers.Where(p=>p && p.gameObject.scene==diver.gameObject.scene)
                    .Select(p=>world.Team.Player(world.ProgressKey(p))).ToArray();
                var current=operators.Where(p=>!p.tutorialSteps.Contains("practice.process")).ToArray();
                var ids=current.Select(p=>p.reservoirDraft.Single()).ToArray();
                Check(operators.Length==fleetSize && ids.Distinct().Count()==current.Length && (resume || !world.ProcessingRoute.active),
                    "C07–C08 each outstanding personal selection reserves a distinct real catch");
                FleetSignal("claims-checked");
            }
            await FleetWait("claims-checked",0);
            await FleetTurn("confirmed");
            if (selected!=0) await R2DispatchOneProof(selected);
            else if (!ui.Tutorial.Done("tour.pipe")) await ApproachStation(ShipConsoleKind.Process);
            await Wait(()=>ui.Tutorial.Done("tour.pipe"),85);
            Photo("r2-personal-processing");
            if (!resume && fleetIndex<fleetSize-1)
                Check(!world.View.tutorialProcessingReleased && !world.View.firstFeedingClockStarted,
                    "C13 own pipe lesson cannot release a teammate's processor barrier");
            await FleetPark();
            FleetSignal("confirmed");
            await FleetBarrier("read-processing");
            await Wait(()=>world.View.tutorialProcessingReleased && ui.Tutorial.Done("H.Window"),90);
            Check(!world.View.firstFeedingClockStarted && world.View.dayElapsed==initialElapsed,
                "D05 each participant read the full hunger window before any elapsed time");
            Photo("r2-full-hud-before-exit");
            await FleetBarrier("window-read");
            await Wait(()=>world.View.tutorialSecondExitReady,15);
            await StageFleetPosition(FleetPassage(chamber,true,true));
            await FleetBarrier("ready-for-second");
            if (world.IsServerInitialized) await CycleAirlock(chamber,true);
            await Wait(()=>world.Airlock.Phase==AirlockPhase.OuterOpen,45);
            await StageFleetPosition(FleetPassage(chamber,true,true));
            await Delay(.55f);
            if (fleetIndex!=0) await FleetWait("clock-started",0);
            Check(fleetIndex!=0 || !world.View.firstFeedingClockStarted,"D06 opening the outer leaf alone does not start hunger");
            await StageFleetPosition(FleetPassage(chamber,true,false));
            await Wait(()=>world.View.firstFeedingClockStarted && world.View.dayElapsed>.05f,12);
            if (fleetIndex==0) FleetSignal("clock-started");
            await FleetBarrier("second-sea");
            float observed=world.View.dayElapsed;
            await Wait(()=>world.View.dayElapsed>observed+.1f,8);
            Check(world.View.firstFeedingClockStarted,"D07 late peer exits share the same running clock");
            Photo("r2-second-dive");
            if (world.IsServerInitialized)
            {
                await R2SecondHaulProof();
                FleetSignal("food-delivered");
            }
            else
            {
                // A safe early return is possible while another angler still fishes.
                await StageFleetPosition(FleetPassage(chamber,true,true));
                FleetSignal("early-return");
                if (fleetIndex==1)
                {
                    for (int i=1;i<fleetSize;i++) await FleetWait("early-return",i);
                    await CycleAirlock(chamber,false);
                }
                await Wait(()=>world.Airlock.Phase==AirlockPhase.InnerOpen,45);
                await StageFleetPosition(FleetPassage(chamber,false,false));
                await FleetPark();
                FleetSignal("teammate-aboard");
            }
            await FleetWait("food-delivered",0);
            await Wait(()=>world.View.SecondDiveFoodReady(world.progression),15);
            for (int i=1;i<fleetSize;i++) await FleetWait("teammate-aboard",i);
            if (fleetIndex==1) await CycleAirlock(chamber,true);
            if (fleetIndex<=1)
            {
                await Wait(()=>world.Airlock.Phase==AirlockPhase.OuterOpen,45);
                await StageFleetPosition(FleetPassage(chamber,true,true));
                FleetSignal("last-return");
                if (world.IsServerInitialized)
                {
                    await FleetWait("last-return",1);
                    await Delay(.5f);
                    await CycleAirlock(chamber,false);
                }
                await Wait(()=>world.Airlock.Phase==AirlockPhase.InnerOpen,45);
                await StageFleetPosition(FleetPassage(chamber,false,false));
                await FleetPark();
            }
            await Wait(()=>ui.Tutorial.Done("practice.secondReturn"),15);
            await FleetBarrier("meal-ready");
            if (world.IsServerInitialized)
            {
                await R2FeedProof();
                await Wait(()=>ui.Tutorial.Done("tour.feedpipe"),75);
                await FleetPark();
            }
            else
            {
                await Wait(()=>world.View.tutorialFed,100);
                Check(!ui.Tutorial.Done("practice.feed") && !diver.TutorialControlsLook,
                    "E05 teammate's launch did not operate or turn this distant owner");
                await FleetWait("feed-observed",fleetIndex-1,160);
                await ApproachStation(ShipConsoleKind.Feed);
                await Wait(()=>ui.Tutorial.Done("tour.feedpipe"),75);
                Check(!ui.Tutorial.Done("practice.feed"),"crew member saw their local pipe without spending a second ration");
                Photo("r2-peer-feed-pipe");
                await FleetPark();
            }
            FleetSignal("feed-observed");
            await FleetBarrier("all-fed");
            if (world.IsServerInitialized)
                Check(world.Team.players.Count(p=>p.tutorialSteps.Contains("practice.feed"))==1 &&
                    world.Team.players.Count(p=>p.tutorialSteps.Contains("tour.feedpipe"))==fleetSize,
                    "one real feeding transaction, every owner completed the route explanation");
            await FleetBarrier("passed");
            if (world.IsServerInitialized) await Delay(1.5f);
        }
    }
}
#endif
