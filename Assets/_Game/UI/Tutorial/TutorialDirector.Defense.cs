using Raid.Nereid;
using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector
    {
        int observedRaid, previousInterceptions, previousShieldDefenses;
        bool sawLiveRaid, guidedCarrier, guidedExit;
        int resultLost, resultReturned;
        float resultExpires;

        bool TutorialDefenseInProgress => Ctx.Threats && Ctx.Threats.Defense.phase is
            DefensePhase.Warning or DefensePhase.Encirclement or DefensePhase.Assault or DefensePhase.Resolution;

        void ObserveDefense()
        {
            var threats = Ctx.Threats;
            var raid = threats ? threats.Defense : default;
            if (raid.seed != observedRaid)
            {
                observedRaid = raid.seed;
                previousInterceptions = raid.interceptedFish;
                sawLiveRaid = guidedCarrier = guidedExit = false;
                if (raid.seed != 0) resultExpires = 0;
            }

            var tool = Ctx.Harpoon;
            int shieldDefenses = tool ? tool.ShieldDefenses : 0;
            if (previousShieldDefenses >= 0 && shieldDefenses > previousShieldDefenses && !raid.provoked && raid.seed != 0)
                Complete("D03");
            previousShieldDefenses = shieldDefenses;
            if (raid.seed == 0 || raid.provoked) return;

            if (guidedExit && !Player.IsInside && !InLock)
            {
                Complete("D01");
                guidedExit = false;
            }
            if (!Done("D04") && Done("D04.Wave") && Done("D02.Shield") && Done("D04.Enemies") && Done("D04.Stock"))
                Complete("D04");
            if (guidedCarrier && raid.interceptedFish > previousInterceptions) Complete("D06");
            previousInterceptions = raid.interceptedFish;
            if (raid.phase != DefensePhase.Recovery)
            {
                sawLiveRaid = true;
                return;
            }
            if (!sawLiveRaid) return;
            sawLiveRaid = false;
            resultLost = raid.lost;
            resultReturned = raid.interceptedFish;
            resultExpires = Time.unscaledTime + 12;
        }

        TutorialHint DefenseHint()
        {
            if (!TutorialDefenseInProgress)
            {
                if (Time.unscaledTime >= resultExpires || Done("D07")) return default;
                string result = resultLost > 0 ? Copy("D07.loss", "Часть улова была потеряна.") : Copy("D07.saved", "Вам удалось сохранить улов.");
                if (resultReturned > 0) result += " " + Copy("D07.returned", "Возвращено рыб: {count}.").Replace("{count}", resultReturned.ToString());
                if (Ctx.View.tank.Exists(item => item != null && !item.IsSalvage))
                    result += " " + Copy("D07.remaining", "Рыбу в резервуаре можно отправить на кормление или переработку.");
                return Note("D07", result, true, 6);
            }

            var threats = Ctx.Threats;
            var raid = threats.Defense;
            if (raid.provoked || Player.IsDead) return default;
            var chamber = NereidAirlock.Active;
            bool needExit = Player.IsInside || chamber && chamber.Contains(Player.transform.position);
            bool basicDefense = !Done("D07");
            if (raid.breached)
            {
                bool hasCarrier = FindDefenseAttacker(DefenseUrgency.Stock, true, out var carrier);
                if (!Done("D05"))
                {
                    const string breach = "Щит пробит! Хищники могут украсть ваш улов.";
                    if (hasCarrier && !needExit) return AttackerHint("D05", breach, carrier, true, 2.4f);
                    return Note("D05", breach, true, 2.4f);
                }
                if (!Done("D06"))
                {
                    if (hasCarrier)
                    {
                        if (needExit) return AirlockGuide("D06.Exit", Copy("D06.exit-path", "Выйдите через шлюз, чтобы перехватить хищника."), true);
                        guidedCarrier = true;
                        return AttackerHint("D06", "Перехватите хищника с рыбой. Выловите его гарпуном, и улов вернётся в резервуар.", carrier);
                    }
                    if (!needExit && FindDefenseAttacker(DefenseUrgency.Stock, false, out var seeker))
                        return AttackerHint("D05.Threat", "Хищник подбирается к незащищённой рыбе.", seeker);
                }
                return default;
            }
            if (!basicDefense || raid.phase == DefensePhase.Resolution) return default;
            if (needExit)
            {
                guidedExit = true;
                string text = Done("D01") ? Copy("D01.exit-again", "Выйдите к резервуару через шлюз.") : Copy("D01.exit-first", "Голодный Кракен привлёк хищников. Выйдите к резервуару через шлюз.");
                return AirlockGuide("D01.Exit", text, true);
            }
            var instruments = ui.hud ? ui.hud.instruments : null;
            if (Ctx.Harpoon && Ctx.Harpoon.TryHookedDefense(out var hooked))
            {
                if (!Done("D03") && !hooked.ocean && hooked.victim < 0 && (hooked.shieldAttached || hooked.kind == DefenseSpecies.Rammer))
                {
                    string pull = hooked.shieldAttached ? Copy("D03.pull-remora", "Тяните прилипалу гарпуном, пока она не оторвётся от щита.") :
                        Copy("D03.pull-rammer", "Подтяните таранщика к руке, когда он ослабеет. Его стая потеряет строй.");
                    return AttackerHint("D03", pull, hooked);
                }
                return default;
            }
            if (!Done("D03") && FindDefenseAttacker(DefenseUrgency.Shield, false, out var attacker))
            {
                string instruction = attacker.shieldAttached
                    ? Copy("D03.hook-remora", "Зацепите прилипалу гарпуном и тяните, чтобы оторвать её от щита.")
                    : attacker.kind == DefenseSpecies.Rammer
                        ? Copy("D03.hook-rammer", "У таранщика бронированный лоб. Зацепите его сбоку и подтяните к себе.")
                        : Copy("D03.hook-other", "Зацепите хищника гарпуном, чтобы отвести его от щита.");
                return AttackerHint("D03", instruction, attacker);
            }
            if (!Done("D01") && raid.phase is DefensePhase.Warning or DefensePhase.Encirclement)
                return Point("D01", "Кракен остался голодным. Защитите улов у резервуара.", threats.FieldContact(Player.transform.position), true, 4);
            if (!Done("D02"))
                return Point("D02", "Защитный щит не позволяет хищникам добраться до рыбы.", threats.FieldContact(Player.transform.position), true, 4);
            if (!instruments || !Visible(instruments.defense) || raid.wave <= 0) return default;
            if (!Done("D02.Shield") && Visible(instruments.defenseShield))
                return Aim("D02.Shield", "Следите за прочностью щита. При нуле хищники прорвутся к рыбе.", instruments.defenseShield.transform, true, 4);
            if (!Done("D04.Wave") && Visible(instruments.defenseWave))
                return Aim("D04.Wave", "Здесь указан номер текущей волны.", instruments.defenseWave.transform, true, 3);
            // The shield row was introduced above in D02. Keep each of the four readouts visible only once.
            if (!Done("D04.Enemies") && raid.waveTelemetryValid && Visible(instruments.defenseEnemies))
                return Aim("D04.Enemies", "Столько хищников ещё осталось в этой волне.", instruments.defenseEnemies.transform, true, 3);
            if (!Done("D04.Stock") && raid.initialStockValid && Visible(instruments.defenseStock))
                return Aim("D04.Stock", "Здесь виден оставшийся улов и его запас в начале нападения.", instruments.defenseStock.transform, true, 4);
            return default;
        }

        bool FindDefenseAttacker(DefenseUrgency urgency, bool carrying, out ThreatDirector.AttackerSnapshot best)
        {
            best = default;
            var threats = Ctx.Threats;
            int hookedId = Ctx.Harpoon && Ctx.Harpoon.TryHookedDefense(out var hooked) ? hooked.id : 0;
            float bestDistance = float.PositiveInfinity;
            int bestRank = -1;
            for (int i = 0; i < threats.DefenseActorCount; i++)
            {
                var actor = threats.DefenseActorAt(i);
                if (actor.ocean || actor.id <= 0 || actor.urgency != urgency) continue;
                if (urgency == DefenseUrgency.Stock && (actor.stolenId > 0) != carrying) continue;
                if (actor.pose == AttackerPose.Retreat && !carrying) continue;
                int rank = actor.id == hookedId ? 3 : actor.shieldAttached ? 2 : actor.pose == AttackerPose.Strike ? 1 : 0;
                float distance = (Player.transform.position - actor.position).sqrMagnitude;
                if (rank < bestRank || rank == bestRank && distance >= bestDistance) continue;
                best = actor;
                bestRank = rank;
                bestDistance = distance;
            }
            return bestRank >= 0;
        }

        TutorialHint AttackerHint(string id, string message, ThreatDirector.AttackerSnapshot actor, bool timed = false, float seconds = 0)
        {
            if (Ctx.Threats.TryDefenseSurface(actor.id, out var body)) return Aim(id, message, body, timed, seconds);
            return Point(id, message, actor.position, timed, seconds);
        }

        TutorialHint AirlockGuide(string id, string reason, bool outbound)
        {
            var chamber = NereidAirlock.Active;
            if (!chamber) return Point(id, reason, outbound ? Ctx.Threats.DefenseCenter : World.tuning.terminalPosition);
            if (World.Airlock.Busy) return Note(id, Copy("Airlock.Wait", "Дождитесь окончания цикла шлюза."));
            return LockHint(!outbound, id, reason);
        }
    }
}
