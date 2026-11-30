using UnityEngine;

namespace Raid
{
    // РЎС‚Р°Р»РєРµСЂ: the reef stalker. Server-only hunt cycle; every number comes from PredatorProfile.
    // Patrol в†’ (sight | struggle noise в†’ Investigate) в†’ Circle в†’ Display в†’ Pursuit в†’ Overshoot в†’ Circle again or Recovery.
    public sealed partial class ThreatDirector
    {
        public PredatorProfile anglerProfile;
        bool ownsProfile;
        readonly Collider[] biteOverlaps = new Collider[8];
        System.Random anglerRandom;
        DiverMotor anglerTarget;
        Vector3 anglerGoal, noisePoint, overshootAim;
        float anglerClock, anglerSenseAt, anglerNoticed, anglerBlind, anglerGoalAt;
        float circleRadius, circleHeight, arcRemaining, stalkRemaining, overshootTravelled;
        float noiseUntil, noiseCooldownUntil;
        int circleDirection = 1, territoryIndex, anglerHits, anglerBites, anglerPasses;
        bool anglerBit, firstAnglerArrival;
        public enum ReefPass : byte { Open, Crossing, IntoCover, InCover, Emerging, Overhead }
        Vector3 surveyGoal, lastSeenDiver, shadowPoint, farRim, shadowDrift;
        float hiddenFor, routeUntil;
        float surveyFor, nextScatter, departureUntil;

        PredatorProfile P => anglerProfile;
        float HunterRadius => P.bodyRadius * Nereid.DefenseAtmosphereView.Stock.bodyScale;
        float BiteRadius => P.biteRadius * Nereid.DefenseAtmosphereView.Stock.bodyScale;
        float AnglerScale => (depthTier > 1 ? P.deepSpeedMultiplier : 1)*NightSpeed;
        public bool AnglerPresent => reefState.Value.Active && (Nereid.NereidVessel.Active
            ? TryGetOceanStalker(out _) : state.Value.PredatorHealth > 0);
        public int BiteSequence => state.Value.BiteSequence;
        public int BiteVictim => state.Value.BiteVictim;
        public Vector3 BiteDirection => state.Value.BiteDirection;
        static bool Hunting(HuntStage stage) => stage != HuntStage.Watching && stage != HuntStage.Recovery;

        void EnsureProfile()
        {
            if (anglerProfile != null) return;
            anglerProfile = ScriptableObject.CreateInstance<PredatorProfile>();
            ownsProfile = true;
        }

        void ResetAngler()
        {
            anglerRandom = MarineSpawn.NewStream(anglerProfile == null ? 0 : anglerProfile.seed);
            firstAnglerArrival = true;
            anglerTarget = null;
            anglerClock = anglerSenseAt = anglerNoticed = anglerBlind = anglerGoalAt = 0;
            noiseUntil = noiseCooldownUntil = nextScatter = departureUntil = 0;
            territoryIndex = anglerHits = anglerBites = anglerPasses = 0;
            anglerBit = false;
            anglerGoal = Vector3.zero;
        }

        float Rand(float min, float max) => Mathf.Lerp(min, max, (float)anglerRandom.NextDouble());
        Vector3 TerritoryCentre(int index)
        {
            var marker=Nereid.ExpeditionLayout.At(SpawnLayout?.anglerTerritories,index);
            if(marker)return marker.position;
            var offsets=P.territoryOffsets;
            return tuning.predatorSpawn+(offsets is {Length:>0}?offsets[Mathf.Clamp(index,0,offsets.Length-1)]:Vector3.zero);
        }
        int TerritoryCount => SpawnLayout?.anglerTerritories is {Length:>0} points
            ?points.Length:Mathf.Max(1,P.territoryOffsets?.Length??0);

        Vector3 Home(Vector3 from)
        {
            Vector3 best = TerritoryCentre(0);
            for (int i = 1; i < TerritoryCount; i++)
            {
                Vector3 centre = TerritoryCentre(i);
                if ((centre - from).sqrMagnitude < (best - from).sqrMagnitude) best = centre;
            }
            return best;
        }

