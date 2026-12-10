using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector
    {
        internal bool StationsRead => TutorialMilestones.AllStations(World?.LocalProgress);
        internal bool ReservoirIntroOnly => false;

        bool Examining(ShipConsole station, UiPage page) => station && station.isActiveAndEnabled &&
            Player && Player.IsInside && !Player.IsHelpless && station.gameObject.scene == Player.gameObject.scene &&
            ui.PhysicalStation == station && Ctx.SelectedConsole == station && ui.Page == page && station.InRange(Player);

        Transform StationFace(ShipConsoleKind kind)
        {
            foreach (var station in ShipConsole.Stations)
            {
                if (!station || !station.isActiveAndEnabled || station.kind != kind || station.gameObject.scene != Player.gameObject.scene) continue;
                if (station.dispatchButton && station.dispatchButton.palmContact) return station.dispatchButton.palmContact;
                return station.screenAnchor ? station.screenAnchor : station.transform;
            }
            return null;
        }

        TutorialHint AtStation(string id, string text, ShipConsoleKind kind, bool timed = false)
        {
            var face = StationFace(kind);
            if (!face) return default;
            var hint = Aim(id, text, face, timed);
            var station = face.GetComponentInParent<ShipConsole>();
            if (station) hint.WorldHighlight = station.transform;
            return hint;
        }

        SkillNode affordable;
        int previousTeamRevision = -1, previousPersonalRevision = -1;
        MaterialCost previousSpendable;
        PlayerProgress previousBuyer;
        TeamProgress previousMarket;

        SkillNode FirstAffordableUpgrade()
        {
            var buyer = World.LocalProgress;
            if (buyer?.skills == null || buyer.starter.purchaseDone) return null;
            var view = Ctx.View;
            var money = view.Spendable(buyer, true);
            if (previousBuyer == buyer && previousMarket == view && previousTeamRevision == view.teamRevision &&
                previousPersonalRevision == buyer.revision && previousSpendable.Equals(money)) return affordable;
            previousBuyer = buyer;
            previousMarket = view;
            previousTeamRevision = view.teamRevision;
            previousPersonalRevision = buyer.revision;
            previousSpendable = money;
            affordable = null;
            foreach (var node in SkillTreeDefinition.All)
                if (!node.Team && view.CanPurchasePerk(buyer, node, out _)) { affordable = node; break; }
            return affordable;
        }

        TutorialHint AvailableUpgrade()
        {
            if (Done("manual.shopOpened") || FirstAffordableUpgrade() == null) return default;
            return AtStation("manual.upgrade", "Доступно улучшение", ShipConsoleKind.SkillTree);
        }

        TutorialHint ShopHint()
        {
            var station = Ctx.SelectedConsole;
            var shop = ui.skills;
            if (!shop || !station || station.kind != ShipConsoleKind.SkillTree ||
                !Examining(station, UiPage.SkillTree)) return default;
            Complete("manual.shopOpened");
            if (World.LocalProgress.starter.purchaseDone || !shop.TutorialPersonalPage) return default;
            if (!Done("manual.wallet") && shop.treasury is { Length: > 0 } && shop.treasury[0])
            {
                var wallet = Aim("manual.wallet", "Ресурсы общие на весь экипаж", shop.treasury[0].transform, true, 3f);
                wallet.FocusOnly = true;
                if (wallet.HasTarget && display.CanFocus(wallet, eye)) return wallet;
            }
            var node = FirstAffordableUpgrade();
            if (node == null) return default;
            if (shop.TutorialBranchOpen)
            {
                var card = shop.TutorialUpgrade(true);
                if (card && Ctx.View.CanPurchasePerk(World.LocalProgress, SkillTreeDefinition.Get(card.skill), out _))
                    return Aim("manual.buy", "Удерживайте {primary}, чтобы купить улучшение", card.button.transform);
                return default;
            }
            return Aim("manual.shopBranch", "Выберите личное улучшение", shop.TutorialBranchTarget(node));
        }
    }
}
