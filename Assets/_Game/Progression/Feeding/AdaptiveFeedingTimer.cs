using System;

namespace Raid
{
    [Serializable]
    public class FeedingTimerSettings
    {
        public const float DefaultMinimum = 600f;
        public const float DefaultMaximum = 780f;
        public float minFeedingTime = DefaultMinimum;
        public float maxFeedingTime = DefaultMaximum;
        public float feedingStartSeconds = 45f;
        public float nightSeconds = 180f;
        // Move the history-based relief floors along with the day window.
        public const float DefaultStrongRelief = (DefaultMinimum + 96f) / DefaultMaximum;
        public const float DefaultSoftRelief = (DefaultMinimum + 12f) / DefaultMaximum;
        public float strongReliefMin = DefaultStrongRelief;
        public float softReliefMin = DefaultSoftRelief;
        public float softStockMin = .9f;
        public float softStockMax = 1.2f;
        public float surplusFoodRatio = 1.5f;
        public float surplusEarlyChance = .5f;
        public float surplusEarlyMax = 1.1f;
        public float lowFoodRatio = .5f;
        public float acceleratedChance = .1f;
        public float acceleratedDelay = .05f;
        public float nightThreatSpeed = 1.35f;
        public float nightEncounterRadius = 1.4f;
        public bool nightExtraEel;
    }

    [Serializable]
    public class FeedingRecord
    {
        public int requiredFood, actualFed;
        public long availableFood, reservoirFood;
        public float reservoirRatio, saturation;
        public bool couldFullyFeed;
    }

    [Serializable]
    public class AdaptiveFeedingTimer
    {
        public float minFeedingTime, maxFeedingTime, hiddenFeedingTime, elapsedDayTime;
        public bool historyLocked;
        public string branch, reason;
        public float accelerationRoll = -1f, surplusRoll = -1f;

        [UnityEngine.SerializeField] bool surplusChosen;
        [UnityEngine.SerializeField] bool accelerationAttempted;

        public void BeginDay(FeedingTimerSettings settings, float durationMultiplier,
            System.Collections.Generic.IReadOnlyList<FeedingRecord> history, Func<double> random, float extraSeconds = 0)
        {
            settings = settings ?? new FeedingTimerSettings();
            float multiplier = float.IsNaN(durationMultiplier) || float.IsInfinity(durationMultiplier) ||
                               durationMultiplier <= 0f ? 1f : durationMultiplier;
            minFeedingTime = Add(ScaledMinimum(settings, multiplier), extraSeconds);
            maxFeedingTime = Math.Max(.01f, Add(Multiply(NonNegativeFinite(settings.maxFeedingTime, FeedingTimerSettings.DefaultMaximum), multiplier), extraSeconds));
            if (maxFeedingTime < minFeedingTime) maxFeedingTime = minFeedingTime;

            elapsedDayTime = 0f;
            hiddenFeedingTime = minFeedingTime;
            historyLocked = false;
            accelerationRoll = -1f;
            surplusRoll = -1f;
            surplusChosen = false;
            accelerationAttempted = false;

            float rangeMin = minFeedingTime;
            float rangeMax = maxFeedingTime;
            if (HasStrongRelief(history))
            {
                branch = "StrongRelief";
                reason = "Two latest feedings were constrained by real food shortages.";
                historyLocked = true;
                rangeMin = Math.Max(minFeedingTime,
                    Multiply(maxFeedingTime, UnitInterval(settings.strongReliefMin, FeedingTimerSettings.DefaultStrongRelief)));
            }
            else if (HasSoftRelief(history, settings))
            {
                branch = "SoftRelief";
                reason = "Two latest reservoir ratios stayed inside the soft-relief stock band.";
                historyLocked = true;
                rangeMin = Math.Max(minFeedingTime,
                    Multiply(maxFeedingTime, UnitInterval(settings.softReliefMin, FeedingTimerSettings.DefaultSoftRelief)));
            }
            else
            {
                branch = "Standard";
                reason = "No two-day feeding relief applies.";
            }

            hiddenFeedingTime = ClampDeadline(Lerp(rangeMin, rangeMax, Sample(random)));
        }

        internal bool ExtendSavedDay(FeedingTimerSettings settings, float multiplier, float extraSeconds = 0)
        {
            float minimum = Add(ScaledMinimum(settings, multiplier), extraSeconds);
            if (minimum <= minFeedingTime) return false;
            float extension = minimum - minFeedingTime;
            minFeedingTime = minimum;
            maxFeedingTime = Add(maxFeedingTime, extension);
            hiddenFeedingTime = ClampDeadline(Add(hiddenFeedingTime, extension));
            return true;
        }

        static float ScaledMinimum(FeedingTimerSettings settings, float multiplier)
        {
            float minimum = Math.Max(.01f, NonNegativeFinite(settings?.minFeedingTime ?? FeedingTimerSettings.DefaultMinimum,
                FeedingTimerSettings.DefaultMinimum));
            return Math.Max(.01f, Multiply(minimum, multiplier));
        }

