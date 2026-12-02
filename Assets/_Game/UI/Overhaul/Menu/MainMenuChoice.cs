using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class MainMenuChoice : MonoBehaviour, IPointerEnterHandler, IPointerMoveHandler, ISelectHandler, IPointerDownHandler, ISubmitHandler
    {
        public Button button;
        public TMP_Text caption, halo;
        public MainMenuPresentation presentation;
        internal MainMenuExitDialog exitOwner;
        float focus, flash;

        public void OnPointerEnter(PointerEventData e)
        {
            if (button.IsInteractable() && EventSystem.current && (!exitOwner || exitOwner.AcceptHover(e.position)))
                EventSystem.current.SetSelectedGameObject(gameObject);
        }
        public void OnPointerMove(PointerEventData e)
        {
            if(exitOwner && e.delta.sqrMagnitude>0 && EventSystem.current.currentSelectedGameObject!=gameObject)
                OnPointerEnter(e);
        }
        public void OnSelect(BaseEventData e) { if(presentation)presentation.Select(this); }
        public void OnPointerDown(PointerEventData e) => flash = button.IsInteractable() ? 1f : 0f;
        public void OnSubmit(BaseEventData e) => flash = button.IsInteractable() ? 1f : 0f;

        public void Paint(bool selected, float blend, float inactiveAlpha = .45f)
        {
            bool available = button.interactable;
            focus = Mathf.Lerp(focus, selected && available ? 1 : 0, blend);
            flash = Mathf.MoveTowards(flash, 0, Time.unscaledDeltaTime * 6);
            Color tint = Color.Lerp(new Color(.74f,.81f,.82f), new Color(.97f,.99f,1), focus);
            tint.a = Mathf.Lerp(caption.color.a, available ? 1 : inactiveAlpha, blend);
            caption.color = tint;
            halo.alpha = available ? .24f * focus + .18f * flash : 0;
        }
    }
}
