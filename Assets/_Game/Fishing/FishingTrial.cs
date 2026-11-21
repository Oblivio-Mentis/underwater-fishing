#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Raid.UI;
using UnityEngine;

namespace Raid
{
    /// <summary>Explicit editor-host verification against an independent development player using its local UI probe.</summary>
    public sealed class FishingTrial : MonoBehaviour
    {
        [Serializable]
        private sealed class Result
        {
            public string phase, status, error;
            public int host, client;
            public List<string> checks = new();
        }

        private readonly Result result = new();
        private string clientDir, reportPath;
        private RaidWorld world;
        private HarpoonTool host, helper;
        private float nextHelper;
        private bool refreshHelper;
        private ThreatDirector pausedThreats;

        public static void Begin(string remoteProbeDirectory, string resultPath)
        {
            if (!Application.isPlaying || FindAnyObjectByType<FishingTrial>() != null)
                throw new InvalidOperationException("Begin the trial once on a running editor host.");
            if (!Directory.Exists(remoteProbeDirectory)) throw new DirectoryNotFoundException(remoteProbeDirectory);
            var trial = new GameObject("Two-peer fishing verification").AddComponent<FishingTrial>();
            trial.clientDir = Path.GetFullPath(remoteProbeDirectory);
            trial.reportPath = Path.GetFullPath(resultPath);
            Directory.CreateDirectory(Path.GetDirectoryName(trial.reportPath));
            trial.StartCoroutine(trial.Verify());
        }

        private IEnumerator Verify()
        {
            // Flatten nested waits so failures in a sub-step also reach the reproducible report.
            var tasks = new Stack<IEnumerator>();
            tasks.Push(Run());
            result.status = "running";
            while (tasks.Count > 0)
            {
                object instruction = null;
                try
                {
                    var task = tasks.Peek();
                    if (!task.MoveNext()) { tasks.Pop(); continue; }
                    if (task.Current is IEnumerator child) { tasks.Push(child); continue; }
                    instruction = task.Current;
                }
                catch (Exception error)
                {
                    result.status = "failed";
                    result.error = error.Message;
                    break;
                }
                yield return instruction;
            }
            if (result.status == "running") result.status = "passed";
            if (host != null) host.QaHoldOwned(false, 0);
            if (helper != null)
            {
                try { Send("fish_reel", 0); } catch (IOException) { }
            }
            RestoreThreats();
            Write();
            Debug.Log($"[FishingTrial] {result.status} / {result.phase}: {result.error} ({reportPath})");
            Destroy(gameObject);
        }