        public bool Observe(float elapsed, float availableFoodRatio,
            FeedingTimerSettings settings, System.Collections.Generic.IReadOnlyList<FeedingRecord> history,
            Func<double> random)
        {
            elapsedDayTime = NonNegativeFinite(elapsed, 0f);
            if (historyLocked) return false;

            settings = settings ?? new FeedingTimerSettings();
            float ratio = NonNegativeFinite(availableFoodRatio, 0f);
            float previousDeadline = hiddenFeedingTime;
            string previousBranch = branch;

            if (!surplusChosen && ratio >= NonNegativeFinite(settings.surplusFoodRatio, 1.5f) && LastSucceeded(history))
            {
                surplusRoll = Sample(random);
                bool early = surplusRoll < UnitInterval(settings.surplusEarlyChance, .5f);
                float partition = ClampDeadline(Multiply(minFeedingTime,
                    NonNegativeFinite(settings.surplusEarlyMax, 1.1f)));
                float sampled = early
                    ? Lerp(minFeedingTime, partition, Sample(random))
                    : Lerp(partition, maxFeedingTime, Sample(random));
                hiddenFeedingTime = ClampDeadline(Math.Max(elapsedDayTime, sampled));
                branch = early ? "SurplusEarly" : "SurplusLate";
                reason = early
                    ? "A successful feeding and surplus stock selected an early deadline."
                    : "A successful feeding and surplus stock selected a late deadline.";
                surplusChosen = true;
            }
            else if (!surplusChosen && !accelerationAttempted &&
                     ratio > NonNegativeFinite(settings.lowFoodRatio, .5f))
            {
                accelerationAttempted = true;
                accelerationRoll = Sample(random);
                if (accelerationRoll < UnitInterval(settings.acceleratedChance, .1f))
                {
                    float delay = Multiply(minFeedingTime, NonNegativeFinite(settings.acceleratedDelay, .05f));
                    float accelerated = elapsedDayTime < minFeedingTime
                        ? minFeedingTime
                        : Add(elapsedDayTime, delay);
                    hiddenFeedingTime = ClampDeadline(accelerated);
                    branch = "Accelerated";
                    reason = "Available food exceeded the low-food threshold and acceleration succeeded.";
                }
            }

            return hiddenFeedingTime != previousDeadline || branch != previousBranch;
        }

        static bool HasStrongRelief(System.Collections.Generic.IReadOnlyList<FeedingRecord> history)
        {
            if (history == null || history.Count < 2) return false;
            FeedingRecord latest = history[history.Count - 1];
            FeedingRecord previous = history[history.Count - 2];
            return IsShortage(latest) && IsShortage(previous);
        }

        static bool IsShortage(FeedingRecord record) =>
            record != null && record.saturation < 1f && !record.couldFullyFeed;

        static bool HasSoftRelief(System.Collections.Generic.IReadOnlyList<FeedingRecord> history,
            FeedingTimerSettings settings)
        {
            if (history == null || history.Count < 2) return false;
            float first = NonNegativeFinite(settings.softStockMin, .9f);
            float second = NonNegativeFinite(settings.softStockMax, 1.2f);
            float stockMin = Math.Min(first, second);
            float stockMax = Math.Max(first, second);
            return InStockBand(history[history.Count - 1], stockMin, stockMax) &&
                   InStockBand(history[history.Count - 2], stockMin, stockMax);
        }

        static bool InStockBand(FeedingRecord record, float stockMin, float stockMax) =>
            record != null && record.reservoirRatio >= stockMin && record.reservoirRatio <= stockMax;

        static bool LastSucceeded(System.Collections.Generic.IReadOnlyList<FeedingRecord> history) =>
            history != null && history.Count > 0 && history[history.Count - 1] != null &&
            history[history.Count - 1].saturation >= 1f;

        static float Sample(Func<double> random)
        {
            if (random == null) return .5f;
            double value = random();
            if (double.IsNaN(value) || double.IsInfinity(value)) return .5f;
            return (float)Math.Max(0d, Math.Min(1d, value));
        }

        static float Lerp(float min, float max, float roll) =>
            (float)((double)min + ((double)max - min) * roll);

        float ClampDeadline(float value)
        {
            if (float.IsNaN(value)) return minFeedingTime;
            if (value <= minFeedingTime) return minFeedingTime;
            if (value >= maxFeedingTime) return maxFeedingTime;
            return value;
        }

        static float UnitInterval(float value, float fallback) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(0f, Math.Min(1f, value));

        static float NonNegativeFinite(float value, float fallback) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(0f, value);

        static float Multiply(float left, float right)
        {
            double value = (double)left * right;
            return value >= float.MaxValue ? float.MaxValue : (float)value;
        }

        static float Add(float left, float right)
        {
            double value = (double)left + right;
            return value >= float.MaxValue ? float.MaxValue : (float)value;
        }
    }
}
