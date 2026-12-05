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

        void Start()
        {
            if (!readout) return;
            readout.color = Color.white;
            readout.enableAutoSizing = true;
            readout.fontSizeMax = readout.fontSize;
            readout.fontSizeMin = readout.fontSize * .65f;
            readout.textWrappingMode = TextWrappingModes.Normal;
            readout.alignment = TextAlignmentOptions.Center;
        }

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
            var route = world.FeedingRoute;
            string heading, value, detail;
            float ratio;
            switch (Kind)
            {
                case ShipConsoleKind.Process:
                    heading = "ПЕРЕРАБОТКА";
                    value = UI.ProcessingReadout.Summary(world);
                    detail = UI.ProcessingReadout.Lanes(world, false);
                    ratio = (float)UI.ProcessingReadout.Occupied(world) / team.WorkingProcessorLanes;
                    break;
                case ShipConsoleKind.Feed:
                    int count = team.tank.FindAll(item => FishRouteQuote.IsDraft(item)).Count;
                    heading = "КОРМЛЕНИЕ";
                    value = route.active ? $"Поток   {route.completed} / {route.total}" : $"Выбрано   {count}";
                    detail = $"Рацион   {TeamProgress.FoodText(team.offeringPoints)} / {TeamProgress.FoodText(team.CurrentFoodRequirement(world.progression))}\n{UI.FeedingCycleText.Status(team)}";
                    detail += route.active ? (route.stopping ? "\nКлапан закрыт" : "\nТрубопровод открыт") :
                        (count > 0 ? "\nПартия выбрана" : "\nВыберите рыбу на мониторе");
                    ratio = route.active ? (float)route.completed / Mathf.Max(1,route.total) : (float)count / Mathf.Max(1,team.ReservoirCount);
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
                    heading = "НАВИГАЦИЯ"; value = world.CurrentDepth == 1 ? "100 м" : "400 м";
                    detail = world.TravelRemaining > 0 ? $"Переход   {Mathf.CeilToInt(world.TravelRemaining)} с" : "Выбрать глубину";
                    ratio = world.CurrentDepth / 2f; break;
                case ShipConsoleKind.SkillTree:
                    heading = "Улучшения"; value = ""; detail = ""; ratio = 0; break;
                default:
                    heading = "РЕЗЕРВУАР"; value = $"Рыба   {team.ReservoirCount} / {team.ReservoirCapacity(world.progression)}";
                    detail = UI.ProcessingReadout.Summary(world);
                    if (route.active) detail += $"\nКормление   {route.completed} / {route.total}";
                    ratio = (float)team.ReservoirCount / Mathf.Max(1,team.ReservoirCapacity(world.progression));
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
            string label = heading;
            if (value.Length > 0) label += $"\n\n<size=83%>{value}</size>";
            if (detail.Length > 0) label += $"\n<size=69%>{detail}</size>";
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
