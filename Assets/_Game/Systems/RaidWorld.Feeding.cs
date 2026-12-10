using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        readonly HashSet<long> foodIds = new();
        double lastCycleUpdate;
        bool cycleClockRunning;
        ManualFeedingCycle? nextCyclePending;
        float nextCycleSaveRetry, nextFeedingDebug;
        string feedingDebug = "";
        public string FeedingDebug => feedingDebug;
        public bool IsNight => false;
        internal bool PauseTutorialSeaSpawns => false;
        internal bool KrakenAngry => (team ?? view)?.manualCycle.krakenAngry == true;
        double CycleNetworkTime => BreathClock;

        internal float DisplayCycleSeconds(TeamProgress progress)
        {
            double elapsed = progress.cycleRunning ? Math.Max(0, CycleNetworkTime - progress.cycleSampleTime) : 0;
            return (float)Math.Max(0, progress.manualCycle.remainingSeconds - elapsed);
        }

        int PlayingCrewCount()
        {
            int count = 0;
            foreach (var connection in ServerManager.Clients.Values)
                if (TryCampaignDiver(connection, out _)) count++;
            return count;
        }

        int CountCrewHeldFish()
        {
            int held = 0;
            foreach (var binding in crewProfiles)
            {
                if (!binding.Key.IsActive || TutorialPlayer(binding.Key) is not PlayerProgress profile) continue;
                held += profile.carriedCatch.Count;
                if (profile.pocketStacks == null) continue;
                foreach (var slot in profile.pocketStacks)
                {
                    if (slot.serial <= 0) continue;
                    var stored = team.rigs.Find(r => r.serial == slot.serial && r.mode == "stored");
                    if (stored != null) held += stored.contents.Count;
                }
            }
            // An open net has two holders but only one cargo manifest.
            foreach (var rig in team.rigs)
                if ((rig.NetOpen || rig.mode == "carried") && rig.operatorId >= 0 &&
                    ServerManager.Clients.ContainsKey(rig.operatorId))
                    held += rig.contents.Count;
            return held;
        }

        int CountAvailableCatch()
        {
            foodIds.Clear();
            void Add(CatchItem fish)
            {
                if (ManualFeedingCycle.IsEdible(fish)) foodIds.Add(fish.id);
            }
            foreach (var connection in ServerManager.Clients.Values)
                if (TryCampaignDiver(connection, out var diver) && diver.TryGetComponent<HarpoonTool>(out var tool))
                {
                    tool.VisitCarriedCatch(Add);
                    var profile = team.Player(ProgressKey(diver));
                    if (profile?.pocketStacks == null) continue;
                    foreach (var slot in profile.pocketStacks)
                        if (slot.kind == "net" && slot.serial > 0 &&
                            team.rigs.Find(r => r.serial == slot.serial && r.kind == "net" && r.mode == "stored") is TechRig net)
                            foreach (var fish in net.contents) Add(fish);
                }
            foreach (var rig in team.rigs)
            {
                if (rig.kind is not ("net" or "vacuum") || rig.depth != CurrentDepth || rig.mode is "pending" or "stored" or "spent" ||
                    rig.mode == "carried" && !TechDiver(rig.operatorId)) continue;
                if (rig.mode == "dropped" && !MarineSpawn.WithinExpedition(rig.position)) continue;
                foreach (var fish in rig.contents) Add(fish);
            }
            foreach (var loose in team.looseCatches)
            {
                int index = DropIndex(loose.fish.id);
                if (index < 0) continue;
                var drop = dropped[index];
                if (!drop.spoiled && !drop.crabCarried && drop.depth == CurrentDepth && MarineSpawn.WithinExpedition(drop.position))
                    Add(loose.fish);
            }
            return foodIds.Count;
        }

        bool StartManualCycle()
        {
            int crew = PlayingCrewCount();
            if (team.manualCycle.started || crew == 0) return false;
            var before = team.manualCycle;
            team.manualCycle.SetCrew(crew, progression);
            team.manualCycle.started = true;
            team.manualCycle.revision++;
            if (!SaveTransaction()) { team.manualCycle = before; return false; }
            lastCycleUpdate = Time.timeAsDouble;
            cycleClockRunning = true;
            Publish();
            return true;
        }

        // Catch transactions refresh this clock before validating the client's cycle ID.
        void RefreshManualCycle()
        {
            double now = Time.timeAsDouble;
            double elapsed = Math.Max(0, now - lastCycleUpdate);
            lastCycleUpdate = now;
            AdvanceManualCycle(elapsed);
        }

        void AdvanceManualCycle(double elapsed)
        {
            int crew = PlayingCrewCount();
            ref var cycle = ref team.manualCycle;
            if (!cycle.started)
            {
                int previousCrew = cycle.crewSizeAtStart;
                cycle.SetCrew(crew, progression);
                if (previousCrew != cycle.crewSizeAtStart) Publish();
                return;
            }
            bool wasRunning = cycleClockRunning;
            cycleClockRunning = crew > 0;
            if (wasRunning && cycleClockRunning)
                cycle.remainingSeconds = Math.Max(0, cycle.remainingSeconds - elapsed);
            if (wasRunning != cycleClockRunning) { Save(); Publish(); }
            if (crew == 0 || !cycle.CanClose) return;

            var expired = cycle;
            if (nextCyclePending == null)
            {
                var next = expired;
                next.Next(CountAvailableCatch(), crew, progression);
                nextCyclePending = next;
            }
            if (Time.unscaledTime < nextCycleSaveRetry) return;
            cycle = nextCyclePending.Value;
            if (!SaveTransaction())
            {
                cycle = expired;
                nextCycleSaveRetry = Time.unscaledTime + 1f;
                return;
            }
            nextCyclePending = null;
            nextCycleSaveRetry = 0;
            message.Value = expired.satisfied ? "Начался новый цикл кормления" : "";
            Publish();
        }

        // Retired panel requests may still arrive from authored content until its removal.
        [ServerRpc(RequireOwnership = false)]
        public void RequestSleep(NetworkConnection sender = null)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (team != null && TryCampaignDiver(sender, out var diver) && !diver.IsHelpless && diver.IsInside &&
                ShipConsole.CanUseKind(diver, ShipConsoleKind.Sleep))
                ValidatedRestRequest?.Invoke(diver, team.gamePhase);
#endif
        }

        [ServerRpc(RequireOwnership = false)]
        public void RequestFeedingDebug(NetworkConnection sender = null)
        {
            if (sender?.IsAuthenticated != true || sender.FirstObject == null || team == null) return;
            var cycle = team.manualCycle;
            ReplyFeedingDebug(sender, $"Цикл {cycle.cycleId} · {cycle.remainingSeconds:F1} с · уровень {cycle.quotaTier}\n" +
                $"Экипаж {cycle.crewSizeAtStart} · скормлено {cycle.fedFish}/{cycle.requiredFish} · " +
                $"переработано {cycle.processedFishThisCycle} · доступно {CountAvailableCatch()}");
        }

        [TargetRpc]
        void ReplyFeedingDebug(NetworkConnection target, string value) => feedingDebug = value;

        public void RefreshFeedingDebug()
        {
            if (!IsClientInitialized || Time.unscaledTime < nextFeedingDebug) return;
            nextFeedingDebug = Time.unscaledTime + .5f;
            RequestFeedingDebug();
        }
    }
}
