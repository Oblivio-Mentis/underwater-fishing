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
