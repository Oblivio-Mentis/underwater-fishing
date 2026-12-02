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
        internal bool Hovered => target && target.IsHovered;
        void Awake() => target = button.GetComponent<InstrumentTarget>();
    }
}