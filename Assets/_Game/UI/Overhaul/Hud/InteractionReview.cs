#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using Unity.Profiling;
using UnityEngine;
using Raid.Nereid;

namespace Raid
{
    // Private disposable campaigns only. Run the normal pointer, inventory and replication paths.
    internal sealed class InteractionReview : MonoBehaviour
    {
        [Serializable] sealed class Shot
        {
            public string name, title, control, station, interaction, phase, page;
            public bool spatial, oldPanel, inside, focused;
            public int owner, width, height, drops, presses;
            public float hold;
            public Vector3 feet, aim;
        }
        [Serializable] sealed class Results { public string error,mode; public List<Shot> shots=new(); public List<string> checks=new(); }
        [Serializable] sealed class Timing { public string phase; public float[] frameMs; public long[] promptNs,drawCalls,gcFrame; public long measuredBytes; public int measuredCalls; }
        readonly Results results=new();
        string dir,mode;
        UI.UiRoot ui;
        DiverMotor diver;
        RaidWorld world;
        Camera eye;
        Vector3 look;
        int w,h;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            string[] args=Environment.GetCommandLineArgs();
            string Arg(string name){int n=Array.IndexOf(args,name);return n<0||n+1>=args.Length?null:args[n+1];}
            string folder=Arg("-igui02-review"), save=Arg("-raid-save");
            if(folder==null || save==null || !Guid.TryParse(Arg("-raid-profile"),out _))return;
            folder=Path.GetFullPath(folder);
            if(!string.Equals(Path.GetDirectoryName(Path.GetFullPath(save)),folder,StringComparison.OrdinalIgnoreCase))return;
            var review=new GameObject("IGUI-02 acceptance").AddComponent<InteractionReview>();
            review.dir=folder;
            review.mode=Arg("-igui02-case")??"cabin";
            int.TryParse(Arg("-screen-width"),out review.w);
            int.TryParse(Arg("-screen-height"),out review.h);
            Directory.CreateDirectory(folder);
            review.Run();
        }
        async void Run()
        {
            try
            {
                results.mode=mode;
                await Wait(()=>{ui=UI.UiRoot.Instance;diver=ui?.Context.Player;world=ui?.Context.World;return diver && world && world.View!=null && world.TravelRemaining<=0;},"local owned diver",80);
                eye=diver.GetComponentInChildren<Camera>();
                Screen.SetResolution(w,h,FullScreenMode.Windowed);
                Application.runInBackground=true;
                QualitySettings.vSyncCount=0;Application.targetFrameRate=60;
                if(world.IsServerInitialized && world.threats)world.threats.enabled=false;
                await Delay(1.3f);
                if(mode=="extras")await Extras();
                else if(mode=="release-host")await ReleaseHost();
                else if(mode=="sea")await Sea();
                else if(mode=="coop-host" || mode=="coop-peer")await Crew();
                else await Cabin();
            }
            catch(Exception e){results.error=e.ToString();Debug.LogException(e);}
            Save();
            File.WriteAllText(Path.Combine(dir,"finished"),results.error??"ok");
            await Delay(.7f);
            Application.Quit(results.error==null?0:1);
        }

