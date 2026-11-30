using UnityEngine;

namespace Raid
{
    [CreateAssetMenu(menuName="RAID/VFX/Underwater blast")]
    public sealed class UnderwaterBlastLook : ScriptableObject
    {
        static UnderwaterBlastLook instance;
        internal static UnderwaterBlastLook Active => instance ? instance :
            instance=Resources.Load<UnderwaterBlastLook>("UnderwaterBlastLook");
        [Range(2,10)] public int pockets=6;
        [Min(.05f)] public float coreRadius=.48f;
        [Min(0)] public float pocketVelocity=3.6f;
        [Range(.3f,2)] public float bubbleScale=1.1f;
        [Min(0)] public float bedReach=3.2f;
        public Color frontColor=new(.51f,.81f,.91f,.60f);
        [Range(0,55), Tooltip("Background displacement at the passing front, in pixels at 1080p.")]
        public float refractionPixels=27;
        public Color flashColor=new(1f,.91f,.72f,.82f);
        [Min(.02f)] public float flashSeconds=.16f;
        [Min(0)] public float flashIntensity=6.5f;
        [Min(0)] public float flashRange=7.5f;
    }
}
