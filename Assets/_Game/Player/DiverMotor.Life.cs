using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using UnityEngine.UI;

namespace Raid
{
    public sealed partial class DiverMotor
    {
        static readonly List<DiverMotor> ClientCrew = new();
        internal static IReadOnlyList<DiverMotor> VisibleCrew => ClientCrew;
        readonly SyncVar<int> interactionSequence = new();
        Rigidbody deathBody;
        Vector3 deathAnchor;
        float deathAge, deathYaw, lastStationPress, goshaFall;
        Image deathShade;
        bool viewingDeath, driftingAfterBlast;
        public bool IsDead => _state.Value.Dead;
        public bool IsConsumed => _state.Value.Consumed;
        public bool CanRespawn => IsDead && _state.Value.MayReturn;
        public bool CanBeRescued => !IsConsumed && (IsHelpless || !RemoraOnFace && !ThiefHolding && (IsHypoxic || IsTrapped));
        public bool IsSprinting => _state.Value.Sprinting;
        public float ViewPitch => IsOwner && !IsDead ? _pitch : AuthoritativePitch;
        internal float PresentedPitch => HasPresentedMotion ? presentedPitch : ViewPitch;
        internal Quaternion ViewHeading=>Quaternion.Euler(PresentedPitch,IsOwner && !IsDead?_yaw:PresentedRotation.eulerAngles.y,0);
        public int InteractionSequence => interactionSequence.Value;
        public DiverMotor Spectating { get; private set; }

        DiverSuitVisual exhaustSuit;
        Vector3 previousExhaust;
        float previousBreathTime;

