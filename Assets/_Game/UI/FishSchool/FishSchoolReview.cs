#if UNITY_EDITOR || DEVELOPMENT_BUILD || RAID_IGUI_REVIEW
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.Profiling;

namespace Raid.UI
{
    // Opt-in Windows Player review. Samples commit to disk only after each measuring interval.
    internal sealed class FishSchoolReview : MonoBehaviour
    {
        static readonly WaitForEndOfFrame EndFrame = new();
        string folder, scenario;
        UiRoot root;
        FishSchoolGraphic graphic;
        FishSchoolTransition ScreenView => root.LoadingForReview;
        readonly FrameTiming[] timing = new FrameTiming[1];

        static string Arg(string key)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, key);
            return i >= 0 && i + 1 < args.Length ? args[i+1] : null;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Arg("-igui-review") != null) new GameObject("IGUI-01 acceptance").AddComponent<FishSchoolReview>();
        }
        void Note(string line) => File.AppendAllText(Path.Combine(folder, "observations.txt"), line + "\n");
        void Shot(string name)
        {
            Texture2D texture = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), texture.EncodeToPNG());
            Destroy(texture);
        }
        IEnumerator Start()
        {
            folder = Arg("-igui-review"); scenario = Arg("-igui-case") ?? "idle";
            Directory.CreateDirectory(folder);
            yield return new WaitForSecondsRealtime(1.5f);
            if (int.TryParse(Arg("-screen-width"), out int width) && int.TryParse(Arg("-screen-height"), out int height))
            {
                Screen.SetResolution(width, height, FullScreenMode.Windowed);
                yield return new WaitForSecondsRealtime(.8f);
            }
            root = UiRoot.Instance;
            graphic = root.GetComponentInChildren<FishSchoolGraphic>(true);
            Note($"{Application.unityVersion} {SystemInfo.processorType} {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType} {Screen.width}x{Screen.height} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} vsync={QualitySettings.vSyncCount}");
            if (scenario == "idle" || scenario == "profile" || scenario == "stills")
            {
                ScreenView.Show();
                yield return EndFrame;
                if (scenario == "stills")
                {
                    yield return new WaitForSecondsRealtime(.5f);
                    yield return EndFrame;
                    Shot("school-" + Screen.width + "x" + Screen.height);
                }
                else if (scenario == "profile")
                {
                    var canvas = graphic.GetComponentInParent<Canvas>();
                    var mesh = graphic.canvasRenderer.GetMesh();
                    long bytes = Profiler.GetRuntimeMemorySizeLong(graphic.material) + Profiler.GetRuntimeMemorySizeLong(graphic.mainTexture)
                        + Profiler.GetRuntimeMemorySizeLong(graphic.material.GetTexture("_Water")) + Profiler.GetRuntimeMemorySizeLong(mesh);
                    Note($"material + textures + mesh native bytes={bytes} mesh vertices={mesh.vertexCount} canvases={canvas.name}");
                    for (int i=0; i<4; i++)
                    {
                        graphic.enabled = i%2==1;
                        yield return new WaitForSecondsRealtime(1);
                        yield return Sample((graphic.enabled ? "screen" : "baseline")+i, 6);
                    }
                }
                else
                {
                    Time.timeScale = 0;
                    Note("timescale=0; input module enabled=" + FindAnyObjectByType<InputSystemUIInputModule>(FindObjectsInactive.Include)?.enabled + " blocked=" + UiInputGate.Blocked);
                    File.WriteAllText(Path.Combine(folder, "record.ready"), "");
                    for (int i = 0; i < 6; i++)
                    {
                        yield return EndFrame;
                        Shot("phase-" + i);
                        yield return new WaitForSecondsRealtime(10);
                    }
                    Time.timeScale = 1;
                }
                ScreenView.Hide();
                Note("hidden=" + !graphic.isActiveAndEnabled + " gateReleased=" + !UiInputGate.WorldLoading);
            }
            else if (scenario == "lobby-boundary")
            {
                var session = FindAnyObjectByType<RaidSession>();
                bool selected = session.SelectTransport(true);
                yield return EndFrame;
                Note($"transport selected={selected} busy={session.Busy} offline={session.manager.IsOffline} visible={ScreenView.Visible} gate={UiInputGate.WorldLoading}");
                session.Disconnect();
            }
            else if (scenario == "depth" || scenario == "restart") yield return TransitionCase();
            else yield return NetworkCase();
            File.WriteAllText(Path.Combine(folder, "finished"), "");
            Application.Quit();
        }

        IEnumerator TransitionCase()
        {
            var session = root.Context.Session;
            if (scenario == "restart")
            {
                bool stale = false;
                ScreenView.Begin("cancel-before-presentation", () => stale = true);
                session.Disconnect();
                root.menu.solo.onClick.Invoke();
                yield return WaitForGameplay();
                Note($"restart staleCallback={stale} worldReady={root.Context.Connected && !ScreenView.Visible}");
            }
            else
            {
                root.menu.solo.onClick.Invoke();
                yield return WaitForGameplay();
                var world = root.Context.World;
                var diver = root.Context.Player;
                var chart = ShipConsole.Stations.Find(station => station && station.kind == ShipConsoleKind.Depths);
                if (!world || !diver || !chart || !world.Team.CanVisitDepth(2))
                    throw new InvalidOperationException("The private test campaign requires an unlocked depth chart.");
                foreach (int depth in new[]{2,1})
                {
                    var action = depth == 2 ? WorldAction.DiveTwo : WorldAction.DiveOne;
                    foreach (var axis in new[]{Vector3.forward,Vector3.back,Vector3.right,Vector3.left})
                    {
                        diver.Teleport(chart.transform.position + axis * 1.45f + Vector3.up * .5f);
                        Physics.SyncTransforms();
                        yield return null;
                        if (diver.IsInside && ShipConsole.CanUse(diver,action)) break;
                    }
                    world.Command(action,0);
                    double until = Time.realtimeSinceStartupAsDouble + 20;
                    while (!ScreenView.Visible && Time.realtimeSinceStartupAsDouble < until) yield return null;
                    bool presented = ScreenView.Visible;
                    yield return WaitForGameplay();
                    Note($"depth={depth} presented={presented} published={world.PublishedDepth} current={world.CurrentDepth} blocked={UiInputGate.WorldLoading}");
                }
            }
            session.Disconnect();
        }

        IEnumerator WaitForGameplay()
        {
            double until = Time.realtimeSinceStartupAsDouble + 100;
            do { yield return null; } while ((ScreenView.Visible || !root.Context.Connected) && Time.realtimeSinceStartupAsDouble < until);
            if (ScreenView.Visible || !root.Context.Connected) throw new TimeoutException("Gameplay readiness");
        }

        IEnumerator NetworkCase()
        {
            var session = FindAnyObjectByType<RaidSession>();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-igui-no-picture") >= 0) graphic.enabled = false;
            File.WriteAllText(Path.Combine(folder, "record.ready"), "");
            // Pre-roll belongs to the recorder. No wait is inserted after a production start action.
            yield return new WaitForSecondsRealtime(2);
            int runs = scenario == "solo" ? 2 : 1;
            for (int run = 0; run < runs; run++)
            {
                if (scenario == "solo" || scenario == "host") root.menu.solo.onClick.Invoke();
                else session.JoinLocal();
                bool saw = false, blocked = false;
                int frames = 0;
                float start = Time.realtimeSinceStartup;
                double clockTotal = 0;
                long maxAlloc = 0;
                using var clock = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "IGUI.FishSchool.Clock");
                using var draws = new DrawCounters();
                var samples = new Frame[4096];
                while (Time.realtimeSinceStartup - start < 35)
                {
                    yield return EndFrame;
                    if (ScreenView.Visible)
                    {
                        if (!saw) Note("first presented loading frame at " + (Time.realtimeSinceStartup-start).ToString("F3",CultureInfo.InvariantCulture));
                        saw=true; frames++; blocked |= UiInputGate.Blocked;
                        maxAlloc=Math.Max(maxAlloc,graphic.LastClockAlloc);
                        if(clock.Valid) clockTotal+=clock.LastValue;
                        if(frames <= samples.Length)
                        {
                            FrameTimingManager.CaptureFrameTimings();
                            bool timed = FrameTimingManager.GetLatestTimings(1,timing)>0;
                            samples[frames-1]=new Frame { clock=clock.Valid?clock.LastValue:-1, batches=draws.Count,
                                alloc=graphic.LastClockAlloc, gpu=timed?timing[0].gpuFrameTime:-1, dt=Time.unscaledDeltaTime*1000, gameGc=-1, main=-1 };
                        }
                        if(scenario=="cancel" && frames==2 && Keyboard.current != null)
                            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.Escape));
                    }
                    if (!ScreenView.Visible && (saw || !session.Busy && Time.realtimeSinceStartup-start>2)) break;
                }
                Note($"case={scenario} run={run+1} presented={frames} blocked={blocked} visible={ScreenView.Visible} connected={root.Context.Connected} world={root.Context.Connected && root.Context.World && root.Context.World.IsClientInitialized} page={root.Page} gateReleased={!UiInputGate.WorldLoading} duration={Time.realtimeSinceStartup-start:F3} maxClockGC={maxAlloc} sumClockNs={clockTotal} objects={root.GetComponentsInChildren<FishSchoolGraphic>(true).Length}");
                WriteSamples("transition-"+(run+1),samples,Math.Min(frames,samples.Length));
                if(scenario=="cancel" && Keyboard.current != null)
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                if(scenario=="host") yield return new WaitForSecondsRealtime(22);
                if(scenario=="peer") yield return new WaitForSecondsRealtime(24);
                if(scenario=="solo" && root.Context.Connected) yield return new WaitForSecondsRealtime(3);
                yield return EndFrame;
                if(run==0) Shot("outcome");
                session.Disconnect();
                yield return new WaitForSecondsRealtime(1.5f);
                Note($"after exit page={root.Page} visible={ScreenView.Visible} module={FindAnyObjectByType<InputSystemUIInputModule>()?.enabled} status={session.Status}");
            }
        }

        IEnumerator Sample(string name,float seconds)
        {
            using var clock = ProfilerRecorder.StartNew(ProfilerCategory.Scripts,"IGUI.FishSchool.Clock");
            using var draws = new DrawCounters();
            using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame");
            using var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal,"Main Thread");
            int count=0;
            var rows=new Frame[4096];
            float until=Time.realtimeSinceStartup+seconds;
            while(Time.realtimeSinceStartup<until && count<rows.Length)
            {
                yield return EndFrame;
                FrameTimingManager.CaptureFrameTimings();
                bool available=FrameTimingManager.GetLatestTimings(1,timing)>0;
                rows[count++]=new Frame { clock=clock.Valid?clock.LastValue:-1, batches=draws.Count,
                    gameGc=gc.Valid?gc.LastValue:-1, alloc=graphic.enabled?graphic.LastClockAlloc:0, main=main.Valid?main.LastValue:-1,
                    gpu=available?timing[0].gpuFrameTime:-1, dt=Time.unscaledDeltaTime*1000 };
            }
            WriteSamples(name,rows,count);
        }

        void WriteSamples(string name,Frame[] rows,int count)
        {
            var csv=new StringBuilder("clock_ns,draw_calls,frame_gc_bytes,clock_gc_bytes,main_ns,gpu_ms,dt_ms\n");
            for(int i=0;i<count;i++)
            {
                var f=rows[i];
                csv.AppendFormat(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4},{5:F5},{6:F5}\n", f.clock,f.batches,f.gameGc,f.alloc,f.main,f.gpu,f.dt);
            }
            File.WriteAllText(Path.Combine(folder,name+".csv"),csv.ToString());
        }
        struct Frame { public long clock,batches,gameGc,alloc,main; public double gpu,dt; }

        sealed class DrawCounters : IDisposable
        {
            static readonly string[] Names = { "Standard Draw Calls Count", "Standard Indirect Draw Calls Count",
                "Standard Instanced Draw Calls Count", "SRP Batcher Draw Calls Count", "BRG Draw Calls Count",
                "BRG Indirect Draw Calls Count", "Null Geometry Draw Calls Count", "Null Geometry Indirect Draw Calls Count" };
            readonly ProfilerRecorder[] counters = new ProfilerRecorder[Names.Length];
            readonly bool wasEnabled;
            public DrawCounters()
            {
                if (!Debug.isDebugBuild) return;
                wasEnabled = Profiler.GetAreaEnabled(ProfilerArea.Rendering);
                Profiler.SetAreaEnabled(ProfilerArea.Rendering,true);
                for(int i=0;i<Names.Length;i++) counters[i]=ProfilerRecorder.StartNew(ProfilerCategory.Render,Names[i]);
            }
            public long Count
            {
                get
                {
                    long total=0; bool valid=false;
                    foreach(var counter in counters)
                        if(counter.Valid){total+=counter.LastValue;valid=true;}
                    return valid?total:-1;
                }
            }
            public void Dispose()
            {
                for(int i=0;i<counters.Length;i++) if(counters[i].Valid)counters[i].Dispose();
                if(Debug.isDebugBuild) Profiler.SetAreaEnabled(ProfilerArea.Rendering,wasEnabled);
            }
        }
    }
}
#endif
