using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Raid
{
    public static class TeamSave
    {
        [Serializable]
        private sealed class Envelope { public string format, payload, sha256; }

        const int Schema10PocketCount = 8;

        [Serializable]
        sealed class LegacyTeamV6 { public LegacyPlayerV6[] players; }
        [Serializable]
        sealed class LegacyPlayerV6 { public string key; public TechSlot[] techSlots; }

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
            => LoadDocument(File.ReadAllText(path, Encoding.UTF8), path, tuning);

        internal static TeamProgress LoadDocument(string document, string path, ProgressionTuning tuning)
        {
            try
            {
                Envelope envelope = JsonUtility.FromJson<Envelope>(document);
                if (envelope == null || envelope.format != "RAID.TeamProgress" || string.IsNullOrEmpty(envelope.payload) ||
                    !string.Equals(envelope.sha256, Hash(envelope.payload), StringComparison.Ordinal))
                    throw new InvalidDataException("Save format or checksum mismatch.");
                TeamProgress progress = JsonUtility.FromJson<TeamProgress>(envelope.payload);
                if (progress == null) throw new InvalidDataException("Missing team progress.");
                if(progress.schemaVersion==4)
                {
                    progress.techPurchases=new System.Collections.Generic.List<TechPurchase>();
                    progress.rigs=new System.Collections.Generic.List<TechRig>();
                    progress.schemaVersion=5;
                }
                if(progress.schemaVersion==5)
                {
                    if(progress.players!=null)
                        foreach(var crew in progress.players)if(crew!=null)crew.pocketStacks=new TechSlot[Schema10PocketCount];
                    progress.schemaVersion=9;
                }
                else if(progress.schemaVersion==6)
                {
                    MigrateV6Pockets(progress,envelope.payload);
                    progress.schemaVersion=9;
                }
                if(progress.schemaVersion==7)progress.schemaVersion=9;
                if(progress.schemaVersion==8)progress.schemaVersion=9;
                if (progress.schemaVersion == 9)
                {
                    if ((progress.techPurchases?.Count ?? 0) > 0 || (progress.teamSkills?.Count ?? 0) > 0 ||
                        (progress.players != null && progress.players.Exists(player => player?.skills?.Count > 0)))
                        throw new InvalidDataException("This expedition has purchases from the old skill tree. Its original save needs an explicit V6 migration.");
                    if (progress.players == null) throw new InvalidDataException("Missing crew in schema 9.");
                    foreach (var player in progress.players)
                    {
                        if (player?.pocketStacks?.Length == 7) Array.Resize(ref player.pocketStacks, Schema10PocketCount);
                    }
                    progress.schemaVersion = 10;
                }
                if (progress.schemaVersion == 10)
                {
                    if (progress.players == null) throw new InvalidDataException("Missing crew in schema 10.");
                    foreach (var player in progress.players)
                    {
                        if (player?.pocketStacks?.Length != Schema10PocketCount)
                            throw new InvalidDataException("Invalid pocket count in schema 10.");
                        // Keep every item on its original number key. The freed second slot starts empty.
                        var pockets = new TechSlot[TechSlot.PocketCount];
                        Array.Copy(player.pocketStacks, 0, pockets, 1, Schema10PocketCount);
                        player.pocketStacks = pockets;
                    }
                    progress.schemaVersion = 11;
                }
                if (progress.schemaVersion == 11)
                {
                    progress.MigrateProcessing();
                    progress.schemaVersion = 12;
                }
                if (progress.schemaVersion == 12)
                {
                    progress.tutorialCampaignId = Guid.NewGuid().ToString("N");
                    progress.shipOnboardingReleased = progress.firstFeedingClockStarted = progress.migratedOnboarding = true;
                    if (progress.players==null) throw new InvalidDataException("Missing crew in schema 12.");
                    foreach (var member in progress.players)
                    {
                        if (member==null) throw new InvalidDataException("Missing crew member in schema 12.");
                        member.tutorialSteps = new System.Collections.Generic.List<string>();
                        member.optionalTutorial = true;
                    }
                    progress.schemaVersion = 13;
                }
                if (progress.schemaVersion == 13)
                {
                    progress.r2Tutorial = !progress.migratedOnboarding && !progress.firstFeedingClockStarted &&
                        progress.dayElapsed <= 0 && progress.gamePhase == GameCyclePhase.Day && progress.feedingCycle == 0 &&
                        !(progress.ongoingDefense?.budget > 0);
                    if (progress.r2Tutorial)
                    {
                        if (progress.players == null || progress.cargo == null || progress.tank == null || progress.deliveredIds == null)
                            throw new InvalidDataException("Incomplete catch records in schema 13.");
                        progress.RestoreFirstDiveCatchHistory();
                        foreach (var member in progress.players)
                            if (member?.tutorialSteps != null && !member.tutorialSteps.Contains("practice.delivery2"))
                                member.tutorialSteps.Remove("practice.return");
                    }
                    else
                    {
                        progress.shipOnboardingReleased = progress.firstFeedingClockStarted = progress.migratedOnboarding = true;
                    }
                    progress.schemaVersion = 14;
                }
                if (progress.schemaVersion == 14)
                {
                    if (progress.r2Tutorial)
                    {
                        bool readFeedPipe = progress.players?.Exists(p =>
                            p?.tutorialSteps?.Contains("tour.feedpipe") == true) == true;
                        bool successfulHistory = progress.feedingHistory?.Exists(entry =>
                            entry.requiredFood > 0 && entry.actualFed >= entry.requiredFood) == true;
                        bool completed = readFeedPipe || successfulHistory ||
                            progress.tutorialFed && (!progress.tutorialFeedingClock || progress.gamePhase != GameCyclePhase.Feeding);
                        if (completed || progress.feedingHistory?.Count > 0)
                        {
                            progress.tutorialFed = completed;
                            progress.ResolveTutorialFeedingAttempt();
                        }
                        else if (progress.gamePhase == GameCyclePhase.Feeding)
                        {
                            progress.tutorialExtendedWindow = progress.tutorialFeedingClock &&
                                (progress.tutorialSeaEvacuating || progress.feedingStartRemaining > (tuning?.feeding?.feedingStartSeconds ?? 45f));
                            // Schema 14 marked the lesson as fed when dispatch was accepted.
                            progress.tutorialFed = false;
                        }
                    }
                    progress.schemaVersion = 15;
                }
                if (progress.schemaVersion == 15)
                {
                    progress.collectedSeabedSalvage = new System.Collections.Generic.List<string>();
                    progress.schemaVersion = 16;
                }
                if (progress.schemaVersion == 16)
                {
                    progress.seabedSalvageSlots = new System.Collections.Generic.List<TeamProgress.SeabedSalvageSlotState>();
                    progress.schemaVersion = 17;
                }
                // Unity's inline serialization materializes an absent class as an empty object.
                if(progress.ongoingDefense is {seed:0,budget:0,appetite:0,spent:0,lost:0} idle &&
                    (idle.inTransit==null || idle.inTransit.Count==0))progress.ongoingDefense=null;
                progress.Validate();
                progress.ApplyFeedingMinimumOnLoad(tuning);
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

        static void MigrateV6Pockets(TeamProgress progress,string payload)
        {
            var legacy=JsonUtility.FromJson<LegacyTeamV6>(payload);
            if(progress.players==null || legacy?.players?.Length!=progress.players.Count)
                throw new InvalidDataException("Missing crew inventory in schema 6.");
            for(int i=0;i<progress.players.Count;i++)
            {
                var player=progress.players[i];
                var previous=legacy.players[i];
                if(player==null || previous==null || previous.key!=player.key || previous.techSlots?.Length!=4)
                    throw new InvalidDataException("Invalid schema 6 equipment slots.");
                player.pocketStacks=new TechSlot[Schema10PocketCount];
                Array.Copy(previous.techSlots,player.pocketStacks,previous.techSlots.Length);
            }
        }

        private static string Hash(string payload)
        {
            using (SHA256 sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(payload)));
        }
    }
}
