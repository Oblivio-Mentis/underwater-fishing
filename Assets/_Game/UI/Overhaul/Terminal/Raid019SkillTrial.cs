#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using Unity.Profiling;
using System.Linq;
using UnityEngine;

namespace Raid.UI
{
    internal sealed class Raid019SkillTrial : MonoBehaviour
    {
        [Serializable] sealed class Report
        {
            public string status = "running", phase, error;
            public List<string> checks = new();
            public FrameSample gameplay, branch;
        }

        [Serializable] sealed class FrameSample
        {
            public int frames;
            public float medianMs, p95Ms;
            public bool gcAvailable;
            public long p95Bytes;
        }

        readonly Report report = new();
        string folder, peerDirectory;
        RaidWorld world;
        DiverMotor host, peer;
        ShipConsole station;
        bool recordClip, recording;
        static UiRoot Ui => UiRoot.Instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var arguments=Environment.GetCommandLineArgs();
            string Read(string flag)
            {
                int index=Array.IndexOf(arguments,flag);
                return index>=0 && index+1<arguments.Length?arguments[index+1]:"";
            }
            string output=Read("-raid-skills-trial"), remote=Read("-raid-skills-peer");
            if(output=="" || remote=="" || Read("-raid-save")=="") return;
            var trial=new GameObject("RAID019 radial progression validation").AddComponent<Raid019SkillTrial>();
            trial.recordClip=Array.IndexOf(arguments,"-raid-record-skills")>=0;
            trial.folder=Path.GetFullPath(output);
            trial.peerDirectory=Path.GetFullPath(remote);
            Directory.CreateDirectory(trial.folder);
            Directory.CreateDirectory(trial.peerDirectory);
            trial.StartCoroutine(trial.Verify());
        }

        IEnumerator Verify()
        {
            var routines=new Stack<IEnumerator>();
            routines.Push(RunTrial());
            while(routines.Count>0)
            {
                object next;
                try
                {
                    var routine=routines.Peek();
                    if(!routine.MoveNext()){routines.Pop();continue;}
                    next=routine.Current;
                    if(next is IEnumerator child){routines.Push(child);continue;}
                }
                catch(Exception e){report.status="failed";report.error=e.ToString();break;}
                yield return next;
            }
            recording=false;
            if(report.status=="running")report.status="passed";
            Write();
        }

        void Write() => File.WriteAllText(Path.Combine(folder,"skill-results.json"),JsonUtility.ToJson(report,true));
        void Check(string text,bool pass)
        {
            if(!pass)throw new InvalidOperationException(text);
            report.checks.Add(text);
            Write();
        }

        IEnumerator Wait(string text,Func<bool> condition,float timeout=9)
        {
            report.phase=text;
            Write();
            float until=Time.realtimeSinceStartup+timeout;
            while(!condition())
            {
                if(Time.realtimeSinceStartup>until)throw new TimeoutException(text);
                yield return null;
            }
        }

        UiQaProbe.Snapshot Remote()
        {
            try {return JsonUtility.FromJson<UiQaProbe.Snapshot>(File.ReadAllText(Path.Combine(peerDirectory,"state.json")));}
            catch(IOException){return null;}
            catch(ArgumentException){return null;}
        }

        TeamProgress RemoteTeam()
        {
            string summary=Remote()?.team;
            return string.IsNullOrEmpty(summary)?null:JsonUtility.FromJson<TeamProgress>(summary);
        }

        string QueuePeer(string action,string argument="",float number=0)
        {
            string id=Guid.NewGuid().ToString("N");
            var request=new UiQaProbe.Request{id=id,action=action,name=argument,value=argument,number=number};
            string temp=Path.Combine(peerDirectory,"request.tmp");
            File.WriteAllText(temp,JsonUtility.ToJson(request));
            string requestPath=Path.Combine(peerDirectory,"request.json");
            if(File.Exists(requestPath))File.Delete(requestPath);
            File.Move(temp,requestPath);
            return id;
        }

        IEnumerator Send(string action,string argument="",float number=0)
        {
            string id=QueuePeer(action,argument,number);
            yield return Wait("peer "+action+" "+argument,()=>Remote()?.request==id,12);
            string failure=Remote()?.error;
            if(!string.IsNullOrEmpty(failure))throw new InvalidOperationException(failure);
        }

        IEnumerator AimHost(Transform control)
        {
            var rect=control as RectTransform;
            Vector3 point=rect==null?control.position:rect.TransformPoint(rect.rect.center);
            host.LookAtConsole(point);
            yield return new WaitForSecondsRealtime(.25f);
        }

        string HitDescription(DiverMotor diver)
        {
            var view=diver.GetComponentInChildren<Camera>();
            var ray=view.ViewportPointToRay(new Vector3(.5f,.5f,0));
            string surface=Physics.Raycast(ray,out var hit,4f,~0,QueryTriggerInteraction.Ignore)?
                hit.collider.name+"/"+hit.collider.GetComponentInParent<ShipConsole>()?.kind : "nothing";
            var aimed=ShipConsole.ResolveSight(diver,view);
            return $"page {Ui.Page}; reticle {Ui.ReticleControl}; first hit {surface}; client {aimed?.kind}; server {ShipConsole.CanUseKind(diver,ShipConsoleKind.SkillTree)}; eye {ray.origin}; direction {ray.direction}";
        }

        IEnumerator ClickHost(string control,bool buy=false)
        {
            var button=Ui.GetComponentsInChildren<UnityEngine.UI.Button>()
                .First(item=>item.gameObject.name==control && item.IsActive());
            host.LookAtConsole(UiQaProbe.ReticleTarget(button));
            yield return new WaitForSecondsRealtime(.25f);
            var before=HitDescription(host);
            bool clicked=buy?Ui.QaBuyReticle():Ui.QaClickReticle();
            if(!clicked)
            {
                UiQaProbe.CapturePeerCamera(Path.Combine(folder,"reticle-failure-720.png"));
                var tree=Ui.GetComponentsInChildren<SkillPurchaseButton>();
                var view=host.GetComponentInChildren<Camera>();
                var target=UiQaProbe.ReticleTarget(button);
                throw new InvalidOperationException("Host could not click "+control+"; "+before+
                    $"; button active {button.isActiveAndEnabled}; nodes {tree.Length}; target {target}; pixel {view.WorldToScreenPoint(target)}");
            }
            Check("Host reticle " + (buy?"RMB ":"LMB ") + control,true);
        }

        IEnumerator ClickPeer(string control,bool buy=false)
        {
            yield return Send("reticle_aim",control);
            yield return new WaitForSecondsRealtime(.25f);
            yield return Send(buy?"reticle_buy":"reticle_click");
        }

        IEnumerator MeasureFrames(FrameSample sample)
        {
            using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame",1);
            var durations=new List<float>(1024);
            var allocated=new List<long>(1024);
            float end=Time.realtimeSinceStartup+1.5f;
            while(Time.realtimeSinceStartup<end)
            {
                yield return null;
                durations.Add(Time.unscaledDeltaTime*1000f);
                allocated.Add(gc.LastValue);
            }
            durations.Sort();
            allocated.Sort();
            int percentile=Mathf.CeilToInt(durations.Count*.95f)-1;
            sample.frames=durations.Count;
            sample.medianMs=durations[durations.Count/2];
            sample.p95Ms=durations[percentile];
            sample.gcAvailable=gc.Valid;
            sample.p95Bytes=gc.Valid?allocated[percentile]:0;
        }

        IEnumerator CaptureClip()
        {
            string frames=Path.Combine(folder,"clip-frames");
            Directory.CreateDirectory(frames);
            using var timestamps=new StreamWriter(Path.Combine(frames,"timestamps.txt"));
            double start=Time.realtimeSinceStartupAsDouble;
            for(int frame=0;recording;frame++)
            {
                timestamps.WriteLine((Time.realtimeSinceStartupAsDouble-start).ToString("F6",CultureInfo.InvariantCulture));
                timestamps.Flush();
                UiQaProbe.CapturePeerCamera(Path.Combine(frames,$"{frame:D5}.png"));
                yield return new WaitForSecondsRealtime(.10f);
            }
        }

        IEnumerator OpenNightShop(SkillId offer, PlayerProgress buyer)
        {
            var team=world.Team;
            if(team.gamePhase==GameCyclePhase.Day)
            {
                // With the exact price available, the server must still reject a daylight purchase.
                var original=team.Treasury;
                team.Treasury=SkillTreeDefinition.Get(offer).Cost;
                bool received=false,denied=false;
                void Reply(bool accepted,string reason)
                {
                    received=true;
                    denied=!accepted && reason.Contains("ноч",StringComparison.OrdinalIgnoreCase);
                }
                world.SkillResponded+=Reply;
                try
                {
                    world.RequestSkill(offer,team.teamRevision,buyer.revision);
                    yield return Wait("Day shop refuses a funded purchase",()=>received);
                    Check("Day restriction debits neither the crew nor the buyer",
                        denied && team.Treasury.Equals(SkillTreeDefinition.Get(offer).Cost) && !buyer.skills.Contains(offer));
                }
                finally { world.SkillResponded-=Reply; team.Treasury=original; }
                // Advance the fixture's clock. The regular feeding and night transitions
                // still run on the server and publish the shop state to both players.
                team.dayElapsed=team.feedingTimer.hiddenFeedingTime;
                yield return Wait("Server opens feeding before the night shift",()=>team.gamePhase==GameCyclePhase.Feeding);
            }
            if(team.gamePhase==GameCyclePhase.Feeding && !team.feedingStarted)
            {
                team.offeringPoints=Math.Max(team.offeringPoints,team.cycleRequiredFood);
                Check("Expedition accepts the crew's prepared meal",
                    team.TryStartFeeding(team.offeringPoints,world.progression));
            }
            yield return Wait("Both skill stations receive the active night shift",
                ()=>team.gamePhase==GameCyclePhase.Night && world.View?.gamePhase==GameCyclePhase.Night &&
                    RemoteTeam()?.gamePhase==GameCyclePhase.Night);
        }

