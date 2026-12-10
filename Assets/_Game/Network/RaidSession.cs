using System;
using System.IO;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.Tugboat;
using FishNet.Transporting.Multipass;
using UnityEngine;

namespace Raid
{
    public sealed class RaidSession : MonoBehaviour
    {
        public NetworkManager manager;
        public Tugboat localTransport;
        public FishySteamworks.FishySteamworks steamTransport;
        public Multipass multipass;
        public Camera menuCamera;
        public SteamLobby lobby;
        public string Status { get; private set; } = "";
        public bool Busy { get; private set; }
        public bool SteamMode { get; private set; }
        public bool Connected => manager.IsClientStarted;
        public bool CanStartConnection => !Busy && manager.IsOffline && steamTransport.NetworkManager &&
            steamTransport.GetConnectionState(false) == LocalConnectionState.Stopped &&
            steamTransport.GetConnectionState(true) == LocalConnectionState.Stopped &&
            localTransport.GetConnectionState(false) == LocalConnectionState.Stopped &&
            localTransport.GetConnectionState(true) == LocalConnectionState.Stopped;
        private string address = "127.0.0.1";
        public string Address { get => address; set => address=string.IsNullOrWhiteSpace(value)?"127.0.0.1":value.Trim(); }
        private string lobbyId = "";
        private float startedAt;
        internal CampaignLaunch StartingCampaign { get; private set; }
        CampaignLaunch interruptedCampaign;

        public RaidVoice Voice { get; private set; }
        void Awake() => Voice = gameObject.AddComponent<RaidVoice>();

        private void Start()
        {
            Application.runInBackground = true;
            localTransport.SetTimeout(10f,false);
            localTransport.SetTimeout(10f,true);
            manager.ClientManager.OnClientConnectionState += OnClientState;
            manager.ServerManager.OnServerConnectionState += OnServerState;
            string[] args = Environment.GetCommandLineArgs();
            int portIndex = Array.IndexOf(args, "-raid-local-port");
            if (portIndex >= 0 && portIndex + 1 < args.Length &&
                ushort.TryParse(args[portIndex + 1], out ushort port) && port > 0)
                localTransport.SetPort(port);
            if (Array.IndexOf(args, "-raid-host") >= 0) HostLocal();
            if (Array.IndexOf(args, "-raid-client") >= 0) JoinLocal();
        }

        private void Update()
        {
            if (menuCamera != null) menuCamera.gameObject.SetActive(!Connected);
            if (interruptedCampaign != null)
            {
                var interrupted = interruptedCampaign;
                interruptedCampaign = null;
                if (StartingCampaign == interrupted) lobby.Fail(UI.UiText.CampaignStartFailed);
            }
            if (Busy && !(SteamMode && lobby.AwaitingPlayer) && Time.realtimeSinceStartup - startedAt > 25f)
            {
                if (SteamMode) lobby.Fail(UI.UiText.ConnectionTimeout);
                else { Disconnect(); SetStatus(UI.UiText.ConnectionTimeout); }
            }
        }

        public void SetStatus(string message)
        {
            Status = message;
            Debug.Log("[RAID Session] " + message);
        }

        public bool SelectTransport(bool steam)
        {
            if (!CanStartConnection) return false;
            SteamMode = steam;
            multipass.SetClientTransport(steam ? (Transport)steamTransport : localTransport);
            multipass.SetMaximumClients(5);
            Busy = true;
            startedAt = Time.realtimeSinceStartup;
            return true;
        }

        internal void RestartConnectionTimeout() => startedAt = Time.realtimeSinceStartup;

        public void HostLocal()
        {
            if (CanStartConnection && !RaidWorld.UsesSeparateCliCampaign &&
                CampaignSave.Inspect(RaidWorld.ActiveCampaignPath()).State == CampaignSaveState.Legacy)
            {
                SetStatus(UI.UiText.CampaignLegacy);
                return;
            }
            if (!SelectTransport(false)) return;
            SetStatus("Запускается локальный хост…");
            PresentWorld("local-host", () => { if (!multipass.StartConnection(true, 0)) Disconnect(); });
        }

        public void JoinLocal()
        {
            if (!SelectTransport(false)) return;
            localTransport.SetClientAddress(address);
            SetStatus("Подключение к " + address);
            PresentWorld("local-client", () => { if (!manager.ClientManager.StartConnection()) Disconnect(); });
        }

        internal void StartSteamHost(CampaignSave campaign, bool startNew, int slot)
        {
            CampaignLaunch attempt = null;
            if (campaign != null)
            {
                var world = RaidWorld.Instance;
                try
                {
                    if (!world || RaidWorld.UsesSeparateCliCampaign ||
                        Path.GetFullPath(CampaignSave.PathForSlot(RaidWorld.ActiveCampaignPath(), slot)) != campaign.Path)
                        throw new CampaignSaveChangedException();
                    attempt = new CampaignLaunch(campaign, startNew, world.progression);
                }
                catch (Exception error) when (IsCampaignFileError(error))
                {
                    FailCampaign(campaign.Path, error);
                    return;
                }
            }
            StartingCampaign = attempt;
            SetStatus("Запускается Steam-хост…");
            PresentWorld("steam-host", () =>
            {
                if (!Busy || lobby.State != SteamLobby.Phase.Starting || StartingCampaign != attempt) return;
                if (multipass.StartConnection(true, 1)) return;
                if (attempt != null) { lobby.Fail(UI.UiText.CampaignStartFailed); return; }
                UI.UiRoot.Instance?.CancelWorldPresentation();
                if (!lobby.RestorePrepared()) Disconnect();
            });
        }

        internal bool FinishCampaignStart(RaidWorld world)
        {
            var attempt = StartingCampaign;
            if (attempt == null) return true;
            if (!lobby.CanFinalizeCampaign)
            {
                lobby.Fail(UI.UiText.SessionUnavailable);
                return false;
            }
            try
            {
                if (!world.TryCommitCampaign(attempt))
                {
                    lobby.Fail(UI.UiText.CampaignStartFailed);
                    return false;
                }
            }
            catch (Exception error) when (IsCampaignFileError(error))
            {
                FailCampaign(attempt.Path, error);
                return false;
            }
            StartingCampaign = null;
            lobby.PublishCampaignHost();
            return true;
        }

        static bool IsCampaignFileError(Exception error)
            => error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException;

        void FailCampaign(string path, Exception error)
        {
            var current = CampaignSave.Inspect(path);
            string message = current.State == CampaignSaveState.Interrupted ? UI.UiText.CampaignRecovery(current.RecoveryLocation) :
                error is CampaignSaveChangedException ? UI.UiText.CampaignChanged : UI.UiText.CampaignWriteFailed;
            lobby.Fail(message);
        }

        internal void CancelWorldStartup(string message)
        {
            if (StartingCampaign != null) lobby.Fail(message);
            else Disconnect();
        }

        internal void RejectImplicitCampaign()
        {
            if (SteamMode) lobby.Fail(UI.UiText.CampaignLegacy);
            else
            {
                Disconnect();
                SetStatus(UI.UiText.CampaignLegacy);
            }
        }

        public void StartSteamClient(string owner)
        {
            steamTransport.SetClientAddress(owner);
            SetStatus("Подключение к Steam-хосту…");
            void ConnectClient()
            {
                if (!manager.ClientManager.StartConnection()) Disconnect();
            }
            // PublishHost calls back here after the presented host transition starts its server.
            if (manager.IsServerStarted) ConnectClient();
            else PresentWorld("steam-client", ConnectClient);
        }

        void PresentWorld(string role, Action connect)
        {
            var ui = UI.UiRoot.Instance;
            if (ui && ui.PresentWorld(role, connect)) return;
            connect();
        }