        bool BeyondLeash(Vector3 position) => (Home(position) - position).sqrMagnitude > P.leashDistance * P.leashDistance;

        // A fish fighting on a line is loud. Only a patrolling angler within earshot reacts, and not more often than the cooldown.
        public static void ReportStruggle(Vector3 point)
        {
            var director = Instance;
            if (director == null || !director.IsServerInitialized || director.anglerProfile == null) return;
            director.HearStruggle(point);
        }

        void HearStruggle(Vector3 point)
        {
            if (Nereid.NereidVessel.Active == null || !reefState.Value.Active || Time.time < noiseCooldownUntil) return;
            var main = state.Value;
            if (main.PredatorHealth <= 0 || main.AnglerStage != HuntStage.Watching) return;
            if ((point - main.PredatorPosition).sqrMagnitude > P.noiseDistance * P.noiseDistance || ReefHabitats.InShelter(point)) return;
            noisePoint = point;
            noiseUntil = Time.time + P.noiseMemory;
            noiseCooldownUntil = Time.time + P.noiseCooldown;
            main.AnglerStage = HuntStage.Investigate;
            anglerTarget = null;
            anglerSenseAt = 0;
            state.Value = main;
        }

        void TickAngler(ref ThreatSnapshot main, float dt)
        {
            if (main.PredatorHealth <= 0)
            {
                main.AnglerStage = HuntStage.Watching;
                anglerTarget = null;
                respawn -= dt;
                if (respawn <= 0) TryReturnAngler(ref main);
                return;
            }
            if (Hunting(main.AnglerStage) && BeyondLeash(main.PredatorPosition))
            {
                AnglerRecover(ref main, P.lostInterestCooldown);
                return;
            }
            // Use the same authoritative fright response as a near-miss with a harpoon.
            // A passing flank disturbs only fish within a few body lengths.
            if (Time.time >= nextScatter)
            {
                nextScatter = Time.time + .85f;
                float radius = main.AnglerStage == HuntStage.Pursuit ? 4.5f : 2.8f;
                FishActor.ScatterFromDefense(main.PredatorPosition + main.AnglerHeading * (radius * .45f), radius, 1.15f, depthTier);
            }
            switch (main.AnglerStage)
            {
                case HuntStage.Recovery:
                    if (Time.time < departureUntil)
                        FollowSurveyPoint(ref main, P.recoverySpeed, dt);
                    else
                        AnglerPatrolStep(ref main, P.recoverySpeed, dt, true);
                    predatorCooldown -= dt;
                    if (predatorCooldown <= 0) main.AnglerStage = HuntStage.Watching;
                    return;
                case HuntStage.Watching: TickWatching(ref main, dt); return;
                case HuntStage.Survey: TickSurvey(ref main, dt); return;
                case HuntStage.Investigate: TickInvestigate(ref main, dt); return;
                case HuntStage.Circle: TickCircle(ref main, dt); return;
                case HuntStage.Display: TickDisplay(ref main, dt); return;
                case HuntStage.Pursuit: TickPursuit(ref main, dt); return;
                case HuntStage.Overshoot: TickOvershoot(ref main, dt); return;
            }
        }

        void TickWatching(ref ThreatSnapshot main, float dt)
        {
            AnglerPatrolStep(ref main, P.patrolSpeed, dt, false);
            if (Time.time < anglerSenseAt) return;
            anglerSenseAt = Time.time + P.sensePeriod;
            var seen = NearestVisible(main.PredatorPosition, P.surveyDistance * AnglerScale);
            if (seen == null) { anglerNoticed = 0; return; }
            anglerNoticed += P.sensePeriod;
            if (anglerNoticed < P.senseDelay) return;
            BeginObservation(ref main, seen);
        }

