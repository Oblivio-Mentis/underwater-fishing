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
        internal TentacleInk Ink => tentacle.GetComponent<TentacleInk>();
        CanvasGroup appearance;
        internal void SetAppearance(Color accent, bool comingSoon)
        {
            if (!appearance && !TryGetComponent(out appearance)) appearance = gameObject.AddComponent<CanvasGroup>();
            appearance.alpha = comingSoon ? .58f : 1f;
            crown.color = rim.color = tentacle.color = comingSoon ? Color.Lerp(accent, Color.black, .44f) : accent;
            icon.color = caption.color = UiTheme.Text;
        }
        internal bool Hovered => target && target.IsHovered;
        void Awake() => target = button.GetComponent<InstrumentTarget>();
    }
}