#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using Raid.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Raid.Vfx
{
    // A controlled material inspection against the live First Horizon art. Positions only the local QA diver.
    static partial class WaterBubbleStudy
    {
        [Serializable] class Station { public string name; public Vector3 feet,look; public bool lampOff; }
        [Serializable] class Route { public Station[] stations; }
        [Serializable] class Plate
        {
            public string station,shot;
            public Vector3 eye,forward,source,push;
            public int burst,large;
            public float distance,age;
            public bool helmet;
            public int frame;
        }
        [Serializable] class Study { public string status,error; public List<Plate> plates=new(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static async void Begin()
        {
            var args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-raid-water-study");
            bool refraction=false;
            if(index<0){index=Array.IndexOf(args,"-raid-wake-study");refraction=true;}
            bool flow=false;
            if(index<0){index=Array.IndexOf(args,"-raid-flow-study");flow=true;}
            if(index<0 || index+2>=args.Length)return;
            string output=Path.GetFullPath(args[index+1]);
            Directory.CreateDirectory(output);
            var study=new Study();
            try
            {
                var marks=JsonUtility.FromJson<Route>(File.ReadAllText(args[index+2]));
                if(marks?.stations==null || marks.stations.Length==0)throw new ArgumentException("Missing water study stations");
                float deadline=Time.realtimeSinceStartup+55;
                while(!UiRoot.Instance || !UiRoot.Instance.Context.Player || !RaidWorld.Instance || !RaidWorld.Instance.IsServerInitialized || RaidWorld.Instance.CurrentDepth!=1)
                {
                    if(Time.realtimeSinceStartup>deadline)throw new TimeoutException("The owned First Horizon diver is unavailable");
                    await Awaitable.NextFrameAsync();
                }
                var diver=UiRoot.Instance.Context.Player;
                if(UiRoot.Instance.Page!=UiPage.None)UiRoot.Instance.ShowPage(UiPage.None);
                var camera=diver.GetComponentInChildren<Camera>();
                diver.GetComponent<HarpoonTool>().SelectSlot(1);
                foreach(var mark in marks.stations)
                {
                    diver.Teleport(mark.feet);
                    await Awaitable.WaitForSecondsAsync(.3f);
                    diver.LookAtConsole(mark.look);
                    await Awaitable.WaitForSecondsAsync(.25f);
                    var lamp=camera.transform.Find("Diver helmet inspection light")?.GetComponent<Light>();
                    if(lamp && lamp.enabled==mark.lampOff)
                    {
                        var keyboard=Keyboard.current??InputSystem.AddDevice<Keyboard>();
                        InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.L));
                        await Awaitable.NextFrameAsync();
                        InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                        await Awaitable.WaitForSecondsAsync(.4f);
                        if(lamp.enabled==mark.lampOff)throw new InvalidOperationException("The owned lamp did not toggle at "+mark.name);
                    }
                    if(flow){await Flow(mark,camera,output,study,LampEnabled());continue;}
                    if(refraction){await Wake(mark);continue;}
                    await Shoot(mark,"distance",3.2f);
                    await Awaitable.WaitForSecondsAsync(2.45f);
                    await Shoot(mark,"detail",.88f);
                }
                study.status="passed";

                bool LampEnabled()=>camera.transform.Find("Diver helmet inspection light")?.GetComponent<Light>()?.enabled==true;

                async Awaitable Wake(Station mark)
                {
                    // A single controlled stroke at a normal angling distance. All RGB particle systems are
                    // hidden for both optical exposures. The only variable within a pair is the wake renderer.
                    string stem=Path.Combine(output,mark.name);
                    Transform eye=camera.transform;
                    var source=eye.position+(eye.forward-eye.right*.07f+eye.up*.06f)*2.6f;
                    if(!WaterFx.WaterAt(source))throw new InvalidOperationException("Wake source is dry at "+mark.name);
                    FishingWake.Emit(source,(eye.right*.85f+eye.up*.21f).normalized,eye.forward,.65f,1.05f,.14f,.85f,true);
                    double birth=Time.timeAsDouble;
                    while(Time.timeAsDouble-birth<.17)await Awaitable.NextFrameAsync();
                    var hidden=new List<ParticleSystemRenderer>();
                    var pool=UnityEngine.Object.FindAnyObjectByType<WaterFx>();
                    if(pool)foreach(var renderer in pool.GetComponentsInChildren<ParticleSystemRenderer>())
                        if(renderer.enabled){renderer.enabled=false;hidden.Add(renderer);}
                    bool previous=FishingWake.VisibleForStudy;
                    bool previousFlow=FishingWake.FlowForStudy,previousOptics=FishingWake.RefractionForStudy;
                    try
                    {
                        FishingWake.FlowForStudy=false;
                        FishingWake.RefractionForStudy=true;
                        FishingWake.VisibleForStudy=false;
                        UiQaProbe.CapturePeerCamera(stem+"-off.png",1920,false);
                        // Warm-up render and in-frame control expose any variation caused by two camera submissions.
                        UiQaProbe.CapturePeerCamera(stem+"-off-control.png",1920,false);
                        FishingWake.VisibleForStudy=true;
                        UiQaProbe.CapturePeerCamera(stem+"-peak.png",1920,false);
                        study.plates.Add(new Plate{station=mark.name,shot="refraction only",eye=eye.position,forward=eye.forward,
                            source=source,distance=Vector3.Distance(source,eye.position),age=(float)(Time.timeAsDouble-birth),frame=Time.frameCount,helmet=LampEnabled()});
                    }
                    finally
                    {
                        FishingWake.VisibleForStudy=previous;
                        FishingWake.FlowForStudy=previousFlow;FishingWake.RefractionForStudy=previousOptics;
                        foreach(var renderer in hidden)renderer.enabled=true;
                    }
                }

                async Awaitable Shoot(Station mark,string shot,float distance)
                {
                    string stem=Path.Combine(output,mark.name+"-"+shot);
                    var view=camera.transform;
                    Vector3 source=view.position+(view.forward-view.right*.09f+view.up*.045f)*distance;
                    var plate=new Plate{station=mark.name,shot=shot,eye=view.position,forward=view.forward,source=source,distance=Vector3.Distance(source,view.position)};
                    if(!WaterFx.WaterAt(source))throw new InvalidOperationException("Sample source is dry at "+mark.name);
                    UiQaProbe.CapturePeerCamera(stem+"-before.png",1920,false);
                    Vector3 kick=(view.right*.27f+view.up*.64f+view.forward*.17f).normalized;
                    void Observe(WaterFxKind kind,Vector3 at,int count)
                    {
                        if((at-source).sqrMagnitude>.035f)return;
                        if(kind==WaterFxKind.BubbleBurst)plate.burst+=count;
                        if(kind==WaterFxKind.LargeBubbles)plate.large+=count;
                    }
                    WaterFx.Emitted+=Observe;
                    try
                    {
                        WaterFx.Emit(WaterFxKind.BubbleBurst,source,kick,sourceRadius:.07f,fishing:new FishingWaterStyle{count=14,priority=true});
                        WaterFx.Emit(WaterFxKind.LargeBubbles,source+view.right*.095f,kick,fishing:new FishingWaterStyle{count=2,priority=true});
                    }
                    finally {WaterFx.Emitted-=Observe;}
                    double at=Time.timeAsDouble;
                    while(Time.timeAsDouble-at<.145)await Awaitable.NextFrameAsync();
                    plate.age=(float)(Time.timeAsDouble-at);
                    if(plate.burst!=14 || plate.large!=2)throw new InvalidOperationException("Incomplete inspection impulse at "+mark.name);
                    UiQaProbe.CapturePeerCamera(stem+"-on.png",1920,false);
                    // Capture the same simulation instant without the two air families. Isolates their optical
                    // contribution from moving kelp, animals, caustics and camera sway in a before/after difference.
                    var pool=UnityEngine.Object.FindAnyObjectByType<WaterFx>();
                    var hidden=new List<ParticleSystemRenderer>();
                    foreach(var renderer in pool.GetComponentsInChildren<ParticleSystemRenderer>())
                        if(renderer.enabled && renderer.sharedMaterial && renderer.sharedMaterial.GetFloat("_Shape")<.5f)
                        { hidden.Add(renderer);renderer.enabled=false; }
                    try {UiQaProbe.CapturePeerCamera(stem+"-no-air.png",1920,false);}
                    finally {foreach(var renderer in hidden)renderer.enabled=true;}
                    plate.frame=Time.frameCount;
                    plate.helmet=LampEnabled();
                    study.plates.Add(plate);
                }
            }
            catch(Exception ex){study.status="failed";study.error=ex.ToString();}
            File.WriteAllText(Path.Combine(output,flow?"flow-study.json":refraction?"wake-study.json":"bubble-study.json"),JsonUtility.ToJson(study,true));
            Debug.Log("[WaterBubbleStudy] "+study.status+" "+study.error);
            if(!Application.isEditor)Application.Quit(study.status=="passed"?0:1);
        }
    }
}
#endif
