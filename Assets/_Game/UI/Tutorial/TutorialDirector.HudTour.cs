using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector
    {
        static readonly string[] hudSteps = { "H01", "H02", "H03", "H04", "H05" };
        static readonly float[] hudSeconds = { 1.5f, 2f, 3.75f, 3.25f, 3f };
        static readonly string[] hudText = {
            "Это ваши показатели здоровья и кислорода. Во время плавания кислород постепенно заканчивается.",
            "Здоровье снижается, когда заканчивается кислород или вас атакуют враги.",
            "В этот промежуток времени Кракен потребует еду. Успейте наловить достаточно рыбы для кормления.",
            "Здесь видно, сколько еды можно получить из улова и сколько требуется Кракену для насыщения.",
            "Здесь указано, сколько рыбы сейчас в резервуаре и сколько он вмещает."
        };
        internal bool HudRead => Done("tour.hud");
        bool InterruptedHudTour => !Player || Player.IsDead || Player.IsHypoxic || LowAir || Player.IsTrapped ||
            Player.RaidGripVisual != 0 || Player.AirReserveRemaining > 0 ||
            (DiverMotor.PressureEnabled && !Player.IsInside && Player.PressureStress >= Player.tuning.stressWarning) ||
            (ui.hud.warnings && ui.hud.warnings.HasUrgentSignal);

        internal bool ConcealInstruments => !World || World.View == null || !World.TutorialProfileReceived ||
            (MandatoryTour && !HudRead && !InterruptedHudTour);
        internal bool ShowTourVitals => StationsRead;
        internal bool ShowTourFeeding => StationsRead && Done("H02");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool ReviewKey(string name) => display != null && display.ReviewKey(name);
#endif
        internal float PromptOffset => display?.PromptOffset ?? 0;
        internal void FilterControlHints(ref HudHint hint) => display?.FilterControlHints(ref hint);

        TutorialHint HudTour()
        {
            if (!StationsRead || HudRead || InterruptedHudTour) return default;
            var instruments = ui.hud.instruments;
            for (int i = 0; i < hudSteps.Length; i++)
            {
                var id = hudSteps[i];
                if (Done(id)) continue;
                // Keep the same readable cue while its personal server receipt is in flight.
                if (ShownFor(id, hudSeconds[i])) Complete(id);
                RectTransform start = i switch {
                    0 => (RectTransform)instruments.oxygenValue.transform.parent,
                    1 => (RectTransform)instruments.healthValue.transform.parent,
                    2 => instruments.minimum.rectTransform,
                    3 => instruments.foodIcon.rectTransform,
                    _ => instruments.stockIcon.rectTransform
                };
                var hint = Aim(id, hudText[i], start);
                hint.FocusEnd = i switch {
                    2 => instruments.maximum.rectTransform,
                    3 => instruments.foodReserve.rectTransform,
                    4 => instruments.stock.rectTransform,
                    _ => null
                };
                return hint;
            }
            Complete("tour.hud");
            return default;
        }
    }
}
