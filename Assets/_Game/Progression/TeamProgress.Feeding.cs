using System;
using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    public enum GameCyclePhase : byte { Day, Feeding, Night }

    public sealed partial class TeamProgress
    {
        public int gameCycleVersion;
        public GameCyclePhase gamePhase;
        public AdaptiveFeedingTimer feedingTimer;
        public List<FeedingRecord> feedingHistory = new();
        public float dayMinTime, dayMaxTime, dayElapsed, feedingStartRemaining, nightRemaining;
        public bool feedingStarted;
        public bool tutorialFeedingClock, tutorialFeedingReady, tutorialFeedingCrewAboard, tutorialSeaEvacuating;
        public bool tutorialFirstAttemptResolved, tutorialExtendedWindow;
        public const float TutorialFeedingSeconds = 180f;
        public bool TutorialFeedingPending => tutorialFeedingClock && r2Tutorial && !tutorialFirstAttemptResolved;
        public bool TutorialFeedingOpen => TutorialFeedingPending && gamePhase == GameCyclePhase.Feeding &&
            !feedingStarted && feedingStartRemaining > 0;

        public void ConfigureTutorialFeedingClock(Func<double> random)
        {
            if (!r2Tutorial || tutorialFirstAttemptResolved || tutorialFed || tutorialFeedingClock) return;
            tutorialFeedingClock = true;
            if (gamePhase == GameCyclePhase.Day) SetTutorialDayRange(random);
        }

        void SetTutorialDayRange(Func<double> random)
        {
            const float minimum = 120f, maximum = 600f;
            feedingTimer.BeginDay(new FeedingTimerSettings { minFeedingTime = minimum, maxFeedingTime = maximum },
                1, null, random);
            dayMinTime = minimum;
            dayMaxTime = maximum;
            dayElapsed = Mathf.Min(dayElapsed, dayMaxTime);
            feedingTimer.elapsedDayTime = dayElapsed;
            hungerRemaining = Mathf.Max(0, feedingTimer.hiddenFeedingTime - dayElapsed);
        }
        public int cycleRequiredFood;
        // Public summaries omit the hidden timer and the detailed host feeding history.
        public int lastFeedingPercent = -1;
        public long cycleFoodPeak, cycleDivertedFood, availableFoodBeforeFeeding, reservoirFoodBeforeFeeding;

        public bool FishInOpenWater => gamePhase != GameCyclePhase.Night;
        public int CurrentFoodRequirement(ProgressionTuning tuning) =>
            gameCycleVersion > 0 ? cycleRequiredFood : RequiredFood(tuning);
        public float EarliestFeedingRemaining => Mathf.Max(0, dayMinTime - dayElapsed);
        public float LatestFeedingRemaining => Mathf.Max(0, dayMaxTime - dayElapsed);

        public void EnsureFeedingCycle(ProgressionTuning tuning, Func<double> random)
        {
            if (gameCycleVersion > 0) { UpgradeFeedingGoal(tuning); return; }
            feedingHistory ??= new();
            BeginFeedingDay(tuning, random);
        }

        public void BeginFeedingDay(ProgressionTuning tuning, Func<double> random)
        {
            gameCycleVersion = 2;
            gamePhase = GameCyclePhase.Day;
            feedingStarted = false;
            feedingStartRemaining = nightRemaining = dayElapsed = 0;
            cycleFoodPeak = cycleDivertedFood = availableFoodBeforeFeeding = reservoirFoodBeforeFeeding = 0;
            cycleRequiredFood = RequiredFood(tuning);
            feedingTimer ??= new();
            if (TutorialFeedingPending)
            {
                SetTutorialDayRange(random);
                return;
            }
            feedingTimer.BeginDay(tuning.feeding, 1, feedingHistory, random, TeamValue(SkillLine.Satiety));
            dayMinTime = feedingTimer.minFeedingTime;
            dayMaxTime = feedingTimer.maxFeedingTime;
            hungerRemaining = feedingTimer.hiddenFeedingTime;
        }

        void UpgradeFeedingGoal(ProgressionTuning tuning)
        {
            if (gameCycleVersion != 1 || tuning == null) return;
            if (gamePhase != GameCyclePhase.Night) cycleRequiredFood = RequiredFood(tuning);
            else cycleRequiredFood = Math.Max(1, cycleRequiredFood / FoodScale) * FoodScale;
            gameCycleVersion = 2;
        }

        internal void ApplyFeedingMinimumOnLoad(ProgressionTuning tuning)
        {
            UpgradeFeedingGoal(tuning);
            if (gameCycleVersion == 0 || gamePhase != GameCyclePhase.Day || tuning == null) return;
            if (TutorialFeedingPending) return;
            if (!feedingTimer.ExtendSavedDay(tuning.feeding, 1, TeamValue(SkillLine.Satiety))) return;
            dayMinTime = feedingTimer.minFeedingTime;
            dayMaxTime = feedingTimer.maxFeedingTime;
            hungerRemaining = Mathf.Max(0, feedingTimer.hiddenFeedingTime - dayElapsed);
        }

        public long ReservoirFood(ProgressionTuning tuning)
        {
            long food = 0;
            foreach (var item in tank) if (!InProcessor(item.id) && !InFeedPipe(item.id)) food += FoodValue(item, tuning);
            return food;
        }

        public void ObserveFoodOpportunity(long availableFood)
        {
            if (gameCycleVersion == 0 || gamePhase == GameCyclePhase.Night) return;
            cycleFoodPeak = Math.Max(cycleFoodPeak, Math.Max(0, availableFood) + cycleDivertedFood);
        }

        public void RecordFoodDiversion(int food)
        {
            if (gameCycleVersion > 0 && gamePhase != GameCyclePhase.Night)
                cycleDivertedFood += Math.Max(0, food);
        }

        // True means this feeding must be evaluated once, after the pipe has drained.
        public bool TickFeedingCycle(float dt, long availableFood, bool feedingInFlight,
            ProgressionTuning tuning, Func<double> random)
        {
            if (!float.IsFinite(dt) || dt < 0) throw new ArgumentOutOfRangeException(nameof(dt));
            EnsureFeedingCycle(tuning, random);
            ObserveFoodOpportunity(availableFood);
            switch (gamePhase)
            {
                case GameCyclePhase.Day:
                    dayElapsed = Mathf.Min(dayMaxTime, dayElapsed + dt);
                    if (TutorialFeedingPending)
                    {
                        hungerRemaining = Mathf.Max(0, feedingTimer.hiddenFeedingTime - dayElapsed);
                        feedingTimer.elapsedDayTime = dayElapsed;
                        bool ready = SecondDiveFoodReady(tuning);
                        if (dayElapsed < dayMaxTime && (dayElapsed < dayMinTime || !ready)) return false;
                        gamePhase = GameCyclePhase.Feeding;
                        tutorialSeaEvacuating = tutorialExtendedWindow = ready;
                        hungerRemaining = 0;
                        feedingStartRemaining = ready ? TutorialFeedingSeconds : Mathf.Max(.01f, tuning.feeding.feedingStartSeconds);
                        return false;
                    }
                    feedingTimer.Observe(dayElapsed, (float)((double)availableFood / Math.Max(1, cycleRequiredFood)),
                        tuning.feeding, feedingHistory, random);
                    hungerRemaining = Mathf.Max(0, feedingTimer.hiddenFeedingTime - dayElapsed);
                    if (dayElapsed < feedingTimer.hiddenFeedingTime) return false;
                    gamePhase = GameCyclePhase.Feeding;
                    feedingStartRemaining = Mathf.Max(.01f, tuning.feeding.feedingStartSeconds);
                    return false;
                case GameCyclePhase.Feeding:
                    if (feedingStarted) return !feedingInFlight;
                    feedingStartRemaining = Mathf.Max(0, feedingStartRemaining - dt);
                    return feedingStartRemaining <= 0;
                case GameCyclePhase.Night:
                    nightRemaining = Mathf.Max(0, nightRemaining - dt);
                    if (nightRemaining <= 0) BeginFeedingDay(tuning, random);
                    return false;
                default: throw new InvalidOperationException("Invalid game cycle phase.");
            }
        }

        public bool TryStartFeeding(long availableFood, ProgressionTuning tuning)
        {
            if (gamePhase != GameCyclePhase.Feeding || feedingStarted || feedingStartRemaining <= 0) return false;
            ObserveFoodOpportunity(availableFood);
            availableFoodBeforeFeeding = Math.Max(0, availableFood);
            reservoirFoodBeforeFeeding = ReservoirFood(tuning);
            feedingStarted = true;
            return true;
        }

        public HungerReport CompleteCycleFeeding(long availableFood, ProgressionTuning tuning)
        {
            if (gamePhase != GameCyclePhase.Feeding) throw new InvalidOperationException("No feeding to finish.");
            ObserveFoodOpportunity(availableFood);
            if (!feedingStarted)
            {
                availableFoodBeforeFeeding = Math.Max(0, availableFood);
                reservoirFoodBeforeFeeding = ReservoirFood(tuning);
            }
            int required = cycleRequiredFood;
            int retainedOffering = offeringPoints;
            if(!feedingStarted)offeringPoints=0;
            var report = EvaluateHunger(tuning, false);
            if(!feedingStarted)offeringPoints=retainedOffering;
            feedingHistory.Add(new FeedingRecord
            {
                requiredFood = required, actualFed = report.paid,
                availableFood = availableFoodBeforeFeeding, reservoirFood = reservoirFoodBeforeFeeding,
                reservoirRatio = (float)((double)reservoirFoodBeforeFeeding / required),
                saturation = Mathf.Clamp01((float)report.paid / required),
                couldFullyFeed = cycleFoodPeak >= required
            });
            while (feedingHistory.Count > 2) feedingHistory.RemoveAt(0);
            gamePhase = GameCyclePhase.Night;
            hungerRemaining = dayElapsed = feedingStartRemaining = 0;
            nightRemaining = Mathf.Max(.01f, tuning.feeding.nightSeconds);
            return report;
        }

        public void ResolveTutorialFeedingAttempt()
        {
            tutorialFirstAttemptResolved = true;
            tutorialSeaEvacuating = tutorialFeedingClock = tutorialFeedingReady = tutorialFeedingCrewAboard = tutorialExtendedWindow = false;
        }

        public bool TrySleep(ProgressionTuning tuning, Func<double> random)
        {
            if (gamePhase != GameCyclePhase.Night) return false;
            BeginFeedingDay(tuning, random);
            return true;
        }

        void ValidateFeedingCycle()
        {
            if (gameCycleVersion == 0) return;
            if ((gameCycleVersion < 1 || gameCycleVersion > 2) || !Enum.IsDefined(typeof(GameCyclePhase), gamePhase) || feedingTimer == null ||
                feedingHistory == null || feedingHistory.Count > 2 || cycleRequiredFood <= 0 ||
                !float.IsFinite(dayMinTime) || dayMinTime <= 0 || !float.IsFinite(dayMaxTime) || dayMaxTime < dayMinTime ||
                !float.IsFinite(dayElapsed) || dayElapsed < 0 || dayElapsed > dayMaxTime ||
                !float.IsFinite(feedingTimer.hiddenFeedingTime) || feedingTimer.hiddenFeedingTime < dayMinTime || feedingTimer.hiddenFeedingTime > dayMaxTime ||
                !float.IsFinite(feedingStartRemaining) || feedingStartRemaining < 0 || !float.IsFinite(nightRemaining) || nightRemaining < 0 ||
                cycleFoodPeak < 0 || cycleDivertedFood < 0 || availableFoodBeforeFeeding < 0 || reservoirFoodBeforeFeeding < 0)
                throw new InvalidOperationException("Invalid feeding cycle.");
            foreach (var entry in feedingHistory)
                if (entry == null || entry.requiredFood <= 0 || entry.actualFed < 0 || entry.availableFood < 0 || entry.reservoirFood < 0 ||
                    !float.IsFinite(entry.reservoirRatio) || entry.reservoirRatio < 0 || !float.IsFinite(entry.saturation) || entry.saturation < 0 || entry.saturation > 1)
                    throw new InvalidOperationException("Invalid feeding history.");
        }
    }
}
