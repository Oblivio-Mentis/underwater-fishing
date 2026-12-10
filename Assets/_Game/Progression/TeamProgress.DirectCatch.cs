using System;
using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    [Serializable]
    public sealed class PocketCatch
    {
        public int slot;
        public bool heavy;
        public CatchItem fish;
    }

    [Serializable]
    public sealed class LooseCatch
    {
        public CatchItem fish;
        public Vector3 position;
        public float yaw;
        public int depth;
        public bool spoiled, handDropped;
    }

    [Serializable]
    public struct StarterClaim
    {
        public bool incomeSeen, purchaseDone, pendingClaim;
        public int reserveAmount;
        public float graceRemaining;
    }

    public sealed partial class TeamProgress
    {
        public List<LooseCatch> looseCatches = new();
        public long catchReceipt;
        public int totalReserved;

        public PocketCatch HeldCatch(PlayerProgress owner, int slot, bool heavy) =>
            owner?.carriedCatch.Find(row => row.heavy == heavy && (heavy || row.slot == slot));

        public bool SaveCatchMove(PlayerProgress owner, Func<bool> persist, Action undo)
        {
            long revision = owner.catchRevision;
            bool saved = false;
            try
            {
                owner.catchRevision = checked(revision + 1);
                return saved = persist();
            }
            finally
            {
                if (!saved) { undo(); owner.catchRevision = revision; }
            }
        }

        // Every caller supplies a server-resolved source. No values from the client enter the reward.
        public bool TryAcceptCatchBatch(PlayerProgress actor, int slot, bool heavy, TechRig net, long firstId,
            long sourceRevision, CatchDestination destination, long expectedCycleId, string requestId,
            Func<bool> persist, out MaterialCost earned, out int accepted, out string reason)
        {
            earned = default;
            accepted = 0;
            reason = "Предмет уже перемещён";
            if (actor == null || Player(actor.key) != actor || actor.lastCatchRequests.Contains(requestId) ||
                string.IsNullOrEmpty(requestId) || requestId.Length > 40 || manualCycle.CanClose ||
                teamRevision == int.MaxValue || catchReceipt == long.MaxValue || sourceRevision == long.MaxValue ||
                manualCycle.revision == long.MaxValue || persist == null || destination is not (CatchDestination.Feed or CatchDestination.Process)) return false;
            var row = net == null ? HeldCatch(actor, slot, heavy) : null;
            if (net != null)
            {
                int index = slot - TechSlot.FirstPocket;
                if (heavy || index < 0 || index >= actor.pocketStacks.Length) return false;
                var link = actor.pocketStacks[index];
                if (link.kind != "net" || link.count != 1 || link.serial != net.serial ||
                    !rigs.Contains(net) || net.mode != "stored" || net.kind != "net" || net.contents.Count == 0) return false;
            }
            var fish = net != null ? net.contents[0] : row?.fish;
            if (fish == null || fish.id != firstId || sourceRevision != (net == null ? actor.catchRevision : net.catchRevision)) return false;
            if (destination == CatchDestination.Feed && (manualCycle.cycleId != expectedCycleId || !manualCycle.started || manualCycle.satisfied))
            {
                reason = manualCycle.satisfied ? "Кракен сыт" : "Цель кормления обновилась";
                return false;
            }

            var batch = new List<CatchItem>();
            var selectedIds = new HashSet<long>();
            var sum = new MaterialCost();
            var cycle = manualCycle;
            var source = net?.contents;
            int limit = destination == CatchDestination.Feed ? cycle.requiredFish - cycle.fedFish : int.MaxValue;
            int count = source?.Count ?? 1;
            for (int i = 0; i < count && batch.Count < limit; i++)
            {
                var item = source == null ? fish : source[i];
                if (item == null || !item.IsValid || item.IsSalvage || !selectedIds.Add(item.id)) return false;
                if (destination == CatchDestination.Feed && !ManualFeedingCycle.IsEdible(item)) continue;
                if (destination == CatchDestination.Process)
                {
                    var value = new MaterialCost(item.biomass, item.chitin, item.scrap, item.electronics);
                    if (!sum.CanAdd(value)) return false;
                    sum = sum.Add(value);
                    cycle.RecordProcessed(item);
                }
                batch.Add(item);
            }
            if (batch.Count == 0 || !Treasury.CanAdd(sum)) return false;
            if (destination == CatchDestination.Feed && cycle.TryFeed(expectedCycleId, batch.Count) != batch.Count) return false;
            var oldCycle = manualCycle;
            var oldMoney = Treasury;
            var oldRevision = teamRevision;
            var oldReceipt = catchReceipt;
            var oldSourceRevision = sourceRevision;
            var oldRequests = actor.lastCatchRequests;
            int rowIndex = row == null ? -1 : actor.carriedCatch.IndexOf(row);
            var oldManifest = net?.contents;
            var claims = players.ConvertAll(player => player.starter);
            int oldReserved = totalReserved;
            string milestone = destination == CatchDestination.Feed ? "practice.feed" : "practice.processed";
            bool newStep = !actor.tutorialSteps.Contains(milestone);
            bool saved = false;
            try
            {
                manualCycle = cycle;
                Treasury = Treasury.Add(sum);
                teamRevision = checked(teamRevision + 1);
                catchReceipt = checked(catchReceipt + 1);
                if (net == null) { actor.carriedCatch.RemoveAt(rowIndex); actor.catchRevision = checked(sourceRevision + 1); }
                else
                {
                    net.contents = oldManifest.FindAll(item => !batch.Contains(item));
                    net.catchRevision = checked(sourceRevision + 1);
                }
                actor.lastCatchRequests = new List<string>(oldRequests);
                if (actor.lastCatchRequests.Count == 16) actor.lastCatchRequests.RemoveAt(0);
                actor.lastCatchRequests.Add(requestId);
                if (newStep) actor.tutorialSteps.Add(milestone);
                if (destination == CatchDestination.Process)
                {
                    actor.starter.incomeSeen = true;
                    if (actor.skills.Count != 0) actor.starter.purchaseDone = true;
                    FundStarter(actor);
                    foreach (var other in players) if (other != actor && other.starter.pendingClaim) FundStarter(other);
                }
                saved = persist();
            }
            finally
            {
                if (!saved)
                {
                    manualCycle = oldCycle; Treasury = oldMoney; teamRevision = oldRevision; catchReceipt = oldReceipt;
                    if (net == null)
                    {
                        if (!actor.carriedCatch.Contains(row)) actor.carriedCatch.Insert(rowIndex, row);
                        actor.catchRevision = oldSourceRevision;
                    }
                    else { net.contents = oldManifest; net.catchRevision = oldSourceRevision; }
                    totalReserved = oldReserved;
                    for (int i = 0; i < players.Count; i++) players[i].starter = claims[i];
                    actor.lastCatchRequests = oldRequests;
                    if (newStep) actor.tutorialSteps.Remove(milestone);
                }
            }
            if (!saved) { reason = "Не удалось сохранить сдачу"; return false; }
            accepted = batch.Count;
            earned = sum;
            reason = null;
            return true;
        }

        void FundStarter(PlayerProgress player)
        {
            if (player.starter.purchaseDone || !player.starter.incomeSeen) return;
            int amount = Math.Min(2 - player.starter.reserveAmount, biomass - totalReserved);
            player.starter.reserveAmount += amount;
            totalReserved += amount;
            player.starter.pendingClaim = player.starter.reserveAmount < 2;
        }

        void ValidateCatchSources()
        {
            var ids = new HashSet<long>(deliveredIds);
            foreach (var item in cargo) if (item != null) ids.Add(item.id);
            foreach (var rig in rigs)
            {
                foreach (var item in rig.contents) ids.Add(item.id);
                foreach (var item in rig.brood) ids.Add(item.id);
            }
            void Check(CatchItem item)
            {
                if (item == null || !item.IsValid || item.IsSalvage || string.IsNullOrEmpty(item.species) || !ids.Add(item.id))
                    throw new InvalidOperationException("Invalid or duplicate carried catch.");
                if (item.id > TechIdPrefix + techCatchSequence && item.id < TechIdPrefix * 2)
                    (occupiedFutureIds ??= new HashSet<long>()).Add(item.id);
            }
            long reserved = 0;
            var linkedNets = new HashSet<int>();
            foreach (var profile in players)
            {
                profile.carriedCatch ??= new();
                profile.lastCatchRequests ??= new();
                foreach (var slot in profile.pocketStacks)
                {
                    if (slot.serial == 0) continue;
                    if (slot.kind != "net" || slot.count != 1 || !linkedNets.Add(slot.serial) ||
                        !rigs.Exists(r => r.serial == slot.serial && r.kind == "net" && r.mode == "stored"))
                        throw new InvalidOperationException("Invalid stored net link.");
                }
                bool heavy = false;
                foreach (var entry in profile.carriedCatch)
                {
                    if (entry == null || entry.slot < 0 || entry.slot >= TechSlot.FirstPocket + TechSlot.PocketCount ||
                        !entry.heavy && entry.slot < TechSlot.FirstPocket || heavy && entry.heavy ||
                        !entry.heavy && profile.pocketStacks[entry.slot - TechSlot.FirstPocket].count > 0)
                        throw new InvalidOperationException("Invalid catch slot.");
                    heavy |= entry.heavy;
                    Check(entry.fish);
                }
                if (profile.starter.reserveAmount is < 0 or > 2 || profile.lastCatchRequests.Count > 16 || profile.catchRevision < 0)
                    throw new InvalidOperationException("Invalid catch profile.");
                reserved += profile.starter.reserveAmount;
            }
            foreach (var rig in rigs)
                if (rig.catchRevision < 0 || rig.mode == "stored" && rig.kind == "net" && !linkedNets.Contains(rig.serial))
                    throw new InvalidOperationException("Invalid stored catch manifest.");
            looseCatches ??= new();
            foreach (var drop in looseCatches)
            {
                if (drop == null || drop.depth is < 1 or > 2 || !float.IsFinite(drop.position.sqrMagnitude) || !float.IsFinite(drop.yaw))
                    throw new InvalidOperationException("Invalid loose catch.");
                Check(drop.fish);
            }
            if (reserved != totalReserved || totalReserved > biomass || catchReceipt < 0)
                throw new InvalidOperationException("Invalid starter reserves.");
        }
    }
}
