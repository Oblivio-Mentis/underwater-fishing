using UnityEngine;
using UnityEngine.Rendering;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        Material raidWakeMaterial;
        MaterialPropertyBlock predatorSkin;
        static readonly int PredatorFinish=Shader.PropertyToID("_PredatorFinish");

        void SetPredatorSkin(Transform root,DefenseSpecies kind)
        {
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
            var style=actor.kind switch {
                DefenseSpecies.Rammer=>(.69f,.72f,.76f,new Color(.59f,.87f,.91f)),
                DefenseSpecies.Remora=>(.31f,.35f,.44f,new Color(.47f,.76f,.62f)),
                DefenseSpecies.Thief=>(.78f,.30f,.52f,new Color(.46f,.72f,.77f)),
                DefenseSpecies.Abductor=>(.54f,.46f,.46f,new Color(.58f,.63f,.81f)),
                _=>(.43f,.36f,.50f,new Color(.50f,.81f,.92f))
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
                    trail.minVertexDistance=.10f;
                    trail.numCornerVertices=2;
                    trail.textureMode=LineTextureMode.Stretch;
                    trail.widthCurve=new AnimationCurve(new Keyframe(0,.42f),new Keyframe(.19f,1),new Keyframe(1,0));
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
                float strength=rushing?Mathf.Lerp(.45f,1.25f,pace):Mathf.Lerp(.16f,.42f,pace);
                if(pump && !rushing)strength*=Mathf.Lerp(.24f,1.35f,view.jet);
                trail.widthMultiplier=style.Item2*strength*actor.scale;
                trail.emitting=(rushing && pace>.15f || cruising && (!pump || view.jet>.18f));
            }
        }

        void BurstRaider(VisibleAttacker view,AttackerSnapshot actor,bool swimPulse=false,bool impact=false)
        {
            if(!view.thrust)
            {
                var material=Resources.Load<Material>("NereidBubbles");
                if(!material)return;
                var node=new GameObject("Raider burst bubbles");
                node.transform.SetParent(view.root,false);
                view.thrust=node.AddComponent<ParticleSystem>();
                view.thrust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var main=view.thrust.main;
                main.playOnAwake=false;main.loop=false;main.maxParticles=65;
                main.simulationSpace=ParticleSystemSimulationSpace.World;
                main.startLifetime=new ParticleSystem.MinMaxCurve(.32f,1.04f);
                main.startSize=new ParticleSystem.MinMaxCurve(.022f,.092f);
                main.startSpeed=new ParticleSystem.MinMaxCurve(1.5f,3.6f);
                var drag=view.thrust.limitVelocityOverLifetime;
                drag.enabled=true;drag.limit=1.35f;drag.dampen=.44f;
                var tint=view.thrust.colorOverLifetime;
                tint.enabled=true;
                tint.color=new Gradient {
                    colorKeys=new[]{new GradientColorKey(new Color(.66f,.93f,.95f),0),new GradientColorKey(new Color(.36f,.68f,.78f),1)},
                    alphaKeys=new[]{new GradientAlphaKey(.84f,0),new GradientAlphaKey(.47f,.35f),new GradientAlphaKey(0,1)}
                };
                var emission=view.thrust.emission;
                emission.enabled=false;
                var shape=view.thrust.shape;
                shape.shapeType=ParticleSystemShapeType.Cone;
                shape.angle=38;
                shape.radius=.20f;
                var renderer=node.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial=material;
                renderer.renderMode=ParticleSystemRenderMode.Billboard;
            }
            bool contact=!swimPulse && (actor.pose is AttackerPose.Latch or AttackerPose.Tongue ||
                actor.kind==DefenseSpecies.Stalker && actor.pose==AttackerPose.Retreat);
            Vector3 origin=contact && view.mouth?view.mouth.localPosition:
                swimPulse && actor.kind==DefenseSpecies.Abductor?new Vector3(0,-.25f,.23f):new Vector3(0,0,-.96f);
            view.thrust.transform.localPosition=origin;
            view.thrust.transform.localRotation=Quaternion.Euler(contact?-55:18,contact?0:180,0);
            var cone=view.thrust.shape;
            cone.shapeType=impact?ParticleSystemShapeType.Sphere:ParticleSystemShapeType.Cone;
            cone.angle=swimPulse?21:contact?44:30;
            cone.radius=impact?.39f:swimPulse?.15f:.20f;
            if(impact)view.thrust.transform.position=actor.impactWorld;
            view.thrust.Emit(impact?actor.kind==DefenseSpecies.Rammer?39:24:swimPulse?actor.kind==DefenseSpecies.Abductor?17:8:
                actor.pose==AttackerPose.Tongue?25:contact?20:actor.kind==DefenseSpecies.Rammer?44:22);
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
