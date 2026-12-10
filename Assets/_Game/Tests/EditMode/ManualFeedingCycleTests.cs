using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace Raid.Tests
{
    public sealed class ManualFeedingCycleTests
    {
        ProgressionTuning tuning;

        [SetUp]
        public void SetUp() => tuning = ScriptableObject.CreateInstance<ProgressionTuning>();

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(tuning);

        [TestCase(1, 1, 2)]
        [TestCase(2, 2, 3)]
        [TestCase(3, 3, 5)]
        [TestCase(4, 4, 6)]
        public void CrewDeterminesTheCurrentQuota(int crew, int firstQuota, int secondQuota)
        {
            var cycle = new TeamProgress(tuning).manualCycle;
            cycle.SetCrew(1, tuning);
            cycle.SetCrew(crew, tuning);
            Assert.That(cycle.requiredFish, Is.EqualTo(firstQuota));
            Assert.That(cycle.remainingSeconds, Is.EqualTo(420));
            cycle.started = true;
            Assert.That(cycle.TryFeed(cycle.cycleId, 20), Is.EqualTo(firstQuota));
            Assert.That(cycle.remainingSeconds, Is.EqualTo(420));
            Assert.That(cycle.TryFeed(cycle.cycleId, 1), Is.Zero);
            Assert.That(cycle.CanClose, Is.False);
            cycle.remainingSeconds = 0;
            cycle.Next(0, crew, tuning);
            Assert.That(cycle.requiredFish, Is.EqualTo(secondQuota));
            Assert.That(cycle.krakenAngry, Is.False);
            Assert.That(cycle.TryFeed(cycle.cycleId - 1, 1), Is.Zero);
        }

        [TestCase(4, 0, 0, 1, false)]
        [TestCase(1, 3, 0, 1, true)]
        [TestCase(0, 0, 4, 1, true)]
        [TestCase(1, 1, 0, 0, true)]
        public void DeadlineUsesRealOpportunityAndCalmsKrakenOnNextSuccess(
            int fed, int processed, int available, int nextTier, bool angry)
        {
            var cycle = new TeamProgress(tuning).manualCycle;
            cycle.SetCrew(4, tuning);
            cycle.started = true;
            Assert.That(cycle.TryFeed(cycle.cycleId, fed), Is.EqualTo(fed));
            cycle.processedFishThisCycle = processed;
            cycle.remainingSeconds = 0;
            cycle.Next(available, 2, tuning);
            Assert.That(cycle.quotaTier, Is.EqualTo(nextTier));
            Assert.That(cycle.crewSizeAtStart, Is.EqualTo(2));
            Assert.That(cycle.krakenAngry, Is.EqualTo(angry));
            Assert.That(cycle.processedFishThisCycle, Is.Zero);
            Assert.That(cycle.remainingSeconds, Is.EqualTo(420));
            Assert.That(cycle.CanClose, Is.False);
            Assert.Throws<InvalidOperationException>(() => cycle.Next(available, 2, tuning));
            cycle.remainingSeconds = 213.75;
            cycle.TryFeed(cycle.cycleId, cycle.requiredFish);
            Assert.That(cycle.satisfied, Is.True);
            Assert.That(cycle.krakenAngry, Is.False);
            Assert.That(cycle.remainingSeconds, Is.EqualTo(213.75));
        }

        [Test]
        public void SaveRestoresCycleWithoutResettlingItsDeadline()
        {
            string path = Path.Combine(Path.GetTempPath(), $"raid-cycle-{Guid.NewGuid():N}.json");
            try
            {
                var team = new TeamProgress(tuning);
                team.manualCycle.started = true;
                team.manualCycle.remainingSeconds = 0;
                team.manualCycle.Next(0, 3, tuning);
                team.manualCycle.remainingSeconds = 181.125;
                TeamSave.Save(path, team);
                var restored = TeamSave.Load(path, tuning).PublicView().manualCycle;
                Assert.That(restored.cycleId, Is.EqualTo(2));
                Assert.That(restored.lastCompletedCycleId, Is.EqualTo(1));
                Assert.That(restored.requiredFish, Is.EqualTo(3));
                Assert.That(restored.krakenAngry, Is.True);
                Assert.That(restored.remainingSeconds, Is.EqualTo(181.125));
                Assert.That(restored.CanClose, Is.False);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void PreviousSchemaIsRecognizedWithoutWritingIt()
        {
            string path = Path.Combine(Path.GetTempPath(), $"raid-legacy-{Guid.NewGuid():N}.json");
            const string payload = "{\"schemaVersion\":17}";
            using var sha = SHA256.Create();
            string checksum = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(payload)));
            string document = JsonUtility.ToJson(new Envelope { payload = payload, sha256 = checksum });
            try
            {
                File.WriteAllText(path, document);
                var inspected = CampaignSave.Inspect(path);
                Assert.That(inspected.State, Is.EqualTo(CampaignSaveState.Legacy));
                Assert.That(inspected.CanStartNew, Is.True);
                Assert.Throws<CampaignSaveChangedException>(() => inspected.LoadConfirmed());
                Assert.Throws<IncompatibleCampaignException>(() => TeamSave.Load(path));
                Assert.That(File.ReadAllText(path), Is.EqualTo(document));
                Assert.That(File.Exists(path + ".bak"), Is.False);
            }
            finally { File.Delete(path); }
        }

        [Serializable]
        sealed class Envelope
        {
            public string format = "RAID.TeamProgress";
            public string payload, sha256;
        }
    }
}
