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
        public Button createSession, joinSession, mainSettings, mainQuit, pauseResume, pauseSettings, pauseCrew, disconnect, pauseQuit, restoreDefaults;
        public UiCrewRowView[] crewRows;
        public UiSettingRowView[] settingRows;
        public UiSoundFeedback sound;
        public MainMenuPresentation presentation;
        public CreateSessionView creation;
        public JoinSessionView joining;
        public bool CreationStarting => App.Context.Session?.lobby?.State is SteamLobby.Phase.Starting or SteamLobby.Phase.InGame;
        UiPage page;
        bool createIntent = true, localTest;
        readonly List<SettingBinding> bindings = new();
        readonly List<Resolution> resolutions = new();

        sealed class SettingBinding
        {
            public UiSettingRowView Row;
            public Func<float> Read;
            public Action<float> Write;
            public Func<float, string> Format;
        }

        public override void Bind(UiRoot app)
        {
            base.Bind(app);
            Listen(solo, () => StartConnection(session => session.HostLocal()));
            Listen(createSession, () => App.ShowPage(UiPage.CreateSession));
            Listen(joinSession, () => App.ShowPage(UiPage.JoinSession));
            Listen(mainSettings, () => App.ShowPage(UiPage.Settings));
            Listen(mainQuit, RequestQuit);
            Listen(back, App.ClosePanel);
            Listen(createIntentButton, () => { createIntent = true; RenderConnectionTabs(); });
            Listen(joinIntentButton, () => { createIntent = false; RenderConnectionTabs(); });
            Listen(steamTab, () => { localTest = false; RenderConnectionTabs(); });
            Listen(localTab, () => { localTest = true; RenderConnectionTabs(); });
            Listen(steamEnable, () => { App.Context.Session?.lobby?.Enable(); Refresh(); });
            Listen(steamCreate, () => App.ShowPage(UiPage.CreateSession));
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
            Listen(restoreDefaults, RestoreSettings);
            lobbyInput.onValueChanged.AddListener(_ => Refresh());
            addressInput.onValueChanged.AddListener(_ => Refresh());
            ConfigureSettings();
        }

        static void Listen(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button == null) return;
            button.onClick.RemoveListener(action);
            button.onClick.AddListener(action);
        }

        public void Open(UiPage value)
        {
            bool begin = value == UiPage.CreateSession && page != value;
            bool openJoin = value == UiPage.JoinSession && page != value;
            page = value;
            for (int i = 0; i < pages.Length; i++)
            {
                if (presentation && i < pageKeys.Length && pageKeys[i] == UiPage.Main) continue;
                Active(pages[i], i < pageKeys.Length && pageKeys[i] == value);
            }
            if (presentation) presentation.Open(value, App.Context.Connected);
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
            if (value == UiPage.Settings) RefreshSettings(true);
            Refresh();
            sound?.PlayOpen();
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
                    Set(row.caption, player == null ? UiText.MenuCrewEmpty : UiText.PlayerName(player));
                    Set(row.state, player == null ? UiText.MenuCrewWaiting : UiText.PlayerState(player));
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
            if (page == UiPage.Settings) RefreshSettings(false);
            if (page == UiPage.CreateSession) creation.Refresh();
            if (page == UiPage.JoinSession) joining.Refresh();
        }

        public void CancelCreation()
        {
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

        void ConfigureSettings()
        {
            bindings.Clear();
            AddSlider(0, UiText.MenuScale, .9f, 1.2f, () => App.Settings.scale, value => App.Settings.scale = value, UiText.MenuPercent);
            AddSlider(1, UiText.MenuFov, 65, 100, () => App.Settings.fov, value => App.Settings.fov = value, UiText.MenuDegrees);
            AddSlider(2, UiText.MenuSensitivity, .4f, 2, () => App.Settings.sensitivity, value => App.Settings.sensitivity = value, UiText.MenuPercent);
            AddSlider(3, UiText.MenuDynamicFov, 0, 1, () => App.Settings.fishingCamera, value => App.Settings.fishingCamera = value, UiText.MenuPercent);
            AddSlider(4, UiText.MenuCameraShake, 0, 1, () => App.Settings.cameraShake, value => App.Settings.cameraShake = value, UiText.MenuPercent);
            AddSlider(5, UiText.MenuHitImpulse, 0, 1, () => App.Settings.hitImpulse, value => App.Settings.hitImpulse = value, UiText.MenuPercent);
            AddToggle(6, UiText.MenuReducedMotion, () => App.Settings.reduceInterfaceMotion ? 1 : 0, value => App.Settings.reduceInterfaceMotion = value > .5f);
            AddSlider(7, UiText.MasterVolume, 0, 1, () => App.Settings.masterVolume, value => App.Settings.masterVolume = value, UiText.MenuPercent);
            AddSlider(8, UiText.MusicVolume, 0, 1, () => App.Settings.musicVolume, value => App.Settings.musicVolume = value, UiText.MenuPercent);
            AddSlider(9, UiText.EffectsVolume, 0, 1, () => App.Settings.effectsVolume, value => App.Settings.effectsVolume = value, UiText.MenuPercent);
            AddSlider(10, UiText.UiVolume, 0, 1, () => App.Settings.uiVolume, value => App.Settings.uiVolume = value, UiText.MenuPercent);
            ConfigureDisplay();
        }

        void AddSlider(int index, string caption, float minimum, float maximum, Func<float> read, Action<float> write, Func<float, string> format)
        {
            if (index >= settingRows.Length) return;
            var row = settingRows[index];
            Active(row.slider, true);
            Active(row.toggle, false);
            Active(row.dropdown, false);
            Set(row.caption, caption);
            row.slider.minValue = minimum;
            row.slider.maxValue = maximum;
            row.slider.wholeNumbers = false;
            row.slider.SetValueWithoutNotify(read());
            var binding = new SettingBinding { Row = row, Read = read, Write = write, Format = format };
            bindings.Add(binding);
            row.slider.onValueChanged.AddListener(value =>
            {
                write(value);
                Set(row.value, format(value));
                App.ApplySettings();
                row.GetComponent<UiSoundFeedback>()?.PlayChange();
            });
        }

        void AddToggle(int index, string caption, Func<float> read, Action<float> write)
        {
            if (index >= settingRows.Length) return;
            var row = settingRows[index];
            Active(row.slider, false);
            Active(row.toggle, true);
            Active(row.dropdown, false);
            Set(row.caption, caption);
            row.toggle.SetIsOnWithoutNotify(read() > .5f);
            var binding = new SettingBinding { Row = row, Read = read, Write = write, Format = value => value > .5f ? UiText.MenuEnabled : UiText.MenuDisabled };
            bindings.Add(binding);
            row.toggle.onValueChanged.AddListener(value =>
            {
                write(value ? 1 : 0);
                Set(row.value, binding.Format(value ? 1 : 0));
                App.ApplySettings();
            });
        }

        void ConfigureDisplay()
        {
            if (settingRows.Length < 14) return;
            resolutions.Clear();
            foreach (var resolution in Screen.resolutions)
                if (!resolutions.Exists(item => item.width == resolution.width && item.height == resolution.height)) resolutions.Add(resolution);
            if (resolutions.Count == 0) resolutions.Add(Screen.currentResolution);
            var resolutionRow = settingRows[11];
            SetupDropdown(resolutionRow, UiText.DisplayResolution, resolutions.Select(item => item.width + " × " + item.height).ToList());
            int resolutionIndex = resolutions.FindIndex(item => item.width == App.Settings.resolutionWidth && item.height == App.Settings.resolutionHeight);
            resolutionRow.dropdown.SetValueWithoutNotify(resolutionIndex >= 0 ? resolutionIndex : 0);
            resolutionRow.dropdown.onValueChanged.AddListener(index =>
            {
                if (index < 0 || index >= resolutions.Count) return;
                App.Settings.resolutionWidth = resolutions[index].width;
                App.Settings.resolutionHeight = resolutions[index].height;
                App.ApplySettings();
            });
            var modeRow = settingRows[12];
            SetupDropdown(modeRow, UiText.DisplayMode, new List<string> { UiText.Fullscreen, UiText.Borderless, UiText.Windowed });
            modeRow.dropdown.SetValueWithoutNotify(Mathf.Clamp(App.Settings.displayMode, 0, 2));
            modeRow.dropdown.onValueChanged.AddListener(index => { App.Settings.displayMode = index; App.ApplySettings(); });
            AddToggle(13, UiText.VSync, () => App.Settings.vsync ? 1 : 0, value => App.Settings.vsync = value > .5f);
        }

        void SetupDropdown(UiSettingRowView row, string caption, List<string> options)
        {
            Active(row.slider, false);
            Active(row.toggle, false);
            Active(row.dropdown, true);
            Set(row.caption, caption);
            row.dropdown.ClearOptions();
            row.dropdown.AddOptions(options);
        }

        void RefreshSettings(bool resetControls)
        {
            foreach (var binding in bindings)
            {
                float value = binding.Read();
                if (resetControls)
                {
                    binding.Row.slider?.SetValueWithoutNotify(value);
                    binding.Row.toggle?.SetIsOnWithoutNotify(value > .5f);
                }
                Set(binding.Row.value, binding.Format(value));
            }
        }

        void RestoreSettings()
        {
            App.Settings.Reset();
            foreach (var binding in bindings) binding.Row.slider?.SetValueWithoutNotify(binding.Read());
            foreach (var binding in bindings) binding.Row.toggle?.SetIsOnWithoutNotify(binding.Read() > .5f);
            App.ApplySettings();
            RefreshSettings(true);
            App.Toast(UiText.MenuRestoreDone);
        }

        void RequestDisconnect()
        {
            var session = App.Context.Session;
            bool host = session != null && session.manager != null && session.manager.IsServerStarted;
            App.Confirm(UiText.MenuDisconnectTitle, host ? UiText.MenuDisconnectHost : UiText.MenuDisconnectClient, () =>
            {
                App.Context.Session?.Disconnect();
                App.ShowPage(UiPage.Main);
            });
        }

        void RequestQuit()
        {
            App.Confirm(UiText.MenuQuitTitle, UiText.MenuQuitDescription, () =>
            {
                App.Context.Session?.Disconnect();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            });
        }
    }
}
