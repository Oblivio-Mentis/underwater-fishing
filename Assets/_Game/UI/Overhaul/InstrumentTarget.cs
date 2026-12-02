using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    [RequireComponent(typeof(Button))]
    public sealed class InstrumentTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        public InstrumentFrame frame;
        public Image art;
        public TMPro.TMP_Text label;
        [System.NonSerialized] public bool selected;
        Button control;
        bool inside, down;
        internal bool IsHovered => inside;
        internal bool IsPressed => inside && down;
        public void OnPointerDown(PointerEventData data) => down = control.IsInteractable();
        public void OnPointerUp(PointerEventData data) => down = false;
        void Awake() => control = GetComponent<Button>();
        public void OnPointerEnter(PointerEventData data) => inside = true;
        public void OnPointerExit(PointerEventData data) => inside = false;
        void OnDisable() { inside = down = false; if (frame) frame.Focus(false); }
        void LateUpdate()
        {
            if (!frame) return;
            bool available = control.IsInteractable();
            float blend = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 16);
            if (art)
            {
                float target = inside && available && UiRoot.Instance?.Settings?.reduceInterfaceMotion != true ? 1.05f : 1f;
                art.rectTransform.localScale = Vector3.Lerp(art.rectTransform.localScale,Vector3.one*target,blend);
            }
            if(label) label.color=Color.Lerp(label.color,inside && available ? Color.white : selected ? UiTheme.Text : UiTheme.Muted,blend);
            frame.Focus(selected || available && inside);
            frame.canvasRenderer.SetAlpha(down && inside ? .96f : selected || available ? 1f : .62f);
        }
    }
}