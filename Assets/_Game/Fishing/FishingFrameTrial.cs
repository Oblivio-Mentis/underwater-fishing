#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Unity.Profiling;
using UnityEngine;

namespace Raid
{
    // Measures ordinary presented development-player frames. The measurement run never starts the movie recorder.
    internal sealed class FishingFrameTrial : MonoBehaviour
    {
        struct Sample
        {
            public ulong stamp;
            public double elapsedMs, cpuMs, gpuMs;
            public long gc;
        }

        [Serializable] sealed class Census
        {
            public int systems, emitting, particles, trails, materials, meshes, sceneObjects;
        }

        readonly List<Sample> samples = new(8192);
        readonly FrameTiming[] timings = new FrameTiming[1];
        ProfilerRecorder allocations;
        string directory, segment;
        float sampleFrom;
        ulong lastStamp;
        int baselineFrame;
        Census start;

        public void Open(string folder)
        {
            directory=Path.Combine(folder,"frames");
            Directory.CreateDirectory(directory);
            allocations=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame",1);
        }

        public void BeginSegment(string name)
        {
            EndSegment();
            segment=name; samples.Clear();start=Count();lastStamp=0;
            sampleFrom=Time.realtimeSinceStartup+.65f;
            baselineFrame=Time.frameCount;
        }

        void LateUpdate()
        {
            if(segment==null)return;
            FrameTimingManager.CaptureFrameTimings();
            if(Time.frameCount-baselineFrame<6 || Time.realtimeSinceStartup<sampleFrom)return;
            bool available=FrameTimingManager.GetLatestTimings(1,timings)>0;
            var t=timings[0];
            // GPU and CPU refer to the same slightly delayed present; avoid reusing a timestamp.
            if(available && t.frameStartTimestamp!=0 && t.frameStartTimestamp==lastStamp)return;
            lastStamp=available?t.frameStartTimestamp:0;
            samples.Add(new Sample{stamp=lastStamp,elapsedMs=1000.0*Time.unscaledDeltaTime,
                cpuMs=available?t.cpuFrameTime:0,gpuMs=available?t.gpuFrameTime:0,
                gc=allocations.Valid?allocations.LastValue:-1});
        }

        public void EndSegment()
        {
            if(segment==null)return;
            var label=segment;segment=null;
            var end=Count();var file=Path.Combine(directory,label);
            File.WriteAllText(file+"-begin.json",JsonUtility.ToJson(start,true));
            File.WriteAllText(file+"-end.json",JsonUtility.ToJson(end,true));
            using var output=new StreamWriter(file+".csv");
            output.WriteLine("frameStartTimestamp,elapsedMs,cpuMs,gpuMs,gcAllocatedBytes");
            foreach(var row in samples)
                output.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0},{1:F5},{2:F5},{3:F5},{4}",
                    row.stamp,row.elapsedMs,row.cpuMs,row.gpuMs,row.gc));
        }

        static Census Count()
        {
            var result=new Census();
            foreach(var p in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
            {
                result.systems++;if(p.isEmitting)result.emitting++;result.particles+=p.particleCount;
            }
            result.trails=FindObjectsByType<TrailRenderer>(FindObjectsSortMode.None).Length;
            result.materials=Resources.FindObjectsOfTypeAll<Material>().Length;
            result.meshes=Resources.FindObjectsOfTypeAll<Mesh>().Length;
            result.sceneObjects=FindObjectsByType<Transform>(FindObjectsSortMode.None).Length;
            return result;
        }

        void OnDestroy(){ EndSegment();allocations.Dispose(); }
    }
}
#endif
