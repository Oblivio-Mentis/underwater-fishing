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
        public bool incomeSeen, purchaseDone, pendingClaim, boughtUpgrade;
        public bool HasBoughtUpgrade => boughtUpgrade || purchaseDone;
        public int reserveAmount;
        public bool offline;
        public float graceRemaining;
        public long disconnectCycle;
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
            Func<bool> persist, out MaterialCost earned, out int accepted, out string reason, LooseCatch thrown = null)
        {
            earned = default;
            accepted = 0;
            reason = "Предмет уже перемещён";
            if (actor == null || actor.starter.offline || Player(actor.key) != actor || actor.lastCatchRequests.Contains(requestId) ||
                string.IsNullOrEmpty(requestId) || requestId.Length > 40 || manualCycle.CanClose ||
                teamRevision == int.MaxValue || catchReceipt == long.MaxValue || sourceRevision == long.MaxValue ||
                manualCycle.revision == long.MaxValue || persist == null || destination is not (CatchDestination.Feed or CatchDestination.Process)) return false;
            int looseIndex = thrown == null ? -1 : looseCatches.IndexOf(thrown);
            if (thrown != null && (net != null || looseIndex < 0)) return false;
            var row = net == null && thrown == null ? HeldCatch(actor, slot, heavy) : null;
            if (net != null)
            {
                int index = slot - TechSlot.FirstPocket;
                if (heavy || index < 0 || index >= actor.pocketStacks.Length) return false;
                var link = actor.pocketStacks[index];
                if (link.kind != "net" || link.count != 1 || link.serial != net.serial ||
                    !rigs.Contains(net) || net.mode != "stored" || net.kind != "net" || net.contents.Count == 0) return false;
            }
            var fish = thrown?.fish ?? (net != null ? net.contents[0] : row?.fish);
            if (fish == null || fish.id != firstId || sourceRevision != (net == null ? actor.catchRevision : net.catchRevision)) return false;
            if (destination == CatchDestination.Feed)
            {
                if (!manualCycle.FeedingAvailable) { reason = "Кормление откроется после первого улучшения"; return false; }
                if (manualCycle.satisfied) { reason = "Кракен сыт"; return false; }
                if (manualCycle.cycleId != expectedCycleId) { reason = "Начался новый цикл кормления"; return false; }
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
                if (item == null || !item.IsValid || item.IsSalvage || deliveredIds.Contains(item.id) || !selectedIds.Add(item.id)) return false;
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
            if (batch.Count == 0) return false;
            var oldRemainder = processingRemainder;
            var remainder = oldRemainder;
            var payout = default(MaterialCost);
            if (destination == CatchDestination.Process && !TryQuoteFishBatch(sum, out payout, out remainder)) return false;
            if (destination == CatchDestination.Feed && cycle.TryFeed(expectedCycleId, batch.Count) != batch.Count) return false;
            var oldCycle = manualCycle;
            var oldMoney = Treasury;
            var oldRevision = teamRevision;
            int oldLedgerCount=deliveredIds.Count;
            var oldReceipt = catchReceipt;
            var oldSourceRevision = sourceRevision;
            var oldRequests = actor.lastCatchRequests;
            int rowIndex = row == null ? -1 : actor.carriedCatch.IndexOf(row);
            var oldManifest = net?.contents;
            var claims = players.ConvertAll(player => player.starter);
            int oldReserved = totalReserved;
            string milestone = destination == CatchDestination.Feed ? TutorialMilestones.Fed : TutorialMilestones.Processed;
            bool newStep = !actor.tutorialSteps.Contains(milestone);
            string guide = "guide." + milestone;
            bool newGuide = actor.tutorialSteps.Contains("guide.replay") && !actor.tutorialSteps.Contains(guide);
            bool saved = false;
            try
            {
                if (newGuide) actor.tutorialSteps.Add(guide);
                foreach (var item in batch) deliveredIds.Add(item.id);
                manualCycle = cycle;
                Treasury = Treasury.Add(payout);
                processingRemainder = remainder;
                teamRevision = checked(teamRevision + 1);
                catchReceipt = checked(catchReceipt + 1);
                if (thrown != null) looseCatches.RemoveAt(looseIndex);
                else if (net == null) { actor.carriedCatch.RemoveAt(rowIndex); actor.catchRevision = checked(sourceRevision + 1); }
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
                    FundStarter(actor);
                    foreach (var other in players) if (other != actor && other.starter.pendingClaim) FundStarter(other);
                }
                saved = persist();
            }
            finally
            {
                if (!saved)
                {
                    deliveredIds.RemoveRange(oldLedgerCount,deliveredIds.Count-oldLedgerCount);
                    processingRemainder = oldRemainder;
                    manualCycle = oldCycle; Treasury = oldMoney; teamRevision = oldRevision; catchReceipt = oldReceipt;
                    if (thrown != null) looseCatches.Insert(looseIndex, thrown);
                    else if (net == null)
                    {
                        if (!actor.carriedCatch.Contains(row)) actor.carriedCatch.Insert(rowIndex, row);
                        actor.catchRevision = oldSourceRevision;
                    }
                    else { net.contents = oldManifest; net.catchRevision = oldSourceRevision; }
                    totalReserved = oldReserved;
                    for (int i = 0; i < players.Count; i++) players[i].starter = claims[i];
                    actor.lastCatchRequests = oldRequests;
                    if (newStep) actor.tutorialSteps.Remove(milestone);
                    if (newGuide) actor.tutorialSteps.Remove(guide);
                }
            }
            if (!saved) { reason = "Не удалось сохранить сдачу"; return false; }
            accepted = batch.Count;
            earned = payout;
            reason = null;
            return true;
        }

        void FundStarter(PlayerProgress player)
        {
            if (player.starter.offline || player.starter.purchaseDone || !player.starter.incomeSeen) return;
            int amount = Math.Min(SkillTreeDefinition.StarterMinimum - player.starter.reserveAmount, biomass - totalReserved);
            player.starter.reserveAmount += amount;
            totalReserved += amount;
            player.starter.pendingClaim = player.starter.reserveAmount < SkillTreeDefinition.StarterMinimum;
        }

        // Advance only while the campaign is running. A cycle boundary releases the wallet
        // reservation early, but equipment stays in the owner's pocket for the full grace.
        public bool SyncPresence(PlayerProgress player, bool online, float elapsed, Func<bool> persist, out bool changed)
        {
            changed = false;
            var previous = player.starter;
            var next = previous;
            bool transition = next.offline == online;
            if (transition)
            {
                next.offline = !online;
                next.graceRemaining = online ? 0 : SkillTreeDefinition.OfflineGrace;
                next.disconnectCycle = manualCycle.cycleId;
            }
            if (!online) next.graceRemaining = Math.Max(0,next.graceRemaining - elapsed);
            bool release = !online && (next.graceRemaining <= 0 || next.disconnectCycle != manualCycle.cycleId)
                && (next.reserveAmount > 0 || next.pendingClaim);
            bool reclaim = !online && next.graceRemaining <= 0 && Array.Exists(player.pocketStacks, slot => slot.serial > 0);
            if (!transition && !release && !reclaim)
            {
                player.starter = next;
                return true;
            }
            if (teamRevision == int.MaxValue || reclaim && player.revision == int.MaxValue) return false;
            int reserved = totalReserved, revision = teamRevision, personalRevision = player.revision;
            var slots = reclaim ? (TechSlot[])player.pocketStacks.Clone() : null;
            var returned = reclaim ? new List<TechRig>() : null;
            bool saved = false;
            try
            {
                player.starter = next;
                if (release)
                {
                    totalReserved -= next.reserveAmount;
                    player.starter.reserveAmount = 0;
                    player.starter.pendingClaim = false;
                }
                if (online) FundStarter(player);
                if (reclaim)
                {
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (slots[i].serial == 0) continue;
                        var rig = rigs.Find(r => r.serial == slots[i].serial && r.mode == "stored");
                        if (rig == null || rig.catchRevision == long.MaxValue) return false;
                        returned.Add(rig);
                        rig.catchRevision++;
                        rig.mode = "pending";
                        player.pocketStacks[i] = default;
                    }
                    player.revision++;
                }
                teamRevision++;
                saved = persist();
                changed = saved;
                return saved;
            }
            finally
            {
                if (!saved)
                {
                    player.starter = previous;
                    totalReserved = reserved;
                    teamRevision = revision;
                    player.revision = personalRevision;
                    if (reclaim)
                    {
                        player.pocketStacks = slots;
                        foreach (var rig in returned) { rig.mode = "stored"; rig.catchRevision--; }
                    }
                }
            }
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
                    if (slot.kind is not ("net" or "vacuum") || slot.count != 1 || !linkedNets.Add(slot.serial) ||
                        !rigs.Exists(r => r.serial == slot.serial && r.kind == slot.kind && (r.mode == "stored" ||
                            r.NetOpen && r.netOwnerKey == profile.key && r.netPocket >= 0 && r.netPocket < profile.pocketStacks.Length &&
                            profile.pocketStacks[r.netPocket].serial == slot.serial)))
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
                if (!float.IsFinite(profile.starter.graceRemaining) || profile.starter.graceRemaining < 0 ||
                    profile.starter.purchaseDone && (profile.starter.pendingClaim || profile.starter.reserveAmount != 0) ||
                    profile.starter.reserveAmount < 0 || profile.starter.reserveAmount > SkillTreeDefinition.StarterMinimum || profile.lastCatchRequests.Count > 16 || profile.catchRevision < 0)
                    throw new InvalidOperationException("Invalid catch profile.");
                reserved += profile.starter.reserveAmount;
            }
            foreach (var rig in rigs)
                if (rig.catchRevision < 0 || (rig.mode == "stored" || rig.NetOpen) && !linkedNets.Contains(rig.serial))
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
