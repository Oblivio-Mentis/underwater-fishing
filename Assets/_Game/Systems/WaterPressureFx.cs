using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Raid
{
    internal sealed class WaterPressureFx : MonoBehaviour
    {
        static Material pressure,blastWater;
        static readonly int Refraction=Shader.PropertyToID("_Refraction");
        static Mesh sphere,ring,funnel;
        static readonly int Tint=Shader.PropertyToID("_Tint"),Phase=Shader.PropertyToID("_Phase"),Mode=Shader.PropertyToID("_Mode");
        MaterialPropertyBlock properties;
        MeshRenderer surface,ground,core;
        Light flash;
        float age;
        float range;

        static Mesh Shell(string name,bool vortex)
        {
            const int sides=44, levels=18;
            var points=new Vector3[(sides+1)*(levels+1)];
            var uv=new Vector2[points.Length];
            var faces=new int[sides*levels*6];
            int index=0;
            for(int i=0;i<=levels;i++)
            for(int j=0;j<=sides;j++)
            {
                float u=j/(float)sides,v=i/(float)levels, a=u*2*Mathf.PI;
                float radius=vortex?.23f+Mathf.Pow(v,1.8f)*2.02f:Mathf.Sin(v*Mathf.PI);
                float y=vortex?v*2.65f:Mathf.Cos(v*Mathf.PI);
                int row=i*(sides+1)+j;
                points[row]=new Vector3(Mathf.Cos(a)*radius,y,Mathf.Sin(a)*radius);
                uv[row]=new Vector2(u,v);
                if(i==levels || j==sides)continue;
                int next=row+sides+1;
                faces[index++]=row;faces[index++]=row+1;faces[index++]=next;
                faces[index++]=row+1;faces[index++]=next+1;faces[index++]=next;
            }
            var mesh=new Mesh{name=name,vertices=points,uv=uv,triangles=faces};
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh RingMesh()
        {
            var mesh=new Mesh{name="Pressure front on the seabed",
                vertices=new[]{new Vector3(-1,0,-1),new Vector3(-1,0,1),new Vector3(1,0,1),new Vector3(1,0,-1)},
                uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right},
                triangles=new[]{0,1,2,0,2,3}};
            mesh.RecalculateNormals();
            return mesh;
        }

        static MeshRenderer Surface(Transform parent,string name,Mesh mesh)
        {
            if(!pressure)
            {
                var shader=Resources.Load<Shader>("RaidWaterPressure");
                if(!shader)return null;
                pressure=new Material(shader){name="NEREID · water pressure"};
            }
            var go=new GameObject(name);go.transform.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var draw=go.AddComponent<MeshRenderer>();
            draw.sharedMaterial=pressure;
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.receiveShadows=false;
            return draw;
        }

        static void Set(MeshRenderer draw,MaterialPropertyBlock block,int mode,Color tint,float phase)
        {
            if(!draw)return;
            block.SetFloat(Mode,mode);
            block.SetColor(Tint,tint);
            block.SetFloat(Phase,phase);
            draw.SetPropertyBlock(block);
        }

        internal static MeshRenderer BuildIntake(Transform parent)
        {
            if(!funnel)funnel=Shell("Twisted intake surface",true);
            return Surface(parent,"Воронка водозабора",funnel);
        }

        internal static void SetIntake(MeshRenderer surface,MaterialPropertyBlock block,float strength) =>
            Set(surface,block,2,new Color(.17f,.84f,1.25f,1),strength);

        const float BlastPropagationTime=.64f, BlastOriginRadius=.35f;

        internal static float BlastArrival(float distance,float radius)
        {
            float remaining=1-Mathf.InverseLerp(BlastOriginRadius,radius,distance);
            return BlastPropagationTime*(1-Mathf.Pow(remaining,1f/1.55f));
        }

        internal static void Growl(Vector3 at,float distance) => PressureFront(at,distance,true);
        internal static void Blast(Vector3 at,float distance) => PressureFront(at,distance,false);

        static void PressureFront(Vector3 at,float distance,bool growl)
        {
            var go=new GameObject(growl?"Рык · фронт давления":"Динамит · фронт давления");
            go.transform.position=at;
            var fx=go.AddComponent<WaterPressureFx>();
            fx.range=distance;
            fx.properties=new MaterialPropertyBlock();
            if(!sphere)sphere=Shell("Spherical pressure front",false);
            if(!ring)ring=RingMesh();
            fx.surface=Surface(go.transform,"Объёмная ударная волна",sphere);
            var art=UnderwaterBlastLook.Active;
            if(!blastWater)blastWater=new Material(Resources.Load<Shader>("BlastPressureFront")){name="Refracting pressure front"};
            if(fx.surface)fx.surface.sharedMaterial=blastWater;
            var eye=UnderwaterLook.Instance ? UnderwaterLook.Instance.DiverCamera : null;
            if(eye)
            {
                var data=eye.GetUniversalAdditionalCameraData();
                data.requiresColorTexture=true;
                data.requiresDepthTexture=true;
            }
            if(growl){Destroy(go,BlastPropagationTime+.08f);return;}
            fx.core=Surface(go.transform,"Вспышка",sphere);
            var world=RaidWorld.Instance;
            RaycastHit bottom=default;
            bool hasBed=world && MarineSpawn.Floor(world.CurrentDepth,at,out bottom);
            BlastSuspension.Emit(at,sphere,art,hasBed?bottom.point.y:at.y-100);
            if(hasBed &&
                at.y>=bottom.point.y-.12f && at.y-bottom.point.y<=art.bedReach)
            {
                fx.ground=Surface(go.transform,"Кольцо давления",ring);
                if(fx.ground)
                {
                    fx.ground.transform.position=bottom.point+bottom.normal*.07f;
                    fx.ground.transform.rotation=Quaternion.FromToRotation(Vector3.up,bottom.normal);
                }
            }
            fx.flash=go.AddComponent<Light>();
            fx.flash.color=art.flashColor;
            fx.flash.range=art.flashRange;
            fx.flash.shadows=LightShadows.None;
            fx.Update();
            Destroy(go,1.2f);
        }

        void Update()
        {
            age+=Time.deltaTime;
            float phase=Mathf.Clamp01(age/BlastPropagationTime);
            float radius=Mathf.Lerp(BlastOriginRadius,range,1-Mathf.Pow(1-phase,1.55f));
            if(surface)surface.transform.localScale=Vector3.one*radius;
            if(ground)ground.transform.localScale=Vector3.one*(radius*1.13f);
            var art=UnderwaterBlastLook.Active;
            float coreAge=Mathf.Clamp01(age/Mathf.Max(.02f,art.flashSeconds));
            if(flash){flash.intensity=art.flashIntensity*(1-coreAge)*(1-coreAge);flash.enabled=coreAge<1;}
            if(core)
            {
                core.transform.localScale=Vector3.one*Mathf.Lerp(.28f,2.15f,coreAge);
                core.enabled=coreAge<1;
            }
            if(surface)
            {
                surface.enabled=phase<1;
                properties.SetFloat(Refraction,art.refractionPixels);
                Set(surface,properties,0,art.frontColor,phase);
            }
            Set(ground,properties,1,new Color(.31f,.78f,1.1f,.64f),phase);
            Set(core,properties,3,art.flashColor,coreAge);
        }
    }
}
