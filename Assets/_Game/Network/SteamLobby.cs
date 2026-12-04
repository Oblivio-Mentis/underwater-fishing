using System;
using System.Collections.Generic;
using System.Globalization;
using Steamworks;
using UnityEngine;

namespace Raid
{
    /// <summary>Steam matchmaking only; gameplay and connection state belong to RaidSession.</summary>
    public sealed class SteamLobby : MonoBehaviour
    {
        public enum Phase { Idle, Creating, Prepared, Joining, WaitingForHost, Starting, InGame, Error }
        public Phase State { get; private set; }
        public string ErrorText { get; private set; }
        public bool AwaitingPlayer => State == Phase.Prepared || State == Phase.WaitingForHost;
        public bool CanEnter => State == Phase.Prepared && session.Busy && session.manager.IsOffline && OwnsLobby();
        public RaidSession session;
        private const string Game = "raid-underwater-fishing-2026";
        private const string Protocol = "nereid-expedition-radial-v1";
        private CSteamID currentLobby;
        private CSteamID originalHost;
        private bool initialized;
        private bool createdHere;
        private bool holdCampaignGuests, publishCampaign;
        internal bool CanFinalizeCampaign => holdCampaignGuests && State == Phase.Starting && OwnsLobby();
        // Multipass rewrites client IDs. Use the Steam handshake identity, which
        // FishySteamworks supplies for both native guests and the local host socket.
        internal bool AllowsConnection(string address) => ulong.TryParse(address, out ulong id) &&
            (!holdCampaignGuests || id == originalHost.m_SteamID) && ContainsMember(id);
        public bool IsInitialized => initialized;
        public bool IsOnline => initialized && SteamUser.BLoggedOn();
        public bool CanRequest => session.CanStartConnection;
        public bool OverlayActive {get;private set;}
        private Callback<GameOverlayActivated_t> overlayChanged;
        private int generation;
        private CSteamID requestedLobby;
        private bool joinInFlight;
        private float nextMembershipCheck;
        private readonly List<IDisposable> requests = new List<IDisposable>();
        private Callback<GameLobbyJoinRequested_t> inviteRequested;
        private Callback<LobbyChatUpdate_t> membersChanged;
        private Callback<LobbyDataUpdate_t> dataChanged;
        private Callback<SteamServersDisconnected_t> disconnected;
        private Callback<LobbyKicked_t> kicked;
        public string LobbyId => currentLobby.IsLobby() ? currentLobby.m_SteamID.ToString(CultureInfo.InvariantCulture) : "";
        bool OwnsLobby() => createdHere && initialized && currentLobby.IsLobby() && SteamUser.BLoggedOn() &&
            originalHost == SteamUser.GetSteamID() && SteamMatchmaking.GetLobbyOwner(currentLobby) == originalHost;

        public bool TryGetPreparedId(out string id)
        {
            id = State == Phase.Prepared && OwnsLobby() ? LobbyId : "";
            return id.Length > 0;
        }
        internal CSteamID VoiceRoom => currentLobby;
        public bool ContainsMember(string address) => ulong.TryParse(address,out ulong id) && ContainsMember(id);
        internal bool ContainsMember(ulong id)
        {
            if(!initialized || !currentLobby.IsLobby() || id==0) return false;
            int count=SteamMatchmaking.GetNumLobbyMembers(currentLobby);
            for(int i=0;i<count;i++) if(SteamMatchmaking.GetLobbyMemberByIndex(currentLobby,i).m_SteamID==id) return true;
            return false;
        }

