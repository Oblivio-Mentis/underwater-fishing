using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using Raid.World;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        readonly Dictionary<string, SeabedSalvageActor> seabedSalvage = new(StringComparer.Ordinal);
        readonly SyncList<SeabedSalvageRecord> seabedRecords = new();
        readonly RaycastHit[] seabedGround = new RaycastHit[24];
        readonly Collider[] seabedOverlap = new Collider[32];
        GameObject seabedSalvagePrefab;
        int seabedPlanSeed;
        bool seabedWatching;
        float nextSeabedRespawnCheck;
        int seabedRespawnSerial;
#if UNITY_EDITOR
        internal static bool SeabedDebugVisible;
        internal readonly List<(Vector3 at, string reason)> seabedRejected = new();
#endif

        void StartSeabedSalvage()
        {
            if (seabedWatching) return;
            var reef = Nereid.ProceduralReef.Active;
            if (!reef) return;
            seabedWatching = true;
            reef.Built += OnSeabedReefBuilt;
            if (reef.CompletedSeed != 0) RebuildSeabedSalvage();
        }

        void WatchSeabedRecords()
        {
            seabedRecords.OnChange -= OnSeabedRecordChange;
            seabedRecords.OnChange += OnSeabedRecordChange;
            if (IsServerInitialized) return;
            foreach (var record in seabedRecords) CreateSeabedActor(record);
        }

        void StopSeabedSalvage()
        {
            var reef = Nereid.ProceduralReef.Active;
            if (reef) reef.Built -= OnSeabedReefBuilt;
            seabedWatching = false;
            seabedRecords.OnChange -= OnSeabedRecordChange;
            ClearSeabedSalvage();
        }

        void OnSeabedReefBuilt(Nereid.ProceduralReef reef)
        {
            if (IsServerInitialized) RebuildSeabedSalvage();
        }

        void OnSeabedDepthChanged(int previous, int next, bool server)
        {
            if (next != 1) ClearSeabedSalvage();
            else if (IsServerInitialized) RebuildSeabedSalvage();
            else foreach (var record in seabedRecords) CreateSeabedActor(record);
        }

        void RebuildSeabedSalvage()
        {
            if (!IsServerInitialized || !seabedWatching || seabedPlanSeed == worldSeed.Value && seabedSalvage.Count > 0) return;
            var reef = Nereid.ProceduralReef.Active;
            if (!reef || worldSeed.Value == 0 || depth.Value != 1 || pendingDepth != 1 || team == null ||
                reef.Layout == null || reef.CompletedSeed != worldSeed.Value || reef.Bed == null) return;
            ClearSeabedSalvage();
            if (team.seabedSalvageSlots.Count == 0) CreateInitialSeabedSlots(reef);
            foreach (var slot in team.seabedSalvageSlots)
                if (slot.active) seabedRecords.Add(SeabedSalvageRecord.FromSlot(slot, worldSeed.Value));
            foreach (var record in seabedRecords) CreateSeabedActor(record);
            seabedPlanSeed = worldSeed.Value;
            var distribution = team.seabedSalvageSlots.Where(slot => slot.active).GroupBy(slot => slot.resource)
                .OrderBy(pair => pair.Key).Select(pair => pair.Key + "=" + pair.Count());
            Debug.Log($"[WORLD-01 V2] Reef {worldSeed.Value}: {seabedSalvage.Count} active finds; {string.Join(", ", distribution)}.");
        }

        void CreateInitialSeabedSlots(Nereid.ProceduralReef reef)
        {
            var definition = SeabedSalvageActor.Definition;
            if (!definition || !definition.tuning) return;
            var tuning = definition.tuning;
            var candidates = SeabedSalvagePlan.Generate(worldSeed.Value, 1, reef.Layout, tuning, 8);
            var accepted = new List<TeamProgress.SeabedSalvageSlotState>();
            var categories = new[]
            {
                candidates.Where(candidate => candidate.thematic).ToList(),
                candidates.Where(candidate => candidate.grouped && !candidate.thematic).ToList(),
                candidates.Where(candidate => !candidate.grouped && !candidate.thematic).ToList()
            };
            int[] targets =
            {
                Mathf.RoundToInt(tuning.targetCount * (1 - tuning.singleFraction - tuning.groupedFraction)),
                Mathf.RoundToInt(tuning.targetCount * tuning.groupedFraction),
                Mathf.RoundToInt(tuning.targetCount * tuning.singleFraction)
            };
            for (int category = 0; category < categories.Length; category++)
                AcceptCategory(categories[category], targets[category], accepted, reef);
            if (accepted.Count < tuning.targetCount)
                foreach (var category in categories) AcceptCategory(category, tuning.targetCount - accepted.Count, accepted, reef);

            team.seabedSalvageSlots.AddRange(accepted);
            Save();
        }

        void AcceptCategory(IEnumerable<SeabedSalvageCandidate> candidates, int target,
            List<TeamProgress.SeabedSalvageSlotState> accepted, Nereid.ProceduralReef reef)
        {
            int initial = accepted.Count;
            foreach (var candidate in candidates)
            {
                if (accepted.Count - initial >= target || accepted.Count >= SeabedSalvageActor.Definition.tuning.maximumCount) break;
                if (team.collectedSeabedSalvage.Contains(candidate.stableId) || accepted.Exists(slot => slot.slotId == candidate.stableId)) continue;
                if (!SeabedSalvagePlacementResolver.TryResolve(reef, SeabedSalvageActor.Definition, candidate,
                    seabedGround, seabedOverlap, out var placement, out string rejection))
                {
#if UNITY_EDITOR
                    if (SeabedDebugVisible) seabedRejected.Add((candidate.position + Vector3.up * .2f, rejection));
#endif
                    continue;
                }
                if (accepted.Exists(slot => (slot.position - placement.position).sqrMagnitude < 2.25f) ||
                    team.seabedSalvageSlots.Exists(slot => slot.slotId == candidate.stableId)) continue;
                accepted.Add(new TeamProgress.SeabedSalvageSlotState
                {
                    slotId = candidate.stableId,
                    generation = 0,
                    resource = candidate.resource,
                    variant = candidate.variant,
                    position = placement.position,
                    rotation = placement.rotation,
                    scale = placement.scale,
                    active = true,
                    respawnRemaining = -1f
                });
            }
        }

        void CreateSeabedActor(SeabedSalvageRecord record)
        {
            if (seabedSalvage.ContainsKey(record.stableId)) return;
            if (!seabedSalvagePrefab) seabedSalvagePrefab = Resources.Load<GameObject>("SeabedSalvage/Actor");
            if (!seabedSalvagePrefab) return;
            var instance = Instantiate(seabedSalvagePrefab, record.position, record.rotation);
            instance.name = "Seabed / " + record.stableId;
            instance.GetComponent<SeabedSalvageActor>().Configure(record.Placement);
            seabedSalvage.Add(record.stableId, instance.GetComponent<SeabedSalvageActor>());
        }

        void OnSeabedRecordChange(SyncListOperation operation, int index, SeabedSalvageRecord previous,
            SeabedSalvageRecord next, bool asServer)
        {
            if (IsServerInitialized) return;
            switch (operation)
            {
                case SyncListOperation.Add:
                case SyncListOperation.Insert:
                    CreateSeabedActor(next);
                    break;
                case SyncListOperation.Set:
                    RemoveSeabedSalvage(previous.stableId);
                    CreateSeabedActor(next);
                    break;
                case SyncListOperation.RemoveAt:
                    RemoveSeabedSalvage(previous.stableId);
                    break;
                case SyncListOperation.Clear:
                    ClearSeabedSalvageActorsOnly();
                    break;
            }
        }

        void ClearSeabedSalvage()
        {
            seabedPlanSeed = 0;
            ClearSeabedSalvageActorsOnly();
            if (IsServerInitialized) seabedRecords.Clear();
        }

        void ClearSeabedSalvageActorsOnly()
        {
            foreach (var actor in seabedSalvage.Values) if (actor) Destroy(actor.gameObject);
            seabedSalvage.Clear();
        }

        void RemoveSeabedSalvage(string stableId)
        {
            if (!seabedSalvage.Remove(stableId, out var actor)) return;
            if (actor) Destroy(actor.gameObject);
        }

        [ServerRpc(RequireOwnership = false)]
        internal void RequestSeabedSalvageCollection(string stableId, NetworkConnection sender = null)
        {
            if (string.IsNullOrEmpty(stableId) || !seabedSalvage.TryGetValue(stableId, out var actor)) return;
            CollectSeabedSalvage(actor, sender);
        }

        internal void CollectSeabedSalvage(SeabedSalvageActor actor, NetworkConnection sender)
        {
            if (!IsServerInitialized || team == null || sender?.IsAuthenticated != true || !actor ||
                sender.FirstObject == null || pendingDepth != 1 || CurrentDepth != 1 || transitionRemaining > 0) return;
            if (!seabedSalvage.TryGetValue(actor.StableId, out var authoritative) || authoritative != actor) return;
            var slot = team.seabedSalvageSlots.Find(item => item.InstanceId(worldSeed.Value) == actor.StableId);
            if (slot == null || !slot.active)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                var candidateSlot = team.seabedSalvageSlots.FirstOrDefault(item => actor.StableId.EndsWith(item.slotId + ":" + item.generation,
                    StringComparison.Ordinal));
                Debug.Log($"[WORLD-01 QA] slot reject runtimeSeed={worldSeed.Value} campaignSeed={team.worldSeed} actor={actor.StableId} " +
                    $"expected={(candidateSlot == null ? "missing" : candidateSlot.InstanceId(worldSeed.Value))} active={candidateSlot?.active}");
#endif
                return;
            }
            var diver = sender.FirstObject.GetComponent<DiverMotor>();
            if (!actor.ServerCanCollect(diver)) return;
            var tuning = SeabedSalvageActor.Definition.tuning;
            float delay = tuning.respawnEnabled ? new ReefRandom(worldSeed.Value,
                ReefRandom.Combine(slot.generation + 9137, SeabedSlotHash(slot.slotId))).Range(
                tuning.respawnDelayMin, tuning.respawnDelayMax) : -1f;
            var reward = SeabedSalvageDefinition.Reward(actor.Resource);
            if (!team.TryCollectSeabedSalvageSlot(slot, actor.StableId, worldSeed.Value, reward, delay, SaveTransaction, out string reason))
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.Log($"[WORLD-01 QA] transaction reject reason={reason} slot={slot.slotId} generation={slot.generation} " +
                    $"active={slot.active} expected={slot.InstanceId(worldSeed.Value)} actual={actor.StableId} delay={delay} " +
                    $"revision={team.teamRevision} reward={reward.biomass}/{reward.chitin}/{reward.scrap}/{reward.electronics}");
