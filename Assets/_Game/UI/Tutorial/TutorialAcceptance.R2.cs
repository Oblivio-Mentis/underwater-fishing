#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Raid.Nereid;
using UnityEngine;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable R2CampaignProof()
        {
            await ShipOnboardingProof();
            await R2CatchAndShipProof();
            var chamber = NereidAirlock.Active;
            await R2ReturnToCabin();
            await Wait(()=>ui.Tutorial.Done("practice.return") && world.Team.tutorialStockReady,15);
            Check(world.Team.ReservoirCount >= 2 && !world.Team.firstFeedingClockStarted,"two actual deliveries on the safe trip");
            await R2ProcessOneProof();
            await Wait(()=>ui.Tutorial.Done("tour.pipe") && world.Team.tutorialProcessingReleased,100);
            await Wait(()=>ui.Tutorial.Done("H.Window") && world.Team.tutorialSecondExitReady,90);
            float before = world.Team.dayElapsed;
            world.CheckWaitingDay(world.Team.dayMaxTime+60);
            Check(!world.Team.firstFeedingClockStarted && world.Team.dayElapsed==before,"second briefing keeps both deadlines frozen");
            await CycleAirlock(chamber,true);
            diver.Teleport(chamber.PassagePoint(true,false));
            await Wait(()=>world.Team.firstFeedingClockStarted && world.Team.dayElapsed>before,12);
            await R2SecondHaulProof();
            await R2ReturnAndFeed();
        }

        async Awaitable R2ReturnToCabin()
        {
            var chamber = NereidAirlock.Active;
            if (world.Airlock.Phase == AirlockPhase.InnerOpen) await CycleAirlock(chamber,true);
            diver.Teleport(chamber.PassagePoint(true, true));
            await Delay(.35f);
            await CycleAirlock(chamber,false);
            diver.Teleport(chamber.PassagePoint(false,false));
        }

        async Awaitable R2ReturnAndFeed()
        {
            await R2ReturnToCabin();
            await Wait(()=>ui.Tutorial.Done("practice.secondReturn"),15);
            await R2FeedProof();
            await Wait(()=>ui.Tutorial.Done("tour.feedpipe"),75);
            Check(world.Team.tutorialFed && world.Team.firstFeedingClockStarted,"normal cycle after actual feeding and correct pipe");
        }
    }
}
#endif
