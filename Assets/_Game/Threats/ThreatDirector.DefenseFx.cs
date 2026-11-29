using Raid.Vfx;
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
            // A contraction pushes a short packet of water from the squid's siphon.
            // Suction pads stay against the barrier while a remora stretches.
            if(actor.kind==DefenseSpecies.Abductor || actor.kind==DefenseSpecies.Remora)
            {
                if(rushing && pace>.25f && Time.time>=view.nextWake &&
                    Mathf.Sin(view.phase)>.55f && view.waterRig.TryEmission(
                        actor.kind==DefenseSpecies.Abductor?CreaturePart.JetOutlet:CreaturePart.TailTip,out var source,out var jet))
                {
                    view.nextWake=Time.time+.48f;
                    WaterFx.Emit((WaterFxKind)jet.effect,source.position,-view.root.forward,.46f*jet.intensity,
                        actor.velocity*jet.inheritedVelocity);
                }
                return;
            }
            var style=actor.kind switch {
                DefenseSpecies.Rammer=>(.57f,.57f,.68f,new Color(.56f,.84f,.89f)),
                DefenseSpecies.Remora=>(.24f,.25f,.39f,new Color(.45f,.76f,.72f)),
                DefenseSpecies.Thief=>(.78f,.30f,.52f,new Color(.46f,.72f,.77f)),
                DefenseSpecies.Abductor=>(.48f,.37f,.36f,new Color(.52f,.62f,.74f)),
                _=>(.43f,.36f,.50f,new Color(.50f,.81f,.92f))
            };
            if(view.wake==null && rushing)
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
                if(rushing && view.waterRig.TrySample(i==0?CreaturePart.TailTip:CreaturePart.TailRoot,out var fin))
                    trail.transform.position=fin.position;
                trail.widthMultiplier=style.Item2*Mathf.Lerp(.28f,1,pace)*actor.scale;
                trail.emitting=rushing && pace>(actor.kind==DefenseSpecies.Remora?.36f:.19f);
            }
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
            void FromPart(CreaturePart part,float strength)
            {
                if(view.waterRig.TryEmission(part,out var socket,out var binding))
                    WaterFx.Emit((WaterFxKind)binding.effect,socket.position,socket.direction,strength*binding.intensity,
                        actor.velocity*binding.inheritedVelocity);
            }

            if(actor.shieldAttached && fieldView)
            {
                Vector3 at=fieldView.ContactFrame(actor.shieldContact,out var normal);
                view.lastContact=at;
                if(transition && actor.pose==AttackerPose.Latch && view.waterRig.TryEmission(CreaturePart.SuctionPoint,out _,out var pad))
                    WaterFx.Emit((WaterFxKind)pad.effect,at,normal,.55f*pad.intensity);
            }
            if(transition && actor.pose==AttackerPose.Strike && actor.kind==DefenseSpecies.Rammer)
                FromPart(CreaturePart.Head,.70f);
            if(view.sampledWater && actor.stolenId!=view.lastCargo && actor.stolenId>0)
                FromPart(CreaturePart.Mouth,.65f);

            if(actor.kind==DefenseSpecies.Abductor && view.tongue)
            {
                if(view.tongue.TryTip(out var tip))
                {
                    if(view.sampledWater && actor.victim>=0 && actor.victim!=view.lastVictim)
                        WaterFx.Emit(WaterFxKind.Impact,tip,view.root.forward,.75f);
                    if(transition && actor.pose==AttackerPose.Tongue)
                        FromPart(CreaturePart.TongueRoot,.6f);
                    if(transition || !view.sampledWater)view.tongueWakeAt=tip;
                    if(actor.pose==AttackerPose.Tongue && view.sampledWater &&
                        (tip-view.tongueWakeAt).sqrMagnitude>1.25f && Time.time>=view.nextWake)
                    {
                        WaterFx.Emit(WaterFxKind.TailWash,tip,(tip-view.tongueWakeAt).normalized,.4f);
                        view.tongueWakeAt=tip;
                        view.nextWake=Time.time+.10f;
                    }
                    view.lastTongueTip=tip;
                }
                if(view.sampledWater && view.lastVictim>=0 && actor.victim<0)
                    WaterFx.Emit(WaterFxKind.BubbleBurst,view.lastTongueTip,-view.root.forward,.6f);
            }
            view.sampledWater=true;
            view.lastCargo=actor.stolenId;
            view.lastPose=actor.pose;
            view.lastVictim=actor.victim;
        }
    }
}
