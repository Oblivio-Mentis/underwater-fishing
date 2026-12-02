using UnityEngine;

namespace Raid.UI
{
    [CreateAssetMenu(menuName = "RAID/UI/Fish School")]
    public sealed class FishSchoolStyle : ScriptableObject
    {
        public Texture2D water, atlas;
        public Shader shader;
        [Header("Deep water (display colours)")]
        public Color edge = new Color32(1, 13, 23, 255);
        public Color waterLight = new Color32(10, 49, 69, 255);
        public Color coreLight = new Color32(14, 77, 102, 255);
        [Range(0, 2)] public float coreStrength = 1;
        [Range(0, 2)] public float ringStrength = 1;
        [Range(.3f, 3)] public float ringWidth = 1;

        [Header("School (fractions of the short side)")]
        [Range(10, 40)] public float orbitSeconds = 22;
        [Range(.24f, .4f)] public float radius = .326f;
        [Range(0, .018f)] public float wander = .009f;
        [Range(.65f, 1.3f)] public float fishScale = 1;
        [Range(0, 2)] public float haloStrength = 1;
        [Range(.7f, 1.5f)] public float haloWidth = 1;

        [Header("Light shafts")]
        [Range(4, 7)] public int rayCount = 6;
        [Range(0, 2)] public float rayStrength = 1;
        [Range(.55f, 1.5f)] public float rayWidth = 1;
        [Range(12, 24)] public float rayPeriod = 18;
        [Range(0, 12)] public float raySwayDegrees = 8;
        [Range(0, 6.28f)] public float rayPhase = 0;

        [Header("Suspended particles (pixels at 1080p)")]
        [Range(0, 64)] public int particles = 48;
        public Vector2 size = new Vector2(3, 10);
        public Vector2 speed = new Vector2(7, 17);
        [Range(0, 1)] public float opacity = .55f;
    }
}
