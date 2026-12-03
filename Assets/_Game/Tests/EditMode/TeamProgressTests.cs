using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Raid.Tests
{
    public sealed class TeamProgressTests
    {
        private ProgressionTuning tuning;
        private TeamProgress team;
        private string savePath;

        [SetUp]
        public void SetUp()
        {
            tuning = ScriptableObject.CreateInstance<ProgressionTuning>();
            team = new TeamProgress();
            savePath = Path.Combine(Path.GetTempPath(), "raid-team-test-" + Guid.NewGuid().ToString("N") + ".json");
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(tuning);
            if (File.Exists(savePath)) File.Delete(savePath);
            if (File.Exists(savePath + ".bak")) File.Delete(savePath + ".bak");
        }

        private static CatchItem Fish(long id, int size = 1) => new CatchItem(id, 4, 1, 3, size, 1);

        [TestCase(true)]
        [TestCase(false)]
        public void FishCanBeConsumedOnlyOnce(bool processFirst)
        {
            Assert.That(team.Deposit(Fish(1)), Is.True);
            Assert.That(processFirst ? team.Process(1) : team.Feed(1), Is.True);
            Assert.That(team.Process(1), Is.False);
            Assert.That(team.Feed(1), Is.False);
            Assert.That(team.Deposit(Fish(1)), Is.False, "A spent ID cannot be reintroduced.");
            Assert.That(team.biomass, Is.EqualTo(processFirst ? 4 : 0));
            Assert.That(team.chitin, Is.EqualTo(processFirst ? 1 : 0));
            Assert.That(team.offering, Is.EqualTo(processFirst ? 0 : 3));
            Assert.That(team.lifetimeCatch, Is.EqualTo(5));
        }

        [Test]
        public void DeliverySnapshotsItemAndCountsLifetimeOnlyOnce()
        {
            CatchItem fish = Fish(1);
            Assert.That(team.Deposit(fish), Is.True);
            fish.biomass = 900;
            Assert.That(team.Deposit(Fish(1)), Is.False);
            team.Process(1);
            Assert.That(team.biomass, Is.EqualTo(4), "External mutable item cannot change delivered yields.");
            Assert.That(team.lifetimeCatch, Is.EqualTo(5));
        }

        [Test]
        public void CargoCapacityAndDuplicateIdentityAreEnforced()
        {
            tuning.cargoCapacity = 3;
            Assert.That(team.LoadCargo(Fish(1, 2), tuning), Is.True);
            Assert.That(team.LoadCargo(Fish(1), tuning), Is.False);
            Assert.That(team.Deposit(Fish(1)), Is.False, "Cargo cannot bypass delivery by direct deposit.");
            Assert.That(team.LoadCargo(Fish(2, 2), tuning), Is.False);
            Assert.That(team.LoadCargo(Fish(2), tuning), Is.True);
            Assert.That(team.CargoUsed, Is.EqualTo(3));
            Assert.That(team.lifetimeCatch, Is.Zero);
        }

        [Test]
        public void HoistDeliversOnlyAfterUnloadingAndUnlocksAfterReturn()
        {
            tuning.raisingSeconds = 2; tuning.unloadingSeconds = 3; tuning.returningSeconds = 4;
            team.LoadCargo(Fish(1), tuning);
            Assert.That(team.BeginHoist(tuning), Is.True);
            team.TickHoist(2, tuning);
            Assert.That(team.hoistPhase, Is.EqualTo(HoistPhase.Unloading));
            Assert.That(team.tank, Is.Empty);
            Assert.That(team.LoadCargo(Fish(2), tuning), Is.False);
            team.TickHoist(3, tuning);
            Assert.That(team.hoistPhase, Is.EqualTo(HoistPhase.Returning));
            Assert.That(team.tank.Count, Is.EqualTo(1));
            Assert.That(team.lifetimeCatch, Is.EqualTo(5));
            Assert.That(team.LoadCargo(Fish(2), tuning), Is.False);
            team.TickHoist(4, tuning);
            Assert.That(team.hoistPhase, Is.EqualTo(HoistPhase.Loading));
            Assert.That(team.LoadCargo(Fish(2), tuning), Is.True);
            Assert.That(team.BeginHoist(tuning), Is.True);
            team.TickHoist(90, tuning);
            Assert.That(team.hoistPhase, Is.EqualTo(HoistPhase.Loading));
            Assert.That(team.tank.Count, Is.EqualTo(2));
            Assert.That(team.lifetimeCatch, Is.EqualTo(10));
        }

        [Test]
        public void WinchUpgradeKeepsCapacityAndShortensCycle()
        {
            team.biomass = 100;
            int capacity = team.Capacity(tuning);
            team.teamSkills.Add(SkillTreeDefinition.Id(SkillLine.Winch,1));
            Assert.That(team.Capacity(tuning), Is.EqualTo(capacity));
            team.LoadCargo(Fish(1), tuning);
            team.BeginHoist(tuning);
            Assert.That(team.hoistRemaining, Is.LessThan(tuning.raisingSeconds));
        }

        [Test]
        public void AppetiteGrowsInWholeUnitsAfterEachFeeding()
        {
            foreach (int need in new[]{4,5,6,7,9,10,12,14,16,19})
            {
                Assert.That(team.RequiredFood(tuning), Is.EqualTo(need * TeamProgress.FoodScale));
                team.EvaluateHunger(tuning);
            }
        }

        [TestCase(0, FeedingOutcome.None, 1f)]
        [TestCase(1, FeedingOutcome.Underfed, .75f)]
        [TestCase(2, FeedingOutcome.Underfed, .5f)]
        [TestCase(4, FeedingOutcome.Enough, 0f)]
        [TestCase(20, FeedingOutcome.Overfed, 0f)]
        public void FeedingHasFourOutcomesAndBoundedCarry(int offered, FeedingOutcome outcome, float deficit)
        {
            team.offering = offered;
            HungerReport report = team.EvaluateHunger(tuning);
            Assert.That(report.outcome, Is.EqualTo(outcome));
            Assert.That(report.deficit, Is.EqualTo(deficit).Within(.001));
            Assert.That(report.Attack, Is.EqualTo(offered < tuning.foodRequired));
            Assert.That(team.offering, Is.Zero);
        }

        [Test]
        public void LastSecondMealProtectsOnlyTheDeadlineItReaches()
        {
            tuning.foodRequired=1;
            team.hungerRemaining = 121;
            Assert.That(team.TickHunger(1, tuning), Is.False);
            Assert.That(team.hungerRemaining, Is.EqualTo(120));
            Assert.That(team.TickHunger(119.5f, tuning), Is.False);
            team.Deposit(new CatchItem(91, 1, 0, 1, 1, 1));
            Assert.That(team.Feed(91), Is.True);
            Assert.That(team.TickHunger(.5f, tuning), Is.True);
            Assert.That(team.EvaluateHunger(tuning).Attack, Is.False);
            Assert.That(team.RequiredFood(tuning),Is.GreaterThan(TeamProgress.FoodScale));
            Assert.That(team.TickHunger(team.HungerLatest(tuning), tuning), Is.True);
            Assert.That(team.EvaluateHunger(tuning).Attack, Is.True);
        }

        [Test]
        public void FeedingForecastEntersTheRiskWindowBeforeTheHiddenDeadline()
        {
            for(int i=0;i<12;i++)
            {
                var expedition=new TeamProgress(tuning);
                float safe=expedition.HungerUntilRisk(tuning);
                Assert.That(safe,Is.EqualTo(expedition.HungerLatest(tuning)-expedition.HungerWindowSeconds(tuning)).Within(.001f));
                Assert.That(expedition.hungerRemaining,Is.InRange(safe,expedition.HungerLatest(tuning)));
                var restored=JsonUtility.FromJson<TeamProgress>(JsonUtility.ToJson(expedition));
                Assert.That(restored.HungerUntilRisk(tuning),Is.EqualTo(safe).Within(.001f));
            }
        }

        [Test]
        public void AppetiteAndUnfinishedRaidSurviveTheCampaignSave()
        {
            int first=team.RequiredFood(tuning);
            team.offeringPoints=first-1;
            var report=team.EvaluateHunger(tuning);
            Assert.That(report.Attack,Is.True);
            Assert.That(report.required,Is.EqualTo(first));
            team.ongoingDefense=new DefenseRecord{seed=7,budget=3,spent=1,deficit=report.deficit,appetite=report.required,integrity=40};
            TeamSave.Save(savePath,team);
            var restored=TeamSave.Load(savePath,tuning);
            Assert.That(restored.feedingCycle,Is.EqualTo(1));
            Assert.That(restored.RequiredFood(tuning),Is.GreaterThan(first));
            Assert.That(restored.ongoingDefense.integrity,Is.EqualTo(40));
            Assert.That(restored.ongoingDefense.spent,Is.EqualTo(1));
        }

        [Test]
        public void FailedDefenseLimitsStockLossAndPreservesPermanentProgress()
        {
            for (int i = 1; i <= 20; i++) team.Deposit(Fish(i));
            team.biomass = 100;
            team.teamSkills.Add(SkillTreeDefinition.Id(SkillLine.Hull,1));
            var diver=team.RegisterPlayer("local");
            diver.skills.Add(SkillTreeDefinition.Id(SkillLine.Reel,1));
            int resources = team.biomass;
            Assert.That(team.ApplyStockLoss(tuning), Is.EqualTo(4));
            Assert.That(team.tank.Count, Is.EqualTo(16));
            Assert.That(team.lifetimeCatch, Is.EqualTo(100));
            Assert.That(team.highestDepth, Is.EqualTo(1));
            Assert.That(team.TeamRank(SkillLine.Hull), Is.EqualTo(1));
            Assert.That(SkillTreeDefinition.Rank(diver.skills,SkillLine.Reel), Is.EqualTo(1));
            Assert.That(team.biomass, Is.EqualTo(resources));
        }

        [Test]
        public void StockLossAlsoObeysFractionalCapForSmallStock()
        {
            for (int i = 1; i <= 3; i++) team.Deposit(Fish(i));
            tuning.maximumStockLossFraction = .35f;
            Assert.That(team.ApplyStockLoss(tuning), Is.EqualTo(1));
            Assert.That(team.ApplyStockLoss(tuning, 0f), Is.Zero);
        }

        [Test]
        public void SaveRoundTripPreservesProgressFeedingAndMidHoistCargo()
        {
            team.Deposit(Fish(1)); team.Feed(1);
            team.Deposit(Fish(2)); team.Process(2);
            team.LoadCargo(Fish(3), tuning); team.BeginHoist(tuning); team.TickHoist(2, tuning);
            TeamSave.Save(savePath, team);
            TeamProgress restored = TeamSave.Load(savePath);
            Assert.That(restored.biomass, Is.EqualTo(4));
            Assert.That(restored.offering, Is.EqualTo(3));
            Assert.That(restored.lifetimeCatch, Is.EqualTo(10));
            Assert.That(restored.hoistPhase, Is.EqualTo(HoistPhase.Raising));
            Assert.That(restored.hoistRemaining, Is.EqualTo(team.hoistRemaining));
            Assert.That(restored.Deposit(Fish(1)), Is.False);
            restored.TickHoist(100, tuning);
            Assert.That(restored.tank.Count, Is.EqualTo(1));
            Assert.That(restored.lifetimeCatch, Is.EqualTo(15));
            TeamSave.Save(savePath, restored);
            Assert.That(TeamSave.Load(savePath + ".bak").lifetimeCatch, Is.EqualTo(10));
        }

        [Test]
        public void CrewPetSurvivesRestartOnlyAfterReturningAboard()
        {
            var crew = new TeamProgress(tuning);
            Assert.That(crew.goshaMet || crew.goshaTamed, Is.False);
            crew.goshaMet = true;
            TeamSave.Save(savePath, crew);
            var stillOutside = TeamSave.Load(savePath);
            Assert.That(stillOutside.goshaMet && !stillOutside.goshaTamed);
            stillOutside.goshaTamed = true;
            TeamSave.Save(savePath, stillOutside);
            Assert.That(TeamSave.Load(savePath).goshaTamed);
        }

        [Test]
        public void SalvageHoistsWithAFullReservoirAndCreditsOnceAfterReload()
        {
            int capacity = team.ReservoirCapacity(tuning);
            for (int i = 0; i < capacity; ++i)
                Assert.That(team.Deposit(new CatchItem(2000+i, 1, 0, 1, 1, 1, species:"Needlefish"), tuning), Is.True);

            var salvage = CatchItem.Salvage(7001, 2, 5, 3);
            Assert.That(team.LoadCargo(salvage, tuning), Is.True);
            Assert.That(team.BeginHoist(tuning), Is.True);
            Assert.That(team.TickHoist(1000, tuning), Is.EqualTo(new MaterialCost(0, 0, 5, 3)));
            TeamSave.Save(savePath, team);

            var restored = TeamSave.Load(savePath);
            Assert.That(restored.tank.Count, Is.EqualTo(capacity));
            Assert.That(restored.Treasury, Is.EqualTo(new MaterialCost(0, 0, 5, 3)));
            Assert.That(restored.Deposit(salvage, tuning), Is.False);
            Assert.That(restored.lifetimeCatch, Is.EqualTo(capacity+8));
        }

        [Test]
        public void NamedFishWithOnlyMineralYieldRemainsFishAfterSaveAndCannotBeFed()
        {
            team.offering = 3;
            Assert.That(team.Deposit(new CatchItem(7002, 0, 0, 0, 1, 1, 2, 1, species:"Bristlefish")), Is.True);
            TeamSave.Save(savePath,team);
            team=TeamSave.Load(savePath);
            Assert.That(team.Feed(7002), Is.False);
            Assert.That(team.offering, Is.EqualTo(3));
            Assert.That(team.tank.Count, Is.EqualTo(1), "A rejected feed must preserve the resource item.");
            Assert.That(team.Process(7002), Is.True);
            Assert.That(team.scrap, Is.EqualTo(2));
            Assert.That(team.electronics, Is.EqualTo(1));
        }

        [Test]
        public void NamedCatchSurvivesBasketSaveAndHoistAlongsideLegacyCatch()
        {
            Assert.That(team.LoadCargo(new CatchItem(7511, 4, 0, 2, 1, 1, species: "Needlefish"), tuning), Is.True);
            Assert.That(team.LoadCargo(Fish(7512), tuning), Is.True);
            TeamSave.Save(savePath, team);
            var restored = TeamSave.Load(savePath);
            Assert.That(restored.cargo[0].species, Is.EqualTo("Needlefish"));
            Assert.That(restored.cargo[1].species, Is.Null.Or.Empty);
            Assert.That(restored.BeginHoist(tuning), Is.True);
            restored.TickHoist(1000f, tuning);
            Assert.That(restored.tank.Count, Is.EqualTo(2));
            Assert.That(restored.tank.Find(catchItem => catchItem.id == 7511).species, Is.EqualTo("Needlefish"));
            Assert.That(restored.cargo, Is.Empty);
        }

        [Test]
        public void FifteenCatchesOfOneSpeciesRetainEachIdentityAcrossTwoFullCrewDeliveries()
        {
            const int crewSize = 5, pocketsPerDiver = 3;
            tuning.cargoCapacity = 8;
            var catches = new CatchItem[crewSize * pocketsPerDiver];
            for (int diver = 0; diver < crewSize; diver++)
                for (int pocket = 0; pocket < pocketsPerDiver; pocket++)
                {
                    int index = diver * pocketsPerDiver + pocket;
                    catches[index] = new CatchItem(9000 + index, 3, 0, 3, 1, 1, species: "Lanternfish");
                }

            for (int i = 0; i < 8; i++) Assert.That(team.LoadCargo(catches[i], tuning), Is.True);
            Assert.That(team.LoadCargo(catches[8], tuning), Is.False);
            Assert.That(team.BeginHoist(tuning), Is.True);
            team.TickHoist(1000, tuning);
            for (int i = 8; i < catches.Length; i++) Assert.That(team.LoadCargo(catches[i], tuning), Is.True);
            Assert.That(team.BeginHoist(tuning), Is.True);
            team.TickHoist(1000, tuning);
            TeamSave.Save(savePath, team);
            var saved = TeamSave.Load(savePath);
            Assert.That(saved.tank.Count, Is.EqualTo(15));
            Assert.That(saved.lifetimeCatch, Is.EqualTo(45));
            foreach (var item in catches)
            {
                Assert.That(saved.tank.FindAll(entry => entry.id == item.id && entry.species == "Lanternfish").Count, Is.EqualTo(1));
                Assert.That(saved.LoadCargo(item, tuning), Is.False, "A previously delivered ID must stay spent.");
            }
        }

        [Test]
        public void MixedHoistDeliversAllResourceYieldsAndCountsLifetimeOnce()
        {
            tuning.raisingSeconds = 2; tuning.unloadingSeconds = 3; tuning.returningSeconds = 4;
            Assert.That(team.LoadCargo(new CatchItem(7003, 4, 1, 3, 1, 1, 2, 3), tuning), Is.True);
            Assert.That(team.LoadCargo(CatchItem.Salvage(7004,2,5,2), tuning), Is.True);
            Assert.That(team.BeginHoist(tuning), Is.True);
            team.TickHoist(2, tuning);
            Assert.That(team.lifetimeCatch, Is.Zero, "Raising alone must not count undelivered resources.");
            Assert.That(team.TickHoist(3, tuning), Is.EqualTo(new MaterialCost(0,0,5,2)));
            Assert.That(team.tank.Count, Is.EqualTo(1));
            Assert.That(team.lifetimeCatch, Is.EqualTo(17));
            Assert.That(team.TickHoist(100, tuning).IsEmpty, Is.True);
            Assert.That(team.lifetimeCatch, Is.EqualTo(17), "Returning/idle ticks cannot deliver twice.");
            Assert.That(team.Process(7003), Is.True);
            Assert.That(team.Process(7004), Is.False);
            Assert.That(team.biomass, Is.EqualTo(4));
            Assert.That(team.chitin, Is.EqualTo(1));
            Assert.That(team.scrap, Is.EqualTo(7));
            Assert.That(team.electronics, Is.EqualTo(5));
            Assert.That(team.lifetimeCatch, Is.EqualTo(17));
        }

        [Test]
        public void CorruptOrUnsupportedSaveIsReportedAndOriginalIsPreserved()
        {
            TeamSave.Save(savePath, team);
            string corrupt = File.ReadAllText(savePath).Replace("RAID.TeamProgress", "Broken.TeamProgress");
            File.WriteAllText(savePath, corrupt);
            Assert.Throws<InvalidDataException>(() => TeamSave.Load(savePath));
            Assert.That(File.ReadAllText(savePath), Is.EqualTo(corrupt));
            team.schemaVersion = 999;
            Assert.Throws<InvalidOperationException>(() => TeamSave.Save(savePath, team));
            Assert.That(File.ReadAllText(savePath), Is.EqualTo(corrupt));
        }
    }
}
