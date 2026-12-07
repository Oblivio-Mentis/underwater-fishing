using System.Collections.Generic;
using UnityEngine;

namespace Raid.Nereid
{
    // The original Clicker's ring-built carapace, pale claws and eight walking legs.
    // Geometry is client-side, with articulated limbs on the same body in sea and on deck.
    [DefaultExecutionOrder(310)]
    internal sealed partial class GoshaView : MonoBehaviour
    {
        readonly List<Mesh> meshes=new();
        readonly Transform[] legs=new Transform[8], feelers=new Transform[2];
        Transform creature,body,ball,handBall;
        MeshRenderer worldBall;
        Material shell;
        Transform[] mandibles;
        readonly Quaternion[] jawRest = new Quaternion[2];
        float jawClosure, alertness, legEffort;
        float swimPose, perchPose, snap;
        Vector3 bodyRestPosition;
        Quaternion bodyRestRotation;
        readonly Quaternion[] legRest=new Quaternion[8], feelerRest=new Quaternion[2];
        bool presented;
        GoshaMode previousMode;
        float bank,perchBlend;
        internal bool PetVisible => creature && creature.gameObject.activeSelf;
        internal Vector3 PetCenter => creature.position;
        Vector3 lastBall,lastPet;
        uint lastLaunch;
        float gait;
        internal const float DeckOffset=.048f;
        internal static readonly Vector3 JawSocket=new(0,-.195f,1.69f);
        internal Transform PetAnchor => creature;
        internal Transform BallAnchor=>ball;
        Transform Node(Transform parent,string label,Vector3 offset)
        {var o=new GameObject(label).transform;o.SetParent(parent,false);o.localPosition=offset;return o;}
        void MeshPart(Transform node,ReefGeometry source)
        {
            var mesh=source.Mesh(node.name);meshes.Add(mesh);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            node.gameObject.AddComponent<MeshRenderer>().sharedMaterial=shell;
        }
        void Awake()
        {
            var world=RaidWorld.Instance;
            var model=world.expeditionLayout?world.expeditionLayout.goshaModel:null;
            if(!model || !model.IsComplete) model=GoshaModel.Default;
            if(!model || !model.IsComplete)
            {
                Debug.LogError("Gosha needs an authored body, ball, eight legs and two feelers.",this);
                enabled=false;
                return;
            }
            model=Instantiate(model,transform,false);
            creature=model.creature;body=model.body;
            worldBall=model.ball;ball=worldBall.transform;
            model.legs.CopyTo(legs,0);model.feelers.CopyTo(feelers,0);
            mandibles=model.mandibles;
            if(mandibles is {Length:2})
                for(int i=0;i<2;i++) if(mandibles[i]) jawRest[i]=mandibles[i].localRotation;
            shell=worldBall.sharedMaterial;
            if(!shell && GoshaModel.Default is { } original)
                worldBall.sharedMaterial=shell=original.ball.sharedMaterial;
            body.localScale*=world.tuning.petScale;
            bodyRestPosition=body.localPosition;
            bodyRestRotation=body.localRotation;
            for(int i=0;i<legs.Length;i++)legRest[i]=legs[i].localRotation;
            for(int i=0;i<feelers.Length;i++)feelerRest[i]=feelers[i].localRotation;
        }

        void LateUpdate()
        {
            var world=RaidWorld.Instance;
            if(world==null || !world.IsClientInitialized || !world.Gosha.Active)return;
            Show(world.Gosha);
            PresentDen(world,world.Gosha);
            var ui=UI.UiRoot.Instance;
            var keyboard=UnityEngine.InputSystem.Keyboard.current;
            if(keyboard==null || ui==null || ui.Page!=UI.UiPage.None || UI.UiInputGate.Modal || Time.unscaledTime<UI.UiInputGate.ResumeAt || (!Application.isFocused&&!Application.isBatchMode) ||
                ui.Context.Player==null || ui.Context.Player.IsHelpless || ui.Context.Player.IsTrapped)return;
            if(keyboard.hKey.wasPressedThisFrame)world.RequestGoshaOrder(GoshaOrder.Work);
            else if(keyboard.kKey.wasPressedThisFrame)world.RequestGoshaOrder(GoshaOrder.Materials);
        }

