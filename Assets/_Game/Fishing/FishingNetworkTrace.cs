#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Raid
{
    // Opt-in capture only. The profiler runs without this trace or its scene scans.
    internal sealed partial class FishingNetworkTrace : MonoBehaviour
    {
        readonly Dictionary<int,(int hook,int tug,FishMode mode,FishBehaviour state)> known=new();
        FishActor[] fish=Array.Empty<FishActor>();
        float scanAt;
        StreamWriter stream;
        EventInfo emission,pulse;
        Action<string,Vector3> pulseHandler;
        Delegate listener;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            string[] args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-raid-vfx-trace");
            if(index<0 || index+1>=args.Length)return;
            string path=Path.GetFullPath(args[index+1]);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var probe=new GameObject("Local fish network trace").AddComponent<FishingNetworkTrace>();
            probe.stream=new StreamWriter(path){AutoFlush=Array.IndexOf(args,"-raid-review-record")<0};
            probe.stream.WriteLine("realtime\tframe\tobject\tspecies\tevent\thookSeq\ttugSeq\tmode\tbehaviour\tcount\tx\ty\tz\tviewX\tviewY\tviewDepth");
            // Keep the exact same QA assembly on the baseline, before the shared emitter exists.
            Type library=typeof(FishActor).Assembly.GetType("Raid.Vfx.WaterFx");
            probe.pulse=typeof(FishActor).Assembly.GetType("Raid.Vfx.FishingArt")?.GetEvent("Pulsed",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static);
            probe.pulseHandler=(kind,point)=>probe.Emit("art."+kind,point,0);
            probe.pulse?.AddEventHandler(null,probe.pulseHandler);
            if(Array.IndexOf(args,"-raid-review-distance")>=0)probe.OpenClusterTrace(Path.GetDirectoryName(path));
            probe.emission=library?.GetEvent("Emitted",BindingFlags.Static|BindingFlags.Public);
            if(probe.emission!=null)
            {
                var kind=probe.emission.EventHandlerType.GetGenericArguments()[0];
                var adapter=typeof(FishingNetworkTrace).GetMethod(nameof(Emit),BindingFlags.NonPublic|BindingFlags.Instance).MakeGenericMethod(kind);
                probe.listener=Delegate.CreateDelegate(probe.emission.EventHandlerType,probe,adapter);
                probe.emission.AddEventHandler(null,probe.listener);
            }
        }

        void LateUpdate()
        {
            if(stream==null)return;
            if(Time.unscaledTime>=scanAt)
            {
                scanAt=Time.unscaledTime+.6f;stream.Flush();
                fish=FindObjectsByType<FishActor>();
            }
            foreach(var actor in fish)
            {
                if(!actor || !actor.IsClientInitialized)continue;
                int id=actor.ObjectId;
                var state=(actor.HookSequence,actor.TugSequence,actor.Mode,actor.Behaviour);
                bool existing=known.TryGetValue(id,out var previous);
                if(existing && previous.Equals(state))continue;
                known[id]=state;
                Write(actor,existing?"state":"first",0,actor.transform.position);
            }
        }

        void Emit<T>(T kind,Vector3 p,int count)
        {
            if(stream==null)return;
            FishActor closest=null;float nearest=9f;
            foreach(var candidate in fish)
            {
                if(!candidate)continue;
                float distance=(candidate.transform.position-p).sqrMagnitude;
                if(distance<nearest){closest=candidate;nearest=distance;}
            }
            Write(closest,kind.ToString(),count,p);
        }

        void Write(FishActor actor,string label,int count,Vector3 p)
        {
            var projected=Camera.main?Camera.main.WorldToViewportPoint(p):Vector3.zero;
            stream.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0:F6}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}\t{9}\t{10:F3}\t{11:F3}\t{12:F3}\t{13:F5}\t{14:F5}\t{15:F4}",
                Time.realtimeSinceStartupAsDouble,Time.frameCount,actor?actor.ObjectId:-1,actor?actor.SpeciesId:"",
                label,actor?actor.HookSequence:0,actor?actor.TugSequence:0,actor?actor.Mode.ToString():"",
                actor?actor.Behaviour.ToString():"",count,p.x,p.y,p.z,projected.x,projected.y,projected.z));
        }

        void OnDestroy()
        {
            if(pulse!=null && pulseHandler!=null)pulse.RemoveEventHandler(null,pulseHandler);
            if(emission!=null && listener!=null)emission.RemoveEventHandler(null,listener);
            CloseClusterTrace();
            stream?.Dispose();
        }
    }
}
#endif