        internal static void PresentBreathing(DiverMotor viewed,Transform camera,bool viewedWet,float phase)
        {
            if(!Vfx.WaterFx.PresentationEnabled)return;
            foreach(var diver in ClientCrew)
            {
                if(!diver || diver.IsDead || diver.IsConsumed || (diver.transform.position-camera.position).sqrMagnitude>625)continue;
                bool firstPerson=diver==viewed;
                if(firstPerson && !viewedWet)continue;
                if(!diver.exhaustSuit)diver.TryGetComponent(out diver.exhaustSuit);
                var head=firstPerson?camera:diver.exhaustSuit?.RegulatorHead;
                if(!head)continue;
                var position=head.position+head.right*(firstPerson?.245f:.125f)-head.up*(firstPerson?.20f:.10f)+head.forward*(firstPerson?.49f:.12f);
                float elapsed=Time.time-diver.previousBreathTime;
                var displacement=position-diver.previousExhaust;
                var velocity=elapsed>.01f && elapsed<.65f && displacement.sqrMagnitude<4?displacement/elapsed:Vector3.zero;
                diver.previousExhaust=position;
                diver.previousBreathTime=Time.time;
                bool exerting=diver.IsSprinting || diver.skillEquipment && diver.skillEquipment.Reeling;
                float cycle=firstPerson?phase:Time.time*2.2f+diver.OwnerId*1.79f;
                float exhale=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.25f,.95f,Mathf.Sin(cycle)));
                if(exhale<=.04f)continue;
                Vfx.WaterFx.Emit(Vfx.WaterFxKind.MicroBubbles,position,head.right*.55f+Vector3.up*.6f-head.forward*.15f,
                    exhale*(exerting?1.05f:.65f),velocity*.35f,.78f,.015f);
            }
        }

        public void ConfirmInteraction()
        {
            if(IsServerInitialized && !IsDead)interactionSequence.Value++;
        }

        ShipConsole openMonitor;
        bool sentUiBusy;
        uint busyRevision, receivedBusyRevision;
        internal bool UiBusy { get; private set; }
        internal void ReportUiBusy(bool busy)
        {
            if (!IsOwner || sentUiBusy == busy) return;
            sentUiBusy=busy;
            SetUiBusy(busy,++busyRevision);
        }
        [ServerRpc] void SetUiBusy(bool busy,uint revision)
        {
            if (revision<=receivedBusyRevision) return;
            receivedBusyRevision=revision;
            UiBusy=busy && !IsDead;
        }
        uint monitorRequest;
        internal void CloseMonitorSession() { ++monitorRequest; EndMonitor(); }
        [ServerRpc] void EndMonitor() => openMonitor=null;
        internal void OpenMonitorSession(Vector3 aim) => RequestMonitor(aim,++monitorRequest);
        [ServerRpc] void RequestMonitor(Vector3 aim,uint request)
        {
            openMonitor=null;
            if (!IsHelpless && !IsTrapped && IsInside && RaidWorld.Instance && !RaidWorld.Instance.GoshaKnocked(this) &&
                aim.sqrMagnitude is > .99f and < 1.01f && Vector3.Dot(AimDirection,aim)>=.65f)
            {
                var station=ShipConsole.ResolveSight(this,new Ray(transform.position+Vector3.up*.6f,aim));
                if (station && station.kind==ShipConsoleKind.SkillTree && station.gameObject.scene==gameObject.scene)
                { openMonitor=station; ConfirmInteraction(); return; }
            }
            RejectMonitor(Owner,request);
        }
        [TargetRpc] void RejectMonitor(FishNet.Connection.NetworkConnection target,uint request)
        {
            var ui=UI.UiRoot.Instance;
            if (request==monitorRequest && ui && ui.Page==UI.UiPage.SkillTree) ui.ShowPage(UI.UiPage.None);
        }
        internal bool AtOpenMonitor() => openMonitor && openMonitor.CanKeepMonitor(this) &&
            RaidWorld.Instance && !RaidWorld.Instance.GoshaKnocked(this);

        [ServerRpc]
        public void TouchTerminal(ShipConsoleKind kind)
        {
            if(IsHelpless || Time.unscaledTime-lastStationPress<.25f)return;
            foreach(var station in ShipConsole.Stations)
            {
                if(station.kind!=kind || !station.InRange(this))continue;
                var destination=station.screenAnchor!=null?station.screenAnchor.position:station.transform.position+Vector3.up;
                if(Physics.Linecast(transform.position+Vector3.up*.6f,destination,out var hit,~0,QueryTriggerInteraction.Ignore)
                    && hit.collider.GetComponentInParent<ShipConsole>()!=station)continue;
                lastStationPress=Time.unscaledTime;
                ConfirmInteraction();
                return;
            }
        }

        void BeginDeath(bool consumed, bool swallowedByVessel = false)
        {
            if(IsDead)return;
            openMonitor=null; UiBusy=false;
            var state=_state.Value;
            departureAir = default;
            if (state.Noclip && !consumed && FindFlightExit(out var exit))
            {
                transform.position = exit;
                VisualPoseRevision++;
                state.Inside = IsSealedInterior(exit);
            }
            state.Noclip = state.FastMovement = false;
            state.Dead=true;
            state.Consumed=consumed;
            state.SwallowedByVessel=swallowedByVessel;
            state.MayReturn=false;
            state.Sprinting=state.Trapped=false;
            state.Oxygen=0;
            state.Health=0;
            state.HypoxicSeconds=0;
            deathYaw=transform.eulerAngles.y;
            _state.Value=state;
            PublishMovementDiscontinuity();
            deathAge=_helplessTime=_trappedTime=0;
            deathAnchor=transform.position;
            _controller.enabled=false;
            _serverInput=Vector3.zero;
            _serverSprint=false;
            _lastInputTime=float.NegativeInfinity;
            ResetIndoorMovement();
            Vector3 launch=blastVelocity;
            blastVelocity=Vector3.zero;
            driftingAfterBlast=!consumed && launch.sqrMagnitude>1;
            if(consumed){ShowBite();return;}

            var body=new GameObject("Inert diver "+OwnerId);
            body.transform.SetPositionAndRotation(deathAnchor,transform.rotation);
            var capsule=body.AddComponent<CapsuleCollider>();
            capsule.height=_controller.height;
            capsule.radius=_controller.radius;
            capsule.center=_controller.center;
            deathBody=body.AddComponent<Rigidbody>();
            deathBody.mass=80;
            deathBody.useGravity=state.Inside;
            deathBody.linearDamping=2.6f;
            deathBody.angularDamping=2.4f;
            deathBody.maxAngularVelocity=.9f;
            if(driftingAfterBlast)
            {
                deathBody.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                deathBody.linearVelocity=launch;
            }
            else deathBody.constraints=RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ;
            deathBody.AddTorque(transform.forward*(state.Inside?1.8f:.32f),ForceMode.VelocityChange);
        }

        [ObserversRpc]
        void ShowBite()
        {
            var ship=Nereid.NereidVessel.Active;
            if(ship!=null && ship.TryGetComponent<Nereid.NereidFeedingReaction>(out var reaction))reaction.BiteDiver();
        }

        void AdvanceDeath(DiverState state)
        {
            deathAge+=Time.fixedDeltaTime;
            state.MayReturn=deathAge>=3;
            if(deathBody!=null)
            {
                state.Inside=IsSealedInterior(deathBody.position);
                deathBody.useGravity=state.Inside;
                if(driftingAfterBlast && deathAge>=1.1f)
                {
                    driftingAfterBlast=false;
                    deathAnchor=deathBody.position;
                    deathBody.constraints=RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ;
                }
                if(!deathBody.useGravity && !driftingAfterBlast)
                {
                    float surface=deathAnchor.y+.08f*Mathf.Sin(deathAge*1.32f);
                    deathBody.AddForce(Vector3.up*((surface-deathBody.position.y)*9f-deathBody.linearVelocity.y*1.5f),ForceMode.Acceleration);
                    Quaternion resting=Quaternion.Euler(12+2*Mathf.Sin(deathAge),deathYaw,25+3*Mathf.Sin(deathAge*.7f));
                    Quaternion correction=resting*Quaternion.Inverse(deathBody.rotation);
                    correction.ToAngleAxis(out float angle,out var axis);
                    if(angle>180)angle-=360;
                    if(angle!=0)deathBody.AddTorque(axis*(Mathf.Deg2Rad*angle*4),ForceMode.Acceleration);
                }
                transform.SetPositionAndRotation(deathBody.position,deathBody.rotation);
            }
            else if(state.Consumed)
            {
                var ship=Nereid.NereidVessel.Active;
                if(ship!=null)transform.position=Vector3.Lerp(deathAnchor,ship.transform.TransformPoint(new Vector3(0,1.7f,9.2f)),Mathf.SmoothStep(0,1,deathAge/.46f));
            }
            _state.Value=state;
        }

        void RemoveDeathBody()
        {
            if(deathBody==null)return;
            deathBody.gameObject.SetActive(false);
            Destroy(deathBody.gameObject);
            deathBody=null;
        }

        [ServerRpc]
        public void RequestRespawn()
        {
            if(CanRespawn)ReviveAt(Nereid.NereidDeckNavigation.CrewSpawn(OwnerId,new Vector3((OwnerId%4-1.5f)*1.05f,1.2f,1)));
        }

        void ReviveAt(Vector3 position)
        {
            RemoveDeathBody();
            var state=_state.Value;
            state.Dead=state.Consumed=state.SwallowedByVessel=state.MayReturn=state.Trapped=false;
            state.Oxygen=Mathf.Clamp(tuning.rescueOxygen,1,tuning.oxygenCapacity*OxygenMultiplier);
            state.Stress=0;
            state.Health=45;
            state.HypoxicSeconds=0;
            transform.rotation=Quaternion.Euler(0,deathYaw,0);
            _state.Value=state;
            _helplessTime=_trappedTime=0;
            Teleport(position);
        }

        internal bool SwallowedByVessel => _state.Value.SwallowedByVessel;
        internal UnityEngine.InputSystem.InputAction WatchBinding => _watch;
        internal UnityEngine.InputSystem.InputAction ReturnBinding => _return;
        internal bool HasSpectatorTarget => ClientCrew.Exists(EligibleSpectatorTarget);
        bool EligibleSpectatorTarget(DiverMotor diver) => diver && diver != this && diver.IsClientInitialized && !diver.IsHelpless;
        bool watchRequested;

        public void CycleSpectator()
        {
            if(!IsOwner || !IsDead)return;
            watchRequested=true;
            DiverMotor first=null,next=null;
            foreach(var diver in ClientCrew)
            {
                if(!EligibleSpectatorTarget(diver))continue;
                if(first==null || diver.OwnerId<first.OwnerId)first=diver;
                if((Spectating==null || diver.OwnerId>Spectating.OwnerId) && (next==null || diver.OwnerId<next.OwnerId))next=diver;
            }
            Spectating=next!=null?next:first;
        }

        Vector3 followedEye,eyeVelocity;
        bool eyeFollowing;

        void UpdateOwnerView()
        {
            if(IsDead)
            {
                SetCameraGrip(0);
                eyeFollowing=false;
                if ((watchRequested || SwallowedByVessel) && !EligibleSpectatorTarget(Spectating)) CycleSpectator();
                var subject=Spectating;
                PresentRemoraMouth(subject);
                if(subject!=null)
                    _camera.transform.SetPositionAndRotation(subject.PresentedPosition+Vector3.up*.6f,subject.ViewHeading);
                else
                    _camera.transform.SetPositionAndRotation(transform.position+Vector3.up*.6f,Quaternion.Euler(_pitch,_yaw,IsConsumed?4:Mathf.DeltaAngle(0,transform.eulerAngles.z)*.35f));
                if(deathShade==null)
                {
                    var canvas=new GameObject("Death exposure",typeof(Canvas)).GetComponent<Canvas>();
                    canvas.transform.SetParent(transform,false);
                    canvas.renderMode=RenderMode.ScreenSpaceOverlay;
                    canvas.sortingOrder=-30;
                    deathShade=new GameObject("Dim",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
                    deathShade.transform.SetParent(canvas.transform,false);
                    deathShade.rectTransform.anchorMin=Vector2.zero;
                    deathShade.rectTransform.anchorMax=Vector2.one;
                    deathShade.rectTransform.offsetMin=deathShade.rectTransform.offsetMax=Vector2.zero;
                    deathShade.raycastTarget=false;
                    deathShade.color=Color.clear;
                }
                var tint=new Color(.009f,.028f,.046f,subject!=null?.15f:IsConsumed?.48f:.32f);
                deathShade.enabled=true;
                deathShade.color=Color.Lerp(deathShade.color,tint,1-Mathf.Exp(-Time.unscaledDeltaTime*5f));
                viewingDeath=true;
                return;
            }
            if(viewingDeath)
            {
                watchRequested=false;
                Spectating=null;
                if(deathShade!=null){deathShade.enabled=false;deathShade.color=Color.clear;}
                viewingDeath=false;
            }
            bool knocked=RaidWorld.Instance?.GoshaKnocked(this)??false;
            PresentRemoraMouth(this);
            goshaFall=Mathf.MoveTowards(goshaFall,knocked?1:0,Time.deltaTime*5.5f);
            Vector3 eye=transform.position+Vector3.up*(.6f-.66f*goshaFall);
            float dt=Time.unscaledDeltaTime;
            UpdateCaptiveAim(eye,dt);
            bool onLine=skillEquipment && (skillEquipment.HookedFish || skillEquipment.HasDefenseLine);
            bool smooth=!IsInside && (cameraGrip!=0 || onLine);
            bool follow=eyeFollowing && (eye-followedEye).sqrMagnitude<.75f*.75f;
            if(follow)
                followedEye=Vector3.SmoothDamp(followedEye,eye,ref eyeVelocity,smooth?.047f:.034f,Mathf.Infinity,dt);
            else
            {
                followedEye=eye;
                eyeVelocity=Vector3.zero;
            }
            eyeFollowing=smooth || follow && (eye-followedEye).sqrMagnitude>.001f*.001f;
            // Follow movement between physics updates without letting the camera fall behind the diver.
            followedEye=eyeFollowing ? eye+Vector3.ClampMagnitude(followedEye-eye,.052f) : eye;
            if (!knocked && UI.UiRoot.Instance && UI.UiRoot.Instance.FramePhysicalMonitor(this,_camera)) return;
            _camera.transform.SetPositionAndRotation(followedEye,Quaternion.Euler(_pitch,_yaw,goshaFall*11));
        }
    }
}
