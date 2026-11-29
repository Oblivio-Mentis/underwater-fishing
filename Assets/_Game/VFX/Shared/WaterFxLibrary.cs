using System;
using UnityEngine;

namespace Raid.Vfx
{
    public enum WaterFxKind { MicroBubbles, BubbleBurst, BubbleStream, LargeBubbles, TailWash, Jet, Silt, Energy, Mechanical, Ink, Impact, Feedback }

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
        [Min(4)] public int frameBudget=96;
        [Tooltip("World-space ambient current in m/s. The horizontal axis follows the kelp swell.")]
        public Vector3 current=new(.14f,0,.06f);
        public Style[] styles;
    }
}
