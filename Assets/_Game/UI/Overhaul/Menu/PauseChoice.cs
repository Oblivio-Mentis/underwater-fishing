using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    internal sealed class PauseChoice : Button
    {
        internal PauseContour surface;
        internal TMP_Text caption;
        internal int icon;
        internal PauseMenu menu;
        float focus, press;
        bool down;
        float submitUntil;

        public override void OnMove(AxisEventData e)
        {
            if (menu.TakeNavigation(e)) base.OnMove(e);
            e.Use();
        }

        public override void OnPointerEnter(PointerEventData e)
        {
            base.OnPointerEnter(e);
            if (IsInteractable() && EventSystem.current) EventSystem.current.SetSelectedGameObject(gameObject);
        }
        public override void OnPointerDown(PointerEventData e)
        {
            base.OnPointerDown(e);
            down = e.button == PointerEventData.InputButton.Left;
        }
        public override void OnPointerUp(PointerEventData e)
        {
            base.OnPointerUp(e);
            down = false;
        }
        public override void OnSubmit(BaseEventData e)
        {
            submitUntil = Time.unscaledTime + .075f;
            base.OnSubmit(e);
        }
        protected override void OnDisable()
        {
            down = false;
            submitUntil = 0;
            base.OnDisable();
        }
        internal void Render(float dt, bool snap)
        {
            bool enabledChoice = IsInteractable();
            float target = enabledChoice && EventSystem.current && EventSystem.current.currentSelectedGameObject == gameObject ? 1 : 0;
            float next = snap ? target : Mathf.MoveTowards(focus, target, dt / .11f);
            float targetPress = enabledChoice && (down || Time.unscaledTime < submitUntil) ? 1 : 0;
            float nextPress = snap ? targetPress : Mathf.MoveTowards(press, targetPress, dt / .055f);
            if (focus == next && press == nextPress && !snap) return;
            focus = next;
            press = nextPress;
            surface.Paint(focus, press, icon);
            caption.color = new Color(.97f, .98f, .97f, enabledChoice ? .89f + .11f * focus : .55f);
        }
    }
}
