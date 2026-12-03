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
        internal int RaidReleaseSequence => raidBreakSequence.Value;
        readonly SyncVar<byte> oceanGripView=new();
        int seenRaidBreak;
        float raidBreakAt=-10;
        int cameraGrip;
        Vector2 gripLook, gripLookSmoothed, gripCenter;
        bool gripAimed;
        internal int RaidCaptive=>raidCaptive;
        internal int RaidGripVisual=>Mathf.Abs(raidGripView.Value);
        internal bool CanBreakRaidGrip=>raidGripView.Value<0;
        internal bool CanBeRaidCaptive=>raidCaptive==0 && Time.timeAsDouble>=raidCaptureSafeUntil;
        internal bool RemoraOnFace=>oceanGripView.Value==(byte)DefenseSpecies.Remora+1;
        internal bool ThiefHolding=>oceanGripView.Value==(byte)DefenseSpecies.Thief+1;
        internal bool HunterHolding=>oceanGripView.Value==(byte)DefenseSpecies.Stalker+1;
        int CameraGrip => RemoraOnFace ? 0 : RaidGripVisual;
        RemoraMouthView mouthView;

        void SetCameraGrip(int grip)
        {
            if(cameraGrip==grip)return;
            cameraGrip=grip;
            gripCenter=new Vector2(_yaw,_pitch);
            gripLook=gripLookSmoothed=Vector2.zero;
            gripAimed=false;
        }

        void SteerCaptiveView(Vector2 mouse)
        {
            var limits=new Vector2(Mathf.Max(1,tuning.gripLookYaw),Mathf.Max(1,tuning.gripLookPitch));
            var offset=gripLook+new Vector2(mouse.x,-mouse.y)*.65f;
            gripLook=Vector2.Scale(Vector2.ClampMagnitude(new Vector2(offset.x/limits.x,offset.y/limits.y),1),limits);
        }

        void UpdateCaptiveAim(Vector3 eye,float dt)
        {
            SetCameraGrip(CameraGrip);
            var director=ThreatDirector.Instance;
            if(cameraGrip==0 || !director || !director.TryCaptiveViewTarget(cameraGrip,out var target))return;
            var direction=target-eye;
            if(direction.sqrMagnitude<.04f)return;
            float horizontal=new Vector2(direction.x,direction.z).magnitude;
            float pitch=Mathf.Clamp(-Mathf.Atan2(direction.y,horizontal)*Mathf.Rad2Deg,-85,85);
            float yaw=horizontal>.08f ? Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg : gripCenter.x;
            if(!gripAimed)
            {
                var heading=Quaternion.Euler(_pitch,_yaw,0);
                CameraImpulse?.Hit(.031f,2.4f,Vector3.Dot(heading*Vector3.right,direction.normalized));
                gripAimed=true;
            }
            float follow=1-Mathf.Exp(-dt*13f);
            gripCenter.x=Mathf.LerpAngle(gripCenter.x,yaw,follow);
            gripCenter.y=Mathf.Lerp(gripCenter.y,pitch,follow);
            gripLookSmoothed=Vector2.Lerp(gripLookSmoothed,gripLook,1-Mathf.Exp(-dt*19f));
            _yaw=Mathf.Repeat(gripCenter.x+gripLookSmoothed.x,360);
            _pitch=Mathf.Clamp(gripCenter.y+gripLookSmoothed.y,-85,85);
        }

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
            float before = state.Health;
            state.Health=Mathf.Max(0,before-amount*(1-Personal(SkillLine.SuitLining)));
            _state.Value=state;
            CheckEmergencyCloak(before, state.Health);
            if(state.Health<=0)BeginDeath(false);
        }

        internal void TakePredatorImpact(float damage,Vector3 launch)
        {
            if(!IsServerInitialized || IsDead || IsInside)return;
            BeginBlastImpulse(launch);
            float before = Health;
            TakeRigImpact(damage * (1 - Personal(SkillLine.SuitLining)));
            CheckEmergencyCloak(before, Health);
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
