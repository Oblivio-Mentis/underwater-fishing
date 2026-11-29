#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.IO;
using Raid.UI;
using UnityEngine;

namespace Raid.Vfx
{
    static partial class WaterBubbleStudy
    {
        static readonly int[] StrokeFrames={0,4,8,12,17,23,30,37,45,54};

        static async Awaitable Flow(Station mark,Camera camera,string output,Study study,bool lamp)
        {
            var eye=camera.transform;
            var source=eye.position+(eye.forward-eye.right*.07f+eye.up*.06f)*2.6f;
            if(!WaterFx.WaterAt(source))throw new System.InvalidOperationException("Current source is dry at "+mark.name);
            string folder=Path.Combine(output,mark.name);
            Directory.CreateDirectory(folder);
            Vector3 push=(eye.right*.85f+eye.up*.21f).normalized;
            float previousStep=Time.captureDeltaTime;
            bool previousVisible=FishingWake.VisibleForStudy;
            bool previousFlow=FishingWake.FlowForStudy,previousOptics=FishingWake.RefractionForStudy;
            var hidden=new List<ParticleSystemRenderer>();
            var pool=UnityEngine.Object.FindAnyObjectByType<WaterFx>();
            if(pool)foreach(var renderer in pool.GetComponentsInChildren<ParticleSystemRenderer>())
                if(renderer.enabled){renderer.enabled=false;hidden.Add(renderer);}
            try
            {
                // PNG readback may take several real frames. Each 1/60 s of this controlled single-host
                // stimulus still advances Unity's normal simulation and the wake's lifetime exactly once.
                Time.captureDeltaTime=1f/60f;
                await Awaitable.NextFrameAsync();
                FishingWake.VisibleForStudy=true;FishingWake.FlowForStudy=true;FishingWake.RefractionForStudy=true;
                FishingWake.Emit(source,push,eye.forward,.65f,1.05f,.14f,.85f,true);
                double birth=Time.timeAsDouble;
                string film=Path.Combine(folder,"film");
                Directory.CreateDirectory(film);
                int key=0;
                for(int step=0;step<=StrokeFrames[StrokeFrames.Length-1];step++)
                {
                    if(step>0)await Awaitable.NextFrameAsync();
                    // Read after FishingWake has uploaded this step's world-space centres and ages.
                    await Awaitable.EndOfFrameAsync();
                    string sourceFrame=Path.Combine(film,step.ToString("D2")+".png");
                    Capture(sourceFrame,960,true,true,true);
                    if(step!=StrokeFrames[key])continue;
                    key++;
                    string stem=Path.Combine(folder,"stroke-"+step.ToString("D2")+"-");
                    Capture(stem+"off.png",960,false,false,false);
                    Capture(stem+"flow.png",960,true,true,false);
                    File.Copy(sourceFrame,stem+"full.png",true);
                    FishingWake.RefractionForStudy=true;
                    if(step==12)
                    {
                        string atPeak=Path.Combine(folder,"peak-");
                        Capture(atPeak+"off.png",1920,false,false,false);
                        Capture(atPeak+"control.png",1920,false,false,false);
                        Capture(atPeak+"optics.png",1920,true,false,true);
                        Capture(atPeak+"flow.png",1920,true,true,false);
                        Capture(atPeak+"full.png",1920,true,true,true);
                    }
                    study.plates.Add(new Plate{station=mark.name,shot="stroke-"+step.ToString("D2"),eye=eye.position,
                        forward=eye.forward,source=source,push=push,distance=Vector3.Distance(source,eye.position),
                        age=(float)(Time.timeAsDouble-birth),helmet=lamp,frame=Time.frameCount});
                }
            }
            finally
            {
                Time.captureDeltaTime=previousStep;
                FishingWake.VisibleForStudy=previousVisible;FishingWake.FlowForStudy=previousFlow;FishingWake.RefractionForStudy=previousOptics;
                foreach(var renderer in hidden)renderer.enabled=true;
            }
        }

        static void Capture(string path,int width,bool visible,bool flow,bool optics)
        {
            FishingWake.VisibleForStudy=visible;FishingWake.FlowForStudy=flow;FishingWake.RefractionForStudy=optics;
            UiQaProbe.CapturePeerCamera(path,width,false);
        }
    }
}
#endif
