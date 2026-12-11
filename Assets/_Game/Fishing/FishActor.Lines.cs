using UnityEngine;
using System.Collections.Generic;

namespace Raid
{
    public sealed partial class FishActor
    {
        sealed class HookLine
        {
            public int OwnerId;
            public HarpoonTool Tool;
            public HarpoonContact Contact;
            public FishingLine Spool;
            public float Distance, Tension, BlockedTime, TugSpeed, TurnLoad;
            public float TowSeparation, ReturnTugTime;
            public Vector3 PreviousAnchor;
            public Vector3 PullDirection;
            public bool Working, Paired, SlackRecovered;
            public bool Learner, ReleaseNeeded;
            public int LessonActions;
        }

        sealed class CrewHooks : FishingHooks<HookLine>
        {
            protected override int GetKeyForItem(HookLine line) => line.OwnerId;
        }

        readonly CrewHooks lines = new();
        HarpoonTool landingTool;
        FishFightBrain fight;
        FishFightInput fightInput;
        Vector3 fightHeading;
        int fightSeed;
        float deflectReadyAt;

        void DeflectOnce()
        {
            if (Time.time < deflectReadyAt) return;
            deflectReadyAt = Time.time + .6f;
            fight.Deflect();
        }

        public FishFightBrain FightBrain => fight;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal float RecoveryTowTravel {get; private set;}
        internal int GripTugSamples {get;private set;}
        internal float GripBaselineSpeed {get;private set;}
        internal float GripTargetSpeed {get;private set;}
#endif

        internal bool TryHook(HarpoonTool tool, HarpoonContact contact)
        {
            if (!IsServerInitialized || nightSuppressed || !_depthActive || _runtime == null || tool == null || tool.Motor.IsHelpless
                || goshaCarried || tool.Owner == null || !tool.Owner.IsActive || tool.HookedFish != null || _carrier != null
                || contact.target != NetworkObject || !contact.Resolve(out _, out var point, out _, out _)) return false;
            bool first = lines.Count == 0;
            if (first && (claimSerial!=0 || VacuumOwner!=0 || Mode != FishMode.Roam || DesiredState != FishMode.Roam || Time.time < hookAvailableAt)) return false;
            if (!first && (!RequiresPartner || DesiredState < FishMode.Hooked || DesiredState > FishMode.Tired)) return false;
            float length = Vector3.Distance(tool.FishingAnchor, point);
            if (!lines.Attach(new HookLine { OwnerId = tool.OwnerId, Tool = tool, Contact = contact,
                PreviousAnchor = tool.FishingAnchor, Spool = new FishingLine(length) })) return false;
            tool.UpdateFishingLine(length, 0);
            var state = _snapshot.Value;
            if (first)
            {
                exhaustedPullAnnounced = false;
                state.CrewResistance = 0;
                DesiredState = FishMode.Hooked;
                // One brain per fight: seeded from the catch so a replay with the same cargo id fights the same way.
                fightSeed = unchecked((int)_cargoId ^ (int)(_cargoId >> 32));
                var profile = tuning.FightProfile(SpeciesId);
                if (fight == null || fight.Profile != profile) fight = new FishFightBrain(profile, fightSeed);
                else fight.Reset(fightSeed);
                fightHeading = transform.forward;
                state.Stamina = Mathf.Max(1, tuning.initialStamina * power);
                state.Tension = 0;
                state.Behaviour = FishBehaviour.HookShock;
                state.TugStrength = 0;
            }
            else fight?.Shock();
            state.HookCount = lines.Count;
            state.HookSequence++;
            BeginLesson(ref state);
            _snapshot.Value = state;
            return true;
        }

        IEnumerable<string> LandingOwners(HarpoonTool winner)
        {
            yield return RaidWorld.Instance.ProgressKey(winner.Motor);
            if (RequiresPartner)
                foreach (var line in lines)
                    if (line.Tool != winner && line.BlockedTime == 0)
                    {
                        yield return RaidWorld.Instance.ProgressKey(line.Tool.Motor);
                    }
        }

        void ClearFishing()
        {
            EndLesson();
            foreach (var line in lines) if (line.Tool != null) line.Tool.NotifyFishLost(this);
            lines.Clear();
            landingTool = null;
            if (_carrier != null) _carrier.NotifyFishLost(this);
            _carrier = null;
        }

