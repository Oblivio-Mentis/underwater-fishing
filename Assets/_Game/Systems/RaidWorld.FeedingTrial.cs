#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Raid
{
    internal sealed class FeedingCycleTrial : MonoBehaviour
    {
        internal static bool Active { get; private set; }
        internal static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath,"../.studioigor/feeding-review"));
        internal static string SavePath { get; private set; }
        [Serializable] sealed class Report
        {
            public string status="running",error="";
            public List<string> checks=new();
        }
        readonly Report report=new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Arm()
        {
            Active=File.Exists(Path.Combine(Folder,"run.on"));
            if(!Active)return;
            Directory.CreateDirectory(Folder);
            SavePath=Path.Combine(Folder,"campaign-"+Guid.NewGuid().ToString("N")+".json");
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if(Active)new GameObject("Adaptive feeding playtest").AddComponent<FeedingCycleTrial>();
        }
        void Start()=>StartCoroutine(Drive());
        void Check(bool success,string message)
        {
            if(!success)throw new InvalidOperationException(message);
            report.checks.Add(message);
        }
        void BuyProcessorRank(RaidWorld world, int rank)
        {
            var team = world.Team;
            var buyer = team.RegisterPlayer("feeding-trial");
            var id = SkillTreeDefinition.Id(SkillLine.ProcessingSpeed, rank);
            var cost = SkillTreeDefinition.Get(id).Cost;
            var before = team.Treasury;
            team.Treasury = before.Add(cost);
            Check(team.TryPurchase(buyer, id, team.teamRevision, buyer.revision, world.progression, null, out _) &&
                team.Treasury.Equals(before) && team.TeamRank(SkillLine.ProcessingSpeed) == rank,
                $"Funded processor rank {rank} bought during {team.gamePhase}");
        }
        void Write()=>File.WriteAllText(Path.Combine(Folder,"playmode.json"),JsonUtility.ToJson(report,true));
        IEnumerator Drive()
        {
            var task=Run();
            while(true)
            {
                object next;
                try { if(!task.MoveNext())break;next=task.Current; }
                catch(Exception e){report.status="failed";report.error=e.ToString();Write();Debug.LogError("[FeedingTrial] "+e);yield break;}
                yield return next;
            }
            report.status="passed";Write();Debug.Log("[FeedingTrial] Passed "+report.checks.Count+" checks.");
        }
        IEnumerator Run()
        {
            float end=Time.realtimeSinceStartup+60;
            RaidWorld world;
            while(!(world=RaidWorld.Instance) || !world.NetworkObject || !world.IsServerInitialized || world.Team==null || DiverMotor.ServerDivers.Count==0 || world.TravelRemaining>0)
            {
                if(Time.realtimeSinceStartup>end)throw new TimeoutException("Local host startup");
                var session=FindAnyObjectByType<RaidSession>();
                if(session && session.manager && session.manager.ServerManager!=null && !session.manager.ServerManager.Started && !session.Busy)session.HostLocal();
                yield return null;
            }
            Check(Path.GetFullPath(SavePath).StartsWith(Folder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"Disposable campaign outside player saves");
            world.PrepareAdaptiveFeedingTrial();
            yield return new WaitForSeconds(.4f);
            Check(world.View?.gamePhase==GameCyclePhase.Day,"FishNet snapshot confirms day");
            BuyProcessorRank(world, 1);
            ScreenCapture.CaptureScreenshot(Path.Combine(Folder,"day.png"));
            end=Time.realtimeSinceStartup+14;
            while(world.Team.gamePhase==GameCyclePhase.Day)
            {if(Time.realtimeSinceStartup>end)throw new TimeoutException("Day deadline");yield return null;}
            Check(world.Team.gamePhase==GameCyclePhase.Feeding,"Hidden deadline requests feeding");
            Check(world.Team.feedingStartRemaining>44,"Start window begins at 45 seconds");
            ScreenCapture.CaptureScreenshot(Path.Combine(Folder,"feeding.png"));
            world.Team.feedingStartRemaining=1;
            Check(world.DispatchAdaptiveFeedingTrial(),"Existing feeding dispatch starts with one second left");
            yield return new WaitForSeconds(1.3f);
            Check(world.FishRoute.active && world.Team.gamePhase==GameCyclePhase.Feeding,"Pipe keeps running beyond original start deadline");
            end=Time.realtimeSinceStartup+25;
            while(world.Team.gamePhase!=GameCyclePhase.Night)
            {if(Time.realtimeSinceStartup>end)throw new TimeoutException("Feeding pipe completion");yield return null;}
            Check(world.Team.feedingHistory.Count==1 && world.Team.feedingHistory[0].saturation>=1,"Delivered fish completes full feeding and history");
            Check(world.Team.nightRemaining>178 && world.Team.nightRemaining<=180,"Night begins at 180 seconds after the pipe drains");
            BuyProcessorRank(world, 2);
            yield return new WaitForSeconds(2);
            Check(world.View.gamePhase==GameCyclePhase.Night && (world.View.feedingTimer==null || world.View.feedingTimer.hiddenFeedingTime==0),"Client receives night without hidden algorithm");
            Check(!FishActor.ServerSchool.Any(f=>f && f.IsFreeSwimming),"Night suppresses all free swimming fish");
            yield return new WaitForSeconds(1.3f);
            Check(world.threats && world.threats.Reef.Active && !world.threats.Reef.Deep &&
                !world.threats.HasRetiredRiftCreature() && !world.threats.Reef.HasClam &&
                !world.threats.Reef.HasEel && !world.threats.ExtraNightEelActive,"Shallow night leaves retired encounters absent");
            world.StageDeepNightFeedingTrial();
            yield return new WaitForSeconds(1.3f);
            Check(world.CurrentDepth==2 && world.threats.Reef.Active && world.threats.Reef.Deep &&
                !world.threats.HasRetiredRiftCreature() && !world.threats.Reef.HasClam &&
                !world.threats.Reef.HasEel && !world.threats.ExtraNightEelActive,"Deep night leaves retired encounters absent");
            ScreenCapture.CaptureScreenshot(Path.Combine(Folder,"night.png"));
            var debugPanel=new Raid.UI.CheatPanel(Raid.UI.UiRoot.Instance);
            debugPanel.Open(DiverMotor.ServerDivers.First(d=>d && d.IsOwner));
            debugPanel.Refresh();
            yield return new WaitForSeconds(.7f);
            debugPanel.Refresh();
            ScreenCapture.CaptureScreenshot(Path.Combine(Folder,"cheats.png"));
            yield return null;
            debugPanel.Close();
            world.PrepareSleepAdaptiveFeedingTrial();
            yield return new WaitForSeconds(.6f);
            Raid.UI.UiRoot.Instance.UseConsole(ShipConsole.Stations.First(s=>s && s.kind==ShipConsoleKind.Depths));
            yield return new WaitForSeconds(.3f);
            var sleep=Raid.UI.UiRoot.Instance.GetComponentsInChildren<UnityEngine.UI.Button>().First(b=>b.name=="GoToSleep");
            Check(sleep.interactable,"Navigation monitor exposes the night sleep button");
            ScreenCapture.CaptureScreenshot(Path.Combine(Folder,"sleep.png"));
            sleep.onClick.Invoke();
            yield return new WaitForSeconds(2);
            Check(world.View.gamePhase==GameCyclePhase.Day,"New day synchronizes to the client");
            BuyProcessorRank(world, 3);
            Check(!world.threats.Reef.HasEel && !world.threats.ExtraNightEelActive,"Dawn keeps both eel populations absent");
            ScreenCapture.CaptureScreenshot(Path.Combine(Folder,"new-day.png"));
        }
    }

    public sealed partial class RaidWorld
    {
        internal void PrepareAdaptiveFeedingTrial()
        {
            progression=Instantiate(progression);
            progression.feeding.minFeedingTime=5;
            progression.feeding.maxFeedingTime=8;
            progression.feeding.acceleratedChance=0;
            team.BeginFeedingDay(progression,FeedingRoll);
            var specimen=FishActor.ServerSchool.First(f=>f && f.offering>0);
            int food=0;
            for(int i=0;food<team.cycleRequiredFood && i<24;i++)
            {
                var fish=specimen.ToCargo(710000+i);
                fish.destination=CatchDestination.Feed;
                if(!team.Deposit(fish,progression))throw new InvalidOperationException("Trial reservoir is full");
                food+=team.FoodValue(fish,progression);
            }
            Publish();
        }
        internal bool DispatchAdaptiveFeedingTrial()=>CommitFishDispatch(CatchDestination.Feed);
        internal void StageDeepNightFeedingTrial()
        {
            team.teamSkills.Add(SkillTreeDefinition.Id(SkillLine.Hull,1));
            pendingDepth=2;
            CompleteTravel();
        }
        internal void PrepareSleepAdaptiveFeedingTrial()
        {
            var diver=DiverMotor.ServerDivers.First(d=>d && d.IsOwner);
            var station=ShipConsole.Stations.First(s=>s && s.kind==ShipConsoleKind.Depths);
            // Stage a valid onboard position; RequestSleep itself still validates the sender and console.
            var face=station.screenAnchor;
            diver.Teleport(face.position-face.forward*1.8f-Vector3.up*.6f);
            diver.LookAtConsole(face.position);
        }
    }
}
#endif