        static async Awaitable Delay(float seconds)
        {
            double end=Time.realtimeSinceStartupAsDouble+seconds;
            do{await Awaitable.NextFrameAsync();}while(Time.realtimeSinceStartupAsDouble<end);
        }
        async Awaitable Wait(Func<bool> test,string description,float timeout=8)
        {
            double end=Time.realtimeSinceStartupAsDouble+timeout;
            while(!test())
            {
                if(Time.realtimeSinceStartupAsDouble>end)throw new TimeoutException(description);
                await Awaitable.NextFrameAsync();
            }
        }
        void Save()=>File.WriteAllText(Path.Combine(dir,"observations.json"),JsonUtility.ToJson(results,true));
        void Check(string name,bool ok){results.checks.Add((ok?"PASS ":"FAIL ")+name);Save();}
        void Signal(string name)=>File.WriteAllText(Path.Combine(dir,name),Time.realtimeSinceStartupAsDouble.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
        Transform Prompt=>ui.hud.safe.transform.Find("Interaction prompt");
        async Awaitable Pose(Vector3 feet,Vector3 target)
        {
            if(ui.Page!=UI.UiPage.None)ui.ClosePanel();
            diver.Teleport(feet);
            await Delay(.20f);
            await Aim(target);
        }
        async Awaitable Aim(Vector3 target)
        {
            look=target;
            diver.LookAtConsole(target);
            await Delay(.43f);
        }
        ShipConsole Station(ShipConsoleKind kind)=>ShipConsole.Stations.First(s=>s && s.kind==kind);
        static Vector3 Face(ShipConsole s)=>s.dispatchButton && s.dispatchButton.palmContact ? s.dispatchButton.palmContact.position :
            s.screenAnchor?s.screenAnchor.position:s.transform.position;
        async Awaitable FaceStation(ShipConsoleKind kind)
        {
            var s=Station(kind);
            var face=s.screenAnchor?s.screenAnchor:s.transform;
            await Pose(Face(s)-face.forward*1.52f-Vector3.up*.6f,Face(s));
        }
        Shot Observe(string name)
        {
            var prompt=Prompt;
            return new Shot{name=name,spatial=prompt.gameObject.activeInHierarchy,
                title=prompt.gameObject.activeInHierarchy?prompt.Find("Action").GetComponent<TMP_Text>().text:"",
                control=prompt.gameObject.activeInHierarchy?prompt.Find("Control").GetComponent<TMP_Text>().text:"",
                station=ui.PhysicalStation?ui.PhysicalStation.kind.ToString():ui.AimedPad?"airlock-"+ui.AimedPad.Id:ui.AimedCargoDispatch?"cage":"",
                interaction=ui.Context.Interaction.ToString(),phase=world.Airlock.Phase.ToString(),page=ui.Page.ToString(),
                oldPanel=ui.hud.prompts.gameObject.activeInHierarchy,inside=diver.IsInside,focused=Application.isFocused,owner=diver.OwnerId,
                width=Screen.width,height=Screen.height,drops=world.DroppedCount,hold=ui.CargoHoldProgress,
                presses=Station(ShipConsoleKind.Process).dispatchButton?.PressCount??0,feet=diver.transform.position,aim=look};
        }
        async Awaitable ShotOf(string name)
        {
            await Awaitable.EndOfFrameAsync();
            results.shots.Add(Observe(name));
            ScreenCapture.CaptureScreenshot(Path.Combine(dir,name+".png"));
            Save();
            await Awaitable.NextFrameAsync();
        }
        async Awaitable Cabin()
        {
            await FaceStation(ShipConsoleKind.Process);
            await ShotOf("process-locked");
            if(mode=="profile"){await Profile("hover");await Aim(eye.transform.position-eye.transform.forward*4);await Profile("hidden");await FaceStation(ShipConsoleKind.Process);await Profile("switching");return;}
            if(mode=="layout")
            {
                var layoutShot=Observe("layout");
                Check("full label at requested raster",layoutShot.spatial && !layoutShot.oldPanel && Screen.width==w && Screen.height==h);
                return;
            }
            world.PrepareInteractionReview();
            await Delay(.7f);
            await ShotOf("process-ready");
            Signal("record.ready");
            await Delay(.85f);
            var face=Face(Station(ShipConsoleKind.Process));
            var away=eye.transform.position+eye.transform.right*2.7f+eye.transform.forward;
            await Aim(away);
            await Delay(.5f);
            // Real camera sweep across the edge of the physical face.
            for(int i=0;i<52;i++)
            {
                float t=i/51f;
                diver.LookAtConsole(Vector3.Lerp(away,face,Mathf.SmoothStep(0,1,t)));
                await Awaitable.NextFrameAsync();
            }
            await Aim(face);await Delay(.65f);
            int presses=Station(ShipConsoleKind.Process).dispatchButton.PressCount;
            ui.QaClickReticle();
            await Delay(.75f);
            Check("physical process cap receives one press",Station(ShipConsoleKind.Process).dispatchButton.PressCount==presses+1);
            Check("processing starts in world",world.FishRoute.active);
            await ShotOf("process-running");
            await FaceStation(ShipConsoleKind.Feed);
            await ShotOf("feed-locked");
            await FaceStation(ShipConsoleKind.Reservoir);
            ui.QaPointAtMonitor();await Delay(.45f);
            await ShotOf("monitor");
            Check("monitor owns pointer and hides prompt",ui.Page==UI.UiPage.Terminal && !Prompt.gameObject.activeInHierarchy);
            await Aim(eye.transform.position-eye.transform.forward*3);
            await FaceStation(ShipConsoleKind.Process);
            await ShotOf("back-in-world");
            ui.ShowPage(UI.UiPage.Pause);await Delay(.2f);await ShotOf("paused");
            ui.ClosePanel();
            var pad=NereidAirlock.Active.GetPad(2);
            await Pose(pad.transform.position+Vector3.left*1.25f-Vector3.up*.6f,pad.transform.position);
            await ShotOf("pad-ready");
            bool hit=ui.AimedPad==pad;ui.QaClickReticle();await Delay(.4f);
            Check("pad press changes airlock phase",hit && world.Airlock.Busy);
            await ShotOf("pad-busy");
            await Pose(pad.transform.position+Vector3.left*4.4f-Vector3.up*.6f,pad.transform.position);
            await ShotOf("out-of-reach");
            Check("out of pad range",!ui.AimedPad);
            await Pose(pad.transform.position+Vector3.right*.8f-Vector3.up*.60f,pad.transform.position);
            var barrier=ui.PointerHit.collider;
            await ShotOf("behind-panel");
            Check("solid rear housing occludes pad",barrier && !ui.AimedPad && !Prompt.gameObject.activeInHierarchy);
        }

        async Awaitable Sea()
        {
            var center=world.container.position;
            var button=world.container.GetComponentInChildren<CargoDispatch>();
            var feet=center+new Vector3(3.33f,.19f,1.32f);
            await Pose(feet,button.transform.position);
            await ShotOf("cage-empty");
            world.PrepareInteractionCargo();
            await Delay(.5f);
            await ShotOf("cage-ready");
            Signal("record.ready");await Delay(1);
            ui.QaHoldCargo(.34f);await Delay(.19f);await ShotOf("hold-partial");await Delay(.52f);
            Check("cancelled hold leaves cargo in basket",ui.CargoHoldProgress==0 && world.Team.hoistPhase==HoistPhase.Loading);
            ui.QaHoldCargo(.98f);await Delay(.40f);await ShotOf("hold");await Delay(.86f);
            Check("completed hold dispatches cargo",world.Team.hoistPhase!=HoistPhase.Loading);
            await ShotOf("cage-departed");
            var water=center+new Vector3(4.5f,.2f,3.8f);
            await Pose(water,water+Vector3.forward*3);
            await DropAndAim(water);
            await ShotOf("item");
            var point=ui.Context.AimedDrop.position;
            var near=point-Vector3.forward*.49f-Vector3.up*.60f;
            await Pose(near,point);
            await Aim(eye.transform.position+Quaternion.AngleAxis(47,Vector3.up)*(point-eye.transform.position));
            await ShotOf("edge-item");
            await Pose(point-Vector3.forward*1.3f-Vector3.up*.53f,point);
            Check("real drop selected",ui.Context.Interaction==UI.UiInteraction.DroppedItem);
            if(ui.Context.Interaction==UI.UiInteraction.DroppedItem)ui.Context.Harpoon.RequestPickup(ui.Context.AimedDrop.id);
            await Delay(.65f);await ShotOf("picked-up");
            Check("item removed after pickup",ui.Context.Interaction!=UI.UiInteraction.DroppedItem);
        }
        async Awaitable DropAndAim(Vector3 at)
        {
            var tool=ui.Context.Harpoon;
            tool.SelectSlot(0);await Delay(.25f);
            if(!tool.RequestDropSelected())throw new InvalidOperationException("owned equipped item could not drop");
            await Wait(()=>world.DroppedCount>0,"item replicated");
            var item=world.DroppedAt(0);
            await Pose(item.position-Vector3.forward*1.3f-Vector3.up*.53f,item.position);
        }
        async Awaitable Extras()
        {
            world.PrepareInteractionExtras();
            var rack=world.InventionRackTransform;
            var feet=rack.position+rack.forward*1.77f+rack.right*.23f-Vector3.up*.65f;
            await Pose(feet,world.RackProductPosition("charge"));
            await ShotOf("vendor-locked");
            await Aim(world.RackProductPosition("trap"));
            await ShotOf("vendor-ready");
            Check("cabinet displays an available physical product",world.AimedVendor && world.AimedVendor.PromptAction==VendorAction.Ready);
            ui.QaClickReticle();
            await Delay(.7f);await ShotOf("vendor-issued");
            await FaceStation(ShipConsoleKind.Feed);
            await ShotOf("feed-ready");
            ui.QaClickReticle();await Delay(.8f);
            Check("feeding switch starts a feeding route",world.FishRoute.active && world.FishRoute.feeding);
            await ShotOf("feed-running");
            await FaceStation(ShipConsoleKind.SkillTree);
            ui.QaPointAtMonitor();await Delay(.4f);await ShotOf("skills-monitor");
            Check("upgrade monitor hides contextual prompt",ui.Page==UI.UiPage.SkillTree && !Prompt.gameObject.activeInHierarchy);
        }
        async Awaitable ReleaseHost()
        {
            await Wait(()=>DiverMotor.ServerDivers.Any(d=>d && !d.IsOwner),"release connected",65);
            var remote=DiverMotor.ServerDivers.First(d=>!d.IsOwner);
            var center=world.container.position+new Vector3(5,2.0f,5);
            remote.Teleport(center);
            await Delay(1.3f);
            var point=center+Vector3.up*.6f+remote.AimDirection*1.25f;
            world.RegisterDrop(DroppedItem.Gun(9240055,point,0));
            Signal("release-item");
            await Delay(9);
            bool picked=!Enumerable.Range(0,world.DroppedCount).Any(i=>world.DroppedAt(i).id==9240055);
            Check("release owner picked up staged ID",picked);
            while(world.DroppedCount>0)world.RemoveDrop(world.DroppedAt(0).id);
            Signal("release-removed");
            await Delay(5);
        }
        async Awaitable Crew()
        {
            bool host=mode=="coop-host";
            string shared=Directory.GetParent(dir).FullName;
            string Flag(string name)=>Path.Combine(shared,name);
            async Awaitable Sync(string name){File.WriteAllText(Flag(mode+name),"ok");await Wait(()=>File.Exists(Flag((host?"coop-peer":"coop-host")+name)),name,27);}
            await Wait(()=>ui.Context.Players.Count>=2,"two local players",60);
            var button=world.container.GetComponentInChildren<CargoDispatch>();
            Vector3 buttonFeet=world.container.position+new Vector3(3.33f,.19f,1.32f);
            await Sync("-online");
            await Delay(1.0f);
            if(ui.Page==UI.UiPage.Pause)ui.ClosePanel();
            if(host)
            {
                var other=DiverMotor.ServerDivers.First(x=>!x.IsOwner);
                other.Teleport(buttonFeet);
                await FaceStation(ShipConsoleKind.Process);
            }
            else {await Wait(()=>Vector3.Distance(diver.transform.position,buttonFeet)<.7f,"peer reached basket");await Aim(button.transform.position);}
            if(ui.Page==UI.UiPage.Pause)ui.ClosePanel();
            await Aim(host?Face(Station(ShipConsoleKind.Process)):button.transform.position);
            await ShotOf("different-target");await Sync("-different");
            if(host)
            {
                var point=buttonFeet+new Vector3(3.5f,.95f,2.1f);
                world.RegisterDrop(DroppedItem.Gun(9240055,point,0));
                var other=DiverMotor.ServerDivers.First(x=>!x.IsOwner);
                other.Teleport(point+Vector3.forward*1.52f-Vector3.up*.60f);
                await Pose(point-Vector3.forward*1.50f-Vector3.up*.60f,point);
            }
            await Wait(()=>world.DroppedCount>0,"shared item appears");
            var drop=world.DroppedAt(0);
            if(!host)await Wait(()=>Vector3.Distance(diver.transform.position,drop.position)<2.1f,"approach shared item");
            await Delay(.5f);if(ui.Page==UI.UiPage.Pause)ui.ClosePanel();
            await Aim(drop.position);await Delay(.55f);Signal("record.ready");await ShotOf("shared-item");await Delay(1.0f);await Sync("-aim");
            Check("both can select shared item",ui.Context.Interaction==UI.UiInteraction.DroppedItem && ui.Context.AimedDrop.id==drop.id);
            if(!host)ui.Context.Harpoon.RequestPickup(drop.id);
            await Delay(1.1f);await ShotOf("after-peer-pickup");await Sync("-picked");
            Check("original ID removed from replicated list",!Enumerable.Range(0,world.DroppedCount).Any(i=>world.DroppedAt(i).id==drop.id));
            Check("original ID no longer selectable",ui.Context.Interaction!=UI.UiInteraction.DroppedItem || ui.Context.AimedDrop.id!=drop.id);
            await Sync("-rescue");
            if(host)
            {
                var other=DiverMotor.ServerDivers.First(x=>!x.IsOwner);
                other.Teleport(diver.transform.position+Vector3.forward*1.6f);
                other.Trap();
                File.WriteAllText(Flag("trapped"),"ok");
            }
            await Wait(()=>File.Exists(Flag("trapped")),"trapped partner");
            if(host)
            {
                var other=DiverMotor.ServerDivers.First(x=>!x.IsOwner);
                await Aim(other.transform.position+Vector3.up*.45f);
                await ShotOf("rescue");
                Check("rescue uses real trapped player",ui.Context.RescueTarget==other);
                var binding=ui.Context.Rescue.RescueBinding;
                UnityEngine.InputSystem.InputActionRebindingExtensions.ApplyBindingOverride(binding,0,"<Keyboard>/v");
                await Delay(.3f);await ShotOf("rescue-binding");
                UnityEngine.InputSystem.InputActionRebindingExtensions.RemoveBindingOverride(binding,0);
            }
            await Sync("-binding");
            if(!host)
            {
                var session=ui.Context.Session;
                session.Disconnect();
                await Wait(()=>session.manager.IsOffline,"disconnected peer");
                await Delay(.35f);
                Check("disconnect clears previous prompt",!Prompt.gameObject.activeInHierarchy);
                session.JoinLocal();
                await Wait(()=>ui.Context.Connected,"peer rejoined",24);
                await Delay(.45f);
                diver=ui.Context.Player;eye=diver.GetComponentInChildren<Camera>();world=ui.Context.World;
                await ShotOf("rejoined");
            }
            await Sync("-rejoined");
        }
        async Awaitable Profile(string stage)
        {
            const int count=180;
            using var draw=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count");
            using var gc=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame");
            using var cpu=ProfilerRecorder.StartNew(ProfilerCategory.Scripts,"IGUI02.InteractionPrompt");
            var timing=new Timing{phase=stage,frameMs=new float[count],promptNs=new long[count],drawCalls=new long[count],gcFrame=new long[count]};
            await Delay(1.2f);
            UI.InteractionSample.Start();
            for(int i=0;i<count;i++)
            {
                if(stage=="switching" && i%10==0)
                    diver.LookAtConsole(Face(Station(i%20==0?ShipConsoleKind.Feed:ShipConsoleKind.Process)));
                await Awaitable.NextFrameAsync();
                timing.frameMs[i]=Time.unscaledDeltaTime*1000;
                timing.drawCalls[i]=draw.Valid?draw.LastValue:-1;
                timing.gcFrame[i]=gc.Valid?gc.LastValue:-1;
                timing.promptNs[i]=cpu.Valid?cpu.LastValue:-1;
            }
            UI.InteractionSample.Stop(out timing.measuredBytes,out timing.measuredCalls);
            File.WriteAllText(Path.Combine(dir,stage+".json"),JsonUtility.ToJson(timing));
        }
    }

