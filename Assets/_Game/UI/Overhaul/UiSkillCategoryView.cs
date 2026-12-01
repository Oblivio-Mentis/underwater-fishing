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
        internal void Animate(float dt,float wave)
        {
            target ??= button.GetComponent<InstrumentTarget>();
            focus=Mathf.MoveTowards(focus,target && target.IsHovered ? 1 : 0,dt*7);
            float breath = UiRoot.Instance.Settings.reduceInterfaceMotion ? 0 :
                Mathf.Sin(Time.unscaledTime * 1.05f - branch * .72f);
            tentacle.canvasRenderer.SetAlpha(.74f + .23f * focus + .025f * breath);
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
