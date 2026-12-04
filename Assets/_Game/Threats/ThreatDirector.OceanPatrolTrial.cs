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
                    RaidWorld.Instance.Team!=null && DiverMotor.ServerDivers.Count>=1,40);
                var world=RaidWorld.Instance;
                var director=world.threats;
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                bool hunt=Array.IndexOf(args,"-raid-patrol-astern")>=0;
                bool pressure=Array.IndexOf(args,"-raid-reef-pressure")>=0;
                bool remora=Array.IndexOf(args,"-raid-remora-chase")>=0;
                if(remora)await RemoraChaseTrial(world,director,result);
                else if(pressure)await ReefPressureTrial(world,director,result,Array.IndexOf(args,"-raid-pressure-coop")>=0);
                else if(hunt)await PatrolAstern(world,director,result);
                for(int tier=1;!hunt && !pressure && !remora && tier<=2;tier++)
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

        static async Awaitable RemoraChaseTrial(RaidWorld world,ThreatDirector d,List<string> result)
        {
            await WaitForPatrolTrial(()=>d && d.Reef.Active && d.oceanRandom!=null && world.TravelRemaining<=0,30);
            // travelDisplay starts at zero while the first depth transition is pending.
            // CompleteTravel teleports the divers and retires every pre-placement ocean actor.
            string Placement()=> $"t={Time.realtimeSinceStartupAsDouble:F3} frame={Time.frameCount} " +
                $"depth={world.CurrentDepth} published={world.PublishedDepth} seed={world.WorldSeed} " +
                $"built={Nereid.ProceduralReef.Active?.CompletedSeed} loading={UI.UiInputGate.WorldLoading}";
            result.Add("Initial ocean tick: "+Placement());
            await WaitForPatrolTrial(()=>world.WorldSeed!=0 && world.PublishedDepth==world.CurrentDepth &&
                Nereid.ProceduralReef.Active && Nereid.ProceduralReef.Active.CompletedSeed==world.WorldSeed &&
                Nereid.ProceduralReef.Active.TryGetComponent<Nereid.NereidReef>(out var reef) && reef.CollisionReady(world.CurrentDepth) &&
                !UI.UiInputGate.WorldLoading && d.Reef.Active && d.oceanRandom!=null,90,Placement);
            result.Add("Playable coast: "+Placement());
            if(world.IsNight || d.DefenseActive)throw new InvalidOperationException("The trial requires a quiet daytime reef.");
            var diver=DiverMotor.ServerDivers.First();
            var card=d.defenseTuning.For(DefenseSpecies.Remora);
            float scale=OceanScale(card);
            Vector3 from=default,to=default;
            for(int i=0;i<120 && from==default;i++)
            {
                var radial=Quaternion.AngleAxis(i*137.5f,Vector3.up)*Vector3.forward;
                var point=d.DefenseCenter+radial*Mathf.Min(65+i%32,MarineSpawn.ExpeditionRadius-25);
                if(!MarineSpawn.Floor(world.CurrentDepth,point,out var floor))continue;
                point.y=floor.point.y+10;
                var aim=Vector3.Cross(Vector3.up,radial);
                var target=point+aim*18;
                if(!MarineSpawn.InOpenWater(world.CurrentDepth,point,1.3f) ||
                    !MarineSpawn.InOpenWater(world.CurrentDepth,target,1.3f) || d.CreaturesNear(target)>0 ||
                    !SquidScenery.PredatorFits(card.kind,point,Quaternion.LookRotation(aim),scale) ||
                    !SquidScenery.ClearTube(point,target,3f) || !d.DefensePathClear(point,target))continue;
                from=point;to=target;
            }
            if(from==default)throw new InvalidOperationException("No clear 18 m swim lane on the test reef.");
            var wall=new GameObject("QA sight obstruction");
            wall.transform.SetPositionAndRotation((from+to)*.5f,Quaternion.LookRotation(to-from));
            var blocker=wall.AddComponent<BoxCollider>();
            blocker.size=new Vector3(14,12,.8f);
            try
            {
                var a=d.SpawnOceanPredator(card,from);
                diver.Teleport(to-Vector3.up*.55f);
                Physics.SyncTransforms();
                double since=d.DefenseClock;
                string Trace()
                {
                    Vector3 pos=a.data.position, chest=CaptiveChest(diver), path=a.waypoint-pos;
                    bool live=d.attackers.Contains(a);
                    var block=path.sqrMagnitude>.0001f &&
                        d.DefenseObstacle(pos,path.normalized,Mathf.Min(.65f,path.magnitude),diver,out var obstacle)
                        ?obstacle.collider.name:"none";
                    return $"sim={d.DefenseClock-since:F3}s actor={a.data.id} live={live} age={a.life:F2} pose={a.data.pose} " +
                        $"owner={a.target?.OwnerId} victim={a.data.victim} inTerritory={d.OceanQuarryInReach(a,diver)} " +
                        $"los={d.ClearDefenseLine(pos,chest,diver)} inside={diver.IsInside} diverGrip={diver.RaidCaptive} " +
                        $"distance={Vector3.Distance(pos,chest):F2} speed={a.data.velocity.magnitude:F2} " +
                        $"actorPos={pos:F2} chest={chest:F2} waypoint={a.waypoint:F2} pathGoal={a.pathGoal:F2} nextObstacle={block}";
                }
                result.Add("Spawn behind cover: "+Trace());
                while(d.DefenseClock-since<.85)
                {
                    diver.LookAtConsole(a.data.position);
                    if(a.target || d.ClearDefenseLine(a.data.position,CaptiveChest(diver),diver))
                        throw new InvalidOperationException("Remora acquired or saw through the closed obstruction.");
                    await Awaitable.NextFrameAsync();
                }
                result.Add("Ordinary daytime remora did not acquire the target across a solid collider for multiple sight scans.");
                blocker.enabled=false;
                Physics.SyncTransforms();
                float initial=Vector3.Distance(a.data.position,CaptiveChest(diver));
                if(initial<=12 || !d.ClearDefenseLine(a.data.position,CaptiveChest(diver),diver))
                    throw new InvalidOperationException($"Obstruction did not open a distant sight line ({initial:F2} m).");
                await WaitForPatrolTrial(()=>a.target==diver && d.TryDefenseFight(a.data.id,out var replica) &&
                    replica.huntedOwnerPlusOne==diver.OwnerId+1,2.4f,()=>"No confirmed pursuit: "+Trace());
                var start=a.data.position;
                var axis=(CaptiveChest(diver)-start).normalized;
                float closest=initial,lateral=0,peakSpeed=0;
                int aimed=0;
                double mark=d.DefenseClock;
                double nextSample=mark;
                while(d.DefenseClock-mark<5 && closest>6)
                {
                    if(d.DefenseClock>=nextSample)
                    {
                        nextSample=d.DefenseClock+.5;
                        result.Add("Pursuit: "+Trace());
                        if(!d.attackers.Contains(a))
                            throw new InvalidOperationException("The selected actor was retired during pursuit. "+Placement());
                    }
                    diver.LookAtConsole(a.data.position);
                    var gap=a.data.position-CaptiveChest(diver);
                    closest=Mathf.Min(closest,gap.magnitude);
                    lateral=Mathf.Max(lateral,Vector3.ProjectOnPlane(a.data.position-start,axis).magnitude);
                    peakSpeed=Mathf.Max(peakSpeed,a.data.velocity.magnitude);
                    if(Vector3.Dot(diver.AimDirection,gap.normalized)>.89f)aimed++;
                    await Awaitable.NextFrameAsync();
                }
                result.Add("Last pursuit sample: "+Trace());
                result.Add($"Sight restored at {initial:F2} m; distance reached {closest:F2} m, lateral deviation {lateral:F2} m, peak {peakSpeed:F2} m/s, {aimed} aimed frames.");
                if(closest>initial-6 || lateral<.65f || aimed<3 || peakSpeed<5)
                    throw new InvalidOperationException("Remora did not close quickly on a curved course under sustained aim.");
            }
            finally{Destroy(wall);}
        }

        static async Awaitable ReefPressureTrial(RaidWorld world,ThreatDirector d,List<string> result,bool coop)
        {
            await WaitForPatrolTrial(()=>d && d.Reef.Active && d.nextBasePulse>0 &&
                Nereid.NereidDeckNavigation.Active && d.oceanRandom!=null,35);
            var ship=Nereid.NereidVessel.Active;
            if(d.nextBasePulse-d.DefenseClock<155 || d.attackers.Exists(a=>a.populationRole==PopulationRole.Base))
                throw new InvalidOperationException("The first perimeter pulse was not delayed.");
            double first=d.nextBasePulse;
            if(coop)await WaitForPatrolTrial(()=>DiverMotor.ServerDivers.Count==2,90,()=>"Second network player did not join.");
            var crew=DiverMotor.ServerDivers.ToArray();
            // Drive the real scheduler to its due times without making the QA host idle for three minutes.
            double now=first;
            for(int i=0;i<80;i++)
            {
                d.TickReinforcements(now);
                now=d.nextPressureSurvey+.02;
                if(d.baseArrivalsRemaining==0)break;
            }
            int baseCount=d.attackers.Count(a=>a.populationRole==PopulationRole.Base);
            if(baseCount<1 || baseCount>4)
                throw new InvalidOperationException($"Unexpected number of perimeter arrivals: {baseCount}.");
            now=d.nextBasePulse+.05;
            for(int i=0;i<30;i++){d.TickReinforcements(now);now=d.nextPressureSurvey+.05;}
            if(d.attackers.Count(a=>a.populationRole==PopulationRole.Base)>4)
                throw new InvalidOperationException("The next perimeter pulse exceeded the crew-wide cap.");
            result.Add($"{crew.Length} connected divers; first perimeter pulse at {first:F1}, {baseCount} animals, repeat pulse stayed within four.");

            // Place the diver on a real piece of offshore shelf with water on at least two sides.
            Vector3 site=default;
            for(int i=0;i<96 && site==default;i++)
            {
                float radius=Mathf.Min(MarineSpawn.ExpeditionRadius-12,112f+8*(i/24));
                var radial=Quaternion.AngleAxis(i*137.5f,Vector3.up)*Vector3.forward;
                var point=ship.transform.position+radial*radius;
                if(!MarineSpawn.Floor(world.CurrentDepth,point,out var floor))continue;
                point.y=floor.point.y+7;
                if(ship.HullDistanceSquared(point)<Mathf.Pow(d.defenseTuning.isolatedDiverDistance+4,2) ||
                    !MarineSpawn.InOpenWater(world.CurrentDepth,point,1.3f) || d.CreaturesNear(point)>0)continue;
                site=point;
            }
            if(site==default)throw new InvalidOperationException("No far offshore site for this test seed.");
            var starts=crew.Select(p=>p.transform.position).ToArray();
            for(int i=0;i<crew.Length;i++)crew[i].Teleport(site+Vector3.right*i);
            await WaitForPatrolTrial(()=>crew.All(d.IsOffshoreDiver),5);
            d.TickReinforcements(now);
            if(d.attackers.Exists(a=>a.populationRole==PopulationRole.Isolated))
                throw new InvalidOperationException("Offshore reinforcements appeared outside a raid.");
            for(int i=0;i<crew.Length;i++)crew[i].Teleport(starts[i]);
            if(!d.DefenseFixtureBegin(.8f,30))throw new InvalidOperationException("Could not start the authoritative raid.");
            d.DefenseFixtureForceAssault();
            d.oceanRandom??=new System.Random(7122);
            now=d.DefenseClock;
            int before=d.attackers.Count(a=>a.populationRole==PopulationRole.Base);
            for(int i=0;i<10;i++){d.TickReinforcements(now);now=d.nextPressureSurvey+.05;}
            if(d.attackers.Exists(a=>a.populationRole==PopulationRole.Isolated) ||
                d.attackers.Count(a=>a.populationRole==PopulationRole.Base)!=before)
                throw new InvalidOperationException("Reinforcements spawned for the crew at the submarine during a raid.");
            for(int i=0;i<crew.Length;i++)crew[i].Teleport(site+Vector3.right*i);
            if(crew.Any(p=>!d.IsOffshoreDiver(p)) || d.ExposedCrewNear(ship.transform.position))
                throw new InvalidOperationException("A distant swimmer was selected for the submarine assault.");
            for(int i=0;i<80;i++)
            {
                d.TickReinforcements(now);
                now=d.nextPressureSurvey+.05;
            }
            d.PublishAttackers();
            int isolated=d.attackers.Count(a=>a.populationRole==PopulationRole.Isolated);
            if(isolated!=4 || d.AssaultActorCount()!=d.DefenseActorCount || d.SonarActorCount!=d.attackers.Count ||
                crew.Any(p=>d.CreaturesNear(p.transform.position)>4 || !d.isolatedIssued.TryGetValue(p.OwnerId,out int count) || count!=4))
                throw new InvalidOperationException($"Offshore arrivals {isolated}, local {d.CreaturesNear(site)}, HUD {d.DefenseActorCount}, sonar {d.SonarActorCount}.");
            foreach(var actor in d.attackers.Where(a=>a.populationRole==PopulationRole.Isolated))
                if(d.CrewSeesEscape(actor.data.position,50) || !actor.data.ocean || actor.sortieMember || actor.target ||
                    actor.stockApproach.HasValue || actor.oceanLureUntil>0)
                    throw new InvalidOperationException($"Offshore spawn {actor.data.id} was visible, scripted or assigned a target.");
            result.Add($"{isolated} hidden daytime patrol animals after 80 surveys, four shared arrivals for each nearby diver. Sonar {d.SonarActorCount}, raid HUD {d.DefenseActorCount}.");
            d.DefenseFixtureEnd();
            await WaitForPatrolTrial(()=>d.Defense.phase is DefensePhase.Recovery or DefensePhase.Idle,5,
                ()=>"Ocean predators blocked victory.");
            result.Add("Raid resolved with offshore predators alive.");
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
