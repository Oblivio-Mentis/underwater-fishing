using FishNet.Object.Synchronizing;
using UnityEngine;

namespace Raid
{
    public sealed partial class DiverMotor
    {
        int raidCaptive;
        double raidCaptureSafeUntil;
        readonly SyncVar<int> raidGripView=new();
        readonly SyncVar<double> raidGripStartedAt=new();
        readonly SyncVar<int> raidBreakSequence=new();
        readonly SyncVar<byte> oceanGripView=new();
        int seenRaidBreak;
        float raidBreakAt=-10;
        internal int RaidCaptive=>raidCaptive;
        internal int RaidGripVisual=>Mathf.Abs(raidGripView.Value);
        internal bool CanBreakRaidGrip=>raidGripView.Value<0;
        internal bool CanBeRaidCaptive=>raidCaptive==0 && Time.timeAsDouble>=raidCaptureSafeUntil;
        internal bool RemoraOnFace=>oceanGripView.Value==(byte)DefenseSpecies.Remora+1;
        internal bool ThiefHolding=>oceanGripView.Value==(byte)DefenseSpecies.Thief+1;
        RemoraMouthView mouthView;

        void PresentRemoraMouth()
        {
            bool visible=RemoraOnFace && !IsDead;
            if(!mouthView && visible)mouthView=RemoraMouthView.Attach(_camera.transform);
            if(mouthView)mouthView.gameObject.SetActive(visible);
        }

        void ResetRaidGrip()
        {
            raidCaptive=0;
            raidCaptureSafeUntil=0;
            raidGripView.Value=0;
            raidGripStartedAt.Value=0;
            raidBreakSequence.Value=0;
            oceanGripView.Value=0;
        }

        internal bool BeginRaidCarry(int id,bool solo,double startedAt,byte oceanGrip=0)
        {
            if(!IsServerInitialized || IsDead || IsInside || IsHelpless || IsTrapped || !CanBeRaidCaptive || id<=0)return false;
            raidCaptive=id;
            raidGripStartedAt.Value=startedAt;
            oceanGripView.Value=oceanGrip;
            raidGripView.Value=solo?-id:id;
            return true;
        }

        internal void EndRaidCarry(int id)
        {
            if(raidCaptive!=id)return;
            raidCaptive=0;
            raidGripView.Value=0;
            oceanGripView.Value=0;
            raidCaptureSafeUntil=Time.timeAsDouble+6;
        }

        internal void PresentRaidBreak(Vector3 away)
        {
            if(!IsServerInitialized)return;
            ApplyTetherMotion(away*.55f);
            swimVelocity=away*3.2f;
            PresentRaidReleasePose();
        }

        internal void PresentRaidReleasePose() { if(IsServerInitialized)raidBreakSequence.Value++; }

        internal void ConsumeBySquid()
        {
            if(IsServerInitialized && !IsDead)BeginDeath(true);
        }

        internal void DamageFromFaceLatch(float amount)
        {
            if(!IsServerInitialized || IsDead || !Finite(amount) || amount<=0)return;
            var state=_state.Value;
            state.Health=Mathf.Max(0,state.Health-amount*(1-Mathf.Clamp(Personal(SkillLine.Armor),0,.70f)));
            _state.Value=state;
            if(state.Health<=0)BeginDeath(false);
        }

        internal void TakePredatorImpact(float damage,Vector3 launch)
        {
            if(!IsServerInitialized || IsDead || IsInside)return;
            BeginBlastImpulse(launch);
            TakeRigImpact(damage);
        }

        internal bool RaidStrugglePose(out float brace,out float push)
        {
            if(seenRaidBreak!=raidBreakSequence.Value)
            {
                seenRaidBreak=raidBreakSequence.Value;
                raidBreakAt=Time.unscaledTime;
            }
            bool caught=RaidGripVisual!=0;
            float progress=0;
            if(caught && TryGetComponent<RescueTool>(out var rescue) && rescue.DisplayTargetOwnerId==OwnerId)
                progress=rescue.DisplayProgress;
            var director=ThreatDirector.Instance;
            float held=caught && director && director.defenseTuning
                ?Mathf.Clamp01((float)(director.DefenseClock-raidGripStartedAt.Value)/director.defenseTuning.squidMinimumPullSeconds):0;
            brace=caught?Mathf.Lerp(.22f,1,Mathf.Max(.66f*held,progress)):0;
            float t=Mathf.Clamp01((Time.unscaledTime-raidBreakAt)/.58f);
            push=t<1?Mathf.SmoothStep(0,1,t/.18f)*(1-Mathf.SmoothStep(0,1,(t-.20f)/.8f)):0;
            return caught || push>.001f;
        }

        internal static void RaidStruggleTorso(float brace,float kick,out Vector3 offset,out Quaternion pose)
        {
            float strain=Mathf.Sin(Time.time*10.9f);
            offset=new Vector3(0,.08f*brace,.12f*kick);
            pose=Quaternion.Euler(13-27*kick+strain*6,5*strain,17*strain*(.65f+.33f*brace));
        }
    }
}
