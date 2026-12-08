using System;
using UnityEngine;

namespace Raid.World
{
    [CreateAssetMenu(menuName = "RAID/Seabed salvage definition")]
    public sealed class SeabedSalvageDefinition : ScriptableObject
    {
        [Serializable]
        public sealed class Variant
        {
            public string id;
            public Mesh mesh;
            [Tooltip("Optional model-local points used to verify contact with the seabed.")]
            public Vector3[] groundContacts;
        }

        public SeabedSalvageTuning tuning;
        public Material material;
        public Variant[] biomass = Array.Empty<Variant>(), chitin = Array.Empty<Variant>();
        public Variant[] scrap = Array.Empty<Variant>(), electronics = Array.Empty<Variant>();

        public Variant[] Variants(SeabedSalvageResource resource) => resource switch
        {
            SeabedSalvageResource.Biomass => biomass,
            SeabedSalvageResource.Chitin => chitin,
            SeabedSalvageResource.Scrap => scrap,
            _ => electronics
        };

        public Variant Get(SeabedSalvageResource resource, int index)
        {
            var variants = Variants(resource);
            return variants == null || variants.Length == 0 ? null : variants[Mathf.Clamp(index, 0, variants.Length - 1)];
        }

        public static string ResourceName(SeabedSalvageResource resource) => resource switch
        {
            SeabedSalvageResource.Biomass => "биомассу",
            SeabedSalvageResource.Chitin => "хитин",
            SeabedSalvageResource.Scrap => "металлолом",
            _ => "электронику"
        };

        public static MaterialCost Reward(SeabedSalvageResource resource) => resource switch
        {
            SeabedSalvageResource.Biomass => new MaterialCost(1),
            SeabedSalvageResource.Chitin => new MaterialCost(0, 1),
            SeabedSalvageResource.Scrap => new MaterialCost(0, 0, 1),
            _ => new MaterialCost(0, 0, 0, 1)
        };
    }
}
