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
