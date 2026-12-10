using System;
using System.Collections.Generic;
using System.Linq;

namespace Raid
{
    [Serializable]
    public sealed class ReservoirSpeciesSelection
    {
        public string species;
        public int count;
    }

    public sealed partial class TeamProgress
    {
        public List<ReservoirSpeciesSelection> reservoirSelection = new();
        public int reservoirSelectionRevision;

        public List<CatchItem> PlanningStock(string species, Func<CatchItem, bool> available)
        {
            // Keep selected identities when adjusting the slider, then add oldest catches first.
            if (string.IsNullOrEmpty(species)) return new List<CatchItem>();
            return tank.Where(item => item != null && !item.IsSalvage && (!item.dispatchCommitted || processingQueue.Contains(item.id))
                && item.species == species && available(item))
                .OrderByDescending(item => FishRouteQuote.IsDraft(item)).ThenBy(item => item.dispatchCommitted).ThenBy(item => item.id).ToList();
        }

        public bool TrySetFishQuantity(string species, int previous, int requested, Func<CatchItem,bool> available,
            Func<bool> persist, out string reason)
        {
            var stock = PlanningStock(species, available);
            int current = stock.Count(item => FishRouteQuote.IsDraft(item));
            reason = "changed";
            if (current != previous || requested < 0 || requested > stock.Count || current == requested)
                return false;
            int start = Math.Min(current, requested);
            int end = Math.Max(current, requested);
            var rollback = DispatchRollback();
            for (int i = start; i < end; i++)
            {
                if (stock[i].dispatchCommitted) RemoveWaitingAssignment(stock[i]);
                stock[i].destination = requested > current ? CatchDestination.Selected : CatchDestination.Hold;
            }
            int revision = reservoirSelectionRevision;
            reservoirSelectionRevision = revision == int.MaxValue ? 0 : revision + 1;
            bool saved = false;
            try { saved = persist(); }
            finally { if (!saved) rollback(); }
            if (!saved)
            {
                reason = "unavailable";
                return false;
            }
            reason = "ok";
            return true;
        }

        public bool PrunePlayerDraft(PlayerProgress player)
        {
            var ids = player?.reservoirDraft;
            if (ids == null || ids.Count == 0) return false;
            if (ids.RemoveAll(id => !tank.Exists(f => f.id == id && !f.IsSalvage && !f.dispatchCommitted)) == 0) return false;
            player.draftRevision = player.draftRevision == int.MaxValue ? 0 : player.draftRevision + 1;
            return true;
        }

        public bool TryPlanForPlayer(PlayerProgress player, string species, int previous, int requested, int revision,
            Func<bool> persist, out string reason, Predicate<CatchItem> tutorialChoice = null)
        {
            reason = "changed";
            if (rulesetId == CurrentRuleset || player == null || revision != player.draftRevision || string.IsNullOrEmpty(species) ||
                tutorialChoice != null && requested > 1) return false;
            var old = player.reservoirDraft ?? new List<long>();
            var available = tank.Where(f => !f.IsSalvage && f.species == species && (tutorialChoice == null || tutorialChoice(f)) && (!f.dispatchCommitted ||
                player.key != null && f.processingOperator == player.key && processingQueue.Contains(f.id)))
                .OrderByDescending(f => !f.dispatchCommitted && old.Contains(f.id)).ThenBy(f => f.dispatchCommitted)
                .ThenByDescending(f => f.caughtBy != null && Array.IndexOf(f.caughtBy,player.key) >= 0)
                .ThenBy(f => f.id).ToList();
            int current = available.Count(f => !f.dispatchCommitted && old.Contains(f.id));
            if (previous != current || requested == current || requested < 0 || requested > available.Count) return false;
            var plan = tutorialChoice != null ? new List<long>() : tank.Where(f => !f.IsSalvage && !f.dispatchCommitted && f.species != species && old.Contains(f.id))
                .Select(f => f.id).ToList();
            var selected = available.Take(requested).ToArray();
            Action restoreQueue = null;
            foreach (var fish in selected)
            {
                if (!fish.dispatchCommitted) continue;
                restoreQueue ??= DispatchRollback();
                RemoveWaitingAssignment(fish);
            }
            plan.AddRange(selected.Select(f => f.id));
            bool saved = player.SaveDraft(plan,persist,restoreQueue);
            reason = saved ? "ok" : "unavailable";
            return saved;
        }

        public void MigrateReservoirSelection()
        {
            reservoirSelection ??= new List<ReservoirSpeciesSelection>();
            // Existing saves may hold individual lane drafts, or an older per-species quantity.
            // Keep the original catches and reserve their destination for the physical switch.
            foreach (var item in tank)
                if (item != null && FishRouteQuote.IsDraft(item)) item.destination = CatchDestination.Selected;
            foreach (var entry in reservoirSelection)
            {
                if (entry == null) continue;
                int remaining = entry.count;
                foreach (var item in tank)
                {
                    if (remaining <= 0) break;
                    if (item == null || item.IsSalvage || item.dispatchCommitted ||
                        item.species != entry.species || item.destination != CatchDestination.Hold) continue;
                    item.destination = CatchDestination.Selected;
                    remaining--;
                }
            }
            reservoirSelection.Clear();
        }

        public void MigratePlayerDrafts()
        {
            if (players.Count == 0) return;
            // The old application stored one crew-wide pending selection. Each existing
            // profile receives a copy once, then edits only its own list.
            var legacy = tank.FindAll(f => FishRouteQuote.IsDraft(f));
            if (legacy.Count == 0) return;
            foreach (var player in players)
                if (player.draftRevision == 0 && (player.reservoirDraft == null || player.reservoirDraft.Count == 0))
                    player.reservoirDraft = legacy.ConvertAll(f => f.id);
            foreach (var fish in legacy) fish.destination = CatchDestination.Hold;
        }

        internal void ValidateReservoirSelection()
        {
            reservoirSelection ??= new List<ReservoirSpeciesSelection>();
            if(reservoirSelectionRevision<0)throw new InvalidOperationException("Invalid reservoir selection revision.");
            var unique = new HashSet<string>(StringComparer.Ordinal);
            for (int i = reservoirSelection.Count - 1; i >= 0; i--)
            {
                var entry = reservoirSelection[i];
                if (entry == null || string.IsNullOrEmpty(entry.species) || entry.count < 0 || !unique.Add(entry.species))
                    throw new InvalidOperationException("Invalid reservoir selection.");
                entry.count = Math.Min(entry.count, tank.Count(item => item != null && !item.IsSalvage &&
                    !item.dispatchCommitted && item.species == entry.species));
                if (entry.count == 0) reservoirSelection.RemoveAt(i);
            }
        }
    }
}