        void TickInvestigate(ref ThreatSnapshot main, float dt)
        {
            Vector3 step = SwimToward(main.PredatorPosition, noisePoint, P.investigateSpeed * AnglerScale * dt, HunterRadius);
            FaceTravel(ref main, step, dt);
            main.PredatorPosition = step;
            if (Time.time >= anglerSenseAt)
            {
                anglerSenseAt = Time.time + P.sensePeriod;
                var seen = NearestVisible(main.PredatorPosition, P.surveyDistance * AnglerScale);
                if (seen != null) { BeginObservation(ref main, seen); return; }
            }
            bool arrived = (noisePoint - main.PredatorPosition).sqrMagnitude < HunterRadius * HunterRadius * 9;
            if (arrived || Time.time > noiseUntil) AnglerRecover(ref main, P.lostInterestCooldown);
        }

        void BeginObservation(ref ThreatSnapshot main, DiverMotor target)
        {
            Vector3 centre = BodyPoint(target);
            Vector3 offset = main.PredatorPosition - centre;
            if (offset.sqrMagnitude <= P.senseDistance * P.senseDistance * AnglerScale * AnglerScale)
            {
                BeginCircle(ref main, target);
                return;
            }

            anglerTarget = target;
            anglerBlind = 0;
            lastSeenDiver = centre;
            circleDirection = anglerRandom.Next(2) == 0 ? -1 : 1;
            Vector3 radial = Vector3.ProjectOnPlane(offset, Vector3.up).normalized;
            if (radial.sqrMagnitude < .01f) radial = Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, radial) * circleDirection;
            surveyFor = Rand(P.surveySeconds.x, P.surveySeconds.y);
            main.Passage = ReefPass.Open;
            routeUntil = Time.time + 24;
            bool openFirst = offset.sqrMagnitude > P.openPassDistance * P.openPassDistance ||
                anglerRandom.NextDouble() < P.openPassChance;
            bool openLane = openFirst && FindPelagicCrossing(main.PredatorPosition, centre, radial, side);
            if (!openLane && FindReefCrossing(centre + Vector3.up * .35f, main.PredatorPosition, radial, side))
                main.Passage = ReefPass.Crossing;
            else if (!openLane)
            {
                // In open water she banks across the fishing lane or rises over the diver.
                // Cover is never imitated by hiding the renderer.
                surveyGoal = centre + radial * Rand(6, 10) + side * Rand(6, 11);
                var high = centre + side * Rand(2, 4) + Vector3.up * Rand(3.6f, 5);
                if (anglerRandom.Next(3) == 0 && SurveyLegClear(main.PredatorPosition,high))
                {
                    surveyGoal = high;
                    main.Passage = ReefPass.Overhead;
                    surveyFor = Mathf.Max(surveyFor, Vector3.Distance(main.PredatorPosition, high) / P.surveySpeed);
                }
            }
            main.AnglerStage = HuntStage.Survey;
        }

        bool FindPelagicCrossing(Vector3 from, Vector3 centre, Vector3 radial, Vector3 side)
        {
            foreach (float sign in BothSides)
            {
                Vector3 across = side * sign * P.openPassWidth;
                Vector3 goal = centre + radial * Mathf.Min(P.openPassDistance, Vector3.Distance(from, centre))
                    + across + Vector3.up * Rand(-1.4f, 2.2f);
                if (!SurveyLegClear(from, goal) || !PredatorClear(centre, Vector3.Lerp(from, goal, .52f), 0)) continue;
                surveyGoal = goal;
                surveyFor = Vector3.Distance(from, goal) / (P.surveySpeed * AnglerScale);
                routeUntil = Time.time + surveyFor + 3;
                return true;
            }
            return false;
        }

        static readonly float[] BothSides = { 1, -1 };

        bool SurveyLegClear(Vector3 start, Vector3 finish) =>
            !BeyondLeash(finish) && MarineSpawn.InOpenWater(depthTier, finish, HunterRadius + .1f) &&
            PredatorClear(start, finish, HunterRadius);