#endif
                message.Value = reason;
                return;
            }
            string id = actor.StableId;
            var at = actor.InteractionPoint;
            var ground = actor.transform.position;
            var rotation = actor.transform.rotation;
            var resource = actor.Resource;
            float scale = actor.transform.localScale.x;
            actor.MarkCollected();
            seabedSalvage.Remove(id);
            Destroy(actor.gameObject);
            seabedRecords.Remove(SeabedSalvageRecord.FromSlot(slot, worldSeed.Value));
            diver.ConfirmInteraction();
            Publish();
            SeabedSalvageCollected(id, (byte)resource, at, ground, rotation, scale);
        }

        [ObserversRpc]
        void SeabedSalvageCollected(string stableId, byte resource, Vector3 at, Vector3 ground, Quaternion rotation, float scale)
        {
            RemoveSeabedSalvage(stableId);
            PlaySeabedSalvageVfx((SeabedSalvageResource)resource, ground, rotation, scale);
            var sound = (SeabedSalvageResource)resource switch
            {
                SeabedSalvageResource.Biomass => WorldSound.SalvageBiomass,
                SeabedSalvageResource.Chitin => WorldSound.SalvageChitin,
                SeabedSalvageResource.Scrap => WorldSound.SalvageScrap,
                _ => WorldSound.SalvageElectronics
            };
            Sounds?.Shot(sound, at);
        }

        void TickSeabedSalvageRespawn()
        {
            if (!IsServerInitialized || team == null || pendingDepth != 1 || CurrentDepth != 1 || transitionRemaining > 0) return;
            var tuning = SeabedSalvageActor.Definition?.tuning;
            if (!tuning || !tuning.respawnEnabled || Time.unscaledTime < nextSeabedRespawnCheck) return;
            nextSeabedRespawnCheck = Time.unscaledTime + tuning.respawnCheckInterval;
            int spawned = 0;
            foreach (var slot in team.seabedSalvageSlots)
            {
                if (slot.active) continue;
                slot.respawnRemaining = Mathf.Max(0, slot.respawnRemaining - tuning.respawnCheckInterval);
                if (slot.respawnRemaining > 0) continue;
                if (spawned >= tuning.respawnMaxPerTick) continue;
                if (TryRespawnSeabedSlot(slot)) spawned++;
                else slot.respawnRemaining = tuning.respawnRetryDelay;
            }
        }

        bool TryRespawnSeabedSlot(TeamProgress.SeabedSalvageSlotState slot)
        {
            var reef = Nereid.ProceduralReef.Active;
            var tuning = SeabedSalvageActor.Definition.tuning;
            if (!reef || reef.Bed == null) return false;
            var random = new ReefRandom(worldSeed.Value, ReefRandom.Combine(7741, slot.generation + 1, seabedRespawnSerial++));
            var previousPosition = slot.position;
            int previousGeneration = slot.generation, previousVariant = slot.variant;
            var previousRotation = slot.rotation;
            float previousScale = slot.scale;
            for (int attempt = 0; attempt < tuning.respawnPlacementAttempts; attempt++)
            {
                var at = random.InCircle(reef.Layout.Settings.radius - reef.Layout.Settings.boundaryBand - 2);
                if (!SeabedSalvagePlan.Eligible(reef.Layout, tuning, at) ||
                    Vector2.Distance(at, previousPosition.XZ()) < tuning.respawnMinPreviousPositionDistance ||
                    seabedSalvage.Values.Any(actor => (actor.transform.position.XZ() - at).sqrMagnitude < 2.25f) ||
                    !SeabedSpawnHidden(reef.Layout.OnBed(at), tuning)) continue;
                var candidate = new SeabedSalvageCandidate
                {
                    stableId = slot.slotId,
                    resource = slot.resource,
                    variant = random.Next(4),
                    position = reef.Layout.OnBed(at),
                    yaw = random.Range(0, 360),
                    scale = random.Range(tuning.uniformScale.x, tuning.uniformScale.y),
                    burial = random.Range(tuning.burialDepth.x, tuning.burialDepth.y)
                };
                if (!SeabedSalvagePlacementResolver.TryResolve(reef, SeabedSalvageActor.Definition, candidate,
                    seabedGround, seabedOverlap, out var placement, out _)) continue;
                slot.generation++;
                slot.variant = placement.variant;
                slot.position = placement.position;
                slot.rotation = placement.rotation;
                slot.scale = placement.scale;
                slot.active = true;
                slot.respawnRemaining = -1f;
                if (SaveTransaction()) return SpawnRestoredSeabedSlot(slot);
                slot.generation = previousGeneration;
                slot.variant = previousVariant;
                slot.position = previousPosition;
                slot.rotation = previousRotation;
                slot.scale = previousScale;
                slot.active = false;
                slot.respawnRemaining = 0;
                return false;
            }
            return false;
        }

        bool SpawnRestoredSeabedSlot(TeamProgress.SeabedSalvageSlotState slot)
        {
            var record = SeabedSalvageRecord.FromSlot(slot, worldSeed.Value);
            seabedRecords.Add(record);
            CreateSeabedActor(record);
            return true;
        }

        bool SeabedSpawnHidden(Vector3 at, SeabedSalvageTuning tuning)
        {
            foreach (var diver in DiverMotor.ServerDivers)
            {
                if (!diver || diver.IsDead) continue;
                var eye = diver.transform.position + Vector3.up * .6f;
                var delta = at - eye;
                float distance = delta.magnitude;
                if (distance < tuning.respawnMinPlayerDistance) return false;
                if (distance > tuning.respawnVisibilityDistance) continue;
                if (Vector3.Angle(diver.AimDirection, delta) > 70) continue;
                var tool = diver.GetComponent<HarpoonTool>();
                int mask = tool && tool.tuning ? tool.tuning.hitMask : Physics.DefaultRaycastLayers;
                if (!WorldAcoustics.Obstructed(eye, at, seabedGround, mask)) return false;
            }
            return ReefHabitats.CanArrive(at, tuning.respawnMinPlayerDistance, tuning.respawnVisibilityDistance);
        }

        static int SeabedSlotHash(string slotId)
        {
            unchecked
            {
                uint hash = 2166136261;
                for (int i = 0; i < slotId.Length; i++) hash = (hash ^ slotId[i]) * 16777619;
                return (int)hash;
            }
        }

        void PlaySeabedSalvageVfx(SeabedSalvageResource resource, Vector3 ground, Quaternion rotation, float scale)
        {
            SeabedSalvageVfxPool.Play(ground, rotation, resource, scale);
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            if (!SeabedDebugVisible) return;
            foreach (var rejected in seabedRejected)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawWireSphere(rejected.at, .18f);
                UnityEditor.Handles.Label(rejected.at + Vector3.up * .22f, rejected.reason);
            }
            var reef = Nereid.ProceduralReef.Active;
            if (reef?.Layout == null) return;
            UnityEditor.Handles.color = new Color(1f, .35f, .25f, .75f);
            var tuning = SeabedSalvageActor.Definition?.tuning;
            if (!tuning) return;
            var berth = reef.Layout.Settings.cargoBerth;
            UnityEditor.Handles.DrawWireDisc(reef.Layout.OnBed(berth, .2f), Vector3.up,
                reef.Layout.Settings.cargoBerthRadius + tuning.cargoClearance);
            float radius = reef.Layout.Settings.radius - reef.Layout.Settings.boundaryBand - 2;
            UnityEditor.Handles.DrawWireDisc(new Vector3(0, reef.Layout.Settings.baseHeight, 0), Vector3.up, radius);
        }
#endif
    }
}
