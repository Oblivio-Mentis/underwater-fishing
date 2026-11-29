using Raid.Vfx;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid
{
    internal static class FisheryEffects
    {
        static readonly AudioClip[] cues=new AudioClip[5];
        static Material sparkMaterial;

        internal static void ShowChargeFuse(TechRigShell shell,TechRig rig)
        {
            if(rig.mode!="fuse" || !shell || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            if(shell.TryGetComponent<ChargeFuseGlow>(out _))return;
            var glow=shell.gameObject.AddComponent<ChargeFuseGlow>();
            var wick=new GameObject("Горящий фитиль");
            wick.transform.SetParent(shell.transform,false);
            wick.transform.localPosition=new Vector3(0,.14f,0);
            var ps=wick.AddComponent<ParticleSystem>();
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=true;main.duration=.5f;main.maxParticles=24;
            main.startSize=new ParticleSystem.MinMaxCurve(.012f,.03f);
            main.startLifetime=new ParticleSystem.MinMaxCurve(.09f,.22f);
            main.startSpeed=new ParticleSystem.MinMaxCurve(.25f,1f);
            main.startColor=new ParticleSystem.MinMaxGradient(new Color(1,.35f,.06f),new Color(1,.95f,.54f));
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Sphere;shape.radius=.014f;
            var emission=ps.emission;emission.rateOverTime=38f;
            var renderer=ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial=SparkMaterial();renderer.shadowCastingMode=ShadowCastingMode.Off;
            glow.lightSource=wick.AddComponent<Light>();
            glow.lightSource.color=new Color(1,.52f,.14f);glow.lightSource.range=1.2f;glow.lightSource.shadows=LightShadows.None;
            ps.Play();
        }

        static Material SparkMaterial()
        {
            if(sparkMaterial)return sparkMaterial;
            var texture=new Texture2D(24,24,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,name="Искра"};
            for(int y=0;y<24;y++)for(int x=0;x<24;x++)
            {
                float radius=new Vector2(x-11.5f,y-11.5f).magnitude/11.5f;
                texture.SetPixel(x,y,new Color(1,1,1,Mathf.Pow(Mathf.Clamp01(1-radius),1.4f)));
            }
            texture.Apply(false,true);
            sparkMaterial=new Material(Shader.Find("Sprites/Default")){mainTexture=texture,name="Свет фитиля"};
            return sparkMaterial;
        }

        public static void Play(Vector3 at, byte cue)
        {
            if(cue>=cues.Length)return;
            if(cue>=2 && !Application.isBatchMode)
            {
                if(!cues[cue])cues[cue]=MakeSound(cue);
                AudioSource.PlayClipAtPoint(cues[cue],at,.6f);
            }
            if((cue!=1 && cue!=3) || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            if(cue==3)
            {
                WaterFx.Emit(WaterFxKind.BubbleBurst,at,Vector3.up,.56f);
                return;
            }

            float reach=ActiveFisheryTuning.Get.chargeImpactRadius*1.8f;
            WaterPressureFx.Blast(at,reach);
            var diver=UI.UiRoot.Instance?.Context.Player;
            if(diver)diver.CameraImpulse?.Blast(at,reach);
            // Cavitation breaks into a few buoyant pockets. The water front carries
            // the distance cue while the catch remains visible between the pockets.
            var art=UnderwaterBlastLook.Active;
            for(int i=0;i<art.pockets;i++)
            {
                float azimuth=i*2.3999632f;
                float height=(i+.5f)/art.pockets;
                float radial=Mathf.Sqrt(1-height*height);
                Vector3 normal=new(Mathf.Cos(azimuth)*radial,height,Mathf.Sin(azimuth)*radial);
                WaterFx.Emit(WaterFxKind.LargeBubbles,at+normal*art.coreRadius,normal,.68f,
                    normal*art.pocketVelocity,art.bubbleScale);
            }
            WaterFx.Emit(WaterFxKind.BubbleBurst,at,Vector3.up,.9f);
            WaterFx.Ground(at,Vector3.up,1f,art.bedReach);
        }

        static AudioClip MakeSound(int cue)
        {
            const int rate=22050;
            const float seconds=.37f;
            float[] data=new float[Mathf.CeilToInt(rate*seconds)];
            var random=new System.Random(6083+cue);
            float low=0;
            for(int i=0;i<data.Length;i++)
            {
                float t=(float)i/rate;
                float envelope=Mathf.Exp(-6*t/seconds);
                low=Mathf.Lerp(low,(float)random.NextDouble()*2-1,.12f);
                float sample=Mathf.Sin(2*Mathf.PI*(cue==2?430:127)*t)*.5f+low*(cue==2?.2f:.9f);
                data[i]=Mathf.Clamp(sample*envelope*Mathf.Clamp01(t*650),-.98f,.98f);
            }
            var clip=AudioClip.Create("Fishery underwater cue "+cue,data.Length,1,rate,false);
            clip.SetData(data,0);return clip;
        }
    }

    internal sealed class ChargeFuseGlow : MonoBehaviour
    {
        internal Light lightSource;
        void Update()=>lightSource.intensity=1.8f+.65f*Mathf.Sin(Time.time*31);
    }

}
