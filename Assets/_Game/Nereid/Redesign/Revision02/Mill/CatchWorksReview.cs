#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using Raid.Factory;
using Raid.UI;
using UnityEngine;

namespace Raid.Nereid
{
    // Records the actual local player's game camera and observes the individual live cargo
    // models on the native processing route. Stock and funds for the fully repaired press are supplied by the fixture.
    internal static class CatchWorksReview
    {
        const int Count=8;
        const long First=702002100;
        static double Now=>Time.realtimeSinceStartupAsDouble;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static async void Begin()
        {
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-nereid-four-lane-review");
            if(at<0 || at+1>=args.Length)return;
            string folder=Path.GetFullPath(args[at+1]);Directory.CreateDirectory(folder);
            string status="FAILED";
            try
            {
                var result=await Record(folder);
                status="PASSED "+result;
                Debug.Log("[CATCH WORKS] "+status);
            }
            catch(Exception ex){status+=" "+ex;Debug.LogError("[CATCH WORKS] "+status);}
            finally
            {
                FishingRecorder.Stop();
                File.WriteAllText(Path.Combine(folder,"result.txt"),status);
                Application.Quit(status.StartsWith("PASSED",StringComparison.Ordinal)?0:1);
            }
        }

        static async Awaitable<string> Record(string folder)
        {
            Application.runInBackground=true;
            double timeout=Now+100;
            while(!UiRoot.Instance || !UiRoot.Instance.Context.Player || !UiRoot.Instance.Context.Player.IsOwner ||
                !RaidWorld.Instance || !RaidWorld.Instance.IsClientInitialized || !RaidWorld.Instance.IsServerInitialized ||
                !NereidVessel.Active || RaidWorld.Instance.TravelRemaining>0)
            {
                if(Now>timeout)throw new TimeoutException("Expected a local host with an owned player in the ship.");
                await Awaitable.NextFrameAsync();
            }
            var world=RaidWorld.Instance;
            var host=UiRoot.Instance.Context.Player;
            var hull=NereidVessel.Active.transform;
            var mill=UnityEngine.Object.FindAnyObjectByType<FactoryVisuals>();
            var shoal=UnityEngine.Object.FindAnyObjectByType<WetCargoShoal>();
            var assembly=UnityEngine.Object.FindAnyObjectByType<CatchMillMotion>();
            if(!assembly || assembly.tracks.Length!=4 || !shoal || mill.processingLanes.Length!=4)
                throw new InvalidOperationException("Four installed working lines and the live tank shoal are required.");
            if(world.Team.tank.Count!=0 || world.ProcessingRoute.active || world.FeedingRoute.active)
                throw new InvalidOperationException("A fresh disposable save with an empty tank is required.");
            world.FundCatchWorksRepairs();
            world.StageCatchWorks(First,Count);
            timeout=Now+10;
            while(Enumerable.Range(0,Count).Any(i=>!shoal.ModelFor(First+i)))
            {
                if(Now>timeout)throw new TimeoutException("The player's view did not receive all eight tank models.");
                await Awaitable.NextFrameAsync();
            }
            var models=Enumerable.Range(0,Count).Select(i=>shoal.ModelFor(First+i)).ToArray();
            host.Teleport(hull.TransformPoint(new Vector3(-1.88f,.48f,-11.99f)));
            var target=hull.TransformPoint(new Vector3(-4.42f,.57f,-11.99f));
            host.LookAtConsole(target);
            var recorder=FishingRecorder.Begin(Path.Combine(folder,"frames"),80,24,true);
            int startingBiomass=world.Team.biomass;
            float leftLoad=0,rightLoad=0,peakSpeed=0,coastTravel=0;
            bool runUp=false,coast=false;
            string mechanical="";
            if(!world.StartCatchWorks(First,Count))throw new InvalidOperationException("The ordinary separation confirmation rejected the batch.");
            bool captured=false;
            string specimen="";
            var lastPosition=new float[4];
            int movingMask=0;
            var recorded=new bool[4];
            double started = Now;
            timeout=Now+80;
            using(var trace=new StreamWriter(Path.Combine(folder,"lanes.tsv")))
            {
                trace.WriteLine("frame\tstageProgress\tcargoId\tlane\ttravel\tworldX\tworldY\tworldZ");
                while(world.ProcessingRoute.active)
                {
                    if(Now>timeout)throw new TimeoutException("The running production batch stopped advancing.");
                    await Awaitable.NextFrameAsync();
                    if(mill.workingDrive)
                    {
                        float speed=assembly.Speed;
                        peakSpeed=Mathf.Max(peakSpeed,speed);
                        runUp|=speed>.04f && speed<.96f && Now-started<2f;
                        leftLoad=Mathf.Max(leftLoad,assembly.BankLoad(0));
                        rightLoad=Mathf.Max(rightLoad,assembly.BankLoad(1));
                    }
                    var seen=new long[4];
                    for(int i=0;i<Count;i++)
                    {
                        var model=shoal.ModelFor(First+i);
                        if(!model)continue;
                        if(model!=models[i])throw new InvalidOperationException("Cargo presenter replaced body "+(First+i));
                        int lane=Locate(mill,model.position,out var fraction);
                        if(lane<0)continue;
                        var active = world.ProcessorLane(lane);
                        if (active.fishId != First+i)
                            throw new InvalidOperationException($"Fish {First+i} visible on wrong conveyor {lane+1}");
                        seen[lane]=First+i;
                        if(i<4)
                        {
                            if(recorded[lane] && fraction-lastPosition[lane]>.06f)movingMask|=1<<lane;
                            if(!recorded[lane])lastPosition[lane]=fraction;
                            recorded[lane]=true;
                        }
                        Vector3 pos=model.position;
                        trace.WriteLine(FormattableString.Invariant($"{Time.frameCount}\t{active.progress:F3}\t{First+i}\t{lane+1}\t{fraction:F3}\t{pos.x:F3}\t{pos.y:F3}\t{pos.z:F3}"));
                    }
                    if(!captured && seen.All(id=>id!=0))
                    {
                        host.LookAtConsole(target);
                        UiQaProbe.CaptureArtView(Path.Combine(folder,"N16.png"));
                        specimen=string.Join(", ",seen);captured=true;
                    }
                }
            }
            if(mill.workingDrive)
            {
                var start=assembly.ShaftSeconds;
                timeout=Now+8;
                while(assembly.Speed>.001f && Now<timeout)
                {
                    coast|=assembly.Speed>.03f && assembly.Speed<.92f;
                    await Awaitable.NextFrameAsync();
                }
                coastTravel=assembly.ShaftSeconds-start;
                mechanical=FormattableString.Invariant($" Run-up={runUp}, peak={peakSpeed:F2}, pressure banks={leftLoad:F2}/{rightLoad:F2}, organic/rinse strikes={mill.OrganicStrikes}/{mill.RinseStrikes}, coast shaft seconds={coastTravel:F3}, rest={assembly.Speed:F3}.");
                if(!runUp || peakSpeed<.99f || leftLoad<.45f || rightLoad<.45f || mill.OrganicStrikes<4 ||
                   mill.RinseStrikes<4 || !coast || coastTravel<.12f || assembly.Speed>.001f)
                    throw new InvalidOperationException("Mill drive observations:"+mechanical);
            }
            FishingRecorder.Stop();
            timeout=Now+5;
            while(!recorder.Drained && Now<timeout)await Awaitable.NextFrameAsync();
            if(!captured || movingMask!=15 || recorder.Frames<8 || world.Team.tank.Count!=0 ||
               world.Team.biomass<=startingBiomass)
                throw new InvalidOperationException($"Four lanes visible={captured}, four moved={movingMask}, frames={recorder.Frames}, stock={world.Team.tank.Count}, biomass={world.Team.biomass-startingBiomass}.");
            return $"Four simultaneous cargo IDs [{specimen}], eight consumed once, biomass +{world.Team.biomass-startingBiomass}, {recorder.Frames} owned camera frames."+mechanical;
        }

