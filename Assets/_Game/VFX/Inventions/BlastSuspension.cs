using System.Collections.Generic;
using Raid.Vfx;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid
{
    internal sealed class BlastSuspension : MonoBehaviour
    {
        static readonly List<BlastSuspension> clouds=new(4);
        static readonly int Plume=Shader.PropertyToID("_Plume");
        static readonly int Bed=Shader.PropertyToID("_Bed");
        static readonly int WaterColor=Shader.PropertyToID("_WaterColor");
        static readonly int SiltColor=Shader.PropertyToID("_SiltColor");
        static Material water;
        UnderwaterBlastLook art;
        MeshRenderer surface;
        MaterialPropertyBlock block;
        Vector3 origin,drift;
        float floor,sediment,duration,age,fadeAge,seed;
        float nextDebris=.22f;
        int debrisPulse;

        internal static void Emit(Vector3 point,Mesh sphere,UnderwaterBlastLook look,float bedHeight)
        {
            if(!WaterFx.WaterAt(point))return;
            foreach(var existing in clouds)
            {
                if((point-existing.origin).sqrMagnitude>look.suspensionRadius*look.suspensionRadius*.10f)continue;
                existing.fadeAge=0; // Another pulse stirs the water already hanging here.
                return;
            }
            if(clouds.Count==4)
            {
                BlastSuspension oldest=clouds[0];
                foreach(var c in clouds)if(c.fadeAge/c.duration>oldest.fadeAge/oldest.duration)oldest=c;
                clouds.Remove(oldest);
                Destroy(oldest.gameObject);
            }
            if(!water)
                water=new Material(Resources.Load<Shader>("BlastSuspension")){name="Suspended seawater"};
            var go=new GameObject("Взвесь после подводного взрыва");
            go.AddComponent<MeshFilter>().sharedMesh=sphere;
            var cloud=go.AddComponent<BlastSuspension>();
            cloud.surface=go.AddComponent<MeshRenderer>();
            cloud.surface.sharedMaterial=water;
            cloud.surface.shadowCastingMode=ShadowCastingMode.Off;
            cloud.surface.receiveShadows=false;
            cloud.surface.lightProbeUsage=LightProbeUsage.Off;
            cloud.block=new MaterialPropertyBlock();
            cloud.art=look;
            cloud.origin=point;
            cloud.floor=bedHeight;
            cloud.sediment=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.75f,look.suspensionRadius*.85f,point.y-bedHeight));
            cloud.duration=Mathf.Max(1,Mathf.Lerp(look.suspensionSeconds,look.seabedSuspensionSeconds,cloud.sediment));
            cloud.seed=Mathf.Repeat(point.x*1.73f+point.z*.57f,6.28f);
            cloud.drift=new Vector3(.19f+.045f*Mathf.Cos(cloud.seed),0,.075f*Mathf.Sin(cloud.seed));
            clouds.Add(cloud);
            cloud.Present();
        }

        void Update()
        {
            age+=Time.deltaTime;
            fadeAge+=Time.deltaTime;
            if(fadeAge>=duration){Destroy(gameObject);return;}
            Present();
        }

        void Present()
        {
            float t=Mathf.Clamp01(fadeAge/duration);
            float bloom=1-Mathf.Exp(-age*1.85f);
            float spread=1-Mathf.Exp(-age*.30f);
            float radius=art.suspensionRadius*(.06f+bloom*.56f+spread*.38f);
            float settle=sediment*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.28f,.92f,t));
            float height=radius*Mathf.Lerp(.74f,.49f,sediment)*(1-.42f*settle);
            float lift=Mathf.Lerp(spread*1.38f,bloom*height*.49f,sediment);
            transform.position=origin+drift*Mathf.Min(age,duration)+Vector3.up*lift;
            transform.localScale=new Vector3(radius*(1.06f+.17f*settle),height,radius*(.97f+.11f*settle));
            block.SetVector(Plume,new Vector4(age,seed,art.opticalDensity*bloom*(1-Mathf.SmoothStep(0,1,t)),sediment));
            block.SetFloat(Bed,floor);
            block.SetColor(WaterColor,art.suspendedWater);
            block.SetColor(SiltColor,art.disturbedBed);
            surface.SetPropertyBlock(block);
            if(age<nextDebris || t>.62f)return;
            nextDebris=age+Mathf.Lerp(.31f,.84f,t);
            float azimuth=seed+debrisPulse++*2.39996f;
            var outward=new Vector3(Mathf.Cos(azimuth),0,Mathf.Sin(azimuth));
            var outlet=transform.position+outward*(radius*(.29f+.20f*Mathf.Sin(azimuth*1.7f)));
            bool mineral=sediment>.48f && debrisPulse%3!=0;
            if(mineral)outlet.y=Mathf.Max(floor+.13f,outlet.y-height*.36f);
            var current=outward*(.82f*(1-t))+Vector3.up*(mineral?.18f:.54f);
            WaterFx.Emit(mineral?WaterFxKind.Silt:WaterFxKind.MicroBubbles,outlet,current,.55f*(1-t),
                current,.48f,radius*.20f);
        }

        void OnDestroy()=>clouds.Remove(this);
    }
}
