using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        static GameObject BuildTerminal()
        {
            var root = Full(null, "TerminalView");
            var view = root.gameObject.AddComponent<TerminalView>();
            root.gameObject.AddComponent<CanvasGroup>();
            view.sound = root.gameObject.AddComponent<UiSoundFeedback>();
            var surface = Panel(root, "Surface", Steel, Vector2.zero, Board, true);
            StyleMonitor(surface);
            view.catalogPage = Full(surface.transform, "Catalog");
            view.cardPage = Full(surface.transform, "Fish Card");
            view.navigationPage = Full(surface.transform, "Navigation");
            BuildCatalog(view, view.catalogPage);
            BuildFishCard(view, view.cardPage);
            BuildNavigation(view, view.navigationPage);
            view.cardPage.gameObject.SetActive(false);
            view.navigationPage.gameObject.SetActive(false);
            PolishTerminal(view);
            RedesignTerminal(view);
            ConsoleLayout(view);
            return Save(root.gameObject, "TerminalView");
        }

        static void BuildCatalog(TerminalView view, Transform page)
        {
            view.catalogMaterials = new UiMaterialView[5];
            var marks = new[] { DiveInstruments.Mark.Biomass, DiveInstruments.Mark.Chitin, DiveInstruments.Mark.Scrap, DiveInstruments.Mark.Electronics, DiveInstruments.Mark.Jaw };
            for (int i = 0; i < 5; i++) view.catalogMaterials[i] = Material(page, "Material " + i, marks[i], new Vector2(-450 + i * 225, 320), new Vector2(210, 105), true);
            var scroll = UiKit.Scroll(page, "Catalog scroll", out var content);
            Anchor((RectTransform)scroll.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, -85), new Vector2(1090, 535));
            var vertical = content.GetComponent<VerticalLayoutGroup>();
            if (vertical != null) Object.DestroyImmediate(vertical);
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(245, 235);
            grid.spacing = new Vector2(18, 18);
            grid.padding = new RectOffset(18, 18, 18, 18);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            view.gridContent = content;
            view.catalogScroll = scroll;
            view.tilePrefab = (ExistingPrefab("FishTile") ?? BuildFishTile()).GetComponent<UiFishTileView>();
            view.emptyState = Text(page, "Empty", UiText.EmptyReservoir, 30, Muted, new Vector2(0, -80), new Vector2(500, 70), TextAlignmentOptions.Center);
            view.emptyState.gameObject.SetActive(false);
        }

        static GameObject BuildFishTile()
        {
            var root = Node(null, "Fish Tile", Vector2.zero, new Vector2(245, 235));
            var view = root.gameObject.AddComponent<UiFishTileView>();
            view.background = Panel(root, "Background", new Color(PanelTint.r, PanelTint.g, PanelTint.b, .84f), Vector2.zero, new Vector2(245, 235), true);
            view.background.type = UnityEngine.UI.Image.Type.Sliced;
            view.button = root.gameObject.AddComponent<Button>();
            view.button.targetGraphic = view.background;
            var colors = view.button.colors;
            colors.highlightedColor = new Color(1.08f, 1.2f, 1.17f, 1);
            colors.selectedColor = Color.white;
            view.button.colors = colors;
            view.selectionFill = Panel(view.background.transform, "Selection", new Color(Cyan.r, Cyan.g, Cyan.b, .32f), Vector2.zero, new Vector2(239, 229));
            view.selectionFill.type = UnityEngine.UI.Image.Type.Filled;
            view.selectionFill.fillMethod = UnityEngine.UI.Image.FillMethod.Vertical;
            view.selectionFill.fillOrigin = 0;
            view.selectionFill.fillAmount = 0;
            view.icon = Image(view.background.transform, "Species", Existing(DiveInstruments.Mark.Lantern), TextColor, new Vector2(0, 32), new Vector2(150, 125));
            view.caption = Text(view.background.transform, "Name", "", 20, TextColor, new Vector2(0, -65), new Vector2(220, 36), TextAlignmentOptions.Center);
            view.count = Text(view.background.transform, "Count", "0", 24, TextColor, new Vector2(0, -98), new Vector2(220, 34), TextAlignmentOptions.Center);
            var outline = Image(view.background.transform, "Outline", Sprite("RoundedFrame"), new Color(Edge.r, Edge.g, Edge.b, .8f), Vector2.zero, new Vector2(245, 235));
            outline.type = UnityEngine.UI.Image.Type.Sliced;
            root.gameObject.AddComponent<UiSoundFeedback>();
            PolishFishTile(view);
            RedesignTile(view);
            Refine(view);
            return Save(root.gameObject, "FishTile");
        }

        static void PolishFishTile(UiFishTileView view)
        {
            view.background.color = Hex("1B3339");
            view.caption.fontSize = 23;
            view.caption.fontWeight = FontWeight.SemiBold;
            view.count.fontSize = 31;
            FitLabel(view.count, 220, 44, 21, 31);
        }

        static void PolishTerminal(TerminalView view)
        {
            foreach (var material in view.catalogMaterials) PolishMaterial(material);
            foreach (var material in view.cardMaterials) PolishMaterial(material);
            view.cardName.fontSize = 32;
            view.cardName.fontWeight = FontWeight.SemiBold;
            view.selectedValue.fontSize = 56;
            FitLabel(view.selectedValue, 420, 77, 36, 56);
            var quantity = (RectTransform)view.quantitySlider.transform;
            quantity.anchoredPosition = new Vector2(197, 58);
            quantity.sizeDelta = new Vector2(615, 74);
            view.selectedValue.rectTransform.anchoredPosition = new Vector2(197, 172);
            view.availableValue.rectTransform.anchoredPosition = new Vector2(197, 120);
            view.availableValue.fontSize = 26;
            FitLabel(view.availableValue, 360, 42, 18, 26);
            view.selectedColumn.fontSize = 21;
            view.selectedColumn.rectTransform.anchoredPosition = new Vector2(397, -55);
            view.cardPage.Find("Per one heading").GetComponent<TMP_Text>().fontSize = 21;
            ScreenRule(view.cardPage, "Yield heading rule", -83);
            foreach (var label in view.rowCaptions)
            {
                label.fontSize = 24;
                label.rectTransform.anchoredPosition += new Vector2(46, 0);
            }
            foreach (var value in view.perOne) FitLabel(value, 200, 39, 15, 24);
            foreach (var value in view.perSelection)
            {
                FitLabel(value, 262, 40, 16, 25);
                value.rectTransform.anchoredPosition = new Vector2(381, value.rectTransform.anchoredPosition.y);
            }


        }

        static void BuildFishCard(TerminalView view, Transform page)
        {
            view.backButton = Button(page, "Back", "←", new Vector2(-520, 325), new Vector2(76, 66));
            view.cardMaterials = new UiMaterialView[4];
            for (int i = 0; i < 4; i++) view.cardMaterials[i] = Material(page, "Material " + i, MaterialStrip.Icon(i), new Vector2(-340 + i * 245, 325), new Vector2(220, 90), false);
            view.cardIcon = Image(page, "Species", Existing(DiveInstruments.Mark.Lantern), TextColor, new Vector2(-385, 130), new Vector2(280, 230));
            view.cardName = Text(page, "Name", "", 27, TextColor, new Vector2(-385, -30), new Vector2(320, 45), TextAlignmentOptions.Center);
            view.selectedValue = Text(page, "Selected", "0", 48, TextColor, new Vector2(240, 172), new Vector2(420, 65), TextAlignmentOptions.Center);
            view.availableValue = Text(page, "Available", "из 0", 21, Muted, new Vector2(240, 120), new Vector2(360, 36), TextAlignmentOptions.Center);
            view.quantitySlider = (UiReticleSlider)Slider(page, "Quantity", new Vector2(240, 60), new Vector2(650, 74), true);
            view.quantitySlider.wholeNumbers = true;
            var labels = new List<TMP_Text>(); var one = new List<TMP_Text>(); var total = new List<TMP_Text>(); var icons = new List<Image>();
            Text(page, "Per one heading", UiText.SelectedPerOne, 18, Muted, new Vector2(40, -55), new Vector2(180, 30), TextAlignmentOptions.MidlineRight);
            view.selectedColumn = Text(page, "Selected heading", "За 0 ед.", 18, Cyan, new Vector2(430, -55), new Vector2(230, 30), TextAlignmentOptions.MidlineRight);
            string[] names = { UiText.BiomassLabel, UiText.ChitinLabel, UiText.ScrapLabel, UiText.ElectronicsLabel, UiText.KrakenSaturationLabel };
            for (int i = 0; i < 5; i++)
            {
                float y = -115 - i * 51;
                if (i > 0) Panel(page, "Rule " + i, new Color(Edge.r, Edge.g, Edge.b, .3f), new Vector2(0, y + 26), new Vector2(1060, 1));
                icons.Add(Image(page, "Row icon " + i, Existing(i < 4 ? MaterialStrip.Icon(i) : DiveInstruments.Mark.Jaw), Cyan, new Vector2(-480, y), new Vector2(30, 30)));
                labels.Add(Text(page, "Row caption " + i, names[i], 21, TextColor, new Vector2(-320, y), new Vector2(320, 36)));
                one.Add(Text(page, "Per one " + i, "0", 21, TextColor, new Vector2(40, y), new Vector2(180, 36), TextAlignmentOptions.MidlineRight));
                total.Add(Text(page, "Per selection " + i, "0", 22, Cyan, new Vector2(430, y), new Vector2(230, 36), TextAlignmentOptions.MidlineRight));
            }
            view.rowCaptions = labels.ToArray(); view.perOne = one.ToArray(); view.perSelection = total.ToArray(); view.rowIcons = icons.ToArray();
        }

    }
}
