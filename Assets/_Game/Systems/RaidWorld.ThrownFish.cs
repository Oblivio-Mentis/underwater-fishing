using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        sealed class FishThrow
        {
            public HarpoonTool tool;
            public LooseCatch loose;
            public Vector3 velocity;
            public long cycle;
            public string request;
            public float age;
            public bool attempted;
        }

        const float FishThrowRadius = .16f;
        readonly Dictionary<long, FishThrow> flyingFish = new();

        readonly List<LooseCatch> fishInMouth = new();
        float spitAt;
        const float SpitPause = 1.35f;

        void HoldSurplusFish(FishThrow flight, Vector3 contact)
        {
            var mouth = bowFactory.upperJaw.parent;
            var aperture = expeditionLayout && expeditionLayout.chargeAperture ? expeditionLayout.chargeAperture : mouth;
            // Keep the original loose-catch record. If the session ends during the animation,
            // it reloads on the accessible side of the lips rather than inside the creature.
            flight.loose.position = aperture.position - aperture.forward * .9f;
            RemoveDropProjection(flight.loose.fish.id);
            fishInMouth.Add(flight.loose);
            spitAt = Time.time + SpitPause;
            ShowSurplusGulp(contact, flight.loose.fish.species);
        }

        [ObserversRpc]
        void ShowSurplusGulp(Vector3 entry, string species)
        {
            if (!bowFactory) bowFactory = FindAnyObjectByType<Factory.FactoryVisuals>();
            if (!bowFactory || !bowFactory.upperJaw) return;
            bowFactory.PresentHandCatch(0, entry, species, bowFactory.feedThroat ? bowFactory.feedThroat : bowFactory.upperJaw.parent);
            FindAnyObjectByType<Nereid.NereidFeedingReaction>()?.HoldSurplusMeal(SpitPause);
        }

        void SpitSurplusFish()
        {
            var mouth = bowFactory && bowFactory.upperJaw ? bowFactory.upperJaw.parent : null;
            var aperture = expeditionLayout && expeditionLayout.chargeAperture ? expeditionLayout.chargeAperture : mouth;
            Vector3 outward = aperture ? Vector3.ProjectOnPlane(-aperture.forward, Vector3.up).normalized : Vector3.back;
            int count = fishInMouth.Count;
            for (int i = 0; i < count; i++)
            {
                var loose = fishInMouth[i];
                float angle = count == 1 ? 0f : Mathf.Lerp(-48f, 48f, i / (float)(count - 1));
                var direction = Quaternion.AngleAxis(angle, Vector3.up) * outward;
                if (aperture) loose.position = aperture.position + outward * .85f + direction * .2f;
                ProjectLooseCatch(loose);
                looseFishMotion.Remove(loose.fish.id);
                flyingFish[loose.fish.id] = new FishThrow { loose = loose, attempted = true,
                    velocity = direction * (4.4f + (i % 3) * .75f) + Vector3.up * (1.7f + .3f * (i % 2)) };
            }
            fishInMouth.Clear();
            ShowSurplusSpit(count);
        }

        [ObserversRpc]
        void ShowSurplusSpit(int count) => FindAnyObjectByType<Nereid.NereidFeedingReaction>()?.SpitSurplusMeal(count);

        internal bool FishThrowClear(DiverMotor diver, Vector3 eye, Vector3 hand) =>
            transitionRemaining <= 0 && ChargePathOpen(eye, hand - eye, diver);

        internal void LaunchFish(HarpoonTool tool, long id, Vector3 velocity, string request)
        {
            looseFishMotion.Remove(id);
            flyingFish[id] = new FishThrow { tool = tool, loose = team.looseCatches.Find(x => x.fish.id == id),
                velocity = velocity, cycle = team.manualCycle.cycleId, request = request };
        }

        void TickThrownFish(float dt)
        {
            if (fishInMouth.Count > 0 && Time.time >= spitAt) SpitSurplusFish();
            if (flyingFish.Count == 0) return;
            for (int i = dropped.Count - 1; i >= 0; i--)
            {
                var item = dropped[i];
                if (!flyingFish.TryGetValue(item.id, out var flight)) continue;
                if (item.crabCarried || item.depth != CurrentDepth || flight.loose == null)
                {
                    flyingFish.Remove(item.id);
                    continue;
                }
                bool dry = Nereid.NereidVessel.Active && Nereid.NereidVessel.Active.ContainsWalkingDeck(item.position);
                Vector3 velocity = flight.velocity * Mathf.Exp(-(dry ? .12f : Fishery.chargeDrag) * dt) +
                    (dry ? Physics.gravity : Vector3.down * Fishery.chargeDrop) * dt;
                Vector3 travel = (flight.velocity + velocity) * (.5f * dt);
                float distance = travel.magnitude;
                Vector3 direction = travel.normalized;
                int hits = Physics.SphereCastNonAlloc(item.position, FishThrowRadius, direction, gearHits, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                RaycastHit obstacle = default;
                for (int h = 0; h < hits; h++)
                {
                    var hit = gearHits[h];
                    if (hit.collider.GetComponentInParent<DiverMotor>() || hit.collider.GetComponentInParent<FishActor>()) continue;
                    if (!obstacle.collider || hit.distance < obstacle.distance) obstacle = hit;
                }
                if (!flight.attempted && flight.tool && flight.tool.IsServerInitialized &&
                    ThrownFishSink(item.position, travel, obstacle, out int target, out float fraction))
                {
                    var owner = team.Player(ProgressKey(flight.tool.Motor));
                    flight.attempted = true;
                    flight.loose.position = item.position + travel * fraction;
                    if (target == 0 && team.manualCycle.satisfied)
                    {
                        HoldSurplusFish(flight, flight.loose.position);
                        continue;
                    }
                    if (owner != null)
                    {
                        if (AcceptManualCatch(flight.tool, owner, null, null, 0, item.id,
                            owner.catchRevision, target, flight.cycle, flight.request, out var reason, flight.loose)) continue;
                        if (!string.IsNullOrEmpty(reason)) SkillReply(flight.tool.Owner, false, reason);
                    }
                    // A refused catch comes back out on the accessible side of the receiver.
                    item.position = flight.loose.position - direction * FishThrowRadius;
                    flight.loose.position = item.position;
                    flight.velocity = -direction * 2f + Vector3.up;
                    dropped[i] = item;
                    continue;
                }
                if (obstacle.collider)
                {
                    item.position += direction * Mathf.Max(0, obstacle.distance - .002f);
                    velocity = Vector3.ProjectOnPlane(velocity, obstacle.normal) * .55f -
                        obstacle.normal * (.22f * Mathf.Min(0, Vector3.Dot(velocity, obstacle.normal)));
                }
                else item.position += travel;
                dropped[i] = item;
                flight.loose.position = item.position;
                flight.velocity = velocity;
                flight.age += dt;
                if (flight.age >= 8f || obstacle.collider && obstacle.normal.y > .45f && velocity.sqrMagnitude < .1f)
                {
                    flyingFish.Remove(item.id);
                    TrackDeadFish(item);
                }
            }
        }

        static Bounds ProcessorVolume(Factory.FactoryVisuals.ProcessorLane lane, Transform belt)
        {
            var first = belt.InverseTransformPoint(lane.landing.position);
            var last = belt.InverseTransformPoint(lane.intake.position);
            return new Bounds((first + last) * .5f + Vector3.up * .09f,
                new Vector3(.84f, .34f, Mathf.Abs(last.z - first.z) + .36f));
        }

        bool ThrownFishSink(Vector3 start, Vector3 travel, RaycastHit obstacle, out int target, out float fraction)
        {
            target = -1;
            fraction = float.PositiveInfinity;
            if (!bowFactory) bowFactory = FindAnyObjectByType<Factory.FactoryVisuals>();
            if (!bowFactory) return false;
            var mouth = bowFactory.upperJaw ? bowFactory.upperJaw.parent : null;
            if (mouth && MouthContact(mouth, start, travel, FishThrowRadius, obstacle, out float entry))
            {
                target = 0;
                fraction = entry;
            }
            float clear = obstacle.collider ? obstacle.distance + .008f : float.PositiveInfinity;
            for (int i = 0; i < bowFactory.processingLanes.Length; i++)
            {
                var lane = bowFactory.processingLanes[i];
                if (!lane.landing || !lane.intake || !lane.landing.gameObject.activeInHierarchy) continue;
                var belt = lane.landing.parent;
                var volume = ProcessorVolume(lane, belt);
                var local = belt.InverseTransformPoint(start);
                var step = belt.InverseTransformVector(travel);
                float t = 0;
                if (!volume.Contains(local))
                {
                    if (step.sqrMagnitude < .00000001f || !volume.IntersectRay(new Ray(local, step), out float along)) continue;
                    t = along / step.magnitude;
                }
                if (t > 1 || t >= fraction || t * travel.magnitude > clear) continue;
                target = i + 1;
                fraction = t;
            }
            return target >= 0;
        }
    }
}
