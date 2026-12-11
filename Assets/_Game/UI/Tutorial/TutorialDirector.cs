using UnityEngine;

namespace Raid.UI
{
    internal struct TutorialHint
    {
        internal string Id, Text;
        internal Transform Target;
        internal Canvas Canvas;
        internal RectTransform FocusEnd;
        internal RectTransform[] FocusGroup;
        internal Transform WorldHighlight;
        internal bool SpotlightWorld;
        internal Vector3 Position;
        internal Vector2 Offset;
        internal bool HasPosition, HasTarget, Timed, FocusOnly, SpotlightUI;
        internal float Duration;
    }

    [DisallowMultipleComponent]
    public sealed partial class TutorialDirector : MonoBehaviour
    {
        internal static TutorialDirector Instance { get; private set; }
        string activeCampaign;
        bool? sentOption;
        internal bool MandatoryTour => false;
        UiRoot ui;
        TutorialConfig config;
        TutorialDisplay display;
        TutorialProfile profile;
        DiverMotor owner;
        RaidWorld observedWorld;
        string profileId;
        string installationId;
        Camera eye;
        bool resetPending;
        float placementReminderUntil;
        internal void ShowPlacementReminder() => placementReminderUntil=Time.unscaledTime+3f;
        static readonly Unity.Profiling.ProfilerMarker updateCost = new("RAID.Tutorial.Update");
        TutorialHint desired;
        UiContext Ctx => ui.Context;
        RaidWorld World => Ctx.World;
        DiverMotor Player => Ctx.Player;
        internal string VisibleId => display?.VisibleId;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal TutorialHint ReviewHint => desired;
#endif
        internal bool HintsEnabled => profile.Enabled;

        internal void Bind(UiRoot root)
        {
            Instance = this;
            ui = root;
            config = ui.tutorialConfig ? ui.tutorialConfig : Resources.Load<TutorialConfig>("TUT-01");
            if (!config) config = ScriptableObject.CreateInstance<TutorialConfig>();
            installationId = RaidWorld.LocalLanProfile();
            SelectProfile(PlayerPrefs.GetString("RAID.Tutorial.LastProfile." + installationId, installationId));
            display = new TutorialDisplay(ui.hudCanvas, config);
        }

        void SelectProfile(string id)
        {
            if (id == profileId && profile != null) return;
            profile?.Flush();
            profileId = id;
            profile = new TutorialProfile(id,activeCampaign);
        }

        void ResetSession()
        {
            ResetPipeCamera();
            placementReminderUntil=0;
            ResetFishing();
            ResetContext();
            desired = default;
            display?.Hide();
        }

        internal void ResetProgress()
        {
            profile.SetEnabled(true);
            profile.Clear();
            resetPending = true;
            PlayerPrefs.SetInt("RAID.Tutorial.Reset." + installationId, 1);
            PlayerPrefs.Save();
            ResetSession();
        }

        internal void EnableHints(bool value)
        {
            ResetPipeCamera();
            profile.SetEnabled(value);
            desired = default;
            display.Hide();
        }

        internal bool Done(string id)
        {
            if (id == "manual.afterProcessWallet" && World && World.LocalProgress?.starter.purchaseDone == true) return true;
            var steps = World ? World.LocalProgress?.tutorialSteps : null;
            if (steps?.Contains("guide.replay") == true && (id == TutorialMilestones.Processed || id == TutorialMilestones.Fed))
                return steps.Contains("guide." + id);
            return profile.Done(id) || World && World.LocalProgress?.tutorialSteps?.Contains(id) == true;
        }

        void Complete(string id) => profile.Complete(id);

        TutorialHint Note(string id, string text, bool timed = false, float seconds = 0) =>
            new() { Id = id, Text = config.Lookup(id, out var entry) && !string.IsNullOrEmpty(entry.text) ? entry.text : text, Timed = timed, Duration = seconds > 0 ? seconds : config.informationSeconds };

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
            hint.SpotlightUI = true;
            hint.Offset = localOffset;
            return hint;
        }

        TutorialHint InstrumentHint(string id, string text, Transform target, float seconds, RectTransform end = null)
        {
            var hint = Aim(id, text, target, true, seconds);
            hint.SpotlightUI = true;
            hint.FocusEnd = end;
            return hint;
        }

