#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    internal sealed partial class PauseReview
    {
        async Awaitable OpenExit()
        {
            ui.ShowPage(UiPage.Pause);
            await Delay(.25f);
            Buttons()[2].onClick.Invoke();
            ui.ExitForReview.Leave.onClick.Invoke();
            await Delay(.30f);
            Check("new modal owns focus; invoking the opener cannot also leave",
                ui.ExitForReview.Visible && !Buttons()[0].gameObject.activeInHierarchy && network.IsClientStarted &&
                EventSystem.current.currentSelectedGameObject==ui.ExitForReview.Stay.gameObject && UiInputGate.Blocked);
        }

        async Awaitable ReviewExit()
        {
            bool host=network.IsServerStarted;
            if(mode.StartsWith("exit-net"))
            {
                bool dropHost=mode.Contains("loss");
                await Wait(()=>ui.Context.Players.Count>=2,"real partner",100);
                await OpenExit();
                var shared=Directory.GetParent(dir).FullName;
                File.WriteAllText(Path.Combine(shared,host?"host-open":"peer-open"),"1");
                await Wait(()=>File.Exists(Path.Combine(shared,host?"peer-open":"host-open")),"partner confirmation");
                if(host==dropHost)
                {
                    File.WriteAllText(PathOf("needs-focus"),"1");
                    await Wait(()=>Application.isFocused,"native foreground");
                    await Delay(.35f);
                    ui.ExitForReview.Leave.onClick.Invoke();
                    ui.ExitForReview.Leave.onClick.Invoke();
                    await Wait(()=>network.IsOffline && ui.Page==UiPage.Main,"normal disconnect");
                    Check("initiator returned to Main with no blur",!ui.ExitForReview.Visible && !UiInputGate.WorldLoading);
                }
                else if(dropHost)
                {
                    await Wait(()=>network.IsOffline && ui.Page==UiPage.Main,"lost host");
                    Check("peer lost host while confirmation open and restored canvases",!ui.ExitForReview.Visible && ui.hudCanvas.renderMode==RenderMode.ScreenSpaceOverlay);
                }
                else
                {
                    await Wait(()=>ui.Context.Players.Count==1,"client departed");
                    Check("host continues existing session with own confirmation",network.IsServerStarted && ui.ExitForReview.Visible);
                }
                return;
            }

            var origin=world.container.position;
            diver.Teleport(origin+new Vector3(8,3,7));
            await Delay(.4f);
            diver.LookAtConsole(origin+new Vector3(0,2,0));
            await Wait(()=>!diver.IsInside,"ocean");
            if(mode=="exit-profile")await Profile("gameplay");
            await OpenExit();
            var dialog=ui.ExitForReview;
            var raw=dialog.Stay.GetComponentInParent<Canvas>().GetComponentInChildren<RawImage>();
            Check("live camera captures all HUD canvases; foreground is overlay",
                raw.enabled && raw.texture && ui.hudCanvas.renderMode==RenderMode.ScreenSpaceCamera &&
                ui.hudCanvas.worldCamera==diver.GetComponentInChildren<Camera>() && ui.receiptCanvas.renderMode==RenderMode.ScreenSpaceCamera &&
                dialog.Stay.GetComponentInParent<Canvas>().renderMode==RenderMode.ScreenSpaceOverlay);
            await Shot("confirm");Observe();
            if(mode=="exit-profile")await Profile("exit");
            if(mode=="exit-layout") { Check("requested raster",Screen.width==width && Screen.height==height);return; }
            float air=diver.Oxygen,timer=world.View.LatestFeedingRemaining;
            uint tick=network.TimeManager.LocalTick;
            dialog.Leave.Select();await Delay(.3f);await Shot("leave-focus");
            for(int i=0;i<5;i++){await Delay(1);Observe();}
            Check("live oxygen, feeding and network under modal",diver.Oxygen<air && world.View.LatestFeedingRemaining<timer && network.TimeManager.LocalTick>tick && Time.timeScale==1);
            ui.HandleEscape();await Delay(.3f);
            Check("Escape restores exit focus and input remains blocked",!dialog.Visible && ui.Page==UiPage.Pause && UiInputGate.Blocked &&
                EventSystem.current.currentSelectedGameObject==Buttons()[2].gameObject && ui.hudCanvas.renderMode==RenderMode.ScreenSpaceOverlay && !raw.texture);
            if(mode=="exit-profile"){await Profile("closed");return;}
            for(int i=0;i<10;i++)
            {
                await OpenExit();dialog.Cancel();await Delay(.24f);
            }
            Check("ten cycles free both blur targets",!Resources.FindObjectsOfTypeAll<RenderTexture>().Any(t=>t.name.StartsWith("Pause exit ")));
            var receipt=ui.processingReceipt;
            var treasury=world.View.Treasury;
            var batch=new MaterialCost(100,0,0,0);
            typeof(RaidWorld).GetMethod("SendWalletChange",BindingFlags.NonPublic|BindingFlags.Instance)
                .Invoke(world,new object[]{treasury,treasury.Add(batch),0,0});
            ui.HandleEscape();
            var biomass = receipt.rowTemplate;
            await Wait(()=>receipt.Visible && biomass.amount.GetParsedText() == UiNumber.Integer(treasury.biomass) + "  +100",
                "right HUD shows the previous balance and all credited biomass");
            Check("receipt uses the inventory biomass icon", biomass.icon.sprite == DiveInstruments.Art(MaterialStrip.Icon(0)));
            await Wait(()=>receipt.Visible && biomass.amount.text == UiNumber.Integer(treasury.biomass + 100), "credited balance");
            Check("receipt presentation leaves the real treasury unchanged",world.View.Treasury.Equals(treasury));
            ui.HandleEscape();await Delay(.3f);
            await OpenExit();diver.DamageOxygen(diver.AirCapacity+1);
            await Wait(()=>diver.IsDead,"hypoxia death",90);await Delay(.5f);
            Check("death removed confirmation and restored HUD camera",!dialog.Visible && ui.Page==UiPage.None && !raw.texture && ui.hudCanvas.renderMode==RenderMode.ScreenSpaceOverlay);
        }
    }
}
#endif
