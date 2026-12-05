#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Raid
{
    // A fixture runs only with an isolated campaign path and a development player.
    static partial class ExpeditionDefenseTrial
    {
        [Serializable] sealed class Report
        {
            public string status="running", phase="", error="";
            public int peers, species, phases, hits, losses, recovered;
            public int sorties, regroupMask, assaultSeed;
            public long cagedPredator, deliveredPredator;
            public float minimumIntegrity=100, assaultMeanFrameMs, assaultP95FrameMs;
            public float peakPeel,firstPeelRadius,peakPeelRadius;
            public List<string> checks=new();
            public void Check(bool valid,string description)
            {
                if(!valid)throw new InvalidOperationException(description);
                checks.Add(description);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static async void Start()
        {
            string[] args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-raid-defense-trial"), observe=Array.IndexOf(args,"-raid-defense-observe");
            if(observe>=0 && observe+1<args.Length)
            {
                await Observe(Path.GetFullPath(args[observe+1]));
                return;
            }
            if(at<0 || at+2>=args.Length)return;
            var folder=Path.GetFullPath(args[at+1]);
            Directory.CreateDirectory(folder);
            var report=new Report();
            var path=Path.Combine(folder,"defense.json");
            try
            {
                string campaign=Path.Combine(folder,"campaign.json");
                int save=Array.IndexOf(args,"-raid-save");
                bool inspectReef=Array.IndexOf(args,"-raid-inspect-industrial-reef")>=0;
                if(save<0 || save+1>=args.Length || Path.GetFullPath(args[save+1])!=campaign || File.Exists(campaign) && !inspectReef ||
                    !int.TryParse(args[at+2],out int peers))throw new InvalidOperationException("A new isolated campaign and the crew size are required.");
                await Wait(()=>RaidWorld.Instance && RaidWorld.Instance.NetworkObject && RaidWorld.Instance.IsServerInitialized && RaidWorld.Instance.Team!=null &&
                    RaidWorld.Instance.TravelRemaining<=0 && DiverMotor.ServerDivers.Count==peers && UI.UiRoot.Instance &&
                    UI.UiRoot.Instance.Context.Player!=null,"LAN crew",90);
                if(inspectReef)await InspectIndustrialReef(report,folder);
                else if(Array.IndexOf(args,"-raid-squid-arms")>=0)await FilmSquidGrip(report,folder);
                else if(Array.IndexOf(args,"-raid-water-devices")>=0)await DeviceOutlets(report,folder);
                else if(Array.IndexOf(args,"-raid-blast-water")>=0)await BlastWater(report,folder);
                else if(Array.IndexOf(args,"-raid-rammer-landing")>=0 || Array.IndexOf(args,"-raid-predator-resistance")>=0)
                {
                    var director=RaidWorld.Instance.threats;
                    var player=UI.UiRoot.Instance.Context.Player;
                    if(!director.DefenseFixtureBegin(.7f,6000))throw new InvalidOperationException("Could not start defense");
                    director.DefenseFixtureForceAssault();
                    director.DefenseFixturePauseGroups();
                    var tool=player.GetComponent<HarpoonTool>();
                    bool audit=Array.IndexOf(args,"-raid-predator-resistance")>=0;
                    await LandHunter(folder,report,director,player,tool,DefenseSpecies.Rammer,measureRun:audit);
                    if(audit)await LandHunter(folder,report,director,player,tool,DefenseSpecies.Stalker,measureRun:true,holdThroughRuns:true);
                }
                else if(Array.IndexOf(args,"-raid-process-theft")>=0)await FilmQueuedTheft(report,folder);
                else if(Array.IndexOf(args,"-raid-defense-surfaces")>=0)await SurfaceShots(report,folder);
                else if(Array.IndexOf(args,"-raid-defense-counterplay")>=0)
                    await Counterplay(report,folder,Array.IndexOf(args,"-raid-counter-remora")>=0);
                else if(Array.IndexOf(args,"-raid-defense-film")>=0)await Film(report,folder,args);
                else if(Array.IndexOf(args,"-raid-natural-diver-hunt")>=0)await NaturalDiverHunt(report,folder);
                else if(Array.IndexOf(args,"-raid-defense-sorties")>=0)await NaturalSorties(report,folder);
                else if(Array.IndexOf(args,"-raid-defense-solo")>=0)await PlaySolo(report,folder);
                else if(Array.IndexOf(args,"-raid-defense-combat")>=0)await PlayCombat(report,folder,peers);
                else await Play(report,folder,peers);
                report.status="passed";
            }
            catch(Exception ex){report.status="failed";report.error=ex.ToString();}
            Write(path,report);
            Debug.Log("[DefenseQA] "+report.status+" "+report.phase+" "+report.error);
            if(!Application.isEditor)Application.Quit(report.status=="passed"?0:1);
        }

        static async Awaitable Wait(Func<bool> ready,string step,float timeout=20)
        {
            float deadline=Time.realtimeSinceStartup+timeout;
            while(!ready())
            {
                if(Time.realtimeSinceStartup>=deadline)throw new TimeoutException(step);
                await Awaitable.NextFrameAsync();
            }
        }

        static void Write(string path,Report report) => File.WriteAllText(path,JsonUtility.ToJson(report,true));

        static async Awaitable Observe(string path)
        {
            var report=new Report();
            WetCargoShoal shoal=null;
            bool filmSquid=Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-squid-arms")>=0;
            bool filmedGrip=false;
            float firstGripTime=-1;
            bool filmPeel=Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-observe-peel")>=0;
            string folder=Path.GetDirectoryName(path);
            float expires=Time.realtimeSinceStartup+260;
            while(Time.realtimeSinceStartup<expires)
            {
                var world=RaidWorld.Instance;
                if(world && world.NetworkObject && world.IsClientInitialized && world.threats)
                {
                    var d=world.threats;var s=d.Defense;
                    report.sorties=Mathf.Max(report.sorties,s.wave);
                    if(s.formingSortie && s.wave<30)report.regroupMask|=1<<s.wave;
                    report.phases|=1<<(int)s.phase;
                    report.hits=Mathf.Max(report.hits,s.impact);
                    report.losses=Mathf.Max(report.losses,world.StockLossCount);
                    report.recovered=Mathf.Max(report.recovered,s.returned);
                    report.minimumIntegrity=Mathf.Min(report.minimumIntegrity,s.integrity);
                    for(int i=0;i<d.DefenseActorCount;i++)report.species|=1<<(int)d.DefenseActorAt(i).kind;
                    if(filmSquid && !filmedGrip && UI.UiRoot.Instance?.Context?.Player is DiverMotor captive &&
                        captive.RaidGripVisual > 0 && d.DefenseFixtureTongueWrap(captive.RaidGripVisual,out _,out _))
                    {
                        if (firstGripTime < 0)
                        {
                            UI.UiRoot.Instance.ShowPage(UI.UiPage.None);
                            captive.CameraImpulse.BeginBackgroundQa(10);
                            firstGripTime=Time.unscaledTime;
                        }
                        if (Time.unscaledTime-firstGripTime > .72f)
                        {
                            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"captive.png"),1600);
                            filmedGrip=true;
                        }
                    }
                    if(filmPeel && UI.UiRoot.Instance?.Context?.Player is DiverMotor guest)
                        for(int i=0;i<d.DefenseActorCount;i++)
                        {
                            var actor=d.DefenseActorAt(i);
                            if(!actor.shieldAttached || !d.SamplePeelGrip(actor.id,out var grip,out var radius))continue;
                            guest.LookAtConsole(actor.hookCount>0?(Vector3)grip:actor.position);
                            if(grip.w<=report.peakPeel)continue;
                            if(report.peakPeel<.20f && grip.w>=.20f || report.peakPeel<.55f && grip.w>=.55f)
                                d.CapturePeelSkin(actor.id,Path.Combine(folder,grip.w<.55f?"observer-low.png":"observer-high.png"));
                            report.peakPeel=grip.w;
                            report.peakPeelRadius=radius;
                        }
                    if(!shoal && world.container)shoal=world.container.GetComponentInChildren<WetCargoShoal>();
                    var view=world.View;
                    if(shoal && view!=null)
                    {
                        foreach(var item in view.cargo)
                            if(DefenseCreatureAssets.ReadKey(item.species,out _) && shoal.ModelFor(item.id))
                                report.cagedPredator=item.id;
                        foreach(var item in view.tank)
                            if(item.id==report.cagedPredator && shoal.ModelFor(item.id))report.deliveredPredator=item.id;
                    }
                    Write(path,report);
                }
                await Awaitable.WaitForSecondsAsync(filmPeel?.065f:.24f);
            }
        }

        static void WatchField(DiverMotor diver, ThreatDirector d, Vector3 look, float range=8.5f)
        {
            var center=d.DefenseCenter;
            for(int i=0;i<24;i++)
            {
                float angle=(i*15+45)*Mathf.Deg2Rad;
                var at=center+new Vector3(range*Mathf.Sin(angle),-2.15f,range*Mathf.Cos(angle));
                if(!MarineSpawn.InOpenWater(RaidWorld.Instance.CurrentDepth,at,.55f))continue;
                var eye=at+Vector3.up*.6f;
                if(!MarineSpawn.ClearLeg(eye,look,.12f,Mathf.Max(0,Vector3.Distance(eye,look)-.85f)))continue;
                diver.Teleport(at);
                diver.LookAtConsole(look);
                return;
            }
            diver.LookAtConsole(look);
        }

        static async Awaitable Shot(string output,DiverMotor host,ThreatDirector director,Vector3 point,string name)
        {
            WatchField(host,director,point);
            await Awaitable.WaitForSecondsAsync(.22f);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(output,name+".png"));
        }

        static async Awaitable ShotPredator(string output,DiverMotor host,ThreatDirector director,int id,string name)
        {
            await Awaitable.NextFrameAsync();
            if(!director.TryDefenseSurface(id,out var model))return;
            FramePredator(host,director,model);

            float end=Time.realtimeSinceStartup+.17f;
            while(model && Time.realtimeSinceStartup<end)
            {
                host.LookAtConsole(model.position);
                await Awaitable.NextFrameAsync();
            }
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(output,name+".png"));
        }

        static void FramePredator(DiverMotor host,ThreatDirector director,Transform model)
        {
            var point=model.position;
            var heading=Vector3.ProjectOnPlane(model.forward,Vector3.up).normalized;
            bool placed=false;
            for(int i=0;i<18;i++)
            {
                float angle=(90-(i/2)*20)*(i%2==0?1:-1);
                var side=Quaternion.AngleAxis(angle,Vector3.up)*heading;
                var at=point+side*4.5f+Vector3.up*(i<12?.20f:-.50f);
                var eye=at+Vector3.up*.6f;
                if(!MarineSpawn.InOpenWater(RaidWorld.Instance.CurrentDepth,at,.63f) ||
                    !MarineSpawn.ClearLeg(eye,point,.12f,Vector3.Distance(eye,point)-.7f))continue;
                host.Teleport(at);
                host.LookAtConsole(point);
                placed=true;
                break;
            }
            if(!placed)WatchField(host,director,point);
        }

        static async Awaitable Broadside(string folder,DiverMotor player,ThreatDirector director)
        {
            var vessel=Nereid.NereidVessel.Active;
            var center=director.DefenseCenter;
            foreach(int side in new[]{1,-1})
            {
                var at=center+vessel.transform.right*(12*side)+Vector3.down*.36f-vessel.transform.forward*2.1f;
                if(!MarineSpawn.InOpenWater(RaidWorld.Instance.CurrentDepth,at,.56f))continue;
                player.Teleport(at);
                player.LookAtConsole(center-Vector3.up*.35f);
                await Awaitable.WaitForSecondsAsync(.22f);
                UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,side==1?"00-starboard.png":"00-port.png"));
            }
        }

        static async Awaitable SwarmFrame(string folder,DiverMotor player,ThreatDirector director,string file="02-swarm-through-glass")
        {
            var vessel=Nereid.NereidVessel.Active;
            var center=director.DefenseCenter;
            float side=Vector3.Dot(director.Defense.approachEnd-center,vessel.transform.right)<0?-1:1;
            var observation=vessel.ObservationRoom();
            if(!observation)throw new InvalidOperationException("The observation hall is absent.");
            var at=observation.TransformPoint(new Vector3(side<0?-4.68f:3.24f,side<0?1.55f:.22f,.55f));
            if(director.TryDefenseWindow(director.Defense.approachEnd,director.Defense.approachStart,out var window))
                at=window-Vector3.up*.6f;
            player.Teleport(at);
            float ready=Time.realtimeSinceStartup+.68f;
            do
            {
                await Awaitable.NextFrameAsync();
                player.LookAtConsole(director.DefenseApproachFocus);
            } while(Time.realtimeSinceStartup<ready);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,file+".png"));
            var eye=UnderwaterLook.Instance.DiverCamera;
            Debug.Log($"[DefenseSight] Camera {eye.transform.position:F2} focus {director.DefenseApproachFocus:F2} " +
                $"viewport {eye.WorldToViewportPoint(director.DefenseApproachFocus):F2} silhouettes {director.VisibleDefenseSwarm} " +
                $"start {director.Defense.approachStart:F2} arrival {director.Defense.approachEnd:F2}.");
        }

        static async Awaitable DomeFrame(string folder,DiverMotor player,ThreatDirector director)
        {
            var ship=Nereid.NereidVessel.Active;
            Vector3 center=director.DefenseCenter+Vector3.up*7;
            int side=Vector3.Dot(director.Defense.approachEnd-center,ship.transform.right)>0?1:-1;
            for(int i=0;i<12;i++)
            {
                float angle=side*(52+16*(i/2)*(i%2==0?1:-1));
                var heading=Quaternion.AngleAxis(angle,Vector3.up)*ship.transform.forward;
                var at=center+heading*(54-i*.8f)+Vector3.up*(3.5f+i*.45f);
                if(!MarineSpawn.InOpenWater(RaidWorld.Instance.CurrentDepth,at,.80f) ||
                    !MarineSpawn.ClearLeg(at,center,.15f,Vector3.Distance(at,center)*.68f))continue;
                player.Teleport(at);
                float end=Time.realtimeSinceStartup+.30f;
                while(Time.realtimeSinceStartup<end)
                {
                    player.LookAtConsole(center);
                    await Awaitable.NextFrameAsync();
                }
                UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"02-swarm-dome.png"));
                return;
            }
        }

        static async Awaitable RecordFrameTime(Report report)
        {
            var samples=new List<float>(150);
            float deadline=Time.realtimeSinceStartup+1.35f;
            float sum=0;
            while(Time.realtimeSinceStartup<deadline)
            {
                await Awaitable.NextFrameAsync();
                float ms=Time.unscaledDeltaTime*1000;
                samples.Add(ms);sum+=ms;
            }
            if(samples.Count==0)return;
            samples.Sort();
            report.assaultMeanFrameMs=sum/samples.Count;
            report.assaultP95FrameMs=samples[Mathf.Clamp(Mathf.CeilToInt(samples.Count*.95f)-1,0,samples.Count-1)];
        }

        static async Awaitable SendTestMeal(RaidWorld world,bool full)
        {
            var team=world.Team;
            if(team.gamePhase==GameCyclePhase.Night)
            {
                team.nightRemaining=.05f;
                await Wait(()=>team.gamePhase==GameCyclePhase.Day,"dawn before the next meal");
            }
            if(team.gamePhase!=GameCyclePhase.Day)throw new InvalidOperationException("The meal fixture requires a fresh day.");
            int cycle=team.feedingCycle;
            // Bring the day to its deadline. The server opens the real feeding window on the next tick.
            team.dayElapsed=team.dayMaxTime;
            await Wait(()=>team.gamePhase==GameCyclePhase.Feeding,"adaptive feeding window");
            int goal=full?team.cycleRequiredFood:Math.Max(1,team.cycleRequiredFood/3);
            int carriedFood=team.offeringPoints;
            int selected=0;
            foreach(var fish in team.tank)
            {
                if(fish.IsSalvage || fish.offering<=0)continue;
                fish.destination=CatchDestination.Feed;
                selected+=team.FoodValue(fish,world.progression);
                if(selected>=goal)break;
            }
            if(selected<goal || (!full && selected+carriedFood>=team.cycleRequiredFood) || !world.DispatchAdaptiveFeedingTrial())
                throw new InvalidOperationException("The tank could not send the requested meal through the feeding pipe.");
            await Wait(()=>team.gamePhase==GameCyclePhase.Night && team.feedingCycle==cycle+1,"feeding pipe drained and the meal evaluated",45);
            if(team.feedingHistory[^1].actualFed!=selected+carriedFood)
                throw new InvalidOperationException("Delivered food and the recorded meal differ.");
        }

        static async Awaitable Play(Report report,string folder,int peers)
        {
            var world=RaidWorld.Instance;var team=world.Team;var d=world.threats;
            var host=UI.UiRoot.Instance.Context.Player;
            report.peers=peers;
            report.Check(d && d.defenseTuning && d.Defense.Ratio==1,"Field starts at full integrity in the live level.");
            report.Check(!Resources.Load<AudioClip>("DefenseAtmosphere/Audio/HullRoar") &&
                !Resources.Load<AudioClip>("DefenseAtmosphere/Audio/RingPressure") &&
                !Resources.Load<AudioClip>("KrakenFireBelch") && !Resources.Load<AudioClip>("KrakenRageRoar"),
                "Authored raid and retaliatory Kraken clips are absent from the player.");
            var prefab=Nereid.NereidVessel.Active.GetComponentInChildren<Nereid.DefenseFieldView>();
            report.Check(prefab && prefab.GetComponentsInChildren<Collider>().Length==0,"The ship has an authored, passable field.");
            FishActor specimen=null;
            foreach(var fish in FishActor.ServerSchool)if(fish && !fish.RequiresPartner && fish.offering>0){specimen=fish;break;}
            if(!specimen)throw new InvalidOperationException("No active fish specimen for the isolated catch manifest");
            long stockId=800000;
            void Restock()
            {
                while(team.tank.Count<20)
                    if(!team.Deposit(specimen.ToCargo(++stockId),world.progression))
                        throw new InvalidOperationException("The reservoir could not hold the defense trial stock.");
            }
            Restock();
            ReportPhase("full meal",report,folder);
            int initial=team.RequiredFood(world.progression);
            await SendTestMeal(world,true);
            report.Check(!d.DefenseActive && team.RequiredFood(world.progression)>initial,"A complete meal prevents a raid and advances appetite only once.");
            Restock();
            await Shot(folder,host,d,d.DefenseCenter,"01-field");
            await Awaitable.WaitForSecondsAsync(.75f);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"01-field-pattern-motion.png"));
            await Broadside(folder,host,d);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"00-feeding-window.png"));
            // Keep the feeding-to-impact comparison on a repeatable natural ingress.
            // An incident seed can also be replayed on the same level and crew size.
            var args=Environment.GetCommandLineArgs();
            int seedArg=Array.IndexOf(args,"-raid-defense-seed");
            int seed=586573238;
            if(seedArg>=0 && (seedArg+1>=args.Length || !int.TryParse(args[seedArg+1],out seed) || seed<1))
                throw new ArgumentException("Expected a positive raid seed after -raid-defense-seed.");
            report.assaultSeed=seed;
            d.NextTrialSeed=seed;
            ReportPhase("underfed cycle",report,folder);
            await SendTestMeal(world,false);
            await Wait(()=>d.Defense.phase==DefensePhase.Warning,"underfeeding warning");
            Restock();
            report.Check(team.feedingCycle==2 && d.Defense.budget>0 && d.Defense.seed==report.assaultSeed,
                $"Partial feeding queues one raid for the finished meal (seed {d.Defense.seed}).");
            report.Check(d.DefenseCountdown>44 && d.DefenseCountdown<=45.1f && !d.DefenseAlarm,
                "The raid begins with a 45-second countdown and the ship awaits the incoming school.");
            await Shot(folder,host,d,d.Defense.approachStart,"01-countdown");
            var lighting=prefab.GetComponentInChildren<Nereid.NereidDefenseLighting>();
            report.Check(d.DefenseBlackout<.08f && lighting.WorkLightGain>.90f,
                "The warning starts in normal cabin light.");
            await Wait(()=>d.DefenseBlackout>=.43f,"midway through the incoming shadow",d.defenseTuning.warningSeconds+2);
            await SwarmFrame(folder,host,d,"01-preparation-cabin");
            float warningGain=lighting.WorkLightGain;
            float warningHaze=Shader.GetGlobalFloat("_RaidDryHaze");
            report.Check(d.Defense.phase==DefensePhase.Warning && warningGain is >.40f and <.72f && warningHaze is >.24f and <.62f,
                $"Midway through preparation the dry cabin is in partial light (work lights {warningGain:F3}, haze {warningHaze:F2}).");
            var center=d.DefenseCenter;
            float departureRange=Vector3.ProjectOnPlane(d.Defense.approachStart-center,Vector3.up).magnitude;
            float wingRange=Nereid.DefenseAtmosphereView.Stock.handoffRadius;
            report.Check(Mathf.Abs(departureRange-Nereid.DefenseAtmosphereView.Stock.BankRadius)<=9f && wingRange is >=28 and <=36,
                $"The distant formation begins at {departureRange:F0} m and hands off its wing near {wingRange:F0} m.");
            float nightAtPreparation=team.nightRemaining;
            await Wait(()=>d.Defense.phase==DefensePhase.Encirclement,"school approach",d.defenseTuning.warningSeconds+4);
            await Awaitable.WaitForSecondsAsync(2f);
            int aimed=0, scanning=0;
            if(lighting)foreach(var lamp in lighting.searchlights)
            {
                if(lamp.enabled)scanning++;
                if(lamp.enabled && Vector3.Angle(lamp.transform.forward,lighting.Target-lamp.transform.position)<15)aimed++;
            }
            report.Check(lighting && lighting.AlarmActive && aimed>=1 && scanning==4 &&
                lighting.WorkLightGain<.29f && Vector3.Distance(lighting.Target,d.DefenseApproachFocus)<1 && d.DefenseCountdown>0,
                $"Cabin work lamps dimmed (gain {lighting?.WorkLightGain:F2}) while four searchlights cover different bearings (aimed {aimed}).");
            await SwarmFrame(folder,host,d);
            float glassHaze=Shader.GetGlobalFloat("_RaidDryHaze");
            var look=UnderwaterLook.Instance;
            bool dryCamera=look && look.DiverCamera && !look.EyeSubmerged;
            report.Check(dryCamera && glassHaze>.32f && d.VisibleDefenseSwarm>0,
                $"A dry observation deck camera sees exterior haze and the swarm. Dry={dryCamera}, haze={glassHaze:F2}, silhouettes={d.VisibleDefenseSwarm}.");
            report.Check(d.DefenseCloudCount>=400,$"The outer formation loads {d.DefenseCloudCount} shared-mesh figures around the vessel.");
            await DomeFrame(folder,host,d);
            Vector3 focus=d.DefenseApproachFocus;
            Vector3 towardsShip=(d.DefenseCenter-focus).normalized;
            Vector3 flank=Vector3.Cross(towardsShip,Vector3.up).normalized;
            for(int i=0;i<8;i++)
            {
                var exterior=focus+flank*(i%2==0?1:-1)*(4+i/2*2)+towardsShip*7+Vector3.down*.65f;
                if(!MarineSpawn.InOpenWater(world.CurrentDepth,exterior,.55f) ||
                    !MarineSpawn.ClearLeg(exterior,focus,.20f,Vector3.Distance(exterior,focus)))continue;
                host.Teleport(exterior);
                break;
            }
            await Awaitable.NextFrameAsync();
            host.LookAtConsole(d.DefenseApproachFocus);
            await Awaitable.WaitForSecondsAsync(.32f);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"02-encirclement.png"));
            await Wait(()=>d.Defense.phase==DefensePhase.Assault && d.DefenseActorCount>0,"a naturally promoted attacker",30);
            var firstAttacker=d.DefenseActorAt(0);
            report.Check(firstAttacker.slot>=0 && (d.Defense.promoted&(1UL<<firstAttacker.slot))!=0,
                "The first active attacker continues from an existing swarm swimmer.");
            float liveRange=Vector3.ProjectOnPlane(firstAttacker.position-center,Vector3.up).magnitude;
            var raid=d.Defense;
            var departing=Nereid.DefenseAtmosphereView.SampleSwimmer(raid.seed,firstAttacker.slot,
                (float)(raid.sortieAt-raid.assaultAt),d.defenseTuning.encirclementSeconds,center,raid.approachStart,raid.approachEnd);
            float handoffError=Vector3.Distance(departing.Position,firstAttacker.position);
            float stepAllowance=.7f+Mathf.Max(0,(float)(d.DefenseClock-raid.sortieAt))*departing.Velocity.magnitude;
            report.Check(liveRange>wingRange*.72f && liveRange<departureRange && handoffError<=stepAllowance &&
                firstAttacker.velocity.sqrMagnitude>.25f && Vector3.Dot(departing.Forward,firstAttacker.velocity.normalized)>.65f,
                $"The active attacker takes over its moving slot at {liveRange:F1} m, displacement {handoffError:F2} m.");
            await SwarmFrame(folder,host,d,"03-assault-cabin");
            float assaultHaze=Shader.GetGlobalFloat("_RaidDryHaze");
            report.Check(lighting.WorkLightGain<warningGain && assaultHaze>warningHaze &&
                Mathf.Abs(assaultHaze-glassHaze)<.09f && Mathf.Abs(lighting.WorkLightGain-lighting.emergencyWorkLight)<.01f,
                $"Lighting reaches emergency level smoothly at first contact (work lights {lighting.WorkLightGain:F3}, haze {assaultHaze:F2}).");
            report.Check(team.feedingCycle==2 && team.gamePhase==GameCyclePhase.Night && team.nightRemaining<nightAtPreparation,
                "Night advances during the assault without evaluating a second meal.");
            ReportPhase("natural shield strike",report,folder);
            await Wait(()=>d.Defense.impact>0 && d.Defense.Ratio<1,"authentic monster hit",36);
            await Shot(folder,host,d,d.Defense.impactPoint,"03-impact");
            report.Check(d.Defense.impact>0 && d.Defense.Ratio<1,"An ordinary assault reduces integrity at an actual contact point.");
            report.Check(team.tank.Count==20,"A living field keeps the original catches.");
            report.hits=d.Defense.impact;
            report.minimumIntegrity=d.Defense.integrity;

            ReportPhase("five species",report,folder);
            foreach(DefenseSpecies kind in Enum.GetValues(typeof(DefenseSpecies)))
            {
                int group=(int)kind+7;
                if(!d.DefenseFixtureSpawn(kind,true,group,8f))throw new InvalidOperationException("Could not place "+kind);
                await Awaitable.NextFrameAsync();
                for(int i=0;i<d.DefenseActorCount;i++)
                {
                    var a=d.DefenseActorAt(i);
                    if(a.kind!=kind || a.group!=group)continue;
                    report.species|=1<<(int)kind;
                    await ShotPredator(folder,host,d,a.id,"04-"+kind);
                    break;
                }
            }
            report.Check(report.species==31,"All five interactive creature profiles appeared in the main level.");
            for(int i=0;i<d.DefenseActorCount;i++)
            {
                var a=d.DefenseActorAt(i);
                if(!Nereid.NereidVessel.Active.OutsideDefenseHull(a.position,a.forward,a.scale))
                    throw new InvalidOperationException("An attacker entered a sealed hull compartment: "+a.kind);
            }
            report.Check(true,"All sampled attackers swim outside the sealed hull.");
            await RecordFrameTime(report);
            // ShotPredator left the camera beside the last creature. Return the crew
            // to their stations so the withdrawal is observed from inside the ship.
            foreach(var crewMember in DiverMotor.ServerDivers)
                if(crewMember)crewMember.Teleport(Nereid.NereidDeckNavigation.CrewSpawn(crewMember.OwnerId,new Vector3(0,1.2f,1)));
            d.DefenseFixtureEnd();
            float nextRetreatSample=0;
            await Wait(()=>
            {
                if(!d.DefenseActive)return true;
                if(Time.realtimeSinceStartup>=nextRetreatSample)
                {
                    nextRetreatSample=Time.realtimeSinceStartup+4;
                    for(int i=0;i<d.DefenseActorCount;i++)
                    {
                        var actor=d.DefenseActorAt(i);
                        Debug.Log($"[DefenseWithdrawal] {actor.kind} {actor.id} {actor.pose} {actor.position:F2}");
                    }
                }
                return false;
            },"successful recovery",30);
            report.Check(team.tank.Count==20 && team.ongoingDefense==null && d.Defense.Ratio==1,"Successful defense keeps the manifest and restores the shield.");
            report.Check(d.DefenseBlackout>.9f,"The scene stays dark after the shield and gameplay have recovered.");
            report.Check(team.feedingCycle==2 && team.feedingHistory.Count==2,"Restoring the field preserves both completed meals.");

            ReportPhase("breach and real theft",report,folder);
            host.Teleport(Nereid.NereidDeckNavigation.CrewSpawn(host.OwnerId,new Vector3(0,1.2f,1)));
            if(!d.DefenseFixtureBegin(1,team.RequiredFood(world.progression)*2))throw new InvalidOperationException("Failure fixture did not start");
            d.DefenseFixtureForceAssault();
            d.DefenseFixturePauseGroups();
            if(!d.DefenseFixtureThief(1,1,8.5f) || !d.DefenseFixtureThief(4,-1,14f))
                throw new InvalidOperationException("Could not stage fleeing carriers at the two lateral approaches");
            if(!d.DefenseFixtureSpawn(DefenseSpecies.Remora,false,9,9))
                throw new InvalidOperationException("Could not stage a remora before failure");
            float nextRemoraSample=0;
            await Wait(()=>
            {
                for(int i=0;i<d.DefenseActorCount;i++)
                {
                    var actor=d.DefenseActorAt(i);
                    if(actor.kind!=DefenseSpecies.Remora)continue;
                    if(Time.realtimeSinceStartup>=nextRemoraSample)
                    {
                        nextRemoraSample=Time.realtimeSinceStartup+1.2f;
                        Debug.Log("[BreachRemora] "+d.DefenseFixtureMotion(actor.id));
                    }
                    return actor.pose==AttackerPose.Latch;
                }
                return false;
            },"a remora attaches before its supporting field breaks",14);
            d.DefenseFixtureSetIntegrity(0);
            report.Check(d.Defense.breached && team.ongoingDefense.lossLimit>0 && team.tank.Count==20,"A breach opens theft without instantly removing stock.");
            report.Check(team.ongoingDefense.remainingCarriers>=d.defenseTuning.minimumTheftSchool,
                "The full theft school rushes the tank together on the breach tick.");
            WatchField(host,d,d.Defense.impactPoint,10);
            await Awaitable.WaitForSecondsAsync(.16f);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"05-shield-collapse.png"));
            report.Check(world.DefenseFixtureFallingRemora(),"Attached remora dies and descends as a recoverable body.");
            bool sawSnatch=false;
            int carrier=0;
            bool CarryVisible()
            {
                for(int i=0;i<d.DefenseActorCount;i++)
                {
                    var actor=d.DefenseActorAt(i);
                    if(actor.pose==AttackerPose.Snatch)sawSnatch=true;
                    if(actor.stolenId<=0 || actor.accompanyingFish is not {Length:>0})continue;
                    carrier=actor.id;
                    return true;
                }
                return false;
            }
            await Wait(CarryVisible,"a thief collects the original fish and the snapshot shows it",13);
            report.Check(sawSnatch,"The jaw windup and lunge precede the replicated pickup.");
            var watching=host;
            foreach(var other in DiverMotor.ServerDivers)
                if(other!=host){watching=other;break;}
            d.TryDefenseAnchor(carrier,out var departure);
            Vector3 TrackCarrier()
            {
                if(!d.DefenseFixtureCarrier(carrier,out var at))
                    throw new InvalidOperationException("A watched carrier disappeared.");
                watching.Teleport(at+Vector3.left*.85f);
                watching.LookAtConsole(at);
                return at;
            }
            await Wait(()=>
            {
                TrackCarrier();
                return d.DefenseFixtureGrip(carrier,out float gap) && gap<.18f;
            },
                "the rendered prey reaches the moving mouth socket",1.6f);
            report.Check(true,"The stolen fish follows the moving mouth socket.");
            if(watching!=host)await ShotPredator(folder,host,d,carrier,"05-carrier");
            else
            {
                TrackCarrier();
                UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"05-carrier.png"));
            }
            await Wait(()=>Vector3.Distance(TrackCarrier(),departure)>5.5f,
                "the watched thief has sprinted away from the mouth of the cargo bay",5);
            report.Check(true,"The carrier accelerates away and remains while a diver watches it.");
            d.BlastDefense(TrackCarrier(),.20f,180);
            await Wait(()=>d.Defense.returned>=2,"a defeated carrier returns its whole bite",10);
            report.recovered=d.Defense.returned;
            // The crew just finished watching the first thief. Regroup inside so the
            // escape check for the second thief has an explicitly unwatched lane.
            foreach(var crewMember in DiverMotor.ServerDivers)
                if(crewMember)crewMember.Teleport(Nereid.NereidDeckNavigation.CrewSpawn(crewMember.OwnerId,new Vector3(0,1.2f,1)));
            float nextCarrierSample=0;
            await Wait(()=>
            {
                if(world.StockLossCount>0)return true;
                if(Time.realtimeSinceStartup>=nextCarrierSample)
                {
                    nextCarrierSample=Time.realtimeSinceStartup+1.8f;
                    for(int i=0;i<d.DefenseActorCount;i++)
                    {
                        var thief=d.DefenseActorAt(i);
                        if(thief.kind==DefenseSpecies.Thief)
                            Debug.Log($"[EscapeCarrier] id={thief.id} pose={thief.pose} catch={thief.stolenId} position={thief.position:F2}");
                    }
                }
                return false;
            },"a live carrier crosses the escape boundary",17);
            report.losses=world.StockLossCount;
            await Wait(()=>!d.DefenseActive,"failed defense recovery",24);
            report.Check(team.tank.Count==20-report.losses && team.cumulativeRaidLoss==report.losses,
                "The manifest loses only escaped catches and preserves recovered ones.");
            report.Check(team.ongoingDefense==null && d.Defense.Ratio==1,"Field and ordinary loop recover after theft.");
            await Shot(folder,host,d,d.DefenseCenter,"06-restored");
            report.phase="done";
        }

        static async Awaitable PlayCombat(Report report,string folder,int peers)
        {
            var world=RaidWorld.Instance;var d=world.threats;
            var host=UI.UiRoot.Instance.Context.Player;
            var tool=host.GetComponent<HarpoonTool>();
            report.peers=peers;
            if(!d.DefenseFixtureBegin(.7f,6000))throw new InvalidOperationException("Combat fixture could not start.");
            d.DefenseFixtureForceAssault();d.DefenseFixturePauseGroups();
            ReportPhase("latch and harpoon",report,folder);
            bool titan=Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-titan-latch")>=0;
            bool opposite=Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-opposite-latch")>=0;
            bool filmSquid=Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-squid-arms")>=0;
            bool filmedGrip=false;
            float firstGripTime=-1;
            bool filmPeel=Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-peel-only")>=0;
            if(!d.DefenseFixtureSpawn(DefenseSpecies.Remora,titan,opposite?9:1,opposite?9:8))throw new InvalidOperationException("No remora entry");
            float nextMotionLog=0;
            await Wait(()=>
            {
                if(d.DefenseActorCount!=1)return false;
                var state=d.DefenseActorAt(0);
                if(Time.realtimeSinceStartup>=nextMotionLog)
                {
                    nextMotionLog=Time.realtimeSinceStartup+1.2f;
                    Debug.Log("[RemoraContact] "+d.DefenseFixtureMotion(state.id));
                }
                return state.pose==AttackerPose.Latch;
            },"remora attached",14);
            var remora=d.DefenseActorAt(0);
            var waterAudit=DefenseWaterAudit.Active;
            int initialInk=waterAudit?waterAudit.InkBursts:0;
            await Wait(()=>d.DefenseFixtureContact(remora.id,out _,out _),"remora jaw centered on a lit shield cell",3);
            d.DefenseFixtureContact(remora.id,out _,out var firstAnchor);
            var outward=(remora.position-firstAnchor).normalized;
            // Use a diver-sized spot outside the current body. A fixed centre offset
            // put the camera inside the capsule of a fully grown remora.
            var body=d.DefenseFixtureBody(remora.id);
            report.Check(body!=null,"The attached remora has an authoritative hittable body.");
            Physics.SyncTransforms();
            var oldEye=remora.position+outward*2.8f+Vector3.up*.12f;
            float oldGap=Vector3.Distance(oldEye,body.ClosestPoint(oldEye));
            Vector3 aimPoint=default;
            bool clearShot=false;
            var tail=-remora.forward;
            var broadside=Vector3.Cross(Vector3.up,tail).normalized;
            for(int i=0;i<12;i++)
            {
                float yaw=((i%6+1)/2)*(i%2==0?-24:24)*Mathf.Deg2Rad;
                var axis=(tail*Mathf.Cos(yaw)+broadside*Mathf.Sin(yaw)).normalized;
                var eye=remora.position+axis*(1.235f*remora.scale+(i<6?1.7f:3.2f));
                var feet=eye-Vector3.up*.6f;
                if(!MarineSpawn.InOpenWater(world.CurrentDepth,feet,.60f) ||
                    !MarineSpawn.InOpenWater(world.CurrentDepth,eye,.40f))continue;
                var skin=body.ClosestPoint(eye);
                if((skin-eye).sqrMagnitude<1 || !HarpoonTool.AimCast(tool.tuning,eye,(skin-eye).normalized,out var first) ||
                    first.collider!=body)continue;
                host.Teleport(feet);
                aimPoint=first.point;
                clearShot=true;
                break;
            }
            report.Check(clearShot,$"An outside firing position sees the remora's skin first. Previous eye clearance {oldGap:F2} m.");
            string firstHit="open water";
            var aimDeadline=Time.realtimeSinceStartup+2.5f;
            clearShot=false;
            while(Time.realtimeSinceStartup<aimDeadline)
            {
                host.LookAtConsole(aimPoint);
                await Awaitable.NextFrameAsync();
                var eye=host.transform.position+Vector3.up*.6f;
                Physics.SyncTransforms();
                if(!HarpoonTool.AimCast(tool.tuning,eye,host.AimDirection,out var hit))continue;
                firstHit=hit.collider.name;
                if(hit.collider!=body)continue;
                Debug.Log($"[RemoraAim] previous eye clearance {oldGap:F2} m; current {Vector3.Distance(eye,body.ClosestPoint(eye)):F2} m; first hit {firstHit} at {hit.distance:F2} m.");
                clearShot=true;
                break;
            }
            report.Check(clearShot,"The actual server aim reaches the remora before scenery. First hit "+firstHit+".");
            tool.DefenseFixtureFire();
            await Wait(()=>tool.HasDefenseLine && tool.AttachedContact.defenseId==remora.id,"server validated the shot into the remora",3);
            await Wait(()=>GameObject.Find("Line tension") && tool.TryHookedDefense(out var fight) &&
                fight.hookCount==1 && fight.fightRemaining>.8f,"reused line gauge while the predator fights",2);
            report.Check(true,"Predator line reuses the real tension gauge and shows the replicated struggle.");
            report.Check(host.GetComponentInChildren<AudioSource>()==null &&
                Resources.LoadAll<AudioClip>("FishingAudio").Length==0,"The real harpoon shot loads no fishing audio and creates no emitter.");
            report.Check(d.DefenseActorCount==1,"A harpoon strike does not remove an attached remora on impact.");
            HarpoonShotFx flight=null;
            await Wait(()=>
            {
                foreach(var fx in UnityEngine.Object.FindObjectsByType<HarpoonShotFx>())
                    if(fx.VerifiedOwner==host.OwnerId && fx.VerifiedFrames>1 && fx.HasConfirmedAttachment){flight=fx;return true;}
                return false;
            },"the rendered barb and cable follow the predator",3);
            report.Check(flight.MaxTipError<.035f && flight.MaxKnotError<.035f,
                "The moving harpoon bolt stays in the creature with its cable attached.");
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"07-predator-harpoon.png"));
            var pullSide=Vector3.Cross(Vector3.up,outward).normalized;
            for(int sign=-1;sign<=1;sign+=2)
            {
                var position=host.transform.position+pullSide*(1.65f*sign);
                if(!MarineSpawn.InOpenWater(world.CurrentDepth,position+Vector3.up*.56f,.55f))continue;
                host.Teleport(position);
                host.LookAtConsole(remora.position);
                break;
            }
            await Awaitable.NextFrameAsync();
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"07-remora-at-rest.png"));
            if(filmPeel)
            {
                foreach(var peer in DiverMotor.ServerDivers)
                {
                    if(peer==host)continue;
                    Vector3 observerSide=Vector3.Cross(Vector3.up,outward).normalized;
                    for(int i=0;i<12;i++)
                    {
                        Vector3 point=remora.position+Quaternion.AngleAxis(i*30,Vector3.up)*(outward+observerSide)*5+Vector3.up*.48f;
                        if(!MarineSpawn.InOpenWater(world.CurrentDepth,point,.7f) ||
                            !MarineSpawn.ClearLeg(point,remora.position,.12f,Vector3.Distance(point,remora.position)-1.5f))continue;
                        peer.Teleport(point);
                        break;
                    }
                }
            }
            float stretchDeadline=Time.realtimeSinceStartup+2;
            float extension=0;
            while(!d.DefenseFixtureStretch(remora.id,tool.FishingAnchor,out extension) &&
                Time.realtimeSinceStartup<stretchDeadline && tool.HasDefenseLine)
            {
                tool.DefenseFixtureWind(true);
                await Awaitable.NextFrameAsync();
            }
            report.Check(d.DefenseFixtureStretch(remora.id,tool.FishingAnchor,out extension),
                $"The remora stretches {extension:F2} metres toward the pulling line while its jaw stays anchored.");
            report.Check(d.DefenseFixtureContact(remora.id,out float jawGap,out var pullAnchor) &&
                (pullAnchor-firstAnchor).sqrMagnitude<.0001f,
                $"The glowing contact stays pinned while reeling. Wet jaw clearance {jawGap:F3} m.");
            if(waterAudit)report.Check(waterAudit.InkBursts==initialInk,"A hooked remora keeps its ink throughout authenticated jaw contact and stretching.");
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"07-remora-stretched.png"));
            float deadline=Time.realtimeSinceStartup+15;
            float peakTension=0;
            bool winding=true;
            while(tool.HasDefenseLine && Time.realtimeSinceStartup<deadline)
            {
                peakTension=Mathf.Max(peakTension,tool.LineTension);
                if(tool.LineTension>.73f)winding=false;
                if(tool.LineTension<.42f)winding=true;
                tool.DefenseFixtureWind(winding);
                if(filmPeel && d.SamplePeelGrip(remora.id,out var grip,out var radius))
                {
                    host.LookAtConsole(grip);
                    if(grip.w>report.peakPeel)
                    {
                        if(report.peakPeel<.20f && grip.w>=.20f)
                        {
                            report.firstPeelRadius=radius;
                            d.CapturePeelSkin(remora.id,Path.Combine(folder,"pull-low.png"));
                        }
                        if(report.peakPeel<.55f && grip.w>=.55f)
                            d.CapturePeelSkin(remora.id,Path.Combine(folder,"pull-high.png"));
                        report.peakPeel=grip.w;
                        report.peakPeelRadius=radius;
                    }
                }
                await Awaitable.NextFrameAsync();
            }
            tool.DefenseFixtureWind(false);
            report.Check(!tool.HasDefenseLine && d.DefenseInkAt(remora.position)>.1f && tool.CatchCount==1,
                $"Reeling tears the attached remora, releases the line and creates one catch and local ink. Line={tool.HasDefenseLine}, catch={tool.CatchCount}, ink={d.DefenseInkAt(remora.position)}, peak={peakTension:0.00}, actors={d.DefenseActorCount}");
            report.Check(tool.ActiveSlot==0 && tool.HarpoonInHands,"Landing the remora fills a pocket without changing the owner's equipped slot.");
            long remoraCatch=tool.CatchIdInSlot(TechSlot.FirstPocket);
            await Awaitable.WaitForSecondsAsync(.36f);
            if(waterAudit)report.Check(waterAudit.InkBursts==initialInk+1,"Exactly one water ink burst follows the actual tear.");
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"07-remora-ink.png"));
            if(filmPeel)
            {
                report.Check(report.peakPeel>=.55f && report.firstPeelRadius>0 && report.peakPeelRadius>report.firstPeelRadius*1.3f,
                    FormattableString.Invariant($"Loaded violet tissue grew from {report.firstPeelRadius:F2}m to {report.peakPeelRadius:F2}m."));
                var peer=JsonUtility.FromJson<Report>(File.ReadAllText(Path.Combine(folder,"guest.json")));
                report.Check(peer.peakPeel>=.55f,"The independent observer rendered the same loaded grip.");
                report.phase="done";
                return;
            }
            await LandHunter(folder,report,d,host,tool);

            ReportPhase("captive rescue",report,folder);
            DiverMotor guest=null;
            foreach(var diver in DiverMotor.ServerDivers)if(diver && diver!=host){guest=diver;break;}
            if(!guest)throw new InvalidOperationException("An independent diver is required");
            tool.DefenseFixtureSelect(0);
            await Wait(()=>tool.ActiveSlot==0,"equipped harpoon");
            if(!d.DefenseFixtureOpenWaterDuel(DefenseSpecies.Abductor,guest,3,out int squidId))
                throw new InvalidOperationException("No open-water abductor lane");
            var actor=d.DefenseActorAt(d.DefenseActorCount-1);
            report.Check(actor.id==squidId,"The open-water attacker was replicated to the crew.");
            Vector3 victimStart=guest.transform.position;
            outward=Vector3.ProjectOnPlane(victimStart-actor.position,Vector3.up).normalized;
            var side=Vector3.Cross(Vector3.up,outward).normalized;
            var gunnerStart=victimStart+side*3.2f+outward*.35f;
            if(!MarineSpawn.InOpenWater(world.CurrentDepth,gunnerStart+Vector3.up*.55f,.60f))
                gunnerStart=victimStart-side*3.2f+outward*.35f;
            host.Teleport(gunnerStart);
            Physics.SyncTransforms();
            if(!d.DefenseFixtureCapture(guest))throw new InvalidOperationException("Could not secure a victim in open water");
            float grabbedAt=Time.realtimeSinceStartup;
            await Wait(()=>d.DefenseFixtureTongueWrap(actor.id,out _,out var center) &&
                Vector3.Distance(center,guest.transform.position)<.25f,"the other diver is visibly wrapped by the tongue",2);
            host.LookAtConsole(guest.transform.position+Vector3.up*.23f);
            await Awaitable.NextFrameAsync();
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"08-squid-rescue.png"));
            while(Time.realtimeSinceStartup-grabbedAt<4.05f)
            {
                host.LookAtConsole(guest.transform.position+Vector3.up*.55f);
                await Awaitable.NextFrameAsync();
            }
            report.Check(guest.IsTrapped && !guest.IsDead,"The crew still has a chance to rescue after four seconds.");
            var captive=guest.transform.position;
            bool hasLane=false;
            for(int index=0;index<8;index++)
            {
                Vector3 around=Quaternion.AngleAxis(index*45f,Vector3.up)*side;
                Vector3 firingPoint=captive+around*3.1f+Vector3.up*.12f;
                Vector3 eye=firingPoint+Vector3.up*.6f;
                Vector3 target=captive+Vector3.up*.55f;
                if(!MarineSpawn.InOpenWater(world.CurrentDepth,firingPoint,.60f) ||
                    !HarpoonTool.AimCast(tool.tuning,eye,(target-eye).normalized,out var hit) ||
                    hit.collider.GetComponentInParent<DiverMotor>()!=guest)continue;
                host.Teleport(firingPoint);
                hasLane=true;
                break;
            }
            report.Check(hasLane,"The rescuer can get a clear shot next to the diver after the initial drag.");
            host.LookAtConsole(guest.transform.position+Vector3.up*.55f);
            deadline=Time.realtimeSinceStartup+3.5f;
            string sightline="no contact";
            while(!tool.OwnsFriendTether && Time.realtimeSinceStartup<deadline)
            {
                host.LookAtConsole(guest.transform.position+Vector3.up*.55f);
                Vector3 eye=host.transform.position+Vector3.up*.6f;
                Physics.SyncTransforms();
                if(HarpoonTool.AimCast(tool.tuning,eye,host.AimDirection,out var hit))
                {
                    var seen=hit.collider.GetComponentInParent<DiverMotor>();
                    sightline=hit.collider.name+" owner="+(seen?seen.OwnerId:-1)+" guest="+guest.OwnerId+
                        " captive="+guest.IsTrapped+" shooter slot="+tool.ActiveSlot+" sight="+Vector3.Distance(eye,guest.transform.position).ToString("0.0");
                    tool.DefenseFixtureWind(false);
                    if(seen==guest)tool.DefenseFixtureFire();
                }
                await Awaitable.NextFrameAsync();
            }
            report.Check(tool.OwnsFriendTether,"Existing friendly line attaches to captive. First contact: "+sightline);

            report.Check(guest.IsTrapped,"The diver remains captive before the teammate reels. "+sightline);
            await Wait(()=>d.TryDefenseFight(actor.id,out var held) && held.urgency==DefenseUrgency.Rescue,
                "the rescue contact is visible to the crew",1);
            deadline=Time.realtimeSinceStartup+4;
            while(guest.IsTrapped && Time.realtimeSinceStartup<deadline)
            {
                tool.DefenseFixtureWind(true);
                await Awaitable.NextFrameAsync();
            }
            tool.DefenseFixtureWind(false);
            report.Check(!guest.IsTrapped,"Winding a friendly line releases the other diver.");
            d.DefenseFixtureEnd();
            await Wait(()=>!d.DefenseActive && !guest.IsTrapped,"defense and all transport cleanup",13);
            await CarryDeadPredator(folder,report,world,host,tool,remoraCatch);
            report.phase="done";
        }

        static async Awaitable CarryDeadPredator(string folder,Report report,RaidWorld world,DiverMotor host,
            HarpoonTool tool,long catchId)
        {
            ReportPhase("corpse in the cage and aquarium",report,folder);
            var shoal=world.container.GetComponentInChildren<WetCargoShoal>();
            var cage=world.container.position;
            string species=DefenseCreatureAssets.Key(DefenseSpecies.Remora);
            report.Check(catchId>0 && shoal && tool.CatchSpeciesInSlot(TechSlot.FirstPocket)==species,
                "The detached remora is stored as its own species in the pocket.");
            host.Teleport(cage+new Vector3(2.14f,-.18f,-.40f));
            host.LookAtConsole(cage);
            tool.DefenseFixtureSelect(TechSlot.FirstPocket);
            await Wait(()=>tool.ActiveSlot==TechSlot.FirstPocket && CargoDispatch.CanLoad(world,host),"owner aiming into the cage opening",3);
            report.Check(tool.TrialLoadSelectedCatch(),"The owner can place the remora through the actual cage opening.");
            await Wait(()=>world.Team.cargo.Exists(item=>item.id==catchId && item.species==species) &&
                shoal.ModelFor(catchId)!=null,"the caught remora reaches the shared cage manifest",3);
            var model=shoal.ModelFor(catchId);
            var tail=model.Find("Tail");
            report.Check(tail!=null,"The cage uses the original articulated predator mesh.");
            var firstPose=tail.localRotation;
            await Wait(()=>Quaternion.Angle(firstPose,tail.localRotation)>3 && Mathf.Abs(model.localRotation.eulerAngles.z)>53,
                "the limp tail moves while the corpse lies on its side in the cage",3);
            report.Check(true,"Water moves the dead remora's joints and rolls the body in the cage.");
            host.LookAtConsole(model.position);
            await Awaitable.NextFrameAsync();
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"10-remora-cage.png"));

            var button=world.container.GetComponentInChildren<CargoDispatch>();
            host.Teleport(cage+new Vector3(3.33f,.19f,1.32f));
            host.LookAtConsole(button.transform.position);
            await Wait(()=>CargoDispatch.CanUse(host),"owner aiming at the hoist button",3);
            world.Command(WorldAction.Hoist,0);
            await Wait(()=>world.Team.tank.Exists(item=>item.id==catchId && item.species==species) &&
                shoal.TankCount>0,"normal lift sequence deposits the same catch in the aquarium",42);
            report.Check(shoal.ModelFor(catchId)==model &&
                world.Team.tank.FindAll(item=>item.id==catchId).Count==1,"The lift preserves the catch ID, species and exact view without duplication.");
            report.cagedPredator=report.deliveredPredator=catchId;
            var entryPose=tail.localRotation;
            var field=Nereid.NereidVessel.Active.GetComponentInChildren<Nereid.DefenseFieldView>();
            await Wait(()=>Quaternion.Angle(entryPose,tail.localRotation)>5 && field.ContainsWorld(model.position),
                "the dead remora settles within the aquarium and the tail responds",4);
            report.Check(true,"The rig stays limp and articulates inside the reservoir after delivery.");
            host.Teleport(model.position+new Vector3(2.1f,.32f,-1.8f));
            host.LookAtConsole(model.position);
            await Awaitable.WaitForSecondsAsync(.35f);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"11-remora-aquarium.png"));
        }

        static async Awaitable LandHunter(string folder,Report report,ThreatDirector d,DiverMotor host,HarpoonTool tool,
            DefenseSpecies species=DefenseSpecies.Stalker,Action<int> onSpawned=null,bool measureRun=false,bool holdThroughRuns=false)
        {
            ReportPhase("fast hunt and landing",report,folder);
            tool.DefenseFixtureSelect(0);
            await Wait(()=>tool.ActiveSlot==0,"re-equip the harpoon");
            if(!d.DefenseFixtureOpenWaterDuel(species,host,8,out int hunter,measureRun))
                throw new InvalidOperationException("No clean entry for "+species);
            onSpawned?.Invoke(hunter);
            await Awaitable.NextFrameAsync();
            if(d.TryDefenseAnchor(hunter,out var at))host.LookAtConsole(at);
            float aimDeadline=Time.realtimeSinceStartup+3f;
            while(!tool.HasDefenseLine && Time.realtimeSinceStartup<aimDeadline)
            {
                if(!d.TryDefenseAnchor(hunter,out var point))break;
                host.LookAtConsole(point);
                Physics.SyncTransforms();
                Vector3 eye=host.transform.position+Vector3.up*.60f;
                if(HarpoonTool.AimCast(tool.tuning,eye,(point-eye).normalized,out var hit) && hit.collider.name=="Defense target")
                    tool.DefenseFixtureFire();
                await Awaitable.NextFrameAsync();
            }
            report.Check(tool.HasDefenseLine && tool.AttachedContact.defenseId==hunter,
                "The ordinary harpoon attaches to a swimming predator.");
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,$"07-{species}-hunt.png"));
            float start=Time.realtimeSinceStartup;
            int before=tool.CatchCount;
            bool winding=true;
            double warningAt=0;
            float maxNeedle=0;
            bool sawTug=false,wasRunning=false;
            float largestRun=0,fastestRun=0,mostLineGiven=0,runStartLength=0;
            Vector3 runStart=default;
            var arc=UnityEngine.Object.FindAnyObjectByType<UI.LineTensionArc>();
            while(tool.HasDefenseLine && Time.realtimeSinceStartup-start<28)
            {
                if(!arc)arc=UnityEngine.Object.FindAnyObjectByType<UI.LineTensionArc>();
                if(tool.LineTension>.71f)winding=false;
                if(tool.LineTension<.40f)winding=true;
                if(tool.TryHookedDefense(out var fight))
                {
                    if(fight.fightPhase==FishBehaviour.SurgeWindup && arc && arc.Warning)
                    {
                        if(warningAt==0)UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"07-shared-reel-warning.png"));
                        warningAt=fight.fightAt;
                    }
                    bool running=fight.fightPhase is FishBehaviour.Surge or FishBehaviour.LastEscape;
                    if(running && fight.fightTug>0 && warningAt>0 && fight.fightAt-warningAt>.28)sawTug=true;
                    if(running)
                    {
                        if(!wasRunning){runStart=fight.position;runStartLength=tool.LineLength;}
                        largestRun=Mathf.Max(largestRun,Vector3.Distance(runStart,fight.position));
                        fastestRun=Mathf.Max(fastestRun,fight.velocity.magnitude);
                        mostLineGiven=Mathf.Max(mostLineGiven,tool.LineLength-runStartLength);
                    }
                    wasRunning=running;
                    tool.DefenseFixtureWind(holdThroughRuns || winding && !running && fight.fightPhase!=FishBehaviour.SurgeWindup);
                }
                else tool.DefenseFixtureWind(winding);
                if(arc)maxNeedle=Mathf.Max(maxNeedle,arc.Load);
                if(d.TryDefenseAnchor(hunter,out var point))host.LookAtConsole(point);
                await Awaitable.NextFrameAsync();
            }
            tool.DefenseFixtureWind(false);
            if(measureRun)
            {
                report.Check(sawTug && largestRun>.60f && fastestRun>2.1f && mostLineGiven>.10f,
                    FormattableString.Invariant($"{species} warned on the HUD and ran {largestRun:F2} m at {fastestRun:F2} m/s, paying out {mostLineGiven:F2} m of real line."));
                if(holdThroughRuns)
                {
                    report.Check(!tool.HasDefenseLine && tool.CatchCount==before && maxNeedle>.76f &&
                        d.TryDefenseFight(hunter,out _),"Winding through the warned runs broke the overloaded line and left the stalker alive.");
                    return;
                }
            }
            report.Check(!tool.HasDefenseLine && tool.CatchCount==before+1,
                $"The swimming predator lands in {Time.realtimeSinceStartup-start:F2} seconds. " +
                $"Line {tool.HasDefenseLine}, spool {tool.LineLength:F2} m, catch {tool.CatchCount}, prior {before}.");
            if(species==DefenseSpecies.Stalker)
                report.Check(sawTug && maxNeedle>.08f,"The ordinary fishing needle loads and warns before a real predator tug.");
            else
                report.Check(tool.HarpoonInHands,"Landing the rammer keeps the harpoon selected.");
        }

        static async Awaitable BlastWater(Report report,string folder)
        {
            var diver=UI.UiRoot.Instance.Context.Player;
            var director=RaidWorld.Instance.threats;
            var ship=Nereid.NereidVessel.Active;
            var side=ship.transform.right;
            Vector3 position=default,blast=default;
            bool byBed=Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-bed-blast")>=0;
            bool framed=false;
            int depth=RaidWorld.Instance.CurrentDepth;
            for(int n=0;n<60 && !framed;n++)
            {
                Vector3 radial=Quaternion.Euler(0,n*30,0)*side;
                var outer=director.DefenseCenter+radial*(17+n/12*5);
                if(!MarineSpawn.Floor(depth,outer,out var floor))continue;
                var target=byBed?floor.point+Vector3.up*1.15f:outer+Vector3.up*3.1f;
                if(!byBed)target.y=Mathf.Max(target.y,floor.point.y+UnderwaterBlastLook.Active.suspensionRadius);
                var camera=target+radial*(byBed?11:13)+Vector3.up*(byBed?3.7f:.65f);
                if(!Raid.Vfx.WaterFx.WaterAt(target) || !MarineSpawn.InOpenWater(depth,target,.85f) ||
                    !MarineSpawn.InOpenWater(depth,camera,1.3f) || !MarineSpawn.ClearLeg(camera,target,.48f,20))continue;
                blast=target;
                position=camera;
                framed=true;
            }
            if(!framed)throw new InvalidOperationException("No open view of a submerged charge");
            diver.Teleport(position-Vector3.up*.6f);
            await Awaitable.WaitForSecondsAsync(.4f);
            diver.LookAtConsole(blast);
            await Awaitable.EndOfFrameAsync();
            report.Check(Raid.Vfx.WaterFx.WaterAt(blast),"The charge is immersed in the water column.");
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"clear-water.png"),960,false);
            // Capture the sub-second effect at regular simulation steps; render the
            // optical control in the same frame, with identical particles and camera.
            var oldCapture=Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime=1f/36;
                FisheryEffects.Play(blast,1);
                var shell=GameObject.Find("Объёмная ударная волна").GetComponent<MeshRenderer>();
                for(int frame=0;frame<28;frame++)
                {
                    await Awaitable.EndOfFrameAsync();
                    UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,$"blast-{frame:D2}.png"),960,false);
                    if(frame==8)
                    {
                        var block=new MaterialPropertyBlock();
                        shell.GetPropertyBlock(block);
                        float strength=block.GetFloat("_Refraction");
                        report.Check(shell.isVisible && shell.sharedMaterial.shader.isSupported && strength>0,
                            "The world-space pressure shell is visible in the player camera.");
                        block.SetFloat("_Refraction",0);
                        shell.SetPropertyBlock(block);
                        UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"pressure-control.png"),960,false);
                        block.SetFloat("_Refraction",strength);
                        shell.SetPropertyBlock(block);
                    }
                }
            }
            finally{Time.captureDeltaTime=oldCapture;}
            float elapsed=28f/36;
            var cloud=UnityEngine.Object.FindAnyObjectByType<BlastSuspension>();
            report.Check(cloud && cloud.GetComponent<MeshRenderer>().sharedMaterial.shader.isSupported,
                "The player renders a local volume after the pressure front.");
            foreach(float sample in new[]{1.5f,3f,6f,10f,15f,20f})
            {
                await Awaitable.WaitForSecondsAsync(sample-elapsed);
                elapsed=sample;
                diver.LookAtConsole(blast);
                await Awaitable.EndOfFrameAsync();
                UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,$"suspension-{sample*10:000}.png"),960,false);
                if(sample==3 || sample==6)
                {
                    var surface=cloud.GetComponent<MeshRenderer>();
                    surface.enabled=false;
                    try{UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,$"clear-control-{sample:0}.png"),960,false);}
                    finally{surface.enabled=true;}
                }
            }
            report.Check(!cloud,"The disturbed water clears after the configured lifetime.");
            report.phase="done";
        }

        static async Awaitable PlaySolo(Report report,string folder)
        {
            var world=RaidWorld.Instance;
            var d=world.threats;
            var player=UI.UiRoot.Instance.Context.Player;
            report.peers=1;
            ReportPhase("autonomous abductor",report,folder);
            if(!d.DefenseFixtureBegin(.75f,6000))throw new InvalidOperationException("Cannot begin the solo raid");
            d.DefenseFixtureForceAssault();
            d.DefenseFixturePauseGroups();
            report.Check(d.DefenseFixtureOpenWaterDuel(DefenseSpecies.Abductor,player,3,out int attacker),
                "The solo player entered open water near a live abductor.");
            var actor=d.DefenseActorAt(0);
            player.CameraImpulse.BeginBackgroundQa(30);
            Debug.Log($"[SoloGrip] diver scene {player.gameObject.scene.name}, director scene {d.gameObject.scene.name}, diver {player.transform.position:F2}, predator {actor.position:F2}.");
            AttackerPose? lastPose=null;
            bool sawTongue=false;
            float nextMotionLog=0;
            await Wait(()=>
            {
                if(d.TryDefenseAnchor(attacker,out var point))player.LookAtConsole(point);
                for(int i=0;i<d.DefenseActorCount;i++)
                {
                    var sample=d.DefenseActorAt(i);
                    if(sample.id!=attacker || lastPose==sample.pose && Time.realtimeSinceStartup<nextMotionLog)continue;
                    nextMotionLog=Time.realtimeSinceStartup+1.1f;
                    lastPose=sample.pose;
                    sawTongue|=sample.pose==AttackerPose.Tongue;
                    Debug.Log("[SoloGrip] "+d.DefenseFixtureMotion(attacker,player));
                }
                return player.RaidGripVisual==attacker && player.CanBreakRaidGrip;
            },"natural abductor windup, strike and grip",14);
            report.Check(player.IsTrapped,"The ordinary attack grabbed a solo diver.");
            report.Check(sawTongue,"The natural windup launched the squid's tongue before the grip.");
            Vector3 grabbedAt=player.transform.position;
            await Wait(()=>
            {
                if(d.TryDefenseAnchor(attacker,out var point))player.LookAtConsole(point);
                return Vector3.Distance(grabbedAt,player.transform.position)>.65f;
            },"captured diver actively dragged in the current",2);
            report.Check(player.CanBreakRaidGrip,"The diver remained in the grip while being physically dragged.");
            await Wait(()=>d.DefenseFixtureTongueWrap(attacker,out _,out var center) &&
                Vector3.Distance(center,player.transform.position)<.25f,"the player's own torso is wrapped by the tongue",1);
            if(d.TryDefenseAnchor(attacker,out var squid))
            {
                Vector3 front=Vector3.ProjectOnPlane(squid-player.transform.position,Vector3.up).normalized;
                var oblique=Quaternion.AngleAxis(42,Vector3.up)*front;
                player.LookAtConsole(player.transform.position+oblique*.64f+Vector3.up*.18f);
                await Awaitable.NextFrameAsync();
                UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"08-first-person-tongue-wrap.png"));
            }
            var rescue=player.GetComponent<RescueTool>();
            rescue.QaStruggle(.37f);
            await Wait(()=>rescue.DisplayProgress>.07f,"F must build real server progress",1.1f);
            await Wait(()=>rescue.DisplayProgress==0,"released F must cancel progress",1.25f);
            report.Check(player.CanBreakRaidGrip,"A short tap or released hold cannot complete the breakout.");
            rescue.QaStruggle(5);
            await Wait(()=>
            {
                if(d.TryDefenseAnchor(attacker,out var point))player.LookAtConsole(point);
                return rescue.DisplayProgress>.37f;
            },"visible struggle before release",1.4f);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"08-solo-struggle.png"));
            await Wait(()=>!player.CanBreakRaidGrip,"a full F hold releases the server grip",4.5f);
            await Wait(()=>!player.IsTrapped && player.RaidStrugglePose(out _,out float kick) && kick>.18f,
                "the animated kick follows the release",.58f);
            report.Check(player.RaidGripVisual==0,"A full F hold frees the diver and starts the release animation.");
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"09-solo-breakout.png"));
            ReportPhase("unrescued squid pull",report,folder);
            d.DefenseFixtureEnd();
            await Wait(()=>!d.DefenseActive && player.CanBeRaidCaptive,"next legitimate squid attempt",15);
            if(!d.DefenseFixtureBegin(.75f,6000))throw new InvalidOperationException("Cannot begin another squid attack");
            d.DefenseFixtureForceAssault();d.DefenseFixturePauseGroups();
            if(!d.DefenseFixtureOpenWaterDuel(DefenseSpecies.Abductor,player,4,out int next))
                throw new InvalidOperationException("The next squid needs an open approach");
            await Wait(()=>player.RaidGripVisual==next,"squid catches the unresisting diver",12);
            float startPull=Time.realtimeSinceStartup;
            await Wait(()=>player.IsDead && player.IsConsumed,"the squid pulls a captive into its mouth",12);
            float elapsed=Time.realtimeSinceStartup-startPull;
            report.Check(elapsed>=4.65f && elapsed<11,"The unrescued diver has a readable pull window and dies at the beak.");
            report.phase="done";
        }

        static void ReportPhase(string phase,Report report,string folder)
        {
            report.phase=phase;
            Write(Path.Combine(folder,"defense.json"),report);
            Debug.Log("[DefenseQA] "+phase);
        }
    }
}
#endif
