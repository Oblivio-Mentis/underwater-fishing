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
                    if (world?.View != null && local && SeabedSalvageActor.Spawned.Count > 0 || late && world?.View != null && local) break;
                    await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                }
                if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("Peer did not initialize.");
                if (late) { await LateJoin(); return; }
                if (peer == 0) await Host(); else await Client();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                File.WriteAllText(Path.Combine(output, "peer-" + peer + "-error.txt"), error.ToString());
                Application.Quit(1);
            }
        }

        async Awaitable Host()
        {
            var world = RaidWorld.Instance;
            while (DiverMotor.ServerDivers.Count < expected) await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            var actor = SeabedSalvageActor.Spawned.OrderBy(item => item.StableId, StringComparer.Ordinal).First();
            string id = actor.StableId;
            var before = world.Team.Treasury;
            var reward = SeabedSalvageDefinition.Reward(actor.Resource);
            File.WriteAllText(Path.Combine(output, "target.txt"), id);
            File.WriteAllText(Path.Combine(output, "ready-0.txt"), "ready");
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
            File.WriteAllText(Path.Combine(output, "go.txt"), "collect");
            await Frames(12);
            actor.RequestCollect();
            await Frames(35);
            Require(world.Team.Treasury.Equals(before.Add(reward)), "Four simultaneous requests did not credit exactly one unit.");
            Require(world.Team.collectedSeabedSalvage.Count(value => value == id) == 1, "Collected ID is not unique.");
            string save = Arg("-raid-save");
            Require(!string.IsNullOrEmpty(save) && TeamSave.Load(save).collectedSeabedSalvage.Contains(id), "LAN collection was not saved.");
            for (int i = 1; i < expected; i++) while (!File.Exists(Path.Combine(output, "peer-" + i + ".json")))
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            File.WriteAllText(Path.Combine(output, "result.json"), "{\"status\":\"passed\",\"peers\":4,\"credited\":1}");
            double deadline = Time.realtimeSinceStartup + 90;
            while (!File.Exists(Path.Combine(output, "late.json")) && Time.realtimeSinceStartup < deadline)
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            Require(File.Exists(Path.Combine(output, "late.json")), "Late peer did not report.");
            File.WriteAllText(Path.Combine(output, "complete.txt"), "host+3 simultaneous clients and late join passed");
            Application.Quit();
        }

        async Awaitable Client()
        {
            while (!File.Exists(Path.Combine(output, "target.txt"))) await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            string id = File.ReadAllText(Path.Combine(output, "target.txt"));
            var actor = SeabedSalvageActor.Spawned.FirstOrDefault(item => item.StableId == id);
            Require(actor != null, "Target is missing on client " + peer);
            File.WriteAllText(Path.Combine(output, "ready-" + peer + ".txt"), "ready");
            while (!File.Exists(Path.Combine(output, "go.txt"))) await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            await Frames(2);
            actor.RequestCollect();
            var world = RaidWorld.Instance;
            double deadline = Time.realtimeSinceStartup + 10;
            bool ledger = false, gone = false;
            while (Time.realtimeSinceStartup < deadline)
            {
                ledger = world.View.collectedSeabedSalvage.Contains(id);
                gone = !SeabedSalvageActor.Spawned.Any(item => item.StableId == id);
                if (ledger && gone) break;
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            }
            Debug.Log($"[WORLD-01 LAN] peer={peer} ledger={ledger} gone={gone}");
            Require(ledger && gone, "Client did not receive collection state.");
            File.WriteAllText(Path.Combine(output, "peer-" + peer + ".json"), "{\"status\":\"passed\",\"ledger\":true,\"gone\":true}");
            Application.Quit();
        }

        async Awaitable LateJoin()
        {
            string id = File.ReadAllText(Path.Combine(output, "target.txt"));
            double deadline = Time.realtimeSinceStartup + 45;
            while (!RaidWorld.Instance.View.collectedSeabedSalvage.Contains(id) && Time.realtimeSinceStartup < deadline)
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
            Require(RaidWorld.Instance.View.collectedSeabedSalvage.Contains(id), "Late peer has no collected ledger entry.");
            Require(!SeabedSalvageActor.Spawned.Any(item => item.StableId == id), "Late peer sees the collected pile.");
            File.WriteAllText(Path.Combine(output, "late.json"), "{\"status\":\"passed\",\"lateJoin\":true}");
            Application.Quit();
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
}
#endif
