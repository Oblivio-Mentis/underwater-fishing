using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector
    {
        internal bool HudRead => Done("tour.hud");
        bool InterruptedHudTour => !Player || Player.IsDead || Player.IsHypoxic || LowAir || Player.IsTrapped ||
            Player.RaidGripVisual != 0 || Player.AirReserveRemaining > 0 ||
            (DiverMotor.PressureEnabled && !Player.IsInside && Player.PressureStress >= Player.tuning.stressWarning) ||
            (ui.hud.warnings && ui.hud.warnings.HasUrgentSignal);

        internal bool ConcealInstruments => !World || World.View == null || !World.TutorialProfileReceived ||
            (MandatoryTour && !HudRead && !InterruptedHudTour);
        internal bool ShowTourVitals => World && World.TutorialProfileReceived && World.View != null &&
            (!MandatoryTour || InterruptedHudTour || Done("H01") ||
             StationsRead && ui.Page == UiPage.None && RaidWorld.NearTutorialAirlock(Player));
        internal bool ShowTourFeeding => World && World.View?.firstFeedingClockStarted == true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool ReviewKey(string name) => display != null && display.ReviewKey(name);
#endif
        internal float PromptOffset => display?.PromptOffset ?? 0;
        internal void FilterControlHints(ref HudHint hint) => display?.FilterControlHints(ref hint);

        TutorialHint HudTour()
        {
            if (!StationsRead || HudRead || InterruptedHudTour || ui.Page != UiPage.None) return default;
            var chamber = Nereid.NereidAirlock.Active;
            if (!chamber) return default;
            if (!RaidWorld.NearTutorialAirlock(Player))
                return Point("tour.airlock", "Подойдите к шлюзу перед выходом в море.", chamber.PassagePoint(false, false));

            var hud = ui.hud.instruments;
            return !Done("H01")
                ? Aim("H01", "Это ваши показатели здоровья и кислорода. Во время плавания кислород постепенно заканчивается.",
                    hud.oxygenValue.transform.parent, true, 1.5f)
                : Aim("H02", "Здоровье снижается, когда заканчивается кислород или вас атакуют враги.",
                    hud.healthValue.transform.parent, true, 2f);
        }

        TutorialHint FeedingClockLesson()
        {
            if (!ShowTourFeeding || !HudRead || Done("H03") || ui.Page != UiPage.None) return default;
            var hud = ui.hud.instruments;
            var hint = Aim("H03", "В этот промежуток времени Кракен потребует еду. Успейте наловить рыбы для кормления.",
                hud.minimum.rectTransform, true, 3.75f);
            hint.FocusEnd = hud.maximum.rectTransform;
            return hint;
        }

        Factory.FactoryVisuals processingVisuals;
        TutorialHint ProcessingLesson()
        {
            if (!Player.IsInside || Done("Processing.Pipe") || World.FirstProcessingSentAt <= 0 ||
                Time.unscaledTime - World.FirstProcessingSentAt > 20f) return default;
            return Note("Processing.Pipe", "Улов отправился по трубе в переработчик. Обработка одной рыбы занимает {seconds} с.", true, 4f);
        }

        void TurnToProcessingPipe()
        {
            float age = Time.unscaledTime - World.FirstProcessingSentAt;
            if (age < 0 || age > 2.8f) return;
            if (!processingVisuals)
                processingVisuals = FindFirstObjectByType<Factory.FactoryVisuals>();
            if (!processingVisuals || !processingVisuals.processRoute) return;
            var target = processingVisuals.processRoute.WorldPoint(Mathf.Lerp(.22f, .58f, Mathf.InverseLerp(.8f, 2.8f, age)));
            var toPipe = target - eye.transform.position;
            if (toPipe.sqrMagnitude < .01f) return;
            var direction = Vector3.RotateTowards(eye.transform.forward, toPipe.normalized, 3.8f * Time.unscaledDeltaTime, 0);
            Player.LookAtConsole(eye.transform.position + direction);
        }
    }
}
