#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static async void RunOceanPatrolTrial()
        {
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-raid-ocean-patrol-trial");
            if(at<0 || at+1>=args.Length)return;
            var folder=Path.GetFullPath(args[at+1]);
            Directory.CreateDirectory(folder);
            var result=new List<string>();
            bool passed=false;
            try
            {
                int saveAt=Array.IndexOf(args,"-raid-save");
                if(saveAt<0 || saveAt+1>=args.Length || Path.GetFullPath(args[saveAt+1])!=Path.Combine(folder,"campaign.json"))
                    throw new InvalidOperationException("Supply a disposable campaign in the trial folder.");
                await WaitForPatrolTrial(()=>RaidWorld.Instance && RaidWorld.Instance.NetworkObject && RaidWorld.Instance.IsServerInitialized &&
                    RaidWorld.Instance.Team!=null && DiverMotor.ServerDivers.Count==1,40);
                var world=RaidWorld.Instance;
                var director=world.threats;
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                bool hunt=Array.IndexOf(args,"-raid-patrol-astern")>=0;
                if(hunt)await PatrolAstern(world,director,result);
                for(int tier=1;!hunt && tier<=2;tier++)
                {
                    if(world.CurrentDepth!=tier)
                    {
                        typeof(RaidWorld).GetField("pendingDepth",flags).SetValue(world,tier);
                        typeof(RaidWorld).GetMethod("CompleteTravel",flags).Invoke(world,null);
                    }
                    await WaitForPatrolTrial(()=>director.attackers.Count(a=>a.data.ocean)==5,26,()=>
                        $"Depth {tier}: {string.Join(", ",director.attackers.Where(a=>a.data.ocean).Select(a=>a.data.kind))}; " +
                        $"kelp {director.kelpCover.Count}, ledges {director.reefLedges.Count}.");
                    var actors=director.attackers.Where(a=>a.data.ocean).ToArray();
                    var previous=actors.Select(a=>a.data.position).ToArray();
                    var travel=new float[actors.Length];
                    var stopped=new float[actors.Length];
                    var longest=new float[actors.Length];
                    for(int frame=0;frame<48;frame++)
                    {
                        await Awaitable.WaitForSecondsAsync(.25f);
                        if(director.Reef.HasKraken || director.Reef.KrakenPhase!=0 || director.Reef.HasClam || director.Reef.HasEel || director.ExtraNightEelActive)
                            throw new InvalidOperationException($"Depth {tier} spawned a retired reef encounter.");
                        for(int i=0;i<actors.Length;i++)
                        {
                            var a=actors[i].data;
                            float moved=Vector3.Distance(previous[i],a.position);
                            travel[i]+=moved;
                            stopped[i]=moved<.08f?stopped[i]+.25f:0;
                            longest[i]=Mathf.Max(longest[i],stopped[i]);
                            previous[i]=a.position;
                            if(!MarineSpawn.WithinExpedition(a.position,a.scale))
                                throw new InvalidOperationException($"{a.kind} at depth {tier} exceeded expedition bounds at {a.position:F3}, scale {a.scale:F3}, spawn {actors[i].exit:F3}.");
                            if(!SquidScenery.PredatorFits(a.kind,a.position,Quaternion.LookRotation(a.forward),a.scale))
                                throw new InvalidOperationException($"{a.kind} at depth {tier} entered scenery at {a.position:F3}, heading {a.forward:F3}, scale {a.scale:F3}.");
                        }
                    }
                    for(int i=0;i<actors.Length;i++)
                    {
                        var actor=actors[i];
                        result.Add($"Depth {tier}, {actor.data.kind}: {travel[i]:F2} m swum; {longest[i]:F2}s longest stop.");
                        bool roaming=actor.data.kind is DefenseSpecies.Rammer or DefenseSpecies.Stalker;
                        if(travel[i]<(roaming?20:5) || longest[i]>(roaming?3.6f:4.8f))
                            throw new InvalidOperationException($"{result[^1]} Last goal {actor.patrolPoint:F2}; position {actor.data.position:F2}; home {actor.exit:F2}.");
                    }
                }
                passed=true;
            }
            catch(Exception exception){result.Add(exception.ToString());Debug.LogException(exception);}
            File.WriteAllLines(Path.Combine(folder,"patrol.txt"),result.Prepend(passed?"PASS":"FAIL"));
            if(!Application.isEditor)Application.Quit(passed?0:1);
        }

        static async Awaitable PatrolAstern(RaidWorld world,ThreatDirector director,List<string> result)
        {
            DiverMotor diver=null;
            await WaitForPatrolTrial(()=>
            {
                director=world.threats;
                if(!director || !director.IsServerInitialized || !Nereid.NereidDeckNavigation.Active)return false;
                diver=DiverMotor.ServerDivers.FirstOrDefault(player=>player && player.IsServerInitialized && player.IsOwner);
                return diver && world.TravelRemaining<=0;
            },30,()=>"The local host diver and authored deck did not finish loading.");
            var safe=Nereid.NereidDeckNavigation.CrewSpawn(0,diver.transform.position);
            diver.Teleport(safe);
            DefenseAttacker stalker=null;
            Vector3 exterior=default;
            float swimmerDistance=0,waypointDistance=0,startDistance=0;
            double nextSample=0;
            await WaitForPatrolTrial(()=>
            {
                if(director.DefenseClock<nextSample || !diver.IsInside)return false;
                nextSample=director.DefenseClock+.22;
                stalker=director.attackers.Find(x=>x.data.ocean && x.data.kind==DefenseSpecies.Stalker);
                if(stalker==null || stalker.target || stalker.data.pose!=AttackerPose.Approach)return false;
                var leg=stalker.patrolPoint-stalker.patrolLegStart;
                if(leg.sqrMagnitude<17*17)return false;
                for(int i=0;i<7;i++)
                {
                    float yaw=((i+1)/2)*(i%2==0?12:-12);
                    var behind=Quaternion.AngleAxis(yaw,Vector3.up)*-leg.normalized;
                    var feet=stalker.data.position+behind*(director.defenseTuning.oceanHuntRadius+1.3f)-Vector3.up*.55f;
                    waypointDistance=Vector3.Distance(feet,stalker.patrolPoint);
                    if(waypointDistance<director.defenseTuning.oceanTerritoryRadius+1 ||
                        !MarineSpawn.InOpenWater(world.CurrentDepth,feet,.65f) ||
                        !director.ClearDefenseLine(stalker.data.position,feet+Vector3.up*.55f,diver))continue;
                    exterior=feet;
                    swimmerDistance=Vector3.Distance(feet,stalker.data.position);
                    startDistance=Vector3.Distance(feet,stalker.patrolLegStart);
                    return true;
                }
                return false;
            },52,()=>"No exposed astern approach on a live Stalker patrol leg.");
            int identity=stalker.data.id;
            int bite=director.BiteSequence;
            diver.Teleport(exterior);
            await WaitForPatrolTrial(()=>stalker.target==diver && director.TryDefenseFight(identity,out var replica) &&
                replica.huntedOwnerPlusOne==diver.OwnerId+1 && director.OceanAttackNear(diver.transform.position,diver.OwnerId),
                4,()=>$"Actor {identity} failed to acquire the exposed diver at {swimmerDistance:F1} m, {waypointDistance:F1} m from waypoint.");
            result.Add($"Wild Stalker {identity} acquired an exposed diver {swimmerDistance:F1} m away, {startDistance:F1} m from the start and {waypointDistance:F1} m from its waypoint.");
            await WaitForPatrolTrial(()=>Vector3.Distance(stalker.data.position,diver.transform.position)<swimmerDistance-1 ||
                stalker.data.pose==AttackerPose.Windup,8,()=>"The same Stalker did not close the distance.");
            diver.Teleport(safe);
            await WaitForPatrolTrial(()=>diver.IsInside && !stalker.target &&
                director.TryDefenseFight(identity,out var actor) && actor.huntedOwnerPlusOne==0,4,()=>"The protected diver retained aggro.");
            if(director.BiteSequence!=bite || !stalker.data.ocean)
                throw new InvalidOperationException("The same roaming Stalker must give up before damaging the sheltered player.");
            result.Add($"Returning aboard ends the pursuit. Actor {identity} remains on its patrol.");
        }

        static async Awaitable WaitForPatrolTrial(Func<bool> condition,float limit,Func<string> details=null)
        {
            float deadline=Time.realtimeSinceStartup+limit;
            while(!condition())
            {
                if(Time.realtimeSinceStartup>=deadline)throw new TimeoutException(details?.Invoke() ?? "The campaign did not become ready.");
                await Awaitable.NextFrameAsync();
            }
        }
    }
}
#endif
