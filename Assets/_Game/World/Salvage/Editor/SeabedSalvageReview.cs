#if UNITY_EDITOR
using System;
using System.Linq;
using System.Text;
using Raid.World;
using UnityEditor;
using UnityEngine;

namespace Raid.Editor
{
    public static class SeabedSalvageReview
    {
        [MenuItem("RAID/World/Seabed salvage/Toggle placement gizmos")]
        static void ToggleGizmos()
        {
            RaidWorld.SeabedDebugVisible = !RaidWorld.SeabedDebugVisible;
            Menu.SetChecked("RAID/World/Seabed salvage/Toggle placement gizmos", RaidWorld.SeabedDebugVisible);
            SceneView.RepaintAll();
        }

        [MenuItem("RAID/World/Seabed salvage/Log ten seed plans")]
        static void LogTenSeeds()
        {
            var tuning = Resources.Load<SeabedSalvageTuning>("SeabedSalvage/Tuning");
            if (!tuning) throw new InvalidOperationException("Author seabed salvage assets first.");
            int[] seeds = { 1, 7919, 424242, 20261202, -1480706813, 17, 104729, 6151, 31337, int.MaxValue };
            var report = new StringBuilder();
            foreach (int seed in seeds)
            {
                var layout = ReefLayout.Generate(seed, new ReefLayoutSettings());
                ulong fingerprint = layout.Fingerprint();
                var plan = SeabedSalvagePlan.Generate(seed, 1, layout, tuning);
                if (fingerprint != layout.Fingerprint()) throw new InvalidOperationException("Salvage planning changed the reef layout.");
                var duplicate = plan.GroupBy(item => item.stableId).FirstOrDefault(group => group.Count() != 1);
                if (duplicate != null) throw new InvalidOperationException("Duplicate stable ID " + duplicate.Key);
                report.Append(seed).Append(": ").Append(plan.Count).Append(" candidates; ");
                foreach (var group in plan.GroupBy(item => item.resource).OrderBy(group => group.Key))
                    report.Append(group.Key).Append('=').Append(group.Count()).Append(' ');
                report.Append("thematic=").Append(plan.Count(item => item.thematic)).AppendLine();
            }
            Debug.Log("[WORLD-01]\n" + report);
        }

        [MenuItem("RAID/World/Seabed salvage/Validate authored assets")]
        public static void ValidateAssets()
        {
            var definition = Resources.Load<SeabedSalvageDefinition>("SeabedSalvage/Definition");
            if (!definition || !definition.material) throw new InvalidOperationException("Missing salvage definition or material.");
            foreach (SeabedSalvageResource resource in Enum.GetValues(typeof(SeabedSalvageResource)))
            {
                var variants = definition.Variants(resource);
                if (variants.Length != 4) throw new InvalidOperationException(resource + " does not have four variants.");
                foreach (var variant in variants)
                {
                    if (!variant.mesh) throw new InvalidOperationException("Missing mesh " + variant.id);
                    int triangles = variant.mesh.triangles.Length / 3;
                    var size = variant.mesh.bounds.size;
                    if (triangles < 200 || triangles > 1000) throw new InvalidOperationException(variant.id + " triangles=" + triangles);
                    if (size.x < .45f || size.x > .91f || size.z < .40f || size.z > .91f || size.y < .10f || size.y > .55f)
                        throw new InvalidOperationException(variant.id + " invalid bounds " + size);
                    if (variant.mesh.bounds.min.y < 0) throw new InvalidOperationException(variant.id + " has an underground pivot.");
                }
            }
            var actor = Resources.Load<GameObject>("SeabedSalvage/Actor");
            if (!actor || !actor.GetComponent<SeabedSalvageActor>() || actor.GetComponent<FishNet.Object.NetworkObject>() ||
                !actor.GetComponent<BoxCollider>() || actor.GetComponent<Rigidbody>() ||
                actor.GetComponent<FishNet.Component.Transforming.NetworkTransform>())
                throw new InvalidOperationException("The static local actor prefab is invalid.");
            var collection = AssetDatabase.LoadAssetAtPath<FishNet.Managing.Object.DefaultPrefabObjects>("Assets/DefaultPrefabObjects.asset");
            var ids = new System.Collections.Generic.HashSet<(ushort collection, int prefab)>();
            foreach (var prefab in collection.Prefabs)
            {
                if (!prefab || prefab.PrefabId == FishNet.Object.NetworkObject.UNSET_PREFABID_VALUE ||
                    !ids.Add((prefab.SpawnableCollectionId, prefab.PrefabId)) || prefab.NetworkBehaviours.Count == 0)
                    throw new InvalidOperationException("Invalid FishNet prefab registration for " + prefab?.name);
            }
            if (collection.Prefabs.Any(prefab => prefab && prefab.GetComponent<SeabedSalvageActor>()))
                throw new InvalidOperationException("Seabed salvage must not be registered as a FishNet prefab.");
            Debug.Log("[WORLD-01] 16 meshes, dimensions, triangle budgets and unique FishNet prefab IDs validated.");
        }

        [MenuItem("RAID/World/Seabed salvage/Log live placement")]
        static void LogLivePlacement()
        {
            var actors = SeabedSalvageActor.Spawned;
            var report = new StringBuilder("Live seabed finds: ").Append(actors.Count).AppendLine();
            foreach (var group in actors.GroupBy(actor => actor.Resource).OrderBy(group => group.Key))
                report.Append(group.Key).Append('=').Append(group.Count()).AppendLine();
            var world = RaidWorld.Instance;
            if (world) report.Append("Rejected this build: ").Append(world.seabedRejected.Count);
            Debug.Log("[WORLD-01]\n" + report);
        }
    }
}
#endif
