using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Raid.Vfx;

namespace Raid
{
    /// <summary>Presents accepted shots and confirmed hooks on the local camera or an observed diver. Owns no hit, rope physics or gameplay commands.</summary>
    [DisallowMultipleComponent,DefaultExecutionOrder(300)]
    public sealed class HarpoonShotFx : MonoBehaviour
    {
        public enum CablePhase { Idle, Flying, AwaitingAttachment, Attached, Retracting }
        [Min(.02f)] public float minimumFlightSeconds=.08f;
        [Min(.03f)] public float maximumFlightSeconds=.16f;
        [Min(.02f)] public float attachmentWaitSeconds=.18f;
        [Min(.02f)] public float retrievalSeconds=.24f;
        [Min(.001f)] public float cableWidth=.014f;
        public CablePhase Phase {get;private set;}
        public int AcceptedShotCount {get;private set;}
        public float SpoolDegrees {get;private set;}
        public bool HasConfirmedAttachment => attached!=null;
        public Vector3 VisualTip => tip;
        public Vector3 BoltPoint => flightBolt.TransformPoint(BoltTipLocal);
        public Vector3 LineKnot => flightBolt.TransformPoint(BoltNockLocal);
        public Vector3 CableEnd => cable.GetPosition(Segments-1);
        public Vector3 ServerShotEndpoint {get;private set;}
        public float ShotAge => Time.unscaledTime-shotAt;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public int VerifiedFrames { get; private set; }
        public float AnchorTravel { get; private set; }
        public float MaxTipError { get; private set; }
        public float MaxKnotError { get; private set; }
        public float MinSkinDepth { get; private set; }
        public float MinExposedShaft { get; private set; }
        public int VerifiedShot { get; private set; }
        public int VerifiedOwner { get; private set; }
        Vector3 firstAnchor;
        void VerifyAnchor(Vector3 contact,Vector3 normal,Vector3 expectedTip)
        {
            if(VerifiedFrames==0)firstAnchor=contact;
            VerifiedOwner=tool.OwnerId;VerifiedShot=tool.ShotSequence;VerifiedFrames++;
            AnchorTravel=Mathf.Max(AnchorTravel,Vector3.Distance(contact,firstAnchor));
            MaxTipError=Mathf.Max(MaxTipError,Vector3.Distance(BoltPoint,expectedTip));
            MinSkinDepth = Mathf.Min(MinSkinDepth, Vector3.Dot(contact - BoltPoint, normal));
            MinExposedShaft = Mathf.Min(MinExposedShaft, Vector3.Dot(LineKnot - contact, normal));
            MaxKnotError=Mathf.Max(MaxKnotError,Vector3.Distance(CableEnd,LineKnot));
        }
#endif

        const int Segments=25;
        Vector3 BoltTipLocal=new Vector3(0,.025f,.48f);
        Vector3 BoltNockLocal=new Vector3(0,.025f,.19f);
        readonly Vector3[] points=new Vector3[Segments];
        HarpoonTool tool;
        bool worldView;
        Transform muzzle,loadedBolt,reel,flightBolt,attached;
        Vector3 flightStart,tip,retractStart;
        Vector3 sprayCursor,lastWound;
        HarpoonContact inFlightContact;
        bool wetShot,woundShown;
        float nextBleed;
        int woundTug;
        Quaternion flightRotation;
        LineRenderer cable,legacy;
        Material ordinaryCable;
        MaterialPropertyBlock surface;
        static Texture2D braid;
        static int braidUsers;
        bool usesBraid;
        HarpoonSurface struck;
        Vector3 impactNormal,recoilAxis;
        float recoilDistance;
        int wakeStep;
        Nereid.DefenseFieldView membrane;
        Vector3 membranePoint,membraneNormal;
        float membraneFraction;
        static readonly int BaseColor=Shader.PropertyToID("_BaseColor");
        static readonly int BaseMap=Shader.PropertyToID("_BaseMap");
        static readonly int BaseMapST=Shader.PropertyToID("_BaseMap_ST");
        float shotAt=float.NegativeInfinity,flightSeconds,phaseAt,lastLength;

