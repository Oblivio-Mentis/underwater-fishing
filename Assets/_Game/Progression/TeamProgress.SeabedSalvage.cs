using System;
using System.Collections.Generic;

namespace Raid
{
    public sealed partial class TeamProgress
    {
        public bool TryCollectSeabedSalvage(string stableId, MaterialCost reward, Func<bool> persist, out string reason)
        {
            reason = null;
            int units = reward.biomass + reward.chitin + reward.scrap + reward.electronics;
            if (string.IsNullOrWhiteSpace(stableId) || stableId.Length > 160 || collectedSeabedSalvage == null ||
                !reward.IsValid || units != 1 || teamRevision == int.MaxValue)
            {
                reason = "Находка недоступна.";
                return false;
            }
            if (collectedSeabedSalvage.Contains(stableId))
            {
                reason = "Находка уже собрана.";
                return false;
            }
            if (!Treasury.CanAdd(reward))
            {
                reason = "Казна переполнена.";
                return false;
            }
            var before = Treasury;
            int revision = teamRevision;
            collectedSeabedSalvage.Add(stableId);
            Treasury = before.Add(reward);
            teamRevision++;
            bool committed = false;
            try { committed = persist == null || persist(); }
            finally
            {
                if (!committed)
                {
                    collectedSeabedSalvage.RemoveAt(collectedSeabedSalvage.Count - 1);
                    Treasury = before;
                    teamRevision = revision;
                }
            }
            if (!committed)
            {
                reason = "Ошибка записи. Находка осталась на месте.";
                return false;
            }
            return true;
        }

        void ValidateSeabedSalvage()
        {
            if (collectedSeabedSalvage == null) throw new InvalidOperationException("Missing seabed salvage ledger.");
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in collectedSeabedSalvage)
                if (string.IsNullOrWhiteSpace(id) || id.Length > 160 || !unique.Add(id))
                    throw new InvalidOperationException("Invalid seabed salvage ledger.");
        }
    }
}
