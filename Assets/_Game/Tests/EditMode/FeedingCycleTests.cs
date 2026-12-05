using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace Raid.Tests
{
    public sealed class FeedingCycleTests
    {
        ProgressionTuning tuning;
        TeamProgress team;
        static double Roll() => .5;

        [SetUp]
        public void Setup()
        {
            tuning=ScriptableObject.CreateInstance<ProgressionTuning>();
            tuning.feeding.minFeedingTime=10;
            tuning.feeding.maxFeedingTime=20;
            team=new TeamProgress();
            team.EnsureFeedingCycle(tuning,Roll);
        }
        [TearDown] public void Cleanup() => UnityEngine.Object.DestroyImmediate(tuning);

        [TestCase("Standard")]
        [TestCase("Accelerated")]
        [TestCase("SurplusEarly")]
        public void StandardTuningNeverOpensFeedingBeforeTenMinutes(string branch)
        {
            var campaignTuning = UnityEditor.AssetDatabase.LoadAssetAtPath<ProgressionTuning>(
                "Assets/_Game/Data/ProgressionTuning.asset");
            Assert.That(campaignTuning, Is.Not.Null);
            if (branch == "SurplusEarly")
                team.feedingHistory.Add(new FeedingRecord { saturation = 1f });

            team.BeginFeedingDay(campaignTuning, () => branch == "Standard" ? 0d : 1d);
            long stock = branch switch
            {
                "SurplusEarly" => 2L * team.cycleRequiredFood,
                "Accelerated" => team.cycleRequiredFood,
                _ => 0
            };
            team.TickFeedingCycle(1f, stock, false, campaignTuning, () => 0d);
            team.TickFeedingCycle(598.75f, stock, false, campaignTuning, () => 0d);
            Assert.That(team.feedingTimer.branch, Is.EqualTo(branch));
            Assert.That(team.dayMinTime, Is.EqualTo(600f));
            Assert.That(team.dayMaxTime, Is.EqualTo(780f));
            Assert.That(team.gamePhase, Is.EqualTo(GameCyclePhase.Day));
            Assert.That(team.TryStartFeeding(stock, campaignTuning), Is.False);
            team.TickFeedingCycle(.25f, stock, false, campaignTuning, () => 0d);
            Assert.That(team.gamePhase, Is.EqualTo(GameCyclePhase.Feeding));
            Assert.That(team.TryStartFeeding(stock, campaignTuning), Is.True);
        }

        void DemandFood()
        {
            Assert.That(team.TickFeedingCycle(15,0,false,tuning,Roll),Is.False);
            Assert.That(team.gamePhase,Is.EqualTo(GameCyclePhase.Feeding));
        }

        [Test]
        public void FeedingStartedOnSecond44WaitsForEveryDispatchedFish()
        {
            DemandFood();
            Assert.That(team.TickFeedingCycle(44,0,false,tuning,Roll),Is.False);
            int required=team.cycleRequiredFood;
            team.tank.Add(new CatchItem(1,1,0,required/TeamProgress.FoodScale,1,1));
            Assert.That(team.TryStartFeeding(required,tuning),Is.True);
            Assert.That(team.TryStartFeeding(required,tuning),Is.False,"The second player cannot start another feeding.");
            Assert.That(team.TickFeedingCycle(100,required,true,tuning,Roll),Is.False);
            Assert.That(team.gamePhase,Is.EqualTo(GameCyclePhase.Feeding));
            Assert.That(team.Feed(1,tuning),Is.True);
            Assert.That(team.TickFeedingCycle(.02f,required,false,tuning,Roll),Is.True);
            var report=team.CompleteCycleFeeding(required,tuning);
            Assert.That(report.Attack,Is.False);
            Assert.That(team.gamePhase,Is.EqualTo(GameCyclePhase.Night));
            Assert.That(team.nightRemaining,Is.EqualTo(180));
            Assert.That(team.dayElapsed,Is.Zero);
            Assert.That(team.feedingHistory[0].requiredFood,Is.EqualTo(required));
            Assert.That(team.feedingHistory[0].reservoirRatio,Is.EqualTo(1));
            Assert.That(team.feedingHistory[0].saturation,Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(()=>team.CompleteCycleFeeding(0,tuning));
        }

        [Test]
        public void MissedFeedingIsRecordedAndCannotStartAfterDeadline()
        {
            DemandFood();
            Assert.That(team.TickFeedingCycle(45,0,false,tuning,Roll),Is.True);
            Assert.That(team.TryStartFeeding(0,tuning),Is.False);
            var report=team.CompleteCycleFeeding(0,tuning);
            Assert.That(report.Attack,Is.True);
            Assert.That(report.paid,Is.Zero);
            Assert.That(team.feedingHistory[0].couldFullyFeed,Is.False);
        }

        [Test]
        public void ProcessingEnoughFoodCannotEarnRealShortageRelief()
        {
            int need=team.cycleRequiredFood;
            team.tank.Add(new CatchItem(1,1,0,need/TeamProgress.FoodScale,1,1));
            team.ObserveFoodOpportunity(need);
            Assert.That(team.CreditProcessedCatch(1,tuning,out _),Is.True);
            DemandFood();
            team.TickFeedingCycle(45,0,false,tuning,Roll);
            team.CompleteCycleFeeding(0,tuning);
            Assert.That(team.feedingHistory[0].couldFullyFeed,Is.True);
            Assert.That(team.feedingHistory[0].saturation,Is.Zero);
            Assert.That(team.feedingHistory[0].availableFood,Is.Zero);
        }

        [Test]
        public void TwoRealShortagesGrantReliefAndHistoryKeepsOnlyTwoEntries()
        {
            for(int i=0;i<3;i++)
            {
                team.TickFeedingCycle(team.dayMaxTime,0,false,tuning,Roll);
                team.TickFeedingCycle(45,0,false,tuning,Roll);
                team.CompleteCycleFeeding(0,tuning);
                Assert.That(team.TrySleep(tuning,Roll),Is.True);
            }
            Assert.That(team.feedingHistory.Count,Is.EqualTo(2));
            Assert.That(team.feedingTimer.branch,Is.EqualTo("StrongRelief"));
            Assert.That(team.feedingTimer.historyLocked,Is.True);
        }

        [Test]
        public void SleepStartsNextDayOnlyAtNight()
        {
            Assert.That(team.TrySleep(tuning,Roll),Is.False);
            DemandFood();
            team.TickFeedingCycle(45,0,false,tuning,Roll);
            team.CompleteCycleFeeding(0,tuning);
            Assert.That(team.FishInOpenWater,Is.False);
            Assert.That(team.TrySleep(tuning,Roll),Is.True);
            Assert.That(team.gamePhase,Is.EqualTo(GameCyclePhase.Day));
            Assert.That(team.TrySleep(tuning,Roll),Is.False);
            Assert.That(team.FishInOpenWater,Is.True);
        }

        [Test]
        public void NightExpiresAfter180SecondsAndDoesNotTickDayUntilThen()
        {
            DemandFood();
            team.TickFeedingCycle(45,0,false,tuning,Roll);
            team.CompleteCycleFeeding(0,tuning);
            team.TickFeedingCycle(179,0,false,tuning,Roll);
            Assert.That(team.gamePhase,Is.EqualTo(GameCyclePhase.Night));
            Assert.That(team.dayElapsed,Is.Zero);
            team.TickFeedingCycle(1,0,false,tuning,Roll);
            Assert.That(team.gamePhase,Is.EqualTo(GameCyclePhase.Day));
            Assert.That(team.dayElapsed,Is.Zero);
        }

        [Test]
        public void PublicSnapshotContainsBoundsAndPhaseButNoHiddenDecisionOrHistory()
        {
            team.TickFeedingCycle(2,0,false,tuning,Roll);
            var view=team.PublicView();
            Assert.That(view.feedingTimer,Is.Null);
            Assert.That(view.feedingHistory,Is.Null);
            Assert.That(view.hungerRemaining,Is.Zero);
            Assert.That(view.dayMinTime,Is.EqualTo(10));
            Assert.That(view.dayMaxTime,Is.EqualTo(20));
            Assert.That(view.dayElapsed,Is.EqualTo(2));
            Assert.That(team.feedingTimer,Is.Not.Null);
            var received=JsonUtility.FromJson<TeamProgress>(JsonUtility.ToJson(view));
            Assert.That(received.feedingTimer==null || received.feedingTimer.hiddenFeedingTime==0,Is.True);
            Assert.That(received.feedingHistory==null || received.feedingHistory.Count==0,Is.True);
        }

        [TestCase(GameCyclePhase.Day, false, false)]
        [TestCase(GameCyclePhase.Feeding, false, false)]
        [TestCase(GameCyclePhase.Feeding, true, false)]
        [TestCase(GameCyclePhase.Night, false, true)]
        [TestCase(GameCyclePhase.Night, false, false)]
        public void FundedPurchasesPersistInEveryPhase(GameCyclePhase phase, bool feeding, bool defense)
        {
            team.gamePhase = phase;
            team.feedingStarted = feeding;
            if (defense) team.ongoingDefense = new DefenseRecord();
            team.Treasury = new MaterialCost(1000, 1000, 1000, 1000);
            var player = team.RegisterPlayer("feeding-test");
            var ordinary = SkillTreeDefinition.Id(SkillLine.Cable, 1);
            var speed = SkillTreeDefinition.Id(SkillLine.ProcessingSpeed, 1);
            var tech = SkillTreeDefinition.Id(SkillLine.TechMagnetUnlock, 1);
            var expected = team.Treasury.Subtract(SkillTreeDefinition.Get(ordinary).Cost)
                .Subtract(SkillTreeDefinition.Get(speed).Cost).Subtract(SkillTreeDefinition.Get(tech).Cost);
            int writes = 0;
            bool Persist() { writes++; return true; }
            Assert.That(team.TryPurchase(player, ordinary, team.teamRevision, player.revision, tuning, Persist, out _), Is.True);
            Assert.That(team.TryPurchase(player, speed, team.teamRevision, player.revision, tuning, Persist, out _), Is.True);
            Assert.That(team.TryBuyTech("magnet", "unlock", 0, team.teamRevision, Persist, out _), Is.True);
            Assert.That(writes, Is.EqualTo(3));
            Assert.That(team.Treasury, Is.EqualTo(expected));
            Assert.That(team.ProcessingSeconds, Is.EqualTo(45));
        }

        [Test]
        public void SaveRestoresInProgressFeedingAndHistoricalDeadlineWithoutReroll()
        {
            string path=Path.Combine(Path.GetTempPath(),"raid-feeding-"+Guid.NewGuid().ToString("N")+".json");
            try
            {
                DemandFood();
                team.TickFeedingCycle(44,0,false,tuning,Roll);
                team.TryStartFeeding(0,tuning);
                TeamSave.Save(path,team);
                tuning.feeding = new FeedingTimerSettings();
                var restored=TeamSave.Load(path,tuning);
                restored.EnsureFeedingCycle(tuning,()=>throw new InvalidOperationException("Must not reroll saved day"));
                Assert.That(restored.gamePhase,Is.EqualTo(GameCyclePhase.Feeding));
                Assert.That(restored.feedingStarted,Is.True);
                Assert.That(restored.feedingTimer.hiddenFeedingTime,Is.EqualTo(team.feedingTimer.hiddenFeedingTime));
                Assert.That(restored.TickFeedingCycle(50,0,true,tuning,Roll),Is.False);
                restored.Validate();
            }
            finally { if(File.Exists(path))File.Delete(path); }
        }

        [Test]
        public void LoadingAnOlderDayDelaysFeedingWithoutLosingElapsedTimeOrRerolling()
        {
            string path = Path.Combine(Path.GetTempPath(), "raid-feeding-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                tuning.feeding.minFeedingTime = 240f;
                tuning.feeding.maxFeedingTime = 420f;
                team.BeginFeedingDay(tuning, () => .25d);
                team.TickFeedingCycle(200f, 0, false, tuning, Roll);
                TeamSave.Save(path, team);
                tuning.feeding = new FeedingTimerSettings();

                var restored = TeamSave.Load(path, tuning);
                Assert.That(restored.dayElapsed, Is.EqualTo(200f));
                Assert.That(restored.dayMinTime, Is.EqualTo(600f));
                Assert.That(restored.dayMaxTime, Is.EqualTo(780f));
                Assert.That(restored.feedingTimer.hiddenFeedingTime, Is.EqualTo(645f));
                Assert.That(restored.hungerRemaining, Is.EqualTo(445f));
                restored.Validate();
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Serializable] sealed class SaveEnvelope { public string format,payload,sha256; }
        [Test]
        public void Schema8CampaignMigratesWithoutLosingStockOrResources()
        {
            string path=Path.Combine(Path.GetTempPath(),"raid-feeding-migration-"+Guid.NewGuid().ToString("N")+".json");
            try
            {
                var previous=new TeamProgress {schemaVersion=8,biomass=23,hungerRemaining=93};
                previous.Deposit(new CatchItem(42,1,0,3,1,1),tuning);
                string payload=JsonUtility.ToJson(previous);
                using var sha=SHA256.Create();
                string hash=Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(payload)));
                File.WriteAllText(path,JsonUtility.ToJson(new SaveEnvelope {format="RAID.TeamProgress",payload=payload,sha256=hash}));
                var migrated=TeamSave.Load(path,tuning);
                Assert.That(migrated.schemaVersion,Is.EqualTo(TeamProgress.CurrentSchema));
                Assert.That(migrated.biomass,Is.EqualTo(23));
                Assert.That(migrated.tank[0].id,Is.EqualTo(42));
                migrated.EnsureFeedingCycle(tuning,Roll);
                Assert.That(migrated.gamePhase,Is.EqualTo(GameCyclePhase.Day));
                Assert.That(migrated.feedingHistory,Is.Empty);
                migrated.Validate();
            }
            finally { if(File.Exists(path))File.Delete(path); }
        }
    }
}
