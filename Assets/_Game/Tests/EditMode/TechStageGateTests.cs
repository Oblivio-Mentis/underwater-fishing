using NUnit.Framework;

namespace Raid.Tests
{
    public sealed class TechStageGateTests
    {
        [Test]
        public void MonsterTrapRequiresDecoyAndTowBeforeAutomation()
        {
            var team = new TeamProgress { Treasury = new MaterialCost(9000,9000,9000,9000) };
            Assert.That(team.TryBuyTech("cage","bait"), Is.False);
            Assert.That(team.TryBuyTech("cage","unlock"), Is.True);
            Assert.That(team.TryBuyTech("cage","bait"), Is.True);
            Assert.That(team.TryBuyTech("cage","compact"), Is.False);
            for (int i = 0; i < 5; i++) Assert.That(team.TryBuyTech("cage","reinforced"), Is.True);
            Assert.That(team.TryBuyTech("cage","delivery"), Is.False);
            Assert.That(team.TryBuyTech("cage","compact"), Is.True);
            Assert.That(team.TryBuyTech("cage","auto"), Is.False);
            Assert.That(team.TryBuyTech("cage","delivery"), Is.True);
            Assert.That(team.TryBuyTech("cage","auto"), Is.True);
            Assert.That(team.rigs, Is.Empty);
        }
    }
}
