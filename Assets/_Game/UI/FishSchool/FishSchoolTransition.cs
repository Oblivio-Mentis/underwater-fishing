using FishNet.Transporting;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Raid.UI
{
    // Owned by UiRoot. Observe the actual FishNet transport, which starts after lobby preparation.
    internal sealed class FishSchoolTransition
    {
        readonly RaidSession session;
        readonly GameObject screen;
        readonly InputSystemUIInputModule module;
        bool moduleWasEnabled;
        float refreshAt;
        internal bool Visible => screen && screen.activeSelf;

        internal FishSchoolTransition(UiRoot root, RaidSession session, InputSystemUIInputModule module)
        {
            this.session = session;
            this.module = module;
            var style = Resources.Load<FishSchoolStyle>("FishSchool/Style");
            screen = new GameObject("Fish School", typeof(RectTransform), typeof(Canvas));
            screen.SetActive(false);
            screen.transform.SetParent(root.transform, false);
            var canvas = screen.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = short.MaxValue;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2;
            var picture = new GameObject("Water and school", typeof(RectTransform), typeof(CanvasRenderer));
            var rect = (RectTransform)picture.transform;
            rect.SetParent(screen.transform, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            picture.AddComponent<FishSchoolGraphic>().Prepare(style);
            session.manager.ServerManager.OnServerConnectionState += ServerState;
            session.manager.ClientManager.OnClientConnectionState += ClientState;
        }

        void ServerState(ServerConnectionStateArgs state) => Transport(state.ConnectionState);
        void ClientState(ClientConnectionStateArgs state) => Transport(state.ConnectionState);
        void Transport(LocalConnectionState state)
        {
            if (state == LocalConnectionState.Starting) Show();
            else if (state == LocalConnectionState.Stopping || state == LocalConnectionState.Stopped) Hide();
        }

        internal void Show()
        {
            if (Visible) return;
            refreshAt = 0;
            moduleWasEnabled = module && module.enabled;
            if (moduleWasEnabled) module.enabled = false;
            UiInputGate.WorldLoading = true;
            screen.SetActive(true);
        }

        // Called before any menu hotkey or gameplay pointer handling.
        internal bool WaitForWorld(UiContext context)
        {
            if (!Visible) return false;
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (session.Busy || !session.manager.IsOffline) session.Disconnect();
                Hide();
                return true;
            }
            if (!session.Connected || Time.unscaledTime < refreshAt) return true;
            refreshAt = Time.unscaledTime + .1f;
            context.Refresh();
            if (!(context.Connected && context.World && context.World.IsClientInitialized && context.View != null))
                return true;
            Hide();
            return false;
        }

        internal void Hide()
        {
            if (!Visible) return;
            screen.SetActive(false);
            UiInputGate.WorldLoading = false;
            UiInputGate.ResumeAt = Time.unscaledTime + .15f;
            if (module && moduleWasEnabled) module.enabled = true;
        }

        internal void Dispose()
        {
            Hide();
            if (session && session.manager)
            {
                if (session.manager.ServerManager) session.manager.ServerManager.OnServerConnectionState -= ServerState;
                if (session.manager.ClientManager) session.manager.ClientManager.OnClientConnectionState -= ClientState;
            }
        }
    }
}
