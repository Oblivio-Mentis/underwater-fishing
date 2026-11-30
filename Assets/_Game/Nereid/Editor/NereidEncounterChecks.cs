using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet.Object.Synchronizing;
using UnityEditor;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    // Run on a host in Play Mode. Fixtures stage positions, travel and inventory.
    // Predators decide, move, telegraph and deal damage on normal FishNet simulation ticks.
    public static class NereidEncounterChecks
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        sealed class Until
        {
            public string label;
            public Func<bool> ready;
            public Func<string> details;
            public float seconds;
        }
        sealed class SavedDiver
        {
            public DiverMotor motor;
            public Vector3 position;
            public DiverMotor.DiverState state;
        }
        static RaidWorld world;
        static ThreatDirector threats;
        static DiverMotor diver;
        static HarpoonTool tool;
        static string savePath;
        static TeamProgress original;
        static int originalDepth;
        static readonly List<SavedDiver> saved=new();
        static readonly List<string> passed=new();
        static IEnumerator<Until> checks;
        static Until waiting;
        static double deadline;
        public static string Status { get;private set; }="Idle";

        [MenuItem("RAID/QA/Run reef encounters on host")]
        public static void Start() => Begin(false);

        [MenuItem("RAID/QA/Check wild arrivals on both depths")]
        public static void StartArrivals() => Begin(true);

        static void Begin(bool checkArrivals)
        {
            if(checks!=null)throw new InvalidOperationException("Reef probe is already running.");
            world=RaidWorld.Instance;threats=ThreatDirector.Instance;
            if(!EditorApplication.isPlaying || world==null || !world.IsServerInitialized || threats==null || NereidVessel.Active==null || world.Team==null)
                throw new InvalidOperationException("Start the NEREID scene as host before running the encounter check.");
            if(world.TravelRemaining>0 || world.FishRoute.active || world.Team.hoistPhase!=HoistPhase.Loading)
                throw new InvalidOperationException("Finish the active travel, fish route, or hoist before running the encounter check.");
            saved.Clear();passed.Clear();
            foreach(var candidate in DiverMotor.ServerDivers)
            {
                var gear=candidate.GetComponent<HarpoonTool>();
                if(candidate.IsHelpless || candidate.IsTrapped || gear==null || gear.CatchCount!=0 || gear.HookedFish!=null || gear.TetherActive ||
                    Enumerable.Range(2,gear.PocketCapacity).Any(gear.HasBallInSlot))
                    throw new InvalidOperationException("Run the probe with living divers and empty hands and pockets.");
                saved.Add(new SavedDiver{motor=candidate,position=candidate.transform.position,state=DiverState(candidate).Value});
            }
            diver=DiverMotor.ServerDivers.FirstOrDefault(x=>x.IsOwner)??DiverMotor.ServerDivers.FirstOrDefault();
            if(diver==null)throw new InvalidOperationException("Wait for the host diver to spawn.");
            tool=diver.GetComponent<HarpoonTool>();original=world.Team;originalDepth=world.CurrentDepth;
            savePath=(string)Field(world,"savePath").GetValue(world);
            // The real save object never receives fixture cargo or a save write.
            Field(world,"savePath").SetValue(world,null);
            checks=(checkArrivals ? WildArrivals() : Sequence()).GetEnumerator();waiting=null;Status="Running";
            EditorApplication.update+=Tick;
        }

        static IEnumerable<Until> WildArrivals()
        {
            var ship = NereidVessel.Active;
            if (UnityEngine.Object.FindAnyObjectByType<GoshaHuntTrial>())
                throw new InvalidOperationException("The Gosha trial is active during an ordinary expedition");
            for (int depth = 1; depth <= 2; depth++)
            {
                Stage(depth);
                Place(NereidDeckNavigation.CrewSpawn(0, Vector3.up));
                yield return Wait($"Depth {depth} crew is inside", () => diver.IsInside);
                var ahead = diver.transform.position + Vector3.up * .6f + diver.AimDirection * 36f;
                if (ReefHabitats.CanArrive(ahead, 0, 48, true))
                    throw new InvalidOperationException("Aboard observer did not protect the window sightline");
                var fish = UnityEngine.Object.FindObjectsByType<FishActor>().Where(f => f.depthTier == depth).ToArray();
                var seen = new HashSet<long>();
                var zones = new HashSet<string>();
                int capacity = Math.Min(fish.Length, fish.First().HabitatPopulationLimit);
                var predators = (SyncList<ThreatDirector.AttackerSnapshot>)Field(threats, "defenseActors").GetValue(threats);
                var births = new Dictionary<DefenseSpecies, int>();
                var legacy = (SyncVar<ThreatDirector.ThreatSnapshot>)Field(threats, "state").GetValue(threats);
                float closestFish = float.PositiveInfinity, stalkerDistance = 0f, eelDistance = 0f;
                yield return Wait($"Depth {depth} fills its habitats with the crew on board", () =>
                {
                    int active = 0;
                    foreach (var animal in fish)
                    {
                        if (!animal.InHabitat) continue;
                        active++;
                        if (!seen.Add(animal.CargoId)) continue;
                        float distance = Mathf.Sqrt(ship.HullDistanceSquared(animal.transform.position));
                        if (distance < ship.fishArrivalClearance - .15f)
                            throw new InvalidOperationException($"{animal.SpeciesId} entered {animal.HabitatName} at {distance:F1} m from hull");
                        closestFish = Mathf.Min(closestFish, distance);
                        zones.Add(animal.HabitatName);
                    }
                    if (legacy.Value.PredatorHealth > 0 || threats.DefenseActorCount != 0)
                        throw new InvalidOperationException("Duplicate legacy hunter or unexpected siege actor during ordinary patrol");
                    foreach (var predator in predators)
                    {
                        if (!predator.ocean) throw new InvalidOperationException("Non-patrol actor in open water");
                        if (births.TryGetValue(predator.kind, out var seenId))
                        {
                            if (seenId != predator.id) throw new InvalidOperationException($"Duplicate {predator.kind} patrol");
                            continue;
                        }
                        float distance = Mathf.Sqrt(ship.HullDistanceSquared(predator.position));
                        if (distance < ship.predatorArrivalClearance)
                            throw new InvalidOperationException($"{predator.kind} arrived {distance:F1} m from the hull");
                        births.Add(predator.kind, predator.id);
                        if (predator.kind == DefenseSpecies.Stalker)
                        {
                            if (!threats.AnglerPresent || threats.AnglerPosition != predator.position)
                                throw new InvalidOperationException("HUD hunter and world patrol disagree");
                            stalkerDistance = distance;
                        }
                    }
                    if (eelDistance == 0f && threats.Reef.HasEel)
                    {
                        eelDistance = Mathf.Sqrt(ship.HullDistanceSquared(threats.Reef.Eel));
                        if (eelDistance < ship.predatorArrivalClearance) throw new InvalidOperationException("Net eel arrived beside hull");
                    }
                    return active >= capacity && births.Count == 5 && stalkerDistance > 0 && (depth == 1 || eelDistance > 0);
                }, 40, () => $"Depth {depth}: fish {fish.Count(f=>f.InHabitat)}/{capacity}; wild species {string.Join(", ",births.Keys)}; NetEel {threats.Reef.HasEel}");
                passed.Add($"Depth {depth}: {capacity} fish across {zones.Count} habitats, closest arrival {closestFish:F1} m, {births.Count} distinct ocean patrols, Stalker {stalkerDistance:F1} m"
                    + (depth == 2 ? $", Net eel {eelDistance:F1} m" : ""));
                var start = threats.AnglerPosition;
                yield return Wait($"Depth {depth} Stalker swims on patrol", () => Vector3.Distance(start, threats.AnglerPosition) > 2f, 14);
            }
        }

        static IEnumerable<Until> Sequence()
        {
            Stage(1);
            yield return Wait("Shelf has a fixed cargo berth, an elevated ledge and a traversable gate",()=>LandscapeReady(false),6);
            var school=UnityEngine.Object.FindObjectsByType<FishActor>().Where(f=>f.depthTier==1).ToArray();
            yield return Wait("Travel begins with a quiet fishing ground",()=>school.All(f=>!f.InHabitat));
            yield return Wait("The first fish swim into the habitat",()=>school.Any(f=>f.InHabitat),6);
            var scout=school.First(f=>f.InHabitat);
            var start=scout.transform.position;
            yield return Wait("Scout swims several body lengths on patrol",()=>Vector3.Distance(scout.transform.position,start)>2f,4);
            var aim=diver.AimDirection;
            var side=Vector3.Cross(Vector3.up,aim).normalized;
            var eye=scout.transform.position-aim*6.7f+side*1.65f;
            Place(eye-Vector3.up*.6f);
            int accepted=tool.ShotSequence;
            if(!(bool)typeof(HarpoonTool).GetMethod("QaFireOwned",Private).Invoke(tool,null))throw new InvalidOperationException("Keep the harpoon equipped and the HUD closed to menus.");
            yield return Wait("An accepted near miss startles a free fish",()=>tool.ShotSequence>accepted && scout.Startled && tool.HookedFish==null);
            Place(new Vector3(1,1.1f,1));
            yield return Wait("Fish settles after the shot",()=>!scout.Startled,6);
            start=scout.transform.position;
            Place(start+new Vector3(.3f,.15f,1.65f));
            yield return Wait("A close living swimmer makes the scout flee",()=>scout.Startled);
            yield return Wait("Startled fish actually moves away",()=>Vector3.Distance(diver.transform.position,scout.transform.position)>2.5f);
            Place(new Vector3(1,1.1f,1));
            yield return Wait("Schools fill the shelf over successive arrivals",()=>school.Count(f=>f.InHabitat)>=12,22);
            if(school.Where(f=>f.InHabitat).Select(f=>f.HabitatName).Distinct().Count()<2)
                throw new InvalidOperationException("Staggered fish did not occupy separate habitats.");
            yield return Pause(6.6f);
            if(school.Count(f=>f.InHabitat)>scout.HabitatPopulationLimit)throw new InvalidOperationException("Wild fish exceeded the habitat population limit.");
            bool deckFog=RenderSettings.fog;
            float deckDensity=RenderSettings.fogDensity;
            foreach(bool breakLine in new[]{false,true})
            {
                // Stage only the shooter's position. Both the impact and line loss run through
                // the real harpoon, collider, network command and server fish FSM.
                Vector3 direction=diver.AimDirection;
                var body=scout.ImpactSurface(false);
                Place(body.TransformPoint(Vector3.forward*.09f)-direction*3.7f-Vector3.up*.6f);
                if(!(bool)typeof(HarpoonTool).GetMethod("QaFireOwned",Private).Invoke(tool,null))
                    throw new InvalidOperationException("Owned shot unavailable in escape check.");
                yield return Wait("Harpoon attached before "+(breakLine?"range break":"release"),()=>tool.HookedFish==scout && scout.Mode==FishMode.Struggling);
                if(breakLine) Place(diver.transform.position-direction*(tool.tuning.maxRange+1));
                else if(!(bool)typeof(HarpoonTool).GetMethod("QaReleaseOwned",Private).Invoke(tool,null))
                    throw new InvalidOperationException("Owned release unavailable.");
                Vector3 releasePoint=diver.transform.position+Vector3.up*.6f;
                float releaseRange=Vector3.Distance(scout.transform.position,releasePoint);
                yield return Wait("Fish clears the Stalker after "+(breakLine?"a broken line":"manual release"),
                    ()=>tool.HookedFish==null && scout.Startled && Vector3.Distance(scout.transform.position,releasePoint)>releaseRange+3f,3);
                Place(new Vector3(1,1.1f,1));
                yield return Wait("Escaped fish resumes its patrol",()=>scout.Mode==FishMode.Roam && !scout.Startled,6);
            }
            yield return Wait("Dry deck restores its original visibility",()=>diver.IsInside && UnderwaterLook.Instance.WaterBlend==0 &&
                RenderSettings.fog==deckFog && Mathf.Approximately(RenderSettings.fogDensity,deckDensity));
            // The previous exercise made real struggle noise. Start a fresh sandbox expedition
            // so that its pending hunt (or its cooldown) cannot determine this test's opening.
            Stage(1);
            yield return Wait("Wild stalker enters the shallow reef on patrol",
                ()=>threats.AnglerPresent && !threats.Reef.Deep && threats.AnglerStage==ThreatDirector.HuntStage.Watching,10);
            var deck=NereidDeckNavigation.CrewSpawn(0,new Vector3(1,1.1f,1));
            Place(QuietUpperWater());
            yield return CheckUpperWater("Shelf",UnderwaterGrading.Active.Shallow);
            float shelfFog=RenderSettings.fogDensity;
            float shelfExtinction=Shader.GetGlobalVector("_NereidReefClarity").x;
            Place(deck);
            yield return Wait("Stalker is patrolling before the first encounter",()=>diver.IsInside &&
                threats.AnglerStage==ThreatDirector.HuntStage.Watching);
            int bites=threats.BiteSequence;
            Place(AnglerWater(3.8f));
            yield return Wait("Wild Stalker warns a reachable swimmer",()=>threats.AnglerStage==ThreatDirector.HuntStage.Display &&
                threats.OceanAttackNear(diver.transform.position),10);
            Place(deck);
            yield return Wait("Entering shelter cancels the warned attack",()=>diver.IsInside &&
                threats.AnglerStage==ThreatDirector.HuntStage.Recovery && threats.BiteSequence==bites,5);
            yield return Wait("Stalker resumes patrol after the prey escapes",()=>threats.AnglerPresent &&
                threats.AnglerStage==ThreatDirector.HuntStage.Watching && threats.BiteSequence==bites,9);
            Place(AnglerWater(3.9f));
            yield return Wait("Stalker winds up for a second encounter",()=>threats.AnglerStage==ThreatDirector.HuntStage.Display,10);
            var chargeFrom=threats.AnglerPosition;
            float health=diver.Health;
            yield return Wait("Stalker lunges from its telegraph",()=>threats.AnglerStage==ThreatDirector.HuntStage.Pursuit ||
                threats.BiteSequence==bites+1 && Vector3.Distance(chargeFrom,threats.AnglerPosition)>.35f,5);
            yield return Wait("One Stalker bite hits the correct diver and damages the suit",()=>
                threats.BiteSequence==bites+1 && threats.BiteVictim==diver.OwnerId && diver.Health<health,4);
            Place(deck);
            yield return Wait("The Stalker returns to patrol without a second bite",()=>diver.IsInside && threats.AnglerPresent &&
                threats.AnglerStage==ThreatDirector.HuntStage.Watching && threats.BiteSequence==bites+1,8);
            yield return Wait("Bottom trap occupies its reef site",()=>threats.Reef.HasClam,15);
            Place(ThreatDirector.ClamBed+Vector3.up*.21f);
            yield return Wait("Bottom trap closes and holds",()=>diver.IsTrapped&&threats.Reef.ClamClosed);
            diver.Rescue();
            yield return Wait("Clam releases after server rescue",()=>!diver.IsTrapped&&!threats.Reef.ClamClosed);

            Stage(2);
            yield return Wait("Depth two active",()=>threats.Reef.Active&&threats.Reef.Deep);
            yield return Wait("Rift has a fixed cargo berth and an open descent to the lower fault",()=>LandscapeReady(true),6);
            Place(QuietUpperWater());
            yield return CheckUpperWater("Rift",UnderwaterGrading.Active.Abyss);
            if(RenderSettings.fogDensity<=shelfFog || Shader.GetGlobalVector("_NereidReefClarity").x<=shelfExtinction)
                throw new InvalidOperationException("The Rift must have a shorter sightline than the shelf at the same height.");
            Place(deck);
            yield return Wait("NetEel occupies its deep-water patrol",()=>threats.Reef.HasEel,15);
            FillCreel(2);
            int previousSlot=tool.ActiveSlot;
            if(!(bool)typeof(HarpoonTool).GetMethod("StoreBall",Private).Invoke(tool,null))
                throw new InvalidOperationException("Could not stage a ball in the remaining pocket.");
            try
            {
                Place(threats.Reef.Eel+Vector3.forward*1.2f);
                yield return Pause(1.7f);
                if(threats.Reef.EelPhase!=0 || tool.CatchCount!=2 || !tool.HasFullCreel)
                    throw new InvalidOperationException("Two fish and a pocketed ball must not attract an eel.");
            }
            finally
            {
                if(tool!=null && tool.IsServerInitialized)
                {
                    typeof(HarpoonTool).GetMethod("RemoveBall",Private).Invoke(tool,null);
                    typeof(HarpoonTool).GetMethod("EquipSlot",Private).Invoke(tool,new object[]{previousSlot});
                }
            }
            tool.DropCargo();
            FillCreel();
            Place(threats.Reef.Eel+Vector3.forward*1.2f);
            yield return Wait("Eel warns with three pocket fish",()=>threats.Reef.EelPhase==1&&tool.CatchCount==3);
            if(!tool.DropOneCatch())throw new InvalidOperationException("Could not drop the selected catch.");
            yield return Wait("Dropped fish diverts eel",()=>threats.Reef.EelPhase==3&&tool.CatchCount==2);
            Place(new Vector3(0,1.5f,0));
            tool.DropCargo();Stage(2);
            yield return Wait("Deep encounter restarted with a NetEel",()=>threats.Reef.Active&&threats.Reef.Deep&&threats.Reef.HasEel,15);
            FillCreel();Place(threats.Reef.Eel+Vector3.forward*.85f);health=diver.Oxygen;
            yield return Wait("Eel bites and steals exactly one fish",()=>tool.CatchCount==2&&diver.Oxygen<=health-6&&threats.Message.Contains("Сетевик"));
            tool.DropCargo();

            Stage(2);
            yield return Wait("Rift reset with a Kraken",()=>threats.Reef.Deep&&threats.Reef.HasKraken,15);
            Place(ThreatDirector.Rift+new Vector3(0,3.1f,4.2f));
            Hoist();
            yield return Wait("Sustained winch telegraphs locked Kraken sweep",()=>threats.Reef.KrakenPhase==1,6);
            health=diver.Oxygen;
            yield return Wait("Exposed target takes Kraken sweep",()=>threats.Reef.KrakenPhase==2&&diver.Oxygen<=health-22&&threats.Message.Contains("Кракен"),4);

            Stage(2);
            yield return Wait("Rift reset for escape with a Kraken",()=>threats.Reef.Deep&&threats.Reef.HasKraken,15);
            Place(ThreatDirector.Rift+new Vector3(0,3.1f,4.2f));
            Hoist();
            yield return Wait("Second sweep telegraphs",()=>threats.Reef.KrakenPhase==1,6);
            health=diver.Oxygen;Vector3 locked=threats.Reef.Sweep;
            Place(locked+Vector3.forward*7.3f);
            yield return Wait("Swimming out of the locked area avoids hit",()=>threats.Reef.KrakenPhase==2&&Vector3.Distance(locked,threats.Reef.Sweep)<.1f&&diver.Oxygen>health-8,4);
        }

        static bool LandscapeReady(bool deep)
        {
            string label=deep?"Needle Rift floor and collision":"Pale Shoals / shelf terraces and sand channels";
            var floor=GameObject.Find(label)?.GetComponent<MeshCollider>();
            if(floor==null)return false;
            bool Height(float x,float z,out float y)
            {
                if(floor.Raycast(new Ray(new Vector3(x,16,z),Vector3.down),out var hit,78))
                {
                    y=hit.point.y;
                    return true;
                }
                y=0;
                return false;
            }
            if(!Height(23,-28,out float berth) || Mathf.Abs(berth+17.47f)>.22f)return false;
            if(deep)
            {
                if(!Height(46,-88,out float fault) || fault>berth-17)return false;
                return PassageClear(new(50,-22,-68),new(49,-24,-81));
            }
            if(!Height(60,-49,out float ledge) || ledge<berth+5 ||
                !Height(47.5f,-72,out float basin) || basin>berth-3)return false;
            return PassageClear(new(43,-11.9f,-43),new(44.5f,-11.9f,-57));
        }

        static bool PassageClear(Vector3 from,Vector3 to)
        {
            Vector3 delta=to-from;
            return !Physics.SphereCast(from,.56f,delta.normalized,out _,delta.magnitude,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        static Vector3 QuietUpperWater()
        {
            var ship=NereidVessel.Active.transform;
            float safeRange=Mathf.Max(threats.defenseTuning.oceanHuntRadius,threats.defenseTuning.squidTongueRange)+6f;
            for(int i=0;i<16;i++)
            {
                var direction=Quaternion.AngleAxis(i*22.5f,Vector3.up)*ship.right;
                var point=ship.position+direction*24f;
                point.y=-6f;
                if(MarineSpawn.InOpenWater(world.CurrentDepth,point,.9f) && !threats.OceanPredatorNear(point,safeRange))
                    return point;
            }
            throw new InvalidOperationException("No quiet open upper-water sample site around the ship.");
        }

        static Until CheckUpperWater(string region,UnderwaterGrading.State state)
        {
            const string clarity="_NereidReefClarity";
            return Wait(region+" upper water applies its authored fog and scattering",()=>!diver.IsInside &&
                UnderwaterLook.Instance.WaterBlend==1 && RenderSettings.fog && RenderSettings.fogMode==FogMode.ExponentialSquared &&
                Mathf.Abs(RenderSettings.fogDensity-state.fogTop)<.0001f &&
                (Shader.GetGlobalVector(clarity)-state.clarityTop).sqrMagnitude<.000000001f,6,
                ()=>$"{region} wet blend {UnderwaterLook.Instance.WaterBlend:F3}, fog {RenderSettings.fogDensity:F5} expected {state.fogTop:F5}, extinction {Shader.GetGlobalVector(clarity).x:F6} expected {state.clarityTop.x:F6}.");
        }

        static Vector3 AnglerWater(float distance)
        {
            var at=threats.AnglerPosition;
            var forward=Vector3.ProjectOnPlane(threats.ReefHunterHeading,Vector3.up).normalized;
            if(forward.sqrMagnitude<.01f)forward=Vector3.forward;
            for(int i=0;i<16;i++)
            {
                var direction=Quaternion.AngleAxis(i*22.5f,Vector3.up)*forward;
                var chest=at+direction*distance;
                var point=chest-Vector3.up*.60f;
                if(!MarineSpawn.InOpenWater(world.CurrentDepth,point,.55f))continue;
                int mask=Physics.DefaultRaycastLayers & ~(1<<ThreatDirector.RaiderLayer);
                if(!Physics.SphereCast(at,.38f,direction,out _,distance,mask,QueryTriggerInteraction.Ignore))
                    return point;
            }
            throw new InvalidOperationException("No open approach for the Stalker encounter");
        }

        static void Stage(int tier)
        {
            tool.DropCargo();diver.Rescue();
            var fixture=new TeamProgress(world.progression){hungerRemaining=3600};
            fixture.teamSkills.Add(SkillTreeDefinition.Id(SkillLine.Hull,1));
            Field(world,"team").SetValue(world,fixture);
            Travel(tier);
            var value=DiverState(diver);var state=value.Value;
            state.Oxygen=diver.tuning.oxygenCapacity;state.Stress=0;value.Value=state;
        }

        static void FillCreel(int count=3)
        {
            var catches=UnityEngine.Object.FindObjectsByType<FishActor>().Where(f=>!f.RequiresPartner&&f.IsServerInitialized).Take(count).ToArray();
            if(catches.Length<count)throw new InvalidOperationException("The eel fixture requires real pocket fish.");
            foreach(var fish in catches)
            {
                fish.SetDepthActive(true);
                // This encounter fixture stages cargo directly; fishing is exercised by the two-peer trial.
                Field(tool,"_fish").SetValue(tool,fish);
                var stow=typeof(HarpoonTool).GetMethod("StowCapture",Private);
                if(!(bool)stow.Invoke(tool,new object[]{fish}))throw new InvalidOperationException("Fixture pocket refused catch.");
            }
            if(tool.CatchCount!=count)throw new InvalidOperationException("Fish did not occupy the expected real pockets.");
        }

        static void Hoist()
        {
            if(!world.Team.LoadCargo(new CatchItem(710012,1,0,1,1,2),world.progression)||!world.Team.BeginHoist(world.progression))
                throw new InvalidOperationException("Real hoist rejected staged cargo.");
        }

        static void Place(Vector3 position){diver.Teleport(position);Physics.SyncTransforms();}
        static FieldInfo Field(object owner,string name)=>owner.GetType().GetField(name,Private)??throw new MissingFieldException(owner.GetType().Name,name);
        static SyncVar<DiverMotor.DiverState> DiverState(DiverMotor owner)=>(SyncVar<DiverMotor.DiverState>)Field(owner,"_state").GetValue(owner);
        static void Travel(int tier)
        {
            Field(world,"pendingDepth").SetValue(world,tier);
            typeof(RaidWorld).GetMethod("CompleteTravel",Private).Invoke(world,null);
            Physics.SyncTransforms();
        }
        static Until Wait(string label,Func<bool> condition,float seconds=3,Func<string> details=null)=>new(){label=label,ready=condition,seconds=seconds,details=details};
        static Until Pause(float seconds)
        {
            float time=Time.time+seconds;return Wait(null,()=>Time.time>=time,seconds+2);
        }

        static void Tick()
        {
            try
            {
                if(!EditorApplication.isPlaying||world==null||!world.IsServerInitialized)throw new InvalidOperationException("Host session ended.");
                if(waiting!=null)
                {
                    if(!waiting.ready())
                    {
                        if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException(waiting.details?.Invoke()??waiting.label??"Fixed tick timeout.");
                        return;
                    }
                    if(waiting.label!=null)passed.Add(waiting.label);
                }
                if(!checks.MoveNext()){Finish(null);return;}
                waiting=checks.Current;
                // Allow a slower player renderer to advance enough simulation ticks.
                deadline=EditorApplication.timeSinceStartup+2+waiting.seconds*3;
                Status="Running: "+waiting.label+" | passed "+passed.Count;
            }
            catch(Exception e){Finish(e.GetBaseException().Message);}
        }

        static void Finish(string failure)
        {
            EditorApplication.update-=Tick;
            checks?.Dispose();checks=null;waiting=null;
            try
            {
                if(world!=null&&world.IsServerInitialized)
                {
                    tool.DropCargo();diver.Rescue();
                    Field(world,"team").SetValue(world,original);Travel(originalDepth);
                    foreach(var player in saved)if(player.motor!=null&&player.motor.IsServerInitialized)
                    {player.motor.Teleport(player.position);DiverState(player.motor).Value=player.state;}
                    typeof(RaidWorld).GetMethod("Publish",Private).Invoke(world,null);
                }
            }
            catch(Exception e){failure=(failure??"")+" Restore: "+e.GetBaseException().Message;}
            finally{if(world!=null)Field(world,"savePath").SetValue(world,savePath);}
            Status=(failure==null?"PASS":"FAIL "+failure)+" | "+string.Join(" / ",passed);
            if(failure==null)Debug.Log("[RAID reef] "+Status);else Debug.LogWarning("[RAID reef] "+Status);
        }
    }
}
