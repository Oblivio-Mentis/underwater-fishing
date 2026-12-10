using System;
using System.Collections.Generic;
using System.Linq;

namespace Raid
{
    [Serializable]
    public sealed class TechPurchase
    {
        public string item, upgrade;
        public int rank;
    }

    public sealed partial class TeamProgress
    {
        // Read during schema migration. All V6 purchases use the same team rank list.
        public List<TechPurchase> techPurchases = new();

        public int TechRank(string item, string upgrade)
        {
            var definition = TechCatalog.Find(item);
            var node = definition?.Upgrade(upgrade);
            if (node == null || !string.IsNullOrEmpty(node.Perk.blocker)) return 0;
            if (!node.Perk.IsUnlock && SkillTreeDefinition.Rank(teamSkills, definition.Upgrade("unlock").Perk.Line) == 0) return 0;
            return SkillTreeDefinition.Rank(teamSkills, node.Perk.Line);
        }

        public float TechValue(string item, string upgrade, float fallback = 0)
        {
            int rank = TechRank(item, upgrade);
            if (rank == 0) return fallback;
            var perk = TechCatalog.Find(item).Upgrade(upgrade).Perk;
            float amount = perk.values[rank - 1];
            return perk.unit switch
            {
                "bonus" => 1f + amount * .01f,
                "reduction" => 1f - amount * .01f,
                "percentPerMinute" => amount * .01f,
                _ => amount
            };
        }

        public string TechRequirement(TechItem item, TechUpgrade node)
        {
            if (item == null || node == null) return "Неизвестный чертёж";
            if (!string.IsNullOrEmpty(node.Perk.blocker)) return node.Perk.blocker;
            int rank = TechRank(item.id, node.id);
            if (rank >= node.Perk.MaxRank) return "Приобретено";
            var id = SkillTreeDefinition.Id(node.Perk.Line, rank + 1);
            if (SkillTreeDefinition.IsAvailable(id, teamSkills)) return null;
            return "Требуется: " + string.Join(", ", node.Perk.Inputs
                .Select(SkillTreeDefinition.Find).Where(parent => TeamRank(parent.Line) == 0)
                .Select(parent => parent.title));
        }

        public bool TryBuyTech(string item, string upgrade) =>
            TryBuyTech(item, upgrade, TechRank(item, upgrade), teamRevision, null, out _);

        public bool TryBuyTech(string item, string upgrade, int expectedRank, int revision, Func<bool> persist, out string reason)
        {
            var node = TechCatalog.Find(item)?.Upgrade(upgrade);
            if (node == null) { reason = "Неизвестный чертёж"; return false; }
            if (expectedRank < 0 || expectedRank >= node.Perk.MaxRank || TechRank(item, upgrade) != expectedRank)
            { reason = "Покупка недоступна. Обновите выбор"; return false; }
            return CommitPerk(null, SkillTreeDefinition.Get(SkillTreeDefinition.Id(node.Perk.Line, expectedRank + 1)),
                revision, 0, null, persist, out reason);
        }

        void ValidateTechnologies()
        {
            if (techPurchases == null || techPurchases.Count != 0)
                throw new InvalidOperationException("Legacy technology ranks cannot activate V6 equipment.");
        }
    }
}