        // Sample the solid reef in the diver's line of sight. A usable route needs *two* visible
        // shoulders with open swimming legs to the same concealed point on the far side.
        bool FindReefCrossing(Vector3 eye, Vector3 from, Vector3 radial, Vector3 side)
        {
            for (int bearing = 0; bearing < 13; bearing++)
            {
                int step = (bearing + 1) / 2;
                float angle = step * 14f * (bearing % 2 == 0 ? -circleDirection : circleDirection);
                var flat = Quaternion.AngleAxis(angle,Vector3.up) * radial;
                for (int layer = 0; layer < 3; layer++)
                {
                    var ray = (flat + Vector3.up * (.08f - layer * .25f)).normalized;
                    if (!Physics.Raycast(eye,ray,out var hit,P.surveyDistance + 3,obstacleMask,QueryTriggerInteraction.Ignore) ||
                        hit.distance < 3 || hit.normal.y > .86f || !hit.collider.GetComponentInParent<Nereid.NereidReef>()) continue;
                    var tangent = Vector3.Cross(Vector3.up,flat);
                    if (Vector3.Dot(tangent,side) < 0) tangent = -tangent;
                    for (float behind = 3.2f; behind < 10; behind += 2.8f)
                    {
                        // Stay level behind the rock when looking down from above the lip.
                        var shade = hit.point + flat * behind;
                        if (!MarineSpawn.InOpenWater(depthTier,shade,HunterRadius+.15f) ||
                            PredatorClear(eye,shade+Vector3.up*.55f,0) ||
                            PredatorClear(eye,shade+tangent*.95f,0) || PredatorClear(eye,shade-tangent*.95f,0)) continue;
                        Vector3 near = default, far = default;
                        bool nearFound = false, farFound = false;
                        for (float width = 3; width <= 11; width += 2)
                        {
                            TryRim(shade+tangent*width, ref near,ref nearFound);
                            TryRim(shade-tangent*width, ref far,ref farFound);
                            if (nearFound && farFound) break;
                        }
                        if (!nearFound || !farFound) continue;
                        if (Vector3.SqrMagnitude(far-from) < Vector3.SqrMagnitude(near-from)) (near,far) = (far,near);
                        if (!SurveyLegClear(from,near))
                        {
                            if (!SurveyLegClear(from,far)) continue;
                            (near,far) = (far,near);
                        }
                        surveyGoal = near;
                        shadowPoint = shade;
                        farRim = far;
                        var drift = shade + (far-shade).normalized * 1.45f;
                        shadowDrift = SurveyLegClear(shade,drift) && !PredatorClear(eye,drift,0) ? drift : shade;
                        hiddenFor = Rand(P.coverSeconds.x, P.coverSeconds.y);
                        routeUntil = Time.time + hiddenFor + 6 + (Vector3.Distance(from,near) +
                            Vector3.Distance(near,shade) + Vector3.Distance(shade,far)) / P.surveySpeed;
                        return true;

                        void TryRim(Vector3 water,ref Vector3 rim,ref bool found)
                        {
                            if (found || !PredatorClear(eye,water,0) || !SurveyLegClear(shade,water)) return;
                            rim = water; found = true;
                        }
                    }
                }
            }
            return false;
        }

        void FollowSurveyPoint(ref ThreatSnapshot main, float speed, float dt)
        {
            Vector3 step = SwimToward(main.PredatorPosition, surveyGoal, speed * AnglerScale * dt, HunterRadius);
            FaceTravel(ref main, step, dt);
            main.PredatorPosition = step;
        }

