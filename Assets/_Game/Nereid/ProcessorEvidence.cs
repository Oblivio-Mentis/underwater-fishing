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
            int repaired = world.View.WorkingProcessorLanes;
            bool increased = previous > 0 && repaired > previous;
            int cutting = 0;
            for (int i=0; i<repaired; i++)
                if (world.ProcessorLane(i).stage == ProcessorStage.Processing) cutting++;
            if (previous == repaired && repaired == TeamProgress.ProcessorCount &&
                repairClip == null && (parallelFrame >= Fps * 4 || cutting < 2)) return;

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
            if (repaired == TeamProgress.ProcessorCount && parallelFrame >= Fps * 4 && repairClip == null)
                Destroy(gameObject);
        }

        static void WriteFrame(string path,int index,byte[] jpg) =>
            File.WriteAllBytes(Path.Combine(path,$"{index:D4}.jpg"),jpg);

        bool CreateCamera()
        {
            var observer = Camera.main;
            if (!observer) return false;
            var hull = NereidVessel.Active;
            if (!hull) return false;
            Vector3 landing = Vector3.zero, cutter = Vector3.zero;
            foreach (var lane in mill.processingLanes)
            {
                if (!lane.landing || !lane.cutter) return false;
                landing += lane.landing.position / mill.processingLanes.Length;
                cutter += lane.cutter.position / mill.processingLanes.Length;
            }
            Vector3 focus = Vector3.Lerp(landing,cutter,.42f);
            var up = hull.transform.up;
            var outboard = Vector3.ProjectOnPlane(landing - cutter,up).normalized;
            float metre = hull.transform.TransformVector(Vector3.up).magnitude;
            eye = gameObject.AddComponent<Camera>();
            eye.CopyFrom(observer);
            eye.enabled = false;
            transform.position = focus + (outboard*3.48f+up*1.50f)*metre;
            transform.rotation = Quaternion.LookRotation(focus-transform.position,up);
            eye.ResetWorldToCameraMatrix();
            eye.ResetProjectionMatrix();
            eye.fieldOfView = 64;
            eye.aspect = 16f/9f;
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

        void OnDestroy()
        {
            if (target) { target.Release(); Destroy(target); }
            if (pixels) Destroy(pixels);
        }
    }
}
#endif
