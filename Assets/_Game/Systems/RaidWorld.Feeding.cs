using System;
using System.Collections.Generic;
using System.Text;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        System.Random feedingRandom;
        Func<double> feedingRoll;
        readonly HashSet<long> foodIds = new();
        long availableFood;
        float nextFeedingDebug;
        string feedingDebug = "";
        public string FeedingDebug => feedingDebug;
        public bool IsNight
        {
            get
            {
                var progress = NetworkObject && IsServerInitialized ? team : view;
                return progress?.gamePhase == GameCyclePhase.Night &&
                    (!progress.r2Tutorial || progress.firstFeedingClockStarted);
            }
        }

        internal bool PauseTutorialSeaSpawns => team is { r2Tutorial: true, firstFeedingClockStarted: true, tutorialSeaEvacuating: true };

        void RestoreTutorialFeeding()
        {
            if (!team.r2Tutorial || !team.tutorialFeedingClock) return;
            if (!team.firstFeedingClockStarted)
            {
                team.tutorialSeaEvacuating = team.tutorialFeedingReady = team.tutorialFeedingCrewAboard = false;
                if (team.gamePhase != GameCyclePhase.Day) team.BeginFeedingDay(progression, feedingRoll);
                return;
            }
            if (team.gamePhase == GameCyclePhase.Feeding)
            {
                if ((team.tutorialFed && team.feedingStarted) || (!team.feedingStarted && team.SecondDiveFoodReady(progression)))
                    team.tutorialSeaEvacuating = true;
                else if (!team.feedingStarted)
                {
                    // Older saves could start this phase using only the stock left from the first dive.
                    team.tutorialSeaEvacuating = team.tutorialFeedingReady = team.tutorialFeedingCrewAboard = false;
                    team.BeginFeedingDay(progression, feedingRoll);
                }
            }
            // Older saves put the first completed tutorial delivery into the ordinary night.
            if (team.tutorialFed && team.gamePhase == GameCyclePhase.Night && team.feedingHistory.Count == 1)
            {
                team.BeginOrdinaryFeedingDay(progression, feedingRoll);
                ApplyCycleToHabitat();
            }
        }

        bool TutorialCrewOnBoard()
        {
            var chamber = Nereid.NereidAirlock.Active;
            bool hasCrew = false;
            foreach (var connection in ServerManager.Clients.Values)
            {
                if (!connection.IsAuthenticated) continue;
                hasCrew = true;
                var diver = connection.FirstObject ? connection.FirstObject.GetComponent<DiverMotor>() : null;
                if (!diver || diver.gameObject.scene != gameObject.scene || !diver.IsInside ||
                    (chamber && chamber.Contains(diver.transform.position))) return false;
            }
            return hasCrew;
        }

        double FeedingRoll() => (feedingRandom ??= MarineSpawn.NewStream(271828)).NextDouble();

        long CountAvailableFood()
        {
            foodIds.Clear();
            long value = team.offeringPoints;
            void Add(CatchItem fish)
            {
                if (fish != null && !fish.IsSalvage && fish.id > 0 && foodIds.Add(fish.id))
                    value += team.FoodValue(fish, progression);
            }
            void AddActor(FishActor fish,long id)
            {
                if(fish && id>0 && foodIds.Add(id))value+=team.FoodValue(fish.offering);
            }
            foreach (var fish in team.tank) if (!team.InProcessor(fish.id)) Add(fish);
            foreach (var fish in team.cargo) Add(fish);
            foreach (var rig in team.rigs)
            {
                Add(rig.localStock);
                foreach (var fish in rig.contents) Add(fish);
                foreach (var fish in rig.brood) Add(fish);
            }
            foreach (var diver in DiverMotor.ServerDivers)
            {
                var tool = diver ? diver.GetComponent<HarpoonTool>() : null;
                if (!tool) continue;
                if (tool.HoldingHeavyCatch) AddActor(tool.CarriedFish,tool.HeldCargoId);
                for (int slot = TechSlot.FirstPocket; slot < tool.SlotCount; slot++)
                {
                    var species = tool.FishInSlot(slot);
                    long id = tool.CatchIdInSlot(slot);
                    AddActor(species,id);
                }
            }
            foreach (var item in dropped)
                if (item.kind == DroppedKind.Catch && !item.spoiled) AddActor(item.Fish,item.id);
            // Gosha can carry an already caught fish before it reaches a diver or the receiver.
            foreach (var fish in FishActor.ServerSchool)
                if (fish && fish.GoshaCarried) AddActor(fish,fish.CargoId);
            return value;
        }

        void TickAdaptiveFeeding(float dt)
        {
            if (!team.firstFeedingClockStarted || transitionRemaining > 0) return;
            availableFood = CountAvailableFood();
            var previous = team.gamePhase;
            bool inFlight = team.feedingRoute.active;
            bool tutorialCompleted = false;
            if (team.TickFeedingCycle(dt, availableFood, inFlight, progression, feedingRoll))
            {
                bool tutorialDelivery = team.tutorialSeaEvacuating && team.tutorialFed && team.feedingStarted;
                if (tutorialDelivery && team.offeringPoints < team.CurrentFoodRequirement(progression))
                {
                    team.tutorialFed = team.feedingStarted = false;
                    team.feedingStartRemaining = TeamProgress.TutorialFeedingSeconds;
                    Publish();
                    Save();
                    return;
                }
                var report = team.CompleteCycleFeeding(availableFood, progression);
                if (tutorialDelivery)
                {
                    team.BeginOrdinaryFeedingDay(progression, feedingRoll);
                    tutorialCompleted = true;
                }
                message.Value = "Feeding: " + report.outcome + " (" + TeamProgress.FoodText(report.paid) + "/" + TeamProgress.FoodText(report.required) + ")";
                if (report.Attack && threats != null)
                {
                    if (Nereid.NereidVessel.Active) threats.BeginDefense(report);
                    else
                    {
                        waveLossBudget = team.StockLossLimit(progression);
                        threats.StartWave(report.deficit * (1 - report.mitigation), Mathf.Max(1, team.highestDepth - 1));
                    }
                }
            }
            bool ready = team.TutorialFeedingPending && team.tutorialSeaEvacuating && team.SecondDiveFoodReady(progression);
            bool aboard = ready && TutorialCrewOnBoard();
            bool renewed = aboard && !team.feedingStarted && team.feedingStartRemaining <= 0;
            if (renewed) team.feedingStartRemaining = TeamProgress.TutorialFeedingSeconds;
            bool tutorialChanged = team.tutorialFeedingReady != ready || team.tutorialFeedingCrewAboard != aboard;
            team.tutorialFeedingReady = ready;
            team.tutorialFeedingCrewAboard = aboard;
            if (previous != team.gamePhase || tutorialChanged || renewed)
            {
                if (previous != team.gamePhase && team.gamePhase == GameCyclePhase.Feeding) message.Value = "Кракен голоден! Начните кормление за " + Mathf.CeilToInt(team.feedingStartRemaining) + " с.";
                if (tutorialCompleted || previous == GameCyclePhase.Night) message.Value = "Новый день. Рыба вернулась в открытое море.";
                if (previous != team.gamePhase) ApplyCycleToHabitat();
                Publish();
                Save();
            }
        }

        void ApplyCycleToHabitat()
        {
            foreach (var fish in FishActor.ServerSchool)
                if (fish) fish.SetNightSuppressed(IsNight);
        }

        bool CanBeginFeeding => team.gamePhase == GameCyclePhase.Feeding &&
            team.feedingStartRemaining > 0 && !team.feedingStarted &&
            (!team.TutorialFeedingPending || team.SecondDiveFoodReady(progression) && TutorialCrewOnBoard());

        [ServerRpc(RequireOwnership = false)]
        public void RequestSleep(NetworkConnection sender = null)
        {
            if (sender?.IsAuthenticated != true || sender.FirstObject == null || team == null || transitionRemaining > 0) return;
            var diver = sender.FirstObject.GetComponent<DiverMotor>();
            if (!diver || diver.IsHelpless || !diver.IsInside) return;
            bool pressedRestKey = ShipConsole.CanUseKind(diver, ShipConsoleKind.Sleep);
            if (!pressedRestKey && !ShipConsole.CanUseKind(diver, ShipConsoleKind.Depths)) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            ValidatedRestRequest?.Invoke(diver,team.gamePhase);
#endif
            if (pressedRestKey)
                ShowDispatchPress(ShipConsoleKind.Sleep,sender.ClientId);
            if (!team.TrySleep(progression, FeedingRoll)) return;
            ApplyCycleToHabitat();
            message.Value = "Новый день. Экипаж проснулся.";
            diver.ConfirmInteraction();
            Publish();
            Save();
        }

        // Debug state is requested only by the cheat panel and sent only to that connection.
        [ServerRpc(RequireOwnership = false)]
        public void RequestFeedingDebug(NetworkConnection sender = null)
        {
            if (sender?.IsAuthenticated != true || sender.FirstObject == null || team?.feedingTimer == null) return;
            ReplyFeedingDebug(sender, DescribeFeedingDebug());
        }

        [TargetRpc]
        void ReplyFeedingDebug(NetworkConnection target, string value) => feedingDebug = value;

        public void RefreshFeedingDebug()
        {
            if (!IsClientInitialized || Time.unscaledTime < nextFeedingDebug) return;
            nextFeedingDebug = Time.unscaledTime + .5f;
            RequestFeedingDebug();
        }

        string DescribeFeedingDebug()
        {
            var clock = team.feedingTimer;
            var text = new StringBuilder();
            text.AppendLine($"Фаза: {team.gamePhase} · день {team.dayElapsed:F1} с");
            float remaining=team.gamePhase==GameCyclePhase.Day?Mathf.Max(0,clock.hiddenFeedingTime-team.dayElapsed):0;
            text.AppendLine($"Скрытый срок: {clock.hiddenFeedingTime:F1} с · осталось {remaining:F1} с");
            text.AppendLine($"Ветка: {clock.branch}\n{clock.reason}");
            text.AppendLine($"Пища: {(double)availableFood / Math.Max(1, team.cycleRequiredFood):P1} · блокировка: {clock.historyLocked}");
            text.AppendLine($"Броски: ускорение ({progression.feeding.acceleratedChance:P0})={clock.accelerationRoll:F3}, избыток={clock.surplusRoll:F3} (−1: не было)");
            foreach (var entry in team.feedingHistory)
                text.AppendLine($"Нужно {entry.requiredFood / (float)TeamProgress.FoodScale:0.##}, было {entry.availableFood / (float)TeamProgress.FoodScale:0.##}, бак {entry.reservoirFood / (float)TeamProgress.FoodScale:0.##} ({entry.reservoirRatio:P0}), съел {entry.actualFed / (float)TeamProgress.FoodScale:0.##} ({entry.saturation:P0}), хватало: {entry.couldFullyFeed}");
            return text.ToString();
        }
    }
}
