#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Raid
{
    internal sealed partial class FishingNetworkTrace
    {
        StreamWriter clusterStream;
        EventInfo clusterEvent;
        Action<FishActor,string,Vector3,int> clusterListener;
        FishActor clusterActor;
        CreatureVfxRig clusterRig;

        void OpenClusterTrace(string folder)
        {
            clusterEvent=typeof(FishActor).Assembly.GetType("Raid.Vfx.FishingArt")?.GetEvent("ClusterBorn",BindingFlags.Static|BindingFlags.Public);
            if(clusterEvent==null)return;
            clusterStream=new StreamWriter(Path.Combine(folder,"clusters.tsv")){AutoFlush=true};
            clusterStream.WriteLine("realTime\tframe\tobject\tspecies\tphase\thook\ttug\tgroup\tactualNativeBirths\tworld\tmouth\ttailRoot\ttailTip\tbodyLength\tlongitudinal\tworldLateral\tviewSide\tpointViewport\tmouthViewport\ttailViewport");
            clusterListener=WriteGroup;
            clusterEvent.AddEventHandler(null,clusterListener);
        }

        void WriteGroup(FishActor actor,string group,Vector3 point,int born)
        {
            if(!actor || actor.HookCount==0 || born<=0)return;
            var eye=Camera.main;
            if(!eye)return;
            if(clusterActor!=actor || !clusterRig)
            {
                clusterActor=actor;
                clusterRig=actor.GetComponentInChildren<CreatureVfxRig>(false);
            }
            if(!clusterRig || !clusterRig.TrySample(CreaturePart.Mouth,out var mouth)
                || !clusterRig.TrySample(CreaturePart.TailRoot,out var root)
                || !clusterRig.TrySample(CreaturePart.TailTip,out var tip))return;
            // Project on the articulated mouth/root/tip centreline. This avoids assigning the backstroke
            // of a curved tail to the front of a fish just because its root object is pointing elsewhere.
            var a=root.position-mouth.position;
            var b=tip.position-root.position;
            var front=a.magnitude;
            var length=front+b.magnitude;
            if(front<.001f || length-front<.001f)return;
            float t=Mathf.Clamp01(Vector3.Dot(point-mouth.position,a)/a.sqrMagnitude);
            float u=Mathf.Clamp01(Vector3.Dot(point-root.position,b)/b.sqrMagnitude);
            var line=mouth.position+a*t;
            var rear=root.position+b*u;
            float along=t*front/length;
            if((point-rear).sqrMagnitude<(point-line).sqrMagnitude){line=rear;along=(front+u*(length-front))/length;}
            var right=clusterRig.transform.right;
            var transverse=Vector3.Dot(point-line,right);
            var cameraSide=Vector3.Dot((eye.transform.position-line).normalized,right);
            clusterStream.WriteLine(FormattableString.Invariant($"{Time.realtimeSinceStartupAsDouble:F6}\t{Time.frameCount}\t{actor.ObjectId}\t{actor.SpeciesId}\t{actor.Behaviour}\t{actor.HookSequence}\t{actor.TugSequence}\t{group}\t{born}\t{point:F5}\t{mouth.position:F5}\t{root.position:F5}\t{tip.position:F5}\t{length:F4}\t{along:F4}\t{transverse:F4}\t{cameraSide:F4}\t{eye.WorldToViewportPoint(point):F5}\t{eye.WorldToViewportPoint(mouth.position):F5}\t{eye.WorldToViewportPoint(tip.position):F5}"));
        }
        void CloseClusterTrace()
        {
            if(clusterListener!=null)clusterEvent.RemoveEventHandler(null,clusterListener);
            clusterStream?.Dispose();
        }
    }
}
#endif