        void TickSurvey(ref ThreatSnapshot main, float dt)
        {
            if (!CanPursue(anglerTarget))
            {
                AnglerRecover(ref main, P.surveyCooldown);
                return;
            }

            Vector3 centre = BodyPoint(anglerTarget);
            float distance = Vector3.Distance(centre, main.PredatorPosition);
            bool visible = ClearTo(main.PredatorPosition, anglerTarget);
            if (visible) { lastSeenDiver = centre; anglerBlind = 0; }
            else anglerBlind += dt;
            bool coveredRoute = main.Passage is ReefPass.Crossing or ReefPass.IntoCover or ReefPass.InCover or ReefPass.Emerging;
            if (distance > P.surveyDistance * AnglerScale * 1.55f || Time.time > routeUntil ||
                (!coveredRoute && anglerBlind > P.losLossTimeout * 2.5f))
            {
                AnglerRecover(ref main, P.surveyCooldown);
                return;
            }
            if (visible && distance < P.senseDistance && main.Passage != ReefPass.Overhead)
            {
                BeginCircle(ref main, anglerTarget);
                return;
            }
            if (main.Passage == ReefPass.InCover)
            {
                FollowSurveyPoint(ref main,.48f,dt);
                hiddenFor -= dt;
                if (hiddenFor > 0) return;
                surveyGoal = farRim; main.Passage = ReefPass.Emerging;
            }
            FollowSurveyPoint(ref main, P.surveySpeed, dt);
            if (coveredRoute)
            {
                if ((surveyGoal-main.PredatorPosition).sqrMagnitude > .35f) return;
                switch (main.Passage)
                {
                    case ReefPass.Crossing: surveyGoal=shadowPoint; main.Passage=ReefPass.IntoCover; return;
                    case ReefPass.IntoCover: surveyGoal=shadowDrift; main.Passage=ReefPass.InCover; return;
                    case ReefPass.Emerging: break;
                }
            }
            else
            {
                surveyFor -= dt;
                if (surveyFor > 0) return;
            }
            bool noisy = anglerTarget.TryGetComponent<HarpoonTool>(out var tool) && tool.HookedFish != null;
            if (visible && anglerRandom.NextDouble() < (noisy ? P.surveyFishingInterest : P.surveyInterest))
                BeginCircle(ref main, anglerTarget);
            else AnglerRecover(ref main, P.surveyCooldown);
        }

        void BeginCircle(ref ThreatSnapshot main, DiverMotor target)
        {
            anglerTarget = target;
            lastSeenDiver = BodyPoint(target);
            anglerBlind = 0;
            stalkRemaining = Rand(P.stalkSecondsMin, P.stalkSecondsMax);
            NewArc();
            main.AnglerStage = HuntStage.Circle;
        }

        void NewArc()
        {
            if (anglerRandom.NextDouble() < P.arcReverseChance) circleDirection = -circleDirection;
            circleRadius = Rand(P.circleRadiusMin, P.circleRadiusMax);
            circleHeight = Rand(-P.circleHeightVariation, P.circleHeightVariation);
            arcRemaining = Rand(P.arcSecondsMin, P.arcSecondsMax);
        }

        // Returns false when the hunt should end: shelter, death, long loss of sight.
        bool TrackTarget(ref ThreatSnapshot main, float dt)
        {
            if (!CanPursue(anglerTarget)) return false;
            if (ClearTo(main.PredatorPosition, anglerTarget)) { lastSeenDiver = BodyPoint(anglerTarget); anglerBlind = 0; }
            else anglerBlind += dt;
            return anglerBlind <= P.losLossTimeout;
        }

        void TickCircle(ref ThreatSnapshot main, float dt)
        {
            if (!TrackTarget(ref main, dt)) { AnglerRecover(ref main, P.lostInterestCooldown); return; }
            Vector3 centre = BodyPoint(anglerTarget);
            Vector3 flat = main.PredatorPosition - centre;
            flat.y = 0;
            float radius = flat.magnitude;
            if (radius < .5f) { flat = Vector3.Cross(main.AnglerHeading, Vector3.up); radius = .5f; }
            float angle = Mathf.Atan2(flat.z, flat.x);
            float nextRadius = Mathf.MoveTowards(radius, circleRadius, P.circleRadialSpeed * AnglerScale * dt);
            angle += circleDirection * P.circleSpeed * AnglerScale * dt / Mathf.Max(nextRadius, 1);
            Vector3 goal = centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * nextRadius + Vector3.up * circleHeight;
            Vector3 step = SwimToward(main.PredatorPosition, goal, P.circleSpeed * AnglerScale * dt, HunterRadius);
            if ((step - main.PredatorPosition).sqrMagnitude < .000001f) { circleDirection = -circleDirection; NewArc(); }
            FaceTravel(ref main, step, dt);
            main.PredatorPosition = step;

            arcRemaining -= dt;
            if (arcRemaining <= 0) NewArc();
            stalkRemaining -= dt;
            flat = main.PredatorPosition - centre;
            flat.y = 0;
            bool close = (main.PredatorPosition - centre).sqrMagnitude <= P.closeStrikeDistance * P.closeStrikeDistance;
            if ((stalkRemaining > 0 && !close) || anglerBlind > 0 || flat.sqrMagnitude > P.circleRadiusMax * P.circleRadiusMax) return;
            main.AnglerStage = HuntStage.Display;
            anglerClock = Rand(P.telegraphMin, P.telegraphMax);
        }

