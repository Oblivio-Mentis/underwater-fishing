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
        Vector2 gripLook, gripLookSmoothed, gripCenter, gripTurnVelocity;
        bool gripAimed;
        internal int RaidCaptive=>raidCaptive;
        internal int RaidGripVisual=>Mathf.Abs(raidGripView.Value);
        internal double LastRaidCaptureAt=>raidGripStartedAt.Value;
        internal bool HandsInRaidGrip=>RaidGripVisual!=0 || RemoraOnFace;
        internal bool CanDrawAfterRaidGrip=>!HandsInRaidGrip && HandProgress<=0;
        internal float RaidHandBlend { get; private set; }
        internal bool FaceGripPose { get; private set; }
        const float HandsToGripSeconds=.32f;
        bool raisingHands;
        float handFrom,handChangedAt;
        float HandProgress=>Mathf.MoveTowards(handFrom,raisingHands?1:0,(Time.unscaledTime-handChangedAt)/
            (raisingHands?HandsToGripSeconds:Mathf.Max(.05f,tuning.remoraExitSeconds)));
        internal bool CanBreakRaidGrip=>raidGripView.Value<0;
        internal bool CanBeRaidCaptive=>raidCaptive==0 && Time.timeAsDouble>=raidCaptureSafeUntil;
        internal bool RemoraOnFace=>oceanGripView.Value==(byte)DefenseSpecies.Remora+1;
        internal bool ThiefHolding=>oceanGripView.Value==(byte)DefenseSpecies.Thief+1;
        internal bool HunterHolding=>oceanGripView.Value==(byte)DefenseSpecies.Stalker+1;
        int CameraGrip => RemoraOnFace ? 0 : RaidGripVisual;
        RemoraMouthView mouthView;
        internal float RemoraMouthClosure=>mouthView?mouthView.Closure:0;
        DiverMotor mouthSubject;

        void SetCameraGrip(int grip)
        {
            if(cameraGrip==grip)return;
            cameraGrip=grip;
            gripCenter=new Vector2(_yaw,_pitch);
            gripLook=gripLookSmoothed=Vector2.zero;
            gripTurnVelocity=Vector2.zero;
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
            if(cameraGrip==0 || !director || !director.TryCaptiveViewTarget(cameraGrip,out var target,out var species))return;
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
            if(species==DefenseSpecies.Abductor)
                TurnToSquid(new Vector2(yaw,pitch),dt);
            else
            {
                float follow=1-Mathf.Exp(-dt*13f);
                gripCenter.x=Mathf.LerpAngle(gripCenter.x,yaw,follow);
                gripCenter.y=Mathf.Lerp(gripCenter.y,pitch,follow);
            }
            gripLookSmoothed=Vector2.Lerp(gripLookSmoothed,gripLook,1-Mathf.Exp(-dt*19f));
            _yaw=Mathf.Repeat(gripCenter.x+gripLookSmoothed.x,360);
            _pitch=Mathf.Clamp(gripCenter.y+gripLookSmoothed.y,-85,85);
        }

        void TurnToSquid(Vector2 target,float dt)
        {
            float acceleration=Mathf.Max(1,tuning.squidTurnAcceleration);
            float topSpeed=Mathf.Max(1,tuning.squidTurnSpeed);
            // Integrate braking at the same resolution at 30 and 144 Hz. A resumed
            // window gets a short turn from its last view instead of a catch-up snap.
            float remaining=Mathf.Min(dt,.1f);
            while(remaining>.00001f)
            {
                float step=Mathf.Min(remaining,1f/120);
                remaining-=step;
                var error=new Vector2(Mathf.DeltaAngle(gripCenter.x,target.x),target.y-gripCenter.y);
                float distance=error.magnitude;
                var axis=error.normalized;
                float speedStep=acceleration*step;
                // Reserve distance for this integration step AND for braking its
                // exit velocity to zero. This also settles short turns near ±180°.
                float halfStep=speedStep*.5f;
                float brakingSpeed=Mathf.Sqrt(Mathf.Max(0,halfStep*halfStep+
                    2*acceleration*distance-speedStep*Vector2.Dot(gripTurnVelocity,axis)))-halfStep;
                float speed=Mathf.Clamp(brakingSpeed,0,topSpeed);
                var velocity=Vector2.MoveTowards(gripTurnVelocity,axis*speed,speedStep);
                var travel=(gripTurnVelocity+velocity)*(.5f*step);
                if(Vector2.Dot(travel,error)>=distance*distance)
                {
                    gripCenter=target;
                    gripTurnVelocity=Vector2.zero;
                    return;
                }
                gripCenter+=travel;
                gripCenter.y=Mathf.Clamp(gripCenter.y,-85,85);
                gripTurnVelocity=velocity;
            }
        }

        void PresentRemoraMouth(DiverMotor subject)
        {
            if(!subject)
            {
                if(mouthView && mouthView.gameObject.activeSelf)mouthView.ClearView();
                mouthSubject=null;
                return;
            }
            if(subject!=mouthSubject)
            {
                mouthView?.ClearView();
                mouthSubject=subject;
            }
            bool latched=!subject.IsDead && subject.RemoraOnFace;
            if(!mouthView && latched)mouthView=RemoraMouthView.Attach(_camera);
            if(mouthView)
                mouthView.Present(latched,Time.unscaledDeltaTime,subject.tuning);
        }

        void ResetRaidGrip()
        {
            raidCaptive=0;
            raidCaptureSafeUntil=0;
            raidGripView.Value=0;
            raidGripStartedAt.Value=0;
            raidBreakSequence.Value=0;
            oceanGripView.Value=0;
            raisingHands=false;
            handFrom=0;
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

        void RaidGripChanged(int previous,int next,bool asServer)
        {
            if(!asServer && IsServerInitialized)return;
            bool raise=next!=0;
            if(raise==raisingHands)return;
            handFrom=HandProgress;
            handChangedAt=Time.unscaledTime;
            raisingHands=raise;
        }

        void UpdateRaidHands()
        {
            bool held=HandsInRaidGrip && !IsDead;
            if(held)FaceGripPose=RemoraOnFace;
            RaidHandBlend=IsDead?0:Mathf.SmoothStep(0,1,HandProgress);
            if(!held && RaidHandBlend<=0)FaceGripPose=false;
        }

        // Use the glove's palm pad as the contact, with fingers pointing out along
        // the gum. The rigs have different wrist bind frames and different hand sizes.
        internal void FaceGripWrist(DiverAvatarRig rig,int side,float brace,Camera eye,out Vector3 wrist,out Quaternion rotation,
            float armReach=0)
        {
            float beat=Time.time*5.7f+OwnerId*.53f+(side<0?0:Mathf.PI);
            float pull=Mathf.SmoothStep(0,1,.5f+.5f*Mathf.Sin(beat));
            float effort=(.65f+.35f*brace)*pull;
            // The camera rig is larger than the crew rig. Place its palm farther
            // along the same sight line so the whole cuff fits under the cheek.
            float depth=eye?.408f-.022f*effort:.238f-.025f*effort;
            float halfHeight=depth*(eye?Mathf.Tan(eye.fieldOfView*.5f*Mathf.Deg2Rad):.8391f);
            float halfWidth=halfHeight*(eye?eye.aspect:16f/9f);
            var contact=new Vector3(side*halfWidth*((eye?.605f:.64f)+.079f*effort),
                -halfHeight*((eye?.39f:.31f)+.056f*Mathf.Cos(beat)),depth);
            var normal=new Vector3(side*(.20f+.26f*effort),-.12f,1);
            var fingers=new Vector3(side,.38f+.25f*effort,0);
            rig.Arm(side<0?0:1).PlacePalm(contact,Quaternion.LookRotation(normal,fingers),out wrist,out rotation);
            if(!eye)return;
            // At wide aspect ratios, bring the pad in along its screen ray until the
            // wrist enters the arm's reach sphere. Its contact on the gum stays put.
            var shoulder=rig.shoulderOrigin;
            shoulder.x*=side;
            var delta=wrist-shoulder;
            float excess=delta.sqrMagnitude-armReach*armReach;
            if(excess>0)
            {
                var ray=contact.normalized;
                float along=Vector3.Dot(delta,ray);
                wrist-=ray*Mathf.Max(0,along-Mathf.Sqrt(Mathf.Max(0,along*along-excess)));
            }
        }

        internal static void RaidStruggleTorso(float brace,float kick,out Vector3 offset,out Quaternion pose)
        {
            float strain=Mathf.Sin(Time.time*10.9f);
            offset=new Vector3(0,.08f*brace,.12f*kick);
            pose=Quaternion.Euler(13-27*kick+strain*6,5*strain,17*strain*(.65f+.33f*brace));
        }
    }
}
