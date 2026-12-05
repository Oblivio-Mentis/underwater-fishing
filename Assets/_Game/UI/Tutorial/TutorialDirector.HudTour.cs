using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector
    {
        internal bool HudRead => Done("tour.hud");
        bool ReceivedHud => World && World.View != null && World.TutorialProfileReceived;
        bool InterruptedHudTour => !Player || Player.IsDead || Player.IsHypoxic || LowAir || Player.IsTrapped ||
            Player.RaidGripVisual != 0 || Player.AirReserveRemaining > 0 ||
            (DiverMotor.PressureEnabled && !Player.IsInside && Player.PressureStress >= Player.tuning.stressWarning) ||
            (ui.hud.warnings && ui.hud.warnings.HasUrgentSignal);
        bool ClearCabin => Player && Player.IsInside && !InterruptedHudTour && ui.Page == UiPage.None && !Ctx.DefendingReservoir;
        internal bool ConcealInstruments => !ReceivedHud || World.View.r2Tutorial && !HudRead;
        internal bool ShowTourVitals => ReceivedHud && (!World.View.r2Tutorial || HudRead || Done("H01") ||
            World.View.shipOnboardingReleased && StationsRead && ClearCabin && RaidWorld.NearTutorialAirlock(Player));
        internal bool ShowTourStock => ReceivedHud && (!World.View.r2Tutorial || Done("practice.return"));
        internal bool ShowTourFeeding => ReceivedHud && (!World.View.r2Tutorial || Done("H.Kraken") || Done("H.Window") ||
            World.View.tutorialProcessingReleased && Done("tour.pipe") && ClearCabin);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool ReviewKey(string name) => display != null && display.ReviewKey(name);
#endif
        internal void FilterControlHints(ref HudHint hint) => display?.FilterControlHints(ref hint);

        TutorialHint HudTour()
        {
            if (!ReceivedHud || !World.View.r2Tutorial || !World.View.shipOnboardingReleased ||
                !StationsRead || HudRead || !ClearCabin) return default;
            var chamber=Nereid.NereidAirlock.Active;
            if (!chamber) return default;
            if (!RaidWorld.NearTutorialAirlock(Player))
                return Point("tour.airlock","Подойдите к шлюзу.",chamber.PassagePoint(false,false));

            var hud=ui.hud.instruments;
            return !Done("H01")
                ? Aim("H01","Это ваше здоровье. Если оно закончится, вы погибнете.",hud.healthValue.transform.parent,true,1.5f)
                : Aim("H02","Это запас кислорода. Под водой он расходуется.",hud.oxygenValue.transform.parent,true,2f);
        }

        static string NumberForm(int n,string one,string few,string many) =>
            n%100 is >=11 and <=14 ? many : (n%10) switch {1=>one,2 or 3 or 4=>few,_=>many};

        TutorialHint StockLesson()
        {
            if (!ReceivedHud || !World.View.r2Tutorial || !ShowTourStock || !ClearCabin || Done("H.Stock")) return default;
            var hud=ui.hud.instruments;
            int n=World.View.ReservoirCount;
            string text=$"В резервуаре {n} {NumberForm(n,"рыба","рыбы","рыб")}. Вместимость — {World.View.ReservoirCapacity(Ctx.Tuning)}.";
            var hint=Aim("H.Stock",text,hud.stockIcon.transform,true,2f);
            hint.FocusEnd=hud.stock.rectTransform;
            return hint;
        }

        TutorialHint FeedingClockLesson()
        {
            if (!ReceivedHud || !World.View.r2Tutorial || !World.View.tutorialProcessingReleased ||
                !Done("tour.pipe") || !ClearCabin || Done("H.Window") || World.View.gamePhase!=GameCyclePhase.Day) return default;
            var hud=ui.hud.instruments;
            if (!Done("H.Kraken"))
            {
                int need=World.View.CurrentFoodRequirement(Ctx.Tuning);
                string text=$"Кракена нужно регулярно кормить. Сейчас его потребность — {need} {NumberForm(need,"единица","единицы","единиц")} пищи. Слева — пищевая ценность улова с учётом уже отправленной еды.";
                var food=Aim("H.Kraken",text,hud.foodIcon.transform,true,3.5f);
                food.FocusEnd=hud.foodReserve.rectTransform;
                return food;
            }
            var window=Aim("H.Window","До минимальной отметки Кракен не проголодается. Максимальная отметка — крайний срок наступления голода.",
                hud.minimum.transform,true,3f);
            window.FocusEnd=hud.maximum.rectTransform;
            return window;
        }
    }
}
