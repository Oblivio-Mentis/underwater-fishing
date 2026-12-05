using System.Collections.Generic;
using System.Linq;
using FishNet.Object.Synchronizing;
using UnityEngine;
namespace Raid
{
    public sealed partial class RaidWorld
    {

        readonly SyncVar<FishRouteState> feedClock = new();
        readonly SyncList<ProcessorLaneState> laneClocks = new();
        float nextRoutePublish, nextCreditRetry, nextFeedRetry;
        TeamProgress DispatchTeam => IsServerInitialized ? team : View;
        public FishRouteState FeedingRoute => IsServerInitialized && team != null ? team.feedingRoute : feedClock.Value;
        public ProcessorLaneState ProcessorLane(int lane)
        {
            if (lane < 0 || lane >= TeamProgress.ProcessorCount) return default;
            if (IsServerInitialized && team != null) return team.processorLanes[lane];
            return lane < laneClocks.Count ? laneClocks[lane] : default;
        }
        public long ActiveRouteId(int index)
        {
            var ids = DispatchTeam?.feedingFish;
            return ids != null && index >= 0 && index < ids.Count ? ids[index] : 0;
        }
        public int ProcessingQueueCount => DispatchTeam?.processingQueue.Count ?? 0;
        public FishRouteState ProcessingRoute
        {
            get
            {
                var model = DispatchTeam;
                if (model == null) return default;
                int count = model.processingQueue.Count;
                for (int i = 0; i < TeamProgress.ProcessorCount; i++) if (ProcessorLane(i).fishId != 0) count++;
                return new FishRouteState { active = count > 0, total = count, sequence = model.processingSequence,
                    failed = model.processingBlocked };
            }
        }
        // Older presentation trials read whichever switch is currently running.
        public FishRouteState FishRoute => FeedingRoute.active ? FeedingRoute : ProcessingRoute;
        public event System.Action<MaterialCost,MaterialCost,MaterialCost,bool> ProcessingFinished;
        public bool IsInFishPipe(long id)
        {
            if (id <= 0) return false;
            for (int i = 0; i < TeamProgress.ProcessorCount; i++) if (ProcessorLane(i).fishId == id) return true;
            var route = FeedingRoute;
            int entered = FishFlow.EnteredPipe(route.elapsed, route.total);
            for (int i = route.completed; route.active && i < entered; i++) if (ActiveRouteId(i) == id) return true;
            return false;
        }
        public bool HasFishDispatch
        {
            get
            {
                if (FeedingRoute.active) return true;
                for (int i = 0; i < TeamProgress.ProcessorCount; i++)
                    if (ProcessorLane(i).stage == ProcessorStage.Transport) return true;
                return false;
            }
        }
        void ResetFishRoute()
        {
            feedClock.Value = default; laneClocks.Clear();
            for (int i = 0; i < TeamProgress.ProcessorCount; i++) laneClocks.Add(default);
            nextRoutePublish = nextCreditRetry = nextFeedRetry = 0;
        }
        void PublishDispatch()
        {
            feedClock.Value = team.feedingRoute;
            for (int i = 0; i < TeamProgress.ProcessorCount; i++)
            {
                var lane = team.processorLanes[i];
                if (!lane.Equals(laneClocks[i])) laneClocks[i] = lane;
            }
        }

        internal bool AvailableForPlanning(CatchItem item) => item != null && !item.IsSalvage &&
            (!item.dispatchCommitted || DispatchTeam.processingQueue.Contains(item.id));

        internal bool AvailableForPlanning(CatchItem item, HashSet<long> routing) => AvailableForPlanning(item);
        internal int RoutingCount => FeedingRoute.active ? FeedingRoute.total : 0;
        internal List<CatchItem> AvailableSpecies(string species) =>
            DispatchTeam?.PlanningStock(species, AvailableForPlanning) ?? new List<CatchItem>();
        List<CatchItem> PlannedFish() => DispatchTeam?.tank.FindAll(item => FishRouteQuote.IsDraft(item)) ?? new List<CatchItem>();
        public long SelectionQuote(CatchDestination destination) => FishRouteQuote.ComputeSelection(PlannedFish(), destination, DispatchTeam?.reservoirSelectionRevision ?? 0);

        bool DispatchSingleFish(long id, CatchDestination destination)
        {
            var item = team.tank.Find(f => f.id == id);
            return item != null && CommitFishDispatch(destination, new List<CatchItem> { item });
        }

