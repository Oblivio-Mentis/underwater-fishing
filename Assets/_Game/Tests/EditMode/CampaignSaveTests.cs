using System;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Raid.Tests
{
    public sealed class CampaignSaveTests
    {
        string directory, active, backup, archives;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "raid-campaign-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            active = Path.Combine(directory, "team.json");
            backup = active + ".bak";
            archives = Path.Combine(directory, "campaign-archives");
        }

        [TearDown]
        public void TearDown() => Directory.Delete(directory, true);

        static TeamProgress Progress(int seed) => new() { worldSeed = seed };

        [Test]
        public void ThreeSlotsUseIndependentFilesAndKeepTheLegacyFirstPath()
        {
            Assert.That(CampaignSave.PathForSlot(active, 1), Is.EqualTo(active));
            string second = CampaignSave.PathForSlot(active, 2);
            string third = CampaignSave.PathForSlot(active, 3);
            Assert.That(Path.GetFileName(second), Is.EqualTo("team-slot-2.json"));
            Assert.That(Path.GetFileName(third), Is.EqualTo("team-slot-3.json"));
            Assert.Throws<ArgumentOutOfRangeException>(() => CampaignSave.PathForSlot(active, 4));
            TeamSave.Save(active, Progress(21));
            TeamSave.Save(second, Progress(22));
            TeamSave.Save(third, Progress(23));
            var firstSnapshot = CampaignSave.Inspect(active);
            var thirdSnapshot = CampaignSave.Inspect(third);

            CampaignSave.Inspect(second).PrepareNew().Commit(Progress(42));
            Assert.That(firstSnapshot.Matches(CampaignSave.Inspect(active)), Is.True);
            Assert.That(thirdSnapshot.Matches(CampaignSave.Inspect(third)), Is.True);
            Assert.That(TeamSave.Load(second).worldSeed, Is.EqualTo(42));
        }

        [Test]
        public void MissingProfileDoesNotCreateAnythingUntilCommit()
        {
            var observed = CampaignSave.Inspect(active);
            Assert.That(observed.State, Is.EqualTo(CampaignSaveState.Missing));
            Assert.That(observed.HasArtifacts, Is.False);
            var newGame = observed.PrepareNew();
            Assert.That(Directory.GetFileSystemEntries(directory), Is.Empty);
            newGame.Commit(Progress(74));
            Assert.That(CampaignSave.Inspect(active).LoadConfirmed().worldSeed, Is.EqualTo(74));
            Assert.That(File.Exists(backup), Is.False);
        }

        [Test]
        public void InspectionAndLoadingKeepOriginalBytesAndTimestamps()
        {
            TeamSave.Save(active, Progress(31));
            var progress = Progress(32);
            progress.biomass = 42;
            progress.chitin = 37;
            TeamSave.Save(active, progress);
            byte[] activeBytes = File.ReadAllBytes(active), backupBytes = File.ReadAllBytes(backup);
            var activeWrite = File.GetLastWriteTimeUtc(active);
            var backupWrite = File.GetLastWriteTimeUtc(backup);

            var observed = CampaignSave.Inspect(active);
            Assert.That(observed.State, Is.EqualTo(CampaignSaveState.Valid));
            Assert.That(observed.HasArtifacts, Is.True);
            Assert.That(observed.Depth, Is.EqualTo(1));
            Assert.That(observed.LastSavedUtc, Is.EqualTo(activeWrite));
            var loaded = observed.LoadConfirmed();
            Assert.That((loaded.worldSeed, loaded.biomass, loaded.chitin), Is.EqualTo((32, 42, 37)));
            Assert.That(File.ReadAllBytes(active), Is.EqualTo(activeBytes));
            Assert.That(File.ReadAllBytes(backup), Is.EqualTo(backupBytes));
            Assert.That(File.GetLastWriteTimeUtc(active), Is.EqualTo(activeWrite));
            Assert.That(File.GetLastWriteTimeUtc(backup), Is.EqualTo(backupWrite));
        }

        [Test]
        public void ARunningServerReservesTheActiveSaveForItsOwnThread()
        {
            TeamSave.Save(active, Progress(31));
            using (TeamSave.ReserveForSession(active))
            {
                var contender = Task.Run(() => TryReserve(active));
                Assert.That(contender.GetAwaiter().GetResult(), Is.False);
                TeamSave.Save(active, Progress(32));
            }
            Assert.That(Task.Run(() => TryReserve(active)).GetAwaiter().GetResult(), Is.True);
            Assert.That(TeamSave.Load(active).worldSeed, Is.EqualTo(32));
        }

        static bool TryReserve(string path)
        {
            try { using var lease = TeamSave.ReserveForSession(path); return true; }
            catch (IOException) { return false; }
        }

        [Test]
        public void UnreadablePathAndChecksumMismatchDisableContinuation()
        {
            Directory.CreateDirectory(active);
            Assert.That(CampaignSave.Inspect(active).State, Is.EqualTo(CampaignSaveState.IoError));
            Directory.Delete(active);
            TeamSave.Save(active, Progress(1234));
            File.WriteAllText(active, File.ReadAllText(active).Replace("1234", "5678"));
            Assert.That(CampaignSave.Inspect(active).State, Is.EqualTo(CampaignSaveState.Invalid));
        }

        [Test]
        public void AChangeAfterConfirmationPreventsLoadingOrReplacing()
        {
            TeamSave.Save(active, Progress(31));
            var observed = CampaignSave.Inspect(active);
            var prepared = observed.PrepareNew();
            TeamSave.Save(active, Progress(32));

            Assert.Throws<CampaignSaveChangedException>(() => observed.LoadConfirmed());
            Assert.Throws<CampaignSaveChangedException>(() => prepared.Commit(Progress(33)));
            Assert.That(TeamSave.Load(active).worldSeed, Is.EqualTo(32));
            Assert.That(TeamSave.Load(backup).worldSeed, Is.EqualTo(31));
        }

        [Test]
        public void CancelBeforeCommitKeepsBothFilesAndAllowsAnotherAttempt()
        {
            TeamSave.Save(active, Progress(31));
            TeamSave.Save(active, Progress(32));
            var selected = CampaignSave.Inspect(active);
            var before = File.GetLastWriteTimeUtc(active);
            selected.PrepareNew();
            Assert.That(selected.Matches(CampaignSave.Inspect(active)), Is.True);
            Assert.That(File.GetLastWriteTimeUtc(active), Is.EqualTo(before));
            Assert.That(selected.LoadConfirmed().worldSeed, Is.EqualTo(32));
            selected.PrepareNew().Commit(Progress(33));
            Assert.That(TeamSave.Load(active).worldSeed, Is.EqualTo(33));
        }

        [Test]
        public void ConsecutiveNewGamesKeepBothPreviousGenerations()
        {
            TeamSave.Save(active, Progress(21));
            TeamSave.Save(active, Progress(22));
            byte[] previous = File.ReadAllBytes(active), previousBackup = File.ReadAllBytes(backup);
            CampaignSave.Inspect(active).PrepareNew().Commit(Progress(41));
            string first = Directory.GetDirectories(archives)[0];
            Assert.That(File.ReadAllBytes(Path.Combine(first, "team.json")), Is.EqualTo(previous));
            Assert.That(File.ReadAllBytes(Path.Combine(first, "team.json.bak")), Is.EqualTo(previousBackup));
            Assert.That(File.Exists(backup), Is.False);

            TeamSave.Save(active, Progress(42));
            Assert.That(TeamSave.Load(backup).worldSeed, Is.EqualTo(41));
            CampaignSave.Inspect(active).PrepareNew().Commit(Progress(81));
            Assert.That(Directory.GetDirectories(archives), Has.Length.EqualTo(2));
            Assert.That(File.ReadAllBytes(Path.Combine(first, "team.json")), Is.EqualTo(previous));
            Assert.That(File.Exists(backup), Is.False);
            Assert.That(TeamSave.Load(active).worldSeed, Is.EqualTo(81));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void InvalidActiveAndBackupOnlyAreNeverContinued(bool hasActive)
        {
            byte[] broken = { 0x7b, 0x80, 0x7d };
            if (hasActive) File.WriteAllBytes(active, broken);
            TeamSave.Save(backup, Progress(15));
            byte[] backupBytes = File.ReadAllBytes(backup);
            var observed = CampaignSave.Inspect(active);
            Assert.That(observed.State, Is.EqualTo(hasActive ? CampaignSaveState.Invalid : CampaignSaveState.Missing));
            Assert.That(observed.HasArtifacts, Is.True);
            Assert.Throws<CampaignSaveChangedException>(() => observed.LoadConfirmed());
            observed.PrepareNew().Commit(Progress(78));
            string archive = Directory.GetDirectories(archives)[0];
            if (hasActive) Assert.That(File.ReadAllBytes(Path.Combine(archive, "team.json")), Is.EqualTo(broken));
            Assert.That(File.ReadAllBytes(Path.Combine(archive, "team.json.bak")), Is.EqualTo(backupBytes));
            Assert.That(TeamSave.Load(active).worldSeed, Is.EqualTo(78));
        }

        [Test]
        public void SaveTempIsAnArtifactAndIsArchived()
        {
            string temp = active + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, "partial previous write");
            var observed = CampaignSave.Inspect(active);
            Assert.That(observed.State, Is.EqualTo(CampaignSaveState.Missing));
            Assert.That(observed.HasArtifacts, Is.True);
            observed.PrepareNew().Commit(Progress(78));
            string archive = Directory.GetDirectories(archives)[0];
            Assert.That(File.ReadAllBytes(Path.Combine(archive, Path.GetFileName(temp))), Is.EqualTo(File.ReadAllBytes(temp)));
        }

        [Test]
        public void ArchiveFailureLeavesActiveAndBackupUnchanged()
        {
            TeamSave.Save(active, Progress(21));
            TeamSave.Save(active, Progress(22));
            File.WriteAllText(archives, "obstruct archive directory");
            var observed = CampaignSave.Inspect(active);
            Assert.That(() => observed.PrepareNew(), Throws.InstanceOf<IOException>());
            Assert.That(observed.Matches(CampaignSave.Inspect(active)), Is.True);
        }

        [Test]
        public void InvalidStagedProgressLeavesActiveAndBackupUnchanged()
        {
            TeamSave.Save(active, Progress(21));
            TeamSave.Save(active, Progress(22));
            var observed = CampaignSave.Inspect(active);
            var prepared = observed.PrepareNew();
            var invalid = Progress(98);
            invalid.schemaVersion = int.MaxValue;
            Assert.Throws<InvalidOperationException>(() => prepared.Commit(invalid));
            Assert.That(observed.Matches(CampaignSave.Inspect(active)), Is.True);
            Assert.That(File.Exists(active + ".campaign-switch"), Is.False);
        }

        [Test]
        public void ReplacementFailureRestoresBackupAndCanBeRetried()
        {
            if (Path.DirectorySeparatorChar != '\\') Assert.Ignore("Windows share modes are required.");
            TeamSave.Save(active, Progress(21));
            TeamSave.Save(active, Progress(22));
            var observed = CampaignSave.Inspect(active);
            var prepared = observed.PrepareNew();
            using (var locked = File.Open(active, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.That(() => prepared.Commit(Progress(33)), Throws.InstanceOf<IOException>());
            Assert.That(observed.Matches(CampaignSave.Inspect(active)), Is.True);
            Assert.That(File.Exists(active + ".campaign-switch"), Is.False);
            prepared.Commit(Progress(33));
            Assert.That(TeamSave.Load(active).worldSeed, Is.EqualTo(33));
        }

        [Test]
        public void InterruptedSwitchIsReportedAndBlocksOrdinaryWrites()
        {
            TeamSave.Save(active, Progress(21));
            TeamSave.Save(active, Progress(22));
            var id = Guid.NewGuid().ToString("N");
            var archive = Directory.CreateDirectory(Path.Combine(archives, id)).FullName;
            File.Copy(active, Path.Combine(archive, "team.json"));
            File.Move(backup, Path.Combine(archive, "team.json.bak"));
            File.WriteAllText(active + ".campaign-switch", id);

            var observed = CampaignSave.Inspect(active);
            Assert.That(observed.State, Is.EqualTo(CampaignSaveState.Interrupted));
            Assert.That(observed.RecoveryArchive, Is.EqualTo("campaign-archives/" + id));
            Assert.That(() => TeamSave.Save(active, Progress(33)), Throws.InstanceOf<IOException>());
            Assert.That(TeamSave.Load(active).worldSeed, Is.EqualTo(22));
            Assert.That(TeamSave.Load(Path.Combine(archive, "team.json.bak")).worldSeed, Is.EqualTo(21));
        }
    }
}