        public void Initialize(HarpoonTool source,Transform muzzleAnchor,Transform template,Transform spool,Material fallback,bool worldView=false)
        {
            this.worldView=worldView;muzzle=muzzleAnchor;loadedBolt=template;reel=spool;
            var rig=template.GetComponentInParent<HarpoonVisualRig>(true);
            if (rig) { BoltTipLocal=rig.boltTipLocal; BoltNockLocal=rig.boltNockLocal; }
            flightRotation=muzzle.rotation;
            flightBolt=Instantiate(template,transform,false);flightBolt.name="Accepted-shot flying bolt";flightBolt.gameObject.SetActive(false);
            var go=new GameObject("Braided harpoon cable");go.transform.SetParent(transform,false);cable=go.AddComponent<LineRenderer>();
            cable.useWorldSpace=true;cable.positionCount=Segments;cable.startWidth=cable.endWidth=cableWidth;cable.numCornerVertices=2;cable.numCapVertices=2;
            cable.textureMode=LineTextureMode.Tile;cable.shadowCastingMode=ShadowCastingMode.Off;cable.receiveShadows=false;
            var sourceMaterial=source.ropeMaterial!=null?source.ropeMaterial:fallback;
            surface=new MaterialPropertyBlock();
            if(!braid)
            {
                braid=new Texture2D(32,8,TextureFormat.RGBA32,true){name="Harpoon cord braid",hideFlags=HideFlags.DontSave,wrapMode=TextureWrapMode.Repeat};
                for(int x=0;x<32;x++)for(int y=0;y<8;y++)
                {
                    float value=((x+y*2)%8)<4?.9f:.67f;
                    braid.SetPixel(x,y,new Color(value,value,value,1));
                }
                braid.Apply(true,true);
            }
            usesBraid=true;braidUsers++;
            var existing=sourceMaterial?sourceMaterial.mainTexture:null;
            surface.SetTexture(BaseMap,existing?existing:braid);
            surface.SetFloat("_Smoothness",.24f);
            ordinaryCable=sourceMaterial;
            cable.sharedMaterial=sourceMaterial;cable.generateLightingData=true;
            cable.SetPropertyBlock(surface);cable.enabled=false;
            BindSource(source);
        }

        // A spectator uses their local camera rig with the observed diver's networked tool.
        public void BindSource(HarpoonTool source)
        {
            if(tool==source)return;
            if(tool!=null)tool.ShotVisual-=OnShot;
            Clear();tool=source;legacy=null;
            shotAt=float.NegativeInfinity;SpoolDegrees=0;AcceptedShotCount=0;
            if(reel!=null)reel.localRotation=Quaternion.identity;
            if(tool==null)return;
            foreach(var line in tool.GetComponentsInChildren<LineRenderer>(true))
                if(line.name=="Harpoon line"){legacy=line;break;}
            tool.ShotVisual+=OnShot;
        }

        bool CanDraw()
        {
            if(tool==null||tool.NetworkObject==null||!tool.IsClientInitialized||tool.Motor==null||tool.Motor.IsDead)return false;
            var local=UI.UiRoot.Instance==null?null:UI.UiRoot.Instance.Context.Player;
            if(worldView)return !tool.IsOwner && local!=null && local.Spectating!=tool.Motor;
            return tool.IsOwner||local!=null&&local.Spectating==tool.Motor;
        }

