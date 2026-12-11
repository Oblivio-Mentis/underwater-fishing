#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Raid.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using TMPro;
using UnityEngine.UI;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        [Serializable] sealed class RackReport
        {
            public string status="running",phase,error;
            public int stackLimit,fieldSlot;
            public List<string> checks=new(),backgroundInputRoutes=new();
            public void Check(bool condition,string description)
            {
                if(!condition)throw new InvalidOperationException(description);
                checks.Add(description);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static async void BeginRackUiTrial()
        {
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-raid-rack-ui");
            if(at<0 || at+1>=args.Length)return;
            var folder=Path.GetFullPath(args[at+1]);
            Directory.CreateDirectory(folder);
            var report=new RackReport();
            string path=Path.Combine(folder,"rack-ui-report.json");
            try
            {
                int s=Array.IndexOf(args,"-raid-save"),p=Array.IndexOf(args,"-raid-profile");
                var save=Path.Combine(folder,"rack-ui-campaign.json");
                if(s<0 || s+1>=args.Length || !args.Contains("-raid-host") || p<0 || p+1>=args.Length || !Guid.TryParse(args[p+1],out _) ||
                    !string.Equals(Path.GetFullPath(args[s+1]),save,StringComparison.OrdinalIgnoreCase) || File.Exists(save))
                    throw new InvalidOperationException("Rack UI trial needs a new rack-ui-campaign.json in its own folder, -raid-host and a fixture -raid-profile GUID.");
                await WaitRackUi(()=>Instance && Instance.LocalProgress!=null && Instance.localDiver && Instance.NetworkObject &&
                    Instance.IsServerInitialized && Instance.InventionRackTransform && UiRoot.Instance && UiRoot.Instance.Context.Connected &&
                    UiRoot.Instance.Page==UiPage.None && !UiInputGate.Modal && Time.unscaledTime>=UiInputGate.ResumeAt,"private inventory and physical rack",95);
                await Instance.RunRackUiTrial(report,folder);
                report.status="passed";
            }
            catch(Exception error){report.status="failed";report.error=error.ToString();}
            File.WriteAllText(path,JsonUtility.ToJson(report,true));
            UnityEngine.Debug.Log("[RackUI] "+report.status+" "+report.phase+" "+report.error);
            if(!Application.isEditor)Application.Quit(report.status=="passed"?0:1);
        }

        static async Awaitable WaitRackUi(Func<bool> ready,string step,float timeout=8)
        {
            float until=Time.realtimeSinceStartup+timeout;
            while(!ready())
            {
                if(Time.realtimeSinceStartup>=until)
                {
                    var w=Instance;var owner=w?w.localDiver:null;
                    string status=w && owner?$" | focus={Application.isFocused} cursor={Cursor.lockState} page={UiRoot.Instance?.Page} modal={UiInputGate.Modal} reserved={UiInputGate.PointerReserved} LMB={Mouse.current?.leftButton.isPressed} inside={owner.IsInside} placement={w.PlacementHint} near={w.NearInventionRack(owner)} cameraProduct={w.RackAimForTrial(owner,true)} serverProduct={w.RackAimForTrial(owner,false)}":"";
                    if(w && owner && w.TryGetRackParcel(owner.OwnerId,out int id,out var pos,out bool resting))
                        status+=$" parcel={id} resting={resting} delta={pos-owner.transform.position}";
                    throw new TimeoutException(step+status);
                }
                await Awaitable.NextFrameAsync();
            }
        }

        string RackAimForTrial(DiverMotor diver,bool camera) =>
            TryRackProduct(diver,camera,out var item)?item.id:"(none)";

        static bool RackNormalHud() => UiRoot.Instance.Page==UiPage.None && !UiInputGate.Modal &&
            !GameObject.Find("Vending machine UI") && !GameObject.Find("Technology inventory");

        static async Awaitable RackKey(Key key)
        {
            var keyboard=Keyboard.current??InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(key));
            await Awaitable.WaitForSecondsAsync(.15f);
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());
            await Awaitable.WaitForSecondsAsync(.16f);
        }

        async Awaitable RunRackUiTrial(RackReport report,string folder)
        {
            var host=localDiver;
            var tool=host.GetComponent<HarpoonTool>();
            var owner=team.Player(ProgressKey(host));
            team.Treasury=new MaterialCost(10000,10000,10000,10000);
            foreach (var kind in new[]{"charge","vacuum","net"})
                team.teamSkills.Add(SkillTreeDefinition.Id(TechCatalog.Find(kind).Upgrade("unlock").Perk.Line,1));
            Publish(); SendProfile(host.Owner,owner);
            var rack=InventionRackTransform;
            host.Teleport(rack.position+rack.forward*1.14f-Vector3.up*.62f);
            report.phase="local title and delivery";
            var display=rack.GetComponent<InventionVendorDisplay>();
            foreach (var kind in new[]{"charge","charge","vacuum","vacuum"})
            {
                int count=owner.pocketStacks.Count(s=>s.kind==kind);
                var point=RackProductPosition(kind);
                await WaitRackUi(()=>{
                    host.LookAtConsole(point);
                    return RackAimForTrial(host,true)==kind && RackAimForTrial(host,false)==kind && RackNormalHud();
                },"server and local camera see "+kind);
                await WaitRackUi(()=>display.title.text==(kind=="charge"?"ДИНАМИТ":"РЫБОСОС"),"local product title");
                host.CmdRackTake(kind);
                await WaitRackUi(()=>RackParcelInFlight(kind),"parcel left the vending machine");
                report.Check(owner.pocketStacks.Count(s=>s.kind==kind)==count,"Pocket waits for flying "+kind);
                await WaitRackUi(()=>owner.pocketStacks.Count(s=>s.kind==kind)==count+1,"distinct pocket for "+kind);
            }
            report.Check(!HasRoomForRackOrder(host,team,"charge"),"Four deliveries fill four ordinary pockets.");
            report.Check(owner.pocketStacks.All(s=>s.count<=1),"Equipment is never stacked.");
            var serials=owner.pocketStacks.Where(s=>s.kind=="vacuum").Select(s=>s.serial).ToArray();
            report.Check(serials.Length==2 && serials[0]!=serials[1],"Two independent vacuums retain their identities.");
            host.LookAtConsole(rack.TransformPoint(new Vector3(.50f,.09f,.10f)));
            await WaitRackUi(()=>display.title.text==InventionVendorDisplay.ReadyTitle,"idle title on empty glass");
            await CaptureRackUi(folder,"technology-vendor.png");
            report.Check(TeamSave.Load(savePath,progression).Player(owner.key).pocketStacks.Select(s=>s.serial)
                .SequenceEqual(owner.pocketStacks.Select(s=>s.serial)),"Saved pockets retain both serials.");
        }

        async Awaitable CaptureRackUi(string folder,string name,float settle=.25f)
        {
            await Awaitable.WaitForSecondsAsync(settle);
            Canvas.ForceUpdateCanvases();
            UiQaProbe.CapturePeerCamera(Path.Combine(folder,name));
        }
    }
    // Opt-in player fixtures still use the production key/mouse path first. A hidden
    // batch player can lack desktop focus (or cursor capture) even with the gameplay UI open.
    public sealed partial class HarpoonTool
    {
        bool QaBackgroundPocketAction(Func<bool> action,bool mouse=false)
        {
            if(!Application.isBatchMode || (Application.isFocused && (!mouse || Cursor.lockState==CursorLockMode.Locked)) ||
                !IsClientInitialized || !IsOwner || !UiRoot.Instance || UiRoot.Instance.Page!=UiPage.None ||
                UiInputGate.Modal || Time.unscaledTime<UiInputGate.ResumeAt || UiInputGate.MonitorLook ||
                mouse && UiInputGate.PointerReserved || CheatPanel.PointerActive)
                return false;
            // Blocked combines menu state and desktop focus. The menu conditions were checked above.
            // Restore it on the same call stack, before an Update or another input handler can run.
            bool previous=UiInputGate.Active;
            try{UiInputGate.Active=false;return action();}
            finally{UiInputGate.Active=previous;}
        }
        internal bool QaPressCargoAtReticle()
        {
            if (Application.isFocused) return UiRoot.Instance.QaClickReticle();
            return QaBackgroundPocketAction(() =>
            {
                bool wasBlocked = sentCatchBlocked;
                try
                {
                    UpdateCatchInputGate(false);
                    return UiRoot.Instance.QaClickReticle();
                }
                finally { UpdateCatchInputGate(wasBlocked); }
            });
        }
        internal bool QaBackgroundPocketSelect(int slot) => QaBackgroundPocketAction(()=>SelectSlot(slot));
        internal bool QaBackgroundPocketStow(int serial) => QaBackgroundPocketAction(()=>
        {
            Motor.CmdTechStore(serial);
            return true;
        });
    }

}
#endif
