#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;

namespace Raid
{
    static partial class ExpeditionDefenseTrial
    {
        const int FilmSeed=44617;
        const int FilmFps=12;

        static async Awaitable InspectIndustrialReef(Report report,string folder)
        {
            var world=RaidWorld.Instance;
            var owner=UI.UiRoot.Instance.Context.Player;
            for(int depth=1;depth<=2;depth++)
            {
                if(!world.StageDefenseFilmDepth(depth))throw new InvalidOperationException("Cannot enter survey depth");
                await Awaitable.WaitForSecondsAsync(1);
                var at=new Vector3(29,0,-33);
                if(!MarineSpawn.Floor(depth,at,out var bed))throw new InvalidOperationException("No seabed at the inspection point.");
                at.y=bed.point.y+.65f;
                for(int i=0;i<5;i++)
                {
                    var target=i<2?at:ThreatDirector.Rift+Vector3.up;
                    var eye=i switch {0=>at+new Vector3(-3,3,12),1=>at+new Vector3(6,5,-5),
                        2=>new Vector3(37,at.y+4,-24),_=>target+new Vector3(-6,4,11)};

                    if(i==4)
                    {
                        eye=new Vector3(22.07f,-8.94f,-16.40f);
                        target=eye+Quaternion.Euler(2.56f,141.43f,0)*Vector3.forward*65;
                    }
                    owner.Teleport(eye-Vector3.up*.6f);
                    float wait=Time.unscaledTime+.45f;
                    do{owner.LookAtConsole(target);await Awaitable.NextFrameAsync();}while(Time.unscaledTime<wait);
                    UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,$"reef-{depth}-{i}.png"),960,false);
                }
                report.Check(!GameObject.Find("Донный капкан") && !GameObject.Find("Petal hinge 0"),
                    $"No shell trap or hinged valves in the expedition on depth {depth}.");
                var team=world.Team;
                var period=team.gamePhase;
                float elapsed=team.dayElapsed,remaining=team.nightRemaining;
                foreach(bool night in new[]{false,true})
                {
                    team.gamePhase=night?GameCyclePhase.Night:GameCyclePhase.Day;
                    team.dayElapsed=0;
                    team.nightRemaining=60;
                    await Awaitable.WaitForSecondsAsync(1.6f);
                    report.Check(world.IsNight==night && world.threats.Reef.Active && world.threats.Reef.Deep==(depth==2) &&
                        !world.threats.HasRetiredRiftCreature(),
                        $"Depth {depth} {(night?"night":"day")}: no rift creature, inactive mesh, silt or sweep.");
                }
                team.gamePhase=period;
                team.dayElapsed=elapsed;
                team.nightRemaining=remaining;
                report.Check(world.expeditionLayout && world.expeditionLayout.chargeAperture &&
                    UnityEngine.Object.FindAnyObjectByType<Nereid.NereidFeedingReaction>(FindObjectsInactive.Include),
                    "The separate ship mouth and its feeding reaction are present.");
            }
            report.phase="done";
        }

        static async Awaitable NaturalSorties(Report report,string folder)
        {
            var world=RaidWorld.Instance;
            var director=world.threats;
            var record=new DefenseRecord{seed=FilmSeed,budget=34,appetite=world.Team.RequiredFood(world.progression),
                deficit=.82f,integrity=director.defenseTuning.maximumIntegrity};
            world.Team.ongoingDefense=record;
            director.ResumeDefense(record);
            var diver=UI.UiRoot.Instance.Context.Player;
            if(director.TryDefenseWindow(director.Defense.approachEnd,director.Defense.approachStart,out var window))
                diver.Teleport(window-Vector3.up*.60f);
            report.peers=DiverMotor.ServerDivers.Count;
            ReportPhase("natural sorties",report,folder);
            int wave=0,regroup=0;
            double earliest=0;
            Vector3 lastBearing=default;
            await Wait(()=>
            {
                var s=director.Defense;
                if(s.formingSortie && s.wave!=regroup)
                {
                    regroup=s.wave;
                    earliest=s.sortieAt;
                    report.regroupMask|=1<<s.wave;
                    report.checks.Add(FormattableString.Invariant($"After sortie {regroup}, the crew saw {earliest-director.DefenseClock:F2}s of warning."));
                }
                if(s.wave>wave)
                {
                    var heading=Vector3.ProjectOnPlane(s.sortieFocusPoint-director.DefenseCenter,Vector3.up).normalized;
                    float turn=Vector3.Angle(lastBearing,heading);
                    report.Check(wave==0 || regroup==wave && director.DefenseClock+.15>=earliest,
                        FormattableString.Invariant($"Sortie {s.wave} released at {director.DefenseClock:F1}s, turn {turn:F0} degrees."));
                    lastBearing=heading;
                    wave=report.sorties=s.wave;
                }
                if(wave>0)diver.LookAtConsole(director.DefenseApproachFocus);
                return wave>=3 || s.phase==DefensePhase.Recovery;
            },"three natural sorties from a fed aquarium's outer shield",172);
            report.Check(wave>=3 && report.regroupMask==6,"Three groups and two warnings passed through the authoritative encounter.");
            string observer=Path.Combine(folder,"guest.json");
            await Wait(()=>
            {
                if(!File.Exists(observer))return false;
                try
                {
                    var guest=JsonUtility.FromJson<Report>(File.ReadAllText(observer));
                    return guest!=null && guest.sorties>=3 && (guest.regroupMask&6)==6;
                }catch(IOException){return false;}
            },"replicated sortie signals",8);
            report.checks.Add("An independent LAN client saw both regroup windows and the third launch.");
            report.phase="done";
        }

        static async Awaitable Film(Report report,string folder,string[] args)
        {
            var world=RaidWorld.Instance;
            var d=world.threats;
            var host=UI.UiRoot.Instance.Context.Player;
            int depth=Array.IndexOf(args,"-raid-film-depth-2")>=0?2:1;
            if(!world.StageDefenseFilmDepth(depth))throw new InvalidOperationException("Film depth not available");
            await Awaitable.WaitForSecondsAsync(.65f);
            var team=world.Team;
            FishActor specimen=null;
            foreach(var fish in FishActor.ServerSchool)if(fish && fish.depthTier==depth && !fish.RequiresPartner){specimen=fish;break;}
            if(!specimen)throw new InvalidOperationException("Film has no fish for the cargo");
            for(int i=1;i<=20;i++)team.Deposit(specimen.ToCargo(900000+i),world.progression);
            var record=new DefenseRecord{
                seed=FilmSeed,budget=22,appetite=team.RequiredFood(world.progression),deficit=.78f,
                integrity=d.defenseTuning.maximumIntegrity
            };
            team.ongoingDefense=record;
            d.ResumeDefense(record);
            host.CameraImpulse.BeginBackgroundQa(60);
            ReportPhase("film observation window",report,folder);
            var vessel=Nereid.NereidVessel.Active;
            Vector3 bearing=Vector3.ProjectOnPlane(d.Defense.approachEnd-d.DefenseCenter,Vector3.up).normalized;
            Vector3 arrival=d.DefenseCenter+bearing*55+Vector3.up*3.8f;
            if(!d.TryDefenseWindow(d.Defense.approachEnd,d.Defense.approachStart,out var eyeAtWindow))
                throw new InvalidOperationException("No window with a clear line to the approaching shoal");
            if(Array.IndexOf(args,"-raid-grade-plates")>=0)
            {
                var reefEye=new Vector3(24.69f,-9.09f,-18.10f);
                for(int sample=0;sample<2;sample++)
                {
                    if(sample==1)await Wait(()=>d.DefenseCountdown<3,"blackout on the approaching wing",55);
                    for(int station=0;station<3;station++)
                    {
                        Vector3 eye=station<2?eyeAtWindow:reefEye;
                        Vector3 target=station switch {0=>d.Defense.approachEnd,
                            1=>eyeAtWindow-bearing*8+vessel.transform.forward*3.5f,_=>new Vector3(43,-14,-49)};
                        host.Teleport(eye-Vector3.up*.60f);
                        float end=Time.unscaledTime+.56f;
                        do{host.LookAtConsole(target);await Awaitable.EndOfFrameAsync();}while(Time.unscaledTime<end);
                        report.Check(host.IsInside==(station<2),$"Station {station} has the intended water state.");
                        UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,$"grade-{station}-{sample}.png"),960,false);
                    }
                }
                report.phase="done";
                return;
            }
            host.Teleport(eyeAtWindow-Vector3.up*.60f);
            await Awaitable.WaitForSecondsAsync(.24f);
            var windowFocus=Vector3.Lerp(d.Defense.approachEnd,d.Defense.approachStart,.43f);
            var camera=host.GetComponentInChildren<Camera>();
            if(!host.IsInside || Vector3.Distance(camera.transform.position,eyeAtWindow)>.32f)
                throw new InvalidOperationException($"The diver did not settle at the observation window: eye {camera.transform.position:F2}, expected {eyeAtWindow:F2}");
            var lightFrames=Path.Combine(folder,"00-preparation");
            Directory.CreateDirectory(lightFrames);
            var lighting=vessel.GetComponentInChildren<Nereid.NereidDefenseLighting>();
            double duration=d.Defense.assaultAt-d.Defense.beginsAt;
            for(int quarter=0;quarter<=2;quarter++)
            {
                double sampleAt=d.Defense.beginsAt+duration*quarter*.25;
                await Wait(()=>d.DefenseClock>=sampleAt,"preparation light sample",Mathf.Max(3f,(float)duration));
                host.LookAtConsole(windowFocus);
                await Awaitable.EndOfFrameAsync();
                UI.UiQaProbe.CapturePeerCamera(Path.Combine(lightFrames,$"{quarter:D2}.png"),864,false);
                report.checks.Add(FormattableString.Invariant($"Preparation at {d.SwarmAge:F1}s: blackout {d.DefenseBlackout:F3}, cabin {lighting.WorkLightGain:F3}."));
            }
            await Wait(()=>d.DefenseCountdown<20.8f,"first glints beyond the window",50);
            if(Array.IndexOf(args,"-raid-watch-sortie")>=0)
            {
                // One diver, one window, no spawning or forced phase changes during the take.
                Vector3 sight=d.DefenseApproachFocus,trackingSpeed=Vector3.zero;
                await Clip(folder,"watch",37,host,()=>
                {
                    sight=Vector3.SmoothDamp(sight,d.DefenseApproachFocus,ref trackingSpeed,.7f,18,Time.unscaledDeltaTime);
                    return sight;
                });
                report.Check(host.IsInside && d.Defense.wave>0,"The first live sortie departed while the camera stayed at the window.");
                report.Check(d.Defense.impact>0 || d.Defense.integrity<record.integrity,"The same take continued through contact with the shield.");
                report.phase="done";
                return;
            }
            await Clip(folder,"01-window",9,host,()=>windowFocus);
            await Wait(()=>d.DefenseCountdown<4.4f,"the wing banks away from the reserve",22);

            ReportPhase("film exterior approach",report,folder);
            Vector3 side=Vector3.Cross(Vector3.up,bearing);
            Vector3 exterior=default;
            int best=0;
            for(int step=0;step<25;step++)
            {
                int port=step%5-2;
                var point=d.DefenseCenter+bearing*(16+Mathf.Abs(port)*2)+side*(port*5.8f)+Vector3.up*(2.8f+step/5*2.7f);
                var eye=point+Vector3.up*.6f;
                if(vessel.ContainsSealed(eye) || !MarineSpawn.InOpenWater(depth,point,.66f) ||
                    !ClearFrame(eye,arrival))continue;
                int score=1;
                if(ClearFrame(eye,arrival+side*14))score++;
                if(ClearFrame(eye,arrival-side*14))score++;
                if(ClearFrame(eye,arrival+Vector3.up*13))score++;
                if(ClearFrame(eye,d.Defense.approachStart))score++;
                if(score<=best)continue;
                best=score;
                exterior=point;
            }
            if(best<3)throw new InvalidOperationException("Film needs a clear exterior view of the attack lane");
            host.Teleport(exterior);
            await Awaitable.WaitForSecondsAsync(.44f);
            await Clip(folder,"02-outside",9,host,()=>Vector3.Lerp(arrival,d.DefenseApproachFocus,.26f));

            ReportPhase("film shield contact",report,folder);
            await Wait(()=>d.Defense.phase==DefensePhase.Assault,"film assault",10);
            d.DefenseFixturePauseGroups();
            d.DefenseFixtureSpawn(DefenseSpecies.Remora,false,12,9);
            int latched=0;
            Vector3 contact=default,head=default;
            await Wait(()=>
            {
                for(int i=0;i<d.DefenseActorCount;i++)
                {
                    var actor=d.DefenseActorAt(i);
                    if(!actor.shieldAttached || !d.DefenseFixtureContact(actor.id,out _,out contact))continue;
                    head=actor.position;
                    latched=actor.id;
                    return true;
                }
                return false;
            },"a visible jaw planted on the shield",32);
            Vector3 focus=Vector3.Lerp(contact,head,.56f);
            var outward=(head-contact).normalized;
            bool sideView=false;
            for(int i=0;i<24 && !sideView;i++)
            {
                int sign=(i%2==0)?1:-1;
                float angle=(54-(i/2%4)*12)*sign;
                var eye=focus+(Quaternion.AngleAxis(angle,Vector3.up)*outward)*7+Vector3.up*(.6f-i/8);
                if(!MarineSpawn.InOpenWater(depth,eye,.82f) || !ClearFrame(eye,head))continue;
                host.Teleport(eye-Vector3.up*.6f);
                sideView=true;
            }
            if(!sideView)WatchField(host,d,focus,8);
            await Clip(folder,"03-shield",3,host,()=>
                d.TryDefenseSurface(latched,out var skin)?Vector3.Lerp(contact,skin.position,.56f):focus);
            d.DefenseFixtureSetIntegrity(0);
            await Clip(folder,"04-breach",4,host,()=>focus);
            report.Check(world.CurrentDepth==depth && d.Defense.breached,
                $"Seed {FilmSeed} on Depth {depth}: window, exterior, contact and breach recorded.");
            report.phase="done";

            bool ClearFrame(Vector3 from,Vector3 to) => MarineSpawn.ClearLeg(from,to,.20f,Vector3.Distance(from,to)-.5f);
        }

        static async Awaitable Clip(string root,string name,float duration,DiverMotor host,Func<Vector3> focus)
        {
            string folder=Path.Combine(root,name);
            Directory.CreateDirectory(folder);
            int frames=Mathf.RoundToInt(duration*FilmFps);
            float start=Time.realtimeSinceStartup;
            for(int frame=0;frame<frames;frame++)
            {
                float ready=start+frame/(float)FilmFps;
                do
                {
                    host.LookAtConsole(focus());
                    await Awaitable.EndOfFrameAsync();
                } while(Time.realtimeSinceStartup<ready);
                if((name=="watch" && frame==196 || name=="02-outside" && frame==50) && BankPlates)
                    UnityEngine.Object.FindFirstObjectByType<Nereid.DefenseAtmosphereView>()?.CaptureBankPlates(
                        Path.Combine(root,"bank-"+name),host.GetComponentInChildren<Camera>());
                if(name=="02-outside" && frame==50)
                {
                    var camera=host.GetComponentInChildren<Camera>();
                    var props=new MaterialPropertyBlock();
                    using var log=new StreamWriter(Path.Combine(root,"approach-surfaces.tsv"));
                    log.WriteLine("renderer\tshader\tx\ty\trange\tpromotion\tditherDistance\tschool\tlossyScale\tworldPitch\tscreenPitch");
                    foreach(var renderer in UnityEngine.Object.FindObjectsByType<Renderer>())
                    {
                        var screen=camera.WorldToViewportPoint(renderer.bounds.center);
                        if(screen.z<0 || screen.z>170 || screen.x<-.04f || screen.x>1.04f || screen.y<.46f || screen.y>1.4f ||
                            !renderer.enabled || !renderer.sharedMaterial)continue;
                        string shader=renderer.sharedMaterial.shader.name;
                        if(!shader.Contains("Predator") && !shader.Contains("Swarm") && !shader.Contains("Fish"))continue;
                        renderer.GetPropertyBlock(props);
                        var heading=renderer.transform.forward;
                        var tip=camera.WorldToViewportPoint(renderer.bounds.center+heading);
                        float worldPitch=Mathf.Asin(Mathf.Clamp(heading.y,-1f,1f))*Mathf.Rad2Deg;
                        float screenPitch=Mathf.Atan2((tip.y-screen.y)*camera.pixelHeight,
                            Mathf.Abs(tip.x-screen.x)*camera.pixelWidth)*Mathf.Rad2Deg;
                        log.WriteLine(FormattableString.Invariant($"{renderer.name}\t{shader}\t{screen.x:F3}\t{screen.y:F3}\t{screen.z:F2}\t{props.GetFloat(CoverageId):F3}\t{props.GetFloat("_EncounterClearance"):F2}\t{props.GetVector("_RaidSchoolForm")}\t{renderer.transform.lossyScale}\t{worldPitch:F1}\t{screenPitch:F1}"));
                    }
                }
                UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,$"{frame:D04}.png"),864,false);
                if((name=="02-outside" && (frame==30 || frame==50 || frame==78)) || (name=="01-window" && frame==85))
                {
                    // Capture exactly the same view with just the detached raid water removed.
                    Shader.SetGlobalFloat("_RaidHideSwarmWater",1);
                    try{UI.UiQaProbe.CapturePeerCamera(Path.Combine(root,$"{name}-{frame:D4}-still-water.png"),864,false);}
                    finally{Shader.SetGlobalFloat("_RaidHideSwarmWater",0);}
                }
            }
        }
        static readonly int CoverageId=Shader.PropertyToID("_RaidPromotion");
        static readonly bool BankPlates=Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-bank-plates")>=0;
    }

    public sealed partial class RaidWorld
    {
        internal bool StageDefenseFilmDepth(int tier)
        {
            if(!IsServerInitialized || team==null || tier<1 || tier>2)return false;
            if(CurrentDepth==tier)return true;
            if(!team.CanVisitDepth(tier))team.teamSkills.Add(SkillTreeDefinition.Id(SkillLine.Hull,1));
            pendingDepth=tier;
            CompleteTravel();
            return CurrentDepth==tier;
        }
    }
}
#endif
