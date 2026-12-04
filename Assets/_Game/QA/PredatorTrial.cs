#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Raid.UI;

namespace Raid
{
    // Attach in an opt-in Development Player only. All peers sample their own
    // rendered view and received gameplay state, including the non-target crew.
    [DefaultExecutionOrder(1100)]
    internal sealed class PredatorTrial : MonoBehaviour
    {
        internal static PredatorTrial Instance { get; private set; }
        internal string Folder { get; private set; }
        DiverMotor player;
        ThreatDirector director;
        Camera eye;
        HarpoonTool tool;
        HarpoonShotFx fx;
        HudWarnings hud;
        Mouse mouse;
        ProfilerRecorder gc;
        List<Sample> samples = new(10000);
        readonly List<string> events = new();
        string stage, frames;
        int target, actor, captureRate, frame;
        float nextShot, gripAt = -1, releasedAt = -1;
        bool held, freshDown, freshUp, wasGripped, moving;
        Vector3 site, heading;

        struct Sample
        {
            public double clock, real;
            public float delta, hp;
            public long alloc;
            public int image, id, victim, hunted, grip, shots, fxShots, slot, contact;
            public AttackerPose pose;
            public Vector3 camera, forward, threat, feet;
            public bool focused, locked, blocked, pin, input, weapon, edge;
            public string hud, stage;
        }

        static string Arg(string[] args, string name, string fallback = null)
        {
            int at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : fallback;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            if (Arg(args, "-raid-predator-trial") == null || Instance) return;
            Instance = new GameObject("Predator experience QA").AddComponent<PredatorTrial>();
            DontDestroyOnLoad(Instance.gameObject);
            Instance.Run(args);
        }

        internal static async Awaitable Wait(Func<bool> ready, string condition, float timeout)
        {
            float until = Time.realtimeSinceStartup + timeout;
            while (!ready())
            {
                if (Time.realtimeSinceStartup > until) throw new TimeoutException(condition);
                await Awaitable.NextFrameAsync();
            }
        }

