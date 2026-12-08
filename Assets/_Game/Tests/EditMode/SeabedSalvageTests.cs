using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using Raid.World;
using UnityEngine;

namespace Raid.Tests
{
    public sealed class SeabedSalvageTests
    {
        SeabedSalvageTuning tuning;

        [SetUp] public void SetUp() => tuning = ScriptableObject.CreateInstance<SeabedSalvageTuning>();
        [TearDown] public void TearDown() => UnityEngine.Object.DestroyImmediate(tuning);

        [Test]
        public void TenSeedsProduceBoundedCompleteAndStablePlansWithoutChangingTheReef()
        {
            int[] seeds = { 1, 7919, 424242, 20261202, -1480706813, 17, 104729, 6151, 31337, int.MaxValue };
            foreach (int seed in seeds)
            {
                var layout = ReefLayout.Generate(seed, new ReefLayoutSettings());
                ulong fingerprint = layout.Fingerprint();
                var plan = SeabedSalvagePlan.Generate(seed, 1, layout, tuning);
                Assert.That(layout.Fingerprint(), Is.EqualTo(fingerprint), "The existing coast changed for " + seed);
                Assert.That(plan.Count, Is.InRange(240, 300), "Candidate count for " + seed);
                Assert.That(plan.Select(item => item.stableId).Distinct().Count(), Is.EqualTo(plan.Count));
                Assert.That(plan.Select(item => item.resource).Distinct().Count(), Is.EqualTo(4), "Resource coverage for " + seed);
                Assert.That(plan.All(item => SeabedSalvagePlan.Eligible(layout, tuning, item.position.XZ())));
                Assert.That(plan.All(item => item.scale >= tuning.uniformScale.x && item.scale <= tuning.uniformScale.y));
                var repeat = SeabedSalvagePlan.Generate(seed, 1, layout, tuning);
                Assert.That(repeat.Count, Is.EqualTo(plan.Count));
                for (int i = 0; i < plan.Count; i++)
                {
                    Assert.That(repeat[i].stableId, Is.EqualTo(plan[i].stableId));
                    Assert.That(repeat[i].resource, Is.EqualTo(plan[i].resource));
                    Assert.That(repeat[i].variant, Is.EqualTo(plan[i].variant));
                    Assert.That(repeat[i].position, Is.EqualTo(plan[i].position));
                    Assert.That(repeat[i].yaw, Is.EqualTo(plan[i].yaw));
                    Assert.That(repeat[i].scale, Is.EqualTo(plan[i].scale));
                }
            }
        }

        [Test]
        public void DifferentSeedDoesNotMoveAnExistingStablePoint()
        {
            var first = ReefLayout.Generate(42, new ReefLayoutSettings());
            var second = ReefLayout.Generate(43, new ReefLayoutSettings());
            var a = SeabedSalvagePlan.Generate(42, 1, first, tuning);
            var b = SeabedSalvagePlan.Generate(43, 1, second, tuning);
            Assert.That(a[0].stableId, Is.Not.EqualTo(b[0].stableId));
            Assert.That(a[0].stableId, Does.StartWith("world01.v1:42:1:"));
        }

        [Test]
        public void CollectionCreditsExactlyOneWithoutTouchingCatchOrFeeding()
        {
            var team = new TeamProgress { lifetimeCatch = 71, offeringPoints = 4 };
            var before = team.Treasury;
            Assert.That(team.TryCollectSeabedSalvage("world01.v1:42:1:s:1:2:0", new MaterialCost(0, 1), null, out _));
            Assert.That(team.Treasury, Is.EqualTo(before.Add(new MaterialCost(0, 1))));
            Assert.That(team.teamRevision, Is.EqualTo(1));
            Assert.That(team.lifetimeCatch, Is.EqualTo(71));
            Assert.That(team.offeringPoints, Is.EqualTo(4));
            Assert.That(team.tank, Is.Empty);
            Assert.That(team.cargo, Is.Empty);
            Assert.That(team.TryCollectSeabedSalvage("world01.v1:42:1:s:1:2:0", new MaterialCost(0, 1), null, out _),
                Is.False, "A second collection duplicated the reward");
            Assert.That(team.Treasury, Is.EqualTo(before.Add(new MaterialCost(0, 1))));
            Assert.That(team.teamRevision, Is.EqualTo(1));
        }

        [Test]
        public void FailedWriteAndFullTreasuryLeaveThePileAndWalletUntouched()
        {
            var team = new TeamProgress();
            Assert.That(team.TryCollectSeabedSalvage("failed", new MaterialCost(1), () => false, out var reason), Is.False);
            Assert.That(reason, Does.Contain("осталась"));
            Assert.That(team.collectedSeabedSalvage, Is.Empty);
            Assert.That(team.Treasury.IsEmpty);
            Assert.That(team.teamRevision, Is.Zero);
            team.biomass = int.MaxValue;
            Assert.That(team.TryCollectSeabedSalvage("full", new MaterialCost(1), null, out _), Is.False);
            Assert.That(team.collectedSeabedSalvage, Is.Empty);
            Assert.That(team.biomass, Is.EqualTo(int.MaxValue));
        }

