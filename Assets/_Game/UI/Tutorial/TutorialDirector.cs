using UnityEngine;

namespace Raid.UI
{
    internal struct TutorialHint
    {
        internal string Id, Text;
        internal Transform Target;
        internal Canvas Canvas;
        internal Vector3 Position;
        internal Vector2 Offset;
        internal bool HasPosition, HasTarget, Timed;
        internal float Duration;
    }

    [DisallowMultipleComponent]
    public sealed partial class TutorialDirector : MonoBehaviour
    {
        UiRoot ui;
        TutorialConfig config;
        TutorialDisplay display;
        TutorialProfile profile;
        DiverMotor owner;
        RaidWorld observedWorld;
        string profileId;
        string installationId;
        Camera eye;
        float nextPoll;
        bool usingSteam, profileSelectedForSession;
        static readonly Unity.Profiling.ProfilerMarker updateCost = new("RAID.Tutorial.Update");
        TutorialHint desired;
        UiContext Ctx => ui.Context;
        RaidWorld World => Ctx.World;
        DiverMotor Player => Ctx.Player;
        float ReadyAge { get; set; }
        float SwimDelay => config.freeSwimDelay;
        internal string VisibleId => display?.VisibleId;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal TutorialHint ReviewHint => desired;
#endif
        internal bool HintsEnabled => profile.Enabled;

        internal void Bind(UiRoot root)
        {
            ui = root;
            config = ui.tutorialConfig ? ui.tutorialConfig : Resources.Load<TutorialConfig>("TUT-01");
            if (!config) config = ScriptableObject.CreateInstance<TutorialConfig>();
            installationId = RaidWorld.LocalLanProfile();
            SelectProfile(PlayerPrefs.GetString("RAID.Tutorial.LastProfile." + installationId, installationId));
            display = new TutorialDisplay(ui.hudCanvas, config);
        }

        void SelectProfile(string id)
        {
            if (id == profileId) return;
            profile?.Flush();
            profileId = id;
            profile = new TutorialProfile(id);
        }

        void ResetSession()
        {
            ResetFishing();
            ResetStations();
            ResetContext();
            ReadyAge = nextPoll = 0;
            desired = default;
            display?.Hide();
        }

        internal void ResetProgress()
        {
            profile.Clear();
            ResetSession();
        }

        internal void EnableHints(bool value)
        {
            profile.SetEnabled(value);
            desired = default;
            display.Hide();
            nextPoll = 0;
        }

        internal bool Done(string id) => profile.Done(id);
        long RememberedCatch { get => profile.LastCatch; set => profile.RememberCatch(value); }
        long RememberedCargo { get => profile.LastCargo; set => profile.RememberCargo(value); }
        void Complete(string id) => profile.Complete(id);
        float VisibleSeconds(string id) => display.VisibleId == id ? display.VisibleTime : 0;

        string Copy(string id, string fallback) =>
            config.Lookup(id, out var entry) && !string.IsNullOrEmpty(entry.text) ? entry.text : fallback;

        TutorialHint Note(string id, string text, bool timed = false, float seconds = 0)
        {
            if (config.Lookup(id, out var entry))
            {
                if (!string.IsNullOrEmpty(entry.text)) text = entry.text;
                if (entry.duration > 0) seconds = entry.duration;
            }
            if (text != null && text.Contains("{primary}"))
                text = text.Replace("{primary}", HudKeyLabel.For(Ctx.Harpoon?.FireBinding, "—"));
            if (text != null && text.Contains("{slot}"))
                text = text.Replace("{slot}", HudKeyLabel.For(Ctx.Harpoon?.FirstSlotBinding, "—"));
            if (text != null && text.Contains("{rescue}"))
                text = text.Replace("{rescue}", HudKeyLabel.For(Ctx.Rescue?.RescueBinding, "—"));
            if (text != null && text.Contains("{seconds}"))
                text = text.Replace("{seconds}", FishFlow.DeliverySeconds.ToString("0"));
            return new TutorialHint { Id = id, Text = text, Timed = timed,
                Duration = seconds > 0 ? seconds : config.informationSeconds };
        }
        TutorialHint Point(string id, string text, Vector3 position, bool timed = false, float seconds = 0)
        {
            var hint = Note(id, text, timed, seconds);
            hint.HasPosition = true;
            hint.Position = position;
            return hint;
        }
        TutorialHint Aim(string id, string text, Transform target, bool timed = false, float seconds = 0)
        {
            if (!target || !target.gameObject.activeInHierarchy) return default;
            if (target is RectTransform rect) return UiAim(id, text, rect, rect.rect.center, timed, seconds);
            var hint = Note(id, text, timed, seconds);
            hint.Target = target;
            hint.HasTarget = true;
            return hint;
        }
        TutorialHint UiAim(string id, string text, RectTransform target, Vector2 localOffset, bool timed = false, float seconds = 0)
        {
            if (!target || !target.gameObject.activeInHierarchy) return default;
            var hint = Note(id, text, timed, seconds);
            hint.Target = target;
            hint.HasTarget = true;
            hint.Canvas = target.GetComponentInParent<Canvas>()?.rootCanvas;
            hint.Offset = localOffset;
            return hint;
        }

