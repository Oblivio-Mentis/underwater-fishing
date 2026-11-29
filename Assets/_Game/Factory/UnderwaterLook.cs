using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Raid
{
    // Camera-local visual treatment for the diver and spectator.
    [DefaultExecutionOrder(275)] // Publish the lamp direction after DiverMotor positions the first-person camera.
    public sealed partial class UnderwaterLook : MonoBehaviour
    {
        public static UnderwaterLook Instance {get;private set;}
        Volume volume;
        VolumeProfile original,profile;
        Camera camera;
        Material bubbleMaterial;
        ParticleSystem bubbles;
        float nextCamera;
        void Awake()
        {
            Instance=this;
            SaveOceanSettings();
            volume=Object.FindAnyObjectByType<Volume>();
            if(volume!=null && volume.sharedProfile!=null)
            {
                original=volume.sharedProfile;profile=Instantiate(original);volume.sharedProfile=profile;
                Bloom bloom;if(!profile.TryGet(out bloom))bloom=profile.Add<Bloom>();
                bloom.intensity.Override(.24f);bloom.threshold.Override(1.05f);bloom.scatter.Override(.48f);
                ColorAdjustments color;if(!profile.TryGet(out color))color=profile.Add<ColorAdjustments>();
                color.contrast.Override(8);color.saturation.Override(-5);color.postExposure.Override(.12f);
                Vignette vignette;if(!profile.TryGet(out vignette))vignette=profile.Add<Vignette>();
                vignette.intensity.Override(.16f);vignette.smoothness.Override(.65f);
            }
        }
        void Update()
        {
            if(Time.unscaledTime<nextCamera)return;nextCamera=Time.unscaledTime+.2f;
            var root=UI.UiRoot.Instance;var player=root==null?null:root.Context.Player;
            var owned=player==null?null:player.GetComponentInChildren<Camera>();
            if(owned!=camera)
            {
                camera=owned;
                if(camera!=null)
                {
                    var data=camera.GetUniversalAdditionalCameraData();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
                    CreateBubbles(camera.transform);
                    BindDiveLamp(camera.transform);
                    WaterlineLens.Attach(camera);
                }
            }
            viewed=player!=null && player.Spectating!=null?player.Spectating:player;
            bool wet=IsEyeUnderwater();
            if(bubbles!=null)
            {
                var tool=root?.Context.Harpoon;
                bool reeling=tool!=null && tool.Reeling && (tool.HookedFish!=null || tool.HasBallLine);
                var emission=bubbles.emission;
                float exhale=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.18f,.86f,Mathf.Sin(breathPhase)));
                emission.rateOverTime=wet && root?.Page==UI.UiPage.None?exhale*(reeling?11f:6.5f):0;
            }
        }
        void CreateBubbles(Transform parent)
        {
            if(bubbles!=null)Destroy(bubbles.gameObject);
            var go=new GameObject("Local exhaust microbubbles");go.transform.SetParent(parent,false);go.transform.localPosition=new Vector3(.35f,-.45f,.8f);
            bubbles=go.AddComponent<ParticleSystem>();bubbles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=bubbles.main;main.startLifetime=new ParticleSystem.MinMaxCurve(1.15f,1.78f);
            main.startSpeed=.29f;main.startSize=new ParticleSystem.MinMaxCurve(.008f,.027f);
            main.maxParticles=24;main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.startColor=new ParticleSystem.MinMaxGradient(new Color(.63f,.78f,.8f,.34f),new Color(.82f,.92f,.95f,.66f));
            var shape=bubbles.shape;shape.shapeType=ParticleSystemShapeType.Cone;shape.angle=13;shape.radius=.05f;
            var velocity=bubbles.velocityOverLifetime;velocity.enabled=true;velocity.y=.43f;
            var fade=new Gradient();
            fade.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.13f),new GradientAlphaKey(.72f,.62f),new GradientAlphaKey(0,1)});
            var lifetime=bubbles.colorOverLifetime;lifetime.enabled=true;lifetime.color=fade;
            var emission=bubbles.emission;emission.rateOverTime=0;
            if(bubbleMaterial==null)
            {
                var source=Resources.Load<Material>("NereidBubbles");
                if(source!=null)
                {
                    bubbleMaterial=new Material(source);
                    bubbleMaterial.SetFloat("_ParticleTint",1);
                }
                else
                {
                    bubbleMaterial=new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                    bubbleMaterial.SetColor("_BaseColor",new Color(.35f,.85f,.9f,.22f));
                    bubbleMaterial.SetFloat("_Surface",1);bubbleMaterial.SetFloat("_Blend",0);
                    bubbleMaterial.SetFloat("_SrcBlend",5);bubbleMaterial.SetFloat("_DstBlend",10);
                    bubbleMaterial.SetFloat("_ZWrite",0);
                    bubbleMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");bubbleMaterial.renderQueue=3000;
                }
            }
            var renderer=go.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=bubbleMaterial;
            var factory=Object.FindAnyObjectByType<Factory.FactoryVisuals>();
            if(factory!=null&&factory.bubbleMesh!=null)
            {
                renderer.renderMode=ParticleSystemRenderMode.Mesh;
                renderer.mesh=factory.bubbleMesh;
            }
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>{ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV});
            renderer.sortMode=ParticleSystemSortMode.Distance;
            bubbles.Play();
        }
        void OnDestroy()
        {
            RestoreOceanSettings();
            if(Instance==this)Instance=null;if(volume!=null&&original!=null)volume.sharedProfile=original;
            if(profile!=null)Destroy(profile);if(bubbleMaterial!=null)Destroy(bubbleMaterial);
        }
    }
}
