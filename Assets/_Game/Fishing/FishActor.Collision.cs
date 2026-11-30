using UnityEngine;

namespace Raid
{
    public sealed partial class FishActor
    {
        const float SwimSkin = .025f;
        readonly RaycastHit[] swimSweepHits = new RaycastHit[64];
        readonly Collider[] swimOverlaps = new Collider[64];
        SphereCollider swimProbe;
        float swimRadius;
        Vector3 lastClearSwimPosition;
        bool hasClearSwimPosition;
        static readonly RaycastHit[] releasedHits = new RaycastHit[32];
        static readonly Collider[] releasedOverlaps = new Collider[32];

        float SwimRadius
        {
            get
            {
                if (swimRadius > 0) return swimRadius;
                // A rotation-independent envelope includes fins and their animated pivots.
                // The detailed mesh colliders remain available for harpoon impact points.
                var root = _model == null ? transform : _model.transform;
                foreach (var part in root.GetComponentsInChildren<MeshFilter>())
                {
                    if (part.sharedMesh == null) continue;
                    var bounds = part.sharedMesh.bounds;
                    float extent = bounds.center.magnitude + bounds.extents.magnitude;
                    swimRadius = Mathf.Max(swimRadius, Vector3.Distance(transform.position, part.transform.position)
                        + extent * LargestScale(part.transform));
                }
                swimRadius = Mathf.Max(.15f, swimRadius);
                return swimRadius;
            }
        }

        static float LargestScale(Transform part)
        {
            var scale = part.lossyScale;
            return Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        }

        static bool SwimObstacle(Collider collider) => collider != null
            && collider.GetComponentInParent<FishActor>() == null
            && collider.GetComponentInParent<DiverMotor>() == null;

