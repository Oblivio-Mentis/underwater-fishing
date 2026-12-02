using UnityEngine;

namespace Raid.World
{
    public sealed partial class ReefLayout
    {
        const float CurrentTransition = 3f;
        Bounds[] caveCurrentBounds;

        // The network motor and suspended particles sample the same seed-dependent flow.
        // Measure clearance from the flooded volumes in three dimensions so swimming over
        // a station roof feels different from passing through the hall below it.
        public Vector3 AmbientCurrent(Vector3 position, float openWaterSpeed)
        {
            if (openWaterSpeed <= 0) return Vector3.zero;
            Vector2 point = new(position.x, position.z);
            float exposure = StationExposure(position, point);
            if (exposure > 0) exposure = CaveExposure(position, point, exposure);
            if (exposure <= 0) return Vector3.zero;
            var flow = Current(point);
            float speed = openWaterSpeed * Mathf.Lerp(.78f, 1.12f, Scour(point)) * Mathf.SmoothStep(0, 1, exposure);
            return new Vector3(flow.x * speed, 0, flow.y * speed);
        }

        float StationExposure(Vector3 position, Vector2 point)
        {
            float distance = CurrentTransition;
            foreach (var station in Dungeons)
            {
                if (station.kind != DungeonKind.FloodedStation) continue;
                var centre = new Vector2(station.origin.x, station.origin.z);
                float radius = station.radius + 12;
                if ((point - centre).sqrMagnitude > radius * radius) continue;
                var p = Quaternion.Euler(0, -station.yaw, 0) * (position - station.origin);
                foreach (var room in station.rooms)
                {
                    float outside = Mathf.Max(Mathf.Abs(p.x - room.centre.x) - room.size.x * .5f,
                                               Mathf.Abs(p.z - room.centre.y) - room.size.y * .5f);
                    outside = Mathf.Max(outside, Mathf.Max(-p.y, p.y - room.height));
                    if (outside <= 0) return 0;
                    distance = Mathf.Min(distance, outside);
                }
                if (station.hasVault)
                {
                    var v = position - station.vault;
                    float outside = Mathf.Max(new Vector2(v.x, v.z).magnitude - station.vaultRadius,
                                              Mathf.Max(-v.y, v.y - 4.4f));
                    distance = Mathf.Min(distance, Mathf.Max(0, outside));
                }
                if (station.escapeRoom != null)
                {
                    var door = station.EscapeDoor;
                    float outside = Mathf.Max(Mathf.Abs(p.x - door.x) - DungeonPlan.EscapeHalfWidth,
                                              Mathf.Max(station.EscapeOutlet - p.z, p.z - door.y));
                    outside = Mathf.Max(outside, Mathf.Max(station.EscapeSill - p.y, p.y - station.EscapeSill - DungeonPlan.EscapeHeight));
                    distance = Mathf.Min(distance, Mathf.Max(0, outside));
                }
                float entryZ = station.rooms[0].size.y*.5f;
                float porch = Mathf.Max(Mathf.Abs(p.x) - station.EntryHalfWidth,
                                        Mathf.Max(entryZ - p.z, p.z - entryZ - DungeonPlan.EntryVestibule));
                porch = Mathf.Max(porch, Mathf.Max(-p.y, p.y - DungeonPlan.EntryCrown));
                distance = Mathf.Min(distance, Mathf.Max(0, porch));
            }
            return distance / CurrentTransition;
        }

        float CaveExposure(Vector3 position, Vector2 point, float exposure)
        {
            if (caveCurrentBounds == null)
            {
                caveCurrentBounds = new Bounds[CaveRoutes.Count];
                for (int i = 0; i < CaveRoutes.Count; i++)
                {
                    var route = CaveRoutes[i];
                    var bounds = new Bounds(route.floor[0], Vector3.zero);
                    for (int j = 0; j < route.floor.Length; j++)
                    {
                        float margin = route.widths[j] + CurrentTransition;
                        bounds.Encapsulate(route.floor[j] - new Vector3(margin, 3, margin));
                        bounds.Encapsulate(route.floor[j] + new Vector3(margin, route.heights[j] + 3, margin));
                    }
                    caveCurrentBounds[i] = bounds;
                }
            }
            for (int i = 0; i < caveCurrentBounds.Length; i++)
            {
                if (!caveCurrentBounds[i].Contains(position)) continue;
                var route = CaveRoutes[i];
                for (int j = 1; j < route.floor.Length; j++)
                {
                    var a = route.floor[j - 1];
                    var b = route.floor[j];
                    var ab = new Vector2(b.x - a.x, b.z - a.z);
                    var ap = point - new Vector2(a.x, a.z);
                    float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(.001f, ab.sqrMagnitude));
                    float side = (ap - ab * t).magnitude / Mathf.Max(1f, Mathf.Lerp(route.widths[j - 1], route.widths[j], t));
                    float height = Mathf.Lerp(route.heights[j - 1], route.heights[j], t);
                    float y = position.y - Mathf.Lerp(a.y, b.y, t);
                    if (y < -1f || y > height + 1f || side >= 1f) continue;
                    float arch = Mathf.Sqrt(Mathf.Max(0, 1 - side * side)) * height;
                    if (y < arch) exposure = Mathf.Min(exposure, .23f + .77f * Mathf.SmoothStep(0, 1, side));
                }
            }
            return exposure;
        }
    }
}
