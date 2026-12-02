using UnityEngine;

namespace Raid.UI
{
    [CreateAssetMenu(menuName="RAID/UI/Interaction prompt")]
    public sealed class InteractionPromptStyle : ScriptableObject
    {
        public Shader contour;
        [Header("Canvas units at the HUD reference resolution")]
        public Vector2 offset=new(105,-64);
        [Min(4)] public float safeMargin=12;
        [Range(.35f,1.3f)] public float strokeRadius=.66f;
        [Range(0,.50f)] public float halo=.21f;
        [Range(0,.7f)] public float backing=.37f;
        [Range(14,24)] public float actionSize=19;
        [Range(170,330)] public float maxActionWidth=243;
        [Header("Unscaled seconds")]
        [Min(.01f)] public float showTime=.16f, hideTime=.12f, changeTime=.10f;
    }
}
