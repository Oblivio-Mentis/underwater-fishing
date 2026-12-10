using System;
using System.Collections.Generic;

namespace Raid
{
    public enum ProcessorStage : byte { Idle, Transport, Processing, Ready }

    [Serializable]
    public struct ProcessorLaneState
    {
        public long fishId;
        public ProcessorStage stage;
        public float progress;
    }

    public sealed partial class TeamProgress
    {
        public const int ProcessorCount = 4;
        public List<long> processingQueue = new();
        public ProcessorLaneState[] processorLanes = new ProcessorLaneState[ProcessorCount];
        public int processingSequence;
        public float launchCooldown;
        public bool processingBlocked;
        public List<long> feedingFish = new();
        public FishRouteState feedingRoute;

        public void InvalidateSelection()
        {
            reservoirSelectionRevision = reservoirSelectionRevision == int.MaxValue ? 0 : reservoirSelectionRevision + 1;
        }

        public bool InProcessor(long id)
        {
            foreach (var lane in processorLanes)
                if (lane.fishId == id && lane.stage != ProcessorStage.Idle) return true;
            return false;
        }

        public bool InFeedPipe(long id)
        {
            if (!feedingRoute.active) return false;
            int end = FishFlow.EnteredPipe(feedingRoute.elapsed, feedingFish.Count);
            for (int i = feedingRoute.completed; i < end; i++)
                if (feedingFish[i] == id) return true;
            return false;
        }

        public int ReservoirCount
        {
            get
            {
                int count = tank.Count;
                foreach (var lane in processorLanes) if (lane.fishId != 0) count--;
                int entered = FishFlow.EnteredPipe(feedingRoute.elapsed, feedingFish.Count);
                for (int i = feedingRoute.completed; i < entered; i++) if (feedingFish[i] != 0) count--;
                return count;
            }
        }

        public void RemoveWaitingAssignment(CatchItem fish)
        {
            InvalidateSelection();
            processingQueue.Remove(fish.id);
            int index = feedingFish.IndexOf(fish.id);
            // Preserve launch times and indices for the other fish in the feed pipe.
            if (index >= 0)
            {
                feedingFish[index] = 0;
                while (feedingFish.Count > feedingRoute.completed && feedingFish[feedingFish.Count - 1] == 0)
                    feedingFish.RemoveAt(feedingFish.Count - 1);
                feedingRoute.total = feedingFish.Count;
                if (feedingRoute.completed >= feedingFish.Count)
                {
                    feedingRoute.active = false;
                    feedingFish.Clear();
                }
            }
            fish.dispatchCommitted = false;
            fish.destination = CatchDestination.Hold;
        }

        // Preserve the actual CatchItem instances held by the defense and cargo systems.
        // This checkpoint is taken only for discrete dispatch transactions.
        public Action DispatchRollback()
        {
            var queue = new List<long>(processingQueue);
            var feed = new List<long>(feedingFish);
            var lanes = (ProcessorLaneState[])processorLanes.Clone();
            var route = feedingRoute;
            var stock = tank.ToArray();
            var assignments = Array.ConvertAll(stock, f => (f.destination, f.dispatchCommitted, f.processingOperator));
            var treasury = Treasury;
            var cycle = manualCycle;
            var remainder = processingRemainder;
            int sequence = processingSequence, revision = teamRevision, selection = reservoirSelectionRevision;
            int offering = offeringPoints;
            float cooldown = launchCooldown;
            bool blocked = processingBlocked, started = feedingStarted;
            long peak = cycleFoodPeak, diverted = cycleDivertedFood;
            long available = availableFoodBeforeFeeding, reservoir = reservoirFoodBeforeFeeding;
            return () =>
            {
                processingQueue = queue; feedingFish = feed; processorLanes = lanes; feedingRoute = route;
                tank.Clear(); tank.AddRange(stock);
                for (int i = 0; i < stock.Length; i++)
                    (stock[i].destination, stock[i].dispatchCommitted, stock[i].processingOperator) = assignments[i];
                processingSequence = sequence; reservoirSelectionRevision = selection;
                Treasury = treasury; processingRemainder = remainder; teamRevision = revision;
                manualCycle = cycle;
                offeringPoints = offering; launchCooldown = cooldown; processingBlocked = blocked;
                feedingStarted = started; cycleFoodPeak = peak; cycleDivertedFood = diverted;
                availableFoodBeforeFeeding = available; reservoirFoodBeforeFeeding = reservoir;
            };
        }

        public bool LaunchProcessor(int index, ProgressionTuning tuning)
        {
            if (rulesetId == CurrentRuleset || index < 0 || index >= WorkingProcessorLanes || processorLanes[index].fishId != 0 ||
                processingBlocked || launchCooldown > 0) return false;
            while (processingQueue.Count > 0)
            {
                long id = processingQueue[0];
                processingQueue.RemoveAt(0);
                var fish = tank.Find(f => f.id == id);
                if (fish == null || !fish.dispatchCommitted || fish.destination != CatchDestination.Process) continue;
                ObserveFoodOpportunity(ReservoirFood(tuning) + offeringPoints);
                RecordFoodDiversion(FoodValue(fish, tuning));
                processorLanes[index] = new ProcessorLaneState { fishId = id, stage = ProcessorStage.Transport };
                InvalidateSelection();
                launchCooldown = FishFlow.LaunchAt(1);
                return true;
            }
            return false;
        }

