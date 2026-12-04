using System;
using System.Collections;
using FishNet.Transporting;
using UnityEngine.SceneManagement;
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
        readonly UiRoot root;
        readonly FishSchoolGraphic graphic;
        int attempt, enteredDepth;
        string role;
        bool firstFrame, pending, preview, sessionSeen, generationSeen, playerSeen, locationSeen;
        float refreshAt, fadeAt = -1;
        double lastProgress;
        internal bool Visible => screen && screen.activeSelf;

        internal FishSchoolTransition(UiRoot root, RaidSession session, InputSystemUIInputModule module)
        {
            this.root = root;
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
            graphic = picture.AddComponent<FishSchoolGraphic>();
            graphic.Prepare(style);
            session.manager.ServerManager.OnServerConnectionState += ServerState;
            session.manager.ClientManager.OnClientConnectionState += ClientState;
        }

        void ServerState(ServerConnectionStateArgs state) => Transport(state.ConnectionState);
        void ClientState(ClientConnectionStateArgs state) => Transport(state.ConnectionState);
        void Transport(LocalConnectionState state)
        {
            if (state == LocalConnectionState.Stopped || state == LocalConnectionState.Stopping)
            {
                enteredDepth = 0;
                Cancel();
            }
        }

        internal void Trace(string stage, string detail = "")
        {
            if (!Visible) return;
            lastProgress = Time.realtimeSinceStartupAsDouble;
            Debug.Log($"[WorldLoad] attempt={attempt} role={role} frame={Time.frameCount} t={lastProgress:F3} build={Application.buildGUID} {stage} {detail}");
        }

        internal void Begin(string source, Action connect)
        {
            if (pending) return;
            attempt++;
            pending = true;
            preview = false;
            role = source;
            sessionSeen = generationSeen = playerSeen = locationSeen = firstFrame = false;
            fadeAt = -1;
            refreshAt = 0;
            Reveal();
            Trace("loading.show", "scene="+SceneManager.GetActiveScene().name);
            root.StartCoroutine(AfterPresentation(attempt, connect));
        }

        IEnumerator AfterPresentation(int id, Action connect)
        {
            // EndOfFrame follows overlay rendering. Resume at the next Update, after presentation.
            if (!Application.isBatchMode) yield return new WaitForEndOfFrame();
            yield return null;
            if (id != attempt || !pending) yield break;
            firstFrame = true;
            Trace(Application.isBatchMode ? "headless.frame" : "loading.frame-presented");
            connect?.Invoke();
        }

        // The existing depth presenter may receive a new depth in a single replication tick.
        // Let the overlay reach the screen before it activates the destination habitat.
        internal bool CanActivateDepth(int destination)
        {
            if (enteredDepth == 0 || enteredDepth == destination || !session.Connected) return true;
            if (!Visible) Begin("depth", null);
            return firstFrame;
        }

        void Reveal()
        {
            if (module) module.enabled = false;
            UiInputGate.WorldLoading = true;
            graphic.SetVisibility(1);
            screen.SetActive(true);
            root.RestoreLocalCursor();
        }

        internal void Show()
        {
            if (Visible) return;
            preview = true;
            Reveal();
        }

        internal bool WaitForWorld(UiContext context)
        {
            if (!Visible && enteredDepth != 0 && context.Connected && context.World &&
                (context.World.PublishedDepth != enteredDepth || context.World.TravelRemaining > 0))
                Begin("depth", null);
            if (!Visible) return false;
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                Trace("cancel.escape");
                if (!preview) session.CancelWorldStartup(UiText.CampaignCancelled);
                Hide();
                return true;
            }
            if (preview || !pending || !firstFrame) return true;
            if (Time.realtimeSinceStartupAsDouble - lastProgress > 90)
            {
                Trace("failed.no-progress");
                session.CancelWorldStartup(UiText.CampaignStartFailed);
                session.SetStatus(UiText.CampaignStartFailed);
                return true;
            }
            if (Time.unscaledTime < refreshAt && fadeAt < 0) return true;
            refreshAt = Time.unscaledTime + .05f;
            context.Refresh();
            var world = context.World;
            bool network = session.Connected && world && world.IsClientInitialized && context.View != null;
            bool player = network && context.Player && context.Player.LocalViewReady;
            var reef = Nereid.ProceduralReef.Active;
            bool generated = network && reef && world.WorldSeed != 0 && reef.CompletedSeed == world.WorldSeed;
            if (network && !sessionSeen) { sessionSeen = true; Trace("session.ready", "scene="+world.gameObject.scene.name); }
            if (generated && !generationSeen) { generationSeen = true; Trace("seed.ready", "seed="+world.WorldSeed); }
            if (player && !playerSeen) { playerSeen = true; Trace("local-player.ready", "owner="+context.Player.OwnerId); }
            bool location = generated && world.CurrentDepth > 0 && world.PublishedDepth == world.CurrentDepth &&
                world.TravelRemaining <= 0 && world.gameObject.scene == SceneManager.GetActiveScene() &&
                reef.TryGetComponent<Nereid.NereidReef>(out var habitat) && habitat.CollisionReady(world.CurrentDepth);
            if (location && !locationSeen) { locationSeen = true; Trace("collision-and-placement.ready", "depth="+world.CurrentDepth); }
            if (!player || !location)
            {
                if (fadeAt >= 0) { fadeAt = -1; graphic.SetVisibility(1); }
                return true;
            }
            if (fadeAt < 0)
            {
                if (!session.FinishCampaignStart(world)) return true;
                if (root.Page != UiPage.None) root.ShowPage(UiPage.None);
                fadeAt = Time.unscaledTime;
                Trace("fade.begin", "seed="+world.WorldSeed+" depth="+world.CurrentDepth);
            }
            float fraction = Mathf.Clamp01((Time.unscaledTime-fadeAt)/.24f);
            graphic.SetVisibility(1 - Mathf.SmoothStep(0,1,fraction));
            if (fraction < 1) return true;
            enteredDepth = world.CurrentDepth;
            Trace("fade.end");
            Hide();
            Debug.Log($"[WorldLoad] attempt={attempt} role={role} frame={Time.frameCount} t={Time.realtimeSinceStartupAsDouble:F3} loading-gate.released");
            return false;
        }

        internal void Cancel()
        {
            enteredDepth = 0;
            if (!Visible) return;
            Trace("transition.cancelled");
            Hide();
        }

        internal void Hide()
        {
            if (!Visible) return;
            pending = preview = false;
            fadeAt = -1;
            screen.SetActive(false);
            UiInputGate.WorldLoading = false;
            UiInputGate.WaitForRelease();
            root.RestoreLocalCursor();
        }

        internal void Dispose()
        {
            Cancel();
            if (session && session.manager)
            {
                if (session.manager.ServerManager) session.manager.ServerManager.OnServerConnectionState -= ServerState;
                if (session.manager.ClientManager) session.manager.ClientManager.OnClientConnectionState -= ClientState;
            }
        }
    }
}