        // Saturation must not hide a nearer wall behind many mesh or actor hits.
        RaycastHit[] SweepHits(Vector3 start, Vector3 direction, float length, out int count)
        {
            count = Physics.SphereCastNonAlloc(start, SwimRadius, direction, swimSweepHits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count < swimSweepHits.Length) return swimSweepHits;
            var all = Physics.SphereCastAll(start, SwimRadius, direction, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            count = all.Length;
            return all;
        }

        Collider[] Overlaps(Vector3 position, out int count)
        {
            count = Physics.OverlapSphereNonAlloc(position, SwimRadius, swimOverlaps,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count < swimOverlaps.Length) return swimOverlaps;
            var all = Physics.OverlapSphere(position, SwimRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            count = all.Length;
            return all;
        }

        bool IsSwimPositionClear(Vector3 point)
        {
            if (InsideFishExclusion(point)) return false;
            var overlaps = Overlaps(point, out int count);
            for (int i = 0; i < count; i++)
                if (SwimObstacle(overlaps[i])) return false;
            return true;
        }

        float ClearSwimDistance(Vector3 start, Vector3 direction, float length)
        {
            float travel = length;
            var hits = SweepHits(start, direction, length + SwimSkin, out int count);
            for (int i = 0; i < count; i++)
                if (SwimObstacle(hits[i].collider)) travel = Mathf.Min(travel, Mathf.Max(0, hits[i].distance - SwimSkin));
            for (int i = 0; GetFishExclusion(i, out var space, out var room); i++)
            {
                room = ExpandedRoom(space, room);
                Vector3 localStart = space.InverseTransformPoint(start);
                Vector3 localPath = space.InverseTransformVector(direction * length);
                if (room.Contains(localStart)) return 0;
                if (localPath.sqrMagnitude > .000001f && room.IntersectRay(new Ray(localStart, localPath.normalized), out float entry))
                    travel = Mathf.Min(travel, Mathf.Max(0, entry / localPath.magnitude * length - SwimSkin));
            }
            return travel;
        }

        void MoveSafely(Vector3 displacement)
        {
            if (!ResolveSwimOverlap()) return;
            float length = displacement.magnitude;
            if (length < .00001f) return;
            var direction = displacement / length;
            Vector3 next = transform.position + direction * ClearSwimDistance(transform.position, direction, length);
            if (!IsSwimPositionClear(next)) return;
            transform.position = next;
            lastClearSwimPosition = next;
            hasClearSwimPosition = true;
        }

        bool ResolveSwimOverlap()
        {
            var position = transform.position;
            if (!IsSwimPositionClear(position))
            {
                if (InsideFishExclusion(position))
                {
                    if (!TryOutsideShip(position, out position)) return RestoreClearSwimPosition();
                }
                if (swimProbe == null)
                {
                    swimProbe = gameObject.AddComponent<SphereCollider>();
                    swimProbe.enabled = false;
                    swimProbe.hideFlags = HideFlags.HideInInspector;
                }
                swimProbe.radius = SwimRadius / Mathf.Max(.0001f, LargestScale(transform));
                for (int pass = 0; pass < 8; pass++)
                {
                    bool pushed = false;
                    var overlaps = Overlaps(position, out int count);
                    for (int i = 0; i < count; i++)
                    {
                        var obstacle = overlaps[i];
                        if (!SwimObstacle(obstacle)) continue;
                        if (!Physics.ComputePenetration(swimProbe, position, transform.rotation, obstacle,
                            obstacle.transform.position, obstacle.transform.rotation, out var direction, out float depth)) continue;
                        position += direction * (depth + SwimSkin);
                        pushed = true;
                    }
                    if (!pushed) break;
                }
                if (!IsSwimPositionClear(position)) return RestoreClearSwimPosition();
                transform.position = position;
            }
            lastClearSwimPosition = position;
            hasClearSwimPosition = true;
            return true;
        }

        bool RestoreClearSwimPosition()
        {
            if (hasClearSwimPosition && IsSwimPositionClear(lastClearSwimPosition))
            {
                transform.position = lastClearSwimPosition;
                return true;
            }
            if (IsSwimPositionClear(_origin))
            {
                transform.position = lastClearSwimPosition = _origin;
                hasClearSwimPosition = true;
                return true;
            }
            return false;
        }

        bool TryOutsideShip(Vector3 source, out Vector3 result)
        {
            result = source;
            float nearest = float.PositiveInfinity;
            for (int i = 0; GetFishExclusion(i, out var space, out var room); i++)
            {
                room = ExpandedRoom(space, room);
                Vector3 local = room.ClosestPoint(space.InverseTransformPoint(source));
                for (int axis = 0; axis < 3; axis++)
                    for (int side = 0; side < 2; side++)
                    {
                        var candidate = local;
                        // Extra skin also clears the physical shell just beyond the interior volume.
                        candidate[axis] = side == 0 ? room.min[axis] - .3f : room.max[axis] + .3f;
                        var world = space.TransformPoint(candidate);
                        float distance = (source - world).sqrMagnitude;
                        if (distance >= nearest || !IsSwimPositionClear(world)) continue;
                        result = world;
                        nearest = distance;
                    }
            }
            return !float.IsPositiveInfinity(nearest);
        }

        bool InsideFishExclusion(Vector3 point)
        {
            for (int i = 0; GetFishExclusion(i, out var space, out var room); i++)
                if (ExpandedRoom(space, room).Contains(space.InverseTransformPoint(point))) return true;
            return false;
        }

        Bounds ExpandedRoom(Transform space, Bounds room) => ExpandedRoom(space, room, SwimRadius);

        static Bounds ExpandedRoom(Transform space, Bounds room, float bodyRadius)
        {
            var scale = space.lossyScale;
            float radius = bodyRadius + SwimSkin;
            room.Expand(new Vector3(radius / Mathf.Max(.0001f, Mathf.Abs(scale.x)),
                radius / Mathf.Max(.0001f, Mathf.Abs(scale.y)), radius / Mathf.Max(.0001f, Mathf.Abs(scale.z))) * 2);
            return room;
        }

        // Released pocket fish are short-lived visual models, without a network FishActor.
        // They use the same wall/interior rules and fade at the last clear position.
        internal static bool ReleasedFishPathClear(Vector3 start, Vector3 end, float radius)
        {
            var overlaps = releasedOverlaps;
            int count = Physics.OverlapSphereNonAlloc(start, radius, overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length)
            {
                overlaps = Physics.OverlapSphere(start, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = overlaps.Length;
            }
            for (int i = 0; i < count; i++) if (SwimObstacle(overlaps[i])) return false;
            Vector3 path = end - start;
            float length = path.magnitude;
            if (length > .00001f)
            {
                var hits = releasedHits;
                count = Physics.SphereCastNonAlloc(start, radius, path / length, hits, length + SwimSkin,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (count == hits.Length)
                {
                    hits = Physics.SphereCastAll(start, radius, path / length, length + SwimSkin,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    count = hits.Length;
                }
                for (int i = 0; i < count; i++) if (SwimObstacle(hits[i].collider)) return false;
            }
            for (int i = 0; GetFishExclusion(i, out var space, out var room); i++)
            {
                room = ExpandedRoom(space, room, radius);
                Vector3 localStart = space.InverseTransformPoint(start);
                Vector3 localPath = space.InverseTransformVector(path);
                if (room.Contains(localStart) || room.Contains(space.InverseTransformPoint(end))) return false;
                if (localPath.sqrMagnitude > .000001f && room.IntersectRay(new Ray(localStart, localPath.normalized), out float entry)
                    && entry <= localPath.magnitude) return false;
            }
            return true;
        }

        static bool GetFishExclusion(int index, out Transform space, out Bounds room)
        {
            var vessel = Nereid.NereidVessel.Active;
            int rooms = vessel == null || vessel.sealedRooms == null ? 0 : vessel.sealedRooms.Length;
            if (index < rooms)
            {
                space = vessel.transform;
                room = vessel.sealedRooms[index];
                return true;
            }
            var airlock = Nereid.NereidAirlock.Active;
            if (index == rooms && airlock != null)
            {
                space = airlock.transform;
                room = airlock.ChamberBounds;
                return true;
            }
            space = null;
            room = default;
            return false;
        }
    }
}
