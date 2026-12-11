using System;
using UnityEngine;

namespace Raid
{
    [Serializable]
    public struct ManualFeedingCycle
    {
        public const int Duration = 420;

        public long cycleId, lastCompletedCycleId, revision;
        public int quotaTier, crewSizeAtStart, requiredFish, fedFish, processedFishThisCycle;
        public double remainingSeconds;
        public bool started, satisfied, krakenAngry, lastQuotaMissed, lastQuotaPartiallyFed;
        public bool firstQuotaUnlocked;
        public bool FeedingAvailable => started || firstQuotaUnlocked;

        internal static ManualFeedingCycle New => new()
        {
            cycleId = 1, crewSizeAtStart = 1, requiredFish = 1, remainingSeconds = Duration
        };

        public void SetCrew(int playingCrew, ProgressionTuning tuning)
        {
            // Once the first fish is credited, keep the advertised quota through crew changes and departure.
            if (!started && fedFish > 0) return;
            crewSizeAtStart = Mathf.Clamp(playingCrew, 1, 4);
            int quotaForFour = tuning.manualFeeding.QuotaForFour(quotaTier);
            requiredFish = (int)Math.Max(1L, ((long)quotaForFour * crewSizeAtStart + 3) / 4);
        }

        public bool CanClose => started && remainingSeconds <= 0 && lastCompletedCycleId < cycleId;

        public void Next(int available, int playingCrew, ProgressionTuning tuning)
        {
            if (!CanClose) throw new InvalidOperationException("The feeding cycle has not expired.");
            long opportunity = (long)fedFish + processedFishThisCycle + available;
            if (opportunity >= requiredFish && quotaTier < int.MaxValue) quotaTier++;
            lastQuotaMissed = !satisfied;
            lastQuotaPartiallyFed = fedFish > 0 && !satisfied;
            krakenAngry = !satisfied;
            lastCompletedCycleId = cycleId;
            cycleId = checked(cycleId + 1);
            revision = checked(revision + 1);
            SetCrew(playingCrew, tuning);
            fedFish = processedFishThisCycle = 0;
            satisfied = false;
            remainingSeconds = Duration;
        }

        public static bool IsEdible(CatchItem fish) => fish is { IsValid: true, IsSalvage: false, offering: > 0 };

        public int TryFeed(long expectedCycleId, int edibleCount)
        {
            if (!FeedingAvailable || CanClose || cycleId != expectedCycleId || edibleCount <= 0 || satisfied) return 0;
            int accepted = Math.Min(edibleCount, requiredFish - fedFish);
            revision = checked(revision + 1);
            fedFish += accepted;
            if (fedFish == requiredFish)
            {
                satisfied = true;
                krakenAngry = false;
            }
            return accepted;
        }

        internal void RecordProcessed(CatchItem fish)
        {
            if (started && IsEdible(fish) && processedFishThisCycle < int.MaxValue)
                processedFishThisCycle++;
        }

        internal void Validate()
        {
            if (cycleId < 1 || lastCompletedCycleId != cycleId - 1 || revision < lastCompletedCycleId ||
                quotaTier < 0 || quotaTier > lastCompletedCycleId || crewSizeAtStart is < 1 or > 4 ||
                requiredFish < 1 || fedFish < 0 || fedFish > requiredFish ||
                processedFishThisCycle < 0 || !double.IsFinite(remainingSeconds) ||
                remainingSeconds < 0 || remainingSeconds > Duration ||
                satisfied != (fedFish == requiredFish) || satisfied && krakenAngry ||
                !started && (cycleId != 1 || (!firstQuotaUnlocked && fedFish != 0) || processedFishThisCycle != 0 ||
                    krakenAngry || remainingSeconds != Duration))
                throw new InvalidOperationException("Invalid manual feeding cycle.");
        }
    }

    [Serializable]
    public sealed class ManualFeedingTuning
    {
        public int[] quotaForFour = { 4, 6, 12, 16, 20, 24 };
        [Min(0)] public int quotaStep = 4;
        [Min(1)] public int quotaCap = 40;
        [Range(0, 1)] public float angryWaterBlend = .65f;
        [Min(.01f)] public float moodFadeSeconds = 2.5f;
        [Range(0, 2)] public int extraPatrols = 2;
        [Min(.1f)] public float moodArrivalDelay = 2f;
        [Range(0, 1)] public float angryFishDensity = .85f;
        [Min(1)] public int minimumFishPerDiver = 2;
        [Min(0)] public float firstCatchProtectionSeconds = 50f;
        [Min(0)] public float firstCatchProtectionRadius = 24f;

        internal int QuotaForFour(int tier)
        {
            int count = quotaForFour?.Length ?? 0;
            long quota = count == 0 ? 4L + (long)tier * quotaStep :
                tier < count ? quotaForFour[tier] : quotaForFour[count - 1] + (long)(tier - count + 1) * quotaStep;
            return (int)Math.Max(1L, Math.Min(quota, quotaCap));
        }
    }
}
