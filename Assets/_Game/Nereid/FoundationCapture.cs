#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Raid.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Raid.Nereid
{
    // Opt-in Windows development-player comparison. Only the two owned diver viewpoints render evidence.
    internal sealed partial class FoundationCapture : MonoBehaviour
    {
        [Serializable] sealed class Set { public Mark[] cameras; }
        [Serializable] sealed class Mark { public string name, prop; public Vector3 feet, look; public bool shipLocal, benchmark; }
        [Serializable] sealed class View
        {
            public string id, error, specimen, encounterStage, quarry;
            public int owner, peer, samples, lines;
            public Vector3 eye, forward, predatorViewport, quarryViewport, peerViewport;
            public float fov, medianMs, p95Ms;
            public bool inside, helmet;
        }
        [Serializable] sealed class Report
        {
            public string status="running", phase, error, device, api, quality, scene;
            public int width,height; public float renderScale;
            public List<View> views=new();
        }
        readonly Report report=new();
        DiverMotor host, peer;
        Camera eye;
        RaidWorld world;
        FishActor subject;
        string folder, peerDir, marks;
        bool encounter;
        const float EyeHeight=.6f;
        static string Argument(string key)
        {
            var args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,key);
            return i>=0 && i+1<args.Length ? args[i+1]:null;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartCapture()
        {
            var path=Argument("-raid-foundation");
            if(path==null)return;
            if(Argument("-raid-save")==null)throw new InvalidOperationException("A disposable host save is required.");
            var driver=new GameObject("Visual Foundation capture").AddComponent<FoundationCapture>();
            driver.folder=Path.GetFullPath(path);
            driver.marks=Argument("-raid-foundation-marks");
            driver.encounter=Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-foundation-encounter")>=0;
            driver.peerDir=Path.Combine(driver.folder,"peer");
            Directory.CreateDirectory(Path.Combine(driver.folder,"no-hud"));
            driver.StartCoroutine(driver.Run());
        }
        void Write()=>File.WriteAllText(Path.Combine(folder,"foundation.json"),JsonUtility.ToJson(report,true));
        IEnumerator Run()
        {
            yield return Guard(Setup(),e=>report.error=e.ToString());
            if(report.error==null || report.error=="")
            {
                if(Argument("-raid-foundation-tour")!=null)yield return Guard(Tour(),e=>report.error=e.ToString());
                else if(encounter)yield return Guard(Film(),e=>report.error=e.ToString());
                else
                {
                    foreach(var mark in JsonUtility.FromJson<Set>(File.ReadAllText(marks)).cameras)
                    {
                        report.phase=mark.name; Write();
                        var view=new View{id=mark.name,owner=host.OwnerId,peer=peer.OwnerId};
                        yield return Guard(Shoot(mark,view),e=>view.error=e.Message);
                        report.views.Add(view); Write();
                    }
                }
            }
            report.status=!string.IsNullOrEmpty(report.error)?"failed":report.views.Any(v=>!string.IsNullOrEmpty(v.error))?"partial":"passed";
            Write();
        }
        static IEnumerator Guard(IEnumerator run,Action<Exception> fail)
        {
            var stack=new Stack<IEnumerator>(); stack.Push(run);
            while(stack.Count>0)
            {
                object instruction;
                try
                {
                    var top=stack.Peek();
                    if(!top.MoveNext()){stack.Pop(); continue;}
                    instruction=top.Current;
                    if(instruction is IEnumerator child){stack.Push(child); continue;}
                }
                catch(Exception e){fail(e);yield break;}
                yield return instruction;
            }
        }
        static IEnumerator Until(Func<bool> predicate,float seconds,string failure)
        {
            double end=Time.realtimeSinceStartupAsDouble+seconds;
            while(!predicate())
            {
                if(Time.realtimeSinceStartupAsDouble>end)throw new TimeoutException(failure);
                yield return null;
            }
        }
        IEnumerator Setup()
        {
            report.phase="Waiting for two connected owners"; Write();
            Application.runInBackground=true;
            yield return Until(()=>{
                world=RaidWorld.Instance; host=UiRoot.Instance?.Context.Player;
                peer=DiverMotor.ServerDivers.FirstOrDefault(d=>d && !d.IsOwner);
                return host && host.IsOwner && peer && world && world.IsServerInitialized && world.View!=null &&
                    File.Exists(Path.Combine(peerDir,"state.json")) && world.TravelRemaining==0;
            },100,report.phase);
            if(UiRoot.Instance.Page!=UiPage.None)UiRoot.Instance.ShowPage(UiPage.None);
            if(world.CurrentDepth!=1)world.StageArtDepth(1);
            yield return Until(()=>world.CurrentDepth==1 && !UiInputGate.Blocked,12,"First horizon HUD unavailable");
            eye=host.GetComponentInChildren<Camera>();
            host.GetComponent<HarpoonTool>().SelectSlot(0);
            QualitySettings.vSyncCount=0; Application.targetFrameRate=-1;
            report.width=Screen.width; report.height=Screen.height;
            report.scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            report.device=SystemInfo.graphicsDeviceName; report.api=SystemInfo.graphicsDeviceType.ToString();
            report.quality=QualitySettings.names[QualitySettings.GetQualityLevel()];
            if(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)report.renderScale=urp.renderScale;
            if(report.width!=1920 || report.height!=1080)throw new InvalidOperationException($"Expected 1920x1080, actual {report.width}x{report.height}");
        }
        IEnumerator AtMark(Vector3 feet,Vector3 look)
        {
            host.Teleport(feet);
            yield return null;
            host.LookAtConsole(look);
            yield return new WaitForSecondsRealtime(.7f);
        }
        Light Helmet()=>eye.transform.Find("Diver helmet inspection light")?.GetComponent<Light>();
        IEnumerator Shoot(Mark mark,View view)
        {
            var hull=NereidVessel.Active.transform;
            Vector3 feet=mark.shipLocal?hull.TransformPoint(mark.feet):mark.feet;
            Vector3 look=mark.shipLocal?hull.TransformPoint(mark.look):mark.look;
            if(host.IsDead || host.IsHelpless)throw new InvalidOperationException("Local diver incapacitated");
            if(mark.prop=="fishing" || mark.prop=="medium" || mark.prop=="crew-fishing")
            {
                bool heavy=mark.prop=="crew-fishing";
                string species=heavy?"Bristlefish":mark.prop=="medium"?"Sailray":"Needlefish";
                subject=FindObjectsByType<FishActor>().Where(f=>f.depthTier==1 && f.Mode==FishMode.Roam &&
                    f.SpeciesId==species && (!heavy || f.RequiresPartner))
                    .OrderBy(f=>(f.transform.position-look).sqrMagnitude).FirstOrDefault();
                if(!subject)throw new InvalidOperationException("Missing comparison species "+species);
                view.specimen=subject.SpeciesId;
                // Only these paired stills use the existing art mark. The encounter film never poses fauna.
                yield return AtMark(feet,look);
                var flank=Vector3.Cross(Vector3.up,look-eye.transform.position);
                subject.SetArtMark(look,Quaternion.LookRotation(flank,Vector3.up));
                Physics.SyncTransforms();
                // Let the presentation consume the replicated pose before exposing the frame.
                yield return new WaitForSecondsRealtime(.25f);
                if(!AimAtFish(subject))throw new InvalidOperationException("No first-hit ray to the marked "+species);
                if(mark.prop!="medium")
                {
                    yield return Hook(subject);
                    view.lines=subject.HookCount;
                }
                if(heavy)
                {
                    var facing=Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up).normalized;
                    peer.Teleport(host.transform.position-facing*.90f+eye.transform.right*.30f);
                    yield return new WaitForSecondsRealtime(.2f);
                    yield return PeerLook(subject.transform.position);
                    yield return Remote(new UiQaProbe.Request{action="fish_grip",number=5});
                    yield return Until(()=>peer.GetComponent<HarpoonTool>().AssistTarget==host && subject.HookCount>0,3,"Helper did not grip the active fisher");
                    yield return Remote(new UiQaProbe.Request{action="capture",value="V10.png"});
                    string source=Path.Combine(peerDir,"V10.png");
                    yield return Until(()=>File.Exists(source),5,"Remote owner did not write a frame");
                    File.Copy(source,Path.Combine(folder,"V10.png"),true);
                    view.owner=peer.OwnerId; view.eye=peer.transform.position+Vector3.up*EyeHeight; view.forward=peer.AimDirection;
                    view.fov=ReadPeer().actualFov;
                    yield return Remote(new UiQaProbe.Request{action="fish_grip",number=0});
                    host.GetComponent<HarpoonTool>().QaReleaseOwned();
                    yield break;
                }
            }
            else
            {
                if(mark.prop=="crew" || mark.prop=="crew-close")
                {
                    peer.Teleport(look);
                    yield return PeerLook(mark.prop=="crew-close"?feet+Vector3.up*.5f:look+Vector3.right*6);
                    look+=Vector3.up*EyeHeight;
                }
                yield return AtMark(feet,look);
            }
            if(mark.prop=="lamp-off" || mark.prop=="lamp-on")
                yield return ToggleHelmet(mark.prop=="lamp-on");
            if(mark.prop=="crew-close")yield return ToggleHelmet(true);
            if(mark.benchmark)yield return Measure(view);
            view.inside=host.IsInside; view.helmet=Helmet() && Helmet().enabled;
            view.fov=eye.fieldOfView; view.eye=eye.transform.position; view.forward=eye.transform.forward;
            UiQaProbe.CapturePeerCamera(Path.Combine(folder,mark.name+".png"),1920,true);
            if(mark.benchmark || mark.name=="V05" || mark.name=="V09")
                UiQaProbe.CapturePeerCamera(Path.Combine(folder,"no-hud",mark.name+".png"),1920,false);
            if(mark.prop=="fishing")host.GetComponent<HarpoonTool>().QaReleaseOwned();
        }
        IEnumerator Tour()
        {
            var route=JsonUtility.FromJson<Set>(File.ReadAllText(Argument("-raid-foundation-tour"))).cameras;
            if(route.Length<2)throw new InvalidOperationException("Tour requires a start and at least one destination.");
            yield return AtMark(route[0].feet,route[0].look);
            yield return ToggleHelmet(false);
            var listener=eye.GetComponentInChildren<AudioListener>();
            if(!listener || !listener.enabled)throw new InvalidOperationException("Missing active diver listener");
            var mix=listener.gameObject.AddComponent<FoundationListenerCapture>();
            mix.Begin(95);
            var recorder=FishingRecorder.Begin(Path.Combine(folder,"frames"),100,15,true);
            for(int i=0;i<route.Length;i++)
            {
                var mark=route[i];
                report.phase=mark.name;Write();
                float until=Time.unscaledTime+7;
                while(Vector3.Distance(host.transform.position,mark.feet)>3.05f && Time.unscaledTime<until)
                {
                    host.QaSwimToward(mark.feet,.10f);
                    yield return null;
                }
                if(mark.prop=="lamp-on" || mark.prop=="lamp-off")yield return ToggleHelmet(mark.prop=="lamp-on");
                float inspect=Time.unscaledTime+2.7f;
                while(Time.unscaledTime<inspect){Pan(mark.look);yield return null;}
                report.views.Add(new View{id=mark.name,owner=host.OwnerId,eye=eye.transform.position,forward=eye.transform.forward});
            }
            FishingRecorder.Stop();
            mix.Save(Path.Combine(folder,"listener.wav"));
            Destroy(mix);
            yield return Until(()=>recorder.Drained,8,"Tour video readback did not finish.");
        }
        IEnumerator ToggleHelmet(bool enabledState)
        {
            yield return Until(()=>Helmet()!=null && !host.IsInside,3,"Helmet unavailable underwater");
            if(Helmet().enabled!=enabledState)
            {
                var keyboard=Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.L));
                yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
            }
            yield return Until(()=>Helmet().enabled==enabledState,2,"L input did not toggle helmet lamp");
            yield return new WaitForSecondsRealtime(.45f);
        }
        bool AimAtFish(FishActor fish)
        {
            var surface=fish.ImpactSurface(false).GetComponent<MeshCollider>();
            if(!surface || !surface.enabled)return false;
            var bounds=surface.bounds;
            var origin=eye.transform.position;
            var mask=host.GetComponent<HarpoonTool>().tuning.hitMask;
            foreach(float along in new[]{0f,.36f,-.36f,.68f,-.68f})
            foreach(float height in new[]{0f,.33f,-.33f})
            {
                var target=bounds.center+new Vector3(bounds.extents.x*along,bounds.extents.y*height,bounds.extents.z*along);
                var axis=target-origin;
                if(!Physics.Raycast(origin,axis,out var hit,axis.magnitude+2,mask,QueryTriggerInteraction.Ignore) ||
                    hit.collider.GetComponentInParent<FishActor>()!=fish)continue;
                host.LookAtConsole(hit.point);
                return true;
            }
            return false;
        }
        IEnumerator Hook(FishActor fish)
        {
            var gun=host.GetComponent<HarpoonTool>(); double end=Time.realtimeSinceStartupAsDouble+5;
            while(Time.realtimeSinceStartupAsDouble<end && !gun.HookedFish && fish.Mode==FishMode.Roam)
            {
                if(AimAtFish(fish))
                {
                    yield return null;
                    gun.QaFireOwned();
                }
                yield return new WaitForSecondsRealtime(.12f);
            }
            yield return Until(()=>gun.HookedFish==fish,2,"Ordinary harpoon did not attach");
            yield return new WaitForSecondsRealtime(.18f);
        }
        IEnumerator Measure(View view)
        {
            var times=new List<float>(240);
            double end=Time.realtimeSinceStartupAsDouble+3;
            double prev=Time.realtimeSinceStartupAsDouble;
            do
            {
                yield return null;
                double now=Time.realtimeSinceStartupAsDouble;
                times.Add((float)((now-prev)*1000)); prev=now;
            }while(prev<end);
            times.Sort();view.samples=times.Count;
            view.medianMs=times[times.Count/2];view.p95Ms=times[Mathf.Min(times.Count-1,Mathf.FloorToInt(times.Count*.95f))];
        }
        IEnumerator PeerLook(Vector3 point)
        {
            Vector3 angles=Quaternion.LookRotation(point-(peer.transform.position+Vector3.up*EyeHeight)).eulerAngles;
            yield return Remote(new UiQaProbe.Request{action="view",number=angles.y,number2=Mathf.DeltaAngle(0,angles.x)});
        }
        UiQaProbe.Snapshot ReadPeer()
        {
            try{return JsonUtility.FromJson<UiQaProbe.Snapshot>(File.ReadAllText(Path.Combine(peerDir,"state.json")));}
            catch(IOException){return null;}
            catch(ArgumentException){return null;}
        }
        IEnumerator Remote(UiQaProbe.Request request)
        {
            string dest=Path.Combine(peerDir,"request.json");
            request.id=Guid.NewGuid().ToString("N");
            var temp=dest+"."+request.id;
            File.WriteAllText(temp,JsonUtility.ToJson(request));
            if(File.Exists(dest))File.Replace(temp,dest,null);else File.Move(temp,dest);
            UiQaProbe.Snapshot ack=null;
            yield return Until(()=>{ack=ReadPeer();return ack?.request==request.id;},10,"Timed out waiting for peer "+request.action);
            if(!string.IsNullOrEmpty(ack.error))throw new InvalidOperationException(ack.error);
        }
    }
}
#endif