        IEnumerator RunTrial()
        {
            yield return Wait("Distinct connected Windows players with private progress",
                () =>
                {
                    world=RaidWorld.Instance;
                    if(world?.Team==null || Ui?.Context?.Connected!=true)return false;
                    host=Ui.Context.Player;
                    peer=DiverMotor.ServerDivers.Find(d=>d!=null && !d.IsOwner);
                    return peer!=null && world.Team.Player(world.ProgressKey(host))!=null
                        && world.Team.Player(world.ProgressKey(peer))!=null && Remote()?.localProgress!=null;
                },55);
            var a=world.Team.Player(world.ProgressKey(host));
            var b=world.Team.Player(world.ProgressKey(peer));
            var registeredProfiles=new HashSet<string>(world.Team.players.Select(p=>p.key));
            Check("Two distinct profile bindings",a!=b && registeredProfiles.Contains(a.key) && registeredProfiles.Contains(b.key));
            station=ShipConsole.Stations.Single(s=>s.kind==ShipConsoleKind.SkillTree);
            Check("One progression station, decorative workshop cannot receive commands",
                !ShipConsole.Stations.Any(s=>s.kind==ShipConsoleKind.Workshop));
            Transform screen=station.screenAnchor;
            host.Teleport(screen.position-screen.forward*1.71f+screen.right*.64f-Vector3.up*.38f);
            peer.Teleport(screen.position-screen.forward*1.66f-screen.right*.72f-Vector3.up*.39f);
            yield return Wait("Both players near the physical monitor",()=>host.IsInside && peer.IsInside &&
                station.InRange(host) && station.InRange(peer),10);
            yield return new WaitForSecondsRealtime(.5f);

            yield return AimHost(screen);
            Ui.QaPointAtMonitor();
            yield return Send("reticle_aim",station.name);
            yield return Send("reticle_hover");
            yield return Wait("Two clients using the physical V6 station",()=>Ui.Page==UiPage.SkillTree && Remote()?.page=="SkillTree");

            var offer=SkillTreeDefinition.Id(SkillLine.Nutrition,1);
            var cost=SkillTreeDefinition.Get(offer).Cost;
            world.Team.Treasury=new MaterialCost(10000000,10000000,10000000,10000000);
            world.Team.gamePhase=GameCyclePhase.Day;
            world.Team.dayElapsed=0;
            yield return new WaitForSecondsRealtime(.45f);
            int revision=world.Team.teamRevision;
            var funds=world.Team.Treasury;
            world.RequestSkill(offer,revision,a.revision);
            yield return new WaitForSecondsRealtime(.45f);
            Check("Day rejects a funded team purchase",!world.Team.teamSkills.Contains(offer) && world.Team.Treasury.Equals(funds));

            world.Team.gamePhase=GameCyclePhase.Night;
            world.Team.nightRemaining=600;
            yield return Wait("Night replicated to the peer",()=>RemoteTeam()?.gamePhase==GameCyclePhase.Night);
            yield return ClickHost("Skill category 0");
            yield return ClickHost("Skill category 2");
            yield return ClickHost("fins.fins1",true);
            yield return Wait("Local rank applied",()=>a.skills.Contains(SkillTreeDefinition.Id(SkillLine.Fins,1)));
            Check("Personal speed rank belongs only to its buyer",SkillTreeDefinition.Rank(b.skills,SkillLine.Fins)==0);
            Ui.skills.Back();
            Ui.skills.Back();
            yield return new WaitForSecondsRealtime(.45f);
            yield return ClickHost("Skill category 1");
            yield return ClickPeer("Skill category 1");
            yield return ClickHost("Skill category 3");
            yield return ClickPeer("Skill category 3");
            yield return AimHost(Ui.skills.graph.GetComponentsInChildren<UiSkillNodeView>().Single(node=>node.skill==offer).transform);
            yield return Send("reticle_aim","feed.prep1");
            funds=world.Team.Treasury;
            revision=world.Team.teamRevision;
            if(recordClip)
            {
                recording=true;
                StartCoroutine(CaptureClip());
            }
            var input = QueuePeer("reticle_buy");
            Check("Host held the team perk on the physical monitor",Ui.QaBuyReticle());
            yield return Wait("Both gestures submitted",()=>Remote()?.request==input);
            yield return Wait("The team rank replicated",()=>world.View.teamSkills.Contains(offer) && RemoteTeam()?.teamSkills.Contains(offer)==true);
            Check("Simultaneous team purchase debited exactly once",
                world.Team.Treasury.Equals(funds.Subtract(cost)) && world.Team.teamRevision==revision+1 &&
                RemoteTeam().Treasury.Equals(world.Team.Treasury));
            recording=false;
            report.branch=new FrameSample();
            yield return MeasureFrames(report.branch);
        }
    }
}
#endif
