using System;
using UnityEngine;

namespace Raid
{
    // One authored state of the sea and ship grading. Values live in a Resources asset so the
    // art pass can be tuned without touching code; the runtime falls back to the same numbers
    // if the asset is missing.
    [CreateAssetMenu(menuName="RAID/Underwater Grading")]
    public sealed class UnderwaterGrading : ScriptableObject
    {
        [Serializable]
        public sealed class State
        {
            public string label="";
            public Color sky=new(.17f,.29f,.34f),equator=new(.11f,.20f,.25f),ground=new(.07f,.12f,.15f);
            public Color tintTop=new(.024f,.118f,.154f),tintBottom=new(.027f,.076f,.123f);
            public float fogTop=.042f,fogBottom=.052f;
            public float exposureTop=.10f,exposureBottom=-.05f;
            public float saturationTop=-10f,saturationBottom=-14f;
            public float contrastTop=10f,contrastBottom=12f;
            public float vignette=.16f;
            public float oceanFill=.20f;
            public float bloom=.24f,bloomThreshold=1.05f;
            public Vector4 clarityTop=new(.00136f,1.17f,.68f,0);
            public Vector4 clarityBottom=new(.0023f,1.17f,.68f,0);
            [Tooltip("Per-channel extinction in 1/m (red, green, blue). Absorption and scattering of the daylight path.")]
            public Vector3 extinctionTop=new(.020f,.0125f,.0100f);
            public Vector3 extinctionBottom=new(.030f,.019f,.015f);
            [Tooltip("Share of the directional light entering the water in-scatter, relative to the authored palette.")]
            [Range(0f,2f)] public float sunScatter=1f;
            [Tooltip("Henyey-Greenstein anisotropy of the scattered daylight. Higher concentrates shafts ahead of the eye.")]
            [Range(-.9f,.9f)] public float sunPhase=.62f;
        }

        public enum VolumetricQuality { Low, Medium, High }

        public State deck=new()
        {
            label="Dry NEREID",
            sky=new(.19f,.23f,.25f),equator=new(.13f,.26f,.30f),ground=new(.07f,.13f,.18f),
            tintTop=new(.075f,.23f,.29f),tintBottom=new(.075f,.23f,.29f),
            fogTop=.011f,fogBottom=.011f,
            exposureTop=.12f,exposureBottom=.12f,
            saturationTop=-5f,saturationBottom=-5f,
            contrastTop=8f,contrastBottom=8f,
            vignette=.16f,oceanFill=1.5f,bloom=.16f,bloomThreshold=1.22f
        };
        public State airlock=new()
        {
            label="Flooding airlock",
            sky=new(.10f,.18f,.22f),equator=new(.07f,.13f,.17f),ground=new(.05f,.09f,.11f),
            tintTop=new(.030f,.105f,.140f),tintBottom=new(.030f,.095f,.130f),
            fogTop=.030f,fogBottom=.034f,
            exposureTop=.10f,exposureBottom=.06f,
            saturationTop=-8f,saturationBottom=-9f,
            contrastTop=9f,contrastBottom=9f,
            vignette=.14f,oceanFill=.35f
        };
        public State shallow=new()
        {
            label="Depth I — reef shelf",
            sky=new(.145f,.265f,.3f),equator=new(.071f,.159f,.19f),ground=new(.035f,.08f,.103f),
            tintTop=new(.016f,.077f,.091f),tintBottom=new(.008f,.04f,.06f),
            fogTop=.029f,fogBottom=.041f,
            exposureTop=.075f,exposureBottom=-0.015f,
            saturationTop=-2,saturationBottom=-4,
            contrastTop=10,contrastBottom=12,
            vignette=.11f,oceanFill=.235f,bloom=.19f,bloomThreshold=1.18f,
            clarityTop=new(.00088f,1.06f,.61f,0),clarityBottom=new(.00143f,1.04f,.66f,0)
        };
        public State abyss=new()
        {
            label="Depth II — needle rift",
            sky=new(.092f,.15f,.186f),equator=new(.053f,.098f,.133f),ground=new(.028f,.059f,.076f),
            tintTop=new(.013f,.056f,.07f),tintBottom=new(.009f,.039f,.056f),
            fogTop=.059f,fogBottom=.07f,
            exposureTop=.14f,exposureBottom=.04f,
            saturationTop=-6,saturationBottom=-9,
            contrastTop=11,contrastBottom=13,
            vignette=.17f,oceanFill=.055f,
            bloom=.23f,bloomThreshold=1.22f,
            clarityTop=new(.0052f,1.015f,.94f,0),clarityBottom=new(.0079f,1.02f,.97f,0)
        };