        void TickDisplay(ref ThreatSnapshot main, float dt)
        {
            // A telegraph survives brief occlusion; the charge itself is stopped by stone anyway.
            if (!TrackTarget(ref main, dt) || Vector3.Distance(main.PredatorPosition, BodyPoint(anglerTarget)) > P.circleRadiusMax)
            {
                AnglerRecover(ref main, P.lostInterestCooldown);
                return;
            }
            anglerClock -= dt;
            if (anglerClock > P.aimLockSeconds)
            {
                Vector3 at = BodyPoint(anglerTarget) - main.PredatorPosition;
                if (at.sqrMagnitude > .001f)
                    main.AnglerHeading = Vector3.RotateTowards(main.AnglerHeading, at.normalized, dt * P.telegraphTurnRate, 0);
            }
            // The body stops and rears back from the target: a readable wind-up before the lunge.
            Vector3 drift = main.PredatorPosition - main.AnglerHeading * (P.telegraphDrift * dt);
            if (PredatorClear(main.PredatorPosition, drift, HunterRadius)) main.PredatorPosition = drift;
            if (anglerClock > 0) return;
            main.AnglerStage = HuntStage.Pursuit;
            anglerClock = P.chargeMaxSeconds;
            anglerBit = false;
        }

        // The charge is committed: heading stays locked. A swept bite sphere along the step must touch a diver's body collider.
        void TickPursuit(ref ThreatSnapshot main, float dt)
        {
            float travel = P.chargeSpeed * AnglerScale * dt;
            Vector3 from = main.PredatorPosition;
            Vector3 to = from + main.AnglerHeading * travel;
            if (!anglerBit)
            {
                var snout = from + main.AnglerHeading * (.93f * Nereid.DefenseAtmosphereView.Stock.bodyScale);
                var victim = PredatorClear(from,snout,0) ? SweptBite(snout, main.AnglerHeading, travel) : null;
                if (victim != null) Bite(ref main, victim);
            }
            if (!PredatorClear(from, to, HunterRadius))
            {
                AnglerRecover(ref main, P.stunnedCooldown);
                return;
            }
            main.PredatorPosition = to;
            anglerClock -= dt;
            bool passed = anglerTarget == null || !CanPursue(anglerTarget) || Vector3.Dot(BodyPoint(anglerTarget) - to, main.AnglerHeading) < 0;
            if (!passed && anglerClock > 0) return;
            main.AnglerStage = HuntStage.Overshoot;
            overshootTravelled = 0;
            Vector3 side = Vector3.Cross(Vector3.up, main.AnglerHeading);
            overshootAim = side.sqrMagnitude < .001f ? Vector3.forward : side.normalized * circleDirection;
        }

