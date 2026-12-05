#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using Raid.Factory;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid.Editor
{
    // Capture only. Purchases, repairs, fish and timings come from the normal live campaign.
    [DefaultExecutionOrder(1100)]
    public sealed class ProcessorEvidence : MonoBehaviour
    {
        const int Fps = 8;
        readonly Queue<byte[]> priorFrames = new();
        string folder, repairClip;
        int previous = -1, repairFrame, parallelFrame;
        float nextFrame;
        Camera eye;
        RenderTexture target;
        Texture2D pixels;
        FactoryVisuals mill;
        WetCargoShoal shoal;
        bool pipesCaptured;
        int pipeFrames;
        float nextPipeCapture;
        readonly RenderPipeline.StandardRequest request = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void FromArguments()
        {
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-raid-process-evidence");
            if (at >= 0 && at + 1 < args.Length) StartCapture(args[at + 1]);
        }

        public static void StartCapture(string outputDirectory)
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Start the host or join a campaign first.");
            var recorder = FindAnyObjectByType<ProcessorEvidence>();
            if (recorder) throw new InvalidOperationException("A workshop recorder is already running.");
            recorder = new GameObject("Workshop acceptance camera").AddComponent<ProcessorEvidence>();
            DontDestroyOnLoad(recorder.gameObject);
            recorder.folder = Path.GetFullPath(outputDirectory);
            Directory.CreateDirectory(recorder.folder);
        }

        void LateUpdate()
        {
            if (Time.unscaledTime < nextFrame || folder == null) return;
            nextFrame = Time.unscaledTime + 1f/Fps;
            var world = RaidWorld.Instance;
            if (!world || !world.IsClientInitialized || world.View == null) return;
            if (!mill) mill = FindAnyObjectByType<FactoryVisuals>();
            if (!mill || mill.processingLanes.Length != TeamProgress.ProcessorCount) return;
            if (!eye && !CreateCamera()) return;
            if (pipeFrames < 5 && Time.unscaledTime >= nextPipeCapture) CaptureParallelPipes(world);
            int repaired = world.View.WorkingProcessorLanes;
            bool increased = previous > 0 && repaired > previous;
            int cutting = 0;
            for (int i=0; i<repaired; i++)
                if (world.ProcessorLane(i).stage == ProcessorStage.Processing) cutting++;
            if (previous == repaired && repaired == TeamProgress.ProcessorCount &&
                repairClip == null && (parallelFrame >= Fps * 4 || cutting < 2))
            {
                if (pipesCaptured && parallelFrame >= Fps * 4) Destroy(gameObject);
                return;
            }

            // Frames are kept in chronological order across a real purchase.
            RenderPipeline.SubmitRenderRequest(eye, request);
            var priorTarget = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
                pixels.Apply(false);
            }
            finally { RenderTexture.active = priorTarget; }
            byte[] frame = pixels.EncodeToJPG(90);
            if (repaired != previous)
            {
                File.WriteAllBytes(Path.Combine(folder,$"workshop-{repaired}.png"),pixels.EncodeToPNG());
                if (increased)
                {
                    repairClip = Path.Combine(folder,$"repair-{previous}-to-{repaired}");
                    Directory.CreateDirectory(repairClip);
                    repairFrame = 0;
                    foreach (var before in priorFrames) WriteFrame(repairClip,repairFrame++,before);
                }
                previous = repaired;
            }
            if (repairClip != null)
            {
                WriteFrame(repairClip,repairFrame++,frame);
                if (repairFrame >= Fps * 2) repairClip = null;
            }
            if (cutting >= 2 && parallelFrame < Fps * 4)
            {
                string parallel = Path.Combine(folder,"parallel-work");
                if (parallelFrame == 0) Directory.CreateDirectory(parallel);
                WriteFrame(parallel,parallelFrame++,frame);
            }
            priorFrames.Enqueue(frame);
            if (priorFrames.Count > Fps/2) priorFrames.Dequeue();
            if (pipesCaptured && repaired == TeamProgress.ProcessorCount && parallelFrame >= Fps * 4 && repairClip == null)
                Destroy(gameObject);
        }

        void CaptureParallelPipes(RaidWorld world)
        {
            var feeding = world.FeedingRoute;
            if (!feeding.active || !mill.processRoute || !mill.feedRoute) return;
            if (!shoal) shoal = FindAnyObjectByType<WetCargoShoal>();
            if (!shoal) return;
            for (int lane=0; lane<TeamProgress.ProcessorCount; lane++)
            {
                var job = world.ProcessorLane(lane);
                float processAge = job.progress * FishFlow.DeliverySeconds;
                if (job.stage != ProcessorStage.Transport || !InsideBore(processAge,FishFlow.ProcessOutlet)) continue;
                var processFish = shoal.ModelFor(job.fishId);
                if (!processFish || !processFish.gameObject.activeInHierarchy) continue;
                for (int i=feeding.completed; i<feeding.total; i++)
                {
                    float age = feeding.elapsed - FishFlow.LaunchAt(i);
                    if (!InsideBore(age,FishFlow.FeedOutlet)) continue;
                    long feedId = world.ActiveRouteId(i);
                    var feedFish = shoal.ModelFor(feedId);
                    if (!feedFish || !feedFish.gameObject.activeInHierarchy || feedId == job.fishId) continue;
                    var pair = new Texture2D(target.width*2,target.height,TextureFormat.RGB24,false);
                    var position = transform.position;
                    var rotation = transform.rotation;
                    var oldTarget = RenderTexture.active;
                    try
                    {
                        ReadPanel(pair,0,mill.processRoute,processFish,processAge,FishFlow.ProcessOutlet);
                        ReadPanel(pair,target.width,mill.feedRoute,feedFish,age,FishFlow.FeedOutlet);
                        pair.Apply(false);
                        byte[] image=pair.EncodeToPNG();
                        File.WriteAllBytes(Path.Combine(folder,$"parallel-pipes-{pipeFrames:D2}.png"),image);
                        File.WriteAllBytes(Path.Combine(folder,"parallel-pipes.png"),image);
                        File.WriteAllText(Path.Combine(folder,"parallel-pipes.tsv"),
                            "frame\tleftProcessorFish\tlane\trightFeedFish\n"+$"{Time.frameCount}\t{job.fishId}\t{lane+1}\t{feedId}\n");
                        pipesCaptured = true;
                        pipeFrames++;
                        nextPipeCapture=Time.unscaledTime+.55f;
                    }
                    finally
                    {
                        transform.SetPositionAndRotation(position,rotation);
                        RenderTexture.active = oldTarget;
                        Destroy(pair);
                    }
                    return;
                }
            }
        }

        static bool InsideBore(float age,float outletAt) =>
            age >= FishFlow.EntrySeconds+.22f && age <= outletAt-.22f;

        void ReadPanel(Texture2D pair,int x,NereidPipeRoute pipe,Transform fish,float age,float outletAt)
        {
            float t = Mathf.InverseLerp(FishFlow.EntrySeconds,outletAt,age);
            var axis = (pipe.WorldPoint(t+.015f)-pipe.WorldPoint(t-.015f)).normalized;
            var hull = NereidVessel.Active.transform;
            var side = Vector3.Cross(hull.up,axis);
            if (side.sqrMagnitude < .04f) side = hull.right;
            side.Normalize();
            if (Vector3.Dot(side,hull.position-fish.position)<0) side = -side;
            var centre = fish.position;
            float radius = pipe.transform.TransformVector(pipe.radius*Vector3.right).magnitude;
            float distance = Mathf.Max(radius*4,1.3f);
            Vector3 best = centre + side*distance;
            float bestScore = float.NegativeInfinity;
            foreach (float angle in new[] {0f,30f,-30f,60f,-60f,90f,-90f,145f,-145f,180f})
            {
                var radial = Quaternion.AngleAxis(angle,axis)*side;
                var position = centre + (radial-axis*.14f)*distance;
                if (Physics.CheckSphere(position,.09f,~0,QueryTriggerInteraction.Ignore)) continue;
                // Glass contains the fish. Test the line to the outer bore wall so the
                // transparent pipe itself cannot be mistaken for an opaque bulkhead.
                var outerWall = centre+radial*(radius*1.1f);
                float score = (Clear(position,outerWall) ? 10f : 0f) -
                    Mathf.Abs(angle)/180f + Vector3.Dot(radial,hull.up)*.35f;
                if (score <= bestScore) continue;
                best = position; bestScore = score;
            }
            transform.SetPositionAndRotation(best,Quaternion.LookRotation(centre-best,hull.up));
            RenderPipeline.SubmitRenderRequest(eye,request);
            RenderTexture.active = target;
            pair.ReadPixels(new Rect(0,0,target.width,target.height),x,0,false);
        }

        static void WriteFrame(string path,int index,byte[] jpg) =>
            File.WriteAllBytes(Path.Combine(path,$"{index:D4}.jpg"),jpg);

        bool CreateCamera()
        {
            var observer = Camera.main;
            if (!observer) return false;
            var hull = NereidVessel.Active;
            if (!hull) return false;
            foreach (var lane in mill.processingLanes)
                if (!lane.landing || !lane.intake || !lane.cutter) return false;
            eye = gameObject.AddComponent<Camera>();
            eye.CopyFrom(observer);
            eye.enabled = false;
            eye.ResetWorldToCameraMatrix();
            eye.ResetProjectionMatrix();
            eye.aspect = 16f/9f;
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args,"-raid-workshop-pose");
            // Pose 12 was selected from the production-scene contact sheets.
            int pose = at>=0 && at+1<args.Length ? int.Parse(args[at+1]) : 12;
            WorkshopEvidenceViews.SetPose(eye,mill,hull.transform,pose);
            eye.nearClipPlane = .03f;
            eye.cullingMask &= ~LayerMask.GetMask("UI","ViewModel");
            target = new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32);
            target.Create();
            request.destination = target;
            if (!RenderPipeline.SupportsRenderRequest(eye, request))
            {
                Debug.LogError("Workshop evidence requires a graphics device and the gameplay render pipeline.");
                enabled = false;
                Destroy(gameObject);
                return false;
            }
            pixels = new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            return true;
        }

        static bool Clear(Vector3 origin,Vector3 target)
        {
            Vector3 ray=target-origin;
            return !Physics.Raycast(origin,ray.normalized,Mathf.Max(0,ray.magnitude-.06f),~0,QueryTriggerInteraction.Ignore);
        }

        void OnDestroy()
        {
            if (target) { target.Release(); Destroy(target); }
            if (pixels) Destroy(pixels);
        }
    }
}
#endif
