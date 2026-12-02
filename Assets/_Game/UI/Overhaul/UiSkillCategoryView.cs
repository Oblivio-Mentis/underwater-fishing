using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace Raid.UI
{
    public sealed class UiSkillCategoryView : MonoBehaviour
    {
        public Button button;
        public InstrumentFrame rim;
        public Image crown;
        public Image icon, tentacle, focusGlow;
        public TMP_Text caption;
        [HideInInspector] public int branch;
        InstrumentTarget target;
        float focus;
        TentacleInk ink;
        internal bool Hovered => target && target.IsHovered;
        void Awake()
        {
            target = button.GetComponent<InstrumentTarget>();
            ink = tentacle.GetComponent<TentacleInk>();
        }
        void OnDisable() { focus = 0; }
        internal void Animate(float dt,float wave,bool anyHover)
        {
            bool reduced = UiRoot.Instance.Settings.reduceInterfaceMotion;
            focus = Mathf.MoveTowards(focus, Hovered ? 1 : 0, reduced ? 1 : dt * 4.5f);
            if (ink) ink.Animate(Hovered, reduced, branch);
            float breath = UiRoot.Instance.Settings.reduceInterfaceMotion ? 0 :
                Mathf.Sin(Time.unscaledTime * 1.05f - branch * .72f);
            tentacle.canvasRenderer.SetAlpha((anyHover ? .63f : .80f) + (anyHover ? .35f : .17f) * focus + .018f * breath);
            if (focusGlow)
            {
                focusGlow.color = Color.Lerp(Color.white, tentacle.color, .55f);
                focusGlow.canvasRenderer.SetAlpha(.025f + .16f * focus + .008f * wave);
            }
            icon.color=Color.Lerp(UiTheme.Text,Color.white,focus);
            caption.color=Color.Lerp(UiTheme.Text,Color.white,focus);
        }
    }
}
