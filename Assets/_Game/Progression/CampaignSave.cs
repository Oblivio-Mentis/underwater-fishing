using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Raid
{
    public enum CampaignSaveState { Missing, Valid, Invalid, IoError, Interrupted }

    public sealed class CampaignSaveChangedException : IOException { }

    // A read-only observation. The menu holds fingerprints, never a mutable TeamProgress.
    public sealed class CampaignSave
    {
        public const int SlotCount = 3;
        const string BackupSuffix = ".bak";
        const string SwitchSuffix = ".campaign-switch";
        const string ArchiveDirectory = "campaign-archives";
        readonly Dictionary<string, string> fingerprints;
        public string Path { get; }
        public CampaignSaveState State { get; }
        public int Depth { get; }
        public DateTime LastSavedUtc { get; }
        public string RecoveryArchive { get; }
        public bool HasArtifacts => fingerprints.Count > 0;
        public bool CanStartNew => State is CampaignSaveState.Valid or CampaignSaveState.Missing or CampaignSaveState.Invalid;

        CampaignSave(string path, CampaignSaveState state, Dictionary<string, string> fingerprints = null,
            string recoveryArchive = null, int depth = 0, DateTime lastSavedUtc = default)
        {
            Path = path;
            State = state;
            this.fingerprints = fingerprints ?? new Dictionary<string, string>(StringComparer.Ordinal);
            RecoveryArchive = recoveryArchive;
            Depth = depth;
            LastSavedUtc = lastSavedUtc;
        }

        public static CampaignSave Inspect(string path, ProgressionTuning tuning = null)
            => Read(path, tuning, out _, out _);

        public static string PathForSlot(string firstSlotPath, int slot)
        {
            if (slot < 1 || slot > SlotCount) throw new ArgumentOutOfRangeException(nameof(slot));
            if (slot == 1) return firstSlotPath;
            string extension = System.IO.Path.GetExtension(firstSlotPath);
            return firstSlotPath.Substring(0, firstSlotPath.Length - extension.Length) + "-slot-" + slot + extension;
        }

        static CampaignSave Read(string path, ProgressionTuning tuning, out TeamProgress progress,
            out Dictionary<string, byte[]> files)
        {
            progress = null;
            files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            try
            {
                path = System.IO.Path.GetFullPath(path);
                var journal = ReadFile(path + SwitchSuffix);
                if (journal != null)
                {
                    string archiveId = Encoding.ASCII.GetString(journal).Split('\n')[0];
                    return new CampaignSave(path, CampaignSaveState.Interrupted,
                        recoveryArchive: Guid.TryParseExact(archiveId, "N", out _) ? ArchiveDirectory + "/" + archiveId : ArchiveDirectory);
                }

                string directory = System.IO.Path.GetDirectoryName(path);
                string activeName = System.IO.Path.GetFileName(path);
                var filesToCapture = files;
                void Capture(string name)
                {
                    byte[] bytes = ReadFile(System.IO.Path.Combine(directory, name));
                    if (bytes != null) filesToCapture.Add(name, bytes);
                }
                var document = ReadFile(path, out var savedAt);
                if (document != null) files.Add(activeName, document);
                Capture(activeName + BackupSuffix);
                string prefix = activeName + ".";
                foreach (string temp in SaveTemps(directory, prefix))
                {
                    string name = System.IO.Path.GetFileName(temp);
                    if (name.Length == prefix.Length + 36 &&
                        Guid.TryParseExact(name.Substring(prefix.Length, 32), "N", out _))
                        Capture(name);
                }

                var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var entry in files) hashes.Add(entry.Key, Fingerprint(entry.Value));
                if (document == null)
                    return new CampaignSave(path, CampaignSaveState.Missing, hashes);
                try
                {
                    using var reader = new StreamReader(new MemoryStream(document), Encoding.UTF8, true);
                    progress = TeamSave.LoadDocument(reader.ReadToEnd(), path, tuning);
                    return new CampaignSave(path, CampaignSaveState.Valid, hashes, depth: progress.expeditionDepth, lastSavedUtc: savedAt);
                }
                catch (InvalidDataException)
                {
                    return new CampaignSave(path, CampaignSaveState.Invalid, hashes);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return new CampaignSave(path, CampaignSaveState.IoError);
            }
        }

        static string[] SaveTemps(string directory, string prefix)
        {
            try { return Directory.GetFiles(directory, prefix + "*.tmp"); }
            catch (DirectoryNotFoundException) { return Array.Empty<string>(); }
        }

        static byte[] ReadFile(string path) => ReadFile(path, out _);

        static byte[] ReadFile(string path, out DateTime lastSavedUtc)
        {
            lastSavedUtc = default;
            try
            {
                using var file = File.OpenRead(path);
                using var bytes = new MemoryStream();
                file.CopyTo(bytes);
                lastSavedUtc = File.GetLastWriteTimeUtc(path);
                return bytes.ToArray();
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        static string Fingerprint(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(bytes));
        }

        public bool Matches(CampaignSave other)
        {
            if (other == null || Path != other.Path || State != other.State || fingerprints.Count != other.fingerprints.Count)
                return false;
            foreach (var entry in fingerprints)
                if (!other.fingerprints.TryGetValue(entry.Key, out string hash) || hash != entry.Value) return false;
            return true;
        }

        public TeamProgress LoadConfirmed(ProgressionTuning tuning = null)
        {
            if (State != CampaignSaveState.Valid) throw new CampaignSaveChangedException();
            using var lease = TeamSave.LockPath(Path);
            ReadConfirmed(tuning, out var progress);
            return progress;
        }

        Dictionary<string, byte[]> ReadConfirmed(ProgressionTuning tuning, out TeamProgress progress)
        {
            var current = Read(Path, tuning, out progress, out var files);
            if (!Matches(current)) throw new CampaignSaveChangedException();
            return files;
        }

        public Replacement PrepareNew(ProgressionTuning tuning = null)
        {
            if (!CanStartNew) throw new CampaignSaveChangedException();
            using var lease = TeamSave.LockPath(Path);
            var files = ReadConfirmed(tuning, out _);
            var directory = System.IO.Path.GetDirectoryName(Path);
            Directory.CreateDirectory(directory);
            var prepared = new Replacement(this, tuning);
            if (files.Count == 0) return prepared;

            var archive = prepared.ArchivePath;
            Directory.CreateDirectory(archive);
            string backupName = System.IO.Path.GetFileName(Path) + BackupSuffix;
            foreach (var entry in files)
            {
                // The backup itself moves into this archive immediately before replacement.
                if (entry.Key == backupName) continue;
                string copy = System.IO.Path.Combine(archive, entry.Key);
                WriteNewFile(copy, entry.Value);
                if (Fingerprint(File.ReadAllBytes(copy)) != fingerprints[entry.Key])
                    throw new IOException("Campaign archive verification failed.");
            }
            return prepared;
        }

        static void WriteNewFile(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        public sealed class Replacement
        {
            readonly CampaignSave expected;
            readonly ProgressionTuning tuning;
            readonly string id = Guid.NewGuid().ToString("N");
            bool committed;

            internal Replacement(CampaignSave expected, ProgressionTuning tuning)
            {
                this.expected = expected;
                this.tuning = tuning;
            }

            internal string ArchivePath => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(expected.Path), ArchiveDirectory, id);

            public void Commit(TeamProgress progress)
            {
                if (committed) throw new InvalidOperationException("The campaign has already been replaced.");
                string active = expected.Path;
                string backup = active + BackupSuffix;
                string staging = active + ".campaign-stage-" + id;
                string journal = active + SwitchSuffix;
                string activeName = System.IO.Path.GetFileName(active);
                string backupName = activeName + BackupSuffix;
                string archivedBackup = System.IO.Path.Combine(ArchivePath, backupName);
                string displaced = System.IO.Path.Combine(ArchivePath, activeName + ".displaced");

                using var lease = TeamSave.LockPath(active);
                var files = expected.ReadConfirmed(tuning, out _);
                bool hasActive = files.ContainsKey(activeName);
                bool hasBackup = files.ContainsKey(backupName);
                bool journalWritten = false;
                bool detached = false;
                string stagedHash = null;
                try
                {
                    TeamSave.Save(staging, progress);
                    TeamSave.Load(staging, tuning);
                    stagedHash = Fingerprint(File.ReadAllBytes(staging));
                    foreach (var entry in expected.fingerprints)
                    {
                        if (entry.Key == backupName) continue;
                        var copy = File.ReadAllBytes(System.IO.Path.Combine(ArchivePath, entry.Key));
                        if (Fingerprint(copy) != entry.Value) throw new IOException("Campaign archive verification failed.");
                    }
                    expected.ReadConfirmed(tuning, out _);
                    if (hasActive || hasBackup)
                    {
                        expected.fingerprints.TryGetValue(activeName, out string oldHash);
                        WriteNewFile(journal, Encoding.ASCII.GetBytes(id + "\n" + oldHash + "\n" + stagedHash));
                        journalWritten = true;
                    }
                    if (hasBackup)
                    {
                        File.Move(backup, archivedBackup);
                        detached = true;
                        if (Fingerprint(File.ReadAllBytes(archivedBackup)) != expected.fingerprints[backupName])
                            throw new IOException("Campaign backup verification failed.");
                    }

                    try
                    {
                        if (hasActive) File.Replace(staging, active, displaced);
                        else File.Move(staging, active);
                    }
                    catch (IOException)
                    {
                        // Some filesystems report an error after carrying out a rename.
                        // Accept it only if the active file contains these exact staged bytes.
                        var actual = ReadFile(active);
                        if (actual == null || Fingerprint(actual) != stagedHash) throw;
                    }
                    if (hasActive && Fingerprint(File.ReadAllBytes(displaced)) != expected.fingerprints[activeName])
                        throw new CampaignSaveChangedException();
                    committed = true;
                }
                finally
                {
                    try
                    {
                        if (hasActive && File.Exists(displaced))
                        {
                            if (committed) File.Delete(displaced);
                            else
                            {
                                var current = ReadFile(active);
                                if (current == null) File.Move(displaced, active);
                                else if (Fingerprint(current) == stagedHash) File.Replace(displaced, active, null);
                                else throw new IOException("Campaign replacement requires recovery.");
                            }
                        }
                        if (detached && !committed) File.Move(archivedBackup, backup);
                        if (journalWritten) File.Delete(journal);
                    }
                    finally
                    {
                        if (File.Exists(staging)) File.Delete(staging);
                    }
                }
            }
        }

        internal static bool HasInterruptedSwitch(string path)
        {
            try { File.GetAttributes(path + SwitchSuffix); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }
    }
}
