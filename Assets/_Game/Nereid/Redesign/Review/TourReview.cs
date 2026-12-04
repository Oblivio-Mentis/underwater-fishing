#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using Raid.UI;

namespace Raid.Nereid
{
    internal sealed partial class TourReview
    {
        [Serializable] sealed class Report
        {
            public string status="starting",step="",error="",airlock="",reticle="",firstHit="";
            public int owner,rank,crew,frames;
            public bool server,monitorClicked,monitorServerSight,allAboard,allInOcean,allBackOnDeck,fill,drain;
            public float distance;
            public Vector3 local,goal;
        }
        readonly Report state=new();
        readonly string folder;
        readonly int expected;
        readonly bool lockOnly;
        DiverMotor owner;
        Camera camera;
        Transform hull;
        NereidAirlock chamber;
        RaidWorld world;
        StreamWriter trace;
        string ownerReport;
        double sampleAt,writeAt;
        Vector3 lastPosition;
        FishingRecorder recording;
        int[] crew;
        double Now=>Time.realtimeSinceStartupAsDouble;

        TourReview(string path,int peers,bool quick){folder=Path.GetFullPath(path);expected=peers;lockOnly=quick;}

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static async void Launch()
        {
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-nereid-tour");
            if(at<0 || at+1>=args.Length)return;
            int n=Array.IndexOf(args,"-nereid-tour-peers");
            int peers=n>=0 && n+1<args.Length && int.TryParse(args[n+1],out int count)?Mathf.Clamp(count,1,4):4;
            var tour=new TourReview(args[at+1],peers,Array.IndexOf(args,"-nereid-lock")>=0);
            await tour.Run();
        }

