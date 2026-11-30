using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    /// <summary>Local presentation layered on the existing ocean and defense grade. The glass and the
    /// outside world still use their native lighting, depth and transmission shaders.</summary>
    [DefaultExecutionOrder(370)]
    public sealed class ShipCabinAtmosphere : MonoBehaviour
    {
        public NereidVessel vessel;
        public Volume watchGrade, battleGrade;
        public ParticleSystem[] ventilation = System.Array.Empty<ParticleSystem>();
        [Range(0,1)] public float watchStrength=.85f, battleStrength=.72f;
        [Min(.1f)] public float thresholdFadeSeconds=.72f;
        [Min(1)] public float visibleVentRange=9f;
        [Range(0,1)] public float dryLockStrength=.64f;
        public float DryWeight {get;private set;}
        public float AlarmWeight {get;private set;}

        static readonly int Signal=Shader.PropertyToID("_NereidCabinSignal");
        float nextVent;
        bool[] ventRunning;
        public int ActiveVents {get;private set;}

        void Awake()
        {
            ventRunning=new bool[ventilation.Length];
            for(int i=0;i<ventilation.Length;i++)
            {
                var vent=ventilation[i];
                if(!vent)continue;
                // Admission is bounded by the sealed hull and distance below. Automatic
                // renderer culling can otherwise freeze an empty emitter before its first birth.
                var settings=vent.main;
                settings.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
                vent.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        void LateUpdate()
        {
            var look=UnderwaterLook.Instance;
            var eye=look?look.DiverCamera:null;
            var threat=ThreatDirector.Instance;
            float emergency=threat && threat.DefenseAlarm?1:0;
            float warning=threat && threat.DefenseActive?threat.DefenseBlackout:0;
            float dt=Time.unscaledDeltaTime;
            AlarmWeight=Mathf.MoveTowards(AlarmWeight,emergency,dt/(emergency>AlarmWeight?1.8f:2.5f));
            float signal=Mathf.Max(AlarmWeight,Mathf.Clamp01(warning)*.86f);
            float wanted=0;
            if(eye && vessel)
            {
                Vector3 at=eye.transform.position;
                var chamber=NereidAirlock.Active;
                if(chamber && chamber.Contains(at))
                {
                    float above=at.y-chamber.WaterHeight;
                    wanted=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.14f,.30f,above))*dryLockStrength;
                }
                else if(vessel.ContainsSealed(at))wanted=1f;
                wanted*=1f-look.WaterBlend;
            }
            DryWeight=Mathf.MoveTowards(DryWeight,wanted,dt/Mathf.Max(.1f,thresholdFadeSeconds));
            watchGrade.weight=DryWeight*watchStrength;
            battleGrade.weight=DryWeight*signal*battleStrength;
            double clock=threat?threat.DefenseClock:Time.timeAsDouble;
            Shader.SetGlobalVector(Signal,new Vector4(signal,AlarmWeight,(float)(clock/3.4%1),DryWeight));
            if(Time.unscaledTime<nextVent)return;
            nextVent=Time.unscaledTime+.24f;
            ActiveVents=0;
            for(int i=0;i<ventilation.Length;i++)
            {
                var vent=ventilation[i];
                if(!vent)continue;
                bool show=eye && DryWeight>.06f && (vent.transform.position-eye.transform.position).sqrMagnitude < visibleVentRange*visibleVentRange;
                if(show)ActiveVents++;
                if(show==ventRunning[i])continue;
                ventRunning[i]=show;
                if(show)
                {
                    // A grille is already circulating air when the observer enters its room.
                    // Seed separate ages along its real cone, then let native emission continue.
                    vent.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
                    vent.Emit(2);
                    vent.Simulate(.68f,false,false,false);
                    vent.Emit(1);
                    vent.Play(false);
                }
                else vent.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        void OnDisable()
        {
            DryWeight=0;AlarmWeight=0;ActiveVents=0;
            if(ventRunning!=null)System.Array.Clear(ventRunning,0,ventRunning.Length);
            if(watchGrade)watchGrade.weight=0;
            if(battleGrade)battleGrade.weight=0;
            foreach(var vent in ventilation)if(vent)vent.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            Shader.SetGlobalVector(Signal,Vector4.zero);
        }
    }
}
