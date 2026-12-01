using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Raid.Tests
{
    public sealed class AdaptiveFeedingTimerTests
    {
        [Test]
        public void StrongReliefRequiresTwoRealShortagesAndLocksTheDay()
        {
            var settings = Settings();
            var rng = new QueuedRandom(.5);
            var timer = new AdaptiveFeedingTimer();
            FeedingRecord[] history = { Shortage(), Shortage() };

            timer.BeginDay(settings, 1f, history, rng.Next);

            Assert.That(timer.branch, Is.EqualTo("StrongRelief"));
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(180f));
            Assert.That(timer.historyLocked, Is.True);
            Assert.That(rng.Calls, Is.EqualTo(1));
            Assert.That(timer.Observe(20f, 2f, settings, Successful(), rng.Next), Is.False);
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(180f));
            Assert.That(rng.Calls, Is.EqualTo(1), "A history-locked day must not observe or roll again.");
        }

        [Test]
        public void StrongReliefTakesPriorityWhenSoftStockConditionIsAlsoTrue()
        {
            FeedingRecord first = Shortage();
            FeedingRecord second = Shortage();
            first.reservoirRatio = second.reservoirRatio = .95f;
            var timer = new AdaptiveFeedingTimer();

            timer.BeginDay(Settings(), 1f, new[] { first, second }, new QueuedRandom(.5).Next);

            Assert.That(timer.branch, Is.EqualTo("StrongRelief"));
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(180f));
            Assert.That(timer.historyLocked, Is.True);
        }

        [Test]
        public void DeliberateUnderfeedingDoesNotCountAsRealShortage()
        {
            var settings = Settings();
            var timer = new AdaptiveFeedingTimer();
            var rng = new QueuedRandom(.5);
            FeedingRecord[] history = { Shortage(), DeliberateUnderfeeding() };

            timer.BeginDay(settings, 1f, history, rng.Next);

            Assert.That(timer.branch, Is.EqualTo("Standard"));
            Assert.That(timer.historyLocked, Is.False);
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(150f));
        }

        [Test]
        public void SoftReliefUsesInclusiveStockBoundaries()
        {
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(Settings(), 1f, new[] { Success(.9f), Success(1.2f) },
                new QueuedRandom(.5).Next);

            Assert.That(timer.branch, Is.EqualTo("SoftRelief"));
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(160f));
            Assert.That(timer.historyLocked, Is.True);
        }

        [Test]
        public void SoftReliefLockSurvivesJsonAndRejectsCurrentSurplus()
        {
            var settings = Settings();
            var rng = new QueuedRandom(.5);
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(settings, 1f, new[] { Success(.95f), Success(1.1f) }, rng.Next);
            string json = UnityEngine.JsonUtility.ToJson(timer);

            var restored = UnityEngine.JsonUtility.FromJson<AdaptiveFeedingTimer>(json);

            Assert.That(restored.historyLocked, Is.True);
            Assert.That(restored.Observe(30f, 1.5f, settings, Successful(), rng.Next), Is.False);
            Assert.That(restored.branch, Is.EqualTo("SoftRelief"));
            Assert.That(restored.hiddenFeedingTime, Is.EqualTo(160f));
            Assert.That(restored.surplusRoll, Is.EqualTo(-1f));
            Assert.That(rng.Calls, Is.EqualTo(1));
        }

        [Test]
        public void SoftReliefRejectsStockOutsideTheBand()
        {
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(Settings(), 1f, new[] { Success(.89f), Success(1.2f) },
                new QueuedRandom(.5).Next);

            Assert.That(timer.branch, Is.EqualTo("Standard"));
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(150f));
        }

        [Test]
        public void EmptyAndSingleHistoryNeverGrantRelief()
        {
            foreach (FeedingRecord[] history in new[] { Array.Empty<FeedingRecord>(), new[] { Shortage() } })
            {
                var timer = new AdaptiveFeedingTimer();
                timer.BeginDay(Settings(), 1f, history, new QueuedRandom(.5).Next);
                Assert.That(timer.branch, Is.EqualTo("Standard"));
                Assert.That(timer.historyLocked, Is.False);
                Assert.That(timer.hiddenFeedingTime, Is.EqualTo(150f));
            }
        }

        [Test]
        public void SurplusAtExactly150PercentHasPriorityOverAcceleration()
        {
            var settings = Settings();
            var rng = new QueuedRandom(.5, .25, .5);
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(settings, 1f, Successful(), rng.Next);

            Assert.That(timer.Observe(0f, 1.5f, settings, Successful(), rng.Next), Is.True);

            Assert.That(timer.branch, Is.EqualTo("SurplusEarly"));
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(105f));
            Assert.That(timer.surplusRoll, Is.EqualTo(.25f));
            Assert.That(timer.accelerationRoll, Is.EqualTo(-1f));
            Assert.That(rng.Calls, Is.EqualTo(3));
        }

        [Test]
        public void SurplusLateUsesTheLatePartitionOnce()
        {
            var settings = Settings();
            var rng = new QueuedRandom(.5, .5, .5);
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(settings, 1f, Successful(), rng.Next);

            Assert.That(timer.Observe(0f, 2f, settings, Successful(), rng.Next), Is.True);
            Assert.That(timer.branch, Is.EqualTo("SurplusLate"));
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(155f));
            Assert.That(timer.surplusRoll, Is.EqualTo(.5f));
            Assert.That(rng.Calls, Is.EqualTo(3));
        }

        [Test]
        public void SurplusAfterItsSampledDeadlineIsImmediatelyDueAndSurvivesOscillation()
        {
            var settings = Settings();
            var rng = new QueuedRandom(.5, .1, .5);
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(settings, 1f, Successful(), rng.Next);

            Assert.That(timer.Observe(120f, 1.5f, settings, Successful(), rng.Next), Is.True);
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(120f));
            Assert.That(timer.branch, Is.EqualTo("SurplusEarly"));

            Assert.That(timer.Observe(121f, 0f, settings, Successful(), rng.Next), Is.False);
            Assert.That(timer.Observe(122f, 3f, settings, Successful(), rng.Next), Is.False);
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(120f));
            Assert.That(rng.Calls, Is.EqualTo(3), "Threshold oscillation must not reroll a surplus decision.");
        }

        [Test]
        public void SurplusOneShotLatchSurvivesJsonRoundtrip()
        {
            var settings = Settings();
            var rng = new QueuedRandom(.5, .1, .5);
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(settings, 1f, Successful(), rng.Next);
            timer.Observe(0f, 1.5f, settings, Successful(), rng.Next);
            string json = UnityEngine.JsonUtility.ToJson(timer);

            var restored = UnityEngine.JsonUtility.FromJson<AdaptiveFeedingTimer>(json);

            Assert.That(restored.branch, Is.EqualTo("SurplusEarly"));
            Assert.That(restored.hiddenFeedingTime, Is.EqualTo(105f));
            Assert.That(restored.Observe(10f, 0f, settings, Successful(), rng.Next), Is.False);
            Assert.That(restored.Observe(20f, 2f, settings, Successful(), rng.Next), Is.False);
            Assert.That(restored.hiddenFeedingTime, Is.EqualTo(105f));
            Assert.That(restored.surplusRoll, Is.EqualTo(.1f));
            Assert.That(rng.Calls, Is.EqualTo(3), "The restored surplus latch must prevent another roll.");
        }

        [Test]
        public void AccelerationAttemptLatchSurvivesJsonRoundtrip()
        {
            var settings = Settings();
            var rng = new QueuedRandom(.5, .9);
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(settings, 1f, Successful(), rng.Next);
            timer.Observe(10f, 1f, settings, Successful(), rng.Next);
            string json = UnityEngine.JsonUtility.ToJson(timer);

            var restored = UnityEngine.JsonUtility.FromJson<AdaptiveFeedingTimer>(json);

            Assert.That(restored.branch, Is.EqualTo("Standard"));
            Assert.That(restored.hiddenFeedingTime, Is.EqualTo(150f));
            Assert.That(restored.Observe(20f, 1f, settings, Successful(), rng.Next), Is.False);
            Assert.That(restored.hiddenFeedingTime, Is.EqualTo(150f));
            Assert.That(restored.accelerationRoll, Is.EqualTo(.9f));
            Assert.That(rng.Calls, Is.EqualTo(2), "The restored acceleration attempt must not be retried.");
        }

        [Test]
        public void SurplusCanReplaceAnEarlierAccelerationDecision()
        {
            var settings = Settings();
            var rng = new QueuedRandom(.5, 0, .75, .5);
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(settings, 1f, Successful(), rng.Next);
            Assert.That(timer.Observe(10f, 1f, settings, Successful(), rng.Next), Is.True);
            Assert.That(timer.branch, Is.EqualTo("Accelerated"));

            Assert.That(timer.Observe(20f, 1.5f, settings, Successful(), rng.Next), Is.True);

            Assert.That(timer.branch, Is.EqualTo("SurplusLate"));
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(155f));
            Assert.That(timer.accelerationRoll, Is.Zero);
            Assert.That(timer.surplusRoll, Is.EqualTo(.75f));
            Assert.That(rng.Calls, Is.EqualTo(4));
        }

        [Test]
        public void ExactLowFoodBoundaryDoesNotRollAndFailureRollsOnlyOnce()
        {
            var settings = Settings();
            var rng = new QueuedRandom(.5, .9);
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(settings, 1f, Successful(), rng.Next);

            Assert.That(timer.Observe(10f, .5f, settings, Successful(), rng.Next), Is.False);
            Assert.That(rng.Calls, Is.EqualTo(1));
            Assert.That(timer.Observe(10f, .5001f, settings, Successful(), rng.Next), Is.False);
            Assert.That(timer.accelerationRoll, Is.EqualTo(.9f));
            Assert.That(timer.branch, Is.EqualTo("Standard"));
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(150f));
            Assert.That(timer.Observe(20f, 1f, settings, Successful(), rng.Next), Is.False);
            Assert.That(rng.Calls, Is.EqualTo(2), "A failed acceleration roll must not be retried.");
        }

        [Test]
        public void FailedAccelerationStillPermitsLaterSurplus()
        {
            var settings = Settings();
            var rng = new QueuedRandom(.5, .9, .1, .5);
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(settings, 1f, Successful(), rng.Next);
            timer.Observe(10f, 1f, settings, Successful(), rng.Next);

            Assert.That(timer.Observe(20f, 1.5f, settings, Successful(), rng.Next), Is.True);
            Assert.That(timer.branch, Is.EqualTo("SurplusEarly"));
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(105f));
            Assert.That(rng.Calls, Is.EqualTo(4));
        }

        [TestCase(50f, 100f, TestName = "AccelerationBeforeMinimumUsesMinimum")]
        [TestCase(120f, 125f, TestName = "AccelerationAfterMinimumUsesShortDelay")]
        public void AcceleratedDeadlineIsAbsoluteAndThenLatched(float elapsed, float expected)
        {
            var settings = Settings();
            var rng = new QueuedRandom(.5, 0);
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(settings, 1f, Successful(), rng.Next);

            Assert.That(timer.Observe(elapsed, .6f, settings, Successful(), rng.Next), Is.True);
            Assert.That(timer.branch, Is.EqualTo("Accelerated"));
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(expected));
            Assert.That(timer.Observe(300f, .6f, settings, Successful(), rng.Next), Is.False);
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(expected));
            Assert.That(rng.Calls, Is.EqualTo(2));
        }

        [TestCase(.099, true, TestName = "DefaultAccelerationProbabilityAdmits099")]
        [TestCase(.1, false, TestName = "DefaultAccelerationProbabilityRejects01")]
        public void DefaultAccelerationProbabilityUsesStrictTenPercentBoundary(double roll, bool succeeds)
        {
            var settings = new FeedingTimerSettings { minFeedingTime = 100f, maxFeedingTime = 200f };
            var rng = new QueuedRandom(.5, roll);
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(settings, 1f, Successful(), rng.Next);

            Assert.That(timer.Observe(50f, .6f, settings, Successful(), rng.Next), Is.EqualTo(succeeds));
            Assert.That(timer.branch, Is.EqualTo(succeeds ? "Accelerated" : "Standard"));
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(succeeds ? 100f : 150f));
            Assert.That(timer.accelerationRoll, Is.EqualTo((float)roll));
        }

        [Test]
        public void DefaultAccelerationAtExactMinimumUsesFivePercentDelay()
        {
            var settings = new FeedingTimerSettings { minFeedingTime = 100f, maxFeedingTime = 200f };
            var rng = new QueuedRandom(.5, .099);
            var timer = new AdaptiveFeedingTimer();
            timer.BeginDay(settings, 1f, Successful(), rng.Next);

            Assert.That(timer.Observe(100f, .6f, settings, Successful(), rng.Next), Is.True);

            Assert.That(timer.branch, Is.EqualTo("Accelerated"));
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(105f));
            Assert.That(timer.Observe(110f, .6f, settings, Successful(), rng.Next), Is.False);
            Assert.That(timer.hiddenFeedingTime, Is.EqualTo(105f));
            Assert.That(rng.Calls, Is.EqualTo(2));
        }

        [Test]
        public void AccelerationAndSurplusRespectAbsoluteBoundsInNarrowIntervals()
        {
            var settings = Settings();
            settings.minFeedingTime = settings.maxFeedingTime = 100f;
            var surplus = new AdaptiveFeedingTimer();
            surplus.BeginDay(settings, 1f, Successful(), new QueuedRandom(.5).Next);
            surplus.Observe(0f, 2f, settings, Successful(), new QueuedRandom(0, 1).Next);
            Assert.That(surplus.hiddenFeedingTime, Is.EqualTo(100f));

            settings = Settings();
            var accelerated = new AdaptiveFeedingTimer();
            accelerated.BeginDay(settings, 1f, Successful(), new QueuedRandom(.5).Next);
            accelerated.Observe(300f, .6f, settings, Successful(), new QueuedRandom(0).Next);
            Assert.That(accelerated.hiddenFeedingTime, Is.EqualTo(200f));
        }

        [Test]
        public void ReliefRangeIntersectsGlobalMinimumAndDurationMultiplierScalesBounds()
        {
            var narrow = Settings();
            narrow.minFeedingTime = 180f;
            narrow.maxFeedingTime = 200f;
            var relief = new AdaptiveFeedingTimer();
            relief.BeginDay(narrow, 1f, new[] { Shortage(), Shortage() }, new QueuedRandom(0).Next);
            Assert.That(relief.hiddenFeedingTime, Is.EqualTo(180f));

            var scaled = new AdaptiveFeedingTimer();
            scaled.BeginDay(Settings(), 1.5f, Successful(), new QueuedRandom(.5).Next);
            Assert.That(scaled.minFeedingTime, Is.EqualTo(150f));
            Assert.That(scaled.maxFeedingTime, Is.EqualTo(300f));
            Assert.That(scaled.hiddenFeedingTime, Is.EqualTo(225f));
        }

        [TestCase(0f, 0f, 0f, .01f, .01f, TestName = "ZeroBoundsAndMultiplierProducePositiveMinimum")]
        [TestCase(-5f, 1f, -2f, .01f, 1f, TestName = "NegativeMinimumAndMultiplierAreSanitized")]
        public void NonPositiveMinimumOrMultiplierCannotProduceZeroDay(
            float configuredMin, float configuredMax, float multiplier, float expectedMin, float expectedMax)
        {
            var settings = new FeedingTimerSettings
            {
                minFeedingTime = configuredMin,
                maxFeedingTime = configuredMax
            };
            var timer = new AdaptiveFeedingTimer();

            timer.BeginDay(settings, multiplier, Successful(), new QueuedRandom(.5).Next);

            Assert.That(timer.minFeedingTime, Is.EqualTo(expectedMin));
            Assert.That(timer.maxFeedingTime, Is.EqualTo(expectedMax));
            Assert.That(timer.hiddenFeedingTime, Is.GreaterThan(0f));
            Assert.That(timer.hiddenFeedingTime,
                Is.EqualTo((expectedMin + expectedMax) * .5f).Within(.00001f));
        }

        [Test]
        public void InvalidNumericInputsCannotProduceNaNDeadlines()
        {
            var settings = Settings();
            settings.minFeedingTime = float.NaN;
            settings.maxFeedingTime = float.PositiveInfinity;
            var timer = new AdaptiveFeedingTimer();

            timer.BeginDay(settings, float.NaN, Successful(), new QueuedRandom(double.NaN).Next);
            timer.Observe(float.NaN, float.NaN, settings, Successful(), new QueuedRandom().Next);

            Assert.That(float.IsNaN(timer.minFeedingTime), Is.False);
            Assert.That(float.IsNaN(timer.maxFeedingTime), Is.False);
            Assert.That(float.IsNaN(timer.hiddenFeedingTime), Is.False);
            Assert.That(timer.hiddenFeedingTime, Is.InRange(timer.minFeedingTime, timer.maxFeedingTime));
        }

        static FeedingTimerSettings Settings() => new FeedingTimerSettings
        {
            minFeedingTime = 100f,
            maxFeedingTime = 200f,
            strongReliefMin = .8f,
            softReliefMin = .6f,
            acceleratedChance = .5f
        };

        static FeedingRecord Success(float stock = 1f) => new FeedingRecord
        {
            saturation = 1f,
            couldFullyFeed = true,
            reservoirRatio = stock
        };

        static FeedingRecord[] Successful() => new[] { Success() };

        static FeedingRecord Shortage() => new FeedingRecord
        {
            saturation = .5f,
            couldFullyFeed = false,
            reservoirRatio = 0f
        };

        static FeedingRecord DeliberateUnderfeeding() => new FeedingRecord
        {
            saturation = .5f,
            couldFullyFeed = true,
            reservoirRatio = 0f
        };

        sealed class QueuedRandom
        {
            readonly Queue<double> values;
            public int Calls { get; private set; }

            public QueuedRandom(params double[] values) => this.values = new Queue<double>(values);

            public double Next()
            {
                Calls++;
                if (values.Count == 0) throw new InvalidOperationException("Unexpected random sample.");
                return values.Dequeue();
            }
        }
    }
}
