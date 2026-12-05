using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Raid.Tests
{
    public sealed class ProcessorDispatchTests
    {
        TeamProgress team;
        string path;

        [SetUp]
        public void SetUp()
        {
            path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            team = new TeamProgress();
            for (int id = 1; id <= 10; id++)
            {
                var fish = new CatchItem(id, 1, 1, 1, 1, 1, 1, 1, "Needlefish");
                Assert.IsTrue(team.Deposit(fish));
                fish = team.tank.Last();
                fish.destination = CatchDestination.Process;
                fish.dispatchCommitted = true;
                team.processingQueue.Add(id);
            }
        }

        [TearDown]
        public void TearDown()
        {
            foreach (string file in new[] {path, path + ".bak"}) if (File.Exists(file)) File.Delete(file);
        }

        void Rank(SkillLine line, int rank)
        {
            for (int i = 1; i <= rank; i++) team.teamSkills.Add(SkillTreeDefinition.Id(line, i));
        }

        void Fill(int lanes)
        {
            for (int i = 0; i < lanes; i++)
            {
                team.launchCooldown = 0;
                Assert.IsTrue(team.LaunchProcessor(i, null));
                Assert.AreEqual(i + 1, team.processorLanes[i].fishId);
            }
        }

        [TestCase(0,0,9,60)]
        [TestCase(3,0,9,15)]
        [TestCase(3,3,6,15)]
        [TestCase(1,1,8,45)]
        [TestCase(2,2,7,30)]
        public void OnlyLaunchedFishAreProtected(int speed, int repair, int exposed, int duration)
        {
            Rank(SkillLine.ProcessingSpeed, speed); Rank(SkillLine.ProcessorRepair, repair);
            Fill(repair + 1);
            Assert.AreEqual(duration, team.ProcessingSeconds);
            Assert.AreEqual(exposed, team.ReservoirCount);
            Assert.AreEqual(exposed, team.processingQueue.Count);
            Assert.False(team.Feed(1));
            Assert.False(team.Process(1));
            Assert.False(team.LaunchProcessor(repair + 1, null));
            Assert.AreEqual(0, team.biomass);
            Assert.True(team.AdvanceProcessor(0, FishFlow.DeliverySeconds, duration));
            Assert.AreEqual(ProcessorStage.Processing, team.processorLanes[0].stage);
            Assert.False(team.AdvanceProcessor(0, duration - 1, duration));
            Assert.False(team.SettleProcessor(0, null, () => true, out _));
            team.AdvanceProcessor(0, 1.001f, duration);
            Assert.True(team.SettleProcessor(0, null, () => true, out var earned));
            Assert.AreEqual(new MaterialCost(1,1,1,1), earned);
            Assert.False(team.SettleProcessor(0, null, () => true, out _));
            team.Validate();
        }

        [Test]
        public void PartialRanksAndFourDifferentTimersSurviveSaveAndSpeedPurchase()
        {
            Rank(SkillLine.ProcessorRepair, 3);
            Fill(4);
            for (int i = 0; i < 4; i++)
            {
                team.AdvanceProcessor(i, 8, 60);
                team.AdvanceProcessor(i, 5 + i * 10, 60);
            }
            var expected = team.processorLanes.ToArray();
            Rank(SkillLine.ProcessingSpeed, 1);
            TeamSave.Save(path, team);
            team = TeamSave.Load(path);
            CollectionAssert.AreEqual(expected, team.processorLanes);
            CollectionAssert.AreEqual(new long[]{5,6,7,8,9,10}, team.processingQueue);
            for (int i = 0; i < 4; i++)
            {
                float remaining = (1 - expected[i].progress) * 45;
                Assert.False(team.AdvanceProcessor(i, remaining - 1, team.ProcessingSeconds));
                Assert.True(team.AdvanceProcessor(i, 1.001f, team.ProcessingSeconds));
            }
        }

        [Test]
        public void FullTreasuryAndFailedWriteKeepTheOnlyCopyOnItsLane()
        {
            Fill(1); team.AdvanceProcessor(0, 8, 60); team.AdvanceProcessor(0, 60, 60);
            team.scrap = int.MaxValue;
            Assert.False(team.SettleProcessor(0,null,()=>true,out _));
            team.scrap = 0;
            int revision = team.teamRevision;
            Assert.False(team.SettleProcessor(0,null,()=>false,out _));
            Assert.Throws<IOException>(() => team.SettleProcessor(0,null,()=>throw new IOException(),out _));
            Assert.AreEqual(revision, team.teamRevision);
            Assert.AreEqual(1, team.tank.Count(f => f.id == 1));
            Assert.AreEqual(ProcessorStage.Ready, team.processorLanes[0].stage);
            Assert.AreEqual(9, team.ReservoirCount);
            TeamSave.Save(path,team);
            team = TeamSave.Load(path);
            Assert.True(team.SettleProcessor(0,null,()=>true,out _));
            Assert.AreEqual(1, team.scrap);
        }

        [Test]
        public void TheftAndSelectionReleaseOnlyWaitingIdsAndRollbackPreservesOrder()
        {
            Fill(1);
            var expected = team.processingQueue.ToArray();
            var undo = team.DispatchRollback();
            var target = team.tank.Single(f => f.id == 4);
            team.RemoveWaitingAssignment(target);
            team.tank.Remove(target);
            Assert.False(team.processingQueue.Contains(4));
            team.Validate();
            undo();
            CollectionAssert.AreEqual(expected, team.processingQueue);
            Assert.False(team.TrySetFishQuantity("Needlefish", 0, 1, f=>!team.InProcessor(f.id), ()=>false, out _));
            CollectionAssert.AreEqual(expected, team.processingQueue);
            Assert.True(team.TrySetFishQuantity("Needlefish", 0, 1, f=>!team.InProcessor(f.id), ()=>true, out _));
            Assert.AreEqual(CatchDestination.Selected, team.tank.Single(f=>f.id==2).destination);
            Assert.AreEqual(8, team.processingQueue.Count);
            team.Validate();
        }

        [Test]
        public void RecreatingTheSameSelectionInvalidatesThePreviousQuote()
        {
            var fish = new CatchItem(100, 1, 0, 1, 1, 1) { destination = CatchDestination.Selected };
            var previous = FishRouteQuote.ComputeSelection(new[]{fish}, CatchDestination.Process, 1);
            Assert.AreNotEqual(previous, FishRouteQuote.ComputeSelection(new[]{fish}, CatchDestination.Process, 3));
        }

        // Fixed server steps for a stock of ten identical fish. Sample the physically
        // exposed reservoir at five possible attack times, separately from funds/fed food.
        [TestCase(0, 0, 0)] [TestCase(0, 0, 4)]
        [TestCase(1, 1, 0)] [TestCase(1, 1, 4)]
        [TestCase(3, 3, 0)] [TestCase(3, 3, 4)]
        public void MeasureTenCatchAllocation(int speed, int repair, int feedCount)
        {
            Rank(SkillLine.ProcessingSpeed, speed); Rank(SkillLine.ProcessorRepair, repair);
            var tuning = UnityEngine.ScriptableObject.CreateInstance<ProgressionTuning>();
            try
            {
                team.EnsureFeedingCycle(tuning, () => .5);
                team.TickFeedingCycle(team.dayMaxTime, team.ReservoirFood(tuning), false, tuning, () => .5);
                if (feedCount > 0) Assert.True(team.TryStartFeeding(team.ReservoirFood(tuning), tuning));
                for (int i = 0; i < feedCount; i++)
                {
                    var food = team.tank[9-i];
                    team.RemoveWaitingAssignment(food);
                    food.destination = CatchDestination.Feed;
                    food.dispatchCommitted = true;
                    team.feedingFish.Add(food.id);
                }
                team.feedingRoute = new FishRouteState { active = feedCount > 0, feeding = true, total = feedCount };
                int[] seconds = { 1, 15, 30, 60, 120 };
                var exposed = new int[seconds.Length];
                int clearedAt = 0;
                for (int tick = 1; tick <= 40000; tick++)
                {
                    const float dt = .02f;
                    team.launchCooldown = Math.Max(0, team.launchCooldown-dt);
                    for (int lane = 0; lane < team.WorkingProcessorLanes; lane++)
                    {
                        team.AdvanceProcessor(lane, dt, team.ProcessingSeconds);
                        if (team.processorLanes[lane].stage == ProcessorStage.Ready)
                            Assert.True(team.SettleProcessor(lane, tuning, () => true, out _));
                        team.LaunchProcessor(lane, tuning);
                    }
                    if (team.feedingRoute.active)
                    {
                        team.feedingRoute.elapsed = tick * dt;
                        int index = team.feedingRoute.completed;
                        if (team.feedingRoute.elapsed >= FishFlow.DeliverySeconds + FishFlow.LaunchAt(index))
                        {
                            Assert.True(team.Feed(team.feedingFish[index], tuning));
                            team.feedingFish[index] = 0;
                            if (++team.feedingRoute.completed == feedCount)
                            { team.feedingRoute.active = false; team.feedingFish.Clear(); }
                        }
                    }
                    if (clearedAt == 0 && team.tank.Count == 0) clearedAt = tick;
                    if (tick % 50 == 0)
                    {
                        int sample = Array.IndexOf(seconds, tick / 50);
                        if (sample >= 0) exposed[sample] = team.ReservoirCount;
                    }
                    if (clearedAt > 0 && tick >= 6000) break;
                }
                Assert.Greater(clearedAt, 0);
                Assert.AreEqual(10-feedCount, team.biomass);
                var outcome = team.EvaluateHunger(tuning, false).outcome;
                Assert.AreEqual(feedCount == 0 ? FeedingOutcome.None : FeedingOutcome.Enough, outcome);
                TestContext.WriteLine($"speed={speed} repair={repair} fed={feedCount} clearedSeconds={clearedAt*.02f:F2} exposed={string.Join(",",exposed)} outcome={outcome}");
            }
            finally { UnityEngine.Object.DestroyImmediate(tuning); }
        }

        [Serializable]
        class LegacyEnvelope { public string format, payload, sha256; }

        [TestCase(true)]
        [TestCase(false)]
        public void SchemaThirteenKeepsRealStockAndOnlyResumesAnUnstartedDay(bool running)
        {
            team.schemaVersion = 13;
            team.shipOnboardingReleased = true;
            team.firstFeedingClockStarted = running;
            var learner = team.RegisterPlayer("lan:angler");
            learner.tutorialSteps.Add("tour.skills");
            learner.tutorialSteps.Add("practice.return");
            team.tank[0].caughtBy = new[] { learner.key };
            var envelope = new LegacyEnvelope { format = "RAID.TeamProgress", payload = UnityEngine.JsonUtility.ToJson(team) };
            using var hash = System.Security.Cryptography.SHA256.Create();
            envelope.sha256 = Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(envelope.payload)));
            File.WriteAllText(path, UnityEngine.JsonUtility.ToJson(envelope));
            var restored = TeamSave.Load(path);
            Assert.AreEqual(!running, restored.r2Tutorial);
            Assert.AreEqual(running, restored.firstFeedingClockStarted);
            CollectionAssert.AreEqual(team.processingQueue, restored.processingQueue);
            Assert.AreEqual(10, restored.ReservoirCount);
            var member = restored.Player(learner.key);
            Assert.Contains("tour.skills", member.tutorialSteps);
            if (!running)
            {
                CollectionAssert.AreEqual(new[] { team.tank[0].id }, member.firstDiveDeliveredIds);
                Assert.IsFalse(member.tutorialSteps.Contains("practice.return"));
            }
        }

        [Test]
        public void SchemaElevenCommittedProcessingMigratesAsExposedStock()
        {
            team.schemaVersion = 11;
            team.biomass = 19;
            team.teamSkills.Add(SkillTreeDefinition.Id(SkillLine.Biomass, 1));
            team.processingQueue.Clear(); // Schema 11 persisted only per-fish assignments.
            string payload = UnityEngine.JsonUtility.ToJson(team);
            using var hash = System.Security.Cryptography.SHA256.Create();
            var envelope = new LegacyEnvelope { format = "RAID.TeamProgress", payload = payload,
                sha256 = Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(payload))) };
            File.WriteAllText(path, UnityEngine.JsonUtility.ToJson(envelope));
            team = TeamSave.Load(path);
            Assert.AreEqual(TeamProgress.CurrentSchema, team.schemaVersion);
            Assert.That(team.shipOnboardingReleased && team.firstFeedingClockStarted && team.migratedOnboarding,Is.True);
            Assert.AreEqual(19, team.biomass);
            Assert.AreEqual(1, team.TeamRank(SkillLine.Biomass));
            Assert.AreEqual(60, team.ProcessingSeconds);
            Assert.AreEqual(1, team.WorkingProcessorLanes);
            Assert.AreEqual(10, team.ReservoirCount);
            CollectionAssert.AreEqual(team.tank.Select(f => f.id), team.processingQueue);
        }

        [Test]
        public void FeedingAndProcessorCanOverlapWithoutProtectingUnlaunchedFeed()
        {
            Fill(1);
            foreach (long id in new long[] { 4, 5, 6 })
            {
                var fish = team.tank.Single(f => f.id == id);
                team.RemoveWaitingAssignment(fish);
                fish.destination = CatchDestination.Feed;
                fish.dispatchCommitted = true;
                team.feedingFish.Add(id);
            }
            team.feedingRoute = new FishRouteState { active = true, feeding = true, total = 3,
                sequence = 7, elapsed = FishFlow.EntrySeconds + .01f };
            Assert.True(team.InFeedPipe(4));
            Assert.False(team.InFeedPipe(5));
            Assert.AreEqual(8, team.ReservoirCount);
            var stolen = team.tank.Single(f => f.id == 5);
            team.RemoveWaitingAssignment(stolen);
            team.tank.Remove(stolen);
            Assert.That(team.feedingFish, Is.EqualTo(new long[] {4,0,6}));
            TeamSave.Save(path, team);
            team = TeamSave.Load(path);
            Assert.True(team.InFeedPipe(4));
            Assert.True(team.InProcessor(1));
            Assert.AreEqual(7, team.ReservoirCount);
            Assert.AreEqual(7, team.feedingRoute.sequence);
        }

        [Test]
        public void RejectsDuplicateAndBrokenLaneClaims()
        {
            Fill(1);
            team.processingQueue.Add(1);
            Assert.Throws<InvalidOperationException>(team.Validate);
            team.processingQueue.Remove(1);
            team.processorLanes[3] = team.processorLanes[0];
            team.processorLanes[0] = default;
            Assert.Throws<InvalidOperationException>(team.Validate);
        }

        [Test]
        public void FoodOpportunityIsDivertedOnlyAtLaunchAndCannotMoveToNextCycle()
        {
            team.gameCycleVersion = 2;
            team.gamePhase = GameCyclePhase.Day;
            long total = team.ReservoirFood(null);
            Fill(1);
            long diverted = team.FoodValue(team.tank[0],null);
            Assert.AreEqual(total - diverted, team.ReservoirFood(null));
            Assert.AreEqual(diverted, team.cycleDivertedFood);
            team.cycleDivertedFood = 0;
            team.AdvanceProcessor(0,8,60); team.AdvanceProcessor(0,60,60);
            Assert.True(team.SettleProcessor(0,null,()=>true,out _));
            Assert.AreEqual(0,team.cycleDivertedFood);
        }
    }
}
