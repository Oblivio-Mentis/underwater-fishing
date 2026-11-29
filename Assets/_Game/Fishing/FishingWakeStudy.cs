#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Raid.UI;
using UnityEngine;

namespace Raid
{
    // The normal scenario supplies the surface, swimmer, camera and movement. The two diagnostic renders
    // live in one Unity frame; they are collected in a separate take, outside film and profile timing.
    internal sealed class FishingWakeStudy : MonoBehaviour
    {
        FishActor subject;
        string folder, cue;
        PropertyInfo visible,flow;
        EventInfo pulsed;
        Action<string,Vector3> listener;
        bool pending;

        internal static void Observe(FishActor fish,string directory,string trigger)
        {
            var study=new GameObject("Wake comparison camera observer").AddComponent<FishingWakeStudy>();
            study.subject=fish;
            study.folder=directory;
            study.cue=trigger;
            var assembly=typeof(FishActor).Assembly;
            study.pulsed=assembly.GetType("Raid.Vfx.FishingArt")?.GetEvent("Pulsed");
            study.visible=assembly.GetType("Raid.Vfx.FishingWake")?.GetProperty("VisibleForStudy");
            study.flow=assembly.GetType("Raid.Vfx.FishingWake")?.GetProperty("FlowForStudy");
            if(study.pulsed==null || study.visible==null){Destroy(study.gameObject);return;}
            study.listener=study.OnPulse;
            study.pulsed.AddEventHandler(null,study.listener);
        }
        void OnPulse(string kind,Vector3 point)
        {
            if(pending || kind!=cue || !subject || subject.HookCount==0 || (point-subject.transform.position).sqrMagnitude>10)return;
            pending=true;
            StartCoroutine(Shoot(point,Time.realtimeSinceStartupAsDouble));
        }
        IEnumerator Shoot(Vector3 origin,double at)
        {
            yield return new WaitForSecondsRealtime(.14f);
            yield return new WaitForEndOfFrame();
            var camera=UiRoot.Instance?.Context.Player?.GetComponentInChildren<Camera>();
            if(!camera || !camera.isActiveAndEnabled)yield break;
            var screen=camera.WorldToViewportPoint(origin);
            var frame=Time.frameCount;
            var time=Time.realtimeSinceStartupAsDouble;
            bool previous=(bool)visible.GetValue(null);
            bool previousFlow=flow==null || (bool)flow.GetValue(null);
            try
            {
                visible.SetValue(null,true);
                flow?.SetValue(null,true);
                UiQaProbe.CapturePeerCamera(Path.Combine(folder,"wake-full.png"),1280,false);
                flow?.SetValue(null,false);
                UiQaProbe.CapturePeerCamera(Path.Combine(folder,"wake-on.png"),1280,false);
                visible.SetValue(null,false);
                UiQaProbe.CapturePeerCamera(Path.Combine(folder,"wake-off.png"),1280,false);
            }
            finally { flow?.SetValue(null,previousFlow);visible.SetValue(null,previous); }
            File.WriteAllText(Path.Combine(folder,"wake-pair.tsv"),
                "cue\teventTime\tgameFrame\tframeTime\tspecies\tobject\ttugSequence\tworld\tviewport\tcamera\n"+
                FormattableString.Invariant($"{cue}\t{at:F6}\t{frame}\t{time:F6}\t{subject.SpeciesId}\t{subject.ObjectId}\t{subject.TugSequence}\t{origin:F4}\t{screen:F4}\t{camera.transform.position:F4}\n"));
            Destroy(gameObject);
        }
        void OnDestroy(){if(listener!=null)pulsed.RemoveEventHandler(null,listener);}
    }
}
#endif