        public void ReleaseHook(HarpoonTool tool)
        {
            if (!IsServerInitialized || tool == null) return;
            if (_carrier == tool && Mode == FishMode.Captured)
            {
                _carrier = null;
                tool.NotifyFishLost(this);
                FleeFromLine(tool);
                DesiredState = FishMode.Roam;
                return;
            }
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines.At(i).Tool != tool) continue;
                RemoveLine(i);
                var state = _snapshot.Value;
                state.HookCount = lines.Count;
                state.Coordinated = false;
                _snapshot.Value = state;
                return;
            }
        }

        void RemoveLine(int index)
        {
            var tool = lines.At(index).Tool;
            lines.RemoveAt(index);
            if (lesson != null && lines.Count < (RequiresPartner ? 2 : 1)) EndLesson();
            if (tool != null) tool.NotifyFishLost(this);
            if (landingTool != null)
            {
                landingTool = null;
                DesiredState = Mode;
            }
            if (lines.Count != 0) return;
            if (tool != null) FleeFromLine(tool);
            DesiredState = Mode == FishMode.Roam ? FishMode.Roam : FishMode.Escaped;
        }

        void SampleLines(float dt)
        {
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                var line = lines.At(i);
                var tool = line.Tool;
                if (tool == null || !tool.IsServerInitialized || tool.Owner == null || !tool.Owner.IsActive
                    || tool.Motor.IsHelpless || tool.ActiveSlot != 0 || tool.HookedFish != this
                    || !line.Contact.Resolve(out _, out var contact, out _, out _))
                { RemoveLine(i); continue; }
                // The spool and the force use the diver's body, independent of where the gun is pointing.
                Vector3 anchor = tool.FishingAnchor;
                line.Distance = Vector3.Distance(anchor, contact);
                var direction=(anchor-transform.position).normalized;
                line.TurnLoad=line.PullDirection.sqrMagnitude>.01f && direction.sqrMagnitude>.01f
                    ? Mathf.Clamp01(Vector3.Angle(line.PullDirection,direction)/Mathf.Max(.01f,120*dt)) : 0;
                line.PullDirection=direction;
                if (tool.Reeling)
                    line.Spool.TakeUpApproach(line.Distance, Vector3.Dot(anchor - line.PreviousAnchor,
                        (contact - anchor).normalized));
                line.PreviousAnchor = anchor;
                bool blocked = SolidAhead(anchor, contact);
                line.BlockedTime = blocked ? line.BlockedTime + dt : 0;
                if (line.Distance > line.Tool.FishingRange || line.BlockedTime > tuning.obstructionGrace)
                { RemoveLine(i); continue; }
                line.SlackRecovered |= line.Spool.ObserveSlack(line.Distance, tuning.slackAllowance,
                    Vector3.Dot(tool.Motor.SwimmingVelocity, -line.PullDirection), !tool.Reeling && !blocked);
                line.Working = !blocked && tool.Reeling && line.Spool.Loaded(line.Distance, tuning.slackAllowance);
                line.Paired = false;
            }
            for (int i = 0; i < lines.Count; i++)
            {
                if (!lines.At(i).Working) continue;
                for (int j = i+1; j < lines.Count; j++)
                    if (lines.At(j).Working && Vector3.Dot(lines.At(i).PullDirection, lines.At(j).PullDirection) >= tuning.pullDirectionDot)
                        lines.At(i).Paired = lines.At(j).Paired = true;
            }
        }

        bool LandWithinReach()
        {
            if (lesson != null && !lesson.ReadyToLand) return false;
            int clearLines = 0;
            foreach (var line in lines)
                if (line.BlockedTime == 0) clearLines++;
            if (RequiresPartner && clearLines < 2) return false;
            foreach (var line in lines)
            {
                if (line.BlockedTime > 0 || (!RequiresPartner && !line.Tool.CanStowCatch(this))) continue;
                if (line.Distance > tuning.captureRange && !WithinHandReach(line.Tool.FishingAnchor) && !TouchesDiver(line.Tool.Motor)) continue;
                landingTool = line.Tool;
                DesiredState = FishMode.Captured;
                return true;
            }
            return false;
        }

        static readonly Collider[] nearbySurfaces = new Collider[32];
        bool TouchesDiver(DiverMotor diver)
        {
            if (_colliders.Length == 0) return false;
            var bounds = diver.BodyBounds;
            float radius = Mathf.Min(bounds.extents.x, bounds.extents.z);
            Vector3 axis = Vector3.up * Mathf.Max(0, bounds.extents.y - radius);
            Vector3 a = bounds.center - axis, b = bounds.center + axis;
            int mask = 1 << _colliders[0].gameObject.layer;
            // Controller.Move keeps a skin between the capsule and solid fish meshes.
            radius += diver.BodySkin;
            int count = Physics.OverlapCapsuleNonAlloc(a, b, radius, nearbySurfaces, mask, QueryTriggerInteraction.Collide);
            var hits = count < nearbySurfaces.Length ? nearbySurfaces : Physics.OverlapCapsule(a, b, radius, mask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < (hits == nearbySurfaces ? count : hits.Length); i++)
                if (System.Array.IndexOf(_colliders, hits[i]) >= 0) return true;
            return false;
        }

        bool WithinHandReach(Vector3 hand)
        {
            Vector3 toFish = transform.position - hand;
            if (toFish.sqrMagnitude <= tuning.captureRange * tuning.captureRange)
                return !SolidAhead(hand, transform.position);
            // A mesh ray can grab a near flank when the harpoon itself is on the far side.
            var approach = new Ray(hand, toFish.normalized);
            foreach (var surface in _colliders)
                if (surface.Raycast(approach, out var grip, tuning.captureRange) && !SolidAhead(hand, grip.point))
                    return true;
            return false;
        }

        bool exhaustedPullAnnounced;
        void PullAlongLine(Vector3 motion, bool exhausted)
        {
            if (motion.sqrMagnitude == 0 || SolidAhead(transform.position, transform.position + motion)) return;
            transform.position += motion;
            if (!exhausted || exhaustedPullAnnounced) return;
            exhaustedPullAnnounced = true;
            AnnounceExhaustedPull(transform.position);
        }

        [FishNet.Object.ObserversRpc]
        void AnnounceExhaustedPull(Vector3 position) =>
            RaidWorld.Instance?.Sounds?.Shot(WorldSound.ExhaustedCatch, position);

        void SimulateLine(ref FishSnapshot state, bool tired, float dt)
        {
            SampleLines(dt);
            if (TickLesson(ref state, dt)) return;
            if (LandWithinReach()) return;
            for (int i = lines.Count - 1; i >= 0; i--)
                if (lines.At(i).Tension >= 1) RemoveLine(i);
            state.HookCount = lines.Count;
            state.Coordinated = false;
            bool wasSoloTow = state.SoloTow;
            state.SoloTow = false;
            if (lines.Count == 0) { DesiredState = FishMode.Escaped; return; }
            if (fight == null) fight = new FishFightBrain(tuning.FightProfile(SpeciesId), fightSeed);
            var profile = fight.Profile;

            float maxStamina = Mathf.Max(1, tuning.initialStamina * power);
            float nearest = float.MaxValue;
            bool anyReeling = false, anyBlocked = false, anyPaired = false;
            int workingOwners = 0;
            foreach (var line in lines)
            {
                nearest = Mathf.Min(nearest, line.Distance);
                anyReeling |= line.Tool.Reeling;
                anyBlocked |= line.BlockedTime > 0;
                anyPaired |= line.Paired;
                if (line.Working) workingOwners++;
            }
            // Two harpoons in a partner fish already make it a crew catch: the fish must not run
            // away just because the two anglers do not hold the reel on exactly the same tick.
            bool teamHook = RequiresPartner && lines.Count >= 2;
            bool soloTow = FishingLine.RequiresSoloTow(RequiresPartner, anyPaired || teamHook);
            state.SoloTow = soloTow;
            bool crewPull = teamHook && workingOwners >= 2;
            if (RequiresPartner)
            {
                // One diver can hold the progress while the other cools their reel.
                // Both loaded lines overcome resistance, even from opposite flanks.
                float rate = crewPull ? 1f : workingOwners == 0 || soloTow ? -.24f : 0;
                state.CrewResistance = Mathf.Clamp01(state.CrewResistance + dt * rate /
                    Mathf.Max(.25f, tuning.crewResistanceSeconds));
            }
            fightInput.Dt = dt;
            fightInput.Stamina01 = Mathf.Clamp01(state.Stamina / maxStamina);
            fightInput.Distance01 = Mathf.Clamp01(nearest / Mathf.Max(1, tuning.maxRange));
            fightInput.Hooks = lines.Count;
            fightInput.Coordinated = anyPaired || crewPull;
            fightInput.Obstructed = anyBlocked;
            fightInput.Reeling = anyReeling;
            fightInput.NearHand = nearest <= tuning.captureRange * profile.lastEscapeRange;
            fightInput.Exhausted = tired || state.Stamina <= 0;
            if (!soloTow)
            {
                fight.Tick(in fightInput);
                state.Behaviour = fight.CurrentPhase;
                state.SurgeWarning = !tired && fight.SurgeWarning;
                state.Surging = !tired && fight.Surging;
                state.TugStrength = tired ? 0 : fight.TugStrength;
                if (fight.SurgeStarted && !tired)
                {
                    state.TugSequence++;
                    ThreatDirector.ReportStruggle(transform.position);
                }
            }
            else
            {
                state.Behaviour = FishBehaviour.Flee;
                state.SurgeWarning = false;
                state.Surging = false;
                state.TugStrength = tuning.soloHeavyFeedback;
            }
            HookLine fleeing = null;
            bool returnTug = false;
            foreach (var line in lines)
            {
                if (line.SlackRecovered)
                {
                    line.SlackRecovered = false;
                    line.ReturnTugTime = .42f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    RecoveryTowTravel = 0;
#endif
                    state.TugSequence++;
                    ThreatDirector.ReportStruggle(transform.position);
                }
                else line.ReturnTugTime = Mathf.Max(0, line.ReturnTugTime - dt);
                if (line.Spool.EscapingSlack && fleeing == null) fleeing = line;
                returnTug |= line.ReturnTugTime > 0;
            }
            if (returnTug)
            {
                state.Surging = true;
                state.SurgeWarning = false;
                state.TugStrength = Mathf.Max(state.TugStrength, .85f);
                state.Behaviour = FishBehaviour.Surge;
            }
            bool weakened = !soloTow && fight.Weakened;
            bool bolting = returnTug || (!soloTow && state.Surging && !tired);

            HookLine leader = null;
            state.Tension = 0;
            var world=RaidWorld.Instance;
            foreach (var line in lines)
            {
                bool working = !soloTow && line.Working && (!RequiresPartner || teamHook || line.Paired);
                var motor=line.Tool.Motor;
                float teamTiming=line.Paired||crewPull?(world?.SkillFactor(motor,SkillLine.SyncPull)??0):0;
                float reel=Mathf.Max(.1f,line.Tool.ReelMultiplier*(1+teamTiming));
                float lineStrength=1+(world?.SkillFactor(motor,SkillLine.Cable)??0);
                float brake=working ? world?.SkillFactor(motor,SkillLine.Brake)??0 : 0;
                float counter=world?.SkillFactor(motor,SkillLine.HarpoonResistance)??0;
                float resistance = soloTow ? 1f : state.Surging ? Mathf.Lerp(1, tuning.burstTensionMultiplier, state.TugStrength) : weakened ? profile.weakenedTension : 1;
                if (working)
                {
                    line.Spool.Wind(line.Distance, tuning.slackAllowance, tuning.reelSpeed * reel, dt);
                    state.Coordinated |= line.Paired || crewPull;
                    if (leader == null) leader = line;
                }
                else if (!soloTow && line.Tool.Reeling && line.BlockedTime == 0)
                    line.Spool.TakeUpSlack(line.Distance, tuning.reelSpeed * reel, dt);
                else if (!line.Working || !line.Tool.Reeling) line.Spool.Slip(line.Distance);
                bool taut = line.BlockedTime == 0 && line.Tension < 1 && line.Spool.Loaded(line.Distance, tuning.slackAllowance);
                bool strained = taut && (soloTow || line.Working || state.SurgeWarning || line.ReturnTugTime > 0);
                // A freely paying line cushions a solo tow. Holding the reel against the
                // same fish puts the normal load on the line even without a partner.
                float tensionScale = soloTow && !line.Tool.Reeling ? tuning.soloHeavyTensionMultiplier : 1f;
                if (line.Working)
                    resistance *= FishingLine.ApproachLoad(Vector3.Dot(motor.SwimmingVelocity, -line.PullDirection), tuning.reelSpeed);
                if (strained)
                    line.Tension += tuning.tensionRise * resistance * power * dt * tensionScale * (1+.20f*line.TurnLoad) * (1-brake) * (1-counter) /
                        (lineStrength*(line.Paired || crewPull ? 1 + tuning.assistBonus : 1));
                else line.Tension -= tuning.tensionRelease * dt;
                if(!soloTow && state.Surging && line.Tension>=1 && line.Tool.TryStabilizeDeepLine(out float reset))line.Tension=reset;
                line.Tension = Mathf.Clamp01(line.Tension);
                state.Tension = Mathf.Max(state.Tension, line.Tension);
                line.Tool.UpdateFishingLine(line.Spool.PaidOut, line.Tension, line.Spool.Slack(line.Distance));
                float tug = soloTow ? Mathf.Min(tuning.maxTugSpeed, tuning.soloHeavyTugSpeed * power)
                    : bolting ? Mathf.Min(tuning.maxTugSpeed, tuning.tugSpeed * power * state.TugStrength) : 0;
                if (soloTow && !returnTug)
                {
                    if (!wasSoloTow || line.TowSeparation <= 0)
                        line.TowSeparation = Vector3.Distance(transform.position, line.Tool.FishingAnchor);
                    // Settle at the line length with the outward swimmer's radial speed.
                    // A stretched line catches up smoothly and a slack line unloads progressively.
                    float gap = Vector3.Distance(transform.position, line.Tool.FishingAnchor) - line.TowSeparation;
                    float outward = Mathf.Clamp01(Vector3.Dot(fightHeading, -line.PullDirection));
                    float pace = tuning.escapeSpeed * power * tuning.soloHeavyEscapeSpeedMultiplier;
                    tug = line.BlockedTime > 0 ? 0 : Mathf.Clamp(pace * outward + gap * 2f, 0, tug);
                }
                if(line.Tool.IsAssisted)
                {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    float beforeGrip=tug;
#endif
                    tug*=tuning.gripTugMultiplier;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if(taut && beforeGrip>0)
                    {
                        GripTugSamples++;GripBaselineSpeed=beforeGrip;GripTargetSpeed=tug;
                    }
#endif
                }
                if(line.Tool.IsPulled)tug*=Mathf.Clamp(line.Tool.friendTetherTuning.towedFishingDragMultiplier,.1f,1f);
                float acceleration = soloTow ? tuning.soloHeavyTugAcceleration : tuning.tugAcceleration;
                // The heavy solo tow follows body separation; its animated barb can briefly swing inward.
                bool towingBody = soloTow && !line.Spool.EscapingSlack && line.BlockedTime == 0;
                line.TugSpeed = towingBody || taut ? Mathf.MoveTowards(line.TugSpeed, tug, acceleration * dt) : 0;
                if (line.TugSpeed > 0 && line.Distance > tuning.captureRange)
                {
                    var towardFish = -line.PullDirection;
                    float damp=world?.SkillFactor(motor,SkillLine.Damper)??0;
                    float stability=Mathf.Clamp(world?.SkillFactor(motor,SkillLine.TugStability)??0,0,.31f);
                    // Reduce the strength of horizontal pulls while keeping the force on the same axis.
                    float horizontal = Vector3.ProjectOnPlane(towardFish, Vector3.up).magnitude;
                    Vector3 tugMotion = towardFish * (line.TugSpeed * dt * (1-damp) * (1-stability*horizontal));
                    float verticalLimit = Mathf.Max(0, motor.tuning.verticalSpeed) * dt;
                    tugMotion.y = Mathf.Clamp(tugMotion.y, -verticalLimit, verticalLimit);
                    // Sweep the controller while exempting forced ascent from the swimmer's own ascent penalty.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    Vector3 beforeTug=motor.transform.position;
#endif
                    motor.ApplyTetherMotion(tugMotion);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if (line.ReturnTugTime>0) RecoveryTowTravel+=Vector3.Dot(motor.transform.position-beforeTug,towardFish);
#endif
                }
            }

            var lead = leader ?? fleeing ?? lines.At(0);
            Vector3 away = -lead.PullDirection;
            if (away.sqrMagnitude < .01f) away = transform.forward;
            Vector3 side = Vector3.Cross(Vector3.up, away);
            if (side.sqrMagnitude < .01f) side = transform.right;
            side.Normalize();

            // During a surge the fish bolts away and the taut line drags the angler after it.
            if (leader != null && !bolting)
            {
                float assistance=leader.Paired||crewPull?1+tuning.assistBonus+(world?.SkillFactor(leader.Tool.Motor,SkillLine.SyncPull)??0):1;
                float speed = tuning.reelSpeed * Mathf.Clamp(leader.Tool.ReelMultiplier,.1f,2.2f)
                    * (weakened ? 1.35f : 1) * assistance;
                // Move only the excess separation. A diver swimming towards a slack line cannot pull the fish.
                float excess = Mathf.Max(0, leader.Distance - leader.Spool.PaidOut);
                Vector3 motion = leader.PullDirection * Mathf.Min(excess, speed * dt);
                PullAlongLine(motion, tired);
                // Lateral arcs under the reel: sideways within the paid-out line, so the fish
                // swings across the diver instead of walking straight to the hand.
                if (!tired && Nereid.NereidVessel.Active != null) StruggleSideways(leader, side, dt);
                if (!tired) StruggleFace(away, side, dt);
                float fatigue=1+(world?.SkillFactor(leader.Tool.Motor,SkillLine.Tip)??0);
                if (teamHook) fatigue *= Mathf.Lerp(.65f, 1.65f, state.CrewResistance);
                state.Stamina = Mathf.Max(0, state.Stamina - tuning.exhaustionRate * dt * assistance * fatigue);
                if (state.Stamina <= 0 && !tired) DesiredState = FishMode.Tired;
            }
            else
            {
                float escape = tuning.escapeSpeed * power * (soloTow ? tuning.soloHeavyEscapeSpeedMultiplier : tired ? .10f
                    : state.Surging ? Mathf.Lerp(1, profile.surgeSpeedMultiplier, state.TugStrength)
                    : weakened ? profile.weakenedSpeedMultiplier : 1);
                if (fleeing != null)
                    escape = Mathf.Max(escape, tuning.reelSpeed * 1.5f);
                Vector3 desired = away;
                if (soloTow)
                    desired = (away + side * (tuning.soloTowArc * Mathf.Sin(_clock * .64f + fightSeed % 19))).normalized;
                else if (Nereid.NereidVessel.Active != null && !tired && !bolting)
                    desired = (away + side * fight.Lateral * profile.lateralStrength).normalized;
                Vector3 dir = ClearHeading(transform.position, desired, 1);
                if (dir != desired && Vector3.Dot(dir, side * Mathf.Sign(fight.Lateral)) < 0) DeflectOnce();
                if (state.Behaviour == FishBehaviour.Lateral) escape *= 1.6f;
                // A surge starts in the escape direction. Normal swimming retains the species' turn inertia.
                fightHeading = fleeing != null || bolting || fightHeading.sqrMagnitude < .01f ? dir :
                    Vector3.RotateTowards(fightHeading, dir, profile.turnRate * dt, 0);
                Vector3 move = fightHeading * (escape * dt);
                if ((!bolting || Vector3.Dot(fightHeading, away) > 0f) &&
                    !SolidAhead(transform.position, transform.position + move)) transform.position += move;
                else DeflectOnce();
                FaceSwim(fightHeading, dt, tired ? 1.75f : profile.turnRate);
                if (!soloTow)
                {
                    if (!tired && state.Surging) state.Stamina = Mathf.Max(0, state.Stamina - tuning.exhaustionRate * profile.surgeFatigue * state.TugStrength * dt);
                    else if (!tired) state.Stamina = Mathf.Min(maxStamina, state.Stamina + tuning.staminaRecovery * dt * (weakened ? profile.weakenedRecovery : 1));
                }
            }
        }

        // Sideways drift while being wound in. Bounded by the paid-out line and the reef.
        void StruggleSideways(HookLine leader, Vector3 side, float dt)
        {
            float lateral = fight.Lateral * fight.Profile.lateralStrength * (Behaviour == FishBehaviour.Surge ? 1.4f : 1);
            if (Mathf.Abs(lateral) < .01f) return;
            Vector3 step = side * (lateral * dt);
            Vector3 next = transform.position + step;
            // Slide across the taut line while the reel closes any existing overrun at its own speed.
            Vector3 anchor = leader.Tool.FishingAnchor;
            float reach = Mathf.Max(leader.Spool.PaidOut + tuning.slackAllowance,
                Vector3.Distance(transform.position, anchor));
            Vector3 offset = next - anchor;
            if (offset.sqrMagnitude > reach * reach)
            {
                next = anchor + offset.normalized * reach;
                if ((next - transform.position).sqrMagnitude < step.sqrMagnitude * .04f) { DeflectOnce(); return; }
            }
            if (SolidAhead(transform.position, next)) { DeflectOnce(); return; }
            transform.position = next;
        }

        void StruggleFace(Vector3 away, Vector3 side, float dt)
        {
            Vector3 face = away + side * fight.Lateral * (Behaviour == FishBehaviour.Surge ? .6f : .35f);
            fightHeading = Vector3.RotateTowards(fightHeading.sqrMagnitude < .01f ? face.normalized : fightHeading, face.normalized, fight.Profile.turnRate * dt, 0);
            FaceSwim(fightHeading, dt, fight.Profile.turnRate);
        }
    }
}
