using UnityEngine;
using UnityEngine.Rendering;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        Material raidWakeMaterial;

        void PresentRaiderWake(VisibleAttacker view,AttackerSnapshot actor,float pace)
        {
            bool openingPass=actor.group==1 && actor.slot>=0 && actor.pose==AttackerPose.Approach &&
                Defense.phase==DefensePhase.Assault && DefenseAge<7;
            bool rushing=actor.pose is AttackerPose.Strike or AttackerPose.Snatch ||
                actor.pose==AttackerPose.Carry && (actor.stolenId>0 || actor.victim>=0) ||
                actor.pose==AttackerPose.Retreat && Defense.phase==DefensePhase.Resolution || openingPass;
            bool pump=actor.kind is DefenseSpecies.Abductor or DefenseSpecies.Remora;
            bool cruising=pace>.12f && actor.pose is AttackerPose.Approach or AttackerPose.Retreat or AttackerPose.Carry;
            if(pump && cruising && view.previousJet<.62f && view.jet>=.62f)BurstRaider(view,actor,true);
            var style=actor.kind switch {
                DefenseSpecies.Rammer=>(.57f,.57f,.68f,new Color(.56f,.84f,.89f)),
                DefenseSpecies.Remora=>(.24f,.25f,.39f,new Color(.45f,.76f,.72f)),
                DefenseSpecies.Thief=>(.78f,.30f,.52f,new Color(.46f,.72f,.77f)),
                DefenseSpecies.Abductor=>(.48f,.37f,.36f,new Color(.52f,.62f,.74f)),
                _=>(.43f,.36f,.50f,new Color(.50f,.81f,.92f))
            };
            if(view.wake==null && (rushing || cruising))
            {
                if(!raidWakeMaterial)
                {
                    var shader=Resources.Load<Shader>("NereidFishWake");
                    if(!shader)return;
                    raidWakeMaterial=new Material(shader){name="Raider cavitation"};
                }
                view.wake=new TrailRenderer[2];
                for(int i=0;i<view.wake.Length;i++)
                {
                    var node=new GameObject("Raider pressure trail");
                    node.transform.SetParent(view.root,false);
                    var trail=view.wake[i]=node.AddComponent<TrailRenderer>();
                    trail.sharedMaterial=raidWakeMaterial;
                    trail.time=style.Item1*(i==0?1:.73f);
                    trail.minVertexDistance=.10f;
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

        void BurstRaider(VisibleAttacker view,AttackerSnapshot actor,bool swimPulse=false)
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
            cone.angle=swimPulse?20:contact?44:30;
            view.thrust.Emit(swimPulse?actor.kind==DefenseSpecies.Abductor?12:6:
                actor.pose==AttackerPose.Tongue?25:contact?20:actor.kind==DefenseSpecies.Rammer?44:22);
        }
    }
}
