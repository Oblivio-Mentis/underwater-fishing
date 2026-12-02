using UnityEngine;

namespace Raid.Nereid
{
    public sealed partial class ProceduralReef
    {
        // Read by the authoritative fish on depth 1. Null when no coast is generated.
        public static FishHabitat.Zone[] ShallowZones { get; private set; }

        void ApplyLife(Transform parent)
        {
            var zones = new FishHabitat.Zone[Layout.Zones.Count];
            for (int i = 0; i < zones.Length; i++)
            {
                var plan = Layout.Zones[i];
                zones[i] = new FishHabitat.Zone
                {
                    name = plan.name, depthTier = 1, role = (FishHabitatRole)(byte)plan.role, entrySchool = plan.entry,
                    anchors = plan.anchors, radius = plan.radius, ceiling = plan.ceiling, fallbackLane = .3f
                };
            }
            ShallowZones = zones;

            // The reef stalker keeps four territories spread around the whole coast.
            var expedition = FindAnyObjectByType<ExpeditionLayout>(FindObjectsInactive.Include);
            if (!expedition || Layout.PatrolAnchors.Count == 0) return;
            int count = Mathf.Min(4, Layout.PatrolAnchors.Count);
            var marks = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                var mark = new GameObject("Stalker territory " + (i + 1)).transform;
                mark.SetParent(parent, false);
                mark.position = Layout.PatrolAnchors[i * Layout.PatrolAnchors.Count / count];
                marks[i] = mark;
            }
            expedition.ForDepth(1).anglerTerritories = marks;
        }
    }
}
