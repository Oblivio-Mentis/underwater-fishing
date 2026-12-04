using UnityEngine;
using UnityEngine.EventSystems;

namespace Raid.UI
{
    public sealed class MainMenuPresentation : MonoBehaviour
    {
        public KrakenComposition composition;
        public CanvasGroup main, panel, brand, titles;
        public SettingsPage settings;
        public CampaignSelectionView campaignSelection;
        public CreateSessionView creation;
        public JoinSessionView joining;
        public MainMenuChoice[] choices;
        public RectTransform marker;
        [Min(.01f)] public float pageFade = .2f, focusFade = .11f;
        MainMenuChoice selected, lastMain;
        internal MainMenuChoice heldChoice;
        CanvasGroup target;
        CanvasGroup[] groups;
        UiPage page;
        bool initialized, snapFocus;
        bool Reduced => UiRoot.Instance && UiRoot.Instance.Settings.reduceInterfaceMotion;

        public void Open(UiPage next, bool connected)
        {
            page = next;
            target = next switch {
                UiPage.Main => main, UiPage.CampaignSelection => campaignSelection.group, UiPage.CreateSession => creation.group,
                UiPage.JoinSession => joining.group, UiPage.Settings=>settings.group, _ => panel
            };
            bool sharedTitle = target != panel;
            bool ocean = !connected && (sharedTitle || next==UiPage.Connection);
            bool fade = initialized && composition.gameObject.activeSelf && ocean && !Reduced && isActiveAndEnabled;
            initialized = true;
            composition.gameObject.SetActive(ocean);
            groups ??= campaignSelection ? new[] { main, campaignSelection.group, creation.group, joining.group, settings.group, panel } :
                new[] { main, creation.group, joining.group, settings.group, panel };
            foreach (var group in groups) {
                bool active = group == target;
                group.interactable = active;
                if (!fade) group.alpha = active ? 1 : 0;
                group.blocksRaycasts = active && group.alpha > .01f;
                SetVisible(group,active);
            }
            if (!fade) titles.alpha=next==UiPage.Settings ? 0 : 1;
            SetVisible(titles,next!=UiPage.Settings);
            if (!fade) brand.alpha = sharedTitle ? 1 : 0;
            SetVisible(brand,sharedTitle);
            snapFocus = true;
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
            if (!target) return;
            float step = Reduced ? 1 : Time.unscaledDeltaTime*2 / Mathf.Max(.01f,pageFade);
            bool clear=true;
            foreach (var group in groups) {
                if (group==target) continue;
                Fade(group,false,step);
                clear &= group.alpha<=.001f;
            }
            if(clear) Fade(target,true,step);
            target.blocksRaycasts = target.alpha > .01f;
            Fade(brand,target!=panel,step);
            Fade(titles,page!=UiPage.Settings,step);
            if (!brand.gameObject.activeSelf) return;

            float blend = snapFocus || Reduced ? 1 : 1-Mathf.Exp(-Time.unscaledDeltaTime*3/Mathf.Max(.01f,focusFade));
            if (!heldChoice && page==UiPage.Main && (!selected || !selected.button.IsInteractable())) RestoreFocus();
            var active = heldChoice ? heldChoice : (selected && selected.button.IsInteractable() && (!EventSystem.current ||
                EventSystem.current.currentSelectedGameObject==selected.gameObject) ? selected : null);
            foreach (var item in choices) item.Paint(item == active,blend);
            if (campaignSelection) campaignSelection.Paint(active,blend);
            creation.enter.Paint(creation.enter == active,blend);
            creation.back.Paint(creation.back == active,blend);
            joining.steam.Paint(joining.steam==active,blend,joining.Online ? .85f : .45f);
            joining.connect.Paint(joining.connect==active,blend);
            joining.back.Paint(joining.back==active,blend);
            settings.Paint(active,blend);
            bool show = active && target!=panel && !settings.InGame && (page!=UiPage.Settings || active==settings.back || active==settings.apply);
            marker.gameObject.SetActive(show);
            if (show) {
                var rect=(RectTransform)brand.transform;
                var position=rect.InverseTransformPoint(active.transform.position);
                float y=(position.y-rect.rect.yMin)/rect.rect.height;
                float x=(position.x-rect.rect.xMin)/rect.rect.width-.012f;
                Vector2 anchor=Vector2.Lerp(marker.anchorMin,new Vector2(x,y),blend);
                marker.anchorMin = marker.anchorMax = anchor;
                marker.GetComponent<UnityEngine.UI.Graphic>().canvasRenderer.SetAlpha(target.alpha);
            }
            snapFocus=false;
        }

        void OnDisable() => initialized=false;
    }
}
