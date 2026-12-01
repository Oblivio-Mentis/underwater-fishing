using System;
using System.Collections.Generic;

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

        public int SelectedFishCount(string species)
        {
            if (string.IsNullOrEmpty(species) || reservoirSelection == null) return 0;
            var entry = reservoirSelection.Find(item => item != null && item.species == species);
            return entry != null ? Math.Max(0, entry.count) : 0;
        }

        public int SetReservoirSelection(string species, int count)
        {
            if (string.IsNullOrEmpty(species)) return 0;
            reservoirSelection ??= new List<ReservoirSpeciesSelection>();
            int available = tank.FindAll(item => item != null && !item.IsSalvage && !item.dispatchCommitted && item.species == species).Count;
            int accepted = Math.Max(0, Math.Min(available, count));
            var entry = reservoirSelection.Find(item => item != null && item.species == species);
            if (entry == null && accepted > 0) reservoirSelection.Add(new ReservoirSpeciesSelection { species = species, count = accepted });
            else if (entry != null) entry.count = accepted;
            return accepted;
        }

        public void MigrateReservoirSelection()
        {
            reservoirSelection ??= new List<ReservoirSpeciesSelection>();
            // Older consoles recorded an amount without a destination. Preserve that
            // draft on the processing line and leave explicitly routed stock intact.
            foreach (var entry in reservoirSelection)
            {
                if (entry == null) continue;
                int remaining = entry.count;
                foreach (var item in tank)
                {
                    if (remaining <= 0) break;
                    if (item == null || item.IsSalvage || item.dispatchCommitted ||
                        item.species != entry.species || item.destination != CatchDestination.Hold) continue;
                    item.destination = CatchDestination.Process;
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
                entry.count = SetReservoirSelection(entry.species, entry.count);
                if (entry.count == 0) reservoirSelection.RemoveAt(i);
            }
        }
    }
}
