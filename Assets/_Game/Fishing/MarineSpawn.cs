using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    // Only called by the authoritative fish/director. The selected world position travels in their snapshots.
    internal static class MarineSpawn
    {
        internal const float HandBuiltRadius=100f;
        // The generated first location is larger; the rift keeps its hand-built size.
        internal static float GeneratedShallowRadius;
        internal static float ExpeditionRadius =>
            GeneratedShallowRadius>0 && (RaidWorld.Instance==null || RaidWorld.Instance.CurrentDepth<2) ? GeneratedShallowRadius : HandBuiltRadius;
        static NereidReef reef;
        internal static System.Random NewStream(int salt) => new(System.Guid.NewGuid().GetHashCode() ^ salt);

        internal static Vector3 Scatter(System.Random stream, float radius)
        {
            float angle = (float)stream.NextDouble() * Mathf.PI * 2;
            float distance = Mathf.Sqrt((float)stream.NextDouble()) * radius;
            return new Vector3(Mathf.Cos(angle) * distance, 0, Mathf.Sin(angle) * distance);
        }

        static MeshCollider ActiveBed(int depth)
        {
            if (!reef) reef = Object.FindAnyObjectByType<NereidReef>();
            var bed = reef ? reef.BedFor(depth) : null;
            return bed && bed.enabled && bed.gameObject.activeInHierarchy ? bed : null;
        }

        internal static bool TryBounds(int depth,out Bounds bounds)
        {
            var bed=ActiveBed(depth);
            bounds=bed?bed.bounds:default;
            return bed;
        }

        internal static bool Floor(int depth, Vector3 point, out RaycastHit ground)
        {
            ground = default;
            var bed=ActiveBed(depth);
            if(!bed)return false;
            var bounds = bed.bounds;
            var top = new Vector3(point.x, bounds.max.y + 1, point.z);
            return bed.Raycast(new Ray(top, Vector3.down), out ground, bounds.size.y + 2);
        }

        internal static bool InOpenWater(int depth, Vector3 point, float radius)
        {
            return WithinExpedition(point,radius) && Floor(depth, point, out var ground) && point.y > ground.point.y + radius &&
                   !ReefHabitats.InShelter(point) && !FishActor.InCage(point) &&
                   !Physics.CheckSphere(point, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        static Vector3 FromSubmarine(Vector3 point)
        {
            var vessel=NereidVessel.Active;
            var offset=vessel?point-vessel.transform.position:point;
            offset.y=0;
            return offset;
        }

        internal static bool WithinExpedition(Vector3 point,float clearance=0)
        {
            float radius=ExpeditionRadius-clearance;
            return FromSubmarine(point).sqrMagnitude<=radius*radius;
        }

        internal static Vector3 LimitExpedition(Vector3 point,float clearance=0)
        {
            var offset=FromSubmarine(point);
            return point+Vector3.ClampMagnitude(offset,ExpeditionRadius-clearance)-offset;
        }

        internal static bool ClearLeg(Vector3 point, Vector3 toward, float radius, float maxDistance)
        {
            var leg = toward - point;
            var distance = Mathf.Min(leg.magnitude, maxDistance);
            return distance < .02f || !Physics.SphereCast(point, radius, leg.normalized, out _, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }
    }
}