        void Show(GoshaSnapshot s)
        {
            float dt=Time.deltaTime,blend=presented?1-Mathf.Exp(-dt*16):1,t=Time.time;
            var local=UI.UiRoot.Instance?.Context.Player;
            var eye=local!=null && local.IsDead?local.Spectating:local;
            bool onViewedShoulder=s.Mode==GoshaMode.Riding && eye!=null && s.Rider==eye.OwnerId;
            var camera=local!=null?local.GetComponentInChildren<Camera>():null;
            bool onFloor=s.Mode!=GoshaMode.Waiting && s.Mode!=GoshaMode.Swimming && s.Mode!=GoshaMode.Riding && s.Mode!=GoshaMode.Pouncing && s.Mode!=GoshaMode.Cradled;
            Vector3 at=s.Position-(onFloor?Vector3.up*DeckOffset:Vector3.zero);var dir=s.Heading;var visualUp=Vector3.up;
            var ui=UI.UiRoot.Instance;
            if(s.Mode==GoshaMode.Riding && ui!=null)
            {
                perchBlend=presented?Mathf.MoveTowards(perchBlend,1,dt*4.5f):1;
                foreach(var diver in ui.Context.Players)
                {
                    if(diver==null || diver.OwnerId!=s.Rider)continue;
                    at=RaidWorld.Shoulder(diver);
                    dir=diver.transform.forward;
                    if(diver.TryGetComponent<DiverSuitVisual>(out var suit) && suit.GoshaPerch!=null)
                    {
                        var pose=suit.InterpolatedRoot;
                        if(pose)
                        {
                            at=pose.TransformPoint(RaidWorld.GoshaShoulderOffset);
                            dir=pose.forward;
                        }
                        at=Vector3.Lerp(at,suit.GoshaPerch.position,perchBlend);
                        dir=Vector3.Slerp(dir,suit.GoshaPerch.forward,perchBlend);
                        visualUp=Vector3.Slerp(Vector3.up,suit.GoshaPerch.up,perchBlend);
                    }
                    break;
                }
            }
            else perchBlend=0;
            if(s.Mode==GoshaMode.Cradled && ui!=null)
                foreach(var keeper in ui.Context.Players)if(keeper!=null && keeper.OwnerId==s.Rider)
                {
                    var cam=eye==keeper?camera:null;
                    var anchor=cam==null?keeper.transform:cam.transform;
                    if(cam==null && keeper.TryGetComponent<DiverSuitVisual>(out var suit))
                    {
                        var pose=suit.InterpolatedRoot;
                        if(pose)anchor=pose;
                    }
                    at=anchor.TransformPoint(cam==null?new Vector3(0,.18f,.48f):keeper.firstPersonAppearance.cradleCenter);
                    dir=anchor.rotation*Quaternion.Euler(0,cam==null?145:105,0)*Vector3.forward;
                    visualUp=anchor.up;
                    break;
                }
            bool revealed=previousMode==GoshaMode.Waiting && s.Mode!=GoshaMode.Waiting;
            var travel=presented&&!revealed?Vector3.Distance(lastPet,s.Position):0;
            lastPet=s.Position;
            int previousStride = Mathf.FloorToInt(gait / Mathf.PI);
            if (presented && previousMode == GoshaMode.Cradled && s.Mode != previousMode)
                RaidWorld.Instance?.Sounds?.Shot(WorldSound.GoshaSetDown, at);
            var previousPosition=creature.position;
            bool held=s.Mode==GoshaMode.Riding||s.Mode==GoshaMode.Cradled;
            creature.position=!presented||revealed||held?at:Vector3.Lerp(creature.position,at,blend);
            float visualTravel=presented && !revealed && !held ? Vector3.Distance(previousPosition,creature.position) : 0;
            gait=Mathf.Repeat(gait+Mathf.Min(visualTravel,.54f)*8.6f,Mathf.PI*2);
            if(dir.sqrMagnitude>.01f)
            {
                float turn=Vector3.SignedAngle(Vector3.ProjectOnPlane(creature.forward,Vector3.up),
                    Vector3.ProjectOnPlane(dir,Vector3.up),Vector3.up);
                var wanted=Quaternion.LookRotation(dir,visualUp);
                creature.rotation=held||revealed?wanted:Quaternion.Slerp(creature.rotation,wanted,blend);
                bank=Mathf.Lerp(bank,s.Mode==GoshaMode.Swimming&&!revealed?Mathf.Clamp(-turn*1.3f,-28,28):0,blend);
            }

            // Use the displayed position and the actual first-person camera, including when spectating.
            // Explicitly holding Gosha remains a framed first-person animation.
            bool cradledByViewer=s.Mode==GoshaMode.Cradled && eye!=null && s.Rider==eye.OwnerId;
            creature.localScale=Vector3.one*(cradledByViewer?eye.firstPersonAppearance.cradleScale:1f);
            float cameraClearance=.85f+RaidWorld.Instance.tuning.petScale*1.6f;
            bool tooClose=camera!=null && !cradledByViewer &&
                (s.Mode is GoshaMode.Swimming or GoshaMode.Riding) &&
                (creature.position-camera.transform.position).sqrMagnitude<cameraClearance*cameraClearance;
            creature.gameObject.SetActive(s.Mode!=GoshaMode.Waiting && !onViewedShoulder && !tooClose);
            previousMode=s.Mode;
            bool happy=s.Mode==GoshaMode.Petted || s.Mode==GoshaMode.Cradled,swim=s.Mode==GoshaMode.Swimming || (s.Mode>=GoshaMode.Fishing && !NereidVessel.Active.ContainsWalkingDeck(s.Position));
            bool idle=happy||s.Mode==GoshaMode.Riding||s.Mode==GoshaMode.Resting;
            if (presented && onFloor && !swim && !idle && travel < 1f && Mathf.FloorToInt(gait / Mathf.PI) != previousStride)
                RaidWorld.Instance?.Sounds?.Shot(WorldSound.GoshaStep, at);
            if (swim && creature.gameObject.activeSelf)
                RaidWorld.Instance?.Sounds?.Loop(WorldSound.GoshaSwim, creature, 1f);
            float phase=idle||swim?t*(happy?5.5f:swim?6:2):gait;
            body.localPosition=bodyRestPosition+Vector3.up*((happy?.039f:swim?.022f:.006f)*Mathf.Sin(phase));
            float placing=Mathf.Sin(s.DenPlacement/255f*Mathf.PI);
            body.localRotation=bodyRestRotation*Quaternion.Euler((happy?-12:swim?5*Mathf.Sin(phase*.6f):0)+placing*19,0,bank+(happy?10:2)*Mathf.Sin(phase));
            PoseAppendages(s,swim,happy,held,visualTravel,dt,t);
            var ballAt=s.BallPosition;
            var world=RaidWorld.Instance;
            bool viewedHolder=eye!=null && eye.OwnerId==s.Holder && camera!=null;
            bool displayHeldBall=false;
            Vector3 cameraCenter=Vector3.zero;
            if(s.Ball==GoshaBallMode.Held && ui!=null)
            {
                foreach(var holder in ui.Context.Players)
                {
                    if(holder==null || holder.OwnerId!=s.Holder)continue;
                    var ballRotation=holder.transform.rotation;
                    var presentation=HarpoonPresentation.ActiveModel;
                    if(viewedHolder && presentation?.HasCameraOn(holder)==true)
                        displayHeldBall=presentation.TryCameraBallCenter(holder,out cameraCenter);
                    else if(!viewedHolder && holder.TryGetComponent<DiverSuitVisual>(out var suit) && suit.Visible)
                    {
                        displayHeldBall=suit.BallVisible;
                        ballAt=suit.WorldBallCenter;
                        ballRotation=suit.VisualRotation;
                    }
                    else
                    {
                        displayHeldBall=world.GoshaBallInHands(holder);
                        float wind=GoshaBallGrip.Charge(holder);
                        float stroke=GoshaBallGrip.Stroke(world,s);
                        if(viewedHolder)cameraCenter=GoshaBallGrip.CameraCenter(holder.firstPersonAppearance,wind,stroke);
                        ballAt=GoshaBallGrip.WorldCenter(holder,Quaternion.Euler(holder.PresentedPitch,holder.transform.eulerAngles.y,0)*Vector3.forward,wind,stroke);
                    }
                    ball.rotation=ballRotation;
                    break;
                }
            }
            bool inView=displayHeldBall && viewedHolder;
            if(inView)
            {
                if(handBall==null || handBall.parent!=camera.transform)
                {
                    if(handBall!=null)Destroy(handBall.gameObject);
                    handBall=Node(camera.transform,"Ball in diving gloves",Vector3.zero);
                    handBall.gameObject.AddComponent<MeshFilter>().sharedMesh=ball.GetComponent<MeshFilter>().sharedMesh;
                    handBall.gameObject.AddComponent<MeshRenderer>().sharedMaterial=shell;
                }
                handBall.localPosition=cameraCenter;
                ballAt=camera.transform.TransformPoint(cameraCenter);
            }
            if(handBall!=null)handBall.gameObject.SetActive(inView && !UI.UiInputGate.Modal);
            worldBall.enabled=s.Ball!=GoshaBallMode.Held || displayHeldBall&&!viewedHolder;
            if(s.Ball==GoshaBallMode.Carried)ballAt=body.TransformPoint(JawSocket);
            if(presented && s.Ball==GoshaBallMode.Flying && s.BallLaunch!=lastLaunch)ball.position=s.BallLaunchOrigin;
            else ball.position=s.Ball==GoshaBallMode.Held||s.Ball==GoshaBallMode.Carried?ballAt:Vector3.Lerp(ball.position,ballAt,blend);
            lastLaunch=s.BallLaunch;
            if(presented && (s.Ball==GoshaBallMode.Deck || s.Ball==GoshaBallMode.Flying))
            {
                var delta=ball.position-lastBall;Vector3 axis=Vector3.Cross(Vector3.up,delta);
                if(axis.sqrMagnitude>.000001f)ball.Rotate(axis.normalized,Mathf.Min(delta.magnitude/.145f*Mathf.Rad2Deg,60),Space.World);
            }
            lastBall=ball.position;presented=true;
            PresentWork(s,swim,dt);
        }
        void PoseAppendages(GoshaSnapshot s,bool swimming,bool happy,bool held,float travel,float dt,float time)
        {
            float response = presented ? 1f-Mathf.Exp(-9f*dt) : 1f;
            float speed = dt>.0001f ? travel/dt : 0f;
            legEffort = Mathf.Lerp(legEffort,Mathf.Clamp01(speed/.62f),response);
            swimPose = Mathf.Lerp(swimPose,swimming && !held ? 1f : 0f,response);
            perchPose = Mathf.Lerp(perchPose,held ? 1f : 0f,response);
            var task = (GoshaTask)s.Task;
            bool searching = task is GoshaTask.Searching or GoshaTask.Chasing || s.Mode==GoshaMode.Fetching;
            bool cargo = s.Ball==GoshaBallMode.Carried || s.Load>0 || task==GoshaTask.Carrying;
            if(observedWork && s.Lunge!=lastLungeSequence) snap=1f;
            else snap=Mathf.MoveTowards(snap,0f,dt*3.4f);
            alertness=Mathf.Lerp(alertness,searching || happy ? 1f : 0f,response);
            jawClosure=Mathf.Lerp(jawClosure,cargo ? 1f : 0f,response);

            for(int i=0;i<legs.Length;i++)
            {
                int row=i%4, side=i<4 ? -1 : 1;
                // Stance sweeps backward; the shorter recovery stroke lifts the foot above the deck.
                float beat=gait+row*2.33f+(side==1 ? Mathf.PI : 0f);
                float paddle=time*5.2f-row*.88f+side*.37f;
                float stepYaw=14f*Mathf.Cos(beat)*legEffort;
                float lift=15f*Mathf.Pow(Mathf.Max(0f,Mathf.Sin(beat)),2)*legEffort;
                float sweep=Mathf.Lerp(stepYaw,-9f+20f*Mathf.Sin(paddle),swimPose);
                float bend=Mathf.Lerp(lift,7f+9f*Mathf.Cos(paddle),swimPose);
                sweep=Mathf.Lerp(sweep,-13f+row*3f,perchPose);
                bend=Mathf.Lerp(bend,9f+3f*Mathf.Sin(time*1.7f+row),perchPose);
                legs[i].localRotation=legRest[i]*Quaternion.Euler(0f,side*sweep,side*bend);
            }
            for(int j=0;j<feelers.Length;j++)
            {
                int side=j==0 ? -1 : 1;
                float sense=Mathf.Sin(time*2.13f+j*.97f);
                float pitch=-4f-14f*alertness+4f*sense+9f*swimPose+12f*snap;
                float fan=5f+6f*sense+4f*Mathf.Sin(time*1.21f+j)+4f*perchPose;
                feelers[j].localRotation=feelerRest[j]*Quaternion.Euler(pitch,side*fan,0f);
                if(mandibles is not {Length:2} || !mandibles[j]) continue;
                float breath=2.2f*Mathf.Sin(time*2.1f+j*.4f)*(1f-jawClosure);
                float opening=Mathf.Lerp(5f,-6.5f,jawClosure)+breath+snap*14f;
                mandibles[j].localRotation=jawRest[j]*Quaternion.Euler(1.5f*breath,side*opening,side*(3f*perchPose));
            }
        }

        void OnDestroy(){DisposeWork();if(handBall!=null)Destroy(handBall.gameObject);foreach(var mesh in meshes)Destroy(mesh);}
    }
}
