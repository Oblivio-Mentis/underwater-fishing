using System.Linq;
using NUnit.Framework;

namespace Raid.Tests
{
    public sealed class TutorialHaulTests
    {
        static CatchItem Fish(long id, int food = 1, params string[] owners) =>
            new CatchItem(id, 1, 0, food, 1, 1) { caughtBy = owners };

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void SharedShipmentsRetainExactlyTwoDistinctPersonalReceipts(int divers)
        {
            var team = new TeamProgress();
            for (int i = 0; i < divers; i++)
            {
                var player = team.RegisterPlayer("diver" + i);
                Assert.IsTrue(player.RecordFirstDiveCatch(i * 3 + 1));
                Assert.IsFalse(player.RecordFirstDiveCatch(i * 3 + 1));
                Assert.IsFalse(player.RecordFirstDiveDelivery(i * 3 + 2));
                Assert.IsTrue(player.RecordFirstDiveCatch(i * 3 + 2));
                // First fish was dropped. Its replacement still belongs to the collector.
                Assert.IsTrue(player.RecordFirstDiveCatch(i * 3 + 3));
            }
            for (int i = divers - 1; i >= 0; i--)
            {
                foreach (var owner in team.players)
                {
                    bool mine = owner.key == "diver" + i;
                    Assert.AreEqual(mine, owner.RecordFirstDiveDelivery(i * 3 + 3));
                    Assert.AreEqual(mine, owner.RecordFirstDiveDelivery(i * 3 + 2));
                    Assert.IsFalse(owner.RecordFirstDiveDelivery(i * 3 + 2));
                }
            }
            Assert.AreEqual(divers * 2, team.players.SelectMany(p => p.firstDiveDeliveredIds).Distinct().Count());
            Assert.IsTrue(team.players.All(p => p.tutorialSteps.Count(s => s == "practice.delivery2") == 1));
        }

        [Test] public void PartialMigrationUsesConfirmedStockAndUnambiguousOwnership()
        {
            var team = new TeamProgress();
            var a = team.RegisterPlayer("a");
            var b = team.RegisterPlayer("b");
            a.tutorialSteps.Add("practice.process");
            team.tank.Add(Fish(1, 1, "a"));
            team.tank.Add(Fish(2, 1, "a", "b"));
            team.tank.Add(Fish(3)); // No evidence of who landed it.
            team.cargo.Add(Fish(4, 1, "a"));
            team.deliveredIds.AddRange(new long[] {1, 2, 3});
            team.RestoreFirstDiveCatchHistory();
            team.RestoreFirstDiveCatchHistory();
            CollectionAssert.AreEquivalent(new long[] {1,4}, a.firstDiveCatchIds);
            CollectionAssert.AreEqual(new long[] {1}, a.firstDiveDeliveredIds);
            CollectionAssert.Contains(a.tutorialSteps, "practice.process");
            Assert.IsEmpty(b.firstDiveCatchIds);
            Assert.IsFalse(a.tutorialSteps.Contains("practice.delivery2"));
        }

        [Test] public void OnlyFreshAvailableDeliveriesMeetTheLiveFoodRule()
        {
            var team = new TeamProgress { firstFeedingClockStarted = true, gameCycleVersion = 2, cycleRequiredFood = 400 };
            team.tank.Add(Fish(1, 8)); // old stock
            team.cargo.Add(Fish(2, 8)); // incoming
            team.secondDiveCatchIds.Add(2);
            team.secondDiveDeliveredIds.AddRange(new long[] {3,4,5});
            team.tank.Add(Fish(3, 1));
            team.tank.Add(Fish(4, 2));
            Assert.IsFalse(team.SecondDiveFoodReady(null));
            var last = Fish(5, 2);
            team.tank.Add(last);
            Assert.IsTrue(team.SecondDiveFoodReady(null));
            last.dispatchCommitted = true;
            Assert.IsFalse(team.SecondDiveFoodReady(null));
            last.dispatchCommitted = false;
            team.cycleRequiredFood = 500;
            Assert.IsTrue(team.SecondDiveFoodReady(null));
            team.tank.Remove(last);
            Assert.IsFalse(team.SecondDiveFoodReady(null));
        }
    }
}

