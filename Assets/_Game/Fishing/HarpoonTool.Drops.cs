using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace Raid
{
    public enum DroppedKind : byte { None, Harpoon, Catch, Ball, Salvage, Invention }

    public sealed partial class HarpoonTool
    {
        // -1 marks the default starting harpoon until the authoritative instance ID arrives.
        readonly SyncVar<long> _harpoonId = new(-1);
        readonly SyncVar<PocketItem> _liftedHeavy = new();
        public bool OwnsHarpoon => _harpoonId.Value != 0;
        public long HarpoonId => _harpoonId.Value;
        public FishActor LiftedHeavy => _liftedHeavy.Value.species == null ? null : _liftedHeavy.Value.species.GetComponent<FishActor>();
        FishActor HeavySpecies => LiftedHeavy ?? _fish;
        public long HeldCargoId => HoldingHeavyCatch?HeavyId:CatchIdInSlot(ActiveSlot);
        long HeavyId => _liftedHeavy.Value.id > 0 ? _liftedHeavy.Value.id : _fish.CargoId;

        static long NewToolId() => BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0) & long.MaxValue;

        bool CanUseHarpoonDisplay => Motor && Motor.IsInside && CanDrawPocketInvention && !HasDefenseLine &&
            !WindingCharge && CanSelect(0) && (!OwnsHarpoon || ActiveSlot != 0);

        internal Transform AimedDisplayHarpoon(Camera eye) => eye && CanUseHarpoonDisplay ?
            HarpoonDisplay.InSight(eye.ViewportPointToRay(new Vector3(.5f,.5f)), RaidWorld.Instance.tuning.interactionRange) : null;

        [ServerRpc(RequireOwnership = true)]
        internal void TakeDisplayHarpoon(Vector3 direction)
        {
            if (!CanUseHarpoonDisplay || !(direction.sqrMagnitude > .99f && direction.sqrMagnitude < 1.01f) ||
                Vector3.Dot(direction, Motor.AimDirection) < .342f) return;
            Physics.SyncTransforms();
            if (!HarpoonDisplay.InSight(new Ray(transform.position + Vector3.up * .6f, direction),
                RaidWorld.Instance.tuning.interactionRange)) return;
            if (!OwnsHarpoon) _harpoonId.Value = NewToolId();
            EquipSlot(0);
            Motor.ConfirmInteraction();
        }

        public DroppedKind SelectedItem(out long id)
        {
            id = 0;
            if (Motor == null) return DroppedKind.None;
            if (RaidWorld.Instance?.IsHoldingGosha(Motor) == true) return DroppedKind.None;
            var carried=CarriedInvention;
            if(carried!=null){id=-(long)carried.serial;return DroppedKind.Invention;}
            var salvage = CarriedSalvage;
            if (salvage != null) { id = salvage.CargoId; return DroppedKind.Salvage; }
            if (HoldingHeavyCatch) { id = HeavyId; return DroppedKind.Catch; }
            if (RaidWorld.Instance?.GoshaBallInHands(Motor) == true) { id = 1; return DroppedKind.Ball; }
            if (ActiveSlot == 0 && HarpoonId > 0) { id = HarpoonId; return DroppedKind.Harpoon; }
            if ((id = CatchIdInSlot(ActiveSlot)) > 0) return DroppedKind.Catch;
            if (InventionInSlot(ActiveSlot).count>0){id=ActiveSlot;return DroppedKind.Invention;}
            return DroppedKind.None;
        }

        bool MayHandleItems => RaidWorld.Instance != null && Motor != null && !Motor.IsHelpless
            && OpenNet == null && !RaidWorld.Instance.GoshaKnocked(Motor);

        public bool RequestDropSelected()
        {
            if (!IsClientInitialized || !IsOwner || !MayHandleItems || pendingCatch != null || UI.UiInputGate.Blocked) return false;
            var kind = SelectedItem(out var id);
            if (kind == DroppedKind.None) return false;
            var invention=kind==DroppedKind.Invention ? CarriedInvention?.kind ?? InventionInSlot(ActiveSlot).kind : null;
            DropSelectedServer(kind,id,invention);
            return true;
        }

        [ServerRpc(RequireOwnership = true)]
        void DropSelectedServer(DroppedKind expectedKind,long expectedId,string expectedInvention)
        {
            if (OpenNet != null || !MayHandleItems || SelectedItem(out long id) != expectedKind || id != expectedId) return;
            var world = RaidWorld.Instance;
            var at = expectedKind==DroppedKind.Salvage ? default : world.PlaceItem(Motor);
            bool placed = false;
            switch (expectedKind)
            {
                case DroppedKind.Invention:
                    world.DropOwnedInvention(this,id,expectedInvention,at);
                    return;
                case DroppedKind.Ball:
                    placed = world.PutDownHeldBall(Motor, at);
                    break;
                case DroppedKind.Salvage:
                    placed = CarriedSalvage?.DropAtFeet(Motor) == true;
                    break;
                case DroppedKind.Harpoon:
                    if (!world.CanRegisterDrop(id)) break;
                    UnequipGun();
                    _harpoonId.Value = 0;
                    world.RegisterDrop(DroppedItem.Gun(id, at, transform.eulerAngles.y));
                    placed = true;
                    break;
                case DroppedKind.Catch:
                    placed = MoveHeldCatch(ActiveSlot, HoldingHeavyCatch, id, null, true);
                    if (placed) world.threats?.OfferOceanBait(Motor, id);
                    break;
            }
            if (placed) Motor.ConfirmInteraction();
        }

        void UnequipGun()
        {
            ReleaseBallLineOnServer();
            DetachDefenseLine();
            ReleaseOutgoingFriend();
            DetachGrip();
            if (_fish != null) _fish.ReleaseHook(this);
            _reelHeld = false;
            FinishFishingLine();
        }

        int SlotForHeavyCargo()
        {
            if (EmptySlotSelected) return ActiveSlot;
            int empty = FreePocket();
            return empty >= 0 ? empty : ActiveSlot;
        }

        internal bool CanEquipSalvage => MayHandleItems && CanSelect(ActiveSlot) && !RaidWorld.Instance.IsHoldingGosha(Motor);

        internal void EquipSalvageHands()
        {
            if (ActiveSlot == 0) UnequipGun();
            EquipSlot(SlotForHeavyCargo());
        }

        public bool RequestPickup(long id)
        {
            if (!IsClientInitialized || !IsOwner || HandsFull || !MayHandleItems || UI.UiInputGate.Blocked) return false;
            PickupServer(id);
            return true;
        }

        [ServerRpc(RequireOwnership = true)]
        void PickupServer(long id)
        {
            var world = RaidWorld.Instance;
            if (!MayHandleItems || !world.TryAimDropOnServer(Motor, out var item) || item.id != id) return;
            if(item.kind==DroppedKind.Invention)
            {
                int pocket=world.TakeLooseInvention(this,item);
                if(pocket>=TechSlot.FirstPocket)EquipSlot(pocket);
                return;
            }
            if (item.kind == DroppedKind.Harpoon)
            {
                // Exchange in place when both divers already received a starting gun.
                long previous = HarpoonId;
                if (previous == id || previous > 0 && !world.CanRegisterDrop(previous)) return;
                UnequipGun();
                world.RemoveDrop(id);
                if (previous > 0) world.RegisterDrop(DroppedItem.Gun(previous, item.position, item.yaw));
                _harpoonId.Value = id;
                EquipSlot(0);
            }
            else
            {
                var loose = world.Team.looseCatches.Find(drop => drop.fish.id == id);
                if (loose == null || loose.spoiled || !TakeLooseFish(loose)) return;
            }
            Motor.ConfirmInteraction();
        }

        internal bool CanPickUp(DroppedItem item)
        {
            if (!MayHandleItems || HandsFull || _fish != null || TetherActive || AssistTarget != null
                || HasBallLine || HasDefenseLine || RaidWorld.Instance.IsHoldingGosha(Motor)) return false;
            if(item.kind==DroppedKind.Invention)
            {
                var world=RaidWorld.Instance;
                var state=IsServerInitialized?world.Team:world.View;
                return state!=null && FindInventionPocket(item.invention,state.TechStackLimit(item.invention))>=0;
            }
            return item.kind == DroppedKind.Harpoon || item.kind == DroppedKind.Catch &&
                (item.size > 1 && !RaidWorld.Instance.HasSkill(Motor, SkillLine.UniversalPocket) ||
                 SavedCatchPocket(item.SpeciesKey, item.size) >= 0);
        }

        internal string CargoSpeciesForLoad => HoldingHeavyCatch?HeavySpeciesKey:CatchSpeciesInSlot(ActiveSlot);

        public bool FishLoadTarget(out FishActor fish,out long cargoId)
        {
            fish=null;cargoId=0;
            if(!MayHandleItems || Motor.IsTrapped || CarriedSalvage || TetherActive || HasBallLine || HasDefenseLine || AssistTarget || CarriedInvention!=null ||
               (!HoldingHeavyCatch && InventionInSlot(ActiveSlot).count>0) ||
               RaidWorld.Instance.IsHoldingGosha(Motor) || !HoldingHeavyCatch && HasBallInSlot(ActiveSlot))return false;
            if(HoldingHeavyCatch){fish=HeavySpecies;cargoId=HeavyId;}
            else
            {
                if(HookedFish)return false;
                int slot=ActiveSlot;
                if(slot<0)return false;
                fish=FishInSlot(slot);cargoId=CatchIdInSlot(slot);
            }
            return fish && cargoId>0;
        }

        static int cargoInputFrame=-1;
        static HarpoonTool cargoInputTool;
        static bool cargoInputConsumed;

        internal bool ConsumeCargoPrimaryInput(bool pointerPressed = false)
        {
            if (!pointerPressed && (_fire == null || !_fire.WasPressedThisFrame())) return false;
            if(cargoInputFrame==Time.frameCount && cargoInputTool==this)return cargoInputConsumed;
            cargoInputFrame=Time.frameCount;cargoInputTool=this;cargoInputConsumed=false;
            if(!IsClientInitialized || !IsOwner || !MayHandleItems || UI.UiInputGate.Blocked || UI.UiInputGate.MonitorLook || UI.CheatPanel.PointerActive)return false;
            cargoInputConsumed = SubmitDirectCatch();
            if (cargoInputConsumed) _primaryConsumedUntilRelease = true;
            return cargoInputConsumed;
        }

        // Retired cage requests retain their serialized entry points for older clients.
        internal void RequestCargoBatch(Vector3 direction) { }
        public bool RequestLoadSelected() => false;
        public bool RequestLoadFish() => false;
        [ServerRpc(RequireOwnership=true)]
        void LoadAllFishServer(Vector3 direction) { }
        [ServerRpc(RequireOwnership=true)]
        void LoadSelectedServer(DroppedKind kind,long id,Vector3 direction) { }
        internal bool AcceptGoshaCatch(FishActor fish) => false;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool TrialLoadSelectedCatch() => false;
        internal void StageLiftedForTrial(FishActor fish,long id) => _liftedHeavy.Value=new PocketItem{species=fish.NetworkObject,id=id};
        internal void StagePocketForTrial(FishActor fish,long id,int slot=TechSlot.FirstPocket) => SetPocket(slot,new PocketItem{species=fish.NetworkObject,id=id});
#endif
        bool pocketTheftShieldUsed;
        internal void RearmPocketShield() => pocketTheftShieldUsed=false;
        public bool ResistPocketTheft()
        {
            if(pocketTheftShieldUsed || PocketCount==0 ||
               RaidWorld.Instance?.HasSkill(Motor,SkillLine.ExpeditionSuit)!=true)return false;
            pocketTheftShieldUsed=true;
            return true;
        }

        int FreePocket()
        {
            if(IsServerInitialized && RaidWorld.Instance!=null && !inventionPocketsRestored)return -1;
            for (int slot = TechSlot.FirstPocket; slot < SlotCount; slot++) if (!PocketOccupied(slot)) return slot;
            return -1;
        }
    }
}
