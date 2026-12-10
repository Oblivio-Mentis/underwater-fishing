using System;
using FishNet.Object.Synchronizing;

namespace Raid
{
    public sealed partial class HarpoonTool
    {
        public struct CatchReserve
        {
            public int slot;
            public PocketItem item;
        }

        readonly SyncList<CatchReserve> stackedCatch = new();
        readonly SyncVar<long> lastLandedCatch = new(new SyncTypeSettings(ReadPermission.OwnerOnly));
        readonly SyncVar<long> lastLoadedCatch = new(new SyncTypeSettings(ReadPermission.OwnerOnly));
        internal long LastLandedCatch => lastLandedCatch.Value;
        internal long LastLoadedCatch => lastLoadedCatch.Value;

        internal void VisitCarriedCatch(Action<CatchItem> visit)
        {
            if (HoldingHeavyCatch && CarriedFish) visit(CarriedFish.ToCargo(HeldCargoId));
            for (int slot = TechSlot.FirstPocket; slot < SlotCount; slot++)
                if (FishInSlot(slot) is FishActor fish && fish) visit(fish.ToCargo(CatchIdInSlot(slot)));
            foreach (var reserve in stackedCatch)
                if (reserve.item.species && reserve.item.species.TryGetComponent<FishActor>(out var reserveFish))
                    visit(reserveFish.ToCargo(reserve.item.id));
        }

        internal int FindCatchSlot(long id)
        {
            if (id <= 0) return -1;
            for (int slot = TechSlot.FirstPocket; slot < SlotCount; slot++)
                if (CatchIdInSlot(slot) == id) return slot;
            foreach (var extra in stackedCatch)
                if (extra.item.id == id) return extra.slot;
            return -1;
        }

        int LocalCatchStack => 1 + (IsServerInitialized
            ? RaidWorld.Instance?.SkillValue(Motor,SkillLine.CatchStack) ?? 0
            : SkillTreeDefinition.Value(RaidWorld.Instance?.LocalProgress?.skills,SkillLine.CatchStack));

        public int FishCountInSlot(int slot)
        {
            if (CatchIdInSlot(slot) == 0) return 0;
            int count = 1;
            foreach (var extra in stackedCatch) if (extra.slot == slot) count++;
            return count;
        }

        public bool CanStowCatch(FishActor fish) => fish && CatchPocket(fish)>=0;

        int CatchPocket(FishActor fish, byte defenseSpecies = 0)
        {
            if (fish.RequiresPartner || defenseSpecies != 0 || LocalCatchStack <= 1) return FreePocket();
            for (int slot = TechSlot.FirstPocket; slot < SlotCount; slot++)
                if (Pocket(slot).defenseSpecies == 0 && FishInSlot(slot)?.SpeciesId == fish.SpeciesId &&
                    FishCountInSlot(slot) < LocalCatchStack)
                    return slot;
            return FreePocket();
        }

        void PushCatch(int slot, PocketItem item)
        {
            if (CatchIdInSlot(slot) == 0) SetPocket(slot, item);
            else stackedCatch.Add(new CatchReserve { slot = slot, item = item });
        }

        void PopCatch(int slot)
        {
            for (int i = 0; i < stackedCatch.Count; i++)
            {
                if (stackedCatch[i].slot != slot) continue;
                SetPocket(slot, stackedCatch[i].item);
                stackedCatch.RemoveAt(i);
                return;
            }
            SetPocket(slot, default);
        }
    }
}
