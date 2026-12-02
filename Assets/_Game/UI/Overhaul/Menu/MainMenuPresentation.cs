using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class MainMenuPresentation : MonoBehaviour
    {
        public KrakenComposition composition;
        public CanvasGroup main, panel;
        public MainMenuChoice[] choices;
        public RectTransform marker;
        [Min(.01f)] public float pageFade = .2f, focusFade = .11f;
        MainMenuChoice selected;
        bool onMain, initialized, snapFocus;
        bool Reduced => UiRoot.Instance && UiRoot.Instance.Settings.reduceInterfaceMotion;

        public void Open(UiPage page, bool connected)
        {
            onMain = page == UiPage.Main;
            bool ocean = onMain || (!connected && (page == UiPage.Connection || page == UiPage.Settings));
            bool fade = initialized && composition.gameObject.activeSelf && ocean && !Reduced && isActiveAndEnabled;
            initialized = true;
            composition.gameObject.SetActive(ocean);
            SetInput(main, onMain);
            SetInput(panel, !onMain);
            if (!fade)
            {
                main.alpha = onMain ? 1 : 0;
                panel.alpha = 1 - main.alpha;
            }
            UpdatePage(main, onMain, 0);
            UpdatePage(panel, !onMain, 0);
            snapFocus = true;
        }

        static void SetInput(CanvasGroup group, bool active)
        {
            group.interactable = active;
            group.blocksRaycasts = active;
        }

        static void UpdatePage(CanvasGroup group, bool show, float step)
        {
            group.alpha = Mathf.MoveTowards(group.alpha, show ? 1 : 0, step);
            bool visible = show || group.alpha > .001f;
            if (group.gameObject.activeSelf != visible) group.gameObject.SetActive(visible);
        }

        public void Select(MainMenuChoice choice) => selected = choice;

        public void RestoreFocus()
        {
            if (!onMain || !EventSystem.current) return;
            if (!selected || !selected.button.IsInteractable())
                foreach (var item in choices) if (item.button.IsInteractable()) { selected = item; break; }
            if (selected) EventSystem.current.SetSelectedGameObject(selected.gameObject);
        }

        void LateUpdate()
        {
            float step = Reduced ? 1 : Time.unscaledDeltaTime / Mathf.Max(.01f, pageFade);
            UpdatePage(main, onMain, step);
            UpdatePage(panel, !onMain, step);
            if (!main.gameObject.activeSelf) return;
            float blend = snapFocus || Reduced ? 1 : 1 - Mathf.Exp(-Time.unscaledDeltaTime * 3 / Mathf.Max(.01f, focusFade));
            if (onMain && (!selected || !selected.button.interactable) && main.interactable) RestoreFocus();
            foreach (var item in choices) item.Paint(item == selected, blend);
            if (selected)
            {
                float y = ((RectTransform)selected.transform).anchorMin.y;
                Vector2 anchor = new(marker.anchorMin.x, Mathf.Lerp(marker.anchorMin.y, y, blend));
                marker.anchorMin = marker.anchorMax = anchor;
            }
            snapFocus = false;
        }

        void OnDisable() => initialized = false;
    }
}