        internal static int Locate(FactoryVisuals mill,Vector3 position,out float progress)
        {
            // Observe the actual nearest tread. It must match the server reservation.
            int found=-1;
            float nearest=.39f;
            progress=0;
            for(int i=0;i<mill.processingLanes.Length;i++)
            {
                var lane=mill.processingLanes[i];
                Vector3 path=lane.intake.position-lane.landing.position;
                float t=Vector3.Dot(position-lane.landing.position,path)/path.sqrMagnitude;
                if(t<.015f || t>.99f)continue;
                float distance=Vector3.Distance(position,lane.landing.position+path*t);
                if(distance>=nearest)continue;
                nearest=distance;found=i;progress=t;
            }
            return found;
        }
    }
}

namespace Raid
{
    public sealed partial class RaidWorld
    {
        internal void FundCatchWorksRepairs()
        {
            if (team.players.Count == 0) throw new InvalidOperationException("The local host needs a campaign profile.");
            var buyer = team.players[0];
            foreach (var line in new[] { SkillLine.ProcessorRepair, SkillLine.ProcessingSpeed })
                for (int rank = team.TeamRank(line) + 1; rank <= 3; rank++)
                {
                    var id = SkillTreeDefinition.Id(line,rank);
                    var before = team.Treasury;
                    team.Treasury = before.Add(SkillTreeDefinition.Get(id).Cost);
                    if (team.TryPurchase(buyer,id,team.teamRevision,buyer.revision,progression,SaveTransaction,out string reason))
                        continue;
                    team.Treasury = before;
                    throw new InvalidOperationException("Workshop fixture purchase failed: " + reason);
                }
            Publish();
        }

        internal void StageCatchWorks(long first,int count)
        {
            string[] species={"Bristlefish","Needlefish","Lanternfish","Sailray"};
            for(int i=0;i<count;i++)
                if(!team.Deposit(new CatchItem(first+i,3,1,2,1,1,1,1,species[i%4]),progression))
                    throw new InvalidOperationException("Tank rejected the catch "+(first+i));
            Publish();
        }

        internal bool StartCatchWorks(long first,int count)
        {
            for(int i=0;i<count;i++)
                if(!ChooseFishRoute(first+i,CatchDestination.Process))return false;
            bool success=CommitFishDispatch(CatchDestination.Process);
            Publish();return success;
        }
    }
}
#endif
