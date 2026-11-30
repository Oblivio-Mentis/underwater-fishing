using System;
using UnityEngine;

namespace Raid.Nereid
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class NereidWatchLighting03 : MonoBehaviour
    {
        [Serializable] public struct Bounce
        {
            public Light light;
            [Min(0)] public float intensity;
        }
        public NereidVessel vessel;
        public Material lockDeck,lockWall;
        public Bounce[] bulkheadReturns=Array.Empty<Bounce>();
        [Tooltip("Intensity of diffuse practical reflections at working height, relative to their local lamp settings.")]
        [Range(.4f,6)] public float bounceGain = 3.6f;
        [Range(.1f,1)] public float alarmReturn=.64f;
        [Range(1,4)] public int visibleLights=3;
        [Min(2)] public float observerRadius=13.5f;
        public int VisibleLights {get; private set;}
        static readonly int ShipSpace=Shader.PropertyToID("_NereidDeckWorldToLocal");
        static readonly int Indirect=Shader.PropertyToID("_NereidDryIndirect");
        readonly int[] closest=new int[4];
        float nextSelection;

        void OnEnable() => SetFrame(1);

        void SetFrame(float gain)
        {
            if(!vessel)return;
            Shader.SetGlobalMatrix(ShipSpace,vessel.transform.worldToLocalMatrix);
            Shader.SetGlobalVector(Indirect,new Vector4(gain,0,0,0));
        }

        void LateUpdate()
        {
            if(!vessel)return;
            if(!Application.isPlaying){SetFrame(1);return;}
            if(Time.unscaledTime<nextSelection)return;
            nextSelection=Time.unscaledTime+.16f;
            var eye=UnderwaterLook.Instance?UnderwaterLook.Instance.DiverCamera:null;
            var threat=ThreatDirector.Instance;
            float gain=Mathf.Lerp(1,alarmReturn,threat?threat.DefenseBlackout:0);
            SetFrame(gain);
            Array.Fill(closest,-1);
            bool dry=eye && vessel.ContainsWalkingDeck(eye.transform.position);
            if(dry)
            {
                Vector3 at=eye.transform.position;
                for(int i=0;i<bulkheadReturns.Length;i++)
                {
                    var lamp=bulkheadReturns[i].light;
                    if(!lamp)continue;
                    float d=(lamp.transform.position-at).sqrMagnitude;
                    if(d>observerRadius*observerRadius)continue;
                    for(int j=0;j<visibleLights;j++)
                    {
                        if(closest[j]>=0 && (bulkheadReturns[closest[j]].light.transform.position-at).sqrMagnitude<=d)continue;
                        for(int k=visibleLights-1;k>j;k--)closest[k]=closest[k-1];
                        closest[j]=i;break;
                    }
                }
            }
            VisibleLights=0;
            for(int i=0;i<bulkheadReturns.Length;i++)
            {
                var item=bulkheadReturns[i];
                if(!item.light)continue;
                bool selected=Array.IndexOf(closest,i)>=0;
                item.light.enabled=selected;
                item.light.intensity=item.intensity*bounceGain*gain;
                if(selected)VisibleLights++;
            }
        }

        void OnDisable()
        {
            if(!Application.isPlaying)return;
            foreach(var entry in bulkheadReturns)if(entry.light)entry.light.enabled=false;
        }
    }
}
