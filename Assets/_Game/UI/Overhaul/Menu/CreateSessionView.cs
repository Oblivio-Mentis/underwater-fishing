using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class CreateSessionView : MonoBehaviour
    {
        public CanvasGroup group;
        public TMP_Text code;
        public Button copy;
        public CopyCodeIcon icon;
        public MainMenuChoice enter, back;
        UiRoot app;
        bool pending, wasReady;
        string revealedId;
        float reveal, copied;
        CampaignSave campaign;
        bool startNew;
        int slot;
        internal UiPage BackPage { get; private set; } = UiPage.CampaignSelection;
        SteamLobby Lobby => app.Context.Session?.lobby;

        public void Bind(UiRoot root)
        {
            app = root;
            copy.onClick.AddListener(Copy);
            enter.button.onClick.AddListener(Enter);
            back.button.onClick.AddListener(root.ClosePanel);
        }

        public void Begin()
        {
            StopAllCoroutines();
            pending = true;
            wasReady = false;
            revealedId = null;
            copied = 0;
            Refresh();
            StartCoroutine(Prepare());
        }

        internal void SelectCampaign(CampaignSave selected, bool newGame, int selectedSlot, UiPage backPage)
        {
            campaign = selected;
            startNew = newGame;
            slot = selectedSlot;
            BackPage = backPage;
        }

        internal void Close()
        {
            StopAllCoroutines();
            pending = false;
            campaign = null;
            startNew = false;
            slot = 0;
            BackPage = UiPage.CampaignSelection;
        }

        IEnumerator Prepare()
        {
            yield return null;
            if (app.Page != UiPage.CreateSession) yield break;
            pending = false;
            Lobby?.Prepare();
            Refresh();
        }

        void Enter()
        {
            if (app.Page != UiPage.CreateSession || !enter.button.IsInteractable()) return;
            Lobby?.EnterPrepared(campaign, startNew, slot);
            Refresh();
        }

        void Copy()
        {
            if (app.Page != UiPage.CreateSession || !copy.IsInteractable() ||
                !Lobby || !Lobby.TryGetPreparedId(out string id)) return;
            GUIUtility.systemCopyBuffer = id;
            copied = .65f;
            icon.SetFeedback(1);
        }

        public void Focus()
        {
            var target = enter.button.interactable ? enter.button : back.button;
            if (target.IsInteractable()) EventSystem.current?.SetSelectedGameObject(target.gameObject);
        }

        public void Refresh()
        {
            var lobby = Lobby;
            var phase = lobby ? lobby.State : SteamLobby.Phase.Idle;
            bool starting = !pending && phase is (SteamLobby.Phase.Starting or SteamLobby.Phase.InGame);
            string id = "";
            bool ready = !pending && lobby && lobby.TryGetPreparedId(out id);
            string shown = ready ? id : starting ? lobby.LobbyId : "";
            string message = pending || phase == SteamLobby.Phase.Creating ? UiText.PreparingSession :
                lobby && phase == SteamLobby.Phase.Error ? lobby.ErrorText : UiText.SessionUnavailable;
            code.text = shown.Length > 0 ? shown : message;
            bool error = phase == SteamLobby.Phase.Error;
            code.fontSize = error ? 23 : 38;
            code.textWrappingMode = error ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            if (revealedId != shown) { revealedId = shown; reveal = shown.Length > 0 ? 0 : 1; }
            copy.interactable = ready;
            icon.gameObject.SetActive(shown.Length > 0);
            enter.button.interactable = ready && lobby.CanEnter;
            back.button.interactable = !starting;
            var nav = back.button.navigation;
            nav.selectOnUp = enter.button.interactable ? enter.button : back.button;
            nav.selectOnDown = ready ? copy : back.button;
            back.button.navigation = nav;
            if (ready != wasReady) Focus();
            wasReady = ready;
            var r = (RectTransform)copy.transform;
            r.anchoredPosition = new Vector2(code.preferredWidth + 4,0);
        }

        void Update()
        {
            if (!app) return;
            reveal = Mathf.MoveTowards(reveal,1,app.Settings.reduceInterfaceMotion ? 1 : Time.unscaledDeltaTime*7);
            code.alpha = reveal;
            copied = Mathf.Max(0,copied-Time.unscaledDeltaTime);
            icon.SetFeedback(Mathf.SmoothStep(0,1,Mathf.Clamp01(copied/.16f)));
        }
    }
}
