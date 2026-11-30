using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Raid
{
    internal sealed class UnderwaterParticles : MonoBehaviour
    {
        static UnderwaterParticles current;
        ParticleSystem bubbles,blood;
        Material bubbleSkin,bloodSkin;

        static UnderwaterParticles Active()
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return null;
            if(current)return current;
            var shader=Resources.Load<Shader>("UnderwaterParticles");
            if(!shader)return null;
            var node=new GameObject("Underwater bubbles and blood");
            // Tie the pool to the world scene even when the UI scene is the active one.
            if(RaidWorld.Instance)
                SceneManager.MoveGameObjectToScene(node,RaidWorld.Instance.gameObject.scene);
            current=node.AddComponent<UnderwaterParticles>();
            current.bubbles=current.CreatePool(shader,false,out current.bubbleSkin);
            current.blood=current.CreatePool(shader,true,out current.bloodSkin);
            return current;
        }

        ParticleSystem CreatePool(Shader shader,bool plume,out Material skin)
        {
            var node=new GameObject(plume?"Dissolving blood":"Dispersing bubbles");
            node.transform.SetParent(transform,false);
            var pool=node.AddComponent<ParticleSystem>();
            pool.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=pool.main;
            main.playOnAwake=false;
            main.loop=true;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=plume?270:1700;
            main.gravityModifier=plume?-.009f:-.041f;
            var emission=pool.emission;
            emission.enabled=false;
            var shape=pool.shape;
            shape.enabled=false;
            var noise=pool.noise;
            noise.enabled=true;
            noise.strength=plume?.095f:.23f;
            noise.frequency=plume?.36f:.60f;
            noise.scrollSpeed=.32f;
            var size=pool.sizeOverLifetime;
            size.enabled=true;
            size.size=plume?new ParticleSystem.MinMaxCurve(1,new AnimationCurve(
                new Keyframe(0,.34f),new Keyframe(.28f,.95f),new Keyframe(1,1.75f))):
                new ParticleSystem.MinMaxCurve(1,new AnimationCurve(
                    new Keyframe(0,.72f),new Keyframe(.16f,1),new Keyframe(.54f,.77f),new Keyframe(1,.16f)));
            var fade=pool.colorOverLifetime;
            fade.enabled=true;
            fade.color=new Gradient {
                colorKeys=new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                alphaKeys=new[]{new GradientAlphaKey(plume?.4f:.84f,0),new GradientAlphaKey(1,.12f),
                    new GradientAlphaKey(.46f,.51f),new GradientAlphaKey(0,1)}};
            skin=new Material(shader){name=plume?"Blood in water":"Bubble rim in water"};
            skin.SetFloat("_Blood",plume?1:0);
            var renderer=node.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial=skin;
            renderer.renderMode=ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.maxParticleSize=.23f;
            renderer.receiveShadows=false;
            pool.Play();
            return pool;
        }

        internal static void Bubbles(Vector3 point,Vector3 motion,int count,float scale=1f,float spread=.14f)
        {
            var fx=Active();
            if(!fx)return;
            for(int i=0;i<count;i++)
            {
                float pearl=Random.value;
                fx.bubbles.Emit(new ParticleSystem.EmitParams {
                    position=point+Random.insideUnitSphere*spread,
                    velocity=motion*Random.Range(.34f,1.04f)+Random.insideUnitSphere*(.35f+spread*1.8f)+Vector3.up*.18f,
                    startLifetime=Mathf.Lerp(.42f,1.52f,pearl),
                    startSize=Mathf.Lerp(.028f,.145f,pearl*pearl)*scale,
                    startColor=new Color(.70f,.87f,.90f,Mathf.Lerp(.52f,.85f,pearl))
                },1);
            }
        }

        internal static void Blood(Vector3 point,Vector3 drift,float strength,bool impact=false)
        {
            var fx=Active();
            if(!fx)return;
            strength=Mathf.Clamp01(strength);
            int count=impact?Mathf.RoundToInt(Mathf.Lerp(4,8,strength)):3;
            for(int i=0;i<count;i++)
            {
                float size=Random.Range(.75f,1.35f)*Mathf.Lerp(.21f,.46f,strength);
                fx.blood.Emit(new ParticleSystem.EmitParams {
                    position=point+Random.insideUnitSphere*.11f,
                    velocity=Vector3.ClampMagnitude(drift,.85f)*Random.Range(.25f,.70f)+Random.insideUnitSphere*.24f,
                    startLifetime=Random.Range(1.15f,2.42f),startSize=size,
                    startColor=new Color(.40f,.075f,.073f,Mathf.Lerp(.32f,.67f,strength))
                },1);
            }
        }

        void OnDestroy()
        {
            Destroy(bubbleSkin);
            Destroy(bloodSkin);
        }
    }
}