        DiverMotor SweptBite(Vector3 from, Vector3 heading, float travel)
        {
            int count = Physics.OverlapSphereNonAlloc(from, BiteRadius, biteOverlaps, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var diver = biteOverlaps[i].GetComponentInParent<DiverMotor>();
                if (diver != null && CanPursue(diver)) return diver;
            }
            count = Physics.SphereCastNonAlloc(from, BiteRadius, heading, huntHits, travel, obstacleMask, QueryTriggerInteraction.Ignore);
            DiverMotor best = null;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = huntHits[i];
                if (hit.distance >= nearest) continue;
                var diver = hit.collider.GetComponentInParent<DiverMotor>();
                if (diver == null)
                {
                    // Rock or hull in front of the diver: the jaw closes on stone, not on a body.
                    if (hit.collider.GetComponentInParent<FishActor>() == null) { nearest = hit.distance; best = null; }
                    continue;
                }
                if (!CanPursue(diver)) continue;
                nearest = hit.distance;
                best = diver;
            }
            return best;
        }

        void Bite(ref ThreatSnapshot main, DiverMotor victim)
        {
            anglerBit = true;
            anglerBites++;
            victim.DamageFromCreature(tuning.attackDamage * Strength);
            victim.ApplyExternalMotion(main.AnglerHeading * P.biteShove);
            var inventory = victim.GetComponent<HarpoonTool>();
            if (inventory != null && !inventory.ResistPocketTheft()) inventory.DropOneCatch();
            main.BiteSequence++;
            main.BiteVictim = victim.OwnerId;
            main.BiteDirection = main.AnglerHeading;
            main.Message = "РЎС‚Р°Р»РєРµСЂ СѓРєСѓСЃРёР» РІРѕРґРѕР»Р°Р·Р° Рё СѓС€С‘Р» РІ СЂР°Р·РІРѕСЂРѕС‚.";
        }

        void TickOvershoot(ref ThreatSnapshot main, float dt)
        {
            float travel = P.chargeSpeed * AnglerScale * dt;
            main.AnglerHeading = Vector3.RotateTowards(main.AnglerHeading, overshootAim, P.overshootTurnRate * Mathf.Deg2Rad * dt, 0);
            Vector3 step = SwimToward(main.PredatorPosition, main.PredatorPosition + main.AnglerHeading * (travel * 2), travel, HunterRadius);
            if ((step - main.PredatorPosition).sqrMagnitude < .000001f) { circleDirection = -circleDirection; overshootAim = -overshootAim; }
            overshootTravelled += Vector3.Distance(step, main.PredatorPosition);
            FaceTravel(ref main, step, dt);
            main.PredatorPosition = step;
            if (overshootTravelled < P.overshootDistance) return;
            anglerPasses++;
            if (anglerBites >= P.bitesToAggressionReset)
            {
                AnglerRecover(ref main, P.satiatedCooldown);
                main.Message = "РЎС‚Р°Р»РєРµСЂ РЅР°СЃС‹С‚РёР»СЃСЏ Рё СѓС€С‘Р» РІ РіР»СѓР±РёРЅСѓ.";
            }
            else if (anglerPasses >= P.passesPerHunt || !CanPursue(anglerTarget)) AnglerRecover(ref main, P.lostInterestCooldown);
            else BeginCircle(ref main, anglerTarget);
        }

        // Confirmed harpoon hits (Strike already ray-checks the body) push a hunting angler off its prey.
        void AnglerStruck(ref ThreatSnapshot main)
        {
            if (!Hunting(main.AnglerStage)) return;
            anglerHits++;
            if (anglerHits < P.hitsToDisengage) return;
            AnglerRecover(ref main, P.disengageCooldown);
            main.Message = "РЎС‚Р°Р»РєРµСЂ РѕС‚РїСЂСЏРЅСѓР» РѕС‚ РіР°СЂРїСѓРЅРѕРІ.";
        }

        void AnglerRecover(ref ThreatSnapshot main, float seconds)
        {
            departureUntil = 0;
            if (anglerTarget)
            {
                Vector3 away = Vector3.ProjectOnPlane(main.PredatorPosition - lastSeenDiver, Vector3.up).normalized;
                if (away.sqrMagnitude < .01f) away = main.AnglerHeading;
                Vector3 side = Vector3.Cross(Vector3.up, away) * circleDirection;
                surveyGoal = main.PredatorPosition + away * 11 + side * 4 + Vector3.down * 1.2f;
                departureUntil = Time.time + Mathf.Min(seconds, 5.5f);
            }
            anglerGoalAt = 0;
            main.AnglerStage = HuntStage.Recovery;
            anglerTarget = null;
            anglerHits = anglerBites = anglerPasses = 0;
            anglerNoticed = anglerBlind = 0;
            predatorCooldown = seconds;
        }

        void FaceTravel(ref ThreatSnapshot main, Vector3 step, float dt)
        {
            Vector3 travel = step - main.PredatorPosition;
            if (travel.sqrMagnitude > .00001f) main.AnglerHeading = Vector3.RotateTowards(main.AnglerHeading, travel.normalized, dt * P.swimTurnRate, 0);
        }

        // Free 3D swim inside the territory: a fresh random point in the current volume every few seconds or on arrival.
        void AnglerPatrolStep(ref ThreatSnapshot main, float speed, float dt, bool homeward)
        {
            Vector3 home = TerritoryCentre(territoryIndex);
            if (homeward && (home - main.PredatorPosition).sqrMagnitude > P.territoryRadius * P.territoryRadius) anglerGoal = Home(main.PredatorPosition);
            else if (Time.time >= anglerGoalAt || (anglerGoal - main.PredatorPosition).sqrMagnitude < HunterRadius * HunterRadius * 4)
            {
                if (anglerGoalAt > 0 && anglerRandom.NextDouble() < P.territorySwitchChance) territoryIndex = anglerRandom.Next(TerritoryCount);
                anglerGoal = PickTerritoryPoint(TerritoryCentre(territoryIndex));
                anglerGoalAt = Time.time + P.patrolGoalSeconds;
            }
            Vector3 step = SwimToward(main.PredatorPosition, anglerGoal, speed * dt, HunterRadius);
            if ((step - main.PredatorPosition).sqrMagnitude < .000001f) anglerGoalAt = 0;
            FaceTravel(ref main, step, dt);
            main.PredatorPosition = step;
        }

        Vector3 PickTerritoryPoint(Vector3 centre)
        {
            for (int i = 0; i < 8; i++)
            {
                Vector3 offset = new(Rand(-1, 1), Rand(-1, 1), Rand(-1, 1));
                if (offset.sqrMagnitude > 1) offset.Normalize();
                Vector3 point = centre + new Vector3(offset.x * P.territoryRadius, offset.y * P.territoryHeight, offset.z * P.territoryRadius);
                if (ReefHabitats.InShelter(point) || Physics.CheckSphere(point, HunterRadius, obstacleMask, QueryTriggerInteraction.Ignore)) continue;
                return point;
            }
            return centre;
        }

        void TryReturnAngler(ref ThreatSnapshot main)
        {
            int firstTerritory = anglerRandom.Next(TerritoryCount);
            for (int attempt = 0; attempt < TerritoryCount * 8; attempt++)
            {
                int i = (firstTerritory + attempt) % TerritoryCount;
                var centre = TerritoryCentre(i);
                var point = centre + MarineSpawn.Scatter(anglerRandom, P.territoryRadius) +
                            Vector3.up * Rand(-P.territoryHeight, P.territoryHeight);
                float scale = Nereid.DefenseAtmosphereView.Stock.bodyScale;
                var facing = (centre - point).normalized;
                if (!ReefHabitats.CanEnterWildHabitat(point, 1.65f * scale, true, P.respawnMinDistance, P.respawnClearView) ||
                    !ReefHabitats.CanArrive(point + facing * (1.2f * scale), P.respawnMinDistance, P.respawnClearView, true) ||
                    !ReefHabitats.CanArrive(point - facing * (1.65f * scale), P.respawnMinDistance, P.respawnClearView, true) ||
                    !MarineSpawn.InOpenWater(depthTier, point, HunterRadius + .15f) ||
                    !MarineSpawn.ClearLeg(point, centre, HunterRadius, 2.5f)) continue;
                main.PredatorPosition = point;
                main.PredatorHealth = tuning.predatorHealth * Strength;
                main.AnglerHeading = facing.sqrMagnitude > 0 ? facing : Vector3.forward;
                territoryIndex = i;
                anglerGoalAt = 0;
                if (firstAnglerArrival) main.AnglerStage = HuntStage.Watching;
                else AnglerRecover(ref main, P.lostInterestCooldown);
                firstAnglerArrival = false;
                return;
            }
            respawn = P.respawnRetrySeconds;
        }
    }
}
