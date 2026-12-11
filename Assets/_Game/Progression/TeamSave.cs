using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Raid
{
    public sealed class IncompatibleCampaignException : IOException
    {
        public IncompatibleCampaignException(string path) : base("Unsupported team save rules: " + path) { }
    }

    public static class TeamSave
    {
        [Serializable]
        private sealed class Envelope { public string format, payload, sha256; }

        [Serializable]
        sealed class SaveRules
        {
            public int schemaVersion, tutorialVersion;
            public string rulesetId;
            public ManualFeedingCycle manualCycle;
        }

        public static void Save(string path, TeamProgress progress)
        {
            if (progress == null) throw new ArgumentNullException(nameof(progress));
            progress.Validate();
            string absolute = Path.GetFullPath(path);
            using var lease = LockPath(absolute);
            if (CampaignSave.HasInterruptedSwitch(absolute))
                throw new IOException("An interrupted campaign replacement needs recovery.");
            Directory.CreateDirectory(Path.GetDirectoryName(absolute));
            string payload = JsonUtility.ToJson(progress);
            string document = JsonUtility.ToJson(new Envelope { format = "RAID.TeamProgress", payload = payload, sha256 = Hash(payload) });
            string temp = absolute + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                byte[] bytes = new UTF8Encoding(false).GetBytes(document);
                using (FileStream file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { file.Write(bytes, 0, bytes.Length); file.Flush(true); }
                if (File.Exists(absolute)) File.Replace(temp, absolute, absolute + ".bak");
                else File.Move(temp, absolute);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        /// <summary>Missing/corrupt/unsupported saves throw; callers must explicitly choose recovery or a new team.</summary>
        public static TeamProgress Load(string path, ProgressionTuning tuning=null)
            {
                using var lease = LockPath(Path.GetFullPath(path));
                var progress = LoadDocument(File.ReadAllText(path, Encoding.UTF8), path, tuning);
                if (progress.inventoryNormalized) Save(path,progress);
                return progress;
            }

        internal static TeamProgress LoadDocument(string document, string path, ProgressionTuning tuning)
        {
            try
            {
                Envelope envelope = JsonUtility.FromJson<Envelope>(document);
                if (envelope == null || envelope.format != "RAID.TeamProgress" || string.IsNullOrEmpty(envelope.payload) ||
                    !string.Equals(envelope.sha256, Hash(envelope.payload), StringComparison.Ordinal))
                    throw new InvalidDataException("Save format or checksum mismatch.");
                var rules = JsonUtility.FromJson<SaveRules>(envelope.payload);
                if (rules == null || rules.schemaVersion <= 0) throw new InvalidDataException("Missing team save schema.");
                if (rules.schemaVersion != TeamProgress.CurrentSchema || rules.rulesetId != TeamProgress.CurrentRuleset ||
                    rules.tutorialVersion != TeamProgress.CurrentTutorialVersion)
                    throw new IncompatibleCampaignException(path);
                if (rules.manualCycle.cycleId <= 0) throw new InvalidDataException("Missing manual feeding cycle.");
                TeamProgress progress = JsonUtility.FromJson<TeamProgress>(envelope.payload);
                if (progress == null) throw new InvalidDataException("Missing team progress.");
                // Unity's inline serialization materializes an absent class as an empty object.
                if(progress.ongoingDefense is {seed:0,budget:0,appetite:0,spent:0,lost:0} idle &&
                    (idle.inTransit==null || idle.inTransit.Count==0))progress.ongoingDefense=null;
                // A server restart ends both transient grips. Prefer the actual saved link;
                // if its pocket was reused, the rack holds the same paid serial and manifest.
                if (progress.rigs!=null && progress.players!=null)
                    foreach (var rig in progress.rigs)
                        if (rig?.NetOpen==true)
                        {
                            if (!progress.CloseNetPair(rig,false,rig.position,()=>true))
                                throw new InvalidDataException("Unable to recover open net.");
                        }
                if (progress.players != null)
                    foreach (var member in progress.players)
                    {
                        member?.skills?.RemoveAll(SkillTreeDefinition.IsRetiredMagnet);
                        if (member?.starter.HasBoughtUpgrade == true) progress.manualCycle.firstQuotaUnlocked = true;
                    }
                progress.NormalizeEquipmentSlots();
                progress.Validate();
                return progress;
            }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException || error is InvalidDataException || error is OverflowException)
            { throw new InvalidDataException("Team save is corrupt or unsupported; original preserved: " + path, error); }
        }

        internal static IDisposable LockPath(string path)
        {
            string key = Path.DirectorySeparatorChar == '\\' ? path.ToUpperInvariant() : path;
            string name = Hash(key).Replace('/', '_').Replace('+', '-');
            return new SaveLease(new Mutex(false, "Raid.TeamSave." + name));
        }

        // A server owns its save for the entire session. Regular saves take the
        // same reentrant lock so another process cannot overwrite that campaign.
        public static IDisposable ReserveForSession(string path)
        {
            string absolute = Path.GetFullPath(path);
            var lease = LockPath(absolute);
            try
            {
                if (CampaignSave.HasInterruptedSwitch(absolute))
                    throw new IOException("An interrupted campaign replacement needs recovery.");
                return lease;
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }

        sealed class SaveLease : IDisposable
        {
            readonly Mutex mutex;

            internal SaveLease(Mutex mutex)
            {
                this.mutex = mutex;
                try
                {
                    if (!mutex.WaitOne(0)) throw new IOException("The campaign save is in use.");
                }
                catch (AbandonedMutexException) { } // The OS assigned the abandoned lock to this caller.
                catch
                {
                    mutex.Dispose();
                    throw;
                }
            }

            public void Dispose()
            {
                mutex.ReleaseMutex();
                mutex.Dispose();
            }
        }

        private static string Hash(string payload)
        {
            using (SHA256 sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(payload)));
        }
    }
}
