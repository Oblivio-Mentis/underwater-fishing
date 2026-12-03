#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Raid.UI
{
    internal sealed partial class PauseReview
    {
        async Awaitable EnterSettings()
        {
            ui.ShowPage(UiPage.Pause);
            await Delay(.24f);
            Buttons()[1].onClick.Invoke();
            await Wait(()=>ui.Page==UiPage.Settings && ui.menu.settings.InGame,"settings opened");
            await Delay(.23f);
        }

        async Awaitable VerifySettings()
        {
            var page=ui.menu.settings;
            var original=ui.Settings.Copy();
            try
            {
                if(mode=="settings-net-host" || mode=="settings-net-peer"){await VerifySettingsCrew();return;}
                if(mode=="settings-sea")
                {
                    var p=world.container.position;
                    diver.Teleport(p+new Vector3(8,3,7));await Delay(.3f);
                    diver.LookAtConsole(p+new Vector3(0,2,0));await Wait(()=>!diver.IsInside,"open water");
                }
                if(mode.StartsWith("settings-layout"))
                {
                    var parts=mode.Split('-');
                    ui.Settings.scale=int.Parse(parts[2])/100f;
                    ui.ApplySettings();
                    await Delay(.4f);Screen.SetResolution(width,height,FullScreenMode.Windowed);await Delay(.7f);
                }
                if(mode=="settings-profile")await Profile("gameplay");
                File.WriteAllText(PathOf("record.ready"),"1");
                await EnterSettings();await Shot("settings");Observe();
                Check("one active settings view and gated local input",page.InGame && UiInputGate.Blocked &&
                    FindObjectsByType<SettingsPage>().Length==1 && FindObjectsByType<EventSystem>().Length==1 &&
                    !ui.hud.reticle.gameObject.activeInHierarchy && ui.hud.Root.gameObject.activeInHierarchy);
                var frame=page.form.Find("Panel outline") as RectTransform;
                var corners=new Vector3[4];frame.GetWorldCorners(corners);
                var lo=RectTransformUtility.WorldToScreenPoint(null,corners[0]);
                var hi=RectTransformUtility.WorldToScreenPoint(null,corners[2]);
                Note(FormattableString.Invariant($"raster={Screen.width}x{Screen.height} scale={ui.Settings.scale:F2} panelWithHalo={lo.x:F1},{lo.y:F1}..{hi.x:F1},{hi.y:F1}"));
                Check("whole panel halo on screen",lo.x>=0 && lo.y>=0 && hi.x<=Screen.width && hi.y<=Screen.height);
                Check("initial draft clean and Apply disabled",!page.Dirty && !page.apply.button.interactable);
                if(mode.StartsWith("settings-layout"))
                {
                    Check("requested raster",Screen.width==width && Screen.height==height);
                    page.scroll.verticalNormalizedPosition=0;await Delay(.25f);await Shot("additional");return;
                }
                if(mode=="settings-profile")
                {
                    await Profile("settings");ui.HandleEscape();ui.HandleEscape();await Delay(.25f);await Profile("closed");return;
                }
                if(mode=="settings-sea")
                {
                    float air=diver.Oxygen,timer=world.View.LatestFeedingRemaining,scale=Time.timeScale;uint tick=network.TimeManager.LocalTick;
                    for(int i=0;i<9;i++){await Delay(1);Observe();}
                    Check("oxygen timer and network advance under settings",ui.Page==UiPage.Settings && diver.Oxygen<air &&
                        world.View.LatestFeedingRemaining<timer && network.TimeManager.LocalTick>tick && Time.timeScale==scale);
                    await Shot("live-hud");
                    float hp=diver.Health;diver.DamageOxygen(diver.AirCapacity+1);
                    await Wait(()=>diver.Health<hp,"damage while settings open",50);Observe();
                    Check("health drops with settings open",ui.Page==UiPage.Settings && diver.Health<hp);
                    page.rows[9].slider.value=original.fov<90?original.fov+2:original.fov-2;
                    await Wait(()=>diver.IsDead,"hypoxia death",90);await Delay(.4f);
                    Check("death rolls back settings view and pending changes",ui.Page==UiPage.None && !page.Dirty && !page.InGame && ui.Settings.fov==original.fov);
                    await Shot("death");return;
                }
                var e=EventSystem.current;
                var fov=page.rows[9].slider;
                float airVolume=page.rows[4].slider.value;
                var audioRow=page.rows[4].slider;
                audioRow.value=airVolume>45?airVolume-9:airVolume+9;
                var look=diver.GetComponentInChildren<Camera>().transform.rotation;
                var pos=diver.transform.position;int shots=ui.Context.Harpoon.ShotSequence,slot=ui.Context.Harpoon.ActiveSlot;
                var mouse=Mouse.current;var keyboard=Keyboard.current;
                if(mouse!=null)InputSystem.QueueStateEvent(mouse,new MouseState{position=new Vector2(12,12),delta=new Vector2(35,12)}.WithButton(MouseButton.Left));
                if(keyboard!=null)InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W,Key.E,Key.Digit2));
                await Delay(.35f);
                if(mouse!=null)InputSystem.QueueStateEvent(mouse,new MouseState());
                if(keyboard!=null)InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                Check("UI editable while movement look fire and slot stay blocked",page.Dirty && shots==ui.Context.Harpoon.ShotSequence && slot==ui.Context.Harpoon.ActiveSlot &&
                    Quaternion.Angle(look,diver.GetComponentInChildren<Camera>().transform.rotation)<1 && Vector3.Distance(pos,diver.transform.position)<.2f);
                e.SetSelectedGameObject(page.apply.gameObject);await Delay(.25f);await Shot("apply-focus");
                ui.HandleEscape();await Delay(.18f);Check("dirty Back requests discard",ui.HasDialog && ui.Page==UiPage.Settings);
                await Shot("discard");ui.HandleEscape();await Delay(.16f);
                Check("Escape cancels just the discard dialog",!ui.HasDialog && page.Dirty && ui.Page==UiPage.Settings);
                ui.HandleEscape();ui.confirmationView.accept.onClick.Invoke();await Delay(.25f);
                Check("discard restores confirmed audio",ui.Page==UiPage.Pause && ui.Settings.masterVolume==original.masterVolume && !page.Dirty && UiInputGate.Blocked);
                await EnterSettings();
                Check("reopened audio reflects confirmed value",audioRow.value==airVolume);
                fov.value=original.fov<90?original.fov+4:original.fov-4;
                page.rows[7].slider.value=original.cameraShake>.5f?36:78;
                page.rows[8].slider.value=original.sensitivity<1.6f?160:60;
                int quality=original.quality<2?original.quality+1:original.quality-1;
                (quality>original.quality?page.rows[2].next:page.rows[2].previous).onClick.Invoke();
                (original.vsync?page.rows[3].previous:page.rows[3].next).onClick.Invoke();
                page.apply.button.onClick.Invoke();await Delay(.55f);await Shot("applied");
                Check("FOV, sensitivity, shake, quality and vsync committed through shared model",!page.Dirty && ui.Page==UiPage.Settings && ui.Settings.quality==quality &&
                    QualitySettings.vSyncCount==(original.vsync?0:1) && Mathf.Approximately(ui.Settings.sensitivity,page.rows[8].slider.value/100f) &&
                    Mathf.Approximately(ui.Settings.cameraShake,page.rows[7].slider.value/100f) && ui.Settings.fov==fov.value && UiSettings.Load().Same(ui.Settings));
                page.scroll.verticalNormalizedPosition=0;await Delay(.2f);await Shot("additional");
                Check("fifteen bound rows and supplemental ranges",page.rows.Length==15 && page.rows[11].slider.minValue==90 && page.rows[11].slider.maxValue==120 && page.reset.IsInteractable());
                page.scroll.verticalNormalizedPosition=1;
                await VerifyVideoRollback(page);
                ui.HandleEscape();await Delay(.25f);await Shot("back");
                Check("Back restores dim live pause HUD",ui.Page==UiPage.Pause && UiInputGate.Blocked && ui.hud.Root.GetComponent<CanvasGroup>().alpha<.8f);
                ui.HandleEscape();await Delay(.35f);
                Check("Resume restores HUD",ui.Page==UiPage.None && ui.hud.Root.GetComponent<CanvasGroup>().alpha==1);
                for(int i=0;i<10;i++)
                {
                    ui.ShowPage(UiPage.Pause);ui.ShowPage(UiPage.Settings);ui.HandleEscape();
                    if(ui.Page!=UiPage.Pause || !UiInputGate.Blocked)throw new InvalidOperationException("Lost pause chain at cycle "+i);
                    ui.HandleEscape();await Awaitable.NextFrameAsync();
                }
                await Delay(.3f);Check("ten cycles, one layout",ui.Page==UiPage.None && page.form.Find("Panel outline") &&
                    page.form.GetComponentsInChildren<CanvasGroup>(true).Length==1);
                ui.ShowPage(UiPage.Pause);await Delay(.23f);Buttons()[2].onClick.Invoke();await Delay(.35f);ui.ExitForReview.Leave.onClick.Invoke();
                await Wait(()=>network.IsOffline && ui.Page==UiPage.Main,"return to main");
                ui.menu.mainSettings.onClick.Invoke();await Delay(.4f);await Shot("main-settings");
                Check("main uses original layout and same committed FOV",!page.InGame && page.heading.text==UiText.SettingsHeading && page.rows[9].slider.value==ui.Settings.fov && !frame.gameObject.activeSelf);
                Check("voice rows fit restored main menu after disconnect",page.ReviewVoiceGeometry());
            }
            finally
            {
                if(page.InGame)ui.ShowPage(UiPage.None);
                if(!original.Same(ui.Settings))ui.CommitSettings(original);
            }
        }

        async Awaitable VerifyVideoRollback(SettingsPage page)
        {
            var was=ui.Settings.Copy();var row=page.rows[0];
            (was.displayMode<2?row.next:row.previous).onClick.Invoke();
            page.apply.button.onClick.Invoke();
            bool sawPending=page.PendingVideo;
            await Delay(.18f);
            // Model a window manager refusing the request. The normal MM-06 timeout resolves the transaction.
            var mode=SettingsDisplay.Mode(was.displayMode);
            float limit=Time.realtimeSinceStartup+9;
            while(page.PendingVideo && Time.realtimeSinceStartup<limit)
            {
                if(Screen.fullScreenMode!=mode || Screen.width!=was.resolutionWidth || Screen.height!=was.resolutionHeight)
                    Screen.SetResolution(was.resolutionWidth,was.resolutionHeight,mode);
                await Delay(.11f);
            }
            Check("refused window mode rolls back without disconnect",sawPending && !page.PendingVideo && was.Same(ui.Settings) && ui.Page==UiPage.Settings && network.IsClientStarted);
        }

        async Awaitable VerifySettingsCrew()
        {
            bool host=network.IsServerStarted;
            var parent=Directory.GetParent(dir).FullName;
            async Awaitable Sync(string phase)
            {
                File.WriteAllText(Path.Combine(parent,(host?"host-":"peer-")+phase),"1");
                await Wait(()=>File.Exists(Path.Combine(parent,(host?"peer-":"host-")+phase)),phase,70);
            }
            await Wait(()=>ui.Context.Players.Count>=2,"two divers",95);
            var baseline=ui.Settings.Copy();
            await EnterSettings();await Sync("open");
            var page=ui.menu.settings;
            uint tick=network.TimeManager.LocalTick;float timer=world.View.LatestFeedingRemaining;
            if(host)
            {
                page.rows[9].slider.value=baseline.fov<90?baseline.fov+5:baseline.fov-5;
                page.apply.button.onClick.Invoke();
            }
            await Sync("apply");await Delay(1.3f);Observe();
            Check("local settings and advancing network with two menus",ui.Page==UiPage.Settings && (host?ui.Settings.fov!=baseline.fov:ui.Settings.Same(baseline)) &&
                network.TimeManager.LocalTick>tick && world.View.LatestFeedingRemaining<timer);
            await Shot("network-settings");await Sync("observed");
            if(host)
            {
                ui.HandleEscape();
                await Wait(()=>ui.Page==UiPage.Pause,"host back to pause");
                ui.CommitSettings(baseline);await Delay(.25f);Buttons()[2].onClick.Invoke();await Delay(.35f);ui.ExitForReview.Leave.onClick.Invoke();
            }
            await Wait(()=>network.IsOffline && ui.Page==UiPage.Main,"network exit",55);
            Check("session end releases Settings",!page.InGame && !page.PendingVideo && !page.Dirty);
        }
    }
}
#endif