        bool BeginFishRoute(bool feeding)
        {
            var destination = feeding ? CatchDestination.Feed : CatchDestination.Process;
            return CommitFishDispatch(destination, team.tank.FindAll(item => !item.dispatchCommitted && CanRoute(item, destination)));
        }

        bool CommitFishDispatch(CatchDestination? destination) =>
            destination.HasValue && CommitFishDispatch(destination.Value, PlannedFish());

        bool CommitFishDispatch(CatchDestination destination, List<CatchItem> batch)
        {
            bool feeding = destination == CatchDestination.Feed;
            if (batch.Count == 0 || feeding && (!CanBeginFeeding || team.feedingRoute.active) ||
                batch.Exists(item => item.dispatchCommitted || !CanRoute(item,destination))) return false;
            var rollback = team.DispatchRollback();
            if (feeding && !team.TryStartFeeding(CountAvailableFood(), progression)) return false;
            foreach (var item in batch)
            {
                item.destination = destination; item.dispatchCommitted = true;
                (feeding ? team.feedingFish : team.processingQueue).Add(item.id);
            }
            if (feeding) team.feedingRoute = new FishRouteState { active = true, feeding = true,
                sequence = team.feedingRoute.sequence + 1, total = batch.Count };
            else team.processingSequence++;
            team.InvalidateSelection();
            if (!SaveTransaction()) { rollback(); return false; }
            message.Value = feeding ? "Началась подача корма" : "Рыба добавлена в очередь";
            PublishDispatch();
            return true;
        }

        bool StopFishRoute(bool feeding, long sequence)
        {
            var route = feeding ? FeedingRoute : ProcessingRoute;
            if (!route.active || route.stopping || route.sequence != sequence ||
                !feeding && team.processingQueue.Count == 0) return false;
            var rollback = team.DispatchRollback();
            if (feeding)
            {
                int entered = Mathf.Max(route.completed,FishFlow.EnteredPipe(route.elapsed,route.total));
                for (int i = entered; i < route.total; i++) ReleaseFishDispatch(team.feedingFish[i]);
                team.feedingFish.RemoveRange(entered, route.total-entered);
                route.total = entered; route.stopping = true; route.active = route.completed < entered;
                if (!route.active) team.feedingFish.Clear();
                team.feedingRoute = route;
            }
            else
            {
                foreach (long id in team.processingQueue) ReleaseFishDispatch(id);
                team.processingQueue.Clear(); team.processingSequence++;
            }
            team.InvalidateSelection();
            if (!SaveTransaction()) { rollback(); return false; }
            PublishDispatch();
            return true;
        }

        void TickRouteClock()
        {
            if (transitionRemaining > 0) return;
            float dt = Time.fixedDeltaTime;
            bool changed = TickFeedPipe(dt, out bool needsCheckpoint);
            team.launchCooldown = Mathf.Max(0, team.launchCooldown - dt);
            bool retry = Time.unscaledTime >= nextCreditRetry;
            bool blocked = team.processingBlocked && !retry;
            for (int i = 0; i < team.WorkingProcessorLanes; i++)
            {
                if (team.AdvanceProcessor(i, dt, team.ProcessingSeconds)) changed = needsCheckpoint = true;
                var lane = team.processorLanes[i];
                if (lane.stage != ProcessorStage.Ready || !retry) continue;
                var before = team.Treasury;
                if (team.SettleProcessor(i, progression, SaveTransaction, out var earned))
                {
                    needsCheckpoint = false;
                    catchOwners.Remove(lane.fishId);
                    SendProcessingReceipt(earned,before,team.Treasury);
                    changed = true;
                }
                else blocked = true;
            }
            if (blocked != team.processingBlocked) changed = needsCheckpoint = true;
            team.processingBlocked = blocked;
            if (blocked && retry) nextCreditRetry = Time.unscaledTime + 1f;
            if (!blocked && retry && team.launchCooldown <= 0 && team.processingQueue.Count > 0)
            {
                for (int i = 0; i < team.WorkingProcessorLanes; i++)
                {
                    if (team.processorLanes[i].fishId != 0) continue;
                    var rollback = team.DispatchRollback();
                    if (team.LaunchProcessor(i, progression))
                    {
                        if (SaveTransaction()) { changed = true; needsCheckpoint = false; }
                        else { rollback(); nextCreditRetry = Time.unscaledTime + 1f; }
                    }
                    break;
                }
            }
            if (needsCheckpoint) Save();
            if (changed) Publish();
            if (changed || Time.unscaledTime >= nextRoutePublish)
            {
                nextRoutePublish = Time.unscaledTime + .1f;
                PublishDispatch();
            }
        }

