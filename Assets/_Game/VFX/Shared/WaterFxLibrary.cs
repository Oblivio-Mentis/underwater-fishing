using System;
using UnityEngine;

namespace Raid.Vfx
{
    public enum WaterFxKind { MicroBubbles, BubbleBurst, BubbleStream, LargeBubbles, TailWash, Jet, Silt, Energy, Mechanical, Ink, Impact, Feedback, FlankBubbleCluster, ShoalBubbleCluster }

    public enum FishingWaterForm { Profile, Crescent, Ribbon, Fan }

    [Serializable]
    public struct FishingWaterStyle
    {
        public FishingWaterForm form;
        [Tooltip("Requested births for a unit-strength impulse before LOD and budgets. Zero uses the family setting.")]
        [Min(0)] public int count;
        [Tooltip("Multipliers. Zero inherits the library setting.")]
        [Min(0)] public float lifetime, length, width, contrast, speed;
        [Tooltip("Allow this pulse to use the slots held for hook contact, a strong stroke or landing.")]
        public bool priority;

        internal static float Multiplier(float value) => value>0 ? value : 1f;
    }

    [CreateAssetMenu(menuName = "RAID/VFX/Water and contact library")]
    public sealed class WaterFxLibrary : ScriptableObject
    {
        public enum Family { Water, Turbulence, Silt, Energy, Mechanical, Organic, Impact, Feedback }
        [Serializable] public sealed class Style
        {
            public string name;
            public WaterFxKind kind;
            public Family family;
            public Material material;
            public Mesh mesh;
            [Tooltip("Crescent, twisted ribbon and split crest, in FishingWaterForm order. All variants use this family’s shared renderer.")]
            public Mesh[] fishingForms;
            [Tooltip("Extra live particles reserved for important fishing events in this family.")]
            [Min(0)] public int fishingCapacityReserve;
            public Color tint=Color.white;
            public bool needsWater=true;
            [Min(1)] public int count=4, capacity=80;
            [Min(1)] public float visibleDistance=32;
            public Vector2 size=new(.03f,.09f), lifetime=new(.4f,1.2f), speed=new(.16f,.84f);
            [Range(0,1)] public float spread=.3f, inheritance=.25f;
            [Min(0)] public float drag=1.5f;
            public float rise=.30f, current=1;
            [Range(0,1)] public float fadeIn=.12f, fadeOut=.51f;
            [Range(0,2)] public float curl=.09f;
            public Vector3 axes=Vector3.one;
        }
        [Tooltip("Particles that can be born in a single rendered frame across all active families.")]
        [Min(4)] public int frameBudget=144;
        [Tooltip("Part of the frame budget kept available when ambient emitters are busy.")]
        [Min(0)] public int fishingFrameReserve=48;
        [Tooltip("World-space ambient current in m/s. The horizontal axis follows the kelp swell.")]
        public Vector3 current=new(.14f,0,.06f);
        public Style[] styles;
    }
}
