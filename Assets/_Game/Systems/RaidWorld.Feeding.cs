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
        internal bool KrakenAngry => (IsServerInitialized ? team : view)?.manualCycle.krakenAngry == true;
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

        int CountAvailableCatch()
        {
            foodIds.Clear();
            void Add(CatchItem fish)
            {
                if (ManualFeedingCycle.IsEdible(fish)) foodIds.Add(fish.id);
            }
            foreach (var connection in ServerManager.Clients.Values)
                if (TryCampaignDiver(connection, out var diver) && diver.TryGetComponent<HarpoonTool>(out var tool))
                    tool.VisitCarriedCatch(Add);
            foreach (var rig in team.rigs)
            {
                if (rig.kind is not ("net" or "vacuum") || rig.depth != CurrentDepth || rig.mode is "stored" or "spent" ||
                    rig.mode == "carried" && !TechDiver(rig.operatorId)) continue;
                if (rig.mode == "dropped" && !MarineSpawn.WithinExpedition(rig.position)) continue;
                foreach (var fish in rig.contents) Add(fish);
            }
            foreach (var item in dropped)
                if (item.kind == DroppedKind.Catch && !item.spoiled && !item.crabCarried &&
                    item.depth == CurrentDepth && item.Fish && MarineSpawn.WithinExpedition(item.position))
                    Add(item.Fish.ToCargo(item.id));
            return foodIds.Count;
        }

        void StartManualCycle()
        {
            if (team.manualCycle.started) return;
            int crew = PlayingCrewCount();
            if (crew == 0) return;
            team.manualCycle.SetCrew(crew, progression);
            team.manualCycle.started = true;
            team.manualCycle.revision++;
            lastCycleUpdate = Time.timeAsDouble;
            cycleClockRunning = true;
            Save();
            Publish();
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
            message.Value = expired.satisfied ? "????? ???? ???????" : "?????? ???. ???? ?????????? ???????.";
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
            ReplyFeedingDebug(sender, $"???? {cycle.cycleId} ? {cycle.remainingSeconds:F1} ? ? ??????? {cycle.quotaTier}\n" +
                $"?????? {cycle.crewSizeAtStart} ? ?????????? {cycle.fedFish}/{cycle.requiredFish} ? " +
                $"???????????? {cycle.processedFishThisCycle} ? ???????? {CountAvailableCatch()}");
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
