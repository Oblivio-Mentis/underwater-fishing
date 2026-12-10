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
        internal bool HasPosition, HasTarget, Timed, FocusOnly;
        internal float Duration;
    }

    [DisallowMultipleComponent]
    public sealed partial class TutorialDirector : MonoBehaviour
    {
        internal static TutorialDirector Instance { get; private set; }
        string activeCampaign, lastSentRead;
        float retryReadAt;
        bool? sentOption;
        bool MandatoryCourse => World && World.View != null && World.View.r2Tutorial && !World.View.tutorialFirstAttemptResolved;
        bool MandatoryFeedPipe => World && World.View is { r2Tutorial: true, tutorialFed: true } && !Done("tour.feedpipe");
        bool CanSuggestUpgrade => World?.LocalProgress != null && !World.LocalProgress.starter.purchaseDone;
        internal bool MandatoryTour => MandatoryCourse && !World.View.tutorialStockReady && !Done("tour.hud");
        readonly System.Collections.Generic.Dictionary<string, (string text, float seconds)> readingProgress = new();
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
        FishLessonStage lastFishStage;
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
            ResetFishing();
            ResetStations();
            ResetContext();
            ReadyAge = nextPoll = 0;
            readingProgress.Clear();
            desired = default;
            display?.Hide();
        }

        internal void ResetProgress()
        {
            if (World && World.TutorialProfileReceived) World.SetTutorialOption(profile.Enabled,true);
            profile.Clear();
            ResetSession();
        }

        internal void EnableHints(bool value)
        {
            ResetPipeCamera();
            profile.SetEnabled(value);
            desired = default;
            display.Hide();
            nextPoll = 0;
        }

        internal bool Done(string id)
        {
            if (TutorialMilestones.IsTour(id) || id.StartsWith("practice.",System.StringComparison.Ordinal) ||
                id is "fish.solo" or "fish.crew" or "Rescue.Crew" or "Rescue.Self" or "Rescue.Predator")
                return World && World.LocalProgress?.tutorialSteps?.Contains(id)==true;
            return profile.Done(id);
        }
        long RememberedCatch { get => profile.LastCatch; set => profile.RememberCatch(value); }
        long RememberedCargo { get => profile.LastCargo; set => profile.RememberCargo(value); }
        void Complete(string id)
        {
            if (!TutorialMilestones.IsTour(id)) { profile.Complete(id); return; }
            if (!World || !World.TutorialProfileReceived || Done(id) ||
                lastSentRead==id && Time.unscaledTime<retryReadAt) return;
            lastSentRead=id;
            retryReadAt=Time.unscaledTime+.32f;
            World.ReadTutorialStep(id);
        }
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
            if (text != null && text.Contains("{seconds}"))
                text = text.Replace("{seconds}", Ctx.View.ProcessingSeconds.ToString("0"));
            return new TutorialHint { Id = id, Text = text, Timed = timed,
                Duration = ReadingSeconds(id, text, seconds) };
        }
        float ReadingSeconds(string id, string text, float seconds)
        {
            if (config.Lookup(id, out var entry) && entry.duration > 0) return entry.duration;
            return id switch
            {
                "tour.stock" or "tour.U05" or "tour.pipe" or "feeding.alert" or "Health" or "Oxygen.Gauge" => 4.5f,
                "tour.U01" or "tour.N01" or "tour.N04" or "H01" or "H02" or "D01" or "17.window" => 5f,
                "tour.N02" or "tour.N03" or "D04.Enemies" => 4f,
                "tour.U03" or "H.Stock" or "Kraken.bond" or "Kraken.threat" or "17.short" or "D02.Shield" or "D04.Stock" or "CoopFish.Partner" => 6f,
                "tour.U07" or "17.full" or "17.satiety" or "22.station" or "D02" or "Radar" or "Pressure" => 5.5f,
                "H.Kraken" or "H.Window" => 10f,
                "stock.yields" => 2f,
                "D05" => 3.5f,
                "D07" => DynamicReading(text, 5f, 10f),
                "CoopFish.Reels" => 6.5f,
                "Gosha" => 11f,
                "Depth.Navigation" => 7.5f,
                "07" => 4.75f,
                _ when id.StartsWith("Equipment.", System.StringComparison.Ordinal) => DynamicReading(text, 5f, 12f),
                _ when id.StartsWith("Encounter.", System.StringComparison.Ordinal) || id.StartsWith("Predator.", System.StringComparison.Ordinal) => 5f,
                _ => seconds > 0 ? seconds : config.informationSeconds
            };
        }

        static float DynamicReading(string text, float minimum, float maximum)
        {
            int words = string.IsNullOrWhiteSpace(text) ? 0 :
                text.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries).Length;
            return Mathf.Clamp(1.2f + words / 2.2f, minimum, maximum);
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
            display.StationHighlights(null);
            var view = Ctx.View;
            var hint = CriticalHint();
            if (hint.Id != null || Player.IsHypoxic || Player.IsTrapped || Player.AirReserveRemaining > 0 ||
                (DiverMotor.PressureEnabled && Player.PressureStress >= Player.tuning.stressDanger)) return hint;
            var fight = PracticeFightHint();
            if (fight.Id is "fish.lesson.yellow" or "fish.lesson.red" or "fish.lesson.lost") return fight;
            hint = DefenseHint();
            if (hint.Id != null || TutorialDefenseInProgress) return hint;
            if (fight.Id != null) return fight;
            if (World.DoorBlockedUntil > Time.unscaledTime)
                return Note("airlock.obstructed","Шлюз занят напарником. Дождитесь, пока он выйдет из шлюза.");

            if (!view.tutorialFeedingReady && view.firstFeedingClockStarted &&
                view.gamePhase == GameCyclePhase.Feeding && !view.feedingStarted &&
                view.feedingStartRemaining > 0 && !Done("feeding.alert") && HintsEnabled &&
                ui.Page == UiPage.None && ui.hud.instruments.urgentValue.gameObject.activeInHierarchy)
                return Aim("feeding.alert","Кракен проголодался. Таймер показывает, сколько осталось на запуск подачи корма.",
                    ui.hud.instruments.urgentValue.transform,true,2f);

            if (HintsEnabled)
            {
                hint = AvailableUpgrade();
                if (hint.Id != null) return hint;
            }
            hint = NavigationTour();
            if (hint.Id != null) return hint;

            if (MandatoryTour)
            {
                if (!StationsRead) return StationTour();
                if (AtReservoirIntroduction) return default;
                if (!view.shipOnboardingReleased)
                    return Note("crew.panels","Дождитесь, пока все игроки закончат обучение.");
                return HudTour();
            }
            if (MandatoryCourse && !view.firstFeedingClockStarted)
            {
                if (!Done("practice.return") && !Done("practice.joinStock"))
                {
                    hint = CooperativeFishingHint();
                    return hint.Id != null ? hint : FishingHint();
                }
                if (!Done("H.Stock")) return StockLesson();
                if (!view.tutorialStockReady)
                    return Note("crew.stock","Дождитесь возвращения команды с уловом.");
                if (!Done("practice.process") && !Done("practice.joinBrief")) return StationHint();
                if (!Done("tour.pipe") && !Done("practice.joinBrief")) return ProcessingLesson();
                if (!view.tutorialProcessingReleased)
                    return Note("crew.processing","Дождитесь, пока каждый отправит рыбу на переработку.");
                if (!Done("H.Window")) return FeedingClockLesson();
                if (!view.tutorialSecondExitReady)
                    return Note("crew.brief","Дождитесь, пока команда ознакомится со временем кормления.");
                return Player.IsInside || InLock
                    ? LockHint(false,"second.depart","Выходите в море за уловом для Кракена.")
                    : Note("second.haul", "Поймайте и отправьте на подлодку достаточно рыбы для Кракена.");
            }
            if (view.r2Tutorial && view.tutorialFed && !Done("tour.feedpipe"))
            {
                hint = ProcessingLesson();
                if (hint.Id != null) return hint;
            }
            if (MandatoryCourse && view.tutorialSeaEvacuating && view.tutorialFeedingReady)
            {
                if (!Player.IsInside || InLock) return SecondDiveReturnHint();
                return view.tutorialFeedingCrewAboard || view.feedingStartRemaining <= Ctx.Tuning.feeding.feedingStartSeconds ? StationHint() :
                    Note("crew.feed", "Дождитесь возвращения всего экипажа на подлодку.");
            }
            if (MandatoryCourse && view.TutorialFeedingOpen && Player.IsInside && !InLock)
            {
                hint = StationHint();
                if (hint.Id != null) return hint;
            }
            if (!MandatoryCourse && !HintsEnabled) return default;
            if (!MandatoryCourse && view.firstFeedingClockStarted && Player.IsInside && !InLock)
            {
                hint = FirstFeedingHint(ui.Page == UiPage.Terminal && Ctx.SelectedConsole?.kind == ShipConsoleKind.Reservoir);
                if (hint.Id != null) return hint;
            }
            hint = CooperativeFishingHint();
            if (hint.Id != null) return hint;
            if (MandatoryCourse)
            {
                if (view.feedingStarted) return default;
                if (!view.tutorialFeedingReady && !Done("practice.secondExit") && (Player.IsInside || InLock))
                    return LockHint(false,"second.depart","Выходите в море за уловом для Кракена.");
                if (Player.IsInside && !InLock && !view.SecondDiveFoodReady(World.progression))
                    hint = LockHint(false,"second.more","Для кормления нужно больше рыбы. Продолжайте ловить и отправлять улов.");
                else hint = FishingHint();
                if (hint.Id != null) return hint;
            }
            return SituationalHint();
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
                sentOption=null;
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
            string campaign = World && World.View!=null ? World.View.tutorialCampaignId : null;
            if (campaign != activeCampaign)
            {
                activeCampaign=campaign;
                profile.Flush();
                profile=new TutorialProfile(profileId,campaign);
                sentOption=null;
                ResetSession();
            }
            if (player && World && World.TutorialProfileReceived && sentOption!=profile.Enabled)
            {
                World.SetTutorialOption(profile.Enabled,false);
                sentOption=profile.Enabled;
            }
            bool gamePage = ui.Page is UiPage.None or UiPage.Terminal or UiPage.SkillTree or UiPage.Cargo;
            bool available = owner && World && World.View != null && World.TutorialProfileReceived && !UiInputGate.WorldLoading && (MandatoryCourse || MandatoryFeedPipe || profile.Enabled);
            if (!available)
            {
                ResetPipeCamera();
                desired = default;
                display.Hide();
                return;
            }
            bool presenting = gamePage && !ui.HasDialog && !ui.CheatsOpen && !owner.IsDead &&
                !(Ctx.Session.lobby && Ctx.Session.lobby.OverlayActive);
            if (presenting) ReadyAge += Time.unscaledDeltaTime;
            var fish=Ctx.Harpoon ? Ctx.Harpoon.HookedFish : null;
            var stage=fish ? fish.LessonStage : FishLessonStage.None;
            if (stage!=lastFishStage) { nextPoll=0; lastFishStage=stage; }
            if (Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + .12f;
                if (World.View.shipOnboardingReleased)
                {
                    ObserveFishing();
                    ObserveStations();
                }
                ObserveContext();
                desired = presenting && (MandatoryTour || ReadyAge >= config.firstHintDelay) ? Choose() : default;
            }
            if (!presenting) { ResetPipeCamera(); desired = default; display.Hide(); return; }
            if (!eye) eye = owner.GetComponentInChildren<Camera>();
            if (desired.HasTarget && (!desired.Target || !desired.Target.gameObject.activeInHierarchy)) desired = default;
            if (desired.Id == "tour.stock" && !AtReservoirIntroduction)
            {
                desired = default;
                nextPoll = 0;
            }
            if (desired.Id == "tour.U03" && (!Examining(Ctx.SelectedConsole, UiPage.SkillTree) ||
                !ui.skills.TutorialScope("personal") || !display.CanFocus(desired, eye)))
            {
                desired = default;
                nextPoll = 0;
            }
            UpdatePipeCamera(desired);
            display.Draw(desired, eye, ui.Settings.reduceInterfaceMotion);
            float readSeconds = 0;
            if (desired.Timed)
            {
                if (TutorialMilestones.IsTour(desired.Id) || desired.Id == "D07")
                {
                    readingProgress.TryGetValue(desired.Id, out var progress);
                    readSeconds = (progress.text == desired.Text ? progress.seconds : 0f) + display.ReadableDelta;
                    readingProgress[desired.Id] = (desired.Text, readSeconds);
                }
                else readSeconds = VisibleSeconds(desired.Id);
            }
            if (desired.Timed && readSeconds >= desired.Duration)
            {
                if (desired.Id == "tour.stock")
                {
                    reservoirReadLocally = true;
                    display.Hide();
                }
                readingProgress.Remove(desired.Id);
                Complete(desired.Id);
                desired = default;
                nextPoll = 0;
            }
        }

        void OnDestroy()
        {
            ResetPipeCamera();
            if (Instance==this) Instance=null;
            ResetStations();
            profile?.Flush();
            display?.Dispose();
        }
        void OnApplicationPause(bool paused) { if (paused) profile?.Flush(); }
        void OnApplicationQuit() => profile?.Flush();
    }
}