        TutorialHint Choose()
        {
            var hint = CriticalHint();
            if (hint.Id != null || Player.IsHypoxic || Player.IsTrapped || Player.AirReserveRemaining > 0 ||
                (DiverMotor.PressureEnabled && Player.PressureStress >= Player.tuning.stressDanger)) return hint;
            hint = DefenseHint();
            if (hint.Id != null || TutorialDefenseInProgress) return hint;
            hint = CooperativeFishingHint();
            if (hint.Id != null) return hint;
            if (Ctx.Harpoon && Ctx.Harpoon.HookedFish) return FishingHint();
            // The currently open physical monitor takes precedence over a remote destination.
            if (ui.Page is UiPage.Terminal or UiPage.SkillTree or UiPage.Cargo)
            {
                hint = StationHint();
                return hint.Id == null ? SituationalHint() : hint;
            }
            if (!Done("06") && seaEnteredAt >= 0 && ReadyAge - seaEnteredAt < SwimDelay) return default;
            hint = PersonalInteractionHint();
            if (hint.Id != null) return hint;
            hint = FishingHint();
            if (hint.Id == null) hint = StationHint();
            return hint.Id == null ? SituationalHint() : hint;
        }

        void LateUpdate()
        {
            if (!ui || display == null) return;
            using var sample = updateCost.Auto();
            profile.Flush();
            var player = Ctx.Connected ? Player : null;
            if (owner != player || observedWorld != World)
            {
                ResetSession();
                owner = player;
                observedWorld = World;
                eye = owner ? owner.GetComponentInChildren<Camera>() : null;
            }
            bool onSteam = player && Ctx.Session.SteamMode;
            if (!player) profileSelectedForSession = false;
            else if ((!profileSelectedForSession || usingSteam != onSteam) &&
                     (!onSteam || Ctx.Session.lobby && Ctx.Session.lobby.IsOnline))
            {
                usingSteam = onSteam;
                profileSelectedForSession = true;
                string activeId = onSteam ? "steam." + Steamworks.SteamUser.GetSteamID().m_SteamID : installationId;
                if (activeId != profileId)
                {
                    SelectProfile(activeId);
                    PlayerPrefs.SetString("RAID.Tutorial.LastProfile." + installationId, activeId);
                    PlayerPrefs.Save();
                    ResetSession();
                }
            }
            bool gamePage = ui.Page is UiPage.None or UiPage.Terminal or UiPage.SkillTree or UiPage.Cargo;
            bool available = owner && World && World.View != null && !UiInputGate.WorldLoading && profile.Enabled;
            if (!available)
            {
                desired = default;
                display.Hide();
                return;
            }
            bool presenting = gamePage && !ui.HasDialog && !ui.CheatsOpen && !owner.IsDead &&
                !(Ctx.Session.lobby && Ctx.Session.lobby.OverlayActive);
            if (presenting) ReadyAge += Time.unscaledDeltaTime;
            if (Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + .12f;
                ObserveFishing();
                ObserveStations();
                ObserveContext();
                desired = presenting && ReadyAge >= config.firstHintDelay ? Choose() : default;
            }
            if (!presenting) { desired = default; display.Hide(); return; }
            if (!eye) eye = owner.GetComponentInChildren<Camera>();
            if (desired.HasTarget && (!desired.Target || !desired.Target.gameObject.activeInHierarchy)) desired = default;
            display.Draw(desired, eye, ui.Settings.reduceInterfaceMotion);
            if (desired.Timed && VisibleSeconds(desired.Id) >= desired.Duration)
            {
                Complete(desired.Id);
                desired = default;
                nextPoll = 0;
            }
        }

        void OnDestroy()
        {
            ResetStations();
            profile?.Flush();
            display?.Dispose();
        }
        void OnApplicationPause(bool paused) { if (paused) profile?.Flush(); }
        void OnApplicationQuit() => profile?.Flush();
    }
}