        public bool AdvanceProcessor(int index, float seconds, float duration)
        {
            var lane = processorLanes[index];
            if (lane.stage != ProcessorStage.Transport && lane.stage != ProcessorStage.Processing) return false;
            float stageSeconds = lane.stage == ProcessorStage.Transport ? FishFlow.DeliverySeconds : duration;
            lane.progress += seconds / stageSeconds;
            bool ended = lane.progress >= 1f;
            if (ended)
            {
                bool arrived = lane.stage == ProcessorStage.Transport;
                lane.stage = arrived ? ProcessorStage.Processing : ProcessorStage.Ready;
                lane.progress = arrived ? 0f : 1f;
            }
            processorLanes[index] = lane;
            return ended;
        }

        public bool SettleProcessor(int index, ProgressionTuning tuning, Func<bool> persist, out MaterialCost earned)
        {
            earned = default;
            var lane = processorLanes[index];
            if (lane.stage != ProcessorStage.Ready) return false;
            var rollback = DispatchRollback();
            bool committed = false;
            try
            {
                if (CreditProcessedCatch(lane.fishId, tuning, out earned))
                {
                    processorLanes[index] = default;
                    committed = persist();
                    if (committed) return true;
                }
            }
            catch (OverflowException) { }
            finally { if (!committed) rollback(); }
            earned = default;
            return false;
        }

        internal void MigrateProcessing()
        {
            processingQueue = new(); processorLanes = new ProcessorLaneState[ProcessorCount];
            feedingFish = new(); feedingRoute = default;
            if (tank == null || tank.Exists(fish => fish == null))
                throw new InvalidOperationException("Missing legacy reservoir stock.");
            foreach (var fish in tank)
            {
                if (!fish.dispatchCommitted) continue;
                if (fish.destination == CatchDestination.Process) processingQueue.Add(fish.id);
                else if (fish.destination == CatchDestination.Feed && feedingStarted && gamePhase == GameCyclePhase.Feeding)
                    feedingFish.Add(fish.id);
                else { fish.destination = CatchDestination.Hold; fish.dispatchCommitted = false; }
            }
            if (feedingFish.Count > 0)
                feedingRoute = new FishRouteState { active = true, feeding = true, sequence = 1, total = feedingFish.Count };
        }

        internal void ValidateProcessing()
        {
            if (processorLanes == null || processorLanes.Length != ProcessorCount || processingQueue == null ||
                feedingFish == null || !float.IsFinite(launchCooldown) || launchCooldown < 0 ||
                !float.IsFinite(feedingRoute.elapsed) || feedingRoute.elapsed < 0 ||
                feedingRoute.completed < 0 || feedingRoute.completed > feedingRoute.total ||
                (feedingRoute.active ? feedingRoute.total != feedingFish.Count || feedingRoute.completed >= feedingFish.Count || !feedingRoute.feeding : feedingFish.Count != 0))
                throw new InvalidOperationException("Invalid dispatch state.");
            var assigned = new HashSet<long>();
            void Claim(long id, CatchDestination destination)
            {
                if (!assigned.Add(id) || !tank.Exists(f => f.id == id && f.dispatchCommitted && f.destination == destination))
                    throw new InvalidOperationException("Invalid or duplicated dispatch identity.");
            }
            foreach (long id in processingQueue) Claim(id, CatchDestination.Process);
            for (int i = 0; i < processorLanes.Length; i++)
            {
                var lane = processorLanes[i];
                if (!float.IsFinite(lane.progress) || lane.progress < 0 || lane.progress > 1 ||
                    (int)lane.stage > (int)ProcessorStage.Ready ||
                    (lane.stage == ProcessorStage.Idle ? lane.fishId != 0 || lane.progress != 0 : i >= WorkingProcessorLanes) ||
                    (lane.stage == ProcessorStage.Ready && lane.progress != 1))
                    throw new InvalidOperationException("Invalid processing lane.");
                if (lane.stage != ProcessorStage.Idle) Claim(lane.fishId, CatchDestination.Process);
            }
            for (int i = 0; i < feedingFish.Count; i++)
                if (feedingFish[i] != 0)
                {
                    if (i < feedingRoute.completed) throw new InvalidOperationException("Delivered feed still owned by route.");
                    Claim(feedingFish[i], CatchDestination.Feed);
                }
            foreach (var fish in tank)
                if (fish.dispatchCommitted != assigned.Contains(fish.id))
                    throw new InvalidOperationException("Orphaned dispatch assignment.");
        }
    }
}
