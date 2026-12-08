#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using Raid.World;
using UnityEngine;

namespace Raid
{
    public sealed class SeabedSalvagePeerTrial : MonoBehaviour
    {
        string output;
        int peer, expected;
        bool late;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Attach()
        {
            string output = Arg("-raid-seabed-trial");
            if (string.IsNullOrEmpty(output)) return;
            var root = new GameObject("WORLD-01 LAN acceptance");
            DontDestroyOnLoad(root);
            root.AddComponent<SeabedSalvagePeerTrial>().Run(output);
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        async void Run(string directory)
        {
            output = Path.GetFullPath(directory);
            peer = int.TryParse(Arg("-raid-seabed-peer"), out int parsedPeer) ? parsedPeer : 0;
            expected = int.TryParse(Arg("-raid-seabed-peers"), out int parsedExpected) ? parsedExpected : 4;
            late = Array.IndexOf(Environment.GetCommandLineArgs(), "-raid-seabed-late") >= 0;
            Directory.CreateDirectory(output);
            try
            {
                double deadline = Time.realtimeSinceStartup + 180;
                while (Time.realtimeSinceStartup < deadline)
                {
                    var world = RaidWorld.Instance;
                    var local = UnityEngine.Object.FindObjectsByType<DiverMotor>().FirstOrDefault(diver => diver.IsOwner);
                    if (world?.PublishedDepth == 1 && world.View != null && local && !UI.UiInputGate.WorldLoading &&
                        (SeabedSalvageActor.Spawned.Count > 0 || late)) break;
                    await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                }
                if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("Peer did not initialize.");
                if (late) { await LateJoin(); return; }
                if (peer == 0) await Host(); else await Client();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                WriteSignal(Path.Combine(output, "peer-" + peer + "-error.txt"), error.ToString());
                Application.Quit(1);
            }
        }

        async Awaitable Host()
        {
            var world = RaidWorld.Instance;
            while (DiverMotor.ServerDivers.Count < expected) await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            var actor = SeabedSalvageActor.Spawned.OrderBy(item => item.StableId, StringComparer.Ordinal).First();
            string id = actor.StableId;
            string slotId = world.Team.seabedSalvageSlots.First(slot => slot.InstanceId(world.WorldSeed) == id).slotId;
            var tuning = SeabedSalvageActor.Definition.tuning;
            Require(SeabedSalvageActor.Spawned.Count == tuning.targetCount, "Initial population differs from the target.");
            tuning.respawnDelayMin = 2f;
            tuning.respawnDelayMax = 3f;
            tuning.respawnCheckInterval = .1f;
            tuning.respawnRetryDelay = .2f;
            var before = world.Team.Treasury;
            var reward = SeabedSalvageDefinition.Reward(actor.Resource);
            WriteSignal(Path.Combine(output, "target.txt"), id);
            WriteSignal(Path.Combine(output, "ready-0.txt"), "ready");
            for (int i = 1; i < expected; i++) while (!File.Exists(Path.Combine(output, "ready-" + i + ".txt")))
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            var divers = DiverMotor.ServerDivers.OrderBy(diver => diver.OwnerId).ToArray();
            for (int i = 0; i < divers.Length; i++)
            {
                var direction = Quaternion.Euler(0, i * 67f, 0) * Vector3.forward;
                divers[i].Teleport(actor.InteractionPoint + direction * 1.45f + Vector3.up * .72f);
                divers[i].QaAimAt(actor.InteractionPoint);
            }
            await Frames(20);
            WriteSignal(Path.Combine(output, "go.txt"), "collect");
            await Frames(12);
            world.RequestSeabedSalvageCollection(id);
            await Frames(35);
            var after = world.Team.Treasury;
            var expectedTreasury = before.Add(reward);
            var collected = world.Team.seabedSalvageSlots.FirstOrDefault(slot => slot.slotId == slotId);
            Debug.Log($"[WORLD-01 LAN] before={before.biomass}/{before.chitin}/{before.scrap}/{before.electronics} " +
                $"after={after.biomass}/{after.chitin}/{after.scrap}/{after.electronics} " +
                $"expected={expectedTreasury.biomass}/{expectedTreasury.chitin}/{expectedTreasury.scrap}/{expectedTreasury.electronics} " +
                $"actor={SeabedSalvageActor.Spawned.Any(item => item.StableId == id)} " +
                $"slot={(collected == null ? "missing" : collected.active + "/" + collected.generation)} message={world.Message}");
            Require(after.Equals(expectedTreasury), "Four simultaneous requests did not credit exactly one unit.");
            Require(world.Team.seabedSalvageSlots.Count(slot => !slot.active && slot.InstanceId(world.WorldSeed) == id) == 1,
                "Collected ID is not unique.");
            string save = Arg("-raid-save");
            Require(!string.IsNullOrEmpty(save) && TeamSave.Load(save).seabedSalvageSlots
                .Any(slot => !slot.active && slot.InstanceId(world.WorldSeed) == id), "LAN collection was not saved.");
            var restoredSlot = world.Team.seabedSalvageSlots.First(slot => slot.slotId == slotId);
            double respawnDeadline = Time.realtimeSinceStartup + 30;
            while (!restoredSlot.active && Time.realtimeSinceStartup < respawnDeadline)
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            Require(restoredSlot.active && restoredSlot.generation == 1, "The collected slot did not respawn once.");
            world.RequestSeabedSalvageCollection(id);
            await Frames(5);
            Require(world.Team.Treasury.Equals(expectedTreasury) && restoredSlot.active,
                "A request for the previous generation affected the respawned slot.");
            Vector3 respawnPosition = restoredSlot.position;
            world.SeabedTrialTravel(2);
            Require(SeabedSalvageActor.Spawned.Count == 0, "Shelf resources remained on the second depth.");
            await Awaitable.WaitForSecondsAsync(1f, Application.exitCancellationToken);
            world.SeabedTrialTravel(1);
            Require(SeabedSalvageActor.Spawned.Count == tuning.targetCount
                && SeabedSalvageActor.Spawned.Select(item => item.StableId).Distinct(StringComparer.Ordinal).Count() == tuning.targetCount
                && restoredSlot.generation == 1 && restoredSlot.position == respawnPosition,
                "The depth round trip changed or duplicated the shelf roster.");
            WriteSignal(Path.Combine(output, "respawnTarget.txt"), restoredSlot.InstanceId(world.WorldSeed));
            Require(TeamSave.Load(save).seabedSalvageSlots.Any(slot => slot.active && slot.generation == 1),
                "Respawned slot was not saved.");
            for (int i = 1; i < expected; i++) while (!File.Exists(Path.Combine(output, "peer-" + i + ".json")))
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            WriteSignal(Path.Combine(output, "result.json"), "{\"status\":\"passed\",\"peers\":4,\"credited\":1}");
            double deadline = Time.realtimeSinceStartup + 90;
            while (!File.Exists(Path.Combine(output, "late.json")) && Time.realtimeSinceStartup < deadline)
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            Require(File.Exists(Path.Combine(output, "late.json")), "Late peer did not report.");
            WriteSignal(Path.Combine(output, "complete.txt"), "host+3 simultaneous clients and late join passed");
            Application.Quit();
        }

        async Awaitable Client()
        {
            while (!File.Exists(Path.Combine(output, "target.txt"))) await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            string id = File.ReadAllText(Path.Combine(output, "target.txt"));
            var actor = SeabedSalvageActor.Spawned.FirstOrDefault(item => item.StableId == id);
            Require(actor != null, "Target is missing on client " + peer);
            WriteSignal(Path.Combine(output, "ready-" + peer + ".txt"), "ready");
            while (!File.Exists(Path.Combine(output, "go.txt"))) await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            var local = UnityEngine.Object.FindObjectsByType<DiverMotor>().FirstOrDefault(diver => diver.IsOwner);
            local.QaAimAt(actor.InteractionPoint);
            await Frames(8);
            actor.RequestCollect();
            var world = RaidWorld.Instance;
            double deadline = Time.realtimeSinceStartup + 10;
            bool gone = false;
            while (Time.realtimeSinceStartup < deadline)
            {
                gone |= !SeabedSalvageActor.Spawned.Any(item => item.StableId == id);
                if (gone) break;
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            }
            Debug.Log($"[WORLD-01 LAN] peer={peer} gone={gone}");
            Require(gone, "Client did not receive collection removal.");
            while (!File.Exists(Path.Combine(output, "respawnTarget.txt"))) await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            string respawnId = File.ReadAllText(Path.Combine(output, "respawnTarget.txt"));
            double respawnDeadline = Time.realtimeSinceStartup + 10;
            while (!SeabedSalvageActor.Spawned.Any(item => item.StableId == respawnId) && Time.realtimeSinceStartup < respawnDeadline)
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            Require(SeabedSalvageActor.Spawned.Any(item => item.StableId == respawnId), "Client did not receive respawned placement.");
            WriteSignal(Path.Combine(output, "peer-" + peer + ".json"), "{\"status\":\"passed\",\"placementRemoved\":true,\"respawn\":true}");
            Application.Quit();
        }

        async Awaitable LateJoin()
        {
            string oldId = File.ReadAllText(Path.Combine(output, "target.txt"));
            string respawnId = File.ReadAllText(Path.Combine(output, "respawnTarget.txt"));
            double deadline = Time.realtimeSinceStartup + 45;
            while (!SeabedSalvageActor.Spawned.Any(item => item.StableId == respawnId) && Time.realtimeSinceStartup < deadline)
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            Require(!SeabedSalvageActor.Spawned.Any(item => item.StableId == oldId), "Late peer sees the collected generation.");
            Require(SeabedSalvageActor.Spawned.Any(item => item.StableId == respawnId), "Late peer has no respawned placement.");
            WriteSignal(Path.Combine(output, "late.json"), "{\"status\":\"passed\",\"lateJoin\":true,\"respawn\":true}");
            Application.Quit();
        }

        static void WriteSignal(string path, string contents)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temporary, contents);
            File.Move(temporary, path);
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static async Awaitable Frames(int count)
        {
            for (int i = 0; i < count; i++) await Awaitable.NextFrameAsync(Application.exitCancellationToken);
        }
    }

    public sealed partial class RaidWorld
    {
        internal void SeabedTrialTravel(int targetDepth)
        {
            pendingDepth = targetDepth;
            CompleteTravel();
        }
    }
}
#endif
