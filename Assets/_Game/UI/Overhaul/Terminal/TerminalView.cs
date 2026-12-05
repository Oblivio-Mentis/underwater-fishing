using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed partial class TerminalView : UiView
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
        public TMP_Text stockValue, freeValue;
        public UiReticleSlider quantitySlider;
        public Button decrement, increment, selectAll;
        public TMP_Text[] rowCaptions, perOne, perSelection;
        public Image[] rowIcons;
        public UiNavigationDepthView[] depths;
        public Button diveButton;
        int selectedDepth;
        public UiSoundFeedback sound;
        readonly List<UiFishTileView> tiles = new();
        string selectedSpecies;
        readonly Dictionary<string, (int physical, int available, int assigned)> stockBySpecies = new();
        readonly List<string> speciesOrder = new();
        readonly long[] catalogPoints = new long[4], detailPoints = new long[4];
        internal const string DemoSpecies = "Needlefish";
        internal bool DemoCatalog => demoCatalog;
        internal int DemoQuantity => selectedSpecies == "Lanternfish" ? App.Tutorial.LanternQuantity : App.Tutorial.ExampleQuantity;
        internal Transform DemoTile => catalogTiles.TryGetValue(DemoSpecies, out var tile) ? tile.button.transform : null;
        bool demoCatalog, guidedExample;
        readonly Dictionary<string,(MaterialCost materials,int offering)> demoYields = new();
        int ExampleStock => selectedSpecies == "Lanternfish" ? 15 : 25;
        bool DemoStep(string id) => App.Tutorial.StationInput(id, ShipConsoleKind.Reservoir);
        internal void ResetExample()
        {
            if (demoCatalog) SyncDemoMode(false);
            selectedSpecies=null;
            editing=dragging=false;
        }

        void SyncDemoMode(bool demo)
        {
            bool guided = demo && App.Tutorial.Touring(ShipConsoleKind.Reservoir);
            if (demoCatalog == demo)
            {
                if (guided && selectedSpecies == null && App.Tutorial.Done("tour.R02") && !App.Tutorial.Done("tour.R11"))
                    ShowCard(DemoSpecies);
                if (guidedExample && !guided) { selectedSpecies = null; App.Tutorial.ExamplePage=null; }
                guidedExample = guided;
                return;
            }
            if (demoCatalog)
            {
                foreach (var tile in catalogTiles.Values) Active(tile,false);
                catalogTiles.Clear();
                speciesOrder.Clear();
                stockBySpecies.Clear();
            }
            demoCatalog = demo;
            guidedExample = guided;
            editing = dragging = false;
            selectedSpecies = demo ? (guided ? (App.Tutorial.Done("tour.R02") && !App.Tutorial.Done("tour.R11") ? DemoSpecies : null)
                : App.Tutorial.ExamplePage) : null;
            catalogColumnsChosen = false;
            if (demo && demoYields.Count == 0)
            {
                // Both examples read shallow specimens without constructing a CatchItem.
                var fish = FindObjectsByType<FishActor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                foreach (var id in new[]{ DemoSpecies, "Lanternfish" })
                {
                    var example = fish.FirstOrDefault(f => f.gameObject.scene == App.Context.Player.gameObject.scene && f.depthTier == 1 && f.SpeciesId == id);
                    demoYields.Add(id, example ? (new MaterialCost(example.biomass,example.chitin), example.offering) :
                        id == DemoSpecies ? (new MaterialCost(2),1) : (new MaterialCost(3),3));
                }
            }
        }

        bool dragging, editing;
        int desired, editStartCount, editStartRevision;

        public override void Bind(UiRoot app)
        {
            base.Bind(app);
            foreach (var card in depths)
                card.button.onClick.AddListener(() => SelectDepth(card.depth));
            diveButton.onClick.AddListener(Dive);
            backButton.onClick.RemoveListener(BackToCatalog);
            backButton.onClick.AddListener(BackToCatalog);
            quantitySlider.onValueChanged.RemoveListener(ChangeQuantity);
            quantitySlider.onValueChanged.AddListener(ChangeQuantity);
            decrement.onClick.AddListener(() => FineAdjustment(-1));
            increment.onClick.AddListener(() => FineAdjustment(1));
            selectAll.onClick.AddListener(() => { if (!guidedExample) quantitySlider.value = quantitySlider.maxValue; });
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
            SyncDemoMode(!navigation && App.Tutorial && App.Tutorial.ExamplesOnBoard);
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

        void RefreshMaterials()
        {
            var view = App.Context.View;
            var treasury = view.Treasury;
            var points = catalogPoints;
            ForecastAll(points, out long food);
            decimal required = Math.Max(1, App.Context.FoodRequired);
            for (int i = 0; i < catalogMaterials.Length; i++)
            {
                bool saturation = i == 4;
                decimal current = saturation ? view.offeringPoints / required * 100m : MaterialStrip.Amount(treasury, i);
                decimal forecast = saturation ? food / required * 100m : points[i] == 0 ? 0 : (points[i] + MaterialStrip.Amount(view.processingRemainder, i)) / 100m;
                catalogMaterials[i].caption.text = ReservoirCardArt.ResourceNames[i];
                catalogMaterials[i].SetBalance(current,saturation);
                SetAccented(catalogMaterials[i].forecast, saturation ? UiNumber.SignedPercent(forecast) : UiNumber.SignedGrams(forecast));
            }
            for (int i = 0; i < cardMaterials.Length; i++)
            {
                cardMaterials[i].caption.text = ReservoirCardArt.ResourceNames[i];
                cardMaterials[i].SetBalance(MaterialStrip.Amount(treasury, i));
            }
        }

        public void OpenCard(string species)
        {
            if (string.IsNullOrEmpty(species)) return;
            if (guidedExample)
            {
                if (species != DemoSpecies || !DemoStep("tour.R02")) return;
                App.Tutorial.StationAction("tour.R02");
                return;
            }
            if (demoCatalog)
            {
                if (!demoYields.ContainsKey(species)) return;
                App.Tutorial.ExamplePage=species;
            }
            ShowCard(species);
        }

        void ShowCard(string species)
        {
            if (catalogTiles.TryGetValue(species, out var tile) && tile.gameObject.activeInHierarchy)
            {
                scrollPixels = gridContent.anchoredPosition.y;
                selectedOffset = ViewportHeightOf(tile);
                cardArt.BeginTransfer(tile.icon);
            }
            selectedSpecies = species;
            dragging = editing = false;
            Active(catalogPage, false);
            Active(cardPage, true);
            EnterPage(detailInk);
            RefreshCard();
            sound?.PlayOpen();
        }

        void BackToCatalog()
        {
            if (guidedExample)
            {
                if (!DemoStep("tour.R11")) return;
                App.Tutorial.StationAction("tour.R11");
                return;
            }
            if (demoCatalog) App.Tutorial.ExamplePage=null;
            FlushSelection();
            var previousSpecies = selectedSpecies;
            selectedSpecies = null;
            dragging = false;
            Active(cardPage, false);
            Active(catalogPage, true);
            EnterPage(catalogInk);
            RefreshCatalog();
            RestoreCatalogPosition(previousSpecies);
            sound?.PlayClose();
        }

        void BeginDrag() => dragging = !guidedExample || DemoStep("tour.R10");
        void EndDrag() { dragging = false; FlushSelection(); }

        void FineAdjustment(int step) => quantitySlider.value = Mathf.Clamp(
            Mathf.RoundToInt(quantitySlider.value) + step, 0, quantitySlider.maxValue);

        void ChangeQuantity(float value)
        {
            if (demoCatalog)
            {
                int count = Mathf.Clamp(Mathf.RoundToInt(value), 0, ExampleStock);
                if ((!guidedExample || DemoStep("tour.R10")) && count != DemoQuantity)
                {
                    if (selectedSpecies == DemoSpecies) App.Tutorial.ExampleQuantity = count;
                    else App.Tutorial.LanternQuantity = count;
                    if (guidedExample) App.Tutorial.StationAction("tour.R10");
                }
                quantitySlider.SetValueWithoutNotify(DemoQuantity);
                RefreshCard(false);
                return;
            }
            if (App.CommandPending || !App.Context.World.TutorialProfileReceived || string.IsNullOrEmpty(selectedSpecies)) return;
            if (!App.TryPlanContact(out planContact)) return;
            settleAt = Time.unscaledTime + .22f;
            if (!editing)
            {
                editStartRevision = App.Context.World.LocalDraftRevision;
                editStartCount = App.Context.View.tank.Count(item => item.species == selectedSpecies && App.Context.World.InLocalDraft(item));
            }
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
            if (demoCatalog || !editing || string.IsNullOrEmpty(selectedSpecies)) return;
            editing = false;
            if (desired != editStartCount)
                App.SetFishQuantity(selectedSpecies, editStartCount, desired, planContact, editStartRevision);
        }

        void RefreshCard(bool synchronizeSlider = true)
        {
            var view = App.Context.View;
            var stock = demoCatalog ? null : App.Context.World.AvailableSpecies(selectedSpecies);
            int max = demoCatalog ? ExampleStock : stock.Count;
            int assigned = demoCatalog ? DemoQuantity : stock.Count(item => App.Context.World.InLocalDraft(item));
            int selected = Mathf.Clamp(editing ? desired : assigned, 0, max);
            quantitySlider.interactable = guidedExample ? DemoStep("tour.R10") : max > 0 && !App.CommandPending && (demoCatalog || App.Context.World.TutorialProfileReceived);
            backButton.interactable = !guidedExample || DemoStep("tour.R11");
            decrement.interactable = selected > 0 && quantitySlider.interactable;
            increment.interactable = selected < max && quantitySlider.interactable;
            selectAll.interactable = !guidedExample && increment.interactable;
            if (synchronizeSlider && !dragging)
            {
                // Shrinking the Slider range can invoke onValueChanged and create a draft
                // assignment during a server refresh. Clamp silently before updating its bounds.
                if (quantitySlider.value > max) quantitySlider.SetValueWithoutNotify(max);
                quantitySlider.maxValue = max;
                quantitySlider.SetValueWithoutNotify(selected);
            }
            CatchItem sample = !demoCatalog && max > 0 ? stock[0] : null;
            var speciesMark = DiveInstruments.CatchMark(selectedSpecies);
            if (cardArt) cardArt.Present(speciesMark);
            else cardIcon.sprite = DiveInstruments.Art(speciesMark);
            Set(cardName, ReelReadout.Species(selectedSpecies));
            SetAccented(selectedValue, UiNumber.Integer(selected));
            int waiting = demoCatalog ? 0 : stock.Count(item => item.dispatchCommitted && item.destination == CatchDestination.Process);
            Set(availableValue, "из " + UiNumber.Integer(max));
            int physical = demoCatalog ? ExampleStock : view.tank.Count(item => !item.IsSalvage && item.species == selectedSpecies && !App.Context.World.IsInFishPipe(item.id));
            Set(stockValue, UiNumber.Integer(physical));
            SetAccented(freeValue, UiNumber.Integer(Mathf.Max(0, max - waiting - selected)));
            Set(selectedColumn, "За выбранную партию");
            var points = detailPoints;
            long food;
            var sampleQuote = demoCatalog ? view.ProcessPreview(demoYields[selectedSpecies].materials) :
                sample == null ? default : view.ProcessPreview(sample, App.Context.Tuning);
            int sampleFood = demoCatalog ? view.FoodValue(demoYields[selectedSpecies].offering) : sample == null ? 0 : view.FoodValue(sample, App.Context.Tuning);
            if (demoCatalog)
            {
                for (int i = 0; i < points.Length; i++) points[i] = (long)MaterialStrip.Amount(sampleQuote, i) * selected;
                food = (long)sampleFood * selected;
            }
            else Forecast(stock.Take(selected), points, out food);

            decimal required = Math.Max(1, App.Context.FoodRequired);
            for (int i = 0; i < perOne.Length; i++)
            {
                bool saturation = i == 4;
                decimal unit = saturation ? sampleFood / required * 100m : MaterialStrip.Amount(sampleQuote, i) / 100m;
                decimal total = saturation ? food / required * 100m : points[i] / 100m;
                Set(perOne[i], saturation ? UiNumber.Percent(unit) : UiNumber.Grams(unit));
                SetAccented(perSelection[i], saturation ? UiNumber.Percent(total) : UiNumber.Grams(total));
                perSelection[i].fontWeight = total == 0 ? FontWeight.Regular : FontWeight.Bold;
                perSelection[i].color = total == 0 ? new Color32(160,182,183,255)
                    : saturation ? new Color32(226,201,156,255) : new Color32(166,238,222,255);
            }
        }

        void ForecastAll(long[] points, out long food)
        {
            if (!demoCatalog)
            {
                Forecast(App.Context.View.tank.Where(App.Context.World.InLocalDraft), points, out food);
                return;
            }
            Array.Clear(points,0,points.Length);
            food=0;
            foreach (var example in demoYields)
            {
                int count = example.Key == DemoSpecies ? App.Tutorial.ExampleQuantity : App.Tutorial.LanternQuantity;
                var quote = App.Context.View.ProcessPreview(example.Value.materials);
                for (int i=0; i<points.Length; i++) points[i] += (long)count * MaterialStrip.Amount(quote,i);
                food += (long)count * App.Context.View.FoodValue(example.Value.offering);
            }
        }

        // These are alternative outcomes of sending the same batch down either pipe.
        void Forecast(IEnumerable<CatchItem> fish, long[] points, out long food)
        {
            Array.Clear(points, 0, points.Length);
            food = 0;
            foreach (var item in fish)
            {
                var quote = App.Context.View.ProcessPreview(item, App.Context.Tuning);
                for (int i = 0; i < 4; i++) points[i] += MaterialStrip.Amount(quote, i);
                food += App.Context.View.FoodValue(item, App.Context.Tuning);
            }
        }

        public void Close()
        {
            FlushSelection();
            dragging = false;
            if (demoCatalog) SyncDemoMode(false);
            if (!App || !App.Tutorial || !App.Tutorial.ExamplesOnBoard) selectedDepth = 0;
        }

        void RefreshNavigation()
        {
            var view = App.Context.View;
            if (!view.CanVisitDepth(selectedDepth)) selectedDepth = App.Context.World.CurrentDepth;
            foreach (var card in depths)
            {
                bool open = card.depth > 0 && view.CanVisitDepth(card.depth);
                card.Present(open, open && card.depth == selectedDepth);
            }
            diveButton.interactable = !NavigationLocked && string.IsNullOrEmpty(TravelReason(selectedDepth));
        }

        bool NavigationLocked => App.Tutorial && App.Tutorial.Touring(ShipConsoleKind.Depths) || App.Context.View?.shipOnboardingReleased == false;
        void SelectDepth(int destination)
        {
            if (NavigationLocked || destination <= 0 || !App.Context.View.CanVisitDepth(destination)) return;
            selectedDepth = destination;
            RefreshNavigation();
        }

        string TravelReason(int destination)
        {
            string reason = TerminalParts.BaseReason(App);
            if (!string.IsNullOrEmpty(reason)) return reason;
            var context = App.Context;
            if (context.DefendingReservoir) return UiText.CommandReason("defense");
            if (destination == context.World.CurrentDepth) return UiText.AlreadyHere;
            if (!context.View.CanVisitDepth(destination)) return UiText.DepthLocked;
            if (context.World.HasFishDispatch) return UiText.RouteBusy;
            if (!context.AllInside) return UiText.NotAllInside;
            if (context.View.hoistPhase != HoistPhase.Loading) return UiText.FinishCargoCycle;
            if (context.View.cargo.Count > 0) return UiText.EmptyCargoBeforeTravel;
            return "";
        }

        void Dive()
        {
            if (NavigationLocked) return;
            int target = selectedDepth;
            if (target != 1 && target != 2) return;
            TerminalParts.Execute(App, () => TravelReason(target), target == 1 ? WorldAction.DiveOne : WorldAction.DiveTwo);
        }
    }
}