        TutorialHint Choose()
        {
            var critical = CriticalHint();
            if (critical.Id != null || Player.IsHelpless || Player.IsTrapped || Player.IsHypoxic) return critical;
            if (ui.Page == UiPage.SkillTree) return ShopHint();
            var fight = PracticeFightHint();
            if (fight.Id != null) return fight;
            var cycle = Ctx.View.manualCycle;
            var instruments = ui.hud.instruments;
            if (!Player.IsInside && !InLock && Done(TutorialMilestones.Exit) &&
                (!Done(TutorialMilestones.Return) || World.LocalProgress.tutorialSteps.Contains("guide.replay")) && !Done("manual.oxygenAtSea"))
                return InstrumentHint("manual.oxygenAtSea", "Следите за запасом кислорода под водой. Возвращайтесь в шлюз, пока шкала не опустела.",
                    instruments.oxygenValue.rectTransform.parent, 5f);
            bool feeding = ShowTourFeeding;
            if (feeding && !Done("manual.feedingIntro"))
                return InstrumentHint("manual.feedingIntro", "Успейте покормить кракена",
                    instruments.minimum.transform, 2f);
            if (feeding && !Done("manual.feedingQuota"))
            {
                int remaining = Mathf.Max(0, cycle.requiredFish - cycle.fedFish);
                string need = remaining == 0 ? "Кракен сыт" : remaining == 1
                    ? "Скормите кракену одну рыбу" : "Скормите кракену " + TechRig.NetCatchCount(remaining);
                return InstrumentHint("manual.feedingQuota", need, instruments.foodIcon.transform, 6f, instruments.foodReserve.rectTransform);
            }
            if (feeding && (cycle.lastQuotaMissed || cycle.krakenAngry))
            {
                string alert = "manual.missed." + cycle.lastCompletedCycleId;
                if (!Done(alert)) return Note(alert, cycle.lastQuotaPartiallyFed
                    ? "Вы не докормили кракена. В воде стало опаснее."
                    : "Вы не покормили кракена. В воде стало опаснее.", true, 3f);
            }
            var tool = Ctx.Harpoon;
            if (tool && (tool.NetInputContext || tool.AssistTarget || tool.HasDefenseLine || tool.HookedFish && !tool.HoldingHeavyCatch)) return default;
            bool needsMeal = feeding && !cycle.satisfied;
            if (tool && !tool.CarriedSalvage && tool.DirectTarget(out int sink, out var anchor, out string action) &&
                (sink == 0 ? feeding : !needsMeal))
                return Aim(action == "Выгрузить улов" ? "manual.unload" : sink == 0 ? "manual.feed" : "manual.process", "{primary} " + action, anchor);

            if (needsMeal && Player.IsInside && Ctx.View.crewHeldFish > 0) return FishingHint(true);
            bool income = Done(TutorialMilestones.Processed) && !Done("manual.income");
            var receipt = ui.processingReceipt;
            if (income && receipt && receipt.Visible && receipt.FirstVisibleMaterial is RectTransform material)
            {
                var hint = InstrumentHint("manual.income", "Ресурсы общие", material, 3f);
                hint.FocusGroup = receipt.MaterialFields;
                return hint;
            }
            var upgrade = Done(TutorialMilestones.Processed) ? AvailableUpgrade() : default;
            if (upgrade.Id != null) return upgrade;
            if (income)
                return Note("manual.income", "Ресурсы общие", true, 2f);
            var encounter = PredatorEncounterHint();
            if (encounter.Id != null) return encounter;
            return FishingHint(needsMeal);
        }