        void OnShot(Vector3 origin,Vector3 endpoint)
        {
            if(!CanDraw())return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            MinSkinDepth=MinExposedShaft=float.PositiveInfinity;
            VerifiedFrames=0;AnchorTravel=MaxTipError=MaxKnotError=0;
#endif
            inFlightContact=tool.LastShotContact;
            struck=tool.LastShotSurface;impactNormal=tool.LastShotNormal;wakeStep=0;
            AcceptedShotCount++;ServerShotEndpoint=endpoint;shotAt=phaseAt=Time.unscaledTime;
            // When the acceptance arrives after contact, replay the projectile from
            // its server origin. The now-stowed weapon and the gloves stay still.
            flightStart=tool.Motor.HandsInRaidGrip?origin:
                loadedBolt.gameObject.activeInHierarchy?loadedBolt.TransformPoint(BoltTipLocal):MuzzlePoint();
            if(Vector3.Distance(flightStart,origin)>2)flightStart=origin;
            var serverDirection=endpoint-origin;
            if(serverDirection.sqrMagnitude>.0001f&&Vector3.Dot(flightStart-origin,serverDirection.normalized)>=serverDirection.magnitude-.05f)
                flightStart=Vector3.Lerp(origin,endpoint,.2f); // Close contact lies before the long camera viewmodel's muzzle.
            tip=flightStart;
            sprayCursor=lastWound=flightStart;
            wetShot=!tool.Motor.IsInside;
            woundShown=false;nextBleed=0;woundTug=0;
            var direction=endpoint-flightStart;flightRotation=direction.sqrMagnitude>.001f?Quaternion.LookRotation(direction):muzzle.rotation;
            flightSeconds=Mathf.Lerp(minimumFlightSeconds,maximumFlightSeconds,Mathf.Clamp01(direction.magnitude/Mathf.Max(1,tool.tuning.maxRange)));
            membraneFraction=FieldTransit(flightStart,endpoint);
            WaterFx.Emit(WaterFxKind.BubbleBurst,flightStart,flightRotation*Vector3.forward,.57f,scale:.74f);
            attached=null;Phase=CablePhase.Flying;loadedBolt.gameObject.SetActive(false);flightBolt.gameObject.SetActive(true);
        }

        // The reservoir envelope is intentionally permeable to harpoons. A transit disturbs
        // the visible surface while the accepted projectile continues to its authoritative hit.
        float FieldTransit(Vector3 start,Vector3 end)
        {
            if(!membrane)membrane=FindAnyObjectByType<Nereid.DefenseFieldView>();
            var direction=end-start;
            float length=direction.magnitude;
            if(!membrane || !membrane.surface || !membrane.surface.enabled || length<.02f)return 2;
            var raid=ThreatDirector.Instance;
            if(raid && raid.Defense.breached && raid.Defense.phase!=DefensePhase.Recovery)return 2;
            var ray=new Ray(start,direction/length);
            Bounds bounds=membrane.surface.bounds;
            if(!bounds.IntersectRay(ray,out var enter) || enter>length)return 2;
            float lo=Mathf.Max(0,enter-.03f);
            bool inside=membrane.ContainsWorld(ray.GetPoint(lo));
            float last=Mathf.Min(length,enter+bounds.size.magnitude+.05f);
            while(lo<last)
            {
                float hi=Mathf.Min(lo+.25f,last);
                if(membrane.ContainsWorld(ray.GetPoint(hi))!=inside)
                {
                    float a=lo,b=hi;
                    for(int i=0;i<8;i++)
                    {
                        float mid=(a+b)*.5f;
                        if(membrane.ContainsWorld(ray.GetPoint(mid))==inside)a=mid;else b=mid;
                    }
                    var crossing=ray.GetPoint((a+b)*.5f);
                    if(membrane.transform.InverseTransformPoint(crossing).y>=membrane.RimHeight-.018f)return 2;
                    membranePoint=membrane.ContactFrame(crossing,out membraneNormal);
                    return (a+b)*.5f/length;
                }
                lo=hi;
            }
            return 2;
        }