        async Awaitable Run()
        {
            bool server=Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-client")<0;
            Directory.CreateDirectory(folder);
            try
            {
                Application.runInBackground=true;
                double deadline=Now+100;
                while(!UiRoot.Instance || !UiRoot.Instance.Context.Player || !RaidWorld.Instance || !RaidWorld.Instance.NetworkObject ||
                    !RaidWorld.Instance.IsClientInitialized || !NereidVessel.Active || !NereidAirlock.Active ||
                    !UiRoot.Instance.Context.Player.IsOwner || RaidWorld.Instance.TravelRemaining>0 || UiInputGate.WorldLoading ||
                    !ProceduralReef.Active || !ProceduralReef.Active.TryGetComponent<NereidReef>(out var reef) ||
                    !reef.CollisionReady(RaidWorld.Instance.CurrentDepth))
                {if(Now>deadline)throw new TimeoutException("Owned camera and NEREID vessel never became ready.");await Awaitable.NextFrameAsync();}
                owner=UiRoot.Instance.Context.Player; world=RaidWorld.Instance;camera=owner.GetComponentInChildren<Camera>();
                server=world.IsServerInitialized;hull=NereidVessel.Active.transform;chamber=NereidAirlock.Active;
                state.owner=owner.OwnerId;state.server=server;state.crew=expected;
                ownerReport=Path.Combine(folder,server?"host.json":"peer-"+state.owner+".json");
                trace=new StreamWriter(Path.Combine(folder,server?"host.csv":"peer-"+state.owner+".csv")){AutoFlush=true};
                trace.WriteLine("time,step,worldX,worldY,worldZ,localX,localY,localZ,walking,inside,oxygen,water,inner,outer,reticle,firstHit");
                lastPosition=owner.transform.position;state.status="running";Step("Wait for crew");
                if(server)
                {
                    if(File.Exists(Mark("start")))throw new IOException("Tour output already contains a start marker. Use a fresh directory.");
                    await Until(()=>DiverMotor.ServerDivers.Count==expected,100);
                    crew=DiverMotor.ServerDivers.Where(v=>v).OrderBy(v=>v==owner?0:1).ThenBy(v=>v.OwnerId).Select(v=>v.OwnerId).ToArray();
                    for(int i=0;i<crew.Length;i++)
                    {
                        var diver=DiverMotor.ServerDivers.Find(v=>v && v.OwnerId==crew[i]);
                        var feet=i==0?new Vector3(3.26f,.52f,-4.80f):new Vector3(-i*.92f,.52f,-7.16f);
                        diver.Teleport(hull.TransformPoint(feet));
                        File.WriteAllText(Mark("seat-"+crew[i]),i.ToString(CultureInfo.InvariantCulture));
                    }
                    Signal("start");
                }
                else await Until(()=>File.Exists(Mark("start")) && File.Exists(Mark("seat-"+state.owner)),110);
                state.rank=int.Parse(File.ReadAllText(Mark("seat-"+state.owner)),CultureInfo.InvariantCulture);
                await Pause(.65f);
                state.distance=0;lastPosition=owner.transform.position;
                if(server)
                {
                    int fps = Array.IndexOf(Environment.GetCommandLineArgs(), "-nereid-art-pairs") >= 0 ? 18 : 8;
                    recording=FishingRecorder.Begin(Path.Combine(folder,"first-person"),300,fps,true);
                    bool stairsOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-nereid-stairs") >= 0;
                    if(stairsOnly && expected != 1) throw new InvalidOperationException("The focused stair survey requires one host.");
                    if(stairsOnly)
                    {
                        await ViaHall();
                        await Walk("Centre of research entrance",2.20f,-12);
                        await Walk("Back to service passage",0,-12);
                        await Walk("Centre of mill entrance",-2.20f,-12);
                        await Walk("Traverse between both mill presses",-5.10f,-12);
                        await Walk("Back to service passage",0,-12);
                        await VisitBridge();
                    }
                    else if(!lockOnly)await Rooms();
                    else
                    {
                        await ViaHall();
                        await Walk("Main hall stair approach",.78f,-14.13f);
                        await VisitBridge();
                    }
                    // Guests traverse the central aisle one at a time. Keep the host off their goals.
                    if(!stairsOnly)
                    {
                        await Walk("Stand clear for the boarding watch",-.85f,-12.70f);
                        await LockHost();
                    }
                }
                else await LockPeer();
                state.status="passed";Step("Complete");
            }
            catch(Exception e)
            {
                state.status="failed";state.error=e.ToString();Debug.LogError("[NEREID Tour] "+state.step+" "+e);
                File.WriteAllText(Mark("failed-"+state.owner),state.step+" "+e.Message);
                if(server && camera && SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                    UiQaProbe.CapturePeerCamera(Path.Combine(folder,"blocked.png"),960);
            }
            finally
            {
                if(owner)owner.TourDrive(Vector3.zero,owner.transform.position+owner.transform.forward*4);
                if(recording)
                {
                    FishingRecorder.Stop();
                    double limit=Now+4;
                    while(!recording.Drained && Now<limit)await Awaitable.NextFrameAsync();
                    state.frames=recording.Frames;
                    if(state.frames<2 && state.status=="passed"){state.status="failed";state.error="The host recorder captured fewer than two frames.";}
                }
                if(ownerReport==null)ownerReport=Path.Combine(folder,server?"host.json":"client-boot-"+System.Diagnostics.Process.GetCurrentProcess().Id+".json");
                Save();trace?.Dispose();
                if(server)Signal("finish");
                if(!Application.isEditor)Application.Quit(state.status=="passed"?0:1);
            }
        }

        string Mark(string id)=>Path.Combine(folder,id+".tour");
        void Signal(string id)=>File.WriteAllText(Mark(id),"1");
        void Step(string value){state.step=value;Save();}
        void Save(){if(ownerReport!=null)File.WriteAllText(ownerReport,JsonUtility.ToJson(state,true));}
        public override string ToString()=>state.step+" at "+state.local+" toward "+state.goal+" first hit "+state.firstHit;
        async Awaitable Tick()
        {
            await Awaitable.NextFrameAsync();
            if(!owner || owner.IsDead)throw new InvalidOperationException("Owned diver was lost at "+state.step);
            var pos=owner.transform.position;
            state.distance+=Vector3.Distance(lastPosition,pos);lastPosition=pos;
            state.local=hull.InverseTransformPoint(pos);state.airlock=world.Airlock.Phase.ToString();
            if(Now>=sampleAt)
            {
                sampleAt=Now+.18;
                var ray=camera.ViewportPointToRay(new Vector3(.5f,.5f));
                state.firstHit=Physics.Raycast(ray,out var h,4f,~0,QueryTriggerInteraction.Ignore)?h.collider.name:"";
                state.reticle=UiRoot.Instance.ReticleControl;
                var l=state.local;var a=world.Airlock;
                trace?.WriteLine(FormattableString.Invariant($"{Now:F3},{state.step},{pos.x:F2},{pos.y:F2},{pos.z:F2},{l.x:F2},{l.y:F2},{l.z:F2},{owner.IsWalking},{owner.IsInside},{owner.Oxygen:F1},{a.Water:F3},{a.Inner:F3},{a.Outer:F3},{state.reticle},{state.firstHit.Replace(',',' ')}"));
                if(world.Airlock.Phase==AirlockPhase.Flooding && a.Water>.10f && a.Water<.9f && a.Inner<.01f && a.Outer<.01f)state.fill=true;
                if(world.Airlock.Phase==AirlockPhase.Draining && a.Water>.10f && a.Water<.9f && a.Inner<.01f && a.Outer<.01f)state.drain=true;
                if(Now>=writeAt)
                {
                    writeAt=Now+1;Save();
                    var failure=Directory.GetFiles(folder,"failed-*.tour");
                    if(failure.Length>0)throw new InvalidOperationException("Peer failure: "+File.ReadAllText(failure[0]));
                    if(recording && !recording.Recording)throw new TimeoutException("Continuous first-person recorder expired during "+state.step);
                }
            }
        }
        async Awaitable Until(Func<bool> condition,float seconds)
        {
            double deadline=Now+seconds;
            while(!condition())
            {if(Now>deadline)throw new TimeoutException(ToString());await Tick();}
        }
        async Awaitable Pause(float seconds)
        {
            double end=Now+seconds;
            while(Now<end)await Tick();
        }
        async Awaitable Look(string id,Vector3 at,float seconds=1)
        {
            Step(id);double end=Now+seconds;
            while(Now<end){owner.TourDrive(Vector3.zero,at);await Tick();}
        }
        async Awaitable Walk(string id,float x,float z,float y=.52f)
            =>await Move(id,hull.TransformPoint(new Vector3(x,y,z)));
        async Awaitable LockMove(string id,float x,float z,float y=.95f)
            =>await Move(id,chamber.transform.TransformPoint(new Vector3(x,y,z)));
        async Awaitable Move(string id,Vector3 target)
        {
            Step(id);state.goal=hull.InverseTransformPoint(target);
            double deadline=Now+Mathf.Max(16,Vector3.Distance(owner.transform.position,target)*1.25f+6);
            float best=float.MaxValue;double progressing=Now;
            while(true)
            {
                var d=target-owner.transform.position;
                if(owner.IsWalking)d.y=0;
                float distance=d.magnitude;
                if(distance<.24f)break;
                if(distance<best-.09f){best=distance;progressing=Now;}
                if(Now>deadline || Now-progressing>6)throw new TimeoutException(ToString()+" gap "+distance.ToString("F2"));
                var dir=d.normalized;
                var speed=Mathf.Clamp(distance*.8f,.25f,1);
                var focus=camera.transform.position+dir*7;
                owner.TourDrive(dir*speed,focus);
                await Tick();
            }
            owner.TourDrive(Vector3.zero,camera.transform.position+camera.transform.forward*5);
        }

        async Awaitable ViaHall()
        {
            await Walk("Tank aft walkway",3.27f,-7.08f);
            await Walk("Hall center crossover",0,-7.08f);
            await Walk("Through main pressure arch",0,-9.72f);
            await Walk("At the paired service rooms",0,-12.00f);
        }

        async Awaitable Rooms()
        {
            await Look("See graft restraints",hull.TransformPoint(new(0,1.8f,7.77f)),1.7f);
            await Look("Observe tank and feeding junction",hull.TransformPoint(new(-.48f,-1.0f,-1.6f)),1.1f);
            await ViaHall();
            await Walk("Workshop glass door",2.17f,-12.00f);
            var station=ShipConsole.Stations.First(s=>s && s.kind==ShipConsoleKind.SkillTree);
            var face=station.screenAnchor;
            await Move("At physical skills monitor",face.position-face.forward*1.83f-Vector3.up*.60f);
            await Look("Resolve skills monitor through reticle",face.position,.55f);
            double deadline=Now+4;
            while(ShipConsole.ResolveSight(owner,camera)!=station || !UiRoot.Instance.QaPointAtMonitor() ||
                UiRoot.Instance.Page!=UiPage.SkillTree || !ShipConsole.CanUseKind(owner,ShipConsoleKind.SkillTree))
            {if(Now>deadline)throw new InvalidOperationException("Physical or server monitor sight failed. "+this);owner.TourDrive(Vector3.zero,face.position);await Tick();}
            state.monitorServerSight=true;
            var tree=UiRoot.Instance.skills;
            foreach (var step in new[]{"Open personal upgrades","Open harpoon branch"})
            {
                var button=tree.categories[0].button;
                await Look(step,UiQaProbe.ReticleTarget(button),.65f);
                if(!UiRoot.Instance.QaClickReticle())throw new InvalidOperationException(step+" through monitor reticle failed. "+this);
                await Until(()=>tree.hubBack.gameObject.activeInHierarchy || tree.branchPage.gameObject.activeInHierarchy,3);
            }
            await Until(()=>tree.branchPage.gameObject.activeInHierarchy && tree.graph.GetComponentInChildren<UiSkillNodeView>(),3);
            state.monitorClicked=true;
            UiQaProbe.CapturePeerCamera(Path.Combine(folder,"physical-monitor.png"),960);
            await Walk("Leave workshop through same door",2.05f,-12.00f);
            await Walk("Service corridor",0,-12.00f);
            await Walk("Enter mill door",-2.17f,-12.00f);
            await Walk("Mill visitor aisle",-2.60f,-12.00f);
            await Walk("Between production pairs",-5.10f,-12);
            await Look("Four cutter lanes",hull.TransformPoint(new(-4.42f,.96f,-14.28f)),1.3f);
            await Walk("Clear milling cassette",-2.60f,-12.00f);
            await Walk("Leave mill",-2.10f,-12.00f);
            await Walk("Main service land",0,-12.00f);
            await Walk("Equipment approach",0,-14.55f);
            await Walk("Equipment door",0,-16.95f);
            await Look("Vending and expedition equipment",hull.TransformPoint(new(-2.34f,1.10f,-24.22f)),1.0f);

            await VisitBridge();
        }

        async Awaitable StairPhoto(string name, Vector3 focus)
        {
            var at=hull.TransformPoint(focus);
            double deadline=Now+3;
            Step(name);
            while(Vector3.Angle(camera.transform.forward,at-camera.transform.position)>6f)
            {
                if(Now>deadline) throw new TimeoutException("Camera did not finish turning at "+name);
                owner.TourDrive(Vector3.zero,at);
                await Tick();
            }
            await Look(name,at,.20f);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                UiQaProbe.CapturePeerCamera(Path.Combine(folder, name+".png"),1280);
        }

        async Awaitable VisitBridge()
        {
            await Walk("Through engineering bulkhead",0,-16.98f);
            await StairPhoto("01 - Engineering entrance",new(-2.35f,.33f,-18.04f));
            await Walk("Side service walk entrance",-3.55f,-16.98f);
            await Walk("Follow the wall beyond the whole flight",-3.55f,-24.28f);
            await StairPhoto("Port side service walk",new(-3.55f,.72f,-17.05f));
            await Walk("Return along the port wall",-3.55f,-16.98f);
            if (hull.InverseTransformPoint(owner.transform.position).y>1f)
                throw new InvalidOperationException("The level side walk rose onto the stair.");
            await Walk("Bottom landing",-2.35f,-16.98f);
            await StairPhoto("02 - Lower landing",new(-2.35f,3.80f,-23.35f));
            await Walk("Companionway foot",-2.35f,-17.65f);
            await Walk("Climb to middle of stairs",-2.35f,-21.30f,2.95f);
            await StairPhoto("03 - Stairwell headroom",new(-2.35f,5.56f,-25.40f));
            await Walk("Climb bridge stairs",-2.35f,-25.06f,5.32f);
            if(state.local.y<4.65f)throw new InvalidOperationException("Bridge stair did not gain deck height. "+this);
            await Walk("Bridge landing",-2.35f,-26.05f,5.32f);
            await Look("Panoramic navigation watch",hull.TransformPoint(new(.25f,6.19f,-35)),1.55f);
            await StairPhoto("04 - Return from bridge",new(-2.35f,3.00f,-21.40f));
            await Walk("Stair return",-2.35f,-24.92f,5.32f);
            await Walk("Descend companionway",-2.35f,-17.64f);
            if (hull.InverseTransformPoint(owner.transform.position).y>1f)
                throw new InvalidOperationException("Descended stair never reached engineering deck. "+this);
            await Walk("Turn on bottom landing",-2.35f,-16.98f);
            await Walk("Return through engineering bulkhead",0,-16.98f);
            await Walk("Cross to starboard side of hall",.77f,-14.12f);
        }
    }
}
#endif