        bool TickFeedPipe(float dt, out bool needsCheckpoint)
        {
            needsCheckpoint = false;
            var route = team.feedingRoute;
            if (!route.active || Time.unscaledTime < nextFeedRetry) return false;
            int beforeEntry = FishFlow.EnteredPipe(route.elapsed, route.total);
            route.elapsed += dt;
            team.feedingRoute = route;
            bool changed = needsCheckpoint = beforeEntry != FishFlow.EnteredPipe(route.elapsed, route.total);
            while (route.completed < route.total &&
                route.elapsed >= FishFlow.DeliverySeconds + FishFlow.LaunchAt(route.completed))
            {
                int index = route.completed;
                long id = team.feedingFish[index];
                var rollback = team.DispatchRollback();
                bool delivered = id != 0 && team.Feed(id, progression);
                if (!delivered && id != 0) ReleaseFishDispatch(id);
                team.feedingFish[index] = 0;
                route.completed++;
                if (route.completed == route.total) { route.active = false; team.feedingFish.Clear(); }
                team.feedingRoute = route;
                if (!SaveTransaction()) { rollback(); nextFeedRetry = Time.unscaledTime + 1f; break; }
                needsCheckpoint = false;
                if (delivered) catchOwners.Remove(id);
                changed = true;
            }
            return changed;
        }

        void ReleaseFishDispatch(long id)
        {
            var fish = team.tank.Find(item => item.id == id);
            if (fish == null) return;
            fish.destination = CatchDestination.Hold; fish.dispatchCommitted = false;
        }

        [FishNet.Object.ServerRpc(RequireOwnership=false)]
        internal void SetFishQuantity(string species, int previous, int requested, Vector3 contact, int requestId, int expectedRevision,
            FishNet.Connection.NetworkConnection sender=null)
        {
            if(sender?.FirstObject==null || team==null)return;
            if(transitionRemaining>0){Respond(sender,requestId,false,"travel");return;}
            var diver=sender.FirstObject.GetComponent<DiverMotor>();
            if(!diver || diver.IsHelpless){Respond(sender,requestId,false,"helpless");return;}
            if(!diver.IsInside || !ShipConsole.CanPressAt(diver,ShipConsoleKind.Reservoir,contact))
            {Respond(sender,requestId,false,"range");return;}
            if(commandTimes.TryGetValue(sender.ClientId,out float last) && Time.unscaledTime-last<.15f)
            {Respond(sender,requestId,false,"cooldown");return;}
            commandTimes[sender.ClientId]=Time.unscaledTime;
            if (team.reservoirSelectionRevision != expectedRevision)
            { Respond(sender, requestId, false, "changed"); return; }
            if (!team.TrySetFishQuantity(species, previous, requested, AvailableForPlanning, SaveTransaction, out string reason))
            { Respond(sender, requestId, false, reason); return; }
            if (previous != requested) LearnTutorial(diver, "practice.reservoir");
            diver.ConfirmInteraction();
            Publish();
            Respond(sender,requestId,true,"ok");
        }

        bool ChooseFishRoute(long id,CatchDestination destination)
        {
            var item=team.tank.Find(item=>item.id==id);
            if(item==null || !AvailableForPlanning(item) || item.destination==destination || !CanRoute(item,destination))return false;
            var rollback = team.DispatchRollback();
            if (item.dispatchCommitted) team.RemoveWaitingAssignment(item);
            else team.InvalidateSelection();
            item.destination=destination;
            if (SaveTransaction()) return true;
            rollback();
            return false;
        }

        internal static bool CanRoute(CatchItem item,CatchDestination destination) => destination switch
        {
            CatchDestination.Feed=>!item.IsSalvage && item.offering>0,
            CatchDestination.Process=>!item.IsSalvage && (item.biomass>0 || item.chitin>0 || item.scrap>0 || item.electronics>0),
            _=>true
        };

        [FishNet.Object.ObserversRpc]
        void SendProcessingReceipt(MaterialCost total,MaterialCost before,MaterialCost after,bool fromSalvage=false)
        {
            ProcessingFinished?.Invoke(total,before,after,fromSalvage);
        }
    }
}
