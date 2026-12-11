using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class MenuView : UiView
    {
        public UiPage[] pageKeys;
        public RectTransform[] pages;
        public TMP_Text title, subtitle, footer;
        public Button back;
        public Button solo, createIntentButton, joinIntentButton, steamTab, localTab;
        public RectTransform steamSection, localSection, steamCreateSection, steamJoinSection;
        public TMP_Text mainStatus, steamState, connectionStatus, connectionBusy, crewCount, crewRole, crewLobby;
        public TMP_InputField lobbyInput, addressInput;
        public Button steamEnable, steamCreate, steamJoin, localHost, localJoin, cancel, invite, copyLobby;
        public Button createSession, joinSession, mainSettings, mainQuit, pauseResume, pauseSettings, pauseCrew, disconnect, pauseQuit;
        public UiCrewRowView[] crewRows;
        public SettingsPage settings;
        public UiSoundFeedback sound;
        public MainMenuPresentation presentation;
        public CampaignSelectionView campaignSelection;
        public CreateSessionView creation;
        public JoinSessionView joining;
        public MainMenuExitDialog exitDialog;
        public bool CreationStarting => App.Context.Session?.lobby?.State is SteamLobby.Phase.Starting or SteamLobby.Phase.InGame;
        UiPage page;
        bool createIntent = true, localTest;
        public override void Bind(UiRoot app)
        {
            base.Bind(app);
            Listen(solo, () => StartConnection(session => session.HostLocal()));
            Listen(createSession, () => App.ShowPage(UiPage.CampaignSlots));
            Listen(joinSession, () => App.ShowPage(UiPage.JoinSession));
            Listen(mainSettings, () => App.ShowPage(UiPage.Settings));
            exitDialog.Bind(app, QuitApplication);
            Listen(mainQuit, exitDialog.Open);
            Listen(back, App.ClosePanel);
            Listen(createIntentButton, () => { createIntent = true; RenderConnectionTabs(); });
            Listen(joinIntentButton, () => { createIntent = false; RenderConnectionTabs(); });
            Listen(steamTab, () => { localTest = false; RenderConnectionTabs(); });
            Listen(localTab, () => { localTest = true; RenderConnectionTabs(); });
            Listen(steamEnable, () => { App.Context.Session?.lobby?.Enable(); Refresh(); });
            Listen(steamCreate, () => App.ShowPage(UiPage.CampaignSlots));
            if (campaignSelection) campaignSelection.Bind(app, creation);
            if (creation) creation.Bind(app);
            if (joining) joining.Bind(app);
            Listen(steamJoin, () => StartConnection(session => session.lobby.Join(lobbyInput.text.Trim())));
            Listen(localHost, () => StartConnection(session => session.HostLocal()));
            Listen(localJoin, () => StartConnection(session => { session.Address = addressInput.text; session.JoinLocal(); }));
            Listen(cancel, () => { App.Context.Session?.Disconnect(); Refresh(); });
            Listen(copyLobby, CopyLobby);
            Listen(invite, () => App.Context.Session?.lobby?.Invite());
            Listen(pauseResume, () => App.ShowPage(UiPage.None));
            Listen(pauseSettings, () => App.ShowPage(UiPage.Settings));
            Listen(pauseCrew, () => App.ShowPage(UiPage.Crew));
            Listen(disconnect, RequestDisconnect);
            Listen(pauseQuit, RequestQuit);
            settings.Bind(app);
            lobbyInput.onValueChanged.AddListener(_ => Refresh());
            addressInput.onValueChanged.AddListener(_ => Refresh());

        }

        static void Listen(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button == null) return;
            button.onClick.RemoveListener(action);
            button.onClick.AddListener(action);
        }

        public void Open(UiPage value)
        {
            bool playOpen = page != UiPage.None && page != value;
            bool begin = value == UiPage.CreateSession && page != value;
            bool selectCampaign = value == UiPage.CampaignSelection && page != value;
            bool openSlots = value == UiPage.CampaignSlots && page != value;
            bool openJoin = value == UiPage.JoinSession && page != value;
            page = value;
            for (int i = 0; i < pages.Length; i++)
            {
                if (presentation && i < pageKeys.Length && pageKeys[i] == UiPage.Main) continue;
                Active(pages[i], i < pageKeys.Length && pageKeys[i] == value);
            }
            if (presentation) presentation.Open(value, App.Context.Connected);
            if (selectCampaign) campaignSelection.Open();
            if (openSlots) campaignSelection.OpenSlots();
            if (begin) creation.Begin();
            if (openJoin) joining.Open();
            Active(back, value != UiPage.Main);
            Set(title, value switch
            {
                UiPage.Main => UiText.MenuBrand,
                UiPage.Connection => UiText.MenuConnectionTitle,
                UiPage.Crew => UiText.MenuCrewTitle,
                UiPage.Pause => UiText.MenuPauseTitle,
                UiPage.Settings => UiText.MenuSettingsTitle,
                _ => ""
            });
            Set(subtitle, value switch
            {
                UiPage.Main => UiText.MenuMainSubtitle,
                UiPage.Connection => UiText.MenuConnectionSubtitle,
                UiPage.Crew => UiText.MenuCrewSubtitle,
                UiPage.Pause => UiText.MenuPauseSubtitle,
                UiPage.Settings => UiText.MenuSettingsSubtitle,
                _ => ""
            });
            Set(footer, value == UiPage.Main ? UiText.MenuBuild : UiText.MenuFooterOnline);
            if (value == UiPage.Connection) RenderConnectionTabs();
            if(value==UiPage.Settings) settings.Open(App.Context.Connected);
            Refresh();
            if (playOpen) sound?.PlayOpen();
        }

        public void Refresh()
        {
            if (App == null) return;
            var context = App.Context;
            var session = context.Session;
            bool busy = session != null && session.Busy;
            bool connected = session != null && session.Connected;
            bool offlineAvailable = session != null && !busy && !connected;
            solo.interactable = offlineAvailable;
            createSession.interactable = offlineAvailable;
            joinSession.interactable = offlineAvailable;
            string status = session == null ? UiText.MenuConnectionMissing : session.Status;
            Active(mainStatus, !string.IsNullOrWhiteSpace(status));
            Set(mainStatus, status);
            if (page == UiPage.Connection)
            {
                var lobby = session == null ? null : session.lobby;
                Set(steamState, lobby != null && lobby.OverlayActive ? UiText.MenuSteamOverlay : lobby != null && lobby.IsInitialized ? UiText.MenuSteamInitialized : UiText.MenuSteamNotInitialized);
                steamState.color = lobby != null && lobby.IsInitialized ? UiTheme.Green : UiTheme.Muted;
                Set(connectionStatus, session == null ? UiText.MenuConnectionMissing : session.Status);
                Set(connectionBusy, busy ? UiText.MenuConnectionBusy : UiText.MenuConnectionStatus);
                connectionBusy.color = busy ? UiTheme.Amber : UiTheme.Muted;
                steamEnable.interactable = offlineAvailable && lobby != null;
                steamCreate.interactable = offlineAvailable && lobby != null;
                steamJoin.interactable = offlineAvailable && lobby != null && !string.IsNullOrWhiteSpace(lobbyInput.text);
                localHost.interactable = offlineAvailable;
                localJoin.interactable = offlineAvailable && !string.IsNullOrWhiteSpace(addressInput.text);
                addressInput.interactable = lobbyInput.interactable = !busy && !connected;
                createIntentButton.interactable = joinIntentButton.interactable = steamTab.interactable = localTab.interactable = !busy;
                Active(cancel, busy);
            }
            if (page == UiPage.Crew)
            {
                Set(crewCount, UiText.MenuCount(context.Players.Count));
                Set(crewRole, !connected ? UiText.MenuNoSession : session.manager.IsServerStarted ? UiText.MenuHostRole : UiText.MenuClientRole);
                for (int i = 0; i < crewRows.Length; i++)
                {
                    var row = crewRows[i];
                    var player = i < context.Players.Count ? context.Players[i] : null;
                    row.caption.richText = row.caption.parseCtrlCharacters = false;
                    Set(row.caption, player == null ? UiText.MenuCrewEmpty : UiText.PlayerName(player));
                    Set(row.state, player == null ? UiText.MenuCrewWaiting :
                        UiText.PlayerState(player));
                    Color signal = player == null ? UiTheme.Edge : player.IsDead || player.IsHelpless || player.IsTrapped ? UiTheme.Red : player.IsHypoxic ? UiTheme.Amber : player.IsInside ? UiTheme.Green : UiTheme.Cyan;
                    row.icon.color = signal;
                    row.state.color = player == null ? UiTheme.Muted : signal;
                    row.caption.color = player == null ? UiTheme.Muted : UiTheme.Text;
                }
                string id = session == null || session.lobby == null ? "" : session.lobby.LobbyId;
                bool hasLobby = connected && session.SteamMode && !string.IsNullOrEmpty(id);
                Set(crewLobby, hasLobby ? UiText.MenuLobby(id) : connected && !session.SteamMode ? UiText.MenuLocalSession : UiText.MenuSteamLobbyInactive);
                Active(copyLobby, hasLobby);
                Active(invite, hasLobby);
                copyLobby.interactable = invite.interactable = hasLobby && !busy;
            }

            if (page == UiPage.CampaignSelection) campaignSelection.Refresh();
            if (page == UiPage.CreateSession) creation.Refresh();
            if (page == UiPage.JoinSession) joining.Refresh();
        }

        public void CancelCreation()
        {
            creation.Close();
            var session = App.Context.Session;
            if (!session) return;
            if (session.SteamMode && !session.Connected) session.Disconnect();
            session.SetStatus("");
        }

        void RenderConnectionTabs()
        {
            Active(steamSection, !localTest);
            Active(localSection, localTest);
            Active(steamCreateSection, createIntent);
            Active(steamJoinSection, !createIntent);
            Active(localHost, createIntent);
            Active(localJoin, !createIntent);
            Active(addressInput, !createIntent);
            Select(createIntentButton, createIntent);
            Select(joinIntentButton, !createIntent);
            Select(steamTab, !localTest);
            Select(localTab, localTest);
#if !(UNITY_EDITOR || DEVELOPMENT_BUILD)
            Active(localTab, false);
            Active(localSection, false);
#endif
            Refresh();
        }

        static void Select(Button button, bool selected)
        {
            button.image.color = selected ? UiTheme.Edge : UiTheme.Panel;
            button.GetComponentInChildren<TMP_Text>().color = selected ? UiTheme.Text : UiTheme.Muted;
        }

        void StartConnection(Action<RaidSession> connect)
        {
            var session = App.Context.Session;
            if (session == null || session.Busy || session.Connected) return;
            connect(session);
            Refresh();
        }

        void CopyLobby()
        {
            var session = App.Context.Session;
            if (session?.lobby == null || string.IsNullOrEmpty(session.lobby.LobbyId)) return;
            GUIUtility.systemCopyBuffer = session.lobby.LobbyId;
            App.Toast(UiText.MenuLobbyCopied);
        }

        internal void RequestDisconnect()
        {
            var session = App.Context.Session;
            bool host = session != null && session.manager != null && session.manager.IsServerStarted;
            App.Confirm(UiText.MenuDisconnectTitle, host ? UiText.MenuDisconnectHost : UiText.MenuDisconnectClient, () =>
            {
                App.LeaveSession();
            });
        }

        void RequestQuit()
        {
            App.Confirm(UiText.MenuQuitTitle, UiText.MenuQuitDescription, QuitApplication);
        }

        void QuitApplication()
        {
            App.Context.Session?.Disconnect();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