        private IEnumerator Run()
        {
            Phase("Connect host and independent client");
            world = RaidWorld.Instance;
            Require(world != null && world.IsServerInitialized && world.IsClientInitialized, "Editor must be a network host.");
            var crew = DiverMotor.ServerDivers.Where(d => d != null && d.IsServerInitialized).ToArray();
            Require(crew.Length == 2, "Exactly two spawned divers required.");
            host = crew.Single(d => d.IsOwner).GetComponent<HarpoonTool>();
            helper = crew.Single(d => !d.IsOwner).GetComponent<HarpoonTool>();
            result.host = host.OwnerId;
            result.client = helper.OwnerId;
            var hello = Send("snapshot", 0);
            yield return Wait(() => { var peer=ReadClient(); return peer?.request==hello && peer.connected
                && peer.owner==helper.OwnerId && peer.players==2 && !peer.inputBlocked; },
                20, "Remote development probe did not reach a connected gameplay view.");
            yield return Wait(()=>!UiInputGate.Blocked,5,"Host gameplay view did not become ready.");
            var remote = ReadClient();
            Require(remote != null && remote.owner == helper.OwnerId && remote.connected && remote.players == 2 && !remote.inputBlocked,
                "Remote must be connected, playing, and own the other diver.");
            Require(!UiInputGate.Blocked && !host.Motor.IsHelpless && !helper.Motor.IsHelpless, "Both peers must be alive with gameplay controls.");
            Require(host.CatchCount == 0 && host.HookedFish == null && !host.TetherActive, "Host must start with free hands and empty catch pockets.");
            Check("Distinct connected owners " + host.OwnerId + " and " + helper.OwnerId);

            if (world.CurrentDepth != 1)
            {
                Phase("Choose shallow expedition at chart console");
                var station = ShipConsole.Stations.First(s => s.kind == ShipConsoleKind.Depths);
                helper.Motor.Teleport(new Vector3(1, 1.2f, 3));
                bool aligned = false;
                foreach (var side in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
                {
                    host.Motor.Teleport(station.transform.position + side * 1.45f + Vector3.up*.5f);
                    Physics.SyncTransforms();
                    if (host.Motor.IsInside && ShipConsole.CanUse(host.Motor, WorldAction.DiveOne)) { aligned = true; break; }
                }
                Require(aligned && helper.Motor.IsInside, "Could not reach the chart console from its dry interior.");
                world.Command(WorldAction.DiveOne, 0);
                yield return Wait(() => world.CurrentDepth == 1, 12, "Dive command refused: " + world.Message);
            }
            Require(world.CurrentDepth == 1 && world.Team.hoistPhase == HoistPhase.Loading, "Shallow depth and available winch required.");
            Require(world.Team.Capacity(world.progression) - world.Team.CargoUsed >= 6, "The verified catches occupy six cage units.");
            // Predator encounters have their own trial. A bite can legitimately remove the exact fish being audited.
            if(world.threats!=null && world.threats.enabled)
            {
                pausedThreats=world.threats;
                pausedThreats.enabled=false;
                Check("Isolated catch/hoist trial: reef hunter AI paused while the four catch identities are tracked.");
            }
            host.SelectSlot(0);
            yield return Wait(() => host.ActiveSlot == 0, 3, "Host harpoon could not be equipped.");

            foreach (var species in new[] { "Needlefish", "Lanternfish", "Needlefish" })
            {
                Phase("Solo capture / " + species);
                yield return RefillOnDeck();
                var fish = Fish(species);
                yield return Wait(() => fish.InHabitat && fish.Mode == FishMode.Roam, 65, "School did not repopulate " + species + " while the first catch was stowed.");
                yield return Hook(fish);
                yield return Reel(fish);
                Require(!host.HandsFull && host.HookedFish == null && host.CarriedFish != null,
                    "Small catch was not transferred independently of the harpoon.");
                Check(species + " captured and stowed by one diver.");
            }
            Require(host.FishInSlot(2)?.SpeciesId == "Needlefish" && host.FishInSlot(3)?.SpeciesId == "Lanternfish"
                && host.FishInSlot(4)?.SpeciesId == "Needlefish" && host.HasFullCreel && host.CatchIdInSlot(2) != host.CatchIdInSlot(4),
                "All three pockets must preserve independent identities, including two catches from the same shoal.");
            host.SelectSlot(2);
            yield return Wait(() => host.ActiveSlot == 2, 3, "Occupied pocket was not selectable.");
            Require(!host.QaFireOwned(), "Occupied pocket incorrectly fired the harpoon.");
            yield return Pause(.4f);
            yield return Shot("catch-pockets.png");
            host.SelectSlot(0);
            yield return Wait(() => host.ActiveSlot == 0, 3, "Could not return to the harpoon.");
            Check("Three loaded pockets include two distinct catches from one repopulating shoal; selecting a fish suppresses harpoon fire.");

            Phase("Heavy solo attempt");
            yield return RefillOnDeck();
            var heavy = Fish("Bristlefish");
            yield return Wait(()=>heavy.InHabitat && heavy.Mode==FishMode.Roam,65,"Heavy school did not arrive.");
            yield return Hook(heavy);
            yield return Wait(() => heavy.Mode == FishMode.Struggling, 4, "Heavy fish did not enter its struggle.");
            float initial = heavy.Stamina;
            Vector3 soloPosition = host.transform.position;
            Require(host.QaHoldOwned(false, 2), "Host could not hold reel.");
            yield return Pause(1.5f);
            Require(!host.IsAssisted && host.HookedFish == heavy && heavy.Mode == FishMode.Struggling &&
                Mathf.Abs(heavy.Stamina - initial) < .025f, "Unassisted reeling reduced heavy stamina or changed state.");
            host.QaHoldOwned(false, 0);
            Require(Vector3.Distance(soloPosition,host.transform.position)>.15f,"Unsupported large fish did not drag its angler.");
            Check("Heavy fish resisted a sustained solo reel at stamina " + initial.ToString("F2") + ".");

            Phase("Remote diver fires a second harpoon into the same fish");
            helper.Motor.Teleport(heavy.transform.position-Vector3.forward*5-Vector3.up*.6f+Vector3.right*.7f);
            Physics.SyncTransforms();
            Send("slot",0);
            yield return Pause(.4f);
            // Aim through the remote client's ordinary owned look/fire controls.
            var direction=heavy.transform.position-(helper.transform.position+Vector3.up*.6f);
            var angles=Quaternion.LookRotation(direction).eulerAngles;
            Send("view",angles.y,Mathf.DeltaAngle(0,angles.x));
            yield return Pause(.5f);
            Send("fire",0);
            yield return Wait(()=>helper.HookedFish==heavy && heavy.HookCount==2,5,"Remote harpoon did not join the existing fish.");
            Check("Two independent owners attached separate harpoons to one fish.");
            // Opposed lines must not count as cooperation even with both reels held.
            helper.Motor.Teleport(heavy.transform.position+Vector3.forward*5-Vector3.up*.6f);
            host.Motor.Teleport(heavy.transform.position-Vector3.forward*5-Vector3.up*.6f);
            host.QaHoldOwned(false,1);
            Send("fish_reel",1);
            yield return Pause(.5f);
            Require(!heavy.IsCooperating && heavy.Mode!=FishMode.Captured,"Opposing lines counted as cooperative pull.");
            host.QaHoldOwned(false,0);
            Send("fish_reel",0);
            helper.Motor.Teleport(host.transform.position+Vector3.right*1.1f);
            yield return Pause(.2f);
            refreshHelper = true;
            nextHelper = 0;
            Phase("Cooperative pull and heavy carry");
            yield return Reel(heavy);
            refreshHelper = false;
            Require(!host.Motor.IsDead && host.HandsFull && host.CarriedFish == heavy && host.CatchCount == 4,
                $"Heavy carry mismatch: health {host.Motor.Health:F1}, O2 {host.Motor.Oxygen:F1}, mode {heavy.Mode}, hands {host.HandsFull}, catches {host.CatchCount}.");
            string releaseGrip=Send("fish_reel",0);
            yield return Wait(() => {var peer=ReadClient();return peer?.request==releaseGrip && helper.HookedFish==null && !host.IsAssisted;},
                12,"The independent helper line did not detach after capture.");
            Require(heavy.Stamina>0,"Distance capture still required exhausted stamina.");
            Check("Heavy catch awarded once at nonzero stamina; helper harpoon released.");
            Check("Remote helper returned to a free harpoon after the shared catch.");
            Require(!host.SelectSlot(1) && host.ActiveSlot == 0 && !host.QaFireOwned(), "Heavy catch allowed switching or firing.");
            yield return Pause(.5f);
            yield return Shot("catch-heavy.png");
            Check("Heavy capture completed with all three small catches intact; tool switch and fire blocked.");

            Phase("Deposit and observe swimming cargo on both peers");
            host.Motor.Teleport(world.tuning.cargoPosition - host.Motor.AimDirection * 2.65f - Vector3.up * .6f);
            Physics.SyncTransforms();
            var cage = world.container.GetComponentInChildren<WetCargoShoal>();
            int before = world.Team.cargo.Count, beforeSwimmers = cage == null ? 0 : cage.Count;
            var caughtIds = new[] { host.CatchIdInSlot(2), host.CatchIdInSlot(3), host.CatchIdInSlot(4), heavy.CargoId };
            world.Command(WorldAction.LoadCargo, 0);
            yield return Wait(() => host.CatchCount == 0 && world.Team.cargo.Count == before + 4, 6, "Server did not deposit all four catches.");
            Require(caughtIds.All(id => world.Team.cargo.Count(item => item.id == id) == 1), "Deposit lost or duplicated a catch ID.");
            yield return Wait(() => cage != null && cage.Count == beforeSwimmers + 4 && ReadClient()?.cageSwimmers == cage.Count,
                10, "Host/client cage swimmers did not reflect four new entries.");
            yield return Shot("catch-cage.png");
            Check("Four authoritative catch IDs now swim in both cages; hands and pockets are empty.");

            Phase("Hoist cargo into reservoir");
            yield return Pause(.3f);
            world.Command(WorldAction.Hoist, 0);
            yield return Wait(() => world.Team.hoistPhase != HoistPhase.Loading, 4, "Winch command refused.");
            yield return RefillOnDeck();
            yield return Wait(() => world.Team.hoistPhase == HoistPhase.Loading && caughtIds.All(id => world.Team.tank.Exists(item => item.id == id))
                && cage.Count == 0 && ClientReceivedDelivery(caughtIds), 45, "Host and client did not return to Loading with the same four delivered identities.");
            Check("Winch delivered each original ID to the reservoir and both cages emptied.");
        }

        private IEnumerator RefillOnDeck()
        {
            // Same dry crew arrival deck as RaidWorld.CompleteTravel; leave O2 replenishment to the motor.
            host.Motor.Teleport(new Vector3(-3,1.2f,1));
            helper.Motor.Teleport(new Vector3(-1.5f,1.2f,1));
            Physics.SyncTransforms();
            float capacity(DiverMotor diver) => Mathf.Max(1,diver.tuning.oxygenCapacity*diver.OxygenMultiplier);
            float timeout(DiverMotor diver) => (capacity(diver)-diver.Oxygen)/Mathf.Max(.01f,diver.tuning.oxygenRecovery);
            bool ready(DiverMotor diver) => diver.IsInside && diver.Oxygen>=capacity(diver)-.05f;
            Require(!host.Motor.IsDead && !helper.Motor.IsDead && host.Motor.IsInside && helper.Motor.IsInside,
                "Both live crew must start the rest break on the dry arrival deck.");
            yield return Wait(()=>ready(host.Motor) && ready(helper.Motor),
                8+3*Mathf.Max(timeout(host.Motor),timeout(helper.Motor)), "Dry-deck oxygen recovery failed.");
            Check($"Both divers ready on the dry deck: host O2 {host.Motor.Oxygen:F1}, peer O2 {helper.Motor.Oxygen:F1}.");
        }

        private bool ClientReceivedDelivery(long[] ids)
        {
            var peer=ReadClient();
            if(peer==null || peer.cageSwimmers!=0 || string.IsNullOrEmpty(peer.team))return false;
            var manifest=JsonUtility.FromJson<TeamProgress>(peer.team);
            return manifest!=null && manifest.hoistPhase==HoistPhase.Loading
                && manifest.tank!=null && ids.All(id=>manifest.tank.Exists(item=>item.id==id));
        }

        private void RestoreThreats()
        {
            if(pausedThreats==null)return;
            pausedThreats.enabled=true;
            pausedThreats=null;
        }

        private void OnDestroy() => RestoreThreats();

        private FishActor Fish(string species) => FindObjectsByType<FishActor>().Single(f => f.depthTier == 1 && f.SpeciesId == species);

        private IEnumerator Hook(FishActor fish)
        {
            Require(fish.Mode == FishMode.Roam && !host.Motor.IsHelpless, "Fish unavailable or host incapacitated.");
            Vector3 aim = host.Motor.AimDirection;
            host.Motor.Teleport(fish.transform.position - aim * 3.8f - Vector3.up * .6f);
            Physics.SyncTransforms();
            Require(Physics.Raycast(host.transform.position + Vector3.up*.6f, aim, out var hit, host.tuning.maxRange,
                host.tuning.hitMask, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<FishActor>() == fish,
                "Fixture ray blocked before " + fish.SpeciesId + ": " + (hit.collider == null ? "miss" : hit.collider.name));
            Require(host.QaFireOwned(), "Host owned fire request rejected.");
            yield return Wait(() => host.HookedFish == fish, 3, "Normal harpoon RPC missed " + fish.SpeciesId + ".");
        }

        private IEnumerator Reel(FishActor fish)
        {
            bool pulling = true, cooperativeSeen = false;
            float deadline = Time.unscaledTime + 65;
            long capturedId = fish.CargoId;
            while (fish.RequiresPartner ? fish.Mode != FishMode.Captured :
                host.CatchIdInSlot(2) != capturedId && host.CatchIdInSlot(3) != capturedId && host.CatchIdInSlot(4) != capturedId)
            {
                Require(Time.unscaledTime < deadline && host.HookedFish == fish && !host.Motor.IsHelpless,
                    "Line lost or expired: " + fish.SpeciesId + " / " + fish.Mode + " / stamina " + fish.Stamina.ToString("F2"));
                if (fish.Tension >= .58f) pulling = false;
                else if (fish.Tension < .24f) pulling = true;
                host.QaHoldOwned(false, pulling ? .6f : 0);
                if (refreshHelper && Time.unscaledTime >= nextHelper)
                {
                    Send("fish_reel", pulling ? 1 : 0);
                    nextHelper = Time.unscaledTime + .25f;
                }
                if (refreshHelper && fish.IsCooperating && !cooperativeSeen)
                {
                    cooperativeSeen = true;
                    Require(helper.HookedFish == fish, "Cooperation did not use the same fish.");
                    Check("Both players reeled the same fish from an aligned direction.");
                    yield return Shot("cooperative-lines.png");
                }
                yield return null;
            }
            if (refreshHelper) Require(cooperativeSeen, "Heavy capture did not exercise aligned cooperative reeling.");
            host.QaHoldOwned(false, 0);
        }

        private string Send(string action, float value, float second = 0)
        {
            var request = new UiQaProbe.Request { id=Guid.NewGuid().ToString("N"), action=action, number=value, number2=second };
            string path=Path.Combine(clientDir,"request.json"), temp=path+"."+request.id+".tmp";
            File.WriteAllText(temp,JsonUtility.ToJson(request));
            if(File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
            return request.id;
        }

        private UiQaProbe.Snapshot ReadClient()
        {
            try
            {
                var path=Path.Combine(clientDir,"state.json");
                return File.Exists(path) ? JsonUtility.FromJson<UiQaProbe.Snapshot>(File.ReadAllText(path)) : null;
            }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
        }

        private static IEnumerator Pause(float duration) => WaitForDuration(duration);

        private static IEnumerator WaitForDuration(float duration)
        {
            float until=Time.unscaledTime+duration;
            while(Time.unscaledTime<until) yield return null;
        }

        private static IEnumerator Wait(Func<bool> done,float timeout,string error)
        {
            float until=Time.unscaledTime+timeout;
            while(!done())
            {
                Require(Time.unscaledTime<until,error);
                yield return null;
            }
        }

        private static void Require(bool value,string error) { if(!value) throw new InvalidOperationException(error); }
        private void Phase(string phase) { result.phase=phase; Write(); }
        private void Check(string message) { result.checks.Add(message); Write(); }
        private void Write() => File.WriteAllText(reportPath,JsonUtility.ToJson(result,true));
        private IEnumerator Shot(string filename)
        {
            string path = Path.Combine(Path.GetDirectoryName(reportPath), filename);
            DateTime previous = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            yield return null;
            if(Application.isBatchMode)UiQaProbe.CapturePeerCamera(path);
            else ScreenCapture.CaptureScreenshot(path);
            // The screenshot is asynchronous. Keep the camera and held item in place until the frame reaches disk.
            yield return Wait(() => File.Exists(path) && File.GetLastWriteTimeUtc(path) != previous
                && new FileInfo(path).Length > 0, 8, "Game View did not finish capture " + filename);
        }
    }
}
#endif