        private void OnServerState(ServerConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Started)
            {
                if (SteamMode && StartingCampaign != null) lobby.ConnectCampaignHost();
                else if (SteamMode) lobby.PublishHost();
                else manager.ClientManager.StartConnection();
            }
            else if (args.ConnectionState == LocalConnectionState.Stopped)
            {
                if (StartingCampaign != null) interruptedCampaign = StartingCampaign;
                else if (Busy) Disconnect();
            }
        }

        private void OnClientState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Started)
            {
                if (SteamMode && lobby.State != SteamLobby.Phase.Starting && lobby.State != SteamLobby.Phase.InGame)
                {
                    Disconnect();
                    return;
                }
                Busy = false;
                if (SteamMode && StartingCampaign == null) lobby.ClientStarted();
                SetStatus("В сессии. Esc — курсор и меню");
            }
            else if (args.ConnectionState == LocalConnectionState.Stopped)
            {
                // FishNet may still be iterating its pending disconnects.
                if (StartingCampaign != null) { interruptedCampaign = StartingCampaign; return; }
                Busy = false;
                bool showError = SteamMode && lobby.State == SteamLobby.Phase.Error;
                if (SteamMode && !showError) lobby.Leave();
                manager.ServerManager.StopConnection(true);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (!showError) SetStatus("");
            }
        }

        public void Disconnect()
        {
            UI.UiRoot.Instance?.CancelWorldPresentation();
            StartingCampaign = null;
            interruptedCampaign = null;
            Busy = false;
            if (lobby != null) lobby.Leave();
            manager.ClientManager.StopConnection();
            manager.ServerManager.StopConnection(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void OnDestroy()
        {
            if (manager == null) return;
            manager.ClientManager.OnClientConnectionState -= OnClientState;
            manager.ServerManager.OnServerConnectionState -= OnServerState;
        }

        private void OnGUI()
        {
            if(UI.UiInputGate.Active) return;
            if (Connected && Cursor.lockState == CursorLockMode.Locked) return;
            GUI.skin.label.fontSize = 16;
            GUI.skin.button.fontSize = 16;
            GUILayout.BeginArea(new Rect(24,24,460,Screen.height-48), GUI.skin.box);
            GUILayout.Label("RAID / UNDERWATER FISHING");
            GUILayout.Label("FOUNDATION · 2–5 игроков · Windows");
            GUILayout.Space(12);
            GUILayout.Label(Status);
            if (Connected)
            {
                GUILayout.Label(SteamMode ? "Steam lobby: " + lobby.LobbyId : "Локальная сеть");
                if (SteamMode && GUILayout.Button("Пригласить друга через Steam")) lobby.Invite();
                if (GUILayout.Button("Отключиться")) Disconnect();
            }
            else
            {
                GUI.enabled = !Busy;
                if (GUILayout.Button("Подключить Steam / принимать приглашения")) lobby.Enable();
                if (GUILayout.Button("Создать закрытое Steam-лобби")) lobby.Create();
                GUILayout.Label("Steam Lobby ID (от хоста):");
                lobbyId = GUILayout.TextField(lobbyId);
                if (GUILayout.Button("Войти в Steam-лобби")) lobby.Join(lobbyId);
                GUILayout.Space(16);
                GUILayout.Label("Локальный тест / IP хоста:");
                address = GUILayout.TextField(address);
                if (GUILayout.Button("Локальный хост")) HostLocal();
                if (GUILayout.Button("Локальный клиент")) JoinLocal();
                GUI.enabled = true;
                if (Busy && GUILayout.Button("Отменить")) Disconnect();
            }
            GUILayout.Space(12);
            GUILayout.Label("WASD · мышь · Space/Ctrl вверх/вниз · Shift ускорение");
            GUILayout.Label("Steam 480 — только тест. Два Steam-игрока требуют два ПК и аккаунта.");
            GUILayout.EndArea();
        }
    }
}
