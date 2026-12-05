using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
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
            prunedStockRevision = prunedStockCount = -1;
            trainingChoices.Clear();
            inspectedSwitches.Clear();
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
        readonly HashSet<long> ownQueuedFish = new();
        int prunedStockRevision = -1, prunedStockCount = -1;
        void ReconcileReservoirDrafts()
        {
            if (prunedStockRevision == team.reservoirSelectionRevision && prunedStockCount == team.tank.Count) return;
            prunedStockRevision=team.reservoirSelectionRevision;
            prunedStockCount=team.tank.Count;
            foreach (var player in team.players) Reconcile(player);
            foreach (var guest in tutorialGuests.Values) Reconcile(guest);
            void Reconcile(PlayerProgress player)
            {
                if (!team.PrunePlayerDraft(player)) return;
                var owner = crewProfiles.Keys.FirstOrDefault(c => TutorialPlayer(c) == player);
                if (owner != null) SendReservoirDraft(owner,player);
            }
        }

        readonly Dictionary<int,ShipConsoleKind> inspectedSwitches = new();

        [ServerRpc(RequireOwnership=false)]
        internal void InspectTrainingSwitch(ShipConsoleKind kind,Vector3 contact,NetworkConnection sender=null)
        {
            if (sender?.FirstObject==null || kind is not (ShipConsoleKind.Process or ShipConsoleKind.Feed) ||
                TutorialPlayer(sender) is not PlayerProgress learner ||
                learner.tutorialSteps.Contains(kind==ShipConsoleKind.Process ? "tour.process" : "tour.feed")) return;
            var diver=sender.FirstObject.GetComponent<DiverMotor>();
            if (ShipConsole.CanPressAt(diver,kind,contact)) inspectedSwitches[sender.ClientId]=kind;
        }

        bool ReadInspectedSwitch(NetworkConnection sender,string id)
        {
            if (id is not ("tour.process" or "tour.feed")) return true;
            return sender != null && inspectedSwitches.TryGetValue(sender.ClientId,out var inspected) &&
                inspected==(id=="tour.process" ? ShipConsoleKind.Process : ShipConsoleKind.Feed);
        }

        // A tutorial allocation holds one real catch until this operator commits, cancels
        // or disconnects. Free play keeps independent, non-reserving drafts.
        readonly SyncDictionary<int,long> trainingChoices = new();
        bool FirstAllocation(TeamProgress view) => view != null && view.r2Tutorial && !view.firstFeedingClockStarted &&
            !view.tutorialProcessingReleased;
        static bool CanAllocateFirst(PlayerProgress player) => player != null && player.tutorialSteps.Contains("H.Stock") &&
            !player.tutorialSteps.Contains("practice.process");
        internal int LocalAllocationLimit(int available) => !FirstAllocation(View) ? available :
            CanAllocateFirst(LocalProgress) ? Mathf.Min(available, 1) : 0;

        bool CanTrainWith(CatchItem fish, int ownerId)
        {
            if (fish == null || fish.dispatchCommitted || !CanRoute(fish,CatchDestination.Process)) return false;
            foreach (var claim in trainingChoices)
                if (claim.Key != ownerId && claim.Value == fish.id) return false;
            return true;
        }

        void ClearTrainingChoice(NetworkConnection owner, PlayerProgress player)
        {
            inspectedSwitches.Remove(owner.ClientId);
            trainingChoices.Remove(owner.ClientId);
            if (FirstAllocation(team) && player?.reservoirDraft?.Count > 0)
                player.SaveDraft(new List<long>(), SaveTransaction);
        }

        internal bool LocalCanPlan(CatchItem fish) => fish != null && !fish.IsSalvage &&
            (FirstAllocation(View) ? CanTrainWith(fish,NetworkManager.ClientManager.Connection?.ClientId ?? -1) :
                !fish.dispatchCommitted || ownQueuedFish.Contains(fish.id) && View.processingQueue.Contains(fish.id));
        internal bool InLocalDraft(CatchItem fish) => fish != null && !fish.dispatchCommitted &&
            LocalProgress?.reservoirDraft?.Contains(fish.id) == true;
        internal int LocalDraftRevision => LocalProgress?.draftRevision ?? 0;
        internal List<CatchItem> AvailableSpecies(string species) => View?.tank
            .Where(item => LocalCanPlan(item) && item.species == species)
            .OrderByDescending(InLocalDraft).ThenBy(item => item.dispatchCommitted).ThenBy(item => item.id).ToList() ?? new List<CatchItem>();
        List<CatchItem> PlannedFish() => DispatchTeam?.tank.FindAll(item => FishRouteQuote.IsDraft(item)) ?? new List<CatchItem>();
        static List<CatchItem> PersonalBatch(PlayerProgress player, TeamProgress stock) => stock?.tank.FindAll(f =>
            !f.IsSalvage && !f.dispatchCommitted && player?.reservoirDraft?.Contains(f.id) == true) ?? new List<CatchItem>();
        static long PersonalQuote(CatchDestination route, PlayerProgress player, TeamProgress stock) =>
            FishRouteQuote.ComputeSelection(PersonalBatch(player,stock),route,player?.draftRevision ?? 0);
        public long SelectionQuote(CatchDestination route) => PersonalQuote(route,LocalProgress,View);

        [TargetRpc]
        void ReceiveReservoirDraft(NetworkConnection target,List<long> ids,int revision,long[] queued)
        {
            LocalProgress ??= new PlayerProgress { pocketStacks=null };
            LocalProgress.reservoirDraft = new List<long>(ids);
            LocalProgress.draftRevision = revision;
            ownQueuedFish.Clear();
            ownQueuedFish.UnionWith(queued);
        }
        void SendReservoirDraft(NetworkConnection owner, PlayerProgress player)
        {
            team.PrunePlayerDraft(player);
            ReceiveReservoirDraft(owner,player.reservoirDraft ??= new List<long>(),player.draftRevision,
                team.tank.Where(f => f.processingOperator == player.key && team.processingQueue.Contains(f.id)).Select(f => f.id).ToArray());
        }

        bool ChoosePlayerFish(NetworkConnection owner,long id,CatchDestination route)
        {
            var player=TutorialPlayer(owner);
            var fish=team.tank.Find(f => f.id == id);
            if (player == null || fish == null || fish.IsSalvage || !CanRoute(fish,route) || fish.dispatchCommitted &&
                !(fish.processingOperator == player.key && team.processingQueue.Contains(id))) return false;
            var prior=player.reservoirDraft ?? new List<long>();
            bool removing=route==CatchDestination.Hold;
            if (prior.Contains(id) == !removing && !fish.dispatchCommitted) return false;
            var plan=new List<long>(prior);
            if (removing) plan.Remove(id);
            else if (!plan.Contains(id)) plan.Add(id);
            var restoreQueue=fish.dispatchCommitted ? team.DispatchRollback() : null;
            if (fish.dispatchCommitted) team.RemoveWaitingAssignment(fish);
            bool saved = player.SaveDraft(plan,SaveTransaction,restoreQueue);
            if (saved) SendReservoirDraft(owner,player);
            return saved;
        }

        bool DispatchPlayerDraft(CatchDestination route, NetworkConnection owner)
        {
            var player = TutorialPlayer(owner);
            if (player == null) return false;
            var batch = PersonalBatch(player,team);
            bool training = FirstAllocation(team);
            if (training && (!CanAllocateFirst(player) || !team.tutorialStockReady || route != CatchDestination.Process ||
                batch.Count != 1 || !trainingChoices.TryGetValue(owner.ClientId, out long chosen) || batch[0].id != chosen))
                return false;
            // Commit the receipt and fish together. A lost reply or restart cannot spend
            // this learner's allowance twice.
            if (training) player.tutorialSteps.Add("practice.process");
            bool committed = false;
            try { committed = player.SaveDraft(new List<long>(), () => CommitFishDispatch(route,batch,player.key)); }
            finally { if (training && !committed) player.tutorialSteps.Remove("practice.process"); }
            if (committed)
            {
                if (training)
                {
                    trainingChoices.Remove(owner.ClientId);
                    SendTutorialProfile(owner,player);
                    ShowFirstProcessing(owner);
                }
                SendReservoirDraft(owner,player);
            }
            return committed;
        }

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

        bool CommitFishDispatch(CatchDestination destination, List<CatchItem> batch,string operatorKey=null)
        {
            bool feeding = destination == CatchDestination.Feed;
            if (batch.Count == 0 || feeding && (!CanBeginFeeding || team.feedingRoute.active) ||
                batch.Exists(item => item.dispatchCommitted || !CanRoute(item,destination))) return false;
            var rollback = team.DispatchRollback();
            bool firstFeeding = feeding && team.r2Tutorial && !team.tutorialFed && team.SecondDiveFoodReady(progression);
            if (feeding && !team.TryStartFeeding(CountAvailableFood(), progression)) return false;
            foreach (var item in batch)
            {
                item.destination = destination; item.dispatchCommitted = true;
                item.processingOperator = feeding ? null : operatorKey;
                (feeding ? team.feedingFish : team.processingQueue).Add(item.id);
            }
            if (feeding) team.feedingRoute = new FishRouteState { active = true, feeding = true,
                sequence = team.feedingRoute.sequence + 1, total = batch.Count };
            else team.processingSequence++;
            team.InvalidateSelection();
            if (firstFeeding) team.tutorialFed = true;
            if (!SaveTransaction())
            {
                if (firstFeeding) team.tutorialFed = false;
                rollback();
                return false;
            }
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
                var processed = team.tank.Find(f => f.id == lane.fishId);
                var key = processed?.processingOperator;
                var recipient = key == null ? null : crewProfiles.Keys.FirstOrDefault(c => TutorialPlayer(c)?.key == key);
                var operatorProfile = team.Player(key) ?? TutorialPlayer(recipient);
                // Save the learning receipt and the payment together, even if the operator
                // disconnected after pressing the button or the payment has to be retried.
                bool ownerCatch = processed?.caughtBy == null || processed.caughtBy.Length == 0 || System.Array.IndexOf(processed.caughtBy,key) >= 0;
                bool first = operatorProfile != null && ownerCatch && !operatorProfile.tutorialSteps.Contains("practice.processed");
                if (first) operatorProfile.tutorialSteps.Add("practice.processed");
                bool paid = false;
                MaterialCost earned;
                try { paid = team.SettleProcessor(i, progression, SaveTransaction, out earned); }
                finally { if (!paid && first) operatorProfile.tutorialSteps.Remove("practice.processed"); }
                if (paid)
                {
                    needsCheckpoint = false;
                    catchOwners.Remove(lane.fishId);
                    if (recipient != null)
                    {
                        if (first) SendTutorialProfile(recipient,operatorProfile);
                        PersonalProcessingReceipt(recipient,earned,before,team.Treasury);
                    }
                    else if (key == null) SendProcessingReceipt(earned,before,team.Treasury);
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
            fish.destination = CatchDestination.Hold; fish.dispatchCommitted = false; fish.processingOperator = null;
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
            var player = TutorialPlayer(sender);
            bool training = FirstAllocation(team);
            if (training && !CanAllocateFirst(player))
            { Respond(sender, requestId, false, "onboarding"); return; }
            System.Predicate<CatchItem> allowed = training ? fish => CanTrainWith(fish,sender.ClientId) : null;
            if (!team.TryPlanForPlayer(player,species,previous,requested,expectedRevision,SaveTransaction,out string reason,allowed))
            { Respond(sender, requestId, false, reason); return; }
            if (training)
            {
                if (player.reservoirDraft.Count == 0) trainingChoices.Remove(sender.ClientId);
                else trainingChoices[sender.ClientId] = player.reservoirDraft[0];
            }
            SendReservoirDraft(sender,player);
            LearnTutorial(diver, "practice.reservoir");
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

        [TargetRpc]
        void PersonalProcessingReceipt(NetworkConnection target, MaterialCost total, MaterialCost before, MaterialCost after) =>
            ProcessingFinished?.Invoke(total,before,after,false);

        [FishNet.Object.ObserversRpc]
        void SendProcessingReceipt(MaterialCost total,MaterialCost before,MaterialCost after,bool fromSalvage=false)
        {
            ProcessingFinished?.Invoke(total,before,after,fromSalvage);
        }
    }
}
