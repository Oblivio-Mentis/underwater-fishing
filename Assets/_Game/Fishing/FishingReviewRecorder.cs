#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;
using Process = System.Diagnostics.Process;

namespace Raid
{
    // QA only. The writer receives one buffer for each distinct rendered game frame accepted by the GPU.
    [DefaultExecutionOrder(1100)]
    internal sealed class FishingReviewRecorder : MonoBehaviour
    {
        sealed class Frame
        {
            internal AsyncGPUReadbackRequest request;
            internal byte[] pixels;
            internal double timestamp;
            internal int gameFrame;
            internal Vector3 eye, forward;
            internal float fov;
        }

        const int Pool=14;
        int width,height;
        public static bool Enabled { get; private set; }
        readonly ConcurrentQueue<byte[]> free=new();
        readonly BlockingCollection<Frame> encode=new();
        readonly Queue<Frame> pending=new();
        readonly RenderPipeline.StandardRequest peerRender=new();
        RenderTexture target;
        string folder,executable,workerError;
        Thread writer;
        Camera eye;
        HarpoonTool peerTool;
        double next,checkAt;
        int dropped,readbackErrors,accepted;
        bool closing,closed;
        static string Option(string[] args,string key)
        {
            int index=Array.IndexOf(args,key);
            return index>=0 && index+1<args.Length?args[index+1]:null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args=Environment.GetCommandLineArgs();
            string path=Option(args,"-raid-review-record");
            if(string.IsNullOrEmpty(path))return;
            var recorder=new GameObject("Continuous fishing review").AddComponent<FishingReviewRecorder>();
            recorder.folder=Path.GetFullPath(path);
            recorder.executable=Option(args,"-raid-review-encoder");
            Directory.CreateDirectory(recorder.folder);
            Enabled=true;
            recorder.StartCoroutine(recorder.PresentedFrames());
        }

        static string Quote(string value)=>"\""+value.Replace("\"","\\\"")+"\"";

        IEnumerator PresentedFrames()
        {
            var eof=new WaitForEndOfFrame();
            while(!closed)
            {
                yield return eof;
                if(!Application.isBatchMode)Tick(true);
            }
        }

        // A headless graphical peer has no presented swap-chain; request its real owned camera at LateUpdate.
        void LateUpdate()
        {
            if(!Application.isBatchMode || closed)return;
            if(!peerTool && eye)peerTool=eye.GetComponentInParent<HarpoonTool>();
            if(peerTool && peerTool.IsOwner && peerTool.HookedFish)
                peerTool.Motor.LookAtConsole(peerTool.HookedFish.transform.position);
            Tick(false);
        }

        void Tick(bool presented)
        {
            double now=Time.realtimeSinceStartupAsDouble;
            if(now>=checkAt)
            {
                checkAt=now+.15;
                closing|=File.Exists(Path.Combine(folder,"finish.request"));
            }
            while(pending.Count>0 && pending.Peek().request.done)
            {
                var frame=pending.Dequeue();
                if(frame.request.hasError){readbackErrors++;free.Enqueue(frame.pixels);continue;}
                frame.request.GetData<byte>().CopyTo(frame.pixels);
                encode.Add(frame);
            }
            if(closing)
            {
                if(pending.Count!=0)return;
                if(!encode.IsAddingCompleted)encode.CompleteAdding();
                if(writer!=null && writer.IsAlive)return;
                File.WriteAllText(Path.Combine(folder,"capture-end.tsv"),
                    $"width\t{width}\nheight\t{height}\naccepted\t{accepted}\ndroppedAtPool\t{dropped}\nreadbackErrors\t{readbackErrors}\nworkerError\t{workerError}\n");
                closed=true;
                if(target){target.Release();Destroy(target);}
                return;
            }
            if(eye==null || !eye.isActiveAndEnabled)
            {
                var owner=UI.UiRoot.Instance?.Context.Player;
                if(!owner || !owner.IsOwner)return;
                eye=owner.GetComponentInChildren<Camera>();
                if(!eye || !eye.isActiveAndEnabled)return;
            }
            if(!target)
            {
                if(!File.Exists(executable))throw new FileNotFoundException("Review encoder",executable);
                width=Screen.width & ~1;
                height=Screen.height & ~1;
                if(width<2 || height<2)throw new InvalidOperationException("No drawable game surface");
                target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                target.Create();peerRender.destination=target;
                for(int i=0;i<Pool;i++)free.Enqueue(new byte[width*height*4]);
                writer=new Thread(Encode){IsBackground=true,Name="Fishing review H.264"};
                writer.Start();
            }
            if(now<next)return;
            next=next==0?now+1d/60:next+(1+Math.Floor((now-next)*60))/60d;
            if(!free.TryDequeue(out var bytes)){dropped++;return;}
            if(presented)ScreenCapture.CaptureScreenshotIntoRenderTexture(target);
            else RenderPipeline.SubmitRenderRequest(eye,peerRender);
            pending.Enqueue(new Frame{request=AsyncGPUReadback.Request(target,0,TextureFormat.RGBA32),pixels=bytes,
                timestamp=now,gameFrame=Time.frameCount,eye=eye.transform.position,forward=eye.transform.forward,fov=eye.fieldOfView});
            accepted++;
        }

        void Encode()
        {
            Process ffmpeg=null;
            try
            {
                var info=new ProcessStartInfo(executable,"-hide_banner -loglevel error -nostdin -y -f rawvideo -pix_fmt rgba -s "+width+"x"+height+" -r 60 -i pipe:0 -an -vf vflip -c:v libx264 -preset ultrafast -crf 14 -bf 0 -threads 3 -g 60 -pix_fmt yuv420p -movflags +faststart "+Quote(Path.Combine(folder,"samples.mp4")))
                    {UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true};
                ffmpeg=new Process{StartInfo=info};
                ffmpeg.ErrorDataReceived+=(sender,line)=>{if(!string.IsNullOrEmpty(line.Data))workerError=line.Data;};
                ffmpeg.Start();ffmpeg.BeginErrorReadLine();
                using var timeline=new StreamWriter(Path.Combine(folder,"samples.tsv"));
                timeline.WriteLine("index\trealtime\tgameFrame\tx\ty\tz\tdx\tdy\tdz\tfov");
                var pipe=ffmpeg.StandardInput.BaseStream;
                int index=0;
                foreach(var frame in encode.GetConsumingEnumerable())
                {
                    pipe.Write(frame.pixels,0,frame.pixels.Length);
                    free.Enqueue(frame.pixels);
                    timeline.WriteLine(string.Format(CultureInfo.InvariantCulture,
                        "{0}\t{1:F7}\t{2}\t{3:F4}\t{4:F4}\t{5:F4}\t{6:F5}\t{7:F5}\t{8:F5}\t{9:F3}",
                        index++,frame.timestamp,frame.gameFrame,frame.eye.x,frame.eye.y,frame.eye.z,frame.forward.x,frame.forward.y,frame.forward.z,frame.fov));
                }
                ffmpeg.StandardInput.Close();ffmpeg.WaitForExit();
                if(ffmpeg.ExitCode!=0)workerError="Encoder exit "+ffmpeg.ExitCode+": "+workerError;
            }
            catch(Exception e){workerError=e.Message;}
            finally{ffmpeg?.Dispose();}
        }
    }
}
#endif