        void LateUpdate()
        {
            if(!CanDraw()){if(Phase!=CablePhase.Idle)Clear();return;}
            if(legacy!=null)legacy.enabled=false;
            float now=Time.unscaledTime,dt=Mathf.Min(Time.unscaledDeltaTime,.05f);
            var hit=tool.AttachedContact;
            bool confirmed=hit.Resolve(out var target,out var targetPoint,out var targetNormal,out var targetDirection)
                && (tool.HasDefenseLine || tool.OwnsFriendTether || tool.HasBallLine || tool.HookedFish!=null && tool.HookedFish.Mode>=FishMode.Hooked && tool.HookedFish.Mode<=FishMode.Tired);
            if(confirmed)
            {
                attached=target;
                if(Phase!=CablePhase.Flying)
                {
                    Phase=CablePhase.Attached;
                    loadedBolt.gameObject.SetActive(false);
                }
            }
            else if(attached!=null || Phase==CablePhase.Attached)
            {
                attached=null;Retract(now,true);
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            bool settled=confirmed && Phase==CablePhase.Attached;
#endif
            if(Phase==CablePhase.Flying)
            {
                float t=Mathf.Clamp01((now-shotAt)/Mathf.Max(.01f,flightSeconds));
                var end=ServerShotEndpoint;
                if(confirmed){end=targetPoint;impactNormal=targetNormal;}
                else if(inFlightContact.Resolve(out _,out var movingPoint,out var movingNormal,out _)){end=movingPoint;impactNormal=movingNormal;}
                tip=Vector3.Lerp(flightStart,end,1-(1-t)*(1-t));
                var path=end-flightStart;
                if(path.sqrMagnitude>.0001f)flightRotation=Quaternion.LookRotation(path);
                SetBolt(tip,flightRotation);
                float fraction=1-(1-t)*(1-t);
                if(fraction>=membraneFraction)
                {
                    WaterFx.Emit(WaterFxKind.Energy,membranePoint,membraneNormal,.64f,scale:.78f);
                    membraneFraction=2;
                }
                if(path.sqrMagnitude>1.5f)
                {
                    while(wakeStep<2 && fraction>=(wakeStep+1)*.32f)
                    {
                        wakeStep++;
                        var wake=flightStart+path*(wakeStep*.32f);
                        WaterFx.Emit(WaterFxKind.MicroBubbles,wake,-path,.45f,scale:.75f);
                    }
                }
                if(wetShot)SprayFromTip();
                if(t>=1)
                {
                    HitSurface(struck,end,impactNormal);
                    Phase=attached!=null?CablePhase.Attached:CablePhase.AwaitingAttachment;phaseAt=now;
                    if(struck==HarpoonSurface.Armor)
                    {
                        Retract(now);
                        recoilAxis=Vector3.Reflect(flightRotation*Vector3.forward,impactNormal).normalized;
                        recoilDistance=1.35f;
                    }
                    var contact=confirmed?hit:inFlightContact;
                    if(wetShot && IsBiological(contact) && contact.Resolve(out _,out var wound,out var surfaceNormal,out _))
                        MarkWound(wound,surfaceNormal,now);
                }
            }
            else if(Phase==CablePhase.AwaitingAttachment)
            {
                SetBolt(tip,flightRotation);
                if(now-phaseAt>=attachmentWaitSeconds)Retract(now);
            }
            else if(Phase==CablePhase.Attached&&attached!=null)
            {
                tip = targetPoint - targetNormal * .008f;
                if (IsBiological(hit))
                {
                    // A grazing hook bites into the flank; never slide the shaft along the skin.
                    targetDirection = Vector3.RotateTowards(-targetNormal, targetDirection, 55f * Mathf.Deg2Rad, 0f);
                    float shaftLength = flightBolt.TransformVector(BoltTipLocal - BoltNockLocal).magnitude;
                    float depth = Mathf.Min(tool.tuning.barbPenetration, shaftLength * .42f);
                    if (tool.HookedFish)
                        depth = Mathf.Min(depth, tool.HookedFish.BodyRadius * (hit.tail ? .40f : .76f));
                    tip = targetPoint + targetDirection * depth;
                }
                flightRotation = Quaternion.LookRotation(targetDirection);
                SetBolt(tip, flightRotation);
                if(wetShot && IsBiological(hit))PresentWound(targetPoint,targetNormal,now);
            }
            else if(Phase==CablePhase.Retracting)
            {
                float t=Mathf.Clamp01((now-phaseAt)/Mathf.Max(.01f,retrievalSeconds));
                tip=Vector3.Lerp(retractStart,MuzzlePoint(),t*t*(3-2*t));
                tip+=recoilAxis*(recoilDistance*Mathf.Sin(t*Mathf.PI*(struck==HarpoonSurface.Armor?1:2))*Mathf.Exp(-t*4));
                var direction=MuzzlePoint()-tip;
                if(struck==HarpoonSurface.Armor)direction=Vector3.Slerp(recoilAxis,direction.normalized,t);
                SetBolt(tip,direction.sqrMagnitude>.001f?Quaternion.LookRotation(direction):flightRotation);
                if(t>=1)Clear();
            }

            bool visible=Phase!=CablePhase.Idle;
            cable.enabled=visible;
            if(visible)
            {
                float length=Vector3.Distance(MuzzlePoint(),tip);
                bool ownerInput=tool.IsOwner&&Application.isFocused&&!UI.UiInputGate.Blocked&&!UI.UiInputGate.PointerReserved&&Mouse.current!=null&&Mouse.current.leftButton.isPressed;
                bool reeling=confirmed && (tool.Reeling || ownerInput);
                float tension=tool.HookedFish!=null || tool.HasDefenseLine?tool.LineTension:(reeling?1:0);
                DrawCable(MuzzlePoint(),LineKnot,now,tension,reeling);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if(settled)
                    VerifyAnchor(targetPoint,targetNormal,tip);
#endif
                float spin=0;
                if(Phase==CablePhase.Flying)spin=-2400;
                else if(Phase==CablePhase.Retracting)spin=1800;
                else if(Phase==CablePhase.Attached)
                {
                    float cableSpeed=lastLength>0?(length-lastLength)/Mathf.Max(.001f,dt):0;
                    if(cableSpeed>.25f)spin=-Mathf.Min(1800,cableSpeed*220);
                    else if(reeling)spin=620;
                    else if(cableSpeed<-.15f)spin=Mathf.Min(900,-cableSpeed*220);
                }
                SpoolDegrees+=spin*dt;if(reel!=null)reel.localRotation=Quaternion.AngleAxis(SpoolDegrees,Vector3.right);
                surface.SetVector(BaseMapST,new Vector4(1.65f,1,Mathf.Repeat(SpoolDegrees/1800,1),0));
                cable.SetPropertyBlock(surface);
                lastLength=length;
            }
        }

        void SprayFromTip()
        {
            var travel=tip-sprayCursor;
            float distance=travel.magnitude;
            if(distance<.155f)return;
            var direction=travel/distance;
            var side=Vector3.Cross(Vector3.up,direction).normalized;
            float spacing=Mathf.Max(.155f,distance/86);
            while(distance>=spacing)
            {
                sprayCursor+=direction*spacing;
                distance-=spacing;
                float wobble=Mathf.Sin(Vector3.Distance(flightStart,sprayCursor)*10f+AcceptedShotCount)*.033f;
                var center=sprayCursor+side*wobble-direction*.075f;
                UnderwaterParticles.Bubbles(center,-direction*.58f,2,.63f,.045f);
                if(Random.value<.31f)UnderwaterParticles.Bubbles(center,-direction*.49f,1,.87f,.15f);
            }
        }

        static bool IsBiological(HarpoonContact contact) => contact.target &&
            (contact.defenseId>0 || !contact.ball && contact.target.TryGetComponent<FishActor>(out _));

        void MarkWound(Vector3 position,Vector3 normal,float now)
        {
            woundShown=true;
            lastWound=position;
            nextBleed=now+.18f;
            UnderwaterParticles.Blood(position+normal*.04f,normal*.63f,.72f,impact:true);
            UnderwaterParticles.Bubbles(position+normal*.06f,normal*.60f,6,.66f,.13f);
        }

        void PresentWound(Vector3 position,Vector3 normal,float now)
        {
            if(!woundShown)MarkWound(position,normal,now);
            if(!tool.TryFishingFight(out var fight))return;
            if(fight.tugSequence!=woundTug)
            {
                woundTug=fight.tugSequence;
                if(woundTug>0)UnderwaterParticles.Bubbles(position,normal*.78f,8,.77f,.25f);
            }
            if(now<nextBleed)return;
            Vector3 travel=position-lastWound;
            lastWound=position;
            nextBleed=now+.19f;
            if(travel.sqrMagnitude>.018f || fight.Surging || tool.Reeling)
                UnderwaterParticles.Blood(position+normal*.044f,-travel*2.1f+normal*.23f,fight.Surging?.48f:.28f);
        }

        Vector3 MuzzlePoint() => muzzle!=null&&muzzle.gameObject.activeInHierarchy?muzzle.position:tool.transform.position+Vector3.up*.6f+tool.transform.right*.2f;

        void SetBolt(Vector3 point,Quaternion rotation)
        {
            flightBolt.gameObject.SetActive(true);
            flightBolt.rotation=rotation;
            flightBolt.position=point-flightBolt.TransformVector(BoltTipLocal);
        }

        void HitSurface(HarpoonSurface surface,Vector3 position,Vector3 normal)
        {
            var point=position+normal*.026f;
            switch(surface)
            {
                case HarpoonSurface.Fish:
                    if (inFlightContact.target && inFlightContact.target.TryGetComponent<FishActor>(out var fish))
                    {
                        fish.PresentBarbImpact(position, normal, flightRotation * Vector3.forward);
                        cableSnapAt = Time.unscaledTime;
                        cableSnapSize = .048f;
                        break;
                    }
                    WaterFx.Emit(WaterFxKind.Impact,point,normal,.57f,scale:.56f);
                    break;
                case HarpoonSurface.Suit:
                case HarpoonSurface.Ball:
                    WaterFx.Emit(WaterFxKind.MicroBubbles,point,normal,.8f,scale:.85f);
                    break;
                case HarpoonSurface.Shield:
                    WaterFx.Emit(WaterFxKind.Energy,point,normal,.85f);
                    break;
                case HarpoonSurface.Seabed:
                    WaterFx.Ground(point,normal,.86f,.28f);
                    break;
                case HarpoonSurface.Reef:
                    WaterFx.Emit(WaterFxKind.Impact,point,normal,.44f,scale:.68f);
                    WaterFx.Ground(point,normal,.28f,.32f);
                    break;
                case HarpoonSurface.Metal:
                case HarpoonSurface.Armor:
                    WaterFx.Emit(WaterFxKind.Mechanical,point,normal,.8f,scale:.75f);
                    break;
            }
        }

        void Retract(float now,bool released=false)
        {
            retractStart=tip;phaseAt=now;Phase=CablePhase.Retracting;
            recoilDistance=released?Mathf.Min(lastLength*.085f,.36f)*(.35f+shownLoad*.65f):0;
            var inward=(MuzzlePoint()-tip).normalized;
            recoilAxis=Vector3.ProjectOnPlane(Vector3.up+muzzle.right*.47f,inward).normalized;
            if(released && shownLoad>.35f)WaterFx.Emit(WaterFxKind.TailWash,tip,inward,.52f,scale:.68f);
        }

        float shownLoad, thrum, twangKick;
        int cableTug;
        float cableSnapAt = -10f, cableSnapSize;
        FishingFightView lastFight;
        // The cable tells the fight: slack line hangs in a lazy catenary and drifts; a loaded line
        // snaps straight, thins, and thrums with a high-frequency standing wave that grows with pull.
        void DrawCable(Vector3 from,Vector3 to,float now,float tension,bool reeling)
        {
            Vector3 delta=to-from;
            float length=delta.magnitude;
            Vector3 dir=length>.001f?delta/length:Vector3.forward;
            Vector3 normal=Vector3.Cross(dir,Vector3.up);if(normal.sqrMagnitude<.1f)normal=Vector3.right;normal.Normalize();
            Vector3 binormal=Vector3.Cross(dir,normal);
            bool flying=Phase==CablePhase.Flying;
            var fight=default(FishingFightView);
            bool fighting=Phase==CablePhase.Attached && tool.TryFishingFight(out fight);
            // Load = how taut the physical line is. The server spool pays out to the body anchor:
            // when paid-out length is within the slack allowance of the real anchor distance the
            // line is a straight wire; only genuine slack hangs.
            float anchorDistance=fighting && tool.AttachedContact.Resolve(out _,out var contactPoint,out _,out _)
                ? Vector3.Distance(tool.FishingAnchor,contactPoint) : length;
            float slack=fighting?Mathf.Max(0,tool.LineLength-anchorDistance):0;
            float allowance=tool.tuning!=null?tool.tuning.slackAllowance:.18f;
            bool taut=fighting?slack<=allowance+.04f:reeling;
            bool pulling=fighting && (fight.Surging || fight.Warning || tool.Reeling);
            float load=fighting?(taut||pulling?1f:Mathf.Clamp01(1-slack/.9f)*.5f+tension*.3f):(reeling?1:0);
            shownLoad=Mathf.Lerp(shownLoad,load,1-Mathf.Exp(-Time.unscaledDeltaTime*(load>shownLoad?22:8)));
            float sag=Mathf.Lerp(Mathf.Min(.8f,.05f+length*.045f),0f,shownLoad)+Mathf.Min(.7f,slack*.4f)*(1-shownLoad);
            if(Phase==CablePhase.Retracting)sag=.2f;
            if(flying)sag=.02f;
            // Thrum: a fast standing wave while loaded, stronger during a tug, invisible when slack.
            float pull=fighting?Mathf.Clamp01(fight.tug):0;
            if(fighting && taut) sag=Mathf.Min(sag,.004f);
            // A taut wire is still. A tug plucks it once: a short twang that dies within a third of a second.
            if(!fight.SameTarget(lastFight)){cableTug=fight.tugSequence;twangKick=0;}
            lastFight=fight;
            if (fighting && fight.tugSequence != cableTug)
            {
                cableTug = fight.tugSequence;
                twangKick = .024f * Mathf.Clamp01(length / 3f);
                if (tool.HookedFish)
                {
                    cableSnapAt = now;
                    cableSnapSize = (.046f + .042f * tool.HookedFish.TugStrength) * FishingArt.Active.poseScale;
                }
            }
            // One kink travels from the barb to the spool, as slack is taken out by the stroke.
            float waveAge = now - cableSnapAt;
            float waveFront = 1f - waveAge / Mathf.Clamp(length / 15f, .16f, .38f);
            float waveSize = waveAge >= 0f && waveFront > -.2f ? cableSnapSize * Mathf.Clamp01(length / 2f) : 0f;
            twangKick=Mathf.Lerp(twangKick,0,1-Mathf.Exp(-Time.unscaledDeltaTime*9));
            float stress=fighting && taut?Mathf.SmoothStep(0,1,Mathf.InverseLerp(.72f,.98f,tension)):0;
            float wantThrum=twangKick+(.008f*stress+.003f*(taut?0:shownLoad))*Mathf.Clamp01(length/3f);
            thrum=Mathf.Lerp(thrum,wantThrum,1-Mathf.Exp(-Time.unscaledDeltaTime*18));
            float drift=flying?.06f:Phase==CablePhase.Retracting?.035f:.012f*(1-shownLoad);
            float twang=Mathf.Sin(now*62f)*thrum+Mathf.Sin(now*41f+1.3f)*thrum*.5f;
            // The muzzle and nock are physical attachment points; only the cable between them vibrates.
            points[0]=from;
            points[^1]=to;
            for(int i=1;i<points.Length-1;i++)
            {
                float t=i/(float)(points.Length-1),envelope=Mathf.Sin(t*Mathf.PI);
                float standing=Mathf.Sin(t*Mathf.PI*3f)*twang+Mathf.Sin(t*Mathf.PI*5f+now*9f)*thrum*.35f;
                if (waveSize > 0f)
                {
                    float band = (t - waveFront) / .19f;
                    if (Mathf.Abs(band) < 1f)
                        standing += waveSize * Mathf.Sin(band * Mathf.PI) * (1f - band * band);
                }
                points[i]=Vector3.Lerp(from,to,t)
                    +Vector3.down*(envelope*sag)
                    +normal*(Mathf.Sin(t*24-now*36)*envelope*drift+standing)
                    +binormal*(Mathf.Cos(t*19+now*31)*envelope*drift*.6f+standing*.4f);
            }
            cable.SetPositions(points);
            // A loaded line reads bright and hard; slack hangs dull and a little thicker.
            float width=cableWidth*Mathf.Lerp(1.3f,1f,shownLoad)*(fighting ? .59f : 1f);
            cable.startWidth=cable.endWidth=width;
            float loadColor=Mathf.Clamp01(shownLoad*.7f+pull*.3f);
            var artCable=fighting ? FishingArt.CableMaterial : null;
            var material=artCable ? artCable : ordinaryCable;
            if (cable.sharedMaterial!=material) cable.sharedMaterial=material;
            Color shade=artCable ? FishingArt.CableColor(tool.OwnerId)*Mathf.Lerp(.73f,1f,loadColor) :
                Color.Lerp(new Color(.42f,.40f,.30f),new Color(.70f,.68f,.52f),loadColor);
            shade.a=1;
            surface.SetColor(BaseColor,shade);
        }

        void Clear()
        {
            Phase=CablePhase.Idle;attached=null;inFlightContact=default;lastLength=0;
            lastFight=default;cableTug=0;twangKick=thrum=shownLoad=0;recoilDistance=0;
            cableSnapAt=-10f;cableSnapSize=0;
            if(cable!=null)cable.enabled=false;if(flightBolt!=null)flightBolt.gameObject.SetActive(false);if(loadedBolt!=null)loadedBolt.gameObject.SetActive(true);
        }

        public void Release() => ReleaseBindings(true);

        void ReleaseBindings(bool restoreLine)
        {
            if(tool!=null)tool.ShotVisual-=OnShot;
            if(restoreLine && legacy!=null)legacy.enabled=tool!=null&&tool.NetworkObject!=null&&tool.IsClientInitialized&&(tool.OwnsFriendTether||tool.HasBallLine||tool.HookedFish!=null&&tool.HookedFish.Mode>=FishMode.Hooked&&tool.HookedFish.Mode<=FishMode.Tired);
            if(usesBraid)
            {
                usesBraid=false;
                if(--braidUsers==0 && braid){Destroy(braid);braid=null;}
            }
            tool=null;legacy=null;
        }
        void OnDisable()
        {
            if (Phase != CablePhase.Idle && gameObject.activeInHierarchy) Clear();
        }

        void OnEnable()
        {
            if (Phase != CablePhase.Idle) Clear();
        }

        // The bolt and cable views are being destroyed with their presentation.
        void OnDestroy() => ReleaseBindings(false);
    }
}
