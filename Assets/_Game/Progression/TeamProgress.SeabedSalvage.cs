using System;
using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    public sealed partial class TeamProgress
    {
        [Serializable]
        public sealed class SeabedSalvageSlotState
        {
            public string slotId;
            public int generation;
            public Raid.World.SeabedSalvageResource resource;
            public int variant;
            public Vector3 position;
            public Quaternion rotation;
            public float scale;
            public bool active;
            public float respawnRemaining = -1f;

            public string InstanceId(int worldSeed) => $"world01.v2:{worldSeed}:1:{slotId}:{generation}";
        }

        public bool TryCollectSeabedSalvageSlot(SeabedSalvageSlotState slot, string instanceId, int placementSeed,
            MaterialCost reward, float respawnDelay, Func<bool> persist, out string reason)
        {
            reason = null;
            int units = reward.biomass + reward.chitin + reward.scrap + reward.electronics;
            if (slot == null || !seabedSalvageSlots.Contains(slot) || !slot.active ||
                slot.InstanceId(placementSeed) != instanceId || !reward.IsValid || units != 1 || teamRevision == int.MaxValue ||
                float.IsNaN(respawnDelay) || float.IsInfinity(respawnDelay) || respawnDelay < -1f)
            {
                reason = "Находка недоступна.";
                return false;
            }
            if (!Treasury.CanAdd(reward))
            {
                reason = "Казна переполнена.";
                return false;
            }
            var before = Treasury;
            int revision = teamRevision;
            slot.active = false;
            slot.respawnRemaining = respawnDelay;
            Treasury = before.Add(reward);
            var claims = reward.biomass > 0 ? players.ConvertAll(player => player.starter) : null;
            int reserved = totalReserved;
            if (claims != null)
                foreach (var player in players) if (player.starter.pendingClaim) FundStarter(player);
            teamRevision++;
            bool committed = false;
            try { committed = persist == null || persist(); }
            finally
            {
                if (!committed)
                {
                    slot.active = true;
                    slot.respawnRemaining = -1f;
                    totalReserved = reserved;
                    if (claims != null)
                        for (int i = 0; i < players.Count; i++) players[i].starter = claims[i];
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
            var claims = reward.biomass > 0 ? players.ConvertAll(player => player.starter) : null;
            int reserved = totalReserved;
            if (claims != null)
                foreach (var player in players) if (player.starter.pendingClaim) FundStarter(player);
            teamRevision++;
            bool committed = false;
            try { committed = persist == null || persist(); }
            finally
            {
                if (!committed)
                {
                    collectedSeabedSalvage.RemoveAt(collectedSeabedSalvage.Count - 1);
                    totalReserved = reserved;
                    if (claims != null)
                        for (int i = 0; i < players.Count; i++) players[i].starter = claims[i];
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
            if (collectedSeabedSalvage == null || seabedSalvageSlots == null)
                throw new InvalidOperationException("Missing seabed salvage ledger.");
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in collectedSeabedSalvage)
                if (string.IsNullOrWhiteSpace(id) || id.Length > 160 || !unique.Add(id))
                    throw new InvalidOperationException("Invalid seabed salvage ledger.");
            unique.Clear();
            foreach (var slot in seabedSalvageSlots)
            {
                if (slot == null || string.IsNullOrWhiteSpace(slot.slotId) || slot.slotId.Length > 160 ||
                    slot.generation < 0 || slot.variant < 0 || slot.variant > 3 || !unique.Add(slot.slotId) ||
                    !float.IsFinite(slot.position.x) || !float.IsFinite(slot.position.y) || !float.IsFinite(slot.position.z) ||
                    !float.IsFinite(slot.rotation.x) || !float.IsFinite(slot.rotation.y) || !float.IsFinite(slot.rotation.z) ||
                    !float.IsFinite(slot.rotation.w) || !float.IsFinite(slot.scale) || slot.scale <= 0 ||
                    !float.IsFinite(slot.respawnRemaining) || slot.active && slot.respawnRemaining >= 0)
                    throw new InvalidOperationException("Invalid seabed salvage slot.");
            }
        }

        public List<SeabedSalvageSlotState> CopySeabedSalvageSlots()
        {
            return seabedSalvageSlots.ConvertAll(slot => new SeabedSalvageSlotState
            {
                slotId = slot.slotId,
                generation = slot.generation,
                resource = slot.resource,
                variant = slot.variant,
                position = slot.position,
                rotation = slot.rotation,
                scale = slot.scale,
                active = slot.active,
                respawnRemaining = slot.respawnRemaining
            });
        }
    }
}