        [Test]
        public void CollectedLedgerSurvivesTheCampaignSave()
        {
            string path = Path.Combine(Path.GetTempPath(), "raid-seabed-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var team = new TeamProgress { worldSeed = 42 };
                Assert.That(team.TryCollectSeabedSalvage("world01.v1:42:1:t:9:4:0", new MaterialCost(0, 0, 0, 1), null, out _));
                TeamSave.Save(path, team);
                var loaded = TeamSave.Load(path);
                Assert.That(loaded.schemaVersion, Is.EqualTo(TeamProgress.CurrentSchema));
                Assert.That(loaded.collectedSeabedSalvage, Is.EqualTo(new[] { "world01.v1:42:1:t:9:4:0" }));
                Assert.That(loaded.electronics, Is.EqualTo(1));
                Assert.That(loaded.TryCollectSeabedSalvage("world01.v1:42:1:t:9:4:0", new MaterialCost(0, 0, 0, 1), null, out _), Is.False);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            }
        }

        [Serializable]
        sealed class Envelope { public string format, payload, sha256; }

        [Test]
        public void SchemaFifteenReceivesAnEmptyLedger()
        {
            var old = new TeamProgress { schemaVersion = 15, collectedSeabedSalvage = null };
            string payload = JsonUtility.ToJson(old);
            string hash;
            using (var sha = SHA256.Create()) hash = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(payload)));
            string document = JsonUtility.ToJson(new Envelope { format = "RAID.TeamProgress", payload = payload, sha256 = hash });
            string path = Path.Combine(Path.GetTempPath(), "raid-seabed-legacy-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(path, document);
                var loaded = TeamSave.Load(path);
                Assert.That(loaded.schemaVersion, Is.EqualTo(17));
                Assert.That(loaded.collectedSeabedSalvage, Is.Not.Null.And.Empty);
                Assert.That(loaded.seabedSalvageSlots, Is.Not.Null.And.Empty);
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Test]
        public void SlotGenerationsRejectStaleRpcAndKeepRespawnState()
        {
            var team = new TeamProgress { worldSeed = 1483736263 };
            var slot = new TeamProgress.SeabedSalvageSlotState
            {
                slotId = "s:1:2:0", generation = 0, resource = SeabedSalvageResource.Chitin,
                variant = 1, position = new Vector3(4, -20, 7), rotation = Quaternion.identity, scale = 1,
                active = true, respawnRemaining = -1
            };
            team.seabedSalvageSlots.Add(slot);
            string oldId = slot.InstanceId(42);
            Assert.That(team.TryCollectSeabedSalvageSlot(slot, oldId, 42, new MaterialCost(0, 1), 135, null, out _));
            Assert.That(slot.active, Is.False);
            Assert.That(slot.respawnRemaining, Is.EqualTo(135));
            Assert.That(team.chitin, Is.EqualTo(1));
            Assert.That(team.TryCollectSeabedSalvageSlot(slot, oldId, 42, new MaterialCost(0, 1), 0, null, out _), Is.False);
            slot.generation = 1;
            slot.active = true;
            slot.respawnRemaining = -1;
            string newId = slot.InstanceId(42);
            Assert.That(newId, Is.Not.EqualTo(oldId));
            Assert.That(team.TryCollectSeabedSalvageSlot(slot, oldId, 42, new MaterialCost(0, 1), 0, null, out _), Is.False);
            Assert.That(team.TryCollectSeabedSalvageSlot(slot, newId, 42, new MaterialCost(0, 1), 120, null, out _));
            Assert.That(team.chitin, Is.EqualTo(2));
            Assert.That(team.PublicView().seabedSalvageSlots, Is.Empty,
                "Placement transforms belong to SyncList, not the periodic team snapshot.");
        }

        [Test]
        public void FailedSlotWriteRestoresActiveStateAndWallet()
        {
            var team = new TeamProgress { worldSeed = 42 };
            var slot = new TeamProgress.SeabedSalvageSlotState
            {
                slotId = "s:1:2:0", generation = 0, resource = SeabedSalvageResource.Biomass,
                variant = 0, rotation = Quaternion.identity, scale = 1, active = true, respawnRemaining = -1
            };
            team.seabedSalvageSlots.Add(slot);
            Assert.That(team.TryCollectSeabedSalvageSlot(slot, slot.InstanceId(42), 42, new MaterialCost(1), 120,
                () => false, out _), Is.False);
            Assert.That(slot.active, Is.True);
            Assert.That(slot.respawnRemaining, Is.EqualTo(-1));
            Assert.That(team.Treasury.IsEmpty);
            Assert.That(team.teamRevision, Is.Zero);
        }

        [Test]
        public void SlotStateAndRespawnTimerSurviveSave()
        {
            string path = Path.Combine(Path.GetTempPath(), "raid-seabed-slot-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var team = new TeamProgress { worldSeed = 42 };
                var slot = new TeamProgress.SeabedSalvageSlotState
                {
                    slotId = "s:1:2:0", generation = 3, resource = SeabedSalvageResource.Electronics,
                    variant = 2, position = new Vector3(1, -20, 2), rotation = Quaternion.Euler(3, 80, 4),
                    scale = 1.1f, active = false, respawnRemaining = 97
                };
                team.seabedSalvageSlots.Add(slot);
                TeamSave.Save(path, team);
                var loaded = TeamSave.Load(path).seabedSalvageSlots[0];
                Assert.That(loaded.generation, Is.EqualTo(3));
                Assert.That(loaded.respawnRemaining, Is.EqualTo(97));
                Assert.That(loaded.position, Is.EqualTo(slot.position));
                Assert.That(loaded.rotation, Is.EqualTo(slot.rotation));
                Assert.That(loaded.InstanceId(42), Does.EndWith(":3"));
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            }
        }
    }
}
