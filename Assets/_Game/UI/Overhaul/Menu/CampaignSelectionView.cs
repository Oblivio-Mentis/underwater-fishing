using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class CampaignSelectionView : MonoBehaviour
    {
        public CanvasGroup group;
        public CanvasGroup slotGroup;
        public MainMenuChoice newGame, continueGame, back;
        public MainMenuChoice[] slots;
        public MainMenuChoice slotsBack;
        public TMP_Text status, slotTitle;
        public TMP_Text[] slotStatuses;
        UiRoot app;
        CreateSessionView creation;
        CampaignSave observed;
        int slot = 1;

        internal void Bind(UiRoot root, CreateSessionView createSession)
        {
            app = root;
            creation = createSession;
            newGame.button.onClick.AddListener(SelectNew);
            continueGame.button.onClick.AddListener(SelectContinue);
            back.button.onClick.AddListener(app.ClosePanel);
            slotsBack.button.onClick.AddListener(app.ClosePanel);
            for (int i = 0; i < slots.Length; i++)
            {
                int index = i;
                slots[i].button.onClick.AddListener(() => SelectSlot(index));
                SetNavigation(slots[i].button, i == 0 ? slotsBack.button : slots[i - 1].button,
                    i == slots.Length - 1 ? slotsBack.button : slots[i + 1].button);
            }
            SetNavigation(slotsBack.button, slots[slots.Length - 1].button, slots[0].button);
        }

        internal void OpenSlots()
        {
            bool separateCli = RaidWorld.UsesSeparateCliCampaign;
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i].button.interactable = !separateCli;
                if (separateCli) { slotStatuses[i].text = ""; continue; }
                var saved = Inspect(i + 1);
                slotStatuses[i].text = saved.State switch
                {
                    CampaignSaveState.Valid => UiText.CampaignSlotDetails(saved, app.Context.World?.tuning),
                    CampaignSaveState.Legacy => UiText.CampaignLegacy,
                    CampaignSaveState.Missing => saved.HasArtifacts ? UiText.CampaignSlotRemnants : UiText.CampaignSlotEmpty,
                    _ => UiText.CampaignSlotUnavailable
                };
            }
            if (separateCli) slotStatuses[0].text = UiText.CampaignCliUnavailable;
        }

        void SelectSlot(int index)
        {
            if (app.Page != UiPage.CampaignSlots || slotGroup.alpha <= .01f || !slots[index].button.IsInteractable()) return;
            if (app.Context.Session?.CanStartConnection != true)
            {
                app.Toast(UiText.NetworkPending);
                return;
            }
            slot = index + 1;
            var selected = Inspect(slot);
            if (selected.State == CampaignSaveState.Missing && !selected.HasArtifacts)
            {
                creation.SelectCampaign(selected, true, slot, UiPage.CampaignSlots);
                app.ShowPage(UiPage.CreateSession);
                return;
            }
            app.ShowPage(UiPage.CampaignSelection);
        }

        internal void Open()
        {
            slotTitle.text = UiText.CampaignSlot(slot);
            observed = Inspect(slot);
            Refresh();
        }

        CampaignSave Inspect(int selectedSlot)
            => CampaignSave.Inspect(CampaignSave.PathForSlot(RaidWorld.ActiveCampaignPath(), selectedSlot), app.Context.World?.progression);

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
                CampaignSaveState.Legacy => UiText.CampaignLegacy,
                CampaignSaveState.Interrupted => UiText.CampaignRecovery(observed.RecoveryLocation),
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
            var first = app.Page == UiPage.CampaignSlots ?
                (slots[slot - 1].button.IsInteractable() ? slots[slot - 1].button : slotsBack.button) :
                newGame.button.IsInteractable() ? newGame.button : continueGame.button.IsInteractable() ? continueGame.button : back.button;
            if (first.IsInteractable()) EventSystem.current?.SetSelectedGameObject(first.gameObject);
        }

        bool CanSelect(Button button) => app.Page == UiPage.CampaignSelection && !app.HasDialog && !app.menu.exitDialog.Visible &&
            group.alpha > .01f && button.IsInteractable() && app.Context.Session?.CanStartConnection == true;

        void SelectNew()
        {
            if (!CanSelect(newGame.button)) return;
            var selected = observed = Inspect(slot);
            Refresh();
            if (!selected.CanStartNew) { Focus(); return; }
            if (selected.HasArtifacts) app.menu.exitDialog.OpenCampaign(newGame, slot, () => Select(selected, true));
            else Select(selected, true);
        }

        void SelectContinue()
        {
            if (CanSelect(continueGame.button)) Select(observed, false);
        }

        void Select(CampaignSave selected, bool startNew)
        {
            if (app.Page != UiPage.CampaignSelection || app.Context.Session?.CanStartConnection != true) return;
            observed = Inspect(slot);
            if (!selected.Matches(observed))
            {
                Refresh();
                Focus();
                app.Toast(UiText.CampaignChanged, true);
                return;
            }
            creation.SelectCampaign(selected, startNew, slot, UiPage.CampaignSelection);
            app.ShowPage(UiPage.CreateSession);
        }

        internal void Paint(MainMenuChoice active, float blend)
        {
            newGame.Paint(newGame == active, blend);
            continueGame.Paint(continueGame == active, blend);
            back.Paint(back == active, blend);
            foreach (var choice in slots) choice.Paint(choice == active, blend);
            slotsBack.Paint(slotsBack == active, blend);
        }
    }
}
