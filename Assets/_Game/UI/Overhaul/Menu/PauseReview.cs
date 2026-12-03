#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using FishNet.Managing;
using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;


namespace Raid.UI
{
    internal sealed partial class PauseReview : MonoBehaviour
    {
        string dir, mode;
        int width, height;
        UiRoot ui;
        DiverMotor diver;
        RaidWorld world;
        NetworkManager network;
        string PathOf(string name) => Path.Combine(dir, name);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string key) { int i=Array.IndexOf(args,key); return i<0 || i+1>=args.Length ? null : args[i+1]; }
            var folder=Arg("-igui03-review");
            if(folder==null || !Guid.TryParse(Arg("-raid-profile"),out _) || Arg("-raid-save")==null ||
                !string.Equals(Path.GetFullPath(folder),Path.GetDirectoryName(Path.GetFullPath(Arg("-raid-save"))),StringComparison.OrdinalIgnoreCase))return;
            var q=new GameObject("Pause acceptance").AddComponent<PauseReview>();
            int.TryParse(Arg("-screen-width"), out q.width); int.TryParse(Arg("-screen-height"), out q.height);
            q.dir=folder; q.mode=Arg("-igui03-case"); q.Run();
        }
        async Awaitable Wait(Func<bool> test, string stage, float seconds=45)
        {
            float until=Time.realtimeSinceStartup+seconds;
            while(!test()) { if(Time.realtimeSinceStartup>until)throw new TimeoutException(stage); await Awaitable.NextFrameAsync(); }
        }
        static async Awaitable Delay(float s) { float end=Time.realtimeSinceStartup+s; while(Time.realtimeSinceStartup<end)await Awaitable.NextFrameAsync(); }
        void Note(string s) => File.AppendAllText(PathOf("checks.txt"),s+Environment.NewLine);
        void Check(string s,bool ok) => Note((ok?"PASS ":"FAIL ")+s);
        async Awaitable Shot(string name)
        {
            await Awaitable.EndOfFrameAsync(); ScreenCapture.CaptureScreenshot(PathOf(name+".png")); await Awaitable.NextFrameAsync();
        }
        void Observe()
        {
            var h=ui.hud.instruments;
            File.AppendAllText(PathOf("telemetry.tsv"),FormattableString.Invariant($"{Time.realtimeSinceStartup:F3}\t{ui.Page}\t{network.TimeManager.LocalTick}\t{Time.timeScale}\t{diver.Oxygen:F2}\t{diver.Health:F2}\t{world.View.LatestFeedingRemaining:F2}\t{h.oxygenValue.text}\t{h.maximum.text}\t{ui.hud.Root.GetComponent<CanvasGroup>().alpha:F2}\t{diver.IsInside}\n"));
        }
        async void Run()
        {
            try
            {
                await Wait(()=>{ui=UiRoot.Instance;diver=ui?.Context.Player;world=ui?.Context.World;return diver && world && world.View!=null && world.TravelRemaining<=0 && !UiInputGate.WorldLoading;},"session",100);
                network=ui.Context.Session.manager;
                Application.runInBackground=true;
                if(width>0 && height>0) Screen.SetResolution(width,height,FullScreenMode.Windowed);
                await Delay(1.2f);
                if(ui.Page==UiPage.Pause)ui.ClosePanel();
                if(mode=="navigation") await VerifyPauseNavigation();
                else if(mode.StartsWith("exit-")) await ReviewExit();
                else if(mode=="audio01") await VoiceSettings();
                else if(mode.StartsWith("settings-"))await VerifySettings();
                else if(mode.StartsWith("coop") || mode.StartsWith("loss"))await Crew();
                else await Solo();
                await Delay(.4f);
                File.WriteAllText(PathOf("finished"),"done");
            }
            catch(Exception e){Note(e.ToString()); File.WriteAllText(PathOf("finished"),"error");}
            Application.Quit();
        }
        PauseChoice[] Buttons()=>ui.overlayCanvas.GetComponentsInChildren<PauseChoice>(true);
        async Awaitable VerifyPauseNavigation()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                void Stick(float y) => InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = Vector2.up * y });
                Stick(-1);
                await Delay(.15f);
                ui.ShowPage(UiPage.Pause);
                var rows = Buttons();
                async Awaitable Holds(GameObject expected, string stage)
                {
                    bool stable = true;
                    float end = Time.realtimeSinceStartup + 1.15f;
                    do
                    {
                        await Awaitable.NextFrameAsync();
                        stable &= EventSystem.current.currentSelectedGameObject == expected;
                    } while (Time.realtimeSinceStartup < end);
                    Check(stage, stable);
                }
                await Holds(rows[0].gameObject, "Opening pause with a held movement axis keeps Continue selected");
                Stick(0);
                await Delay(.15f);
                Stick(-1);
                await Wait(()=>EventSystem.current.currentSelectedGameObject==rows[1].gameObject,"deliberate down input",3);
                await Holds(rows[1].gameObject, "Held navigation advances exactly once");
                Stick(0);
                await Delay(.15f);
                Stick(1);
                await Wait(()=>EventSystem.current.currentSelectedGameObject==rows[0].gameObject,"new up input",3);
                Check("A fresh direction after release navigates normally",true);
                await Shot("pause-navigation");
                ui.ClosePanel();
            }
            finally { InputSystem.RemoveDevice(pad); }
        }

        async Awaitable VoiceSettings()
        {
            await Shot("audio01-gameplay-hud");
            await CheckLocalPtt("gameplay");
            // Verify occupied screen space with the longest status, without opening the microphone.
            ui.ReviewMicText = UiText.MicStatus(false, true, true, false, false);
            await Delay(.25f);
            CheckMicClearance();
            await Shot("audio01-mic-unavailable-layout-fixture");
            ui.ReviewMicText = null;
            ui.ShowPage(UiPage.Pause);
            await Delay(.35f);
            await CheckLocalPtt("pause");
            await Shot("audio01-pause");
            ui.ShowPage(UiPage.Settings);
            await Delay(.35f);
            await CheckLocalPtt("settings");
            Check("capture requires focus", !ui.AllowsVoiceInput(false, false));
            bool chat = ui.Settings.voiceChat;
            int mode = ui.Settings.micMode;
            foreach (int count in new[] {0, 1, 3})
            {
                bool shown = ui.menu.settings.ShowVoiceReviewRows(count);
                await Awaitable.EndOfFrameAsync();
                await Delay(.3f);
                Check("voice settings display-only roster " + count, shown && ui.menu.settings.ReviewVoiceControls());
                await Shot("audio01-layout-" + count);
            }
            if (mode == 0)
            {
                var previous = Keyboard.current;
                var keyboard = InputSystem.AddDevice<Keyboard>();
                try
                {
                    ui.menu.settings.BeginVoiceRebindForReview();
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.V));
                    await Delay(.3f);
                    Check("occupied V shows conflict and keeps listening", ui.Context.Session.Voice.Rebinding &&
                        ui.menu.settings.ShowsConflictForReview);
                    Check("rebinding blocks voice input", !ui.AllowsVoiceInput(true, ui.Context.Session.Voice.Rebinding));
                    await Shot("audio01-talk-key-conflict");
                }
                finally
                {
                    ui.Context.Session.Voice.CancelRebind();
                    InputSystem.RemoveDevice(keyboard);
                    if (previous != null && previous.added) previous.MakeCurrent();
                }
            }
            Check("layout review preserves microphone settings", chat == ui.Settings.voiceChat && mode == ui.Settings.micMode);
            Check("game simulation continues in settings", Time.timeScale > 0 && network.IsClientStarted);
            var settings = ui.menu.settings;
            settings.Close();
            settings.Open(false);
            Check("main menu restores voice geometry after pause", settings.ReviewVoiceGeometry());
            settings.Close();
            settings.Open(true);
            Check("reopened pause restores voice geometry", settings.ReviewVoiceGeometry());
        }
        async Awaitable CheckLocalPtt(string stage)
        {
            // Use the shipping action and its active binding on a temporary keyboard in a LAN match.
            // Capture and network delivery remain off. Simulate the permitted Steam session gate.
            var voice = ui.Context.Session.Voice;
            var previous = Keyboard.current;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                var button = keyboard[VoiceBindingRules.KeyName(voice.ReviewTalkPath)] as UnityEngine.InputSystem.Controls.KeyControl;
                var activation = new Raid.Voice.VoiceActivation();
                Raid.Voice.VoiceDestination Read() =>
                    activation.Select(ui.AllowsVoiceInput(true,voice.Rebinding),true,0,false,voice.TalkPressed,out _);
                bool idle = Read() == Raid.Voice.VoiceDestination.None;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(button.keyCode));
                await Delay(.12f);
                bool held = Read() == Raid.Voice.VoiceDestination.Team;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                await Delay(.12f);
                Check(stage + " synthetic keyboard press and release via actual PTT action", idle && held && Read() == Raid.Voice.VoiceDestination.None);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                if (previous != null && previous.added) previous.MakeCurrent();
            }
        }
        static Rect ScreenBounds(RectTransform widget, Vector3 bottomLeft, Vector3 topRight)
        {
            var canvas = widget.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var lo = RectTransformUtility.WorldToScreenPoint(camera, widget.TransformPoint(bottomLeft));
            var hi = RectTransformUtility.WorldToScreenPoint(camera, widget.TransformPoint(topRight));
            return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }

        static bool TryRenderedTextBounds(TMP_Text label, out Rect bounds)
        {
            bounds = default;
            if (!label || !label.isActiveAndEnabled || string.IsNullOrWhiteSpace(label.text) ||
                label.canvasRenderer.GetInheritedAlpha() <= .01f || label.color.a <= .01f) return false;
            label.ForceMeshUpdate();
            var lo = Vector3.positiveInfinity;
            var hi = Vector3.negativeInfinity;
            for (int i = 0; i < label.textInfo.characterCount; i++)
            {
                var glyph = label.textInfo.characterInfo[i];
                if (!glyph.isVisible) continue;
                lo = Vector3.Min(lo, glyph.bottomLeft);
                hi = Vector3.Max(hi, glyph.topRight);
            }
            if (float.IsInfinity(lo.x)) return false;
            bounds = ScreenBounds(label.rectTransform, lo, hi);
            return bounds.width > 0 && bounds.height > 0;
        }

        void CheckMicClearance()
        {
            Canvas.ForceUpdateCanvases();
            bool visible = TryRenderedTextBounds(ui.ReviewMicLabel, out var mic);
            mic = Rect.MinMaxRect(mic.xMin - 6, mic.yMin - 6, mic.xMax + 6, mic.yMax + 6);
            bool clear = visible && mic.xMin >= 0 && mic.yMin >= 0 && mic.xMax <= Screen.width && mic.yMax <= Screen.height;
            var instruments = ui.hud.instruments;
            var heading = instruments.normalFeeding.Find("MIN label").GetComponent<TMP_Text>();
            var cycle = (RectTransform)instruments.normalFeeding.parent;
            Check("visible feeding heading and cycle panel clear microphone text", visible &&
                TryRenderedTextBounds(heading, out var caption) && !caption.Overlaps(mic) &&
                !ScreenBounds(cycle, cycle.rect.min, cycle.rect.max).Overlaps(mic));
            foreach (var label in ui.hudCanvas.GetComponentsInChildren<TMP_Text>())
                if (label != ui.ReviewMicLabel && TryRenderedTextBounds(label, out var text) && text.Overlaps(mic))
                {
                    Note("HUD overlap: " + label.name + " " + text + ", microphone " + mic);
                    clear = false;
                }
            foreach (var row in instruments.crewRows)
            {
                if (!row || !row.gameObject.activeInHierarchy) continue;
                var panel = (RectTransform)row.transform;
                if (ScreenBounds(panel, panel.rect.min, panel.rect.max).Overlaps(mic)) clear = false;
            }
            Check("microphone status fits viewport and clears visible HUD readouts", clear);
        }
        async Awaitable Profile(string stage)
        {
            using var gc=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame");
            using var memory=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"Total Used Memory");
            using var render=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count");
            using var canvas=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Canvas.BuildBatch");
            using var cpu=ProfilerRecorder.StartNew(ProfilerCategory.Internal,"Main Thread");
            var timing=new FrameTiming[1];
            using var pause=ProfilerRecorder.StartNew(ProfilerCategory.Scripts,stage=="exit"?"IGUI06.ExitPresentation":stage=="settings"?"IGUI04.SettingsPresentation":"IGUI03.PauseMenu");
            var data=new double[100,8];
            for(int i=0;i<100;i++)
            {
                if(stage=="toggle" && i%10==0)ui.ShowPage(ui.Page==UiPage.None?UiPage.Pause:UiPage.None);
                FrameTimingManager.CaptureFrameTimings(); await Awaitable.NextFrameAsync();
                FrameTimingManager.GetLatestTimings(1,timing);
                data[i,0]=Time.unscaledDeltaTime*1000; data[i,1]=cpu.Valid?cpu.LastValue:-1;
                data[i,2]=timing[0].gpuFrameTime; data[i,3]=gc.Valid?gc.LastValue:-1;
                data[i,4]=memory.Valid?memory.LastValue:-1; data[i,5]=render.Valid?render.LastValue:-1;
                data[i,6]=canvas.Valid?canvas.LastValue:-1; data[i,7]=pause.Valid?pause.LastValue:-1;
            }
            var output=new System.Text.StringBuilder("frame_ms,main_ns,gpu_ms,gc_bytes,used_bytes,draws,canvas_ns,pause_ns\n");
            for(int i=0;i<100;i++)
            {
                for(int j=0;j<8;j++){if(j>0)output.Append(',');output.Append(data[i,j].ToString("0.###",System.Globalization.CultureInfo.InvariantCulture));}
                output.AppendLine();
            }
            File.WriteAllText(PathOf(stage+".csv"),output.ToString());
        }
        async Awaitable Solo()
        {
            var origin=world.container.position;
            if(mode!="cabin") {diver.Teleport(origin+new Vector3(8,3,7));await Delay(.3f);diver.LookAtConsole(origin+new Vector3(0,2,0));}
            await Delay(.65f);
            await Shot("before");Observe();
            if(mode=="terminal")
            {
                foreach(var kind in new[]{ShipConsoleKind.Reservoir,ShipConsoleKind.SkillTree})
                {
                    var station=ShipConsole.Stations.First(x=>x && x.kind==kind);
                    var face=station.screenAnchor;
                    diver.Teleport(face.position-face.forward*1.52f-Vector3.up*.6f);
                    await Delay(.3f);diver.LookAtConsole(face.position);await Delay(.5f);
                    ui.QaPointAtMonitor();await Delay(.3f);
                    Check("physical "+kind+" owns input",UiInputGate.MonitorLook);
                    await Shot("monitor-"+kind);
                    ui.QaDragReticle(true,false);ui.HandleEscape();ui.QaDragReticle(false,true);
                    await Delay(.5f);
                    Check("terminal escape excludes pause and purchase "+kind,ui.Page!=UiPage.Pause && !ui.CommandPending);
                    if(ui.Page!=UiPage.None)ui.ClosePanel();
                }
                return;
            }
            if(mode=="profile"){await Profile("closed");ui.ShowPage(UiPage.Pause);await Delay(.5f);await Profile("open");await Profile("toggle");return;}
            File.WriteAllText(PathOf("record.ready"),"1");await Delay(1);
            ui.ShowPage(UiPage.Pause);await Delay(.35f);
            var choices=Buttons();
            await Shot("pause");Observe();
            Check("single local menu, three choices and live HUD",choices.Length==3 && ui.Page==UiPage.Pause && ui.hud.Root.gameObject.activeInHierarchy && UiInputGate.Blocked && !ui.hud.reticle.gameObject.activeInHierarchy);
            if(mode=="layout"){ Check("requested raster "+width+"x"+height, Screen.width==width && Screen.height==height);return;}
            if(mode=="cabin")
            {
                var mouse=Mouse.current;var keyboard=Keyboard.current;
                var aim=diver.GetComponentInChildren<Camera>().transform.rotation;
                var feet=diver.transform.position;int shots=ui.Context.Harpoon.ShotSequence,slot=ui.Context.Harpoon.ActiveSlot;
                var pressed=new MouseState().WithButton(MouseButton.Left);
                pressed.delta=new Vector2(30,18);pressed.position=new Vector2(18,18);
                if(mouse!=null)InputSystem.QueueStateEvent(mouse,pressed);
                if(keyboard!=null)InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W,Key.E,Key.Digit2,Key.R));
                await Delay(.35f);
                if(mouse!=null)InputSystem.QueueStateEvent(mouse,new MouseState());
                if(keyboard!=null)InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                await Delay(.2f);
                Check("modal movement fire slot and view input blocked",ui.Page==UiPage.Pause && shots==ui.Context.Harpoon.ShotSequence && slot==ui.Context.Harpoon.ActiveSlot && Quaternion.Angle(aim,diver.GetComponentInChildren<Camera>().transform.rotation)<1 && Vector3.Distance(feet,diver.transform.position)<.2f);
            }
            float air=diver.Oxygen, timer=world.View.LatestFeedingRemaining, scale=Time.timeScale;
            uint tick=network.TimeManager.LocalTick;
            for(int i=0;i<(mode=="sea"?15:2);i++){await Delay(1);Observe();}
            if(mode=="sea")Check("oxygen and feeding timer decreased while paused",diver.Oxygen<air && world.View.LatestFeedingRemaining<timer && network.TimeManager.LocalTick>tick && ui.Page==UiPage.Pause && scale==Time.timeScale);
            if (diver.IsDead) { await CheckDeath(); return; }
            EventSystem.current.SetSelectedGameObject(choices[1].gameObject);await Delay(.35f);await Shot("focus-settings");
            choices[1].onClick.Invoke();await Delay(.6f);await Shot("settings");Observe();
            if (diver.IsDead) { await CheckDeath(); return; }
            Check("settings shares live HUD",ui.Page==UiPage.Settings && ui.hud.Root.gameObject.activeInHierarchy);
            if(mode=="cabin")
            {
                var settings=ui.menu.settings;
                var fov=settings.rows[9].slider;
                float original=ui.Settings.fov;
                fov.value=original<90?original+3:original-3;
                Check("MM04 edits draft",settings.Dirty && ui.Settings.fov==original);
                settings.apply.button.onClick.Invoke();await Delay(.3f);
                Check("MM04 commits FOV",Mathf.Abs(ui.Settings.fov-fov.value)<.1f && !settings.Dirty);
                fov.value=original;settings.apply.button.onClick.Invoke();
                await Delay(.3f);
                int initialMode=ui.Settings.displayMode;
                var modeRow=settings.rows[0];
                if(initialMode<2)modeRow.next.onClick.Invoke();else modeRow.previous.onClick.Invoke();
                settings.apply.button.onClick.Invoke();
                await Wait(()=>!settings.PendingVideo,"direct video apply",10);
                Check("MM06 display transaction resolves in settings",!ui.HasDialog && ui.Page==UiPage.Settings && !settings.Dirty);
                if(ui.Settings.displayMode!=initialMode)
                {
                    if(ui.Settings.displayMode>initialMode)modeRow.previous.onClick.Invoke();else modeRow.next.onClick.Invoke();
                    settings.apply.button.onClick.Invoke();
                    await Wait(()=>!settings.PendingVideo,"restore display",10);
                }
                Check("MM06 restores initial display mode",ui.Settings.displayMode==initialMode);
            }
            ui.ClosePanel();await Delay(.3f);choices[0].onClick.Invoke();await Delay(.4f);await Shot("after");
            for(int i=0;i<20;i++){ui.ShowPage(UiPage.Pause);await Awaitable.NextFrameAsync();ui.ShowPage(UiPage.Settings);await Awaitable.NextFrameAsync();ui.ClosePanel();ui.ClosePanel();await Awaitable.NextFrameAsync();}
            await Delay(.25f);Check("twenty cycles restore HUD and retain three controls",ui.Page==UiPage.None && ui.hud.Root.GetComponent<CanvasGroup>().alpha==1 && Buttons().Length==3);
            if(mode=="sea")
            {
                ui.ShowPage(UiPage.Pause);await Delay(.3f);diver.DamageOxygen(diver.AirCapacity+1);
                await Delay(2);Observe();await Shot("critical");
                Check("damage received during pause",diver.Oxygen<1);
                ui.ShowPage(UiPage.Settings);await Wait(()=>diver.IsDead,"hypoxia death",100);await Delay(.5f);
                Check("death dismissed gameplay settings",ui.Page==UiPage.None);await Shot("death");
            }
            else
            {
                ui.ShowPage(UiPage.Pause);await Delay(.3f);choices[2].onClick.Invoke();await Delay(.35f);await Shot("confirm-exit");
                ui.ExitForReview.Leave.onClick.Invoke();await Wait(()=>network.IsOffline && ui.Page==UiPage.Main,"solo exit");
                await Shot("main");Check("session stopped and main menu active",ui.menu.solo.interactable || network.IsOffline);
            }
        }
        async Awaitable CheckDeath()
        {
            await Delay(.3f);
            Check("death dismissed gameplay menu",diver.IsDead && ui.Page==UiPage.None);
            await Shot("death");
        }
        async Awaitable Crew()
        {
            bool host=network.IsServerStarted, loss=mode.StartsWith("loss");
            string parent=Directory.GetParent(dir).FullName;
            async Awaitable Sync(string flag)
            {
                File.WriteAllText(Path.Combine(parent,mode+"-"+flag),"1");
                string peer=(loss?"loss":"coop")+(host?"-peer":"-host");
                await Wait(()=>File.Exists(Path.Combine(parent,peer+"-"+flag)),flag,65);
            }
            await Wait(()=>ui.Context.Players.Count>=2,"two divers",70);await Sync("joined");
            if(ui.Page==UiPage.Pause)ui.ClosePanel();
            File.WriteAllText(PathOf("record.ready"),"1");
            for(int i=0;i<2;i++)
            {
                bool owner=(i==0)==host;
                ui.ShowPage(owner?UiPage.Pause:UiPage.None);
                await Sync("phase"+i);uint tick=network.TimeManager.LocalTick;
                float timer=world.View.LatestFeedingRemaining;
                var freeDiver=owner?ui.Context.Players.First(x=>x!=diver):diver;
                bool lamp=freeDiver.LampOn;
                await Sync("lampbaseline"+i);
                if(!owner) {diver.QaMoveOwned(Vector2.up,1f);diver.SetLamp(!lamp);}
                await Wait(()=>freeDiver.LampOn!=lamp,"replicated partner action");
                Check("unpaused diver changed replicated helmet lamp "+i,true);
                await Delay(2);Observe();await Shot("phase"+i);
                Check("independent local page and live ticks "+i,ui.Page==(owner?UiPage.Pause:UiPage.None) && network.TimeManager.LocalTick>tick && timer>world.View.LatestFeedingRemaining);
                await Sync("observed"+i);
            }
            ui.ShowPage(UiPage.Pause);await Delay(.3f);
            if(host==loss)
            {
                Buttons()[2].onClick.Invoke();await Delay(.35f);ui.ExitForReview.Leave.onClick.Invoke();
                await Wait(()=>network.IsOffline && ui.Page==UiPage.Main,"leave");
                Check("regular leave completed",true);
            }
            else if(loss)
            {
                ui.ShowPage(UiPage.Settings);
                await Wait(()=>network.IsOffline && ui.Page==UiPage.Main,"host disconnected");Check("peer leaves settings on host loss",true);
            }
            else {await Wait(()=>ui.Context.Players.Count==1,"client left");Check("host survives client departure",network.IsServerStarted);}
            await Shot("departure");
        }
    }
}
#endif