        [Header("Water during base defense")]
        [Range(.05f,1f),Tooltip("Daylight left on unlit reef surfaces at the peak of the raid.")]
        public float defenseReefDaylight=.23f;
        [Range(.05f,1f)] public float defenseAmbientGain=.24f;
        [Range(.05f,1f)] public float defenseFillGain=.21f;
        [Range(0f,2f),Tooltip("Exposure reduction during a raid, in stops. HUD is unaffected.")]
        public float defenseExposureStops=.80f;
        [Tooltip("Scene-linear colour of the backlit shelf seen behind the attackers.")]
        public Color defenseShelfTint=new(.007f,.030f,.048f);
        [Tooltip("Scene-linear colour of the shaded water in the deep rift.")]
        public Color defenseRiftTint=new(.005f,.021f,.038f);
        [Min(0)] public float defenseAddedExtinction=.0022f;
        [Min(0)] public float defenseAddedFog=.014f;

        [Header("Volumetric water scattering")]
        [Tooltip("Diagnostic switch. When off, materials fall back to their own distance fade.")]
        public bool volumetricScattering=true;
        public VolumetricQuality volumetricQuality=VolumetricQuality.Medium;
        [Min(10),Tooltip("Longest optical path integrated per pixel, in metres.")]
        public float volumetricDistance=95f;
        [Range(0f,2f),Tooltip("Overall gain of the in-scattered daylight and lamps.")]
        public float volumetricGain=1f;
        [Range(0f,1f),Tooltip("Share of lamp light that scatters in the water around the beam.")]
        public float lampScatter=.35f;

        public int VolumetricSteps=>volumetricQuality==VolumetricQuality.Low?12:
            volumetricQuality==VolumetricQuality.High?32:20;

        public State Deck=>deck;
        public State Airlock=>airlock;
        public State Shallow=>shallow;
        public State Abyss=>abyss;

        void OnValidate()=>EnsureOptics();

        // Older serialized assets predate the spectral optics. Fill only the values
        // the asset never carried, so an authored profile is never overwritten.
        void EnsureOptics()
        {
            Ensure(deck,new(.020f,.020f,.020f),new(.020f,.020f,.020f));
            Ensure(airlock,new(.018f,.011f,.009f),new(.020f,.013f,.010f));
            Ensure(shallow,new(.020f,.0125f,.010f),new(.030f,.019f,.015f));
            Ensure(abyss,new(.075f,.045f,.036f),new(.095f,.058f,.047f));
        }

        static void Ensure(State state,Vector3 top,Vector3 bottom)
        {
            if(state==null)return;
            if(state.extinctionTop.sqrMagnitude<1e-12f)state.extinctionTop=top;
            if(state.extinctionBottom.sqrMagnitude<1e-12f)state.extinctionBottom=bottom;
        }

        static UnderwaterGrading cached;
        public static UnderwaterGrading Active
        {
            get
            {
                if(cached!=null)return cached;
                cached=Resources.Load<UnderwaterGrading>("UnderwaterGrading");
                if(cached==null)cached=CreateInstance<UnderwaterGrading>();
                cached.EnsureOptics();
                return cached;
            }
        }
    }
}
