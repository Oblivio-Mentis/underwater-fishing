using System;
using System.Linq;
using UnityEngine;

namespace Raid
{
    public sealed class TechUpgrade
    {
        public PerkDefinition Perk { get; }
        internal TechUpgrade(PerkDefinition perk) => Perk = perk;
        public string id => Perk.upgrade;
        public string title => Perk.title;
        public string description => Perk.effect;
        public string kind => Perk.IsUnlock ? "unlock" : Perk.unit;
        public float[] values => Perk.values;
        public MaterialCost NextCost(int owned) => owned >= 0 && owned < Perk.MaxRank ? Perk.prices[owned] : default;
    }

    [Serializable]
    public sealed class TechItem
    {
        public string id, title, purpose, description, tutorial;
        public int category, limit, capacity;
        public int stage => 1;
        public int stackBase = 1;
        public float interval, radius, range;
        [NonSerialized] public TechUpgrade[] upgrades;
        public TechUpgrade Upgrade(string key) => Array.Find(upgrades, node => node.id == key);
    }

    public static class TechCatalog
    {
        [Serializable] sealed class Document { public TechItem[] items; }
        static TechItem[] items;
        public static TechItem[] Items => items ??= Load();
        public static TechItem Find(string id) => string.IsNullOrEmpty(id) ? null : Array.Find(Items, item => item.id == id);

        static TechItem[] Load()
        {
            var asset = Resources.Load<TextAsset>("Technology/catalog");
            var rows = asset ? JsonUtility.FromJson<Document>(asset.text)?.items : null;
            if (rows == null || rows.Length == 0 || rows.Any(row => row == null || string.IsNullOrWhiteSpace(row.id) ||
                row.limit <= 0 || row.stackBase <= 0 || row.capacity < 0) || rows.Select(row => row.id).Distinct().Count() != rows.Length)
                throw new InvalidOperationException("Invalid equipment catalog.");
            foreach (var item in rows)
            {
                item.upgrades = SkillTreeDefinition.Perks.Where(definition => definition.item == item.id)
                    .Select(definition => new TechUpgrade(definition)).ToArray();
                var unlock = item.Upgrade("unlock") ?? throw new InvalidOperationException($"Missing equipment unlock for {item.id}.");
                item.title = unlock.title;
                item.purpose = unlock.description;
            }
            return rows;
        }
    }
}
