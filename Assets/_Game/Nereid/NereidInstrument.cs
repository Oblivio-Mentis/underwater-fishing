using TMPro;
using UnityEngine;

namespace Raid.Nereid
{
    // Each instrument is an ordinary prefab. The display observes the same snapshot as the HUD.
    public sealed class NereidInstrument : MonoBehaviour
    {
        public ShipConsole console;
        [Tooltip("Line tracked by a passive status screen.")]
        public ShipConsoleKind displayKind;
        public ShipConsoleKind Kind => console ? console.kind : displayKind;
        public TMP_Text readout;
        public Transform gauge;
        float nextSample;

        void LateUpdate()
        {
            if (readout == null) return;
            var ui = UI.UiRoot.Instance;
            bool open = console && ui != null && ui.Context.SelectedConsole == console &&
                (ui.Page == UI.UiPage.Terminal || ui.Page == UI.UiPage.SkillTree);
            if (readout.gameObject.activeSelf == open) readout.gameObject.SetActive(!open);
            // This terminal has no physical progress meter. A zero-width
            // emissive mesh used to leave a bright point below the display.
            if (Kind == ShipConsoleKind.SkillTree && gauge && gauge.gameObject.activeSelf)
                gauge.gameObject.SetActive(false);
            if (open || Time.unscaledTime < nextSample) return;
            nextSample = Time.unscaledTime + .25f;
            var world = RaidWorld.Instance;
            if (!world || !world.NetworkObject || !world.IsClientInitialized || world.View == null) return;
            var team = world.View;
            var route = world.FishRoute;
            string heading, value, detail;
            float ratio;
            switch (Kind)
            {
                case ShipConsoleKind.Process:
                case ShipConsoleKind.Feed:
                    bool feed = Kind == ShipConsoleKind.Feed;
                    var target = feed ? CatchDestination.Feed : CatchDestination.Process;
                    int count = team.tank.FindAll(item => FishRouteQuote.IsDraft(item,target)).Count;
                    bool flowing = route.active && route.feeding == feed;
                    heading = feed ? "КОРМЛЕНИЕ" : "ПЕРЕРАБОТКА";
                    value = flowing ? $"Поток   {route.completed} / {route.total}" : $"Назначено   {count}";
                    detail = feed
                        ? $"Рацион   {TeamProgress.FoodText(team.offeringPoints)} / {TeamProgress.FoodText(team.CurrentFoodRequirement(world.progression))}\n{Raid.UI.FeedingCycleText.Status(team)}"
                        : "Линия разделки";
                    detail += flowing ? (route.stopping ? "\nКлапан закрыт" : "\nТрубопровод открыт") :
                        (route.active ? "\nДругая линия занята" : count > 0 ? "\nГотово к пуску" : "\nОжидание назначения");
                    ratio = flowing ? (float)route.completed / Mathf.Max(1,route.total) : (float)count / Mathf.Max(1,team.tank.Count);
                    break;
                case ShipConsoleKind.CargoControl:
                    int cap = team.Capacity(world.progression);
                    heading = "ПРИЁМКА УЛОВА";
                    value = $"Загрузка   {team.CargoUsed} / {cap}";
                    detail = team.hoistPhase switch {
                        HoistPhase.Loading => team.CargoUsed>0 ? "ЛКМ  ·  поднять клеть" : "Клеть готова к загрузке",
                        HoistPhase.Raising => "Подъём к приёмнику",
                        HoistPhase.Unloading => "Выгрузка в резервуар",
                        _ => "Возврат клети"
                    };
                    ratio = (float)team.CargoUsed / Mathf.Max(1,cap);
                    break;
                case ShipConsoleKind.Depths:
                    heading = "НАВИГАЦИЯ"; value = $"Глубина   {world.CurrentDepth}";
                    detail = world.TravelRemaining > 0 ? $"Переход   {Mathf.CeilToInt(world.TravelRemaining)} с" : "Выбрать глубину";
                    ratio = world.CurrentDepth / 2f; break;
                case ShipConsoleKind.SkillTree:
                    heading = "ОСНАЩЕНИЕ"; value = "Модули экипажа"; detail = "Дерево развития"; ratio = 0; break;
                default:
                    heading = "ПОЛЕ УЛОВА"; value = $"Улов   {team.tank.Count} / {team.ReservoirCapacity(world.progression)}";
                    detail = route.active ? (route.feeding ? "Подача к пасти" : "Подача в переработчик") : "Выбрать назначение рыбы";
                    ratio = (float)team.tank.Count / Mathf.Max(1,team.ReservoirCapacity(world.progression));
                    var raid=world.threats;
                    if(raid && raid.DefenseActive)
                    {
                        var field=raid.Defense;
                        detail=field.breached && field.phase==DefensePhase.Resolution?"Поле разрушено · перехватите улов":
                            field.phase==DefensePhase.Recovery?"Генераторы восстанавливаются":"Прочность поля   "+Mathf.CeilToInt(field.Ratio*100)+"%";
                        ratio=field.Ratio;
                    }
                    break;
            }
            string label = $"<color=#76CCD0>{heading}</color>\n\n<size=132%>{value}</size>\n\n{detail}";
            if (readout.text != label) readout.SetText(label);
            if (gauge != null)
            {
                var scale = gauge.localScale;
                scale.x = Mathf.Clamp01(ratio);
                gauge.localScale = scale;
            }
        }
    }
}
