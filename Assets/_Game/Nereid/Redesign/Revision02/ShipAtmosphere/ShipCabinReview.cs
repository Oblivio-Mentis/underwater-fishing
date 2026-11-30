#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;

namespace Raid.Nereid
{
    /// <summary>Optional observation-only trace alongside an ordinary tour or raid host/client.</summary>
    internal sealed class ShipCabinReview : MonoBehaviour
    {
        StreamWriter file;
        ShipCabinAtmosphere rig;
        float next;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Launch()
        {
            var args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-nereid-ship-light-review");
            if(i<0 || i+1>=args.Length)return;
            var path=Path.GetFullPath(args[i+1]);Directory.CreateDirectory(Path.GetDirectoryName(path));
            var review=new GameObject("Ship optics review").AddComponent<ShipCabinReview>();
            review.file=new StreamWriter(path){AutoFlush=true};
            review.file.WriteLine("time,eyeX,eyeY,eyeZ,region,water,dry,phase,alert,watchGrade,battleGrade,visibleMotes,activeVents,nearestVent,playingVents");
        }
        void LateUpdate()
        {
            if(file==null || Time.unscaledTime<next)return;
            next=Time.unscaledTime+.24f;
            if(!rig)rig=FindAnyObjectByType<ShipCabinAtmosphere>();
            var look=UnderwaterLook.Instance;
            if(!rig || !look || !look.DiverCamera)return;
            Vector3 at=look.DiverCamera.transform.position;
            int particles=0,playing=0;
            float nearest=float.MaxValue;
            foreach(var vent in rig.ventilation)
            {
                if(!vent)continue;
                particles+=vent.particleCount;
                if(vent.isPlaying)playing++;
                nearest=Mathf.Min(nearest,Vector3.Distance(at,vent.transform.position));
            }
            var airlock=NereidAirlock.Active;
            string place=airlock && airlock.Contains(at) ? (airlock.IsSubmerged(at)?"lock-water":"lock-air")
                : rig.vessel.ContainsSealed(at)?"ship":"ocean";
            var threat=ThreatDirector.Instance;
            string phase=threat?threat.Defense.phase.ToString():"idle";
            file.WriteLine(FormattableString.Invariant($"{Time.time:F3},{at.x:F2},{at.y:F2},{at.z:F2},{place},{look.WaterBlend:F3},{rig.DryWeight:F3},{phase},{rig.AlarmWeight:F3},{rig.watchGrade.weight:F3},{rig.battleGrade.weight:F3},{particles},{rig.ActiveVents},{nearest:F2},{playing}"));
        }
        void OnDestroy()=>file?.Dispose();
    }
}
#endif
