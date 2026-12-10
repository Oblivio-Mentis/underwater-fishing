using System.Collections.Generic;

namespace Raid
{
    public sealed partial class HarpoonTool
    {
        internal bool TakeEquipmentCatch(CatchItem cargo,System.Func<bool> commit=null,bool allowHeavy=false)
        {
            if(!MayHandleItems || HandsFull || Motor.IsTrapped || TetherActive || HasBallLine || HookedFish ||
               AssistTarget || RaidWorld.Instance.IsHoldingGosha(Motor) || cargo.IsSalvage || !allowHeavy && cargo.cargoSize>1)return false;
            bool heavy = cargo.cargoSize > 1 && !RaidWorld.Instance.HasSkill(Motor, SkillLine.UniversalPocket);
            int slot = heavy ? SlotForHeavyCargo() : SavedCatchPocket(cargo.species, cargo.cargoSize);
            if (!ReceiveCatch(cargo, slot, heavy, null, commit)) return false;
            EquipSlot(slot);
            return true;
        }

        internal bool StowSelectedInRig(List<CatchItem> destination, int space, int requiredDepth = 0, string broodSpecies = null, bool breed = false)
        {
            if (!IsServerInitialized || !MayHandleItems || SelectedItem(out var id) != DroppedKind.Catch) return false;
            var fish = RaidWorld.Instance.Team.HeldCatch(CatchOwner, ActiveSlot, HoldingHeavyCatch)?.fish;
            if (fish == null || fish.id != id || fish.cargoSize > space || destination.Exists(c => c.id == id)) return false;
            if (breed && (fish.depthTier != requiredDepth || fish.cargoSize > 1 ||
                !string.IsNullOrEmpty(broodSpecies) && fish.species != broodSpecies)) return false;
            return MoveHeldCatch(ActiveSlot, HoldingHeavyCatch, id, destination, false);
        }
    }
}
