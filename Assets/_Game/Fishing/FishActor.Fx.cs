using Raid.Vfx;
using UnityEngine;

namespace Raid
{
    public sealed partial class FishActor
    {
        CreatureVfxRig fxRig;
        struct Stroke
        {
            public float previousKick, cooldown;
            public bool sampled;
        }
        Stroke[] strokeSamples;
        bool fxInitialized, fxVisible;
        int fxTugSequence, fxHookSequence;
        long fxCargo;
        FishMode fxMode;
        float hookFlash, nextFins, nextBottom, nextGills, nextSample;
        Camera fxViewer;

        void PresentFx(FishSnapshot state,bool visible)
        {
            if(!_model)return;
            bool newSpecimen=!fxInitialized || fxCargo!=state.CaptureId;
            bool capture=!newSpecimen && fxVisible && state.Mode==FishMode.Captured && fxMode!=state.Mode;
            bool hooked=!newSpecimen && fxVisible && visible && fxHookSequence!=state.HookSequence;
            bool tug=!newSpecimen && fxVisible && visible && fxTugSequence!=state.TugSequence;
            fxInitialized=true;fxCargo=state.CaptureId;fxHookSequence=state.HookSequence;
            fxTugSequence=state.TugSequence;fxMode=state.Mode;
            if(capture)WaterFx.Emit(WaterFxKind.Feedback,wakePosition,Vector3.up,.65f,waterVelocity);
            bool reset=newSpecimen || visible!=fxVisible;
            fxVisible=visible;
            if(reset)
            {
                strokeSamples=null;
                hookFlash=0;nextSample=nextFins=nextGills=nextBottom=0;
            }
            if(!visible || !WaterFx.PresentationEnabled){ApplyFlash(0);return;}
            if(!fxViewer || !fxViewer.isActiveAndEnabled)fxViewer=Camera.main;
            if(!fxViewer || (fxViewer.transform.position-wakePosition).sqrMagnitude>35f*35f){ApplyFlash(0);return;}
            if(!fxRig)fxRig=CreatureVfxRig.GetOrBind(_model.transform,SpeciesId);
            if(!fxRig || !fxRig.Profile)return;
            // Hook RPC handles the precise puncture; local pigment responds once per new embedded line.
            if(hooked)hookFlash=.12f*fxRig.Profile.hitResponse;
            hookFlash=Mathf.MoveTowards(hookFlash,0,Time.deltaTime*.9f);ApplyFlash(hookFlash);
            bool fighting=state.Mode>=FishMode.Hooked && state.Mode<=FishMode.Tired;
            if(fxMode==FishMode.Captured || fxMode==FishMode.Transported)return;
            float effort=state.Behaviour switch {
                FishBehaviour.Surge or FishBehaviour.LastEscape => 1,
                FishBehaviour.Flee or FishBehaviour.HookShock => .76f,
                FishBehaviour.Lateral => .62f, FishBehaviour.SurgeWindup => .38f,
                FishBehaviour.Weakened => .16f,
                _ => fighting?.26f:Mathf.Lerp(.035f,.31f,Mathf.InverseLerp(1.5f,4,waterVelocity.magnitude))
            };
            float now=Time.time;
            float dist=(fxViewer.transform.position-wakePosition).sqrMagnitude;
            if(!hooked && !tug && now<nextSample)return;
            nextSample=now+(dist>17*17?.09f:.035f);
            var slots=fxRig.Profile.anchors;
            if(strokeSamples==null || strokeSamples.Length!=slots.Length)strokeSamples=new Stroke[slots.Length];
            bool gills=now>=nextGills && effort>.13f;
            bool fins=now>=nextFins && braking>1.15f;
            bool bottom=now>=nextBottom && (tug || effort>.51f);
            for(int i=0;i<slots.Length;i++)
            {
                var slot=slots[i];
                if(slot==null || !slot.enabled || slot.intensity<=0)continue;
                bool propulsive=slot.trigger==CreatureTrigger.HardStroke;
                bool play=slot.trigger switch {
                    CreatureTrigger.Swimming=>gills,
                    CreatureTrigger.Braking=>fins,
                    CreatureTrigger.Struggle=>tug,
                    CreatureTrigger.Contact=>hooked,
                    CreatureTrigger.DisturbedGround=>bottom,
                    _=>false
                };
                if(!play && !propulsive)continue;
                if(!fxRig.TrySampleIndex(i,out var sample))continue;
                var relative=sample.velocity-waterVelocity;
                float kick=Vector3.Dot(relative,slot.part is CreaturePart.LeftWing or CreaturePart.RightWing
                    ? _model.transform.up : _model.transform.right);
                if(propulsive)
                {
                    ref var memory=ref strokeSamples[i];
                    // The wake starts when the actual swimming surface changes side, not on an unrelated timer.
                    bool reverse=Mathf.Abs(kick)>.11f && memory.sampled && Mathf.Sign(kick)!=Mathf.Sign(memory.previousKick);
                    if(Mathf.Abs(kick)>.11f)
                    {
                        memory.previousKick=kick;memory.sampled=true;
                    }
                    if((!reverse && !tug) || now<memory.cooldown || effort<.12f)continue;
                    memory.cooldown=now+Mathf.Lerp(.58f,.19f,effort);
                }
                if(slot.trigger==CreatureTrigger.DisturbedGround)
                {
                    if(slot.groundReach>0)WaterFx.Ground(sample.position,-relative,effort*slot.intensity,slot.groundReach);
                    continue;
                }
                float strength=(propulsive?Mathf.Lerp(.18f,1,effort):slot.trigger==CreatureTrigger.Swimming?.26f:
                    slot.trigger==CreatureTrigger.Braking?.46f:Mathf.Clamp(state.TugStrength,.43f,1))*slot.intensity;
                var outgoing=sample.direction-relative.normalized*(propulsive?.75f:.12f);
                WaterFx.Emit((WaterFxKind)slot.effect,sample.position,outgoing,strength,
                    sample.velocity*slot.inheritedVelocity,Mathf.Clamp(.65f+sample.area*2,.55f,1.45f),
                    slot.shape==CreatureEmitterShape.Point?0:sample.area,slot.shape==CreatureEmitterShape.Disc);
            }
            if(gills)nextGills=now+Mathf.Lerp(2.55f,1.14f,effort);
            if(fins)nextFins=now+.57f;
            if(bottom)nextBottom=now+.59f;
        }
    }
}
