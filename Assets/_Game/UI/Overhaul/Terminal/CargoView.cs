using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class CargoView : UiView
    {
        public TMP_Text capacity, phase, remaining, stock, manifest, description, status;
        public Image capacityBar, phaseBar;
        public Image[] steps;

        public void Refresh()
        {
            if (!gameObject.activeInHierarchy || App == null) return;
            var context = App.Context;
            var view = context.View;
            if (view == null) { Set(status, UiText.NoConfirmedState); return; }
            Set(capacity, UiText.CargoCapacity(view.CargoUsed, view.Capacity(context.Tuning)));
            Fraction(capacityBar, (float)view.CargoUsed / Mathf.Max(1, view.Capacity(context.Tuning)));
            capacityBar.color = view.CargoUsed >= view.Capacity(context.Tuning) ? UiTheme.Amber : UiTheme.Cyan;
            Set(phase, UiText.Phase(view.hoistPhase));
            for (int i = 0; i < steps.Length; i++)
            {
                bool active = i == (int)view.hoistPhase;
                steps[i].color = active ? UiTheme.Cyan : UiTheme.Panel;
                steps[i].GetComponentInChildren<TMP_Text>().color = active ? UiTheme.Steel : UiTheme.Text;
            }
            float duration = view.HoistDuration(view.hoistPhase, context.Tuning);
            Fraction(phaseBar, view.hoistPhase == HoistPhase.Loading ? 0 : 1 - view.hoistRemaining / duration);
            Set(remaining, view.hoistPhase == HoistPhase.Loading ? UiText.CargoPhaseSequence : UiText.CargoRemaining(view.hoistRemaining));
            Set(description, view.hoistPhase == HoistPhase.Loading ? view.cargo.Count == 0 ? "Загрузите улов физической кнопкой, затем запустите подъём на посту управления." : UiText.CargoLoadingHint :
                view.hoistPhase == HoistPhase.Raising ? UiText.CargoRaisingHint : view.hoistPhase == HoistPhase.Unloading ? UiText.CargoUnloadingHint : UiText.CargoReturningHint);
            Set(stock, UiText.DeliveredStock(view.tank.Count(item => !item.IsSalvage)));
            Set(manifest, view.cargo.Count == 0 ? "Контейнер пуст" : string.Join("   ·   ", view.cargo.GroupBy(UiText.CargoName).Select(group => group.Key + " ×" + group.Count())));
            Set(status, TerminalParts.BaseReason(App, true));
        }
    }
}