    public sealed partial class RaidWorld
    {
        internal void PrepareInteractionExtras()
        {
            void Grant(SkillId id)
            {
                if(team.teamSkills.Contains(id))return;
                foreach(var required in SkillTreeDefinition.Dependencies(id))Grant(required);
                team.teamSkills.Add(id);
            }
            Grant(SkillTreeDefinition.Id(TechCatalog.Find("trap").Upgrade("unlock").Perk.Line,1));
            team.gamePhase=GameCyclePhase.Feeding;
            team.feedingStarted=false;
            team.feedingStartRemaining=progression.feeding.feedingStartSeconds;
            var specimen=FishActor.ServerSchool.First(f=>f && f.offering>0);
            for(int i=0;i<3;i++)
            {
                var fish=specimen.ToCargo(9241001+i);
                fish.destination=CatchDestination.Feed;
                team.Deposit(fish,progression);
            }
            Publish();
        }
        internal void PrepareInteractionReview()
        {
            StageCatchWorks(9240001,4);
            for(int i=0;i<4;i++)ChooseFishRoute(9240001+i,CatchDestination.Process);
            Publish();
        }
        internal void PrepareInteractionCargo()
        {
            team.LoadCargo(new CatchItem(9240091,2,1,1,1,1,species:"Needlefish"),progression);
            Publish();
        }
    }
}
namespace Raid.UI
{
    internal readonly struct InteractionSample : IDisposable
    {
        static bool active;static long bytes;static int calls;
        readonly long start;
        InteractionSample(long value){start=value;}
        internal static InteractionSample Measure()=>new(active?GC.GetAllocatedBytesForCurrentThread():0);
        public void Dispose(){if(active){bytes+=GC.GetAllocatedBytesForCurrentThread()-start;calls++;}}
        internal static void Start(){bytes=0;calls=0;active=true;}
        internal static void Stop(out long allocated,out int samples){active=false;allocated=bytes;samples=calls;}
    }
}
#endif
