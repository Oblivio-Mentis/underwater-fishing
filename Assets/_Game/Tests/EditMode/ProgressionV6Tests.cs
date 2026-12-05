using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Raid.Tests
{
    public sealed class ProgressionV6Tests
    {
        ProgressionTuning tuning;
        TeamProgress team;
        PlayerProgress buyer, peer;

        [SetUp]
        public void SetUp()
        {
            tuning = ScriptableObject.CreateInstance<ProgressionTuning>();
            team = new TeamProgress(tuning) { gamePhase = GameCyclePhase.Night, Treasury = new MaterialCost(10000, 10000, 10000, 10000) };
            buyer = team.RegisterPlayer("v6-test-host");
            peer = team.RegisterPlayer("v6-test-peer");
        }

        [TearDown] public void TearDown() => Object.DestroyImmediate(tuning);

        SkillNode Offer(string key)
        {
            var definition = SkillTreeDefinition.Find(key);
            var owned = definition.team ? team.teamSkills : buyer.skills;
            return SkillTreeDefinition.Get(SkillTreeDefinition.Id(definition.Line, SkillTreeDefinition.Rank(owned, definition.Line) + 1));
        }

        bool Buy(string key) => team.TryPurchase(buyer, Offer(key).Id, team.teamRevision, buyer.revision, tuning, () => true, out _);

        void Max(string key)
        {
            while (Offer(key) != null) Assert.That(Buy(key), Is.True, key);
        }

        [Test]
        public void CompleteCatalogHasValidGraphAndNineBlueprints()
        {
            Assert.That(SkillTreeDefinition.Perks.Count, Is.EqualTo(99));
            Assert.That(SkillTreeDefinition.Sections.Count, Is.EqualTo(16));
            Assert.That(SkillTreeDefinition.Gates.Count, Is.EqualTo(17));
            Assert.That(TechCatalog.Items.Select(item => item.id),
                Is.EquivalentTo(new[] { "charge", "vacuum", "net", "trap", "lure", "cage", "magnet", "oxygen", "mail" }));
            CollectionAssert.AreEqual(new[] { 120f, 60f, 30f }, SkillTreeDefinition.Find("harpoon.release.cooldown").values);
            CollectionAssert.AreEqual(new[] { 48f, 24f, 12f, 6f, 3f }, SkillTreeDefinition.Find("harpoon.release.tension").values);
            Assert.That(team.TechRank("charge","unlock"), Is.Zero);
        }

        [Test]
        public void DynamiteAndDependsOnTwoCompletedLinesAndDoesNotSpendOnReplays()
        {
            Assert.That(Buy("dynamite.zone1"), Is.False);
            Assert.That(team.TryBuyTech("farm", "unlock"), Is.False);
            Assert.That(Buy("dynamite"), Is.True);
            Assert.That(Buy("dynamite.zone1"), Is.True);
            Max("dynamite.quality1");
            Assert.That(Buy("dynamite.catch"), Is.False);
            Max("dynamite.zone1");
            Assert.That(team.TechRank("charge","limit"), Is.Zero);
            Assert.That(Buy("dynamite.catch"), Is.True);
            var balance = team.Treasury;
            Assert.That(team.TryBuyTech("charge","gentle",0,team.teamRevision - 1,() => true,out _), Is.False);
            Assert.That(team.Treasury, Is.EqualTo(balance));
            Assert.That(team.TechValue("charge","range"), Is.EqualTo(1.48f).Within(.0001f));
            Assert.That(team.TechValue("charge","quality"), Is.EqualTo(.52f).Within(.0001f));
            Max("dynamite.stock1");
            Assert.That(TechRig.TotalLimit(team, TechCatalog.Find("charge")), Is.EqualTo(6));
        }

        [Test]
        public void LocalPurchaseRollsBackAndTeamPurchaseIsAtomic()
        {
            var offer = Offer("suit.air1");
            var before = team.Treasury;
            int revision = team.teamRevision;
            Assert.That(team.TryPurchase(buyer, offer.Id, revision, buyer.revision, tuning, () => false, out _), Is.False);
            Assert.That(team.Treasury, Is.EqualTo(before));
            Assert.That(Buy("suit.air1"), Is.True);
            Assert.That(SkillTreeDefinition.Value(buyer.skills, SkillLine.Oxygen), Is.EqualTo(3));
            Assert.That(SkillTreeDefinition.Value(peer.skills, SkillLine.Oxygen), Is.Zero);
            offer = Offer("ship.med1");
            before = team.Treasury;
            revision = team.teamRevision;
            Assert.That(team.TryPurchase(buyer, offer.Id, revision, buyer.revision, tuning, () => true, out _), Is.True);
            Assert.That(team.TryPurchase(peer, offer.Id, revision, peer.revision, tuning, () => true, out _), Is.False);
            Assert.That(team.Treasury, Is.EqualTo(before.Subtract(offer.Cost)));
            Assert.That(team.TeamValue(SkillLine.ShipOxygen), Is.EqualTo(3));
        }

        [Test]
        public void ProcessorLinesAreIndependentAndPersistAbsoluteTeamValues()
        {
            Assert.That(team.ProcessingSeconds, Is.EqualTo(60));
            Assert.That(team.WorkingProcessorLanes, Is.EqualTo(1));
            foreach (int duration in new[] { 45, 30, 15 })
            {
                Assert.That(Buy("process.speed"), Is.True);
                Assert.That(team.ProcessingSeconds, Is.EqualTo(duration));
                Assert.That(team.WorkingProcessorLanes, Is.EqualTo(1));
            }
            Assert.That(Offer("process.speed"), Is.Null);

            for (int lanes = 2; lanes <= 4; lanes++)
            {
                var repair = Offer("process.repair");
                int revision = team.teamRevision;
                var balance = team.Treasury;
                Assert.That(team.TryPurchase(buyer, repair.Id, revision, buyer.revision, tuning, () => false, out _), Is.False);
                Assert.That(team.WorkingProcessorLanes, Is.EqualTo(lanes - 1));
                Assert.That(team.teamRevision, Is.EqualTo(revision));
                Assert.That(team.Treasury, Is.EqualTo(balance));
                Assert.That(team.TryPurchase(peer, repair.Id, revision, peer.revision, tuning, () => true, out _), Is.True);
                Assert.That(team.TryPurchase(buyer, repair.Id, revision, buyer.revision, tuning, () => true, out _), Is.False);
                Assert.That(team.WorkingProcessorLanes, Is.EqualTo(lanes));
                Assert.That(team.Treasury, Is.EqualTo(balance.Subtract(repair.Cost)));
            }
            Assert.That(Offer("process.repair"), Is.Null);
            var copy = JsonUtility.FromJson<TeamProgress>(JsonUtility.ToJson(team));
            Assert.That(copy.WorkingProcessorLanes, Is.EqualTo(4));
            Assert.That(copy.ProcessingSeconds, Is.EqualTo(15));
        }

        [Test]
        public void FeedingBonusShiftsBothBoundsWithoutExtendingFeedingWindow()
        {
            var original = new AdaptiveFeedingTimer();
            var improved = new AdaptiveFeedingTimer();
            Max("feed.timer.window");
            int bonus = team.TeamValue(SkillLine.Satiety);
            original.BeginDay(tuning.feeding, 1, team.feedingHistory, () => .5);
            improved.BeginDay(tuning.feeding, 1, team.feedingHistory, () => .5, bonus);
            Assert.That(bonus, Is.EqualTo(120));
            Assert.That(improved.minFeedingTime - original.minFeedingTime, Is.EqualTo(120));
            Assert.That(improved.maxFeedingTime - original.maxFeedingTime, Is.EqualTo(120));
            Assert.That(improved.hiddenFeedingTime - original.hiddenFeedingTime, Is.EqualTo(120));
        }

        [Test]
        public void ProcessingUsesTheCurrentRankOnceAndRoundTrips()
        {
            Buy("process.bio1"); Buy("process.bio1"); Buy("process.bio1");
            var item = new CatchItem(100, 4, 1, 2, 1, 1);
            Assert.That(team.ProcessPreview(item, tuning).biomass, Is.EqualTo(448));
            var copy = JsonUtility.FromJson<TeamProgress>(JsonUtility.ToJson(team));
            Assert.That(copy.ProcessPreview(item, tuning), Is.EqualTo(team.ProcessPreview(item, tuning)));
        }

        [Test]
        public void FirstBiomeFundsEarlyProgressionWithoutElectronics()
        {
            var starter = new[] { "harpoon.reel1", "suit.air1", "fins.fins1", "ship.hull1" };
            foreach (string key in starter)
                Assert.That(new MaterialCost(8,2).Covers(Offer(key).Cost), Is.True, key);

            var expedition = new[] { "ship.hull1", "ship.med1", "ship.aid1", "ship.deep" };
            foreach (string key in expedition)
            {
                var perk = SkillTreeDefinition.Find(key);
                Assert.That(perk.prices.Take(key=="ship.deep" ? 1 : perk.MaxRank)
                    .All(price => price.scrap == 0 && price.electronics == 0), Is.True, key);
            }

            var blueprints = SkillTreeDefinition.Perks.Where(perk => perk.IsUnlock).Select(perk => perk.prices[0]).ToArray();
            Assert.That(blueprints.Sum(price => price.scrap), Is.LessThanOrEqualTo(9));
            Assert.That(blueprints.Sum(price => price.electronics), Is.Zero);
        }

        [Test]
        public void CannotActivateUpgradeWithoutBlueprintEvenWithOrphanedRank()
        {
            team.teamSkills.Add(SkillTreeDefinition.Id(SkillLine.TechVacuumCapacity, 1));
            Assert.That(team.TechRank("vacuum","capacity"), Is.Zero);
            Assert.That(team.TechValue("vacuum","capacity",1), Is.EqualTo(1));
            Assert.Throws<System.InvalidOperationException>(team.Validate);
        }
    }
}
