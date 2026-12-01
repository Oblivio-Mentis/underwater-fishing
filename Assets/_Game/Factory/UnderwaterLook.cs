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
        float nextCamera;
        void Awake()
        {
            Instance=this;
            SaveOceanSettings();
            // Regional photographic overlays use higher priorities; the ocean owns only
            // the base global profile. Additive deck optics must never become its target.
            var volumes=Object.FindObjectsByType<Volume>();
            foreach(var candidate in volumes)
                if(candidate.isGlobal && candidate.sharedProfile && (!volume || candidate.priority<volume.priority))
                    volume=candidate;
            if(!volume && volumes.Length>0)volume=volumes[0];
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
                    var data=camera.GetUniversalAdditionalCameraData();data.renderPostProcessing=true;
                    // Smooth water gradients band badly at 8 bits; the camera dither keeps
                    // the volumetric in-scatter and the column free of horizontal steps.
                    data.dithering=true;data.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
                    BindDiveLamp(camera.transform);
                    WaterlineLens.Attach(camera);
                }
            }
            viewed=player!=null && player.Spectating!=null?player.Spectating:player;
            if(camera && viewed && root?.Page==UI.UiPage.None)
                DiverMotor.PresentBreathing(viewed,camera.transform,IsEyeUnderwater(),breathPhase);
        }
        void OnDestroy()
        {
            RestoreOceanSettings();
            if(Instance==this)Instance=null;if(volume!=null&&original!=null)volume.sharedProfile=original;
            if(profile!=null)Destroy(profile);
        }
    }
}
