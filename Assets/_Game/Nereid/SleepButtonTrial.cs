#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Raid.UI;
using UnityEngine;

namespace Raid
{
    internal sealed class SleepButtonTrial : MonoBehaviour
    {
        [Serializable] sealed class Result
        {
            public string status = "running", phase = "", error = "";
            public int hostOwner, buttonOwner, dayRequests, nightRequests, otherOwners;
            public List<string> checks = new();
        }

        string folder, peerFolder;
        RaidWorld world;
        DiverMotor host, guest;
        readonly Result result = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-nereid-sleep-test");
            if (index < 0 || index + 1 == args.Length || !args.Contains("-raid-host")) return;
            int peerIndex = Array.IndexOf(args, "-nereid-sleep-peer");
            var trial = new GameObject("Workshop sleep button LAN test").AddComponent<SleepButtonTrial>();
            trial.folder = Path.GetFullPath(args[index+1]);
            trial.peerFolder = peerIndex >= 0 && peerIndex+1 < args.Length
                ? Path.GetFullPath(args[peerIndex+1]) : Path.Combine(trial.folder, "peer");
            Directory.CreateDirectory(trial.folder);
            Directory.CreateDirectory(trial.peerFolder);
            trial.StartCoroutine(trial.Drive());
        }

        void Write() => File.WriteAllText(Path.Combine(folder, "sleep.json"), JsonUtility.ToJson(result,true));

        IEnumerator Drive()
        {
            var tasks = new Stack<IEnumerator>();
            tasks.Push(Run());
            while (tasks.Count > 0)
            {
                object wait;
                try
                {
                    var next = tasks.Peek();
                    if (!next.MoveNext()) { tasks.Pop(); continue; }
                    if (next.Current is IEnumerator inner) { tasks.Push(inner); continue; }
                    wait = next.Current;
                }
                catch(Exception error)
                {
                    result.status = "failed"; result.error = error.ToString(); Write();
                    Debug.LogError("[Crew rest] " + error);
                    if (world) world.ValidatedRestRequest -= Observe;
                    yield break;
                }
                yield return wait;
            }
            world.ValidatedRestRequest -= Observe;
            result.status = "passed"; Write(); Debug.Log("[Crew rest] " + result.status);
        }

        void Observe(DiverMotor who, GameCyclePhase phase)
        {
            if (who != guest) { result.otherOwners++; return; }
            if (phase == GameCyclePhase.Day) result.dayRequests++;
            if (phase == GameCyclePhase.Night) result.nightRequests++;
        }

        UiQaProbe.Snapshot Remote()
        {
            try { return JsonUtility.FromJson<UiQaProbe.Snapshot>(File.ReadAllText(Path.Combine(peerFolder,"state.json"))); }
            catch(IOException) { return null; }
            catch(ArgumentException) { return null; }
        }

        TeamProgress RemoteTeam()
        {
            string raw = Remote()?.team;
            return string.IsNullOrEmpty(raw) ? null : JsonUtility.FromJson<TeamProgress>(raw);
        }

        IEnumerator Wait(string label, Func<bool> predicate, float seconds = 12)
        {
            result.phase = label; Write();
            float deadline = Time.realtimeSinceStartup+seconds;
            while (!predicate())
            {
                if (Time.realtimeSinceStartup > deadline)
                    throw new TimeoutException(label+"; host "+world?.Team?.gamePhase+", remote "+RemoteTeam()?.gamePhase);
                yield return null;
            }
            result.checks.Add(label); Write();
        }

