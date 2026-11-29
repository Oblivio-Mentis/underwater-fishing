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
            if ((actor.hookCount>0 || rushing && !actor.shieldAttached) && actor.kind!=DefenseSpecies.Abductor)
            {
                PresentSwimmingFlanks(view,actor);
                if(actor.hookCount>0)rushing=false;
            }
            else view.samplingHook=false;
            if (!actor.shieldAttached && actor.kind!=DefenseSpecies.Abductor && actor.hookCount==0 &&
                pace>.20f && Time.time>=view.nextSwimPulse && view.waterRig &&
                view.waterRig.TrySample(CreaturePart.TailTip,out var caudal))
            {
                view.nextSwimPulse=Time.time+(rushing?.37f:.83f);
                var flow=(-view.root.forward+view.root.right*(.52f*Mathf.Cos(view.phase))).normalized;
                FishingWake.SwimPulse(caudal.position,flow,view.root.right,actor.velocity,
                    actor.scale*(rushing?.51f:.32f),rushing?.91f:.41f);
            }
            // A contraction pushes a short packet of water from the squid's siphon.
            // Suction pads stay against the barrier while a remora stretches.
            if(actor.kind==DefenseSpecies.Abductor || actor.kind==DefenseSpecies.Remora)
            {
                if((rushing || actor.kind==DefenseSpecies.Abductor && !actor.shieldAttached) && pace>.21f && Time.time>=view.nextWake &&
                    Mathf.Sin(view.phase)>.55f && view.waterRig.TryEmission(
                        actor.kind==DefenseSpecies.Abductor?CreaturePart.JetOutlet:CreaturePart.TailTip,out var source,out var jet))
                {
                    view.nextWake=Time.time+(rushing?.48f:.88f);
                    if(actor.kind==DefenseSpecies.Abductor)
                        FishingWake.SwimPulse(source.position,source.direction,view.root.right,actor.velocity,actor.scale*.58f,rushing?1f:.53f);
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
            if (!surge && (!stroke || Time.time<view.nextHookWake || actor.fightPhase is FishBehaviour.Weakened or FishBehaviour.SurgeWindup)) return;
            if (!view.waterRig.TrySample(CreaturePart.Body,out var body)) return;
            view.nextHookWake=Time.time+(surge?.14f:loaded?.25f:.55f);
            float span=Mathf.Clamp(Vector3.Distance(body.position,root.position),.20f,2.2f);
            float thickness=.27f*span;
            if (view.waterRig.TrySample(CreaturePart.Belly,out var belly))
                thickness=Mathf.Clamp(Mathf.Abs(Vector3.Dot(body.position-belly.position,view.root.up))*.44f,.11f*span,.50f*span);
            var look=FishingArt.Active;
            var axis=(-view.root.forward-view.root.right*(sign*.46f)+view.root.up*.13f).normalized;
            var air=look.Air(1,surge,.84f);
            air.count=1;
            for (int j=0;j<(surge?3:loaded?2:1);j++)
            {
                float u=loaded?.32f+.28f*j:.63f;
                for (int flank=-1;flank<=1;flank+=2)
                {
                    float offset=u+flank*.045f;
                    var center=Vector3.Lerp(body.position,root.position,offset);
                    var surface=center+view.root.right*(flank*thickness*(1-.73f*u))+
                        view.root.up*(thickness*(.20f+u*.48f));
                    WaterFx.EmitLive(WaterFxKind.FlankBubbleCluster,surface,axis,1,actor.velocity*.85f,
                        look.bubbleSize*(loaded?1f:.66f)*Mathf.Clamp(span*1.25f,.72f,2.1f)*(flank==sign?1f:.70f),0,false,air);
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
