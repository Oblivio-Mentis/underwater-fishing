using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        readonly SyncVar<AirlockSnapshot> airlock=new(AirlockSnapshot.Dry);
        public AirlockSnapshot Airlock => airlock.Value;

        void ResetAirlock()
        {
            airlock.UpdateSettings(new SyncTypeSettings(.06f));
            outerPassage.Clear();
            returningPassage.Clear();
            airlock.Value=team.shipOnboardingReleased ? AirlockSnapshot.Dry : AirlockSnapshot.Locked;
            if(NereidAirlock.Active!=null)NereidAirlock.Active.ApplyDoors(airlock.Value);
        }

        [ServerRpc(RequireOwnership=false)]
        public void RequestAirlockPad(byte padId,Vector3 look,NetworkConnection sender=null)
        {
            var chamber=NereidAirlock.Active;
            if(team==null || !team.shipOnboardingReleased || chamber==null || sender?.FirstObject==null || transitionRemaining>0)return;
            var diver=sender.FirstObject.GetComponent<DiverMotor>();
            if(diver==null || diver.IsHelpless || look.sqrMagnitude<.95f || look.sqrMagnitude>1.05f)return;
            if(!chamber.ValidatePress(diver,padId,look,out var pad))return;
            if (pad.Sea && chamber.Contains(diver.transform.position) && !CanLeaveTutorial(diver)) return;
            var state=airlock.Value;
            if(state.Request(pad.Sea))
            {
                airlock.Value=state;
                diver.ConfirmInteraction();
                LearnTutorial(diver,pad.Sea ? "practice.flood" : "practice.drain");
                LearnTutorial(diver,"practice.pad");
            }
            else if ((state.Phase==AirlockPhase.ClosingInner && pad.Sea || state.Phase==AirlockPhase.ClosingOuter && !pad.Sea) &&
                chamber.CrewBlockingDoor(diver,state.Phase==AirlockPhase.ClosingOuter) &&
                TutorialPlayer(sender)?.tutorialSteps.Contains("practice.blocked")==false)
            {
                ShowObstructedDoor(sender);
                LearnTutorial(diver,"practice.blocked");
            }
        }

        void TickAirlock()
        {
            var chamber=NereidAirlock.Active;
            TickCrewOnboarding(chamber);
            var state=airlock.Value;
            if(chamber==null || !state.Busy)return;
            float multiplier=1/Mathf.Max(.01f,1-TeamSkillFactor(SkillLine.Airlock));
            state.Step(Time.fixedDeltaTime*multiplier,chamber.DoorOccupied(false),chamber.DoorOccupied(true));
            airlock.Value=state;
            chamber.ApplyDoors(state);
        }
    }
}
