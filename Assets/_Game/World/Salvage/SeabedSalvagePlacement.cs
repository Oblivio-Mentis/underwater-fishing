using System;
using Raid.Nereid;
using UnityEngine;

namespace Raid.World
{
    public static class SeabedSalvagePlacementResolver
    {
        public static bool TryResolve(ProceduralReef reef, SeabedSalvageDefinition definition,
            SeabedSalvageCandidate candidate, RaycastHit[] ground, Collider[] overlap, out SeabedSalvagePlacement placement,
            out string rejection)
        {
            placement = default;
            rejection = null;
            var variant = definition.Get(candidate.resource, candidate.variant);
            if (!reef || !reef.Bed || variant?.mesh == null)
            {
                rejection = "missing geometry";
                return false;
            }
            float scale = candidate.scale;
            var bounds = variant.mesh.bounds;
            var yaw = Quaternion.Euler(0, candidate.yaw, 0);
            float footprintX = bounds.extents.x * scale * .72f, footprintZ = bounds.extents.z * scale * .72f;
            Vector2 right = new((yaw * Vector3.right).x, (yaw * Vector3.right).z);
            Vector2 forward = new((yaw * Vector3.forward).x, (yaw * Vector3.forward).z);
            var samples = new System.Collections.Generic.List<Vector2> { candidate.position.XZ() };
            if (variant.groundContacts != null && variant.groundContacts.Length > 0)
                foreach (var contact in variant.groundContacts)
                    samples.Add(candidate.position.XZ() + (yaw * contact * scale).XZ());
            else
            {
                samples.Add(candidate.position.XZ() + right * footprintX);
                samples.Add(candidate.position.XZ() - right * footprintX);
                samples.Add(candidate.position.XZ() + forward * footprintZ);
                samples.Add(candidate.position.XZ() - forward * footprintZ);
            }
            var normal = Vector3.zero;
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            RaycastHit centre = default;
            for (int i = 0; i < samples.Count; i++)
            {
                float y = reef.Layout.Height(samples[i].x, samples[i].y);
                Array.Clear(ground, 0, ground.Length);
                int hits = Physics.RaycastNonAlloc(new Vector3(samples[i].x, y + 80, samples[i].y), Vector3.down,
                    ground, 180, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (hits == 0)
                {
                    rejection = "no surface";
                    return false;
                }
                RaycastHit nearest = default;
                float distance = float.PositiveInfinity;
                for (int hitIndex = 0; hitIndex < hits; hitIndex++)
                {
                    var hit = ground[hitIndex];
                    if (!hit.collider || hit.distance >= distance) continue;
                    nearest = hit;
                    distance = hit.distance;
                }
                if (nearest.collider != reef.Bed)
                {
                    rejection = "not seabed";
                    return false;
                }
                if (Vector3.Angle(nearest.normal, Vector3.up) > definition.tuning.maximumSlope)
                {
                    rejection = "slope";
                    return false;
                }
                if (i == 0) centre = nearest;
                normal += nearest.normal;
                low = Mathf.Min(low, nearest.point.y);
                high = Mathf.Max(high, nearest.point.y);
                Array.Clear(ground, 0, ground.Length);
            }
            if (high - low > definition.tuning.footprintHeightTolerance)
            {
                rejection = "broken footing";
                return false;
            }
            normal.Normalize();
            var rotation = Quaternion.AngleAxis(candidate.yaw, normal) * Quaternion.FromToRotation(Vector3.up, normal);
            var position = centre.point - normal * candidate.burial;
            var size = Vector3.Scale(bounds.size, Vector3.one * scale);
            var overlapCentre = position + rotation * (bounds.center * scale) + normal * .06f;
            int count = Physics.OverlapBoxNonAlloc(overlapCentre, size * .43f, overlap, rotation,
                Physics.DefaultRaycastLayers & ~(1 << ThreatDirector.RaiderLayer), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var other = overlap[i];
                if (!other || other == reef.Bed || other.GetComponentInParent<DiverMotor>() ||
                    other.GetComponentInParent<FishActor>()) continue;
                rejection = "overlap: " + other.name;
                return false;
            }
            placement = new SeabedSalvagePlacement
            {
                stableId = candidate.stableId,
                resource = candidate.resource,
                variant = candidate.variant,
                position = position,
                rotation = rotation,
                scale = scale
            };
            return true;
        }
    }
}
