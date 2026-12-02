#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Stopwatch=System.Diagnostics.Stopwatch;
using Raid.UI;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Raid.Nereid
{
    // Opt-in run from an owned network camera. The same marks file is used for baseline and candidate.
    internal sealed partial class ArtPassTrial : MonoBehaviour
    {
        [Serializable] sealed class Marks { public Mark[] cameras; }
        [Serializable] sealed class Mark
        {
            public string name, station, prop, workload;
            public int depth;
            public float bottomClearance;
            public Vector3 feet, look;
            // Relative to the observing diver: metres right, up and forward.
            public Vector3[] crewOffsets;
            public bool shipLocal, benchmark, mantleSequence;
        }
        [Serializable] sealed class Sample
        {
            public string name;
            public int depth, samples;
            public long workingSetBytes;
            public int drawCalls, setPassCalls, renderedTriangles;
            public Vector3 eye, direction;
            public bool inside;
            public double gameMedianMs, gameP95Ms;
            public int gameSamples, minimumOccupancy, presentedCpuSamples, presentedGpuSamples;
            public double frameMedianMs, frameP95Ms, cpuMedianMs, cpuP95Ms, gpuMedianMs, gpuP95Ms;
        }
        [Serializable] sealed class Result
        {
            public string status, phase, error, gpu, api, profile, pipeline;
            public int width, height, msaa, vsync, fittings;
            public float renderScale;
            public List<Sample> views=new();
        }

        internal static event Action<Camera> PrepareShoalStill;
        readonly Result result=new();
        const int BeginGpuCamera=41,EndGpuCamera=42;
        [DllImport("Raid016Timing")]static extern IntPtr GetArtTimingEvent();
        [DllImport("Raid016Timing")]static extern int ArtTimingReady();
        [DllImport("Raid016Timing")]static extern ulong ReadArtTiming(out ulong nanoseconds);
        string folder,marksFile;
        DiverMotor owner,peer;
        RaidWorld world;
        Camera eye;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            string[] args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-raid-art-pass");
            if(i<0 || i+2>=args.Length)return;
            if(Array.IndexOf(args,"-raid-save")<0)throw new InvalidOperationException("Art capture requires a disposable host save.");
            var driver=new GameObject("RAID-016 art comparison").AddComponent<ArtPassTrial>();
            driver.folder=Path.GetFullPath(args[i+1]);driver.marksFile=Path.GetFullPath(args[i+2]);
            Directory.CreateDirectory(driver.folder);
            driver.StartCoroutine(driver.Run());
        }

        IEnumerator Run()
        {
            result.status="running";
            var stack=new Stack<IEnumerator>();stack.Push(Capture());
            while(stack.Count>0)
            {
                object step=null;
                try
                {
                    IEnumerator top=stack.Peek();
                    if(!top.MoveNext()){stack.Pop();continue;}
                    if(top.Current is IEnumerator nested){stack.Push(nested);continue;}
                    step=top.Current;
                }
                catch(Exception e){result.status="failed";result.error=e.ToString();break;}
                yield return step;
            }
            if(result.status=="running")result.status="passed";
            Write();
            foreach(var frame in result.views)
                Debug.Log($"[RAID016] {frame.name} {frame.samples} timings CPU {frame.cpuMedianMs:F2} GPU {frame.gpuMedianMs:F2}");
            Debug.Log("[RAID016] "+result.status+" "+result.error);
#if UNITY_EDITOR
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-art-editor")>=0)
                UnityEditor.EditorApplication.Exit(result.status=="passed"?0:1);
#endif
        }

        void Write()=>File.WriteAllText(Path.Combine(folder,"views.json"),JsonUtility.ToJson(result,true));
        IEnumerator Await(string phase,Func<bool> ready,float seconds)
        {
            result.phase=phase;Write();
            float until=Time.realtimeSinceStartup+seconds;
            while(!ready())
            {
                if(Time.realtimeSinceStartup>until)throw new TimeoutException(phase);
                yield return null;
            }
        }

        IEnumerator Capture()
        {
            yield return Await("Owned diver and world ready",()=>
            {
                world=RaidWorld.Instance;owner=UiRoot.Instance?.Context.Player;
                return world && world.NetworkObject && world.IsServerInitialized && world.View!=null &&
                    owner && owner.NetworkObject && owner.IsOwner && world.TravelRemaining==0;
            },75);
            if (Array.IndexOf(Environment.GetCommandLineArgs(),"--verify-nereid-surfaces")>=0)
            {
                var hull=NereidVessel.Active.transform;
                var outside=hull.GetComponentsInChildren<Transform>().FirstOrDefault(node=>node.name=="NereidOceanEnvelope")
                    ?? hull.Find("Nereid_Exterior");
                if (!outside) throw new InvalidOperationException("Missing exterior assembly.");
                int CountPainted(Transform assembly) => assembly.GetComponentsInChildren<MeshRenderer>()
                    .Count(renderer=>renderer.enabled && renderer.sharedMaterials.Any(material=>material &&
                        material.shader.isSupported && material.HasProperty("_BaseColor") &&
                        (!material.HasProperty("_BumpMap") || !material.GetTexture("_BumpMap"))));
                var exteriorCount=CountPainted(outside);
                var vesselCount=CountPainted(hull);
                if(exteriorCount<5 || vesselCount<30)
                    throw new InvalidOperationException($"Incomplete painted surfaces: {vesselCount} total meshes, {exteriorCount} exterior.");
                Debug.Log($"[NEREID SURFACES] {vesselCount} painted meshes including {exteriorCount} exterior meshes");
            }
            var hardware=NereidVessel.Active.transform.Find("NEREID service fittings");
            result.fittings=hardware==null?0:hardware.GetComponentsInChildren<MeshRenderer>().Length;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-art-rebuild")>=0 && result.fittings==0)
                throw new InvalidOperationException("The rebuilt vessel did not restore its service models.");
            var marks=JsonUtility.FromJson<Marks>(File.ReadAllText(marksFile)).cameras;
            eye=owner.GetComponentInChildren<Camera>();
            peer=DiverMotor.ServerDivers.FirstOrDefault(d=>d && !d.IsOwner);
            bool alarm = Array.IndexOf(Environment.GetCommandLineArgs(), "-nereid-art-alarm") >= 0;
            bool liveDefense = marks.Any(m => m.workload == "defense");
            if (world.threats && !alarm && !liveDefense) world.threats.enabled=false;
            if (!marks.Any(m => m.workload == "mill")) world.StageArtStock();
            if (alarm)
            {
                var director = world.threats;
                if (!director || !director.DefenseFixtureBegin(.65f,12))
                    throw new InvalidOperationException("Cannot stage a ship alarm in the disposable campaign.");
                director.DefenseFixtureForceAssault();
                director.DefenseFixturePauseGroups();
                var lamps = FindAnyObjectByType<NereidDefenseLighting>();
                yield return Await("Emergency lighting active", () => lamps && lamps.AlarmActive && lamps.WorkLightGain < .7f, 24);
            }
            Application.runInBackground=true;
            QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
            result.gpu=SystemInfo.graphicsDeviceName;result.api=SystemInfo.graphicsDeviceType.ToString();
            result.profile=QualitySettings.names[QualitySettings.GetQualityLevel()];
            result.width=Screen.width;result.height=Screen.height;result.vsync=QualitySettings.vSyncCount;
            if(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {result.pipeline=urp.name;result.msaa=urp.msaaSampleCount;result.renderScale=urp.renderScale;}
            foreach(var mark in marks)yield return CaptureMark(mark);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-raid-shelf-lod") >= 0)
                yield return CheckShelfDetail();
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-transit-film")>=0)
                yield return NereidTransitFilm.Record(world,eye,folder);
        }

        IEnumerator CheckShelfDetail()
        {
            // Isolated visual specimen. Use the same retained contact triangles the harpoon reads.
            var fish = Instantiate(TripoSwimRig.Prefab("Bristlefish")).GetComponent<TripoSwimRig>();
            try
            {
                fish.enabled = true;
                var barycentric = Vector3.one / 3;
                Vector3? contact = null;
                foreach (float distance in new[] {2f, 160f, 2f})
                {
                    fish.transform.position = eye.transform.position + eye.transform.forward * distance;
                    var expected = distance > 100 ? fish.distantSkin : fish.fullSkin;
                    yield return Await("Owned camera selects " + expected.name, () => fish.skin.sharedMesh == expected, 3);
                    if (!fish.TryContact(false, 0, barycentric, out var point, out var normal) || normal.sqrMagnitude < .5f)
                        throw new InvalidOperationException("Lost the body contact surface across fish LODs.");
                    if (contact.HasValue && Vector3.Distance(point, contact.Value) > .005f)
                        throw new InvalidOperationException("The same harpoon hit moved relative to its bones after a LOD swap.");
                    contact = point;
                }
                var floor = ProceduralReef.Active.Bed;
                if (!floor || !floor.Raycast(new Ray(floor.bounds.center + Vector3.up * (floor.bounds.extents.y+2),
                    Vector3.down), out _, floor.bounds.size.y+4))
                    throw new InvalidOperationException("Generated seabed does not support a downward raycast.");
                var coarse = FindObjectsByType<MeshRenderer>().Where(r => r.forceMeshLod == 1 &&
                    r.enabled && r.TryGetComponent<MeshCollider>(out var c) && c.enabled && c.sharedMesh).ToArray();
                if (coarse.Length == 0) throw new InvalidOperationException("No distant rock with active collision at this review mark.");
                Debug.Log($"[Shelf review] Full ? distant ? full skin, stable harpoon anchor, seabed ray, {coarse.Length} coarse rock chunks with collision.");
            }
            finally { Destroy(fish.gameObject); }
        }

        IEnumerator CaptureMark(Mark mark)
        {
            result.phase=mark.name;Write();
            if(UiRoot.Instance.Page!=UiPage.None)UiRoot.Instance.ShowPage(UiPage.None);
            if(world.CurrentDepth!=mark.depth)
            {
                world.StageArtDepth(mark.depth);
                yield return new WaitForSecondsRealtime(.9f);
            }
            var hull=NereidVessel.Active.transform;
            Vector3 feet=mark.shipLocal?hull.TransformPoint(mark.feet):mark.feet;
            Vector3 look=mark.shipLocal?hull.TransformPoint(mark.look):mark.look;
            if (mark.bottomClearance > 0f)
            {
                var bed = ProceduralReef.Active.Bed;
                var top = new Vector3(feet.x, bed.bounds.max.y + 2f, feet.z);
                if (!bed.Raycast(new Ray(top, Vector3.down), out var floor, bed.bounds.size.y + 4f))
                    throw new InvalidOperationException("No seabed under " + mark.name);
                feet.y = floor.point.y + mark.bottomClearance;
            }
            if (mark.workload == "school")
            {
                var schools = FindAnyObjectByType<NereidDecorativeShoals>();
                if (!schools || !schools.TrySchoolPortrait(out feet, out look, out var members))
                    throw new InvalidOperationException("No visible coastal shoal for the review");
                Debug.Log($"[Shelf review] {members} fish, feet={feet:F3}, target={look:F3}");
            }
            var inventory=owner.GetComponent<HarpoonTool>();
            int slot = mark.prop == "gloves" ? 1 : 0;
            if (inventory.ActiveSlot != slot) inventory.DefenseFixtureSelect(slot);
            ShipConsole station=null;
            FishActor featured=null;
            if(!string.IsNullOrEmpty(mark.station))
            {
                station=ShipConsole.Stations.Single(s=>s.IsMonitor && s.kind.ToString()==mark.station);
                look=station.screenAnchor.position;
                feet=look-station.screenAnchor.forward*1.7f-Vector3.up*.6f;
            }
            if (mark.crewOffsets != null && mark.crewOffsets.Length > 0)
            {
                yield return Await("Dive partners joined", () => DiverMotor.ServerDivers.Count(
                    d => d && !d.IsOwner && !d.IsDead) >= mark.crewOffsets.Length, 45);
                var crew = DiverMotor.ServerDivers.Where(d => d && !d.IsOwner && !d.IsDead)
                    .OrderBy(d => d.Owner.ClientId).ToArray();
                var heading = Quaternion.LookRotation(look - (feet + Vector3.up * .6f));
                for (int i = 0; i < mark.crewOffsets.Length; i++)
                    crew[i].Teleport(feet + heading * mark.crewOffsets[i]);
            }
            else if(mark.prop=="crew")
            {
                peer=DiverMotor.ServerDivers.FirstOrDefault(d=>d && !d.IsOwner);
                if (!peer) throw new InvalidOperationException("Crew portrait requires an independent client.");
                peer.Teleport(look);
                look+=Vector3.up*.45f;
            }
            else if(mark.prop=="kelp-peer")
            {
                // Keep the passer out of the comparison camera until the kelp photograph.
                peer=DiverMotor.ServerDivers.FirstOrDefault(d=>d && !d.IsOwner);
                if(peer)peer.Teleport(look+Vector3.left*.6f);
            }
            else
            {
                foreach (var diver in DiverMotor.ServerDivers)
                    if (diver && !diver.IsOwner) diver.Teleport(hull.TransformPoint(new Vector3(2,.52f,-9)));
            }
            owner.Teleport(feet);
            if(mark.prop=="ball")world.StageBallTrial(feet+Vector3.forward*.85f);
            if(mark.prop=="large")
            {
                featured = FishActor.ServerSchool.Where(f => f && f.depthTier == mark.depth && f.SpeciesId == "Sailray")
                    .OrderBy(f => (f.transform.position - look).sqrMagnitude).FirstOrDefault();
                if (!featured) throw new InvalidOperationException("The generated coast has no Sailray for this portrait.");
            }
            yield return null;
            owner.LookAtConsole(look);
            yield return new WaitForSecondsRealtime(.65f);
            if(station!=null)
            {
                if(!station.InRange(owner) || ShipConsole.ResolveSight(owner,eye)!=station)
                    throw new InvalidOperationException("Viewmark must face physical monitor "+mark.station+" at "+owner.transform.position);
                if(!UiRoot.Instance.QaPointAtMonitor())
                    throw new InvalidOperationException("Reticle did not activate "+mark.station);
                yield return new WaitForSecondsRealtime(.25f);
                if(Mathf.Abs(eye.fieldOfView-UiRoot.Instance.Settings.fov)>.4f)
                    throw new InvalidOperationException("FOV changed while looking at "+mark.station);
            }
            if (mark.prop == "progression-v6")
                yield return CaptureProgressionV6(owner, world, eye, station);
            if(mark.prop=="ball")
            {
                world.RequestGosha(GoshaAction.PickUp);
                yield return Await("Own the physical ball",()=>world.HasGoshaBall(owner),5);
                yield return new WaitForSecondsRealtime(.25f);
            }
            if(featured!=null)
            {
                featured.SetArtMark(look,Quaternion.Euler(0,6,0));
                Physics.SyncTransforms();
                var surface=featured.ImpactSurface(false).GetComponent<MeshCollider>();
                Vector3 center=surface.bounds.center;
                RaycastHit hit=default;
                bool found=false;
                for(int y=-2;y<=2 && !found;y++)
                for(int z=-2;z<=2 && !found;z++)
                {
                    Vector3 target=center+Vector3.up*surface.bounds.extents.y*y*.4f+
                        Vector3.forward*surface.bounds.extents.z*z*.4f;
                    found=Physics.Raycast(eye.transform.position,target-eye.transform.position,out hit,24,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                        hit.collider.GetComponentInParent<FishActor>()==featured;
                }
                if(!found)throw new InvalidOperationException("No first-hit ray to the featured fish at "+center);
                owner.LookAtConsole(hit.point);
                yield return new WaitForSecondsRealtime(.25f);
                if(!inventory.QaFireOwned(backgroundCapture: true))throw new InvalidOperationException("The owned harpoon could not fire at the featured fish.");
                yield return Await("Physical hunt connects to the ray",()=>inventory.HookedFish==featured,3);
                yield return new WaitForSecondsRealtime(.18f);
            }
            if (mark.prop == "crew")
            {
                var arms = eye.GetComponentInChildren<DiverAvatarRig>();
                var suit = peer.GetComponentInChildren<DiverAvatarRig>();
                float firstPerson = arms ? arms.SampledFingerAngle() : 0;
                float thirdPerson = suit ? suit.SampledFingerAngle() : 0;
                if (firstPerson < 2f || thirdPerson < 2f)
                    throw new InvalidOperationException($"Equipped fingers stayed at bind pose: hands {firstPerson:F1}, crew {thirdPerson:F1} degrees.");
                Debug.Log($"[NEREID DIVER] Live harpoon grip, right finger rotation from bind pose: hands {firstPerson:F1}, crew {thirdPerson:F1} degrees.");
            }
            if (mark.prop == "gloves" || mark.prop == "glove-grip")
            {
                yield return Await("Owned hand pose", () =>
                {
                    if (inventory.ActiveSlot == slot) return true;
                    inventory.DefenseFixtureSelect(slot);
                    return false;
                }, 5);
                yield return new WaitForSecondsRealtime(.55f);
                var rig = eye.GetComponentInChildren<DiverAvatarRig>();
                if (!rig || !rig.rightSleeve) throw new InvalidOperationException("Missing owned gloves");
                var cloth = rig.rightSleeve.sharedMaterial;
                var shade = cloth.GetFloat("_ContactShade");
                var bounce = cloth.GetFloat("_NearBounce");
                if (shade <= 0) throw new InvalidOperationException("Glove contact shading is off");
                try
                {
                    cloth.SetFloat("_ContactShade", 0);
                    cloth.SetFloat("_NearBounce", .57f);
                    UiQaProbe.CaptureArtView(Path.Combine(folder, mark.name + "-Flat.png"));
                }
                finally
                {
                    cloth.SetFloat("_ContactShade", shade);
                    cloth.SetFloat("_NearBounce", bounce);
                }
            }
            if (mark.workload == "flooded")
            {
                world.StageReviewFlood();
                yield return Await("Flooded airlock at sea pressure", () => world.Airlock.Phase == AirlockPhase.OuterOpen && world.Airlock.Water >= .99f, 15);
            }
            if (mark.workload == "defense")
            {
                if (!world.threats.DefenseFixtureBegin(.7f, 6000)) throw new InvalidOperationException("Defense refused");
                world.threats.DefenseFixtureForceAssault();
                yield return Await("Live assault group", () => world.threats.DefenseActorCount >= 2, 35);
            }
            if (mark.mantleSequence) yield return RecordMantle(mark);
            if (mark.prop == "gosha")
            {
                if (!world.Team.goshaTamed)
                    throw new InvalidOperationException("The Gosha portrait requires a save with the pet on board.");
                var view = FindAnyObjectByType<GoshaView>();
                yield return Await("Pet visible on deck", () => view && view.PetVisible, 8);
                var pet = view.GetComponentInChildren<GoshaModel>();
                var face = (pet.feelers[0].position + pet.feelers[1].position) * .5f;
                var forward = Vector3.ProjectOnPlane(pet.creature.forward, Vector3.up).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, forward);
                var cameraTarget = face + forward * 1.15f + side * .56f + Vector3.up * .5f;
                owner.Teleport(cameraTarget - (eye.transform.position - owner.transform.position));
                yield return null;
                face = (pet.feelers[0].position + pet.feelers[1].position) * .5f;
                owner.LookAtConsole(face);
                yield return new WaitForEndOfFrame();
            }
            if (mark.crewOffsets != null && mark.crewOffsets.Length > 0)
            {
                int count = Mathf.RoundToInt(Shader.GetGlobalFloat("_NereidPeerLampCount"));
                if (count < mark.crewOffsets.Length)
                    throw new InvalidOperationException($"Only {count} companion lamps registered for {mark.name}.");
                if (mark.name == "ledge-bow" && Environment.GetCommandLineArgs().Contains("-raid-inspect-crew-beams"))
                {
                    try
                    {
                        Shader.SetGlobalFloat("_NereidPeerLampCount", 0);
                        UiQaProbe.CaptureArtView(Path.Combine(folder, mark.name + "-no-companion-scatter.png"));
                    }
                    finally { Shader.SetGlobalFloat("_NereidPeerLampCount", count); }
                }
            }
            CaptureImage(mark);
            var sample=new Sample{name=mark.name,depth=mark.depth,eye=eye.transform.position,direction=eye.transform.forward,inside=owner.IsInside};
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-nereid-game-timing") >= 0)
                yield return MeasureGame(mark, sample);
            if (mark.benchmark && Array.IndexOf(Environment.GetCommandLineArgs(), "-nereid-render-stats") >= 0)
                yield return CountRenderedFrame(sample);
            if(mark.benchmark && Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-art-timing")>=0)
                yield return Measure(sample);
            using(var process=System.Diagnostics.Process.GetCurrentProcess()) sample.workingSetBytes=process.WorkingSet64;
            result.views.Add(sample);Write();
        }

        IEnumerator MeasureGame(Mark mark, Sample sample)
        {
            // Time ordinary presented game frames. No extra camera submissions or readback in this loop.
            const int batchSize = 8;
            long first = 84013000;
            var mill = mark.workload == "mill" ? FindAnyObjectByType<Factory.FactoryVisuals>() : null;
            var shoal = mill ? FindAnyObjectByType<WetCargoShoal>() : null;
            if (mark.workload == "mill" && (!mill || !shoal || mill.processingLanes.Length != 4))
                throw new InvalidOperationException("Missing four processing lanes");
            var frames = new List<double>();
            var cpu = new List<double>();
            var gpu = new List<double>();
            var timings = new FrameTiming[1];
            ulong lastStamp = 0;
            var endFrame = new WaitForEndOfFrame();
            int minimum = int.MaxValue;
            bool lastQualified = false;
            double started = Time.realtimeSinceStartupAsDouble, previous = started;
            while (frames.Count < 180 && Time.realtimeSinceStartupAsDouble - started < 65)
            {
                if (mill && !world.FishRoute.active)
                {
                    first += batchSize;
                    world.StageCatchWorks(first, batchSize);
                    yield return null;
                    if (!world.StartCatchWorks(first, batchSize)) throw new InvalidOperationException("Mill dispatch refused");
                    lastQualified = false;
                }
                FrameTimingManager.CaptureFrameTimings();
                yield return endFrame;
                double now = Time.realtimeSinceStartupAsDouble;
                int occupancy = 0;
                bool qualified = now-started > 1.5;
                if (mill)
                {
                    int mask = 0;
                    for (int i=0; i<batchSize; i++)
                    {
                        var body = shoal.ModelFor(first+i);
                        if (!body) continue;
                        int lane = CatchWorksReview.Locate(mill, body.position, out _);
                        if (lane >= 0) mask |= 1 << lane;
                    }
                    qualified &= mask == 15;
                    occupancy = 4;
                }
                else if (mark.workload == "flooded")
                    qualified &= world.Airlock.Phase == AirlockPhase.OuterOpen && world.Airlock.Water >= .99f;
                else if (mark.workload == "defense")
                {
                    occupancy = world.threats.DefenseActorCount;
                    qualified &= world.threats.Defense.phase == DefensePhase.Assault && occupancy >= 2;
                }
                if (lastQualified && qualified)
                {
                    frames.Add((now-previous)*1000);
                    if (FrameTimingManager.GetLatestTimings(1, timings) > 0 &&
                        timings[0].frameStartTimestamp > lastStamp)
                    {
                        lastStamp = timings[0].frameStartTimestamp;
                        if (timings[0].cpuFrameTime > 0) cpu.Add(timings[0].cpuFrameTime);
                        if (timings[0].gpuFrameTime > 0) gpu.Add(timings[0].gpuFrameTime);
                    }
                    minimum = Mathf.Min(minimum, occupancy);
                }
                previous = now;
                lastQualified = qualified;
            }
            if (frames.Count < 30) throw new InvalidOperationException("Too few representative frames at "+mark.name+": "+frames.Count);
            if (cpu.Count > 0) (sample.cpuMedianMs, sample.cpuP95Ms) = Distribution(cpu);
            if (gpu.Count > 0) (sample.gpuMedianMs, sample.gpuP95Ms) = Distribution(gpu);
            sample.presentedCpuSamples = cpu.Count;
            sample.presentedGpuSamples = gpu.Count;
            sample.gameSamples = frames.Count;
            sample.minimumOccupancy = minimum;
            (sample.gameMedianMs, sample.gameP95Ms) = Distribution(frames);
        }

        IEnumerator RecordMantle(Mark mark)
        {
            var skin = FindAnyObjectByType<NereidCreatureMotion>();
            if (!skin) throw new InvalidOperationException("Missing animated bow creature");
            var recorder = FishingRecorder.Begin(Path.Combine(folder, mark.name + "-motion"), 20, 24, true);
            void Photograph(string name) =>
                UiQaProbe.CaptureArtView(Path.Combine(folder, mark.name + "-" + name + ".png"));
            try
            {
                skin.PreviewMantleForArtReview("idle");
                yield return new WaitForSecondsRealtime(2);
                Photograph("Rest");
                skin.PreviewMantleForArtReview("feed");
                yield return new WaitForSecondsRealtime(.45f);
                Photograph("Swallow");
                yield return new WaitForSecondsRealtime(1.8f);
                skin.PreviewMantleForArtReview("charge");
                yield return new WaitForSecondsRealtime(.9f);
                Photograph("Irritation");
                skin.PreviewMantleForArtReview("anger");
                yield return new WaitForSecondsRealtime(.55f);
                Photograph("Discharge");
                yield return new WaitForSecondsRealtime(2);
            }
            finally { FishingRecorder.Stop(); }
            yield return Await("Flush bow recording", () => recorder.Drained, 10);
        }

        void CaptureImage(Mark mark)
        {
            if (mark.prop == "deck-plan" || mark.prop == "bridge-plan")
            {
                CaptureDeckSection(mark);
                return;
            }
            if(mark.prop=="shoal")PrepareShoalStill?.Invoke(eye);
            UiQaProbe.CaptureArtView(Path.Combine(folder,mark.name+".png"));
        }

        // A horizontal camera clipping plane reveals the actual furnished decks.
        // This is a review view only, with every physical object and light left active.
        void CaptureDeckSection(Mark mark)
        {
            var ship = NereidVessel.Active.transform;
            bool bridge = mark.prop == "bridge-plan";
            float sectionY = bridge ? 6.60f : 2.36f;
            float z = bridge ? -27.2f : -10.8f;
            var pose = eye.transform;
            var originalPosition = pose.position;
            var originalRotation = pose.rotation;
            float originalNear = eye.nearClipPlane;
            float originalSize = eye.orthographicSize;
            bool originalProjection = eye.orthographic;
            try
            {
                Vector3 center = ship.TransformPoint(new Vector3(0, sectionY, z));
                pose.SetPositionAndRotation(center + ship.up * 2f, Quaternion.LookRotation(-ship.up, ship.right));
                eye.nearClipPlane = 2f;
                eye.orthographic = true;
                eye.orthographicSize = ship.TransformVector(Vector3.right * (bridge ? 5.25f : 12.50f)).magnitude;
                UiQaProbe.CapturePeerCamera(Path.Combine(folder, mark.name + ".png"), 0, false);
            }
            finally
            {
                eye.nearClipPlane = originalNear;
                eye.orthographicSize = originalSize;
                eye.orthographic = originalProjection;
                pose.SetPositionAndRotation(originalPosition, originalRotation);
            }
        }

        // Unity 6.5 reports the total in separate submission categories.
        static readonly string[] DrawCounters = {
            "Standard Draw Calls Count", "Standard Indirect Draw Calls Count",
            "Standard Instanced Draw Calls Count", "SRP Batcher Draw Calls Count",
            "BRG Draw Calls Count", "BRG Indirect Draw Calls Count",
            "Null Geometry Draw Calls Count", "Null Geometry Indirect Draw Calls Count"
        };

        static IEnumerator CountRenderedFrame(Sample sample)
        {
            bool wasEnabled = Profiler.GetAreaEnabled(ProfilerArea.Rendering);
            Profiler.SetAreaEnabled(ProfilerArea.Rendering, true);
            var recorders = new ProfilerRecorder[DrawCounters.Length];
            try
            {
                for (int i = 0; i < recorders.Length; i++)
                    recorders[i] = ProfilerRecorder.StartNew(ProfilerCategory.Render, DrawCounters[i]);
                using var passes = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
                using var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
                // The still capture also renders the camera. Let several ordinary frames replace its counters.
                for (int i = 0; i < 5; i++) yield return null;
                foreach (var recorder in recorders)
                    if (recorder.Valid) sample.drawCalls += (int)recorder.LastValue;
                sample.setPassCalls = (int)passes.LastValue;
                sample.renderedTriangles = (int)triangles.LastValue;
                if (sample.drawCalls <= 0 || sample.setPassCalls <= 0 || sample.renderedTriangles <= 0)
                    throw new InvalidOperationException("The graphics backend did not supply the requested frame counters.");
            }
            finally
            {
                foreach (var recorder in recorders) recorder.Dispose();
                Profiler.SetAreaEnabled(ProfilerArea.Rendering, wasEnabled);
            }
        }

        IEnumerator Measure(Sample sample)
        {
            if(ArtTimingReady()==0)throw new InvalidOperationException("The QA D3D11 timestamp plugin has no active device.");
            var callback=GetArtTimingEvent();
            var cpu=new List<double>();
            var gpu=new List<double>();
            var completed=new List<double>();
            ulong last=ReadArtTiming(out _);
            var target=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var pixel=new Texture2D(1,1,TextureFormat.RGB24,false);
            var oldTarget=eye.targetTexture;
            var request=new RenderPipeline.StandardRequest{destination=target};
            try
            {
                eye.targetTexture=target;
                double begin=Time.realtimeSinceStartupAsDouble,end=begin+7;
                while(Time.realtimeSinceStartupAsDouble<end)
                {
                    yield return new WaitForEndOfFrame();
                    long start=Stopwatch.GetTimestamp();
                    GL.IssuePluginEvent(callback,BeginGpuCamera);
                    RenderPipeline.SubmitRenderRequest(eye,request);
                    GL.IssuePluginEvent(callback,EndGpuCamera);
                    double cpuTime=ElapsedMilliseconds(start);
                    var previous=RenderTexture.active;
                    try
                    {
                        RenderTexture.active=target;
                        pixel.ReadPixels(new Rect(target.width/2,target.height/2,1,1),0,0,false);
                    }
                    finally { RenderTexture.active=previous; }
                    ulong index=ReadArtTiming(out var nanos);
                    if(Time.realtimeSinceStartupAsDouble>=begin+2 && index>last && nanos>0)
                    {
                        cpu.Add(cpuTime);
                        gpu.Add(nanos/1e6);
                        completed.Add(ElapsedMilliseconds(start));
                    }
                    last=index;
                }
            }
            finally
            {
                eye.targetTexture=oldTarget;
                Destroy(pixel);
                RenderTexture.ReleaseTemporary(target);
            }
            if(cpu.Count<50 || gpu.Count<50)throw new InvalidOperationException(
                $"D3D11 camera timestamps captured {cpu.Count} usable samples, device total {last}.");
            if(Vector3.Distance(sample.eye,eye.transform.position)>.1f || Vector3.Angle(sample.direction,eye.transform.forward)>1)
                throw new InvalidOperationException("The measuring camera moved at "+sample.name);
            sample.samples=cpu.Count;
            (sample.frameMedianMs,sample.frameP95Ms)=Distribution(completed);
            (sample.cpuMedianMs,sample.cpuP95Ms)=Distribution(cpu);
            (sample.gpuMedianMs,sample.gpuP95Ms)=Distribution(gpu);
        }

        static double ElapsedMilliseconds(long start)=>(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;

        static (double,double) Distribution(List<double> values)
        {
            values.Sort();
            return (values[values.Count/2],values[(values.Count-1)*95/100]);
        }
    }
}

namespace Raid
{
    public sealed partial class RaidWorld
    {
        internal void StageReviewFlood()
        {
            var state = airlock.Value;
            if (state.Request(true)) airlock.Value = state;
        }

        internal void StageArtDepth(int tier)
        {
            pendingDepth=tier;
            CompleteTravel();
        }

        internal void StageArtStock()
        {
            team.biomass=24;team.chitin=7;team.scrap=13;team.electronics=3;
            team.hungerRemaining=160;
            #if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-raid-v6-audit") < 0 && !team.CanVisitDepth(2))
                foreach (var node in SkillTreeDefinition.All.Where(node => node.Line is SkillLine.Hull or SkillLine.Medical or SkillLine.ShipOxygen))
                    if (!team.teamSkills.Contains(node.Id)) team.teamSkills.Add(node.Id);
#endif
            team.tank.Clear();
            team.tank.Add(new CatchItem(1101,4,0,2,1,1,species:"Needlefish"));
            team.tank.Add(new CatchItem(1102,6,1,3,2,1,species:"Sailray"));
            team.tank.Add(new CatchItem(1103,5,1,4,1,1,1,0,species:"Bristlefish"));
            foreach(var item in team.tank)
                if(!team.deliveredIds.Contains(item.id))team.deliveredIds.Add(item.id);
            team.Validate();
            Publish();
        }
    }

    public sealed partial class FishActor
    {
        float artPoseUntil;

        internal void SetArtMark(Vector3 center,Quaternion rotation)
        {
            // The sea staggers schools. Bring in the real actor before lining up the controlled shot.
            if(!InHabitat)SetDepthActive(true);
            artPoseUntil=Time.unscaledTime+.70f;
            _origin=center;
            transform.SetPositionAndRotation(center,rotation);
            var pose=_snapshot.Value;
            pose.Position=center;
            pose.Rotation=rotation;
            _snapshot.Value=pose;
        }
    }
}
#endif
