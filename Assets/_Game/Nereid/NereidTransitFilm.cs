#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    // Optional camera for recording the actual host simulation in a disposable QA session.
    // Track the displayed catch by CargoId throughout the hoist and both downstream routes.
    internal static class NereidTransitFilm
    {
        const long ProcessId = 20301, FeedId = 20302;
        public static IEnumerator Record(RaidWorld world, Camera playerCamera, string folder)
        {
            if (!world.IsServerInitialized) throw new InvalidOperationException("A local QA host is required.");
            var hull = NereidVessel.Active.transform;
            var shoal = UnityEngine.Object.FindAnyObjectByType<WetCargoShoal>();
            if (!shoal) throw new InvalidOperationException("The cage has no live catch presenter.");
            var camera = new GameObject("Transit inspection camera").AddComponent<Camera>();
            camera.CopyFrom(playerCamera);
            camera.enabled = false;
            camera.fieldOfView = 59;
            var target = RenderTexture.GetTemporary(960,540,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            camera.targetTexture = target;
            var image = new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            var request = new RenderPipeline.StandardRequest {destination=target};
            int previousRate = Time.captureFramerate;
            try
            {
                world.PrepareTransitFilm(ProcessId, FeedId);
                double timeout = Time.realtimeSinceStartupAsDouble + 8;
                while (!shoal.ModelFor(ProcessId) || !shoal.ModelFor(FeedId))
                {
                    if (Time.realtimeSinceStartupAsDouble >= timeout)
                        throw new TimeoutException("The client did not receive both staged catches.");
                    yield return null;
                }
                var first = shoal.ModelFor(ProcessId);
                var second = shoal.ModelFor(FeedId);
                Time.captureFramerate = 24;
                if (!world.StartFilmHoist()) throw new InvalidOperationException("Hoist rejected loaded catches.");
                int index = 0;
                for(int segment=0;segment<3;segment++)
                {
                    long id = segment == 2 ? FeedId : ProcessId;
                    Transform model = segment == 2 ? second : first;
                    if (segment > 0 && !world.StartFilmDispatch(id,segment==2))
                        throw new InvalidOperationException("Confirmed draft did not enter requested pipe.");
                    string name = new[]{"01-hoist-inlet","02-processing","03-feeding"}[segment];
                    string dir = Path.Combine(folder,name); Directory.CreateDirectory(dir);
                    bool review = Array.IndexOf(Environment.GetCommandLineArgs(), "-nereid-transit-stills") >= 0;
                    DiverMotor observer = review ? playerCamera.GetComponentInParent<DiverMotor>() : null;
                    if (observer && segment < 2)
                    {
                        Vector3 viewpoint = segment == 0
                            ? hull.InverseTransformPoint(model.position) + new Vector3(3.5f, 1.15f, -4.1f)
                            : new Vector3(-3.54f, .48f, -10.05f);
                        observer.Teleport(hull.TransformPoint(viewpoint));
                    }
                    bool captured = false;
                    int frame = 0;
                    float start = Time.time;
                    do
                    {
                        yield return null;
                        if (Time.time-start > 70) throw new TimeoutException(name);
                        if (model)
                        {
                            if (model != shoal.ModelFor(id)) throw new InvalidOperationException("Catch model changed during transit.");
                            Vector3 focus = model.position;
                            Vector3 offset = segment == 0 && world.Team.hoistPhase == HoistPhase.Raising
                                ? new Vector3(4.3f,1.5f,-4.2f) : new Vector3(1.4f,.55f,-1.4f);
                            Vector3 desired = focus + hull.TransformDirection(offset);
                            if (Physics.Linecast(focus,desired,out var obstruction,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                                obstruction.distance > .4f) desired = Vector3.MoveTowards(obstruction.point,focus,.16f);
                            camera.transform.position = frame == 0 ? desired : Vector3.Lerp(camera.transform.position,desired,1-Mathf.Exp(-Time.deltaTime*9));
                            camera.transform.LookAt(focus,Vector3.up);
                        }
                        if (observer && segment < 2 && !captured && model)
                        {
                            observer.LookAtConsole(model.position);
                            bool inView = segment == 0 ? world.Team.hoistPhase == HoistPhase.Raising && frame > 20
                                : world.FishRoute.elapsed > 6.48f;
                            if (inView)
                            {
                                UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder, segment == 0 ? "N26.png" : "N16.png"));
                                captured = true;
                            }
                        }
                        var old = RenderTexture.active;
                        try
                        {
                            RenderPipeline.SubmitRenderRequest(camera,request);
                            RenderTexture.active=target;
                            image.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
                            File.WriteAllBytes(Path.Combine(dir,frame.ToString("D5")+".jpg"),image.EncodeToJPG(87));
                        }
                        finally { RenderTexture.active=old; }
                        frame++; index++;
                    } while (segment==0 ? (world.Team.hoistPhase is HoistPhase.Raising or HoistPhase.Unloading) :
                        (world.FishRoute.active || world.Team.tank.Exists(x => x.id==id)));
                    if (observer && segment < 2 && !captured)
                        throw new InvalidOperationException("Missed the owned-camera capture for " + name);
                    if(segment==0 && (shoal.ModelFor(ProcessId)!=first || shoal.ModelFor(FeedId)!=second))
                        throw new InvalidOperationException("Unloading replaced a displayed fish.");
                    File.WriteAllText(Path.Combine(dir,"take.txt"),$"{frame} consecutive game frames at 24 fps");
                }
                Debug.Log($"[NEREID FILM] Recorded {index} frames for cargo {ProcessId} and {FeedId}.");
            }
            finally
            {
                Time.captureFramerate = previousRate; camera.targetTexture=null;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(image); UnityEngine.Object.Destroy(camera.gameObject);
            }
        }
    }
}

namespace Raid
{
    public sealed partial class RaidWorld
    {
        internal void PrepareTransitFilm(long first,long second)
        {
            if (!team.LoadCargo(new CatchItem(first,3,1,2,1,1,species:"Bristlefish"),progression) ||
                !team.LoadCargo(new CatchItem(second,2,1,3,1,1,species:"Needlefish"),progression))
                throw new InvalidOperationException("Film requires an empty working cage.");
            Publish();
        }
        internal bool StartFilmHoist() { bool ok=team.BeginHoist(progression); Publish(); return ok; }
        internal bool StartFilmDispatch(long id,bool feed)
        {
            var destination=feed ? CatchDestination.Feed : CatchDestination.Process;
            // Advance the disposable day's clock to its scheduled feeding window.
            // Dispatch itself still goes through the station's timing and stock rules.
            if (feed && team.gamePhase == GameCyclePhase.Day)
                TickAdaptiveFeeding(Mathf.Max(0, team.dayMaxTime - team.dayElapsed) + .1f);
            bool ok=ChooseFishRoute(id,destination) && CommitFishDispatch(destination);
            Publish(); return ok;
        }
    }
}
#endif
