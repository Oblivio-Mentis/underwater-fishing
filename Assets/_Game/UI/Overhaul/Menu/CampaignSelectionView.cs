using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class CampaignSelectionView : MonoBehaviour
    {
        public CanvasGroup group;
        public MainMenuChoice newGame, continueGame, back;
        public TMP_Text status;
        UiRoot app;
        CreateSessionView creation;
        CampaignSave observed;

        internal void Bind(UiRoot root, CreateSessionView createSession)
        {
            app = root;
            creation = createSession;
            newGame.button.onClick.AddListener(SelectNew);
            continueGame.button.onClick.AddListener(SelectContinue);
            back.button.onClick.AddListener(app.ClosePanel);
        }

        internal void Open()
        {
            observed = RaidWorld.UsesSeparateCliCampaign ? null : Inspect();
            Refresh();
        }

        CampaignSave Inspect() => CampaignSave.Inspect(RaidWorld.ActiveCampaignPath(), app.Context.World?.progression);

        internal void Refresh()
        {
            bool canConnect = app.Context.Session?.CanStartConnection == true;
            newGame.button.interactable = canConnect && observed?.CanStartNew == true;
            continueGame.button.interactable = canConnect && observed?.State == CampaignSaveState.Valid;
            status.text = observed?.State switch
            {
                CampaignSaveState.Valid => "",
                CampaignSaveState.Missing => UiText.CampaignMissing,
                CampaignSaveState.Invalid => UiText.CampaignInvalid,
                CampaignSaveState.Interrupted => UiText.CampaignRecovery(observed.RecoveryArchive),
                CampaignSaveState.IoError => UiText.CampaignReadFailed,
                _ => UiText.CampaignCliUnavailable
            };
            status.gameObject.SetActive(status.text.Length > 0);

            var first = newGame.button.interactable ? newGame.button : back.button;
            var next = continueGame.button.interactable ? continueGame.button : back.button;
            SetNavigation(newGame.button, back.button, next);
            SetNavigation(continueGame.button, first, back.button);
            SetNavigation(back.button, continueGame.button.interactable ? next : first, first);
        }

        static void SetNavigation(Button button, Button up, Button down)
        {
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.Explicit;
            navigation.selectOnUp = up;
            navigation.selectOnDown = down;
            navigation.selectOnLeft = navigation.selectOnRight = null;
            button.navigation = navigation;
        }

        internal void Focus()
        {
            var first = newGame.button.IsInteractable() ? newGame.button :
                continueGame.button.IsInteractable() ? continueGame.button : back.button;
            if (first.IsInteractable()) EventSystem.current?.SetSelectedGameObject(first.gameObject);
        }

        bool CanSelect(Button button) => app.Page == UiPage.CampaignSelection && !app.HasDialog && !app.menu.exitDialog.Visible &&
            group.alpha > .01f && button.IsInteractable() && app.Context.Session?.CanStartConnection == true;

        void SelectNew()
        {
            if (!CanSelect(newGame.button)) return;
            var selected = observed = Inspect();
            Refresh();
            if (!selected.CanStartNew) { Focus(); return; }
            if (selected.HasArtifacts) app.menu.exitDialog.OpenCampaign(newGame, () => Select(selected, true));
            else Select(selected, true);
        }

        void SelectContinue()
        {
            if (CanSelect(continueGame.button)) Select(observed, false);
        }

        void Select(CampaignSave selected, bool startNew)
        {
            if (app.Page != UiPage.CampaignSelection || app.Context.Session?.CanStartConnection != true) return;
            observed = Inspect();
            if (!selected.Matches(observed))
            {
                Refresh();
                Focus();
                app.Toast(UiText.CampaignChanged, true);
                return;
            }
            creation.SelectCampaign(selected, startNew);
            app.ShowPage(UiPage.CreateSession);
        }

        internal void Paint(MainMenuChoice active, float blend)
        {
            newGame.Paint(newGame == active, blend);
            continueGame.Paint(continueGame == active, blend);
            back.Paint(back == active, blend);
        }
    }
}
