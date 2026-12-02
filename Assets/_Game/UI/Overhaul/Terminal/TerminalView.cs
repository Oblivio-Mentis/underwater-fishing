using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class TerminalView : UiView
    {
        public RectTransform catalogPage, cardPage, navigationPage;
        public UiMaterialView[] catalogMaterials, cardMaterials;
        public RectTransform gridContent;
        public ScrollRect catalogScroll;
        public Vector2 compactTile = new(249,242), featuredTile = new(323,278);
        public UiFishTileView tilePrefab;
        public TMP_Text emptyState;
        public Button backButton;
        public Image cardIcon;
        public ReservoirCardArt cardArt;
        public TMP_Text cardName, selectedValue, availableValue, selectedColumn;
        public TMP_Text stockValue, freeValue, laneCaption;
        public UiReticleSlider quantitySlider;
        public Button sendFeed, sendProcess, decrement, increment, selectAll;
        public TMP_Text dispatchHint;
        public TMP_Text[] rowCaptions, perOne, perSelection;
        public Image[] rowIcons;
        public UiNavigationDepthView[] depths;
        public UiSoundFeedback sound;
        readonly List<UiFishTileView> tiles = new();
        string selectedSpecies;
        readonly Dictionary<string, (int available, int assigned)> stockBySpecies = new();
        readonly List<string> speciesOrder = new();
        readonly long[] catalogPoints = new long[4], detailPoints = new long[4];
        CatchDestination lane = CatchDestination.Process;
        float catalogPosition = 1;
        bool dragging, editing;
        int desired;
        TMP_Text feedLabel, processLabel;
        InstrumentTarget feedTab, processTab;

        public override void Bind(UiRoot app)
        {
            base.Bind(app);
            backButton.onClick.RemoveListener(BackToCatalog);
            backButton.onClick.AddListener(BackToCatalog);
            quantitySlider.onValueChanged.RemoveListener(ChangeQuantity);
            quantitySlider.onValueChanged.AddListener(ChangeQuantity);
            feedTab = sendFeed.GetComponent<InstrumentTarget>();
            processTab = sendProcess.GetComponent<InstrumentTarget>();
            feedLabel = sendFeed.GetComponentInChildren<TMP_Text>();
            processLabel = sendProcess.GetComponentInChildren<TMP_Text>();
            sendFeed.onClick.AddListener(() => SelectLane(CatchDestination.Feed));
            sendProcess.onClick.AddListener(() => SelectLane(CatchDestination.Process));
            decrement.onClick.AddListener(() => FineAdjustment(-1));
            increment.onClick.AddListener(() => FineAdjustment(1));
            selectAll.onClick.AddListener(() => quantitySlider.value = quantitySlider.maxValue);
            quantitySlider.FineStep = FineAdjustment;
            quantitySlider.DragEnded = EndDrag;
            quantitySlider.onBeginDragAction = BeginDrag;
        }

        public void SelectTab(string key)
        {
            if (App?.Context.SelectedConsole == null && key == "depths") Active(navigationPage, true);
            Refresh();
        }

        public void Refresh()
        {
            if (!gameObject.activeInHierarchy || App?.Context.View == null) return;
            var context = App.Context;
            bool navigation = context.SelectedConsole?.kind == ShipConsoleKind.Depths;
            Active(navigationPage, navigation);
            Active(catalogPage, !navigation && string.IsNullOrEmpty(selectedSpecies));
            Active(cardPage, !navigation && !string.IsNullOrEmpty(selectedSpecies));
            if (navigation)
            {
                RefreshNavigation();
                return;
            }
            RefreshMaterials();
            if (string.IsNullOrEmpty(selectedSpecies)) RefreshCatalog();
            else RefreshCard();
        }

        int Available(string species) => App.Context.World.AvailableSpeciesCount(species);
        int Assigned(string species, CatchDestination destination) => App.Context.View.tank.Count(item =>
            item != null && !item.dispatchCommitted && !item.IsSalvage && item.species == species && item.destination == destination);
        int Selected(string species) => Assigned(species, CatchDestination.Process) + Assigned(species, CatchDestination.Feed);
        int Capacity() => App.Context.World.AvailableSpeciesForSelection(selectedSpecies, lane)
            .Count(item => item.destination == lane || item.destination == CatchDestination.Hold);

        void RefreshMaterials()
        {
            var view = App.Context.View;
            var treasury = view.Treasury;
            var points = catalogPoints;
            ForecastAll(points, out long food);
            decimal required = Math.Max(1, App.Context.FoodRequired * TeamProgress.FoodScale);
            for (int i = 0; i < catalogMaterials.Length; i++)
            {
                bool saturation = i == 4;
                decimal current = saturation ? view.offeringPoints / required * 100m : MaterialStrip.Amount(treasury, i);
                decimal forecast = saturation ? food / required * 100m : points[i] == 0 ? 0 : (points[i] + MaterialStrip.Amount(view.processingRemainder, i)) / 100m;
                catalogMaterials[i].caption.text = saturation ? UiText.SaturationLabel : MaterialStrip.Label(i);
                catalogMaterials[i].SetBalance(current,saturation);
                Set(catalogMaterials[i].forecast, saturation ? UiNumber.SignedPercent(forecast) : UiNumber.SignedGrams(forecast));
                catalogMaterials[i].forecast.color = UiTheme.Cyan;
            }
            for (int i = 0; i < cardMaterials.Length; i++)
            {
                cardMaterials[i].caption.text = ReservoirCardArt.ResourceNames[i];
                cardMaterials[i].SetBalance(MaterialStrip.Amount(treasury, i));
            }
        }

        void RefreshCatalog()
        {
            stockBySpecies.Clear();
            foreach (var item in App.Context.View.tank)
            {
                if (item == null || item.IsSalvage || string.IsNullOrEmpty(item.species)) continue;
                stockBySpecies.TryGetValue(item.species, out var counts);
                if (App.Context.World.AvailableForPlanning(item))
                {
                    counts.available++;
                    if (item.destination != CatchDestination.Hold) counts.assigned++;
                }
                stockBySpecies[item.species] = counts;
            }

            bool changed = speciesOrder.Count != stockBySpecies.Count;
            for (int i = 0; !changed && i < speciesOrder.Count; i++)
                changed = !stockBySpecies.ContainsKey(speciesOrder[i]);
            if (changed)
            {
                speciesOrder.Clear();
                speciesOrder.AddRange(stockBySpecies.Keys);
                speciesOrder.Sort((a,b) => string.Compare(ReelReadout.Species(a), ReelReadout.Species(b), StringComparison.CurrentCulture));
                var grid = gridContent.GetComponent<GridLayoutGroup>();
                bool featured = speciesOrder.Count <= 3;
                grid.constraintCount = featured ? Mathf.Max(1, speciesOrder.Count) : 4;
                grid.cellSize = featured ? featuredTile : compactTile;
                for (int i = 0; i < speciesOrder.Count; i++)
                {
                    if (i == tiles.Count)
                    {
                        var tile = Instantiate(tilePrefab, gridContent);
                        tile.button.onClick.AddListener(() => OpenCard(tile.species));
                        tiles.Add(tile);
                    }
                    var tileView = tiles[i];
                    tileView.species = speciesOrder[i];
                    Set(tileView.caption, ReelReadout.Species(tileView.species));
                    tileView.icon.sprite = DiveInstruments.Art(DiveInstruments.CatchMark(tileView.species));
                    Active(tileView, true);
                }
                for (int i = speciesOrder.Count; i < tiles.Count; i++) Active(tiles[i], false);
            }
            for (int i = 0; i < speciesOrder.Count; i++)
            {
                var counts = stockBySpecies[speciesOrder[i]];
                var tile = tiles[i];
                Set(tile.count, UiNumber.Integer(counts.available));
                tile.selectionFill.fillAmount = counts.available > 0 ? counts.assigned / (float)counts.available : 0;
            }
            Active(emptyState, speciesOrder.Count == 0);
            Set(emptyState, UiText.EmptyReservoir);
        }

        public void OpenCard(string species)
        {
            if (string.IsNullOrEmpty(species)) return;
            catalogPosition = catalogScroll.verticalNormalizedPosition;
            selectedSpecies = species;
            dragging = editing = false;
            Active(catalogPage, false);
            Active(cardPage, true);
            EnterPage(detailInk);
            int available = Available(species);
            quantitySlider.SetValueWithoutNotify(Mathf.Clamp(Selected(species), 0, available));
            RefreshCard();
            sound?.PlayOpen();
        }

        void BackToCatalog()
        {
            FlushSelection();
            selectedSpecies = null;
            dragging = false;
            Active(cardPage, false);
            Active(catalogPage, true);
            EnterPage(catalogInk);
            catalogScroll.verticalNormalizedPosition = catalogPosition;
            RefreshCatalog();
            sound?.PlayClose();
        }

        void SelectLane(CatchDestination destination)
        {
            if (lane == destination) return;
            FlushSelection();
            lane = destination;
            editing = dragging = false;
            RefreshCard();
        }

        void BeginDrag() => dragging = true;
        void EndDrag() { dragging = false; FlushSelection(); }

        void FineAdjustment(int step) => quantitySlider.value = Mathf.Clamp(
            Mathf.RoundToInt(quantitySlider.value) + step, 0, Capacity());

        void ChangeQuantity(float value)
        {
            if (string.IsNullOrEmpty(selectedSpecies)) return;
            if (!App.TryPlanContact(out planContact)) return;
            settleAt = Time.unscaledTime + .22f;
            desired = Mathf.RoundToInt(value);
            editing = true;
            RefreshCard(false);
        }

        // Slider taps, wheel steps and button clicks settle before the plan is saved.
        float settleAt;
        Vector3 planContact;
        public CanvasGroup catalogInk, detailInk;
        CanvasGroup entering;
        float enteredAt;
        void EnterPage(CanvasGroup group)
        {
            if (entering) entering.alpha = 1;
            entering = group;
            enteredAt = Time.unscaledTime;
            UpdatePageInk();
        }
        void UpdatePageInk()
        {
            if (!entering) return;
            float t = App.Settings.reduceInterfaceMotion ? 1 : Mathf.Clamp01((Time.unscaledTime - enteredAt) / .18f);
            entering.alpha = Mathf.Lerp(.4f, 1, Mathf.SmoothStep(0, 1, t));
            if (t >= 1) entering = null;
        }
        void LateUpdate()
        {
            UpdatePageInk();
            if (!editing || dragging || App.CommandPending || Time.unscaledTime < settleAt) return;
            FlushSelection();
        }

        void FlushSelection()
        {
            if (!editing || string.IsNullOrEmpty(selectedSpecies)) return;
            editing = false;
            int delta = desired - Assigned(selectedSpecies, lane);
            if (delta == 0) return;
            var from = delta > 0 ? CatchDestination.Hold : lane;
            var stock = App.Context.World.AvailableSpeciesForSelection(selectedSpecies, lane).Where(item => item.destination == from);
            var ids = (delta > 0 ? stock : stock.Reverse()).Take(Math.Abs(delta)).Select(item => item.id).ToArray();
            if (ids.Length == Math.Abs(delta))
                App.AssignFish(from, delta > 0 ? lane : CatchDestination.Hold, ids, planContact);
        }

        void RefreshCard(bool synchronizeSlider = true)
        {
            var view = App.Context.View;
            int max = Capacity();
            int feed = Assigned(selectedSpecies, CatchDestination.Feed);
            int process = Assigned(selectedSpecies, CatchDestination.Process);
            bool feedLane = lane == CatchDestination.Feed;
            int assigned = feedLane ? feed : process;
            int selected = Mathf.Clamp(editing ? desired : assigned, 0, max);
            Set(feedLabel, feedLane ? "Кракену" : "Кракену  " + UiNumber.Integer(feed));
            Set(processLabel, feedLane ? "Переработка  " + UiNumber.Integer(process) : "Переработка");
            feedTab.selected = feedLane;
            processTab.selected = !feedLane;
            sendFeed.interactable = !App.CommandPending;
            sendProcess.interactable = !App.CommandPending;
            quantitySlider.interactable = max > 0 && !App.CommandPending;
            decrement.interactable = selected > 0 && quantitySlider.interactable;
            increment.interactable = selectAll.interactable = selected < max && quantitySlider.interactable;
            if (synchronizeSlider && !dragging)
            {
                // Shrinking the Slider range can invoke onValueChanged and create a draft
                // assignment during a server refresh. Clamp silently before updating its bounds.
                if (quantitySlider.value > max) quantitySlider.SetValueWithoutNotify(max);
                quantitySlider.maxValue = max;
                quantitySlider.SetValueWithoutNotify(selected);
            }
            CatchItem sample = null;
            int reservoirCount = 0, unassignedCount = 0;
            foreach (var item in view.tank)
            {
                if (!App.Context.World.AvailableForPlanning(item) || item.species != selectedSpecies) continue;
                reservoirCount++;
                if (item.destination == CatchDestination.Hold) unassignedCount++;
                if (sample == null || item.id < sample.id) sample = item;
            }
            var speciesMark = DiveInstruments.CatchMark(selectedSpecies);
            if (cardArt) cardArt.Present(speciesMark);
            else cardIcon.sprite = DiveInstruments.Art(speciesMark);
            Set(cardName, ReelReadout.Species(selectedSpecies));
            SetAccented(selectedValue, UiNumber.Integer(selected));
            Set(availableValue, "из " + UiNumber.Integer(max));
            Set(laneCaption, feedLane ? "Кракену" : "На переработку");
            Set(stockValue, UiNumber.Integer(reservoirCount));
            int draftChange = editing ? selected - assigned : 0;
            SetAccented(freeValue, UiNumber.Integer(Mathf.Clamp(unassignedCount - draftChange, 0, reservoirCount)));
            Set(selectedColumn, "Итого по назначению");
            var points = detailPoints;
            ForecastSpecies(selectedSpecies, selected, points, out long food);

            decimal required = Math.Max(1, App.Context.FoodRequired * TeamProgress.FoodScale);
            var sampleQuote = sample == null ? default : view.ProcessPreview(sample, App.Context.Tuning);
            for (int i = 0; i < perOne.Length; i++)
            {
                bool saturation = i == 4;
                decimal unit = 0;
                if (sample != null)
                    unit = saturation ? view.FoodValue(sample, App.Context.Tuning) / required * 100m : MaterialStrip.Amount(sampleQuote, i) / 100m;
                decimal total = saturation ? food / required * 100m : points[i] / 100m;
                Set(perOne[i], saturation ? UiNumber.Percent(unit) : UiNumber.Grams(unit));
                SetAccented(perSelection[i], saturation ? UiNumber.Percent(total) : UiNumber.Grams(total));
                perSelection[i].fontWeight = total == 0 ? FontWeight.Regular : FontWeight.Bold;
                perSelection[i].color = total == 0 ? new Color32(160,182,183,255)
                    : saturation ? new Color32(226,201,156,255) : new Color32(166,238,222,255);
            }
        }

        void ForecastSpecies(string species, int count, long[] points, out long food)
        {
            Array.Clear(points, 0, points.Length);
            food = 0;
            if (App.Context.World == null) return;
            var process = PlannedPreview(species, CatchDestination.Process, count);
            foreach (var item in process)
            {
                var quote = App.Context.View.ProcessPreview(item, App.Context.Tuning);
                for (int i = 0; i < 4; i++) points[i] += MaterialStrip.Amount(quote, i);
            }
            var feed = PlannedPreview(species, CatchDestination.Feed, count);
            foreach (var item in feed)
            {
                food += App.Context.View.FoodValue(item, App.Context.Tuning);
            }
        }

        IEnumerable<CatchItem> PlannedPreview(string species, CatchDestination destination, int count) =>
            App.Context.World.AvailableSpeciesForSelection(species, destination)
                .Where(item => item.destination == destination || item.destination == CatchDestination.Hold)
                .OrderByDescending(item => item.destination == destination)
                .Take(lane == destination ? count : Assigned(species, destination));

        void ForecastAll(long[] points, out long food)
        {
            Array.Clear(points, 0, points.Length);
            food = 0;
            foreach (var item in App.Context.View.tank)
            {
                if (item == null || !FishRouteQuote.IsDraft(item)) continue;
                if (item.destination == CatchDestination.Feed) food += App.Context.View.FoodValue(item, App.Context.Tuning);
                else
                {
                    var quote = App.Context.View.ProcessPreview(item, App.Context.Tuning);
                    for (int i=0; i<4; i++) points[i] += MaterialStrip.Amount(quote,i);
                }
            }
        }

        public void Close()
        {
            FlushSelection();
            dragging = false;
        }

        void RefreshNavigation()
        {
            foreach (var depth in depths)
            {
                Set(depth.access, App.Context.View.CanVisitDepth(depth.depth) ? UiText.DepthAvailable : UiText.HullUnlock);
                string reason = TravelReason(depth.depth);
                depth.button.interactable = string.IsNullOrEmpty(reason);
                Set(depth.reason, reason);
                depth.access.color = depth.button.interactable ? UiTheme.Cyan : UiTheme.Amber;
            }
        }

        string TravelReason(int destination)
        {
            string reason = TerminalParts.BaseReason(App);
            if (!string.IsNullOrEmpty(reason)) return reason;
            var context = App.Context;
            if (destination == context.World.CurrentDepth) return UiText.AlreadyHere;
            if (!context.View.CanVisitDepth(destination)) return UiText.DepthLocked;
            if (context.World.HasFishDispatch) return UiText.RouteBusy;
            if (!context.AllInside) return UiText.NotAllInside;
            if (context.View.hoistPhase != HoistPhase.Loading) return UiText.FinishCargoCycle;
            if (context.View.cargo.Count > 0) return UiText.EmptyCargoBeforeTravel;
            return "";
        }

        public void ConfirmDepth(int depth)
        {
            string reason = TravelReason(depth);
            if (!string.IsNullOrEmpty(reason)) { App.Toast(reason, true); return; }
            App.Confirm(UiText.DiveConfirmTitle, (depth == 1 ? UiText.DepthOneTitle : UiText.DepthTwoTitle) + "\n\n" + UiText.DiveConfirmHint,
                () => TerminalParts.Execute(App, () => TravelReason(depth), depth == 1 ? WorldAction.DiveOne : WorldAction.DiveTwo));
        }
    }
}
