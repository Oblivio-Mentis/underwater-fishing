using UnityEngine;

namespace Raid.Nereid
{
    [CreateAssetMenu(menuName = "RAID/NEREID water and kelp")]
    public sealed class NereidWaterTuning : ScriptableObject
    {
        [System.Serializable]
        public struct PassingSchool
        {
            public Vector3 centre, pathRadii;
            [Range(2,32)] public int fish;
            [Min(.01f)] public float length;
            [Tooltip("Signed angular speed in radians per second")] public float angularSpeed;
        }

        [Tooltip("Centre of the silver school seen beyond the shelf arch, in world metres.")]
        public Vector3 outerSilverSchool=new(83f,-3.6f,-87f);

        [Tooltip("Distant schools on the first fishing ground. Centres and path radii are in world metres.")]
        public PassingSchool[] passingSchools = System.Array.Empty<PassingSchool>();

        [Tooltip("World X, Z, half length and half width in metres. Each grove has an open central channel.")]
        public Vector4[] groves;
        [Tooltip("Sparse holdfasts on the banks of the second fishing ground.")]
        public Vector4[] deepGroves=System.Array.Empty<Vector4>();
        [Range(3,24)] public int holdfastsPerBank = 10;
        public Vector2 bladeHeight = new(3.2f,6.8f);
        [Min(.5f)] public float passageHalfWidth = 1.3f;
        [Min(.2f)] public float bendRadius = 2f;
        [Min(0)] public float bendMetres = 1.05f;
        [Min(10)] public float kelpVisibility = 42f;
        [Range(64,1024)] public int localFlakes = 480;
        [Range(16,160)] public int lampFlakes = 100;
        [Min(2)] public float localExtent = 9f;
        [Min(2)] public float lampExtent = 7f;
        [Range(0,1)] public float shallowDensity = .76f;
        [Range(0,1)] public float deepDensity = 1f;

        [Header("Suspended water layers")]
        [Tooltip("Large organic particles near the eye: strong parallax, fading before the lens.")]
        [Range(32,600)] public int nearFlakes = 360;
        [Min(2)] public float nearExtent = 6.5f;
        [Tooltip("Plankton and organic detritus carried by the current, readable inside lamps.")]
        [Range(128,2000)] public int midFlakes = 1100;
        [Min(8)] public float midExtent = 26f;
        [Tooltip("A faint, far density field. Kept low so it never reads as snow.")]
        [Range(0,300)] public int farFlakes = 110;
        [Min(20)] public float farExtent = 70f;
    }
}