        private void Start()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "+connect_lobby");
            if (index >= 0 && index + 1 < args.Length) Join(args[index + 1]);
        }

        private bool EnsureSteam()
        {
            if (initialized) return true;
            try
            {
                ESteamAPIInitResult result = SteamAPI.InitEx(out string error);
                if (result != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
                {
                    session.SetStatus("Steam не запущен или недоступен: " + result + " / " + error);
                    return false;
                }
                initialized = true;
                overlayChanged=Callback<GameOverlayActivated_t>.Create(value=>OverlayActive=value.m_bActive!=0);
                inviteRequested = Callback<GameLobbyJoinRequested_t>.Create(OnInvite);
                membersChanged = Callback<LobbyChatUpdate_t>.Create(OnMembersChanged);
                dataChanged = Callback<LobbyDataUpdate_t>.Create(OnDataChanged);
                disconnected = Callback<SteamServersDisconnected_t>.Create(_ => {
                    if (currentLobby.IsValid() || State is Phase.Creating or Phase.Joining) Fail("Связь со Steam потеряна.");
                });
                kicked = Callback<LobbyKicked_t>.Create(e => {
                    if (currentLobby.IsValid() && e.m_ulSteamIDLobby == currentLobby.m_SteamID) Fail("Сессия закрыта.");
                });
                return true;
            }
            catch (Exception error)
            {
                session.SetStatus("Не удалось загрузить Steam API: " + error.Message);
                return false;
            }
        }
        public void Enable()
        {
            if (EnsureSteam() && IsOnline) session.SetStatus("Steam подключён.");
        }

        private void Update()
        {
            if (!initialized) return;
            SteamAPI.RunCallbacks();
            if ((!AwaitingPlayer && !holdCampaignGuests) || Time.unscaledTime < nextMembershipCheck) return;
            nextMembershipCheck = Time.unscaledTime + 1;
            if (!SteamUser.BLoggedOn() || SteamMatchmaking.GetLobbyOwner(currentLobby) != originalHost ||
                !ContainsMember(SteamUser.GetSteamID().m_SteamID.ToString(CultureInfo.InvariantCulture)))
                Fail(UI.UiText.LobbyConnectionLost);
            else if (publishCampaign) TryPublishCampaign();
            else CheckHostReadiness();
        }

        public void Create() => Create(true);
        public void Prepare() => Create(false);

        void Create(bool enterImmediately)
        {
            if (session.Busy || session.Connected) return;
            ErrorText = null;
            State = Phase.Creating;
            if (!EnsureSteam() || !SteamUser.BLoggedOn()) { SetError(UI.UiText.SteamOffline); return; }
            if (!session.SelectTransport(true)) { SetError(UI.UiText.NetworkPending); return; }
            int ticket = ++generation;
            Debug.Log("[Steam Lobby] Create requested, operation " + ticket);
            session.SetStatus("Создание Steam-лобби для друзей…");
            CallResult<LobbyCreated_t> request = null;
            request = CallResult<LobbyCreated_t>.Create((result, failed) =>
            {
                requests.Remove(request);
                request.Dispose();
                if (ticket != generation)
                {
                    if (!failed && result.m_eResult == EResult.k_EResultOK) LeaveStale(result.m_ulSteamIDLobby);
                    return;
                }
                if (failed || result.m_eResult != EResult.k_EResultOK)
                {
                    Fail("Steam не создал сессию.", result.m_eResult.ToString());
                    return;
                }
                currentLobby = new CSteamID(result.m_ulSteamIDLobby);
                originalHost = SteamUser.GetSteamID();
                createdHere = true;
                if (!OwnsLobby()) { Fail(UI.UiText.SessionUnavailable); return; }
                if (!SetData("raid_game", Game) || !SetData("raid_protocol", Protocol) ||
                    !SetData("raid_host", originalHost.m_SteamID.ToString()) || !SetData("raid_ready", "0"))
                {
                    Fail("Не удалось подготовить лобби.");
                    return;
                }
                State = Phase.Prepared;
                Debug.Log("[Steam Lobby] Prepared " + LobbyId + " (server offline: " + session.manager.IsOffline + ")");
                session.SetStatus("");
                if (enterImmediately) EnterPrepared();
            });
            requests.Add(request);
            var call = SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, 5);
            if (call == SteamAPICall_t.Invalid) {
                requests.Remove(request);
                request.Dispose();
                Fail("Steam не создал сессию.");
            } else request.Set(call);
        }

        public bool EnterPrepared() => EnterPrepared(null, false, 1);

        internal bool EnterPrepared(CampaignSave campaign, bool startNew, int slot)
        {
            if (State != Phase.Prepared) return false;
            if (!CanEnter) { Fail(UI.UiText.SessionUnavailable); return false; }
            State = Phase.Starting;
            holdCampaignGuests = campaign != null;
            session.RestartConnectionTimeout();
            session.StartSteamHost(campaign, startNew, slot);
            return State == Phase.Starting || State == Phase.InGame;
        }

        public static bool TryParseLobby(string text, out CSteamID id)
        {
            id = default;
            if (!ulong.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong value)) return false;
            id = new CSteamID(value);
            return id.IsValid() && id.IsLobby();
        }

        public void Join(string id)
        {
            if (!CanRequest) return;
            if (!TryParseLobby(id, out var target))
            {
                SetError(UI.UiText.JoinInvalid);
                session.SetStatus(ErrorText);
                return;
            }
            if (!EnsureSteam() || !IsOnline) { SetError(UI.UiText.SteamOffline); return; }
            if (!session.SelectTransport(true)) { SetError(UI.UiText.NetworkPending); return; }
            ++generation;
            State = Phase.Joining;
            ErrorText = null;
            requestedLobby = target;
            session.SetStatus("Вход в Steam-лобби…");
            // Finish any abandoned native join before dispatching its replacement, even for the same ID.
            if (!joinInFlight) SendJoin();
        }

        private void SendJoin()
        {
            int ticket = generation;
            var target = requestedLobby;
            joinInFlight = true;
            Debug.Log("[Steam Lobby] Join requested: " + target + ", operation " + ticket);
            CallResult<LobbyEnter_t> request = null;
            request = CallResult<LobbyEnter_t>.Create((result, failed) =>
            {
                requests.Remove(request);
                request.Dispose();
                joinInFlight = false;
                if (ticket != generation)
                {
                    Debug.Log("[Steam Lobby] Ignored cancelled join response, operation " + ticket);
                    if (!failed && result.m_EChatRoomEnterResponse == (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
                        LeaveStale(result.m_ulSteamIDLobby);
                    if (State == Phase.Joining) SendJoin();
                    return;
                }
                if (failed || result.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
                {
                    var response = (EChatRoomEnterResponse)result.m_EChatRoomEnterResponse;
                    string message = failed ? UI.UiText.JoinFailed : response switch {
                        EChatRoomEnterResponse.k_EChatRoomEnterResponseDoesntExist => UI.UiText.LobbyNotFound,
                        EChatRoomEnterResponse.k_EChatRoomEnterResponseFull => UI.UiText.LobbyFull,
                        EChatRoomEnterResponse.k_EChatRoomEnterResponseNotAllowed or EChatRoomEnterResponse.k_EChatRoomEnterResponseBanned => UI.UiText.LobbyDenied,
                        _ => UI.UiText.JoinFailed
                    };
                    Fail(message, failed ? "Steam I/O" : response.ToString());
                    return;
                }
                currentLobby = new CSteamID(result.m_ulSteamIDLobby);
                if (currentLobby != target || ReadData("raid_game") != Game || ReadData("raid_protocol") != Protocol)
                {
                    Fail(UI.UiText.LobbyWrongVersion);
                    return;
                }
                if (!ulong.TryParse(ReadData("raid_host"), out ulong host) || host == 0 ||
                    SteamMatchmaking.GetLobbyOwner(currentLobby).m_SteamID != host)
                {
                    Fail(UI.UiText.LobbyUnavailable);
                    return;
                }
                originalHost = new CSteamID(host);
                State = Phase.WaitingForHost;
                session.SetStatus("Ожидаем входа хозяина в игру…");
                CheckHostReadiness();
            });
            requests.Add(request);
            var call = SteamMatchmaking.JoinLobby(target);
            if (call != SteamAPICall_t.Invalid) { request.Set(call); return; }
            requests.Remove(request);
            request.Dispose();
            joinInFlight = false;
            Fail(UI.UiText.JoinFailed);
        }

        public void PublishHost()
        {
            if (State != Phase.Starting || !OwnsLobby()) { Fail(UI.UiText.SessionUnavailable); return; }
            if (!SetData("raid_ready", "1"))
            {
                Fail("Steam не подтвердил готовность лобби.");
                return;
            }
            session.StartSteamClient(originalHost.m_SteamID.ToString());
        }

        internal void ConnectCampaignHost()
        {
            if (!CanFinalizeCampaign) { Fail(UI.UiText.SessionUnavailable); return; }
            session.StartSteamClient(originalHost.m_SteamID.ToString(CultureInfo.InvariantCulture));
        }

        internal void PublishCampaignHost()
        {
            // The local player can enter after the disk commit. Retry Steam publication
            // independently, with remote authentication closed until it succeeds.
            ClientStarted();
            publishCampaign = true;
            if (!TryPublishCampaign()) UI.UiRoot.Instance?.Toast(UI.UiText.CampaignPublishing);
        }

        bool TryPublishCampaign()
        {
            if (!OwnsLobby() || !SetData("raid_ready", "1")) return false;
            publishCampaign = holdCampaignGuests = false;
            return true;
        }

        void CheckHostReadiness()
        {
            if (State != Phase.WaitingForHost) return;
            var ready = ReadData("raid_ready");
            if (ready == "0") return;
            if (ready != "1") { Fail(ready == "-1" ? UI.UiText.LobbyClosedByHost : UI.UiText.LobbyUnavailable); return; }
            State = Phase.Starting;
            session.RestartConnectionTimeout();
            session.StartSteamClient(originalHost.m_SteamID.ToString(CultureInfo.InvariantCulture));
        }

        public void ClientStarted() { if (State == Phase.Starting) State = Phase.InGame; }

        internal bool RestorePrepared()
        {
            if (State != Phase.Starting || !session.manager.IsOffline || !OwnsLobby() || !SetData("raid_ready","0")) return false;
            State = Phase.Prepared;
            session.SetStatus("Хост ещё не запущен. Можно повторить вход.");
            return true;
        }

        public void Invite()
        {
            if (!initialized || !currentLobby.IsValid()) return;
            if (!SteamUtils.IsOverlayEnabled())
            {
                session.SetStatus("Steam Overlay недоступен. Передайте другу Lobby ID: " + LobbyId);
                return;
            }
            SteamFriends.ActivateGameOverlayInviteDialog(currentLobby);
        }

        public void Leave()
        {
            session?.Voice?.LeaveRoom();
            ++generation;
            CSteamID oldLobby = currentLobby;
            if (OwnsLobby()) {
                SteamMatchmaking.SetLobbyJoinable(oldLobby, false);
                SetData("raid_ready", "-1");
            }
            currentLobby = default;
            createdHere = false;
            holdCampaignGuests = publishCampaign = false;
            requestedLobby = default;
            originalHost = default;
            State = Phase.Idle;
            ErrorText = null;
            if (initialized && oldLobby.IsValid()) SteamMatchmaking.LeaveLobby(oldLobby);
            // Pending results remain registered so cancelled create/join requests can leave their late lobby.
        }

        private void LeaveStale(ulong id)
        {
            if (id != 0 && id != currentLobby.m_SteamID) {
                SteamMatchmaking.LeaveLobby(new CSteamID(id));
                Debug.Log("[Steam Lobby] Left cancelled result " + id);
            }
        }

        private void OnInvite(GameLobbyJoinRequested_t invitation)
        {
            if (session.Busy || session.Connected)
            {
                session.SetStatus("Завершите текущую сессию перед входом по приглашению.");
                return;
            }
            Join(invitation.m_steamIDLobby.m_SteamID.ToString());
        }

        private void OnMembersChanged(LobbyChatUpdate_t change)
        {
            if (change.m_ulSteamIDLobby != currentLobby.m_SteamID || !currentLobby.IsValid()) return;
            uint departed = (uint)(EChatMemberStateChange.k_EChatMemberStateChangeLeft |
                EChatMemberStateChange.k_EChatMemberStateChangeDisconnected |
                EChatMemberStateChange.k_EChatMemberStateChangeKicked |
                EChatMemberStateChange.k_EChatMemberStateChangeBanned);
            if ((change.m_rgfChatMemberStateChange & departed) == 0) return;
            if (change.m_ulSteamIDUserChanged == originalHost.m_SteamID) Fail(UI.UiText.HostLeft);
            else if (change.m_ulSteamIDUserChanged == SteamUser.GetSteamID().m_SteamID) Fail(UI.UiText.LobbyConnectionLost);
        }

        private void OnDataChanged(LobbyDataUpdate_t change)
        {
            if (!currentLobby.IsValid() || change.m_ulSteamIDLobby != currentLobby.m_SteamID || !originalHost.IsValid()) return;
            var owner = SteamMatchmaking.GetLobbyOwner(currentLobby);
            if (!owner.IsValid()) Fail(UI.UiText.LobbyConnectionLost);
            else if (owner != originalHost)
                Fail(UI.UiText.HostLeft);
            else CheckHostReadiness();
        }

        private string ReadData(string key) => SteamMatchmaking.GetLobbyData(currentLobby, key);
        private bool SetData(string key, string value) => SteamMatchmaking.SetLobbyData(currentLobby, key, value);

        void SetError(string message)
        {
            State = Phase.Error;
            ErrorText = message;
        }

        internal void Fail(string message, string detail = null)
        {
            session.Disconnect();
            SetError(message);
            session.SetStatus(detail == null ? message : message + " " + detail);
        }

        private void OnDestroy()
        {
            Leave();
            foreach (IDisposable request in requests) request.Dispose();
            requests.Clear();
            inviteRequested?.Dispose();
            membersChanged?.Dispose();
            dataChanged?.Dispose();
            overlayChanged?.Dispose();
            disconnected?.Dispose();
            kicked?.Dispose();
            session?.Voice?.Shutdown();
            if (initialized) SteamAPI.Shutdown();
            initialized = false;
        }
    }
}
