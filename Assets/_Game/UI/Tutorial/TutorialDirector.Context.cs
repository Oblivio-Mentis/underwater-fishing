using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector : MonoBehaviour
    {
        bool guidedLowAir;
        int observedPredator;
        void ResetContext() { guidedLowAir = false; observedPredator = 0; }

        static bool Visible(Component component) => component && component.gameObject.activeInHierarchy;
        bool LowAir => !Player.IsInside && Player.Oxygen < Player.AirCapacity * .25f;

        TutorialHint CriticalHint()
        {
            if (Player.IsDead) return default;
            var instruments = ui.hud ? ui.hud.instruments : null;
            if (Player.CanBreakRaidGrip && !Done("Rescue.Self"))
            {
                // The normal danger card already displays the struggle action and its progress.
                var warnings = ui.hud ? ui.hud.warnings : null;
                if (warnings && Visible(warnings.escapeTrack))
                    return Aim("Rescue.Self", "Удерживайте {rescue}, чтобы вырваться", warnings.escapeTrack.transform);
                return Note("Rescue.Self", "Удерживайте {rescue}, чтобы вырваться");
            }
            if (LowAir)
            {
                if (!Done("Oxygen.Gauge") && instruments && Visible(instruments.oxygenBar))
                    return Aim("Oxygen.Gauge", "Мало кислорода", instruments.oxygenBar.transform, true, 3);
                if (!Done("Oxygen.Return") && !Player.IsHelpless && !Player.IsTrapped)
                {
                    guidedLowAir = true;
                    return PassageHint("Oxygen.Return", "Вернитесь за воздухом", true);
                }
                return default;
            }
            if (DiverMotor.PressureEnabled && !Player.IsInside && !Done("Pressure") && instruments && Visible(instruments.pressureRow) &&
                (Player.PressureStress >= Player.tuning.stressWarning || Player.Depth >= (Player.tuning.safeDepth + Player.SafeDepthBonus) * .9f))
                return Aim("Pressure", "Вы близко к пределу скафандра. Поднимитесь, чтобы снизить нагрузку.", instruments.pressureRow, true, 5);
            if (Player.IsHelpless || Player.IsTrapped) return default;

            DiverMotor nearest = null;
            float best = 30f * 30f;
            foreach (var other in Ctx.Players)
            {
                if (!other || other == Player || other.IsConsumed || other.IsInside != Player.IsInside) continue;
                bool animal = (other.RemoraOnFace || other.ThiefHolding) && other.RaidGripVisual > 0;
                if (animal ? Done("Rescue.Predator") : !other.CanBeRescued || Done("Rescue.Crew")) continue;
                float distance = (other.transform.position - Player.transform.position).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = other;
            }
            if (!nearest) return default;
            if ((nearest.RemoraOnFace || nearest.ThiefHolding) && Ctx.Threats &&
                Ctx.Threats.TryDefenseFight(nearest.RaidGripVisual, out var animalTarget))
                return AttackerHint("Rescue.Predator", "Зацепите хищника гарпуном и тяните, чтобы освободить напарника.", animalTarget);
            if (!nearest.CanBeRescued) return default;
            string message = Ctx.RescueTarget == nearest && Ctx.RescueVisible
                ? "Удерживайте {rescue}, чтобы спасти напарника." : "Подплывите к напарнику, чтобы помочь ему.";
            return Aim("Rescue.Crew", message, nearest.transform);
        }

        TutorialHint PredatorEncounterHint()
        {
            if (Player.IsInside || !Ctx.Threats ||
                !Ctx.Threats.TryGetPredatorThreat(Player, observedPredator, out int id, out _, out _) ||
                !Ctx.Threats.TryDefenseFight(id, out var animal) || !animal.ocean)
            {
                observedPredator = 0;
                return default;
            }
            observedPredator = id;
            string key = "encounter." + animal.kind;
            if (Done(key)) return default;
            string message = animal.kind switch
            {
                DefenseSpecies.Rammer => "Таранщик атакует с разгона. Уходите в сторону.",
                DefenseSpecies.Abductor => "Кальмар притягивает языком. Укройтесь за скалой.",
                DefenseSpecies.Thief => "Похититель хватает водолазов. Бросьте рыбу, чтобы он переключился на неё.",
                DefenseSpecies.Remora => "Пиявка бросается к лицу. Держите дистанцию.",
                DefenseSpecies.Stalker => "Охотник кусает вблизи. Разорвите дистанцию.",
                _ => null
            };
            return message == null ? default : AttackerHint(key, message, animal, true, 2f);
        }

    }
}
