using System;
using Raid.Vfx;
using UnityEngine;

namespace Raid
{
    public sealed partial class FishActor
    {
        struct Stroke
        {
            public Vector3 bodyPoint;
            public float sampleTime, nextBeat;
            public int side, release;
            public bool sampled;
        }

        CreatureVfxRig fxRig;
        CatchFishModel fxSkin;
        Stroke[] strokeSamples;
        bool fxInitialized, fxVisible;
        bool wasStartled;
        long fxCargo;
        int fxTugSequence, releaseNumber, signalledRelease;
        float releaseUntil, nextFins, nextBottom, nextGills, nextSample;
        Vector3 lastWetPosition;
        FishMode fxMode;
        FishBehaviour fxBehaviour;
        Camera fxViewer;

        // Called by the visible bolt, for its own accepted fish contact on this viewer.
        internal void PresentBarbImpact(Vector3 point, Vector3 normal, Vector3 shaft)
        {
            if (!_model) return;
            if (!fxSkin) fxSkin = _model.GetComponent<CatchFishModel>();
            if (fxSkin) fxSkin.ReactToBarb(normal);
            var look = FishingArt.Active;
            var fish = FishingArt.For(SpeciesId);
            var surface = point + normal * .018f;
            FishingWake.Emit(surface, normal, shaft, .36f*fish.wakeSize, .57f*fish.wakeSize,
                look.deflection*.8f, .48f*look.duration, true, look.wakeForm, look.travelSpeed, look.currentVisibility);
            WaterFx.Emit(WaterFxKind.Impact, surface, normal, 1f, scale: fish.wakeSize * .46f,
                fishing: look.Water(2, true, 1.18f, .9f, .82f));
            // Air opens away from the entry wound. The larger lobes lead the small trailing grains.
            var outgoing = (normal * .82f - shaft * .32f + Vector3.up * .19f).normalized;
            WaterFx.Emit(WaterFxKind.BubbleBurst, surface, outgoing, 1f, waterVelocity * .35f,
                look.bubbleSize * fish.bubbleSize * .47f, .048f * fish.wakeSize,
                fishing: look.Air(fish.contactBubbles, true));
            FishingArt.Mark("contact", surface);
        }

