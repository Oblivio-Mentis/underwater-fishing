using UnityEngine;
using UnityEngine.EventSystems;

namespace Raid.UI
{
    public sealed class MainMenuPresentation : MonoBehaviour
    {
        public KrakenComposition composition;
        public CanvasGroup main, panel, brand;
        public CreateSessionView creation;
        public MainMenuChoice[] choices;
        public RectTransform marker;
        [Min(.01f)] public float pageFade = .2f, focusFade = .11f;
        MainMenuChoice selected, lastMain;
        UiPage page;
        bool initialized, snapFocus;
        bool Reduced => UiRoot.Instance && UiRoot.Instance.Settings.reduceInterfaceMotion;

        public void Open(UiPage next, bool connected)
        {
            page = next;
            bool onMain = page == UiPage.Main, onCreate = page == UiPage.CreateSession;
            bool ocean = onMain || onCreate || (!connected && (page == UiPage.Connection || page == UiPage.Settings));
            bool fade = initialized && composition.gameObject.activeSelf && ocean && !Reduced && isActiveAndEnabled;
            initialized = true;
            composition.gameObject.SetActive(ocean);
            SetInput(main,onMain);
            SetInput(creation.group,onCreate);
            SetInput(panel,!onMain && !onCreate);
            if (!fade) {
                main.alpha = onMain ? 1 : 0;
                creation.group.alpha = onCreate ? 1 : 0;
                panel.alpha = onMain || onCreate ? 0 : 1;
                brand.alpha = onMain || onCreate ? 1 : 0;
            }
            SetVisible(main,onMain);
            SetVisible(creation.group,onCreate);
            SetVisible(panel,!onMain && !onCreate);
            SetVisible(brand,onMain || onCreate);
            snapFocus = true;
        }

        static void SetInput(CanvasGroup group, bool active)
        {
            group.interactable = active;
            group.blocksRaycasts = active;
        }

        static void SetVisible(CanvasGroup group,bool target)
        {
            bool visible = target || group.alpha > .001f;
            if (group.gameObject.activeSelf != visible) group.gameObject.SetActive(visible);
        }

        static void Fade(CanvasGroup group,bool target,float step)
        {
            group.alpha=Mathf.MoveTowards(group.alpha,target ? 1 : 0,step);
            SetVisible(group,target);
        }

        public void Select(MainMenuChoice choice)
        {
            selected=choice;
            if (page == UiPage.Main) lastMain=choice;
        }

        public void RestoreFocus()
        {
            if (page != UiPage.Main || !EventSystem.current) return;
            if (!lastMain || !lastMain.button.IsInteractable())
                foreach (var item in choices) if (item.button.IsInteractable()) { lastMain=item; break; }
            if (lastMain) EventSystem.current.SetSelectedGameObject(lastMain.gameObject);
        }

        void LateUpdate()
        {
            float step = Reduced ? 1 : Time.unscaledDeltaTime*2 / Mathf.Max(.01f,pageFade);
            bool onMain = page == UiPage.Main, onCreate = page == UiPage.CreateSession;
            var target = onMain ? main : onCreate ? creation.group : panel;
            if (main != target) Fade(main,false,step);
            if (panel != target) Fade(panel,false,step);
            if (creation.group != target) Fade(creation.group,false,step);
            if ((main == target || main.alpha <= .001f) && (panel == target || panel.alpha <= .001f) &&
                (creation.group == target || creation.group.alpha <= .001f)) Fade(target,true,step);
            Fade(brand,onMain || onCreate,step);
            if (!brand.gameObject.activeSelf) return;

            float blend = snapFocus || Reduced ? 1 : 1-Mathf.Exp(-Time.unscaledDeltaTime*3/Mathf.Max(.01f,focusFade));
            if (onMain && (!selected || !selected.button.IsInteractable())) RestoreFocus();
            foreach (var item in choices) item.Paint(item == selected,blend);
            creation.enter.Paint(creation.enter == selected,blend);
            creation.back.Paint(creation.back == selected,blend);
            bool show = selected && selected.button.IsInteractable() && (onMain || onCreate) &&
                (!EventSystem.current || EventSystem.current.currentSelectedGameObject != creation.copy.gameObject);
            marker.gameObject.SetActive(show);
            if (show) {
                float y = ((RectTransform)selected.transform).anchorMin.y;
                Vector2 anchor = new(marker.anchorMin.x,Mathf.Lerp(marker.anchorMin.y,y,blend));
                marker.anchorMin = marker.anchorMax = anchor;
                marker.GetComponent<UnityEngine.UI.Graphic>().canvasRenderer.SetAlpha(target.alpha);
            }
            snapFocus=false;
        }

        void OnDisable() => initialized=false;
    }
}
