using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        Material raidWakeMaterial;
        MaterialPropertyBlock predatorSkin;
        static readonly int PredatorFinish=Shader.PropertyToID("_PredatorFinish");
        readonly Dictionary<DefenseSpecies,Mesh> predatorCrests=new();

        void SetPredatorSkin(Transform root,DefenseSpecies kind)
        {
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

        Material PredatorWake()
        {
            if(!raidWakeMaterial)
            {
                var shader=Resources.Load<Shader>("PredatorWake");
                if(shader)raidWakeMaterial=new Material(shader){name="Predator pressure in water"};
            }
            return raidWakeMaterial;
        }

        void PresentRaiderWake(VisibleAttacker view,AttackerSnapshot actor,float pace)
        {
            bool openingPass=actor.group==1 && actor.slot>=0 && actor.pose==AttackerPose.Approach &&
                Defense.phase==DefensePhase.Assault && DefenseAge<7;
            bool rushing=actor.pose is AttackerPose.Strike or AttackerPose.Snatch ||
                actor.pose==AttackerPose.Carry && (actor.stolenId>0 || actor.victim>=0) ||
                actor.pose==AttackerPose.Retreat && (Defense.phase==DefensePhase.Resolution || actor.kind==DefenseSpecies.Rammer) ||
                actor.pose==AttackerPose.Fight && actor.effort>.36f || openingPass;
            bool pump=actor.kind is DefenseSpecies.Abductor or DefenseSpecies.Remora;
            bool cruising=pace>.12f && actor.pose is AttackerPose.Approach or AttackerPose.Retreat or AttackerPose.Carry;
            if(pump && cruising && view.previousJet<.62f && view.jet>=.62f)BurstRaider(view,actor,true);
            float dt=Mathf.Max(.002f,Time.deltaTime);
            var previousVelocity=view.wakeVelocity;
            var previousHeading=view.wakeHeading;
            view.wakeVelocity=Vector3.Lerp(previousVelocity,actor.velocity,1-Mathf.Exp(-dt*11));
            view.wakeHeading=view.root.forward;
            float acceleration=(view.wakeVelocity-previousVelocity).magnitude/dt;
            float yaw=previousHeading.sqrMagnitude>.1f?Vector3.Angle(previousHeading,view.wakeHeading)/dt:0;
            float churn=Mathf.Clamp01(Mathf.Max(acceleration*.056f,yaw*.007f)+.26f*(rushing?1:0));
            view.wakeTurbulence=Mathf.Lerp(view.wakeTurbulence,churn,1-Mathf.Exp(-dt*(churn>view.wakeTurbulence?14:3.6f)));
            if(pace>.11f && Time.time>=view.nextWakeBubble)
            {
                float force=Mathf.Clamp01(view.wakeTurbulence+pace*.25f);
                view.nextWakeBubble=Time.time+Mathf.Lerp(.19f,.055f,force);
                Vector3 tail=view.tip?view.tip.position:view.root.TransformPoint(Vector3.back*.94f);
                Vector3 eject=-view.root.forward*Mathf.Lerp(.6f,3.25f,force)+view.root.right*Mathf.Sin(view.phase)*force;
                int count=Mathf.RoundToInt(Mathf.Lerp(2,10,force));
                UnderwaterParticles.Bubbles(tail,eject,count,Mathf.Sqrt(actor.scale),Mathf.Lerp(.08f,.47f,force)*actor.scale);
                if(force>.55f)
                {
                    var fin=Vector3.Lerp(view.root.position,tail,.49f)+view.root.right*Mathf.Sign(Mathf.Sin(view.phase))*(actor.scale*.43f);
                    UnderwaterParticles.Bubbles(fin,eject*.87f,4,actor.scale*.76f,.24f*actor.scale);
                }
            }
            var style=actor.kind switch {
                DefenseSpecies.Rammer=>(1.28f,.72f,.43f,new Color(.75f,.88f,.90f)),
                DefenseSpecies.Remora=>(.72f,.35f,.34f,new Color(.54f,.77f,.70f)),
                DefenseSpecies.Thief=>(1.00f,.39f,.35f,new Color(.59f,.79f,.82f)),
                DefenseSpecies.Abductor=>(1.13f,.48f,.36f,new Color(.64f,.73f,.86f)),
                _=>(1.19f,.47f,.42f,new Color(.68f,.83f,.91f))
            };
            if(view.wake==null && (rushing || cruising))
            {
                if(!PredatorWake())return;
                view.wake=new TrailRenderer[2];
                for(int i=0;i<view.wake.Length;i++)
                {
                    var node=new GameObject("Raider pressure trail");
                    node.transform.SetParent(view.root,false);
                    var trail=view.wake[i]=node.AddComponent<TrailRenderer>();
                    trail.sharedMaterial=raidWakeMaterial;
                    trail.time=style.Item1*(i==0?1:.73f);
                    trail.minVertexDistance=.14f;
                    trail.numCornerVertices=2;
                    trail.textureMode=LineTextureMode.Stretch;
                    trail.widthCurve=new AnimationCurve(new Keyframe(0,.29f),new Keyframe(.24f,.87f),new Keyframe(.67f,1),new Keyframe(1,.73f));
                    trail.colorGradient=new Gradient{
                        colorKeys=new[]{new GradientColorKey(style.Item4,0),new GradientColorKey(style.Item4*.51f,1)},
                        alphaKeys=new[]{new GradientAlphaKey(style.Item3,0),new GradientAlphaKey(style.Item3*.45f,.45f),new GradientAlphaKey(0,1)}};
                    trail.shadowCastingMode=ShadowCastingMode.Off;
                    trail.receiveShadows=false;
                }
            }
            if(view.wake==null)return;
            for(int i=0;i<view.wake.Length;i++)
            {
                var trail=view.wake[i];
                float side=i==0?-1:1;
                float spacing=actor.kind==DefenseSpecies.Rammer?.46f:actor.kind==DefenseSpecies.Abductor?.16f:.29f;
                float tail=actor.kind==DefenseSpecies.Abductor?-.44f:actor.kind==DefenseSpecies.Remora?-1.03f:-.90f;
                float fan=pump?Mathf.Lerp(1.32f,.49f,view.jet):1;
                trail.transform.localPosition=new Vector3(side*(spacing+.11f*Mathf.Sin(view.phase))*fan,.06f,tail);
                float strength=Mathf.Lerp(.21f,1.42f,Mathf.Clamp01(view.wakeTurbulence*.89f+pace*.39f));
                if(pump && !rushing)strength*=Mathf.Lerp(.24f,1.35f,view.jet);
                trail.widthMultiplier=style.Item2*strength*actor.scale;
                trail.emitting=pace>.12f && (!pump || rushing || view.jet>.22f);
            }
        }

        void BurstRaider(VisibleAttacker view,AttackerSnapshot actor,bool swimPulse=false,bool impact=false)
        {
            bool contact=!swimPulse && (actor.pose is AttackerPose.Latch or AttackerPose.Tongue ||
                actor.kind==DefenseSpecies.Stalker && actor.pose==AttackerPose.Retreat);
            Vector3 origin=impact?actor.impactWorld:contact && view.mouth?view.mouth.position:
                view.root.TransformPoint(swimPulse && actor.kind==DefenseSpecies.Abductor?new Vector3(0,-.25f,.23f):new Vector3(0,0,-1.06f));
            Vector3 eject=impact?Vector3.zero:view.root.forward*(contact?2.6f:-3.2f);
            int count=impact?actor.kind==DefenseSpecies.Rammer?42:27:swimPulse?actor.kind==DefenseSpecies.Abductor?18:9:
                actor.pose==AttackerPose.Tongue?25:contact?20:actor.kind==DefenseSpecies.Rammer?42:25;
            UnderwaterParticles.Bubbles(origin,eject,count,Mathf.Sqrt(actor.scale),impact?.43f:.27f*actor.scale);
        }

        void BeginPredatorImpact(VisibleAttacker view,AttackerSnapshot actor)
        {
            if(actor.kind is not (DefenseSpecies.Rammer or DefenseSpecies.Stalker) || !PredatorWake())return;
            if(!view.impactRing)
            {
                var node=new GameObject("Predator impact pressure wave");
                node.transform.SetParent(view.root,false);
                view.impactRing=node.AddComponent<LineRenderer>();
                view.impactRing.sharedMaterial=raidWakeMaterial;
                view.impactRing.loop=true;
                view.impactRing.positionCount=32;
                view.impactRing.shadowCastingMode=ShadowCastingMode.Off;
                view.impactRing.receiveShadows=false;
            }
            view.impactRing.enabled=true;
            view.impactOrigin=actor.impactWorld;
            view.impactSide=Vector3.Cross(Vector3.up,actor.forward).normalized;
            if(view.impactSide.sqrMagnitude<.01f)view.impactSide=Vector3.right;
            view.impactUp=Vector3.Cross(actor.forward,view.impactSide).normalized;
            view.impactTime=Time.time;
        }

        static void PresentPredatorImpact(VisibleAttacker view)
        {
            var ring=view.impactRing;
            if(!ring || !ring.enabled)return;
            float age=(Time.time-view.impactTime)/.43f;
            if(age>=1){ring.enabled=false;return;}
            float reach=Mathf.Lerp(.31f,2.55f,1-Mathf.Pow(1-age,2));
            ring.widthMultiplier=Mathf.Lerp(.22f,.025f,age);
            ring.startColor=ring.endColor=new Color(.60f,.87f,.91f,.72f*(1-age)*(1-age));
            for(int i=0;i<ring.positionCount;i++)
            {
                float theta=i*2*Mathf.PI/ring.positionCount;
                ring.SetPosition(i,view.impactOrigin+(view.impactSide*Mathf.Cos(theta)+view.impactUp*Mathf.Sin(theta)*.79f)*reach);
            }
        }
    }
}