        void PresentFx(FishSnapshot state, bool visible)
        {
            if (!_model) return;
            bool continuous = fxInitialized && fxCargo == state.CaptureId && fxVisible;
            bool capture = continuous && fxMode != FishMode.Captured && state.Mode == FishMode.Captured;
            bool newTug = continuous && visible && state.TugSequence != fxTugSequence;
            if (newTug) RaidWorld.Instance?.Sounds?.Shot(WorldSound.FishTug, wakePosition);
            if (capture) RaidWorld.Instance?.Sounds?.Shot(WorldSound.FishCaught, lastWetPosition);
            if (continuous && state.Mode == FishMode.Escaped && fxMode != state.Mode)
                RaidWorld.Instance?.Sounds?.Shot(WorldSound.LineSlack, wakePosition);
            if (continuous && visible && state.Startled && !wasStartled)
                RaidWorld.Instance?.Sounds?.Shot(WorldSound.FishFlee, wakePosition);
            wasStartled = state.Startled;
            bool phaseChanged = continuous && visible && state.Behaviour != fxBehaviour;
            if (fxVisible != visible || fxCargo != state.CaptureId || !fxInitialized)
            {
                if (strokeSamples != null) Array.Clear(strokeSamples, 0, strokeSamples.Length);
                if (bubblePasses!=null) Array.Clear(bubblePasses,0,bubblePasses.Length);
                nextFlankPass=0;
                nextSample = nextFins = nextGills = nextBottom = releaseUntil = 0;
                releaseNumber = signalledRelease = 0;
            }

            fxInitialized = true;
            fxVisible = visible;
            fxCargo = state.CaptureId;
            fxTugSequence = state.TugSequence;
            fxMode = state.Mode;
            fxBehaviour = state.Behaviour;

            if (!WaterFx.PresentationEnabled) return;
            if (capture)
            {
                var catchLook = FishingArt.Active;
                WaterFx.Emit(WaterFxKind.Feedback, lastWetPosition, Vector3.up, .85f,
                    scale: 1.15f, fishing: catchLook.Water(2, true, 1f, .8f, .65f));
                WaterFx.Emit(WaterFxKind.MicroBubbles, lastWetPosition, Vector3.up, .8f,
                    waterVelocity * .2f, catchLook.bubbleSize, .05f, fishing: catchLook.Air(5, true, .58f));
                FishingArt.Mark("caught", lastWetPosition);
            }
            if (!visible || state.Mode == FishMode.Captured || state.Mode == FishMode.Transported) return;
            lastWetPosition = wakePosition;
            if (!fxViewer || !fxViewer.isActiveAndEnabled) fxViewer = Camera.main;
            if (!fxViewer) return;
            float distanceSq = (fxViewer.transform.position - wakePosition).sqrMagnitude;
            if (distanceSq > 35f * 35f) return;
            if (!fxRig) fxRig = CreatureVfxRig.GetOrBind(_model.transform, SpeciesId);
            if (!fxRig || !fxRig.Profile) return;

            float now = Time.time;
            if (newTug)
            {
                releaseNumber++;
                releaseUntil = now + .28f;
            }
            if (phaseChanged && state.Behaviour == FishBehaviour.SurgeWindup) FishingArt.Mark("windup", wakePosition);
            if (phaseChanged && state.Behaviour == FishBehaviour.Weakened) FishingArt.Mark("weakened", wakePosition);
            if (!phaseChanged && !newTug && now < nextSample) return;
            nextSample = now + (distanceSq > 17f * 17f ? .055f : .015f);

            bool fighting = state.Mode >= FishMode.Hooked && state.Mode <= FishMode.Tired;
            float effort = state.Behaviour switch
            {
                FishBehaviour.Surge or FishBehaviour.LastEscape => 1f,
                FishBehaviour.HookShock or FishBehaviour.Flee => .83f,
                FishBehaviour.Lateral => .66f,
                FishBehaviour.SurgeWindup => .22f,
                FishBehaviour.Weakened => .09f,
                _ => fighting ? .37f : Mathf.Lerp(.05f, .52f, Mathf.InverseLerp(.28f, 3.4f, waterVelocity.magnitude))
            };
            var slots = fxRig.Profile.anchors;
            if (strokeSamples == null || strokeSamples.Length != slots.Length) strokeSamples = new Stroke[slots.Length];
            var look = FishingArt.Active;
            var fish = FishingArt.For(SpeciesId);
            bool vent = now >= nextGills && effort > .13f;
            bool brake = now >= nextFins && braking > 1.15f;
            bool ground = now >= nextBottom && (newTug || effort > .51f);

            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                if (slot == null || !slot.enabled || slot.intensity <= 0) continue;
                switch (slot.trigger)
                {
                    case CreatureTrigger.HardStroke:
                        if (fxRig.TrySampleIndex(i, out var fin))
                            StrokeWater(slot, fin, ref strokeSamples[i], look, fish, now, effort, fighting);
                        break;
                    case CreatureTrigger.DisturbedGround:
                        if (ground && slot.groundReach > 0 && fxRig.TrySampleIndex(i, out var belly))
                            WaterFx.Ground(belly.position, -waterVelocity, effort * slot.intensity, slot.groundReach,
                                fishing: look.Water(newTug ? 10 : 5, newTug, 1.6f, 1.35f, 1.08f));
                        break;
                    case CreatureTrigger.Swimming:
                    case CreatureTrigger.Braking:
                    case CreatureTrigger.Struggle:
                    case CreatureTrigger.Contact:
                        bool play = slot.trigger switch
                        {
                            CreatureTrigger.Swimming => vent,
                            CreatureTrigger.Braking => brake,
                            CreatureTrigger.Struggle => newTug,
                            _ => phaseChanged && state.Behaviour == FishBehaviour.HookShock
                        };
                        if (!play || !fxRig.TrySampleIndex(i, out var source)) break;
                        float power = slot.trigger == CreatureTrigger.Swimming ? .27f : .62f;
                        var axis = source.direction - waterVelocity.normalized * .25f;
                        if ((WaterFxKind)slot.effect is WaterFxKind.TailWash or WaterFxKind.Jet)
                        {
                            // The tail owns the strong packet. Other anatomical outlets only displace
                            // a small neighbouring volume, preserving clear water between beats.
                            float radius = (.19f + source.area) * fish.wakeSize * look.wakeWidth;
                            FishingWake.Emit(source.position, axis, _model.transform.forward, radius, radius*1.5f,
                                look.deflection * slot.intensity * power * .58f, .48f*look.duration, false, look.wakeForm, look.travelSpeed, look.currentVisibility);
                        }
                        else WaterFx.Emit((WaterFxKind)slot.effect, source.position, axis,
                            slot.intensity * power, source.velocity * slot.inheritedVelocity, Mathf.Clamp(.7f + source.area, .6f, 1.35f),
                            slot.shape == CreatureEmitterShape.Point ? 0 : source.area, slot.shape == CreatureEmitterShape.Disc);
                        break;
                }
            }
            PresentBubblePasses(now,look,fish);
            if (vent) nextGills = now + Mathf.Lerp(2.5f, 1.45f, effort);
            if (brake) nextFins = now + .53f;
            if (ground) nextBottom = now + .52f;
        }

