using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector : MonoBehaviour
    {
        float observedHealth, damageHintUntil;
        bool guidedLowAir;
        int observedPredator;
        float petInteractionUntil;

        void ResetContext()
        {
            observedHealth = -1;
            observedPredator = 0;
            damageHintUntil = resultExpires = 0;
            previousShieldDefenses = -1;
            observedRaid = previousInterceptions = 0;
            guidedLowAir = sawLiveRaid = guidedCarrier = guidedExit = false;
            petInteractionUntil = 0;
        }

        void ObserveContext()
        {
            if (!Player || !World || Ctx.View == null) return;
            if (observedHealth >= 0 && Player.Health < observedHealth && !Player.IsDead)
                damageHintUntil = Time.unscaledTime + 24;
            observedHealth = Player.Health;

            var pet = World.Gosha;
            if (pet.Active && (World.IsHoldingGosha(Player) || pet.Rider == Player.OwnerId && pet.Mode == GoshaMode.Riding ||
                pet.OrderOwner == Player.OwnerId && pet.Work != (byte)GoshaWork.None))
                petInteractionUntil = Time.unscaledTime + 24;
            if (Player.IsDead) guidedLowAir = false;
            if (guidedLowAir && Player.IsInside && !Player.IsDead)
            {
                Complete("Oxygen.Return");
                guidedLowAir = false;
            }
            if (!Player.IsInside && !LowAir) guidedLowAir = false;
            ObserveDefense();
        }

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
                    return Aim("Rescue.Self", Copy("Rescue.gauge", "Эта шкала показывает, сколько осталось до освобождения."), warnings.escapeTrack.transform);
                return Note("Rescue.Self", Copy("Rescue.key","Чтобы вырваться, удерживайте {rescue}."));
            }
            if (LowAir)
            {
                if (!Done("Oxygen.Gauge") && instruments && Visible(instruments.oxygenBar))
                    return Aim("Oxygen.Gauge", "По этому индикатору видно, сколько воздуха осталось в баллоне.", instruments.oxygenBar.transform, true, 3);
                if (!Done("Oxygen.Return") && !Player.IsHelpless && !Player.IsTrapped)
                {
                    guidedLowAir = true;
                    return AirlockGuide("Oxygen.Return", Copy("Oxygen.return-path", "В герметичном отсеке баллон снова наполняется."), false);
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
            if (!nearest) return PredatorEncounterHint();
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
            if (Ctx.View?.r2Tutorial != true || !Ctx.View.firstFeedingClockStarted || Player.IsInside || !Ctx.Threats ||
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

        TutorialHint CooperativeFishingHint()
        {
            var tool = Ctx.Harpoon;
            var fish = tool ? tool.HookedFish : null;
            if (!tool || Done("fish.crew") || Player.IsInside || Player.IsHelpless) return default;
            if (!fish && tool.OwnsHarpoon && !tool.HandsFull && !tool.HasDefenseLine && !tool.HasBallLine && !tool.TetherActive)
            {
                FishActor nearest=null;
                float squared=tool.FishingRange*tool.FishingRange;
                var origin=Player.transform.position + Vector3.up*.6f;
                foreach(var mate in Ctx.Players)
                {
                    if (!mate || mate==Player || mate.IsHelpless) continue;
                    var target=mate.GetComponent<HarpoonTool>()?.HookedFish;
                    if (!target || !target.RequiresPartner || target.HookCount!=1 || target.Mode<FishMode.Hooked ||
                        target.Mode>FishMode.Tired) continue;
                    float distance=(target.transform.position-origin).sqrMagnitude;
                    if(distance>=squared || !ClearToFish(tool,origin,target)) continue;
                    nearest=target;
                    squared=distance;
                }
                if(nearest) return Aim("CoopFish.Join","Попадите гарпуном в ту же рыбу, чтобы помочь напарнику.",nearest.transform);
            }
            if (!fish || !fish.RequiresPartner || fish.Mode < FishMode.Hooked || fish.Mode > FishMode.Tired) return default;
            if (fish.HookCount >= 2)
            {
                if (!Done("CoopFish.Reels"))
                    return Aim("CoopFish.Reels", "Нагружайте оба троса одновременно. Один из вас должен подтянуть рыбу к руке.", fish.transform, true, 5);
                return default;
            }
            if (!Done("CoopFish.Partner"))
                return Aim("CoopFish.Partner", "Для ловли этой рыбы потребуется напарник. Его гарпун должен попасть в ту же рыбу.", fish.transform, true, 5);
            return default;
        }

        TutorialHint SituationalHint()
        {
            if (Player.IsDead || Player.IsHelpless || Player.IsTrapped) return default;
            var instruments = ui.hud ? ui.hud.instruments : null;
            if (!Done("Health") && Time.unscaledTime < damageHintUntil && instruments && Visible(instruments.healthBar))
                return Aim("Health", "Вы получили урон. На шкале здоровья виден оставшийся запас.", instruments.healthBar.transform, true, 4);

            var pet = World.Gosha;
            if (!Done("Gosha") && pet.Active && Ctx.View.goshaTamed && Time.unscaledTime < petInteractionUntil)
                return Point("Gosha", "Гошу можно взять на руки и погладить. «Самостоятельность» учит его ловить рыбу, а «Сборщик хлама» — приносить материалы.", pet.Position, true, 6);

            if (TryEquipmentHint(instruments, out var equipment)) return equipment;
            if (!Done("Depth.Navigation") && Player.IsInside && Ctx.View.highestDepth > 1 && World.CurrentDepth < Ctx.View.highestDepth)
            {
                var station = ContextStation(ShipConsoleKind.Depths);
                if (station)
                {
                    if (ui.Page == UiPage.Terminal && Ctx.SelectedConsole == station && ui.terminal && Visible(ui.terminal.navigationPage))
                        return Aim("Depth.Navigation", "Выберите открытую глубину. Для перехода соберите экипаж на борту и разгрузите клеть.", ui.terminal.navigationPage, true, 5);
                    return Aim("Depth.Console", "Доступна новая глубина. На навигационном мониторе можно выбрать маршрут.", station.screenAnchor ? station.screenAnchor : station.transform);
                }
            }
            if (!Done("Radar") && ui.Page == UiPage.None && !Player.IsInside && !InLock && instruments && Visible(instruments.submarine))
                return Aim("Radar", "Значок подлодки на радаре показывает, в какую сторону плыть домой.", instruments.submarine.transform, true, 5);
            return default;
        }

        ShipConsole ContextStation(ShipConsoleKind kind)
        {
            foreach (var station in ShipConsole.Stations)
                if (station && station.kind == kind && station.gameObject.scene == Player.gameObject.scene) return station;
            return null;
        }

        bool TryEquipmentHint(DiveInstruments instruments, out TutorialHint hint)
        {
            hint = default;
            if (ui.Page == UiPage.SkillTree && ui.skills && ui.skills.InspectedTechnology is TechItem inspected)
                return TryTeachEquipment(inspected.id, ui.skills.branchTitle.transform, out hint);
            if (ui.Page != UiPage.None || !Ctx.Harpoon) return false;

            var rig = World.AimedInvention ?? Ctx.Harpoon.CarriedInvention;
            if (rig != null && TryTeachEquipment(rig.kind, World.RigAnchor(rig.serial), out hint)) return true;
            if (World.AimingAtVendingMachine && World.TryRackProduct(Player, true, out var product) &&
                TryTeachEquipment(product.id, World.AimedVendor?.PromptAnchor, out hint)) return true;

            var tool = Ctx.Harpoon;
            for (int i = 0; i < tool.SlotCount; i++)
            {
                int slot = (tool.ActiveSlot + i) % tool.SlotCount;
                var stack = tool.InventionInSlot(slot);
                if (stack.count <= 0) continue;
                Transform target = instruments && instruments.slots != null && slot < instruments.slots.Length && Visible(instruments.slots[slot])
                    ? instruments.slots[slot].transform : null;
                if (TryTeachEquipment(stack.kind, target, out hint)) return true;
            }
            return false;
        }

        bool TryTeachEquipment(string kind, Transform target, out TutorialHint hint)
        {
            hint = default;
            string id = "Equipment." + kind;
            if (Done(id) || Ctx.View.TechRank(kind, "unlock") <= 0) return false;
            var item = TechCatalog.Find(kind);
            if (item == null) return false;
            string message = item.title + ". " + (string.IsNullOrWhiteSpace(item.tutorial) ? item.purpose : item.tutorial);
            hint = target && target.gameObject.activeInHierarchy ? Aim(id, message, target, true, 6) : Note(id, message, true, 6);
            return true;
        }
    }
}