        async void Run(string[] args)
        {
            bool host = Array.IndexOf(args, "-raid-host") >= 0;
            string role = host ? "host" : "guest-" + Arg(args, "-raid-profile", "unknown");
            int code = 0;
            try
            {
                Folder = Path.GetFullPath(Arg(args, "-raid-predator-trial"));
                Directory.CreateDirectory(Folder);
                if (host && !string.Equals(Path.GetFullPath(Arg(args, "-raid-save", ".")), Path.Combine(Folder, "campaign.json"), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Set -raid-save to campaign.json in the fresh evidence directory.");
                Application.runInBackground = true;
                QualitySettings.vSyncCount = 0;
                captureRate = Mathf.Clamp(int.Parse(Arg(args, "-raid-trial-capture", "10")), 0, 30);
                int fps = Mathf.Clamp(int.Parse(Arg(args, "-raid-trial-fps", "60")), 15, 240);
                Application.targetFrameRate = fps;
                int crew = Mathf.Clamp(int.Parse(Arg(args, "-raid-trial-crew", "1")), 1, 4);
                int seat = Mathf.Clamp(int.Parse(Arg(args, "-raid-trial-target", "0")), 0, 3);
                string selection = Arg(args, "-raid-trial-case", "all");
                if (!(selection is "remora" or "squid" or "directions" or "all")) throw new ArgumentException("Unknown trial case");
                await Wait(() => UiRoot.Instance && UiRoot.Instance.Context?.Player && UiRoot.Instance.Context.Player.LocalViewReady &&
                    !UiInputGate.WorldLoading && ThreatDirector.Instance && ThreatDirector.Instance.IsClientInitialized, "owned camera and director", 180);
                player = UiRoot.Instance.Context.Player;
                director = ThreatDirector.Instance;
                eye = player.GetComponentInChildren<Camera>();
                tool = player.GetComponent<HarpoonTool>();
                role = "owner-" + player.OwnerId;
                hud = FindAnyObjectByType<HudWarnings>(FindObjectsInactive.Include);
                if (UiRoot.Instance.Page == UiPage.Pause) UiRoot.Instance.ShowPage(UiPage.None);
                mouse = InputSystem.AddDevice<Mouse>("PredatorTrialMouse");
                gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                File.WriteAllText(Path.Combine(Folder, $"ready-{player.OwnerId}.txt"),
                    $"role={role} server={host} player={Application.unityVersion} resolution={Screen.width}x{Screen.height} requestedFPS={fps} captureHz={captureRate} gcRecorder={gc.Valid}");
                if (host)
                    await director.RunPredatorTrial(this, crew, seat, selection);
                else
                    await Wait(() => File.Exists(Path.Combine(Folder, "host-finished.txt")), "host completion", 360);
            }
            catch (Exception problem)
            {
                code = 1;
                events.Add(problem.ToString());
                Debug.LogError("[PredatorTrial] " + problem);
            }
            finally
            {
                if (mouse != null) InputSystem.RemoveDevice(mouse);
                if (gc.Valid) gc.Dispose();
                if (Folder != null)
                {
                    if (player) WriteTelemetry(role);
                    File.WriteAllLines(Path.Combine(Folder, role + "-events.txt"), events);
                    if (host) File.WriteAllText(Path.Combine(Folder, "host-finished.txt"), code == 0 ? "completed" : "incomplete");
                }
            }
            // Let the frame capture and transport flush before terminating.
            await Awaitable.WaitForSecondsAsync(1f);
            if (!Application.isEditor) Application.Quit(code);
        }

        internal void Event(string detail)
        {
            events.Add(FormattableString.Invariant($"{director.DefenseClock:F4} {stage} {detail}"));
        }

        internal void Cue(string label, int owner, int id, Vector3 feet, Vector3 look, bool sweep)
        {
            if (!player) return;
            if (label != stage)
            {
                if (held || freshDown && !freshUp) Pointer(false);
                gripAt = releasedAt = -1;
                wasGripped = held = freshDown = freshUp = false;
                frame = 0;
                nextShot = 0;
                stage = label;
                frames = string.IsNullOrEmpty(label) ? null : Path.Combine(Folder, $"owner-{player.OwnerId}", label);
                if (frames != null && captureRate > 0) Directory.CreateDirectory(frames);
            }
            target = owner;
            actor = id;
            site = feet;
            heading = look;
            moving = sweep;
            if (frames == null) return;
            if (UiRoot.Instance.Page == UiPage.Pause) UiRoot.Instance.ShowPage(UiPage.None);
            player.CameraImpulse?.BeginBackgroundQa(15);
            if (id == 0)
                player.LookAtConsole(owner == player.OwnerId ? site + heading * 100 : site);
            Event($"cue actor={id} victim={owner}");
        }

        void Pointer(bool down)
        {
            var state = new MouseState { position = new Vector2(Screen.width * .5f, Screen.height * .5f), buttons = (ushort)(down ? 1 : 0) };
            InputSystem.QueueStateEvent(mouse, state);
            Event($"left {(down ? "down" : "up")} focus={Application.isFocused} locked={Cursor.lockState} blocked={UiInputGate.Blocked}");
        }

        void LateUpdate()
        {
            if (frames == null || !player || !director) return;
            bool replica = director.TryDefenseFight(actor, out var a);
            bool mine = target == player.OwnerId;
            bool gripped = mine && actor != 0 && player.RaidGripVisual == actor;
            float now = Time.unscaledTime;
            if (actor == 0)
                player.LookAtConsole(mine ? site + heading * 100 : site);
            if (moving && mine && actor != 0 && !gripped && !wasGripped && replica && a.pose == AttackerPose.Windup)
                player.QaMoveOwned(new Vector2(.35f, 0), .13f);
            if (!mine && replica && a.victim >= 0)
                player.LookAtConsole(a.position);
            if (gripped && !wasGripped)
            {
                gripAt = now;
                Event($"owner grip seen health={player.Health:F2} shots={tool.ShotSequence}");
            }
            if (gripped && !held && now - gripAt > .24f)
            {
                Pointer(true);
                held = true;
            }
            if (!gripped && wasGripped && releasedAt < 0)
            {
                releasedAt = now;
                Event($"owner release seen shots={tool.ShotSequence}");
            }
            if (releasedAt > 0 && held && now - releasedAt >= .45f)
            {
                Pointer(false);
                held = false;
            }
            if (releasedAt > 0 && !freshDown && now - releasedAt >= .75f)
            {
                Pointer(true);
                freshDown = true;
            }
            if (freshDown && !freshUp && now - releasedAt >= .96f)
            {
                Pointer(false);
                freshUp = true;
            }
            wasGripped = gripped;
            int shot = -1;
            if (captureRate > 0 && now >= nextShot)
            {
                nextShot = now + 1f / captureRate;
                shot = frame++;
                ScreenCapture.CaptureScreenshot(Path.Combine(frames, $"{shot:D5}.png"));
            }
            if (!fx && actor == 0) fx = eye.GetComponentInChildren<HarpoonShotFx>(true);
            samples.Add(new Sample
            {
                clock = director.DefenseClock, real = Time.realtimeSinceStartupAsDouble, delta = Time.unscaledDeltaTime,
                alloc = gc.Valid ? gc.LastValue : -1, image = shot, stage = stage, id = actor,
                victim = replica ? a.victim : -1, hunted = replica ? a.huntedOwnerPlusOne - 1 : -1,
                pose = a.pose, contact = a.contactSerial, camera = eye.transform.position, forward = eye.transform.forward,
                threat = a.position, feet = player.transform.position, grip = player.RaidGripVisual, hp = player.Health,
                shots = tool.ShotSequence, fxShots = fx ? fx.AcceptedShotCount : -1, slot = tool.ActiveSlot, weapon = tool.OwnsHarpoon,
                focused = Application.isFocused, locked = Cursor.lockState == CursorLockMode.Locked, blocked = UiInputGate.Blocked,
                pin = mouse.leftButton.isPressed, input = tool.FireBinding?.IsPressed() == true,
                hud = hud && hud.card && hud.card.gameObject.activeInHierarchy ? hud.title.text : "",
                edge = hud && hud.edges && hud.edges.isActiveAndEnabled
            });
        }

        void WriteTelemetry(string role)
        {
            using var file = new StreamWriter(Path.Combine(Folder, role + "-frames.csv"));
            file.WriteLine("case,clock,real,frame_ms,gc_bytes,image,actor,hunted_owner,victim,pose,contact_seq,grip,hp,shots,fpv_shots,slot,owns_harpoon,focus,locked,blocked,mouse_held,binding_held,edge,hud,eye_x,eye_y,eye_z,look_x,look_y,look_z,actor_x,actor_y,actor_z,feet_x,feet_y,feet_z");
            static string V(Vector3 v) => FormattableString.Invariant($"{v.x:F3},{v.y:F3},{v.z:F3}");
            foreach (var s in samples)
            {
                var title = (s.hud ?? "").Replace('"', '\'').Replace(',', ' ').Replace('\n', ' ').Replace('\r', ' ');
                file.WriteLine(FormattableString.Invariant($"{s.stage},{s.clock:F4},{s.real:F4},{s.delta * 1000:F3},{s.alloc},{s.image},{s.id},{s.hunted},{s.victim},{s.pose},{s.contact},{s.grip},{s.hp:F3},{s.shots},{s.fxShots},{s.slot},{s.weapon},{s.focused},{s.locked},{s.blocked},{s.pin},{s.input},{s.edge},{title},{V(s.camera)},{V(s.forward)},{V(s.threat)},{V(s.feet)}"));
            }
        }
    }
}
#endif
