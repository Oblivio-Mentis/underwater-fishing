using System.Collections.Generic;
using Raid.Vfx;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        MaterialPropertyBlock predatorSkin;
        static readonly int PredatorFinish=Shader.PropertyToID("_PredatorFinish");
        readonly Dictionary<DefenseSpecies,Mesh> predatorCrests=new();

        void SetPredatorSkin(Transform root,DefenseSpecies kind)
        {
            // Imported, painted skins already include their anatomical ridges.
            if (root.TryGetComponent<TripoSwimRig>(out _)) return;
            AddPredatorCrest(root,kind);
            predatorSkin??=new MaterialPropertyBlock();
            var tones=kind switch {
                DefenseSpecies.Rammer=>new Vector4(.23f,.55f,.67f,1.1f),
                DefenseSpecies.Remora=>new Vector4(.35f,.72f,.48f,1.4f),
                DefenseSpecies.Thief=>new Vector4(.31f,.60f,.48f,.7f),
                DefenseSpecies.Abductor=>new Vector4(.53f,.45f,.84f,1.25f),
                _=>new Vector4(.34f,.55f,.73f,.9f)
            };
            foreach(var skin in root.GetComponentsInChildren<Renderer>())
            {
                skin.GetPropertyBlock(predatorSkin);
                predatorSkin.SetVector(PredatorFinish,tones);
                skin.SetPropertyBlock(predatorSkin);
            }
        }

        void AddPredatorCrest(Transform root,DefenseSpecies kind)
        {
            if(kind==DefenseSpecies.Remora || !root.TryGetComponent<SkinnedMeshRenderer>(out var rig))return;
            var body=root.Find("Body");
            if(!body || !rig.sharedMesh || !rig.sharedMesh.isReadable || !rig.sharedMaterial)return;
            if(!predatorCrests.TryGetValue(kind,out var crest))
            {
                var source=rig.sharedMesh.vertices;
                var points=new List<Vector3>();
                var paint=new List<Color>();
                var triangles=new List<int>();
                int plates=kind==DefenseSpecies.Abductor?4:6;
                var pigment=kind switch {
                    DefenseSpecies.Rammer=>new Color(.17f,.235f,.28f),
                    DefenseSpecies.Stalker=>new Color(.16f,.145f,.225f),
                    DefenseSpecies.Abductor=>new Color(.26f,.155f,.265f),
                    _=>new Color(.12f,.215f,.175f)
                };
                for(int i=0;i<plates;i++)
                {
                    float t=i/(plates-1f);
                    float z=Mathf.Lerp(.69f,-.58f,t);
                    // Find the surface of the actual swim mesh at this point on the spine.
                    float surface=float.NegativeInfinity;
                    foreach(var point in source)
                        if(Mathf.Abs(point.x)<.24f && Mathf.Abs(point.z-z)<.12f)surface=Mathf.Max(surface,point.y);
                    if(float.IsNegativeInfinity(surface))continue;
                    var center=new Vector3(0,surface-.075f,z);
                    float peak=Mathf.Lerp(kind==DefenseSpecies.Stalker?.42f:.29f,.105f,t);
                    float width=(kind==DefenseSpecies.Abductor?.24f:.16f)*(1-.25f*t);
                    float length=Mathf.Lerp(.20f,.105f,t);
                    int v=points.Count;
                    points.Add(center+new Vector3(-width,0,length*.38f));
                    points.Add(center+new Vector3(width,0,length*.38f));
                    points.Add(center+new Vector3(0,-.06f,-length*1.65f));
                    points.Add(center+new Vector3(0,peak,-length*.66f));
                    paint.Add(pigment*.63f);paint.Add(pigment*.86f);
                    paint.Add(pigment*.58f);paint.Add(pigment*1.48f);
                    triangles.Add(v);triangles.Add(v+3);triangles.Add(v+1);
                    triangles.Add(v);triangles.Add(v+2);triangles.Add(v+3);
                    triangles.Add(v+1);triangles.Add(v+3);triangles.Add(v+2);
                }
                crest=new Mesh{name=kind+" dorsal armour"};
                crest.SetVertices(points);crest.SetColors(paint);crest.SetTriangles(triangles,0);
                crest.RecalculateNormals();crest.UploadMeshData(true);
                predatorCrests[kind]=crest;
            }
            var node=new GameObject("Dorsal armour",typeof(MeshFilter),typeof(MeshRenderer));
            node.transform.SetParent(body,false);
            node.GetComponent<MeshFilter>().sharedMesh=crest;
            node.GetComponent<MeshRenderer>().sharedMaterial=rig.sharedMaterial;
        }

        void ReleasePredatorCrests()
        {
            foreach(var crest in predatorCrests.Values)Destroy(crest);
            predatorCrests.Clear();
        }

        void PresentRaiderWake(VisibleAttacker view,AttackerSnapshot actor,float pace)
        {
            bool openingPass=actor.group==1 && actor.slot>=0 && actor.pose==AttackerPose.Approach &&
                Defense.phase==DefensePhase.Assault && DefenseAge<7;
            bool rushing=actor.pose is AttackerPose.Strike or AttackerPose.Snatch ||
                actor.pose==AttackerPose.Carry && (actor.stolenId>0 || actor.victim>=0) ||
                actor.pose==AttackerPose.Retreat && (Defense.phase==DefensePhase.Resolution || actor.kind==DefenseSpecies.Rammer) ||
                actor.pose==AttackerPose.Fight && actor.effort>.36f || openingPass;
            bool cruising=pace>.12f && actor.pose is AttackerPose.Approach or AttackerPose.Retreat or AttackerPose.Carry;

            float dt=Mathf.Max(.002f,Time.deltaTime);
            var previousVelocity=view.wakeVelocity;
            var previousHeading=view.wakeHeading;
            view.wakeVelocity=Vector3.Lerp(previousVelocity,actor.velocity,1-Mathf.Exp(-dt*11));
            view.wakeHeading=view.root.forward;
            float acceleration=(view.wakeVelocity-previousVelocity).magnitude/dt;
            float yaw=previousHeading.sqrMagnitude>.1f?Vector3.Angle(previousHeading,view.wakeHeading)/dt:0;
            float churn=Mathf.Clamp01(Mathf.Max(acceleration*.056f,yaw*.007f)+.26f*(rushing?1:0));
            view.wakeTurbulence=Mathf.Lerp(view.wakeTurbulence,churn,1-Mathf.Exp(-dt*(churn>view.wakeTurbulence?14:3.6f)));
            if (view.waterRig && !actor.shieldAttached)
            {
                if (actor.kind == DefenseSpecies.Abductor)
                {
                    bool loaded=actor.victim>=0 || actor.pose==AttackerPose.Tongue;
                    if (view.sampledWater && (cruising || loaded) && view.previousJet < .62f && view.jet >= .62f &&
                        view.waterRig.TryEmission(CreaturePart.JetOutlet,out var siphon,out var jet))
                    {
                        float width=Mathf.Clamp(siphon.area*3.2f,.14f,.82f);
                        float power=(loaded?1.05f:rushing?.88f:.55f)*jet.intensity;
                        FishingWake.PredatorImpulse(AttackWaterMotion.Exhaust,siphon.position,siphon.direction,
                            view.root.right,width,width*(loaded?4.3f:3.4f),power,loaded?.64f:.51f);
                        ContactAir(siphon.position,siphon.direction,actor.velocity*jet.inheritedVelocity,width*(loaded?2:1.45f),loaded?4:2);
                    }
                }
                else if(actor.hookCount>0 || (rushing || cruising) && pace>.19f) PresentSwimmingFlanks(view,actor);
                else view.samplingHook=false;
            }
            else view.samplingHook=false;
        }

        static void ContactAir(Vector3 point,Vector3 discharge,Vector3 inherited,float size,int count)
        {
            var look=FishingArt.Active;
            var air=look.Air(count,false,.78f);
            air.speed*=1.25f;
            WaterFx.Emit(WaterFxKind.ShoalBubbleCluster,point,discharge,1,inherited,
                Mathf.Clamp(size,.25f,1.9f)*look.bubbleSize,.11f*size,false,air);
        }

        // Pressure escapes along the skin of the shield before it rolls back into open water.
        // A hit on a diver uses the same two shoulders in the plane of the actual impact.
        static void ScatterContactWater(Vector3 point,Vector3 normal,Vector3 flank,float size,float power)
        {
            for(int sign=-1;sign<=1;sign+=2)
            {
                float reach=sign<0?.94f:1.14f;
                var outward=(flank*(sign*.90f)+normal*(sign<0?.44f:.62f)).normalized;
                var origin=point+normal*(size*.07f)+flank*(sign*size*.10f);
                FishingWake.PredatorImpulse(AttackWaterMotion.Impact,origin,outward,normal,
                    size*.72f,size*reach,power,.66f+sign*.05f);
                ContactAir(origin,outward,outward*(1.9f*power),size*(sign<0?.76f:.95f),sign<0?3:4);
            }
        }

        void PresentBowPressure(VisibleAttacker view,AttackerSnapshot actor,bool transition)
        {
            if(actor.kind!=DefenseSpecies.Rammer)return;
            if(actor.pose!=AttackerPose.Windup && actor.pose!=AttackerPose.Strike)
            {
                view.bowPulse=0;
                return;
            }
            int stage=3;
            if(actor.pose==AttackerPose.Windup)
            {
                if(transition)view.bowPulse=0;
                float age=(float)(DefenseClock-actor.poseAt)/Mathf.Max(.1f,defenseTuning.For(actor.kind)?.windup??1.2f);
                stage=age>=.63f?2:age>=.15f?1:0;
            }
            if(stage<=view.bowPulse)return;
            view.bowPulse=stage;
            if(!view.sampledWater && actor.pose==AttackerPose.Strike)return;
            if(!view.waterRig.TryEmission(CreaturePart.Head,out var head,out var binding))return;
            float width=Mathf.Clamp(Mathf.Max(head.area*3.6f,actor.scale*.43f),.24f,1.3f);
            Vector3 push=view.root.forward;
            Vector3 nose=head.position+push*width*.25f;
            FishingWake.PredatorImpulse(AttackWaterMotion.Compression,nose,push,view.root.right,
                width*(.75f+.23f*stage),width*1.15f,binding.intensity*(.40f+.23f*stage),stage==3?.36f:.55f);
            if(stage!=3)return;
            ContactAir(nose,-push,actor.velocity*.34f,width,3);
        }

        void PresentPadFlow(VisibleAttacker view,AttackerSnapshot actor,bool transition)
        {
            if(!actor.shieldAttached || !fieldView || Defense.breached)return;
            bool stroke=view.previousJet<.62f && view.jet>=.62f;
            if(!transition && (!stroke || Time.time<view.nextIntake))return;
            if(!view.waterRig.TryEmission(CreaturePart.SuctionPoint,out var mouth,out var pad))return;
            view.nextIntake=Time.time+.94f;
            Vector3 contact=fieldView.ContactFrame(actor.shieldContact,out var normal);
            Vector3 tangent=Vector3.ProjectOnPlane(view.root.right,normal).normalized;
            float pump=(float)(DefenseClock-actor.poseAt)*1.53f;
            float side=((Mathf.FloorToInt(pump)+actor.id)&1)==0?1:-1;
            float span=Mathf.Clamp(Mathf.Max(mouth.area*3.9f,actor.scale*.34f),.19f,.79f);
            var rim=contact+normal*span*.27f+tangent*(side*span*.44f);
            var start=rim+normal*span*.49f+tangent*(side*span*1.37f);
            float pull=Mathf.Clamp01(actor.remoraPull.magnitude);
            FishingWake.PredatorImpulse(AttackWaterMotion.Intake,start,(rim-start).normalized,normal,
                span*.72f,Vector3.Distance(start,rim),(.70f+.48f*pull)*pad.intensity,.56f);
            // Fluid leaves the opposite gill as a low, oblique leak, clear of the hull.
            if(view.waterRig.TryEmission(CreaturePart.Gills,out var gill,out var outlet,side>0?0:1))
            {
                var eject=(Vector3.ProjectOnPlane(gill.direction,normal)+normal*.57f).normalized;
                var point=gill.position;
                if(Vector3.Dot(point-contact,normal)<span*.14f)point=contact+normal*span*.14f-tangent*(side*span*.66f);
                FishingWake.PredatorImpulse(AttackWaterMotion.Exhaust,point,eject,normal,
                    span*.33f,span*.84f,(.46f+.38f*pull)*outlet.intensity,.46f);
                ContactAir(point,eject,eject*.69f,span*1.17f,2);
            }
        }

        // A travelling attacker sheds a thinner collar than a hooked animal under load.
        void PresentSwimmingFlanks(VisibleAttacker view,AttackerSnapshot actor)
        {
            if (!view.waterRig || !view.waterRig.TrySample(CreaturePart.TailTip,out var tip) ||
                !view.waterRig.TrySample(CreaturePart.TailRoot,out var root)) return;
            Vector3 local=view.root.InverseTransformPoint(tip.position);
            Vector3 swing=view.samplingHook ? view.root.TransformVector(local-view.lastHookTip):Vector3.zero;
            bool loaded=actor.hookCount>0;
            bool surge=loaded && (!view.samplingHook || view.hookTug!=actor.fightTug);
            view.lastHookTip=local;
            view.hookTug=actor.fightTug;
            view.samplingHook=true;
            float sweep=Vector3.Dot(swing,view.root.right)/Mathf.Max(.001f,Time.deltaTime);
            int sign=Mathf.Abs(sweep)>.12f ? (sweep>0?1:-1):0;
            bool stroke=sign!=0 && sign!=view.hookStrokeSign;
            if (sign!=0) view.hookStrokeSign=sign;
            if (!surge && (!stroke || Time.time<view.nextHookWake || loaded && actor.fightPhase is (FishBehaviour.Weakened or FishBehaviour.SurgeWindup))) return;
            if (!view.waterRig.TrySample(CreaturePart.Body,out var body)) return;
            var water=Raid.Nereid.DefenseAtmosphereView.Stock;
            view.nextHookWake=Time.time+(surge?.14f:loaded?.25f:water.strokeWakeSpacing*Mathf.Lerp(1.45f,1f,view.wakeTurbulence));
            float span=Mathf.Clamp(Vector3.Distance(body.position,root.position),.20f,2.2f);
            var axis=(-view.root.forward-view.root.right*(sign*.62f)+view.root.up*.13f).normalized;
            if(!loaded)
            {
                FishingWake.RaiderPulse(tip.position,axis,view.root.right*sign,actor.velocity,span*.46f,
                    water.strokeWakeStrength*Mathf.Lerp(.44f,1f,view.wakeTurbulence));
                return;
            }
            float thickness=.27f*span;
            if (view.waterRig.TrySample(CreaturePart.Belly,out var belly))
                thickness=Mathf.Clamp(Mathf.Abs(Vector3.Dot(body.position-belly.position,view.root.up))*.44f,.11f*span,.50f*span);
            var look=FishingArt.Active;
            var air=look.Air(1,surge,.84f);
            air.count=1;
            for (int j=0;j<(surge?3:2);j++)
            {
                float u=.32f+.28f*j;
                for (int flank=-1;flank<=1;flank+=2)
                {
                    float offset=u+flank*.045f;
                    var center=Vector3.Lerp(body.position,root.position,offset);
                    var surface=center+view.root.right*(flank*thickness*(1-.73f*u))+
                        view.root.up*(thickness*(.20f+u*.48f));
                    WaterFx.EmitLive(WaterFxKind.FlankBubbleCluster,surface,axis,1,actor.velocity*.85f,
                        look.bubbleSize*Mathf.Clamp(span*1.25f,.72f,2.1f)*(flank==sign?1f:.70f),0,false,air);
                }
            }
            WaterFx.EmitLive(WaterFxKind.FlankBubbleCluster,tip.position,axis,1,actor.velocity*.4f,
                look.bubbleSize*Mathf.Clamp(span+thickness,.68f,2.2f),0,false,air);
            FishingWake.Emit(tip.position,axis,view.root.forward,span*.60f*look.wakeWidth,span*look.wakeLength,
                look.deflection*(surge?1.46f:.98f),look.duration*(surge?.94f:.64f),surge,look.wakeForm,look.travelSpeed,look.currentVisibility);
        }

        // TearRemora is the single authoritative branch shared by pulling the pad off and lethal blast.
        // An unbuffered event also reaches a peer when removal and catch creation share a simulation tick.
        [FishNet.Object.ObserversRpc]
        void VentTornRemora(int actorId,Vector3 center,Vector3 heading)
        {
            if(visibleAttackers.TryGetValue(actorId,out var view) && view.waterRig)
            {
                if(view.waterRig.TryEmission(CreaturePart.InkOutlet,out var outlet,out var art))
                    WaterFx.Emit((WaterFxKind)art.effect,outlet.position,outlet.direction,.79f*art.intensity,
                        outlet.velocity*art.inheritedVelocity,1,outlet.area,art.shape==CreatureEmitterShape.Disc);
                return;
            }
            // The skin may already have retired on this observer. The authoritative cloud still has a frame.
            var profile=CreaturePresentationProfile.Load("Remora");
            if(!profile)return;
            foreach(var art in profile.anchors)
            {
                if(art==null || art.part!=CreaturePart.InkOutlet || !art.enabled)continue;
                WaterFx.Emit((WaterFxKind)art.effect,center,-heading,.79f*art.intensity,scale:1,
                    sourceRadius:art.radius,disc:art.shape==CreatureEmitterShape.Disc);
                return;
            }
        }

        void PresentCreatureContacts(VisibleAttacker view, AttackerSnapshot actor)
        {
            bool transition=view.sampledWater && view.lastPose!=actor.pose;
            PresentBowPressure(view,actor,transition);
            PresentPadFlow(view,actor,transition);
            if(transition && actor.kind==DefenseSpecies.Stalker && actor.pose==AttackerPose.Strike)
            {
                // The stalking fish banks off one pectoral as the jaw accelerates past it.
                var fin=(view.turn<0 || view.turn==0 && (actor.id&1)==0)?CreaturePart.LeftPectoralFin:CreaturePart.RightPectoralFin;
                if(view.waterRig.TryEmission(fin,out var blade,out var stroke))
                {
                    float size=Mathf.Clamp(blade.area*4f,.25f,.82f);
                    FishingWake.PredatorImpulse(AttackWaterMotion.Exhaust,blade.position,blade.direction,view.root.up,
                        size,size*2.8f,.81f*stroke.intensity,.54f);
                    ContactAir(blade.position,blade.direction,actor.velocity*.25f,size*1.4f,2);
                }
            }
            if(transition && actor.pose==AttackerPose.Snatch && view.waterRig.TryEmission(CreaturePart.Mouth,out var jaw,out var gulp))
            {
                Vector3 from=actor.snatchPoint;
                float distance=Vector3.Distance(jaw.position,from);
                if(distance>.14f && distance<3f)
                    FishingWake.PredatorImpulse(AttackWaterMotion.Intake,from,(jaw.position-from)/distance,view.root.right,
                        Mathf.Clamp(jaw.area*4f,.18f,.60f),distance,.75f*gulp.intensity,.39f);
            }
            if(view.sampledWater && actor.stolenId!=view.lastCargo && actor.stolenId>0)
            {
                if(view.waterRig.TryEmission(CreaturePart.Mouth,out var mouth,out var bite))
                {
                    float size=Mathf.Max(mouth.area*2.5f,.22f);
                    ContactAir(mouth.position,-view.root.forward,actor.velocity*bite.inheritedVelocity,size*1.8f,3);
                }
                if(view.waterRig.TryEmission(CreaturePart.TailTip,out var tail,out var kick))
                {
                    float size=Mathf.Clamp(actor.scale*.37f,.25f,1.05f);
                    var route=actor.velocity.sqrMagnitude>1?actor.velocity.normalized:view.root.forward;
                    FishingWake.PredatorImpulse(AttackWaterMotion.Exhaust,tail.position,-route,view.root.right,
                        size,size*2.9f,.94f*kick.intensity,.64f);
                    ContactAir(tail.position,-route,actor.velocity*.16f,size*1.5f,4);
                }
            }
            if(actor.kind==DefenseSpecies.Abductor && view.tongue)
            {
                if(view.tongue.TryTip(out var tip))
                {
                    if(view.sampledWater && actor.victim>=0 && actor.victim!=view.lastVictim)
                        ContactAir(tip,-view.root.forward,actor.velocity*.25f,.69f,3);
                    if(transition || !view.sampledWater)view.tongueWakeAt=tip;
                    if(actor.pose==AttackerPose.Tongue && view.sampledWater &&
                        (tip-view.tongueWakeAt).sqrMagnitude>1.25f && Time.time>=view.nextWake)
                    {
                        FishingWake.PredatorImpulse(AttackWaterMotion.Compression,tip,(tip-view.tongueWakeAt).normalized,
                            view.root.right,.30f,.31f,.57f,.33f);
                        view.tongueWakeAt=tip;
                        view.nextWake=Time.time+.27f;
                    }
                    view.lastTongueTip=tip;
                }
                if(view.sampledWater && view.lastVictim>=0 && actor.victim<0)
                    ContactAir(view.lastTongueTip,-view.root.forward,Vector3.zero,.54f,3);
            }
            view.sampledWater=true;
            view.lastCargo=actor.stolenId;
            view.lastPose=actor.pose;
            view.lastVictim=actor.victim;
        }
    }
}