        void StrokeWater(CreatureBinding slot, CreatureAnchorSample fin, ref Stroke memory,
            FishingArt.Look look, FishingArt.SpeciesWater fish, float now, float effort, bool fighting)
        {
            // Sample in the moving body's frame: turning or translating the entire fish does
            // not manufacture a stroke. TransformVector restores the actual metres per second.
            var model = _model.transform;
            Vector3 local = model.InverseTransformPoint(fin.position);
            float dt = now - memory.sampleTime;
            Vector3 sweep = memory.sampled && dt > .0001f && dt < .25f
                ? model.TransformVector((local - memory.bodyPoint) / dt) : Vector3.zero;
            memory.sampled = true;
            memory.bodyPoint = local;
            memory.sampleTime = now;
            bool wing = slot.part is CreaturePart.LeftWing or CreaturePart.RightWing;
            bool pectoral = slot.part is CreaturePart.LeftPectoralFin or CreaturePart.RightPectoralFin;
            bool tail = slot.part == CreaturePart.TailTip;
            bool ray = SpeciesId == "Sailray";
            bool main = wing || tail && !ray;
            bool paddle = main || pectoral;
            float kick = Vector3.Dot(sweep, wing || pectoral ? model.up : model.right);
            int side = Mathf.Abs(kick) >= fish.strokeThreshold ? (kick > 0 ? 1 : -1) : 0;
            bool startsBeat = side != 0 && side != memory.side;
            if (side != 0) memory.side = side;
            bool release = main && releaseNumber != 0 && memory.release != releaseNumber && now <= releaseUntil &&
                (sweep.sqrMagnitude > .09f || now >= releaseUntil - .16f);
            if (!release && (!startsBeat || now < memory.nextBeat || effort < .14f)) return;
            if (!release && fxBehaviour == FishBehaviour.SurgeWindup) return;
            if (release) memory.release = releaseNumber;
            memory.nextBeat = now + fish.strokeInterval * (fighting ? 1f : 2.3f);

            bool heavy = SpeciesId == "Bristlefish";
            Vector3 backward = -model.forward;
            Vector3 direction = sweep.sqrMagnitude > .018f ? (-sweep.normalized + backward * .31f).normalized :
                (fin.direction + backward * .6f).normalized;
            float reach = fish.wakeSize * (release ? 1.65f : Mathf.Lerp(.47f, 1.18f, effort));
            if (!paddle) reach *= .48f;
            Vector3 inherited = waterVelocity * slot.inheritedVelocity + direction * Mathf.Min(4f, sweep.magnitude);
            float radius = reach * look.wakeWidth * (wing ? .71f : pectoral ? .38f : .52f);
            float length = reach * look.wakeLength * (heavy ? 1.02f : .84f);
            float life = look.duration * (release ? .95f : heavy ? .78f : wing ? .72f : .50f);
            float force = look.deflection * slot.intensity * Mathf.Lerp(.40f,1.18f,effort) * (release ? 1.46f : 1f);
            if ((WaterFxKind)slot.effect is WaterFxKind.TailWash or WaterFxKind.Jet)
                FishingWake.Emit(fin.position, direction, model.forward, radius, length, force, life, release, look.wakeForm, look.travelSpeed, look.currentVisibility * Mathf.Lerp(.36f,1.06f,effort));
            else
                WaterFx.Emit((WaterFxKind)slot.effect,fin.position,direction,slot.intensity,inherited,reach,
                    fin.area*.55f,slot.shape == CreatureEmitterShape.Disc,look.Water(1,release));
            if (!paddle || effort < (fighting ? .36f : .15f)) return;
            if (!fxSkin) fxSkin=_model.GetComponent<CatchFishModel>();
            if (main) BeginBubblePass(now,effort,side,release,fish,fighting);
            if (!fighting) return;
            // The loose bubbles mark the torn-off end; most of the air now rides around the rear body.
            int bubbles = Mathf.Max(2,Mathf.RoundToInt((release ? fish.surgeBubbles : fish.strokeBubbles)*.46f));
            if (wing || pectoral) bubbles = Mathf.CeilToInt(bubbles * .5f);
            // The fin tears fine air into the return current. Only a strong release sheds larger pockets.
            float size = fish.bubbleSize * look.bubbleSize;
            WaterFx.Emit(WaterFxKind.MicroBubbles, fin.position + direction * .028f, direction, slot.intensity,
                inherited * .46f, size * .78f, fin.area * .58f, fishing: look.Air(bubbles, release, .82f));
            if (release && main)
                WaterFx.Emit(WaterFxKind.BubbleBurst, fin.position, backward, slot.intensity,
                    inherited * .33f, size * .66f, fin.area * .29f, fishing: look.Air(2, true, .66f));
            if (release && signalledRelease != releaseNumber)
            {
                signalledRelease = releaseNumber;
                FishingArt.Mark(fxBehaviour == FishBehaviour.LastEscape ? "lastEscape" : "surge", fin.position);
            }
            else if (!release) FishingArt.Mark("stroke", fin.position);
        }
    }
}