        void LateUpdate()
        {
            if (!ui || display == null) return;
            using var sample = updateCost.Auto();
            profile.FlushIfDue();
            var player = Ctx.Connected ? Player : null;
            if (owner != player || observedWorld != World)
            {
                ResetSession();
                sentOption=null;
                owner = player;
                observedWorld = World;
                eye = owner ? owner.GetComponentInChildren<Camera>() : null;
            }
            string identity = player && World ? World.LocalProgress?.key : null;
            if (!string.IsNullOrEmpty(identity))
            {
                string activeId = identity.StartsWith("lan:") ? identity.Substring(4) : identity.Replace("steam:", "steam.");
                if (activeId != profileId)
                {
                    SelectProfile(activeId);
                    PlayerPrefs.SetString("RAID.Tutorial.LastProfile." + installationId, activeId);
                    sentOption = null;
                    ResetSession();
                }
            }
            string campaign = World && World.View!=null ? World.View.tutorialCampaignId : null;
            if (campaign != activeCampaign)
            {
                activeCampaign=campaign;
                profile.Flush();
                profile=new TutorialProfile(profileId,campaign);
                sentOption=null;
                ResetSession();
            }
            if (player && World && World.TutorialProfileReceived && !string.IsNullOrEmpty(campaign) &&
                (resetPending || PlayerPrefs.GetInt("RAID.Tutorial.Reset." + installationId) != 0))
            {
                profile.SetEnabled(true);
                profile.Clear();
                World.RestartPersonalTutorial();
                resetPending = false;
                PlayerPrefs.DeleteKey("RAID.Tutorial.Reset." + installationId);
                PlayerPrefs.Save();
                ResetSession();
            }
            if (player && World && World.TutorialProfileReceived && sentOption!=profile.Enabled)
            {
                World.SetTutorialOption(profile.Enabled);
                sentOption=profile.Enabled;
            }
            bool placementReminder=owner && owner.IsInside && ui.Page==UiPage.None && Time.unscaledTime<placementReminderUntil;
            bool presenting = owner && World && World.View?.rulesetId == TeamProgress.CurrentRuleset &&
                (placementReminder || World.TutorialProfileReceived && profile.Enabled) && !owner.IsDead &&
                ui.hudCanvas && ui.hudCanvas.isActiveAndEnabled &&
                ui.Page is (UiPage.None or UiPage.SkillTree) && !ui.HasDialog && !ui.CheatsOpen &&
                !UiInputGate.WorldLoading && !(Ctx.Session.lobby && Ctx.Session.lobby.OverlayActive);
            if (!presenting) { HideTutorial(); return; }
            if (!eye) eye = owner.GetComponentInChildren<Camera>();
            if (guidedLowAir && Player.IsInside && !InLock) Complete("Oxygen.Return");
            if (!LowAir) guidedLowAir = false;
            if (placementReminder)
            {
                desired=profile.Enabled ? CriticalHint() : default;
                if (desired.Id==null) desired=Note("gear.placementAtSea",RaidWorld.OffshorePlacementMessage);
            }
            else desired=Choose();
            if (desired.Timed && !ReadableTarget(desired)) desired = default;
            display.Draw(desired, eye, ui.Settings.reduceInterfaceMotion);
            if (desired.Timed && Application.isFocused)
                profile.ReadVisible(desired.Id, display.ReadableDelta, desired.Duration);
        }

        bool ReadableTarget(TutorialHint hint)
        {
            if (hint.Target is RectTransform field)
            {
                if (!hint.Canvas || !hint.Canvas.isActiveAndEnabled || !display.CanFocus(hint, eye)) return false;
                var camera = hint.Canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null :
                    hint.Canvas.worldCamera ? hint.Canvas.worldCamera : eye;
                var screen = RectTransformUtility.WorldToScreenPoint(camera, field.TransformPoint(hint.Offset));
                return Screen.safeArea.Contains(screen);
            }
            if (!hint.HasTarget && !hint.HasPosition) return true;
            if (!eye || hint.HasTarget && !hint.Target) return false;
            var point = eye.WorldToViewportPoint(hint.HasTarget ? hint.Target.position : hint.Position);
            return point.z > eye.nearClipPlane && point.x is >= 0 and <= 1 && point.y is >= 0 and <= 1;
        }

        void HideTutorial()
        {
            ResetPipeCamera();
            if (desired.Id != null) profile?.Flush();
            desired = default;
            display?.Hide();
        }

        void OnDestroy()
        {
            ResetPipeCamera();
            if (Instance==this) Instance=null;
            profile?.Flush();
            display?.Dispose();
        }
        void OnApplicationPause(bool paused) { if (paused) profile?.Flush(); }
        void OnApplicationFocus(bool focused) { if (!focused) HideTutorial(); }
        void OnApplicationQuit() => profile?.Flush();
    }
}