        IEnumerator Send(string action, string value = "")
        {
            string id = Guid.NewGuid().ToString("N");
            string path = Path.Combine(peerFolder,"request.json"), temp = path+".sleep";
            var request = new UiQaProbe.Request {id=id,action=action,name=value,value=value};
            File.WriteAllText(temp,JsonUtility.ToJson(request));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp,path);
            yield return Wait("Guest "+action+" "+value,()=>Remote()?.request==id);
            string failure = Remote()?.error;
            if (!string.IsNullOrEmpty(failure)) throw new InvalidOperationException(failure);
        }

        IEnumerator Run()
        {
            yield return Wait("Two connected owners and a fresh daytime expedition",()=>
            {
                world = RaidWorld.Instance;
                if (!world || !world.NetworkObject || !world.IsServerInitialized || world.TravelRemaining>0 ||
                    world.Team?.gamePhase!=GameCyclePhase.Day) return false;
                host = DiverMotor.ServerDivers.FirstOrDefault(d=>d && d.IsOwner);
                guest = DiverMotor.ServerDivers.FirstOrDefault(d=>d && !d.IsOwner);
                var remote = Remote();
                return host && guest && host.OwnerId!=guest.OwnerId && remote?.connected==true && remote.owner==guest.OwnerId &&
                    remote.players==2 && remote.page=="None" && UiRoot.Instance?.Page==UiPage.None && UiRoot.Instance?.Context.Player==host && RemoteTeam()?.gamePhase==GameCyclePhase.Day;
            },100);
            result.hostOwner=host.OwnerId; result.buttonOwner=guest.OwnerId;
            world.ValidatedRestRequest += Observe;
            var button = ShipConsole.Stations.Single(s=>s && s.kind==ShipConsoleKind.Sleep);
            var hardware = button.dispatchButton;
            if (!hardware || !hardware.cap || !hardware.hitFace || hardware.palmContact != button.screenAnchor)
                throw new InvalidOperationException("The sleep station has no working dispatch plunger.");
            int hostObservedPresses = hardware.PressCount;
            var key = button.screenAnchor;
            guest.Teleport(key.position-key.forward*1.30f-Vector3.up*.6f);
            Physics.SyncTransforms();
            yield return Wait("Guest's own body stands at the physical sleep switch",()=>
            {
                var view=Remote();
                return view?.owner==guest.OwnerId && Vector3.Distance(new Vector3(view.x,view.y,view.z),key.position)<2.2f;
            });
            yield return Send("reticle_aim",button.name);
            yield return Wait("Server ray hits the guest's sleep button",()=>ShipConsole.CanUseKind(guest,button.kind));
            int beforeInteraction=guest.InteractionSequence;
            yield return Send("capture","sleep-switch-day.png");
            yield return Send("reticle_click");
            yield return new WaitForSecondsRealtime(.6f);
            yield return Wait("Day switch stays locked and leaves the crew awake",()=>
                result.dayRequests==0 && hardware.PressCount==hostObservedPresses && guest.InteractionSequence==beforeInteraction &&
                world.Team.gamePhase==GameCyclePhase.Day && RemoteTeam()?.gamePhase==GameCyclePhase.Day);

            yield return Wait("Stock species available for the feeding fixture",()=>FishActor.ServerSchool.Any(f=>f && f.offering>0));
            world.PrepareAdaptiveFeedingTrial();
            var feed=ShipConsole.Stations.Single(s=>s && s.kind==ShipConsoleKind.Feed);
            var cap=feed.screenAnchor;
            host.Teleport(cap.position-cap.forward*1.16f-Vector3.up*.6f);
            host.LookAtConsole(cap.position);
            yield return Wait("Host operates the separate feeding key",()=>
                ShipConsole.CanUseKind(host,feed.kind) && world.View?.gamePhase==GameCyclePhase.Feeding);
            if(!UiRoot.Instance.QaClickReticle())throw new InvalidOperationException("Host missed the feeding key.");
            yield return Wait("Real feed line launches",()=>world.FishRoute.active && world.FishRoute.feeding);
            yield return Wait("Both owners see night after the delivered meal",()=>
                !world.FishRoute.active && world.Team.gamePhase==GameCyclePhase.Night &&
                world.Team.feedingHistory.LastOrDefault()?.saturation>=1 && RemoteTeam()?.gamePhase==GameCyclePhase.Night,35);

            yield return Send("reticle_aim",button.name);
            yield return Wait("Guest aims at the rest key while the host stays at the feeder",()=>
                ShipConsole.CanUseKind(guest,button.kind) && !button.InRange(host));
            int hostBefore=host.InteractionSequence;
            yield return Send("capture","sleep-switch-night.png");
            yield return Send("reticle_click");
            yield return Wait("One night click starts the same new day on the server and both clients",()=>
                result.otherOwners==0 && hardware.PressCount==hostObservedPresses+1 && result.nightRequests==1 && guest.InteractionSequence==beforeInteraction+1 && host.InteractionSequence==hostBefore &&
                world.Team.gamePhase==GameCyclePhase.Day && world.View?.gamePhase==GameCyclePhase.Day &&
                RemoteTeam()?.gamePhase==GameCyclePhase.Day && world.Team.nightRemaining==0 && world.Team.dayElapsed<8);
        }
    }

    public sealed partial class RaidWorld
    {
        internal event Action<DiverMotor,GameCyclePhase> ValidatedRestRequest;
    }
}
#endif
