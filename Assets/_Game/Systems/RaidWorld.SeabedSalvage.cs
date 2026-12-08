using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using Raid.World;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        readonly Dictionary<string, SeabedSalvageActor> seabedSalvage = new(StringComparer.Ordinal);
        readonly RaycastHit[] seabedGround = new RaycastHit[24];
        readonly Collider[] seabedOverlap = new Collider[32];
        GameObject seabedSalvagePrefab;
        int seabedPlanSeed;
        bool seabedWatching;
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

        void StopSeabedSalvage()
        {
            var reef = Nereid.ProceduralReef.Active;
            if (reef) reef.Built -= OnSeabedReefBuilt;
            seabedWatching = false;
            ClearSeabedSalvage();
        }

        void OnSeabedReefBuilt(Nereid.ProceduralReef reef) => RebuildSeabedSalvage();
        void OnSeabedDepthChanged(int previous, int next, bool server)
        {
            if (next != 1) ClearSeabedSalvage();
            else RebuildSeabedSalvage();
        }

        void RebuildSeabedSalvage()
        {
            if (!seabedWatching || seabedPlanSeed == worldSeed.Value && seabedSalvage.Count > 0) return;
            var reef = Nereid.ProceduralReef.Active;
            if (!reef || worldSeed.Value == 0 || depth.Value != 1 || IsServerInitialized && pendingDepth != 1 ||
                reef.Layout == null || reef.CompletedSeed != worldSeed.Value || reef.Bed == null) return;
            if (IsServerInitialized ? team == null : view == null) return;
            ClearSeabedSalvage();
#if UNITY_EDITOR
            seabedRejected.Clear();
#endif
            var definition = SeabedSalvageActor.Definition;
            if (!definition || !definition.tuning) return;
            if (!seabedSalvagePrefab) seabedSalvagePrefab = Resources.Load<GameObject>("SeabedSalvage/Actor");
            if (!seabedSalvagePrefab)
            {
                Debug.LogError("[WORLD-01] SeabedSalvage/Actor.prefab is missing.");
                return;
            }
            var ledger = IsServerInitialized ? team.collectedSeabedSalvage : view.collectedSeabedSalvage;
            var candidates = SeabedSalvagePlan.Generate(worldSeed.Value, 1, reef.Layout, definition.tuning, 6);
            int target = Mathf.Min(definition.tuning.targetCount, candidates.Count);
            foreach (var candidate in candidates)
            {
                if (seabedSalvage.Count >= target) break;
                if (ledger.Contains(candidate.stableId)) continue;
                if (!SeabedSalvagePlacementResolver.TryResolve(reef, definition, candidate, seabedGround, seabedOverlap,
                    out var placement, out string rejection))
                {
#if UNITY_EDITOR
                    if (SeabedDebugVisible) seabedRejected.Add((candidate.position + Vector3.up * .2f, rejection));
#endif
                    continue;
                }
                var instance = Instantiate(seabedSalvagePrefab, placement.position, placement.rotation);
                instance.name = "Seabed / " + candidate.stableId;
                var actor = instance.GetComponent<SeabedSalvageActor>();
                actor.Configure(placement);
                seabedSalvage.Add(actor.StableId, actor);
            }
            seabedPlanSeed = worldSeed.Value;
            if (IsServerInitialized)
            {
                var distribution = seabedSalvage.Values.GroupBy(actor => actor.Resource).OrderBy(pair => pair.Key)
                    .Select(pair => pair.Key + "=" + pair.Count());
                Debug.Log($"[WORLD-01] Reef {worldSeed.Value}: {seabedSalvage.Count}/{target} seabed finds; {string.Join(", ", distribution)}.");
            }
        }

        void ClearSeabedSalvage()
        {
            seabedPlanSeed = 0;
            foreach (var actor in seabedSalvage.Values) if (actor) Destroy(actor.gameObject);
            seabedSalvage.Clear();
        }

        void ReconcileSeabedSalvage()
        {
            if (IsServerInitialized || view?.collectedSeabedSalvage == null) return;
            foreach (string id in view.collectedSeabedSalvage) RemoveSeabedSalvage(id);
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
            var diver = sender.FirstObject.GetComponent<DiverMotor>();
            if (!actor.ServerCanCollect(diver)) return;
            var reward = SeabedSalvageDefinition.Reward(actor.Resource);
            if (!team.TryCollectSeabedSalvage(actor.StableId, reward, SaveTransaction, out string reason))
            {
                message.Value = reason;
                return;
            }
            string id = actor.StableId;
            var at = actor.InteractionPoint;
            var resource = actor.Resource;
            actor.MarkCollected();
            seabedSalvage.Remove(id);
            Destroy(actor.gameObject);
            diver.ConfirmInteraction();
            Publish();
            SeabedSalvageCollected(id, (byte)resource, at);
        }

        [ObserversRpc]
        void SeabedSalvageCollected(string stableId, byte resource, Vector3 at)
        {
            RemoveSeabedSalvage(stableId);
            var sound = (SeabedSalvageResource)resource switch
            {
                SeabedSalvageResource.Biomass => WorldSound.SalvageBiomass,
                SeabedSalvageResource.Chitin => WorldSound.SalvageChitin,
                SeabedSalvageResource.Scrap => WorldSound.SalvageScrap,
                _ => WorldSound.SalvageElectronics
            };
            Sounds?.Shot(sound, at);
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
