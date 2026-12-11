using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace Raid
{
    public sealed partial class HarpoonTool
    {
        readonly SyncVar<long> heldRevision = new();
        string pendingCatch;
        bool sentCatchBlocked, serverCatchBlocked;
        // A reliable reply can precede the next SyncList tick. Keep subsequent button edges on the confirmed head.
        int replySlot, replySerial;
        long replyId, replyRevision;
        bool replyHeavy;


        void UpdateCatchInputGate(bool blocked)
        {
            if (sentCatchBlocked == blocked) return;
            sentCatchBlocked = blocked;
            SetCatchInputBlocked(blocked);
        }

        [ServerRpc(RequireOwnership = true)]
        void SetCatchInputBlocked(bool blocked) => serverCatchBlocked = blocked;

        PlayerProgress CatchOwner => RaidWorld.Instance?.Team?.Player(RaidWorld.Instance.ProgressKey(Motor));
        internal string HeavySpeciesKey => _liftedHeavy.Value.speciesKey ?? HeavySpecies?.SpeciesId;

        static PocketItem ProjectCatch(CatchItem fish, FishActor template)
        {
            byte kind = DefenseCreatureAssets.ReadKey(fish.species, out var defeated) ? (byte)((int)defeated + 1) : (byte)0;
            return new PocketItem { id = fish.id, species = template ? template.NetworkObject : null,
                speciesKey = fish.species, size = fish.cargoSize, dead = fish.dead, defenseSpecies = kind };
        }

        internal void RestoreCatch(PlayerProgress profile)
        {
            stackedCatch.Clear();
            _liftedHeavy.Value = default;
            for (int i = TechSlot.FirstPocket; i < MaximumSlots; i++)
                if (Pocket(i).id > 0) SetPocket(i, default);
            foreach (var row in profile.carriedCatch)
            {
                var item = ProjectCatch(row.fish, null);
                if (row.heavy) { _liftedHeavy.Value = item; EquipSlot(row.slot); }
                else PushCatch(row.slot, item);
            }
            heldRevision.Value = profile.catchRevision;
        }

        bool ReceiveCatch(CatchItem fish, int slot, bool heavy, FishActor template, Func<bool> commit = null, bool landed = false)
        {
            var owner = CatchOwner;
            if (owner == null || owner.catchRevision == long.MaxValue || slot < 0 || fish == null || !fish.IsValid || fish.IsSalvage) return false;
            var row = new PocketCatch { slot = slot, heavy = heavy, fish = fish.Copy() };
            var changes = new List<(HarpoonTool tool, PlayerProgress player, string step)>();
            void Credit(HarpoonTool tool, string step)
            {
                var player = tool.CatchOwner;
                if (player == null || player.tutorialSteps.Contains(step)) return;
                player.tutorialSteps.Add(step);
                changes.Add((tool, player, step));
            }
            if (landed)
            {
                Credit(this, TutorialMilestones.Landing);
                template.VisitLandingParticipants(Credit);
            }
            owner.carriedCatch.Add(row);
            if (!RaidWorld.Instance.Team.SaveCatchMove(owner, commit ?? RaidWorld.Instance.PersistCatch,
                () =>
                {
                    owner.carriedCatch.Remove(row);
                    foreach (var change in changes) change.player.tutorialSteps.Remove(change.step);
                })) return false;
            if (changes.Count > 0)
            {
                var notified = new HashSet<PlayerProgress>();
                foreach (var change in changes)
                    if (notified.Add(change.player)) RaidWorld.Instance.SendTutorialProfile(change.tool.Owner, change.player);
            }
            ProjectReceivedCatch(fish,slot,heavy,template);
            return true;
        }

        const float StowDuration = .64f;
        float stowUntil;
        internal string StowingSpecies { get; private set; }
        internal long StowingId { get; private set; }
        internal bool StowingDead { get; private set; }
        internal bool ShowingStow => Time.time < stowUntil;
        internal float StowProgress => Mathf.SmoothStep(0f, 1f, 1f - (stowUntil - Time.time) / StowDuration);

        [ObserversRpc]
        void ShowStowedFish(string species, long id, bool dead)
        {
            StowingSpecies = species;
            StowingId = id;
            StowingDead = dead;
            stowUntil = Time.time + StowDuration;
        }

        void ProjectReceivedCatch(CatchItem fish,int slot,bool heavy,FishActor template)
        {
            RaidWorld.Instance.ReleaseLoadedCatchOwner(fish.id);
            var item = ProjectCatch(fish, template);
            if (heavy) _liftedHeavy.Value = item;
            else
            {
                PushCatch(slot, item);
                ShowStowedFish(fish.species, fish.id, fish.dead);
            }
            heldRevision.Value = CatchOwner.catchRevision;
        }

        void RemoveCatchProjection(PocketCatch row)
        {
            if (row.heavy) _liftedHeavy.Value = default;
            else PopCatch(row.slot);
            heldRevision.Value = CatchOwner.catchRevision;
        }

        bool MoveHeldCatch(int slot, bool heavy, long id, List<CatchItem> destination, bool drop, Vector3? launch = null)
        {
            var world = RaidWorld.Instance;
            var owner = CatchOwner;
            var row = world.Team.HeldCatch(owner, slot, heavy);
            if (row == null || row.fish.id != id || owner.catchRevision == long.MaxValue) return false;
            int index = owner.carriedCatch.IndexOf(row);
            LooseCatch loose = drop ? new LooseCatch { fish = row.fish, yaw = transform.eulerAngles.y,
                position = launch ?? world.PlaceItem(Motor), depth = world.CurrentDepth, handDropped = true } : null;
            owner.carriedCatch.RemoveAt(index);
            if (drop) world.Team.looseCatches.Add(loose);
            destination?.Add(row.fish);
            if (!world.Team.SaveCatchMove(owner, world.PersistCatch, () =>
            {
                owner.carriedCatch.Insert(index, row);
                if (drop) world.Team.looseCatches.Remove(loose);
                destination?.Remove(row.fish);
            })) return false;
            RemoveCatchProjection(row);
            if (drop) world.ProjectLooseCatch(loose);
            return true;
        }

        internal bool TakeLooseFish(LooseCatch loose)
        {
            bool heavy = loose.fish.cargoSize > 1 && !RaidWorld.Instance.HasSkill(Motor,SkillLine.UniversalPocket);
            int slot = heavy ? SlotForHeavyCargo() : SavedCatchPocket(loose.fish.species, loose.fish.cargoSize);
            if (slot < 0) return false;
            var world = RaidWorld.Instance;
            bool Commit()
            {
                int index = world.Team.looseCatches.IndexOf(loose);
                if (index < 0) return false;
                world.Team.looseCatches.RemoveAt(index);
                if (world.PersistCatch()) return true;
                world.Team.looseCatches.Insert(index, loose);
                return false;
            }
            if (!ReceiveCatch(loose.fish, slot, heavy, null, Commit)) return false;
            world.RemoveDropProjection(loose.fish.id);
            EquipSlot(slot);
            return true;
        }

        int SavedCatchPocket(string species, int size)
        {
            if (size == 1 && LocalCatchStack > 1)
                for (int slot = TechSlot.FirstPocket; slot < SlotCount; slot++)
                    if (CatchSpeciesInSlot(slot) == species && FishCountInSlot(slot) < LocalCatchStack) return slot;
            return FreePocket();
        }

        internal bool HasPackedFish(TeamProgress state)
        {
            for (int i = TechSlot.FirstPocket; i < SlotCount; i++)
            {
                var slot = InventionInSlot(i);
                if (slot.kind == "net" && state.rigs.Exists(rig => rig.serial == slot.serial &&
                    rig.mode == "stored" && rig.contents.Count > 0)) return true;
            }
            return false;
        }

        TechRig SelectedNet(TeamProgress state)
        {
            var slot = InventionInSlot(ActiveSlot);
            if (state == null || slot.kind != "net" || slot.serial <= 0) return null;
            return state.rigs.Find(r => r.serial == slot.serial && r.kind == "net" && r.mode == "stored" && r.contents.Count > 0);
        }

        bool CatchSource(TeamProgress state, out long id, out int serial, out long revision, out bool salvage, bool useReply = false)
        {
            var net = HandsFull ? null : SelectedNet(state);
            serial = net?.serial ?? 0;
            revision = net?.catchRevision ?? heldRevision.Value;
            salvage = CarriedSalvage;
            id = salvage ? CarriedSalvage.CargoId : net != null ? net.contents[0].id : HeldCargoId;
            if (useReply && !salvage && ActiveSlot == replySlot && serial == replySerial &&
                HoldingHeavyCatch == replyHeavy && revision < replyRevision)
            {
                id = replyId;
                revision = replyRevision;
            }
            return id > 0 && !Motor.HandsInRaidGrip && !HasBallLine && !HasDefenseLine && !RaidWorld.Instance.IsHoldingGosha(Motor) && !Motor.IsTrapped && !TetherActive && !AssistTarget &&
                CarriedInvention == null && (HoldingHeavyCatch || !HookedFish);
        }

        internal bool DirectTarget(out int target, out Transform anchor, out string label)
        {
            target = -1; anchor = null; label = null;
            var world = RaidWorld.Instance;
            if (!MayHandleItems || world.View == null || !CatchSource(world.View, out _, out int serial, out _, out bool salvage, true)) return false;
            var camera = Motor.GetComponentInChildren<Camera>();
            if (!camera || !world.FindCatchSink(camera.transform.position, camera.transform.forward, salvage, out target, out anchor)) return false;
            label = serial > 0 ? "Выгрузить улов" : salvage ? "Сдать материалы" : target > 0 ? "Положить рыбу" : "Бросить рыбу";
            return true;
        }

        long windingFish, serverWindingFish;
        float serverFishWindStart, fishWindStart;
        internal float FishFollowThroughUntil { get; private set; }
        internal float FishWind => WindingFish ? Mathf.Clamp01((Time.unscaledTime - fishWindStart) /
            Mathf.Max(.1f, RaidWorld.Instance.tuning.ballWindSeconds)) : 0f;
        internal bool WindingFish => windingFish > 0;
        internal bool CanThrowFish => MayHandleItems && RaidWorld.Instance.View != null &&
            CatchSource(RaidWorld.Instance.View, out _, out int serial, out _, out bool salvage) && serial == 0 && !salvage;

        [ServerRpc(RequireOwnership=true)]
        void BeginFishThrow(long id, int slot)
        {
            serverWindingFish = 0;
            if (!MayHandleItems || serverCatchBlocked || ActiveSlot != slot || HeldCargoId != id || id <= 0) return;
            serverWindingFish = id;
            serverFishWindStart = Time.time;
        }

        void UpdateFishThrow(bool allowed)
        {
            if (windingFish == 0) return;
            long id = windingFish;
            if (!allowed || !CanThrowFish || HeldCargoId != id) { windingFish = 0; return; }
            if (!_fire.WasReleasedThisFrame() && _fire.IsPressed()) return;
            windingFish = 0;
            FishFollowThroughUntil = Time.unscaledTime + GoshaBallGrip.FollowThrough;
            pendingCatch = Guid.NewGuid().ToString("N");
            ReleaseFishThrow(id, ActiveSlot, heldRevision.Value, Motor.GetComponentInChildren<Camera>().transform.forward, pendingCatch);
        }

        [ServerRpc(RequireOwnership=true)]
        void ReleaseFishThrow(long id, int slot, long revision, Vector3 aim, string request)
        {
            string reason = "Бросок отменён";
            var world = RaidWorld.Instance;
            var owner = CatchOwner;
            if (serverWindingFish == id && owner != null && !serverCatchBlocked && MayHandleItems &&
                ActiveSlot == slot && CatchSource(world.Team, out long selected, out int serial, out long current, out bool salvage) &&
                selected == id && current == revision && serial == 0 && !salvage &&
                aim.sqrMagnitude is > .99f and < 1.01f && Vector3.Dot(aim, Motor.AimDirection) > .65f)
            {
                float wind = Mathf.Clamp01((Time.time - serverFishWindStart) / Mathf.Max(.1f, world.tuning.ballWindSeconds));
                Vector3 hand = GoshaBallGrip.WorldCenter(Motor, aim, wind, 1);
                var eye = Motor.transform.position + Vector3.up * .6f;
                if (!world.FishThrowClear(Motor, eye, hand)) reason = "Перед рукой препятствие";
                else if (MoveHeldCatch(slot, HoldingHeavyCatch, id, null, true, hand))
                {
                    world.LaunchFish(this, id, aim * Mathf.Lerp(world.tuning.ballShortThrow, world.tuning.ballThrowSpeed, wind) +
                        Vector3.up * world.tuning.ballThrowLift * Mathf.Lerp(.6f, 1f, wind), request);
                    Motor.ConfirmInteraction();
                    reason = null;
                }
            }
            serverWindingFish = 0;
            CatchReply(Owner, request, reason, slot, 0, false, 0, 0);
        }

        bool SubmitDirectCatch()
        {
            if (pendingCatch != null) return true;
            bool receiver = DirectTarget(out int target, out _, out _);
            if ((!receiver || target == 0) && CanThrowFish)
            {
                windingFish = HeldCargoId;
                fishWindStart = Time.unscaledTime;
                BeginFishThrow(windingFish, ActiveSlot);
                return true;
            }
            if (!receiver) return false;
            var world = RaidWorld.Instance;
            CatchSource(world.View, out long id, out int serial, out long revision, out _, true);
            pendingCatch = Guid.NewGuid().ToString("N");
            SubmitCatchServer(ActiveSlot, id, serial, revision, target, world.View.manualCycle.cycleId, pendingCatch,
                Motor.GetComponentInChildren<Camera>().transform.forward);
            return true;
        }

        [ServerRpc(RequireOwnership = true)]
        void SubmitCatchServer(int slot, long id, int serial, long revision, int target, long cycleId, string request, Vector3 aim)
        {
            var world = RaidWorld.Instance;
            var owner = CatchOwner;
            string reason = "Предмет уже перемещён";
            long nextId = 0, nextRevision = 0;
            bool heavy = HoldingHeavyCatch;
            if (Owner.IsAuthenticated && !serverCatchBlocked && MayHandleItems && owner != null && slot == ActiveSlot &&
                CatchSource(world.Team, out long selected, out int rigId, out long current, out bool salvage) &&
                selected == id && rigId == serial && revision == current)
            {
                var net = serial == 0 ? null : SelectedNet(world.Team);
                var row = net == null && !salvage ? world.Team.HeldCatch(owner, slot, HoldingHeavyCatch) : null;
                if (!world.CanSubmitCatch(Motor, aim, ref target, salvage)) reason = "Подойдите ближе";
                else if (row != null && target == 0) reason = "Бросьте рыбу в пасть";
                else if (salvage) reason = world.ProcessHeldSalvage(this, target, id);
                else if (world.AcceptManualCatch(this, owner, row, net, slot, id, revision, target, cycleId, request, out reason))
                {
                    if (row != null) RemoveCatchProjection(row);
                    nextId = net != null ? (net.contents.Count == 0 ? 0 : net.contents[0].id) :
                        heavy ? 0 : CatchIdInSlot(slot);
                    nextRevision = net?.catchRevision ?? owner.catchRevision;
                    Motor.ConfirmInteraction();
                }
            }
            CatchReply(Owner, request, reason, slot, serial, heavy, nextId, nextRevision);
        }

        [TargetRpc]
        void CatchReply(NetworkConnection recipient, string request, string reason, int slot, int serial, bool heavy, long nextId, long revision)
        {
            if (request != pendingCatch) return;
            pendingCatch = null;
            replySlot = slot;
            replySerial = serial;
            replyHeavy = heavy;
            replyId = nextId;
            replyRevision = revision;
            if (!string.IsNullOrEmpty(reason)) UI.UiRoot.Instance?.Toast(reason);
        }
    }
}
