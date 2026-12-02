using System;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        public static void ApplyReservoirArt()
        {
            LoadAuthoringFont();
            var path = PrefabFolder + "/TerminalView.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                ArtDirectFishCard(root.GetComponent<TerminalView>());
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static Sprite ReservoirSprite(string name)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/UI/Overhaul/Art/Reservoir/" + name + ".png");
            if (!sprite) throw new InvalidOperationException("Missing reservoir illustration: " + name);
            return sprite;
        }

        static void CardType(TMP_Text t, float x, float y, float width, float height, float size,
            TextAlignmentOptions align, Color ink, FontWeight weight = FontWeight.Regular)
        {
            Place(t, x, y, width, height);
            FitLabel(t, width, height, size * .72f, size);
            t.fontStyle = FontStyles.Normal;
            t.fontWeight = weight;
            t.characterSpacing = 0;
            t.margin = Vector4.zero;
            t.alignment = align;
            t.color = ink;
        }

        static void CardRule(RectTransform page, string name, float y, float alpha, float thickness)
        {
            var existing = page.Find(name);
            var rule = existing ? existing.GetComponent<Image>() :
                Image(page, name, null, Color.white, Vector2.zero, Vector2.zero);
            Place(rule, 0, y, 1072, thickness);
            rule.sprite = null;
            rule.type = UnityEngine.UI.Image.Type.Simple;
            rule.color = new Color(.56f, .72f, .70f, alpha);
            rule.preserveAspect = false;
            rule.raycastTarget = false;
        }

        static void CardKey(Button button, ReservoirKeyInk.Key kind, float x, float y, float width, float height, Color accent)
        {
            Place(button, x, y, width, height);
            var target = button.GetComponent<InstrumentTarget>();
            var bezel = button.transform.Find("Key surface") ?? Full(button, "Key surface");
            bezel.SetAsFirstSibling();
            var frame = bezel.GetComponent<InstrumentFrame>() ?? bezel.gameObject.AddComponent<InstrumentFrame>();
            frame.raycastTarget = false;
            frame.corner = 7; frame.halo = 1.1f; frame.stroke = 1.15f; frame.fill = .13f;
            if (target.frame && target.frame != frame) target.frame.enabled = false;
            target.frame = null; // Key ink owns the visual state, the original Button owns input.
            target.art = null;
            target.label = null;
            button.GetComponent<UiButtonFeedback>().enabled = false;
            button.transition = Selectable.Transition.None;
            button.image.color = Color.clear;
            var caption = button.transform.Find("Caption").GetComponent<TMP_Text>();
            bool showCaption = kind == ReservoirKeyInk.Key.All || kind == ReservoirKeyInk.Key.Lane;
            caption.enabled = showCaption;
            var layer = button.transform.Find("Key ink") ?? Full(button, "Key ink");
            var ink = layer.GetComponent<ReservoirKeyInk>() ?? layer.gameObject.AddComponent<ReservoirKeyInk>();
            ink.raycastTarget = false;
            ink.target = target;
            ink.surface = frame;
            ink.button = button;
            ink.kind = kind;
            ink.accent = accent;
            ink.label = showCaption ? caption : null;
            if (kind == ReservoirKeyInk.Key.Lane)
            {
                ink.symbol = button.transform.Find("Destination").GetComponent<Image>();
                Place(ink.symbol, -width / 2 + 27, 0, 29, 29);
                bool feeding = button == button.GetComponentInParent<TerminalView>(true).sendFeed;
                ink.symbol.sprite = ReservoirSprite(feeding ? "MarkSatiety" : "MarkProcess");
                CardType(caption, 14, 0, width - 68, 42, 25, TextAlignmentOptions.MidlineLeft, accent);
            }
            else if (showCaption)
                CardType(caption, 0, 3, width, 39, 23, TextAlignmentOptions.Center, accent);
        }

        static TMP_Text CardLabel(RectTransform page, string name, string value, float x, float y, float width,
            float height, float size, Color ink, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var node = page.Find(name);
            var label = node ? node.GetComponent<TMP_Text>() : Text(page, name, value, size, ink, Vector2.zero, Vector2.zero);
            label.text = value;
            CardType(label, x, y, width, height, size, alignment, ink);
            return label;
        }

        static void ArtDirectFishCard(TerminalView v)
        {
            var page = v.cardPage;
            var left = TextAlignmentOptions.MidlineLeft;
            var right = TextAlignmentOptions.MidlineRight;
            var chalk = Hex("E9F0E7");
            var secondary = Hex("A4BCB8");
            var seaGlass = Hex("A3E0D2");
            var field = page.Find("Glass field") ?? Full(page, "Glass field");
            field.SetAsFirstSibling();
            var ground = field.GetComponent<ReservoirCardGround>() ?? field.gameObject.AddComponent<ReservoirCardGround>();
            ground.raycastTarget = false;
            ground.baseInk = Hex("18323C");
            ground.lightInk = Hex("376D70");
            page.Find("Specimen light").gameObject.SetActive(false);
            CardRule(page, "Resource rule", 277, .27f, 1.15f);

            string[] symbols = { "MarkBiomass", "MarkChitin", "MarkScrap", "MarkElectronics", "MarkSatiety" };
            for (int i = 0; i < v.cardMaterials.Length; i++)
            {
                var cell = v.cardMaterials[i];
                Place(cell, -321 + 239 * i, 325, 221, 78);
                cell.transform.Find("Column rule").gameObject.SetActive(false);
                Place(cell.icon, -91, 0, 44, 44);
                cell.icon.sprite = ReservoirSprite(symbols[i]);
                cell.icon.color = secondary;
                cell.caption.text = ReservoirCardArt.ResourceNames[i];
                CardType(cell.caption, 23, 17, 173, 34, 25, left, secondary);
                CardType(cell.value, 23, -15, 173, 40, 31, left, chalk, FontWeight.Bold);
            }

            v.cardArt = page.GetComponent<ReservoirCardArt>() ?? page.gameObject.AddComponent<ReservoirCardArt>();
            v.cardArt.portrait = v.cardIcon;
            string[] species = { "Lantern", "Needle", "Ray", "Bristle", "Rammer", "Remora", "Thief", "Abductor", "Stalker" };
            v.cardArt.plates = Array.ConvertAll(species, n => new ReservoirCardArt.Plate {
                species = (DiveInstruments.Mark)Enum.Parse(typeof(DiveInstruments.Mark), n),
                illustration = ReservoirSprite(n)
            });
            Place(v.cardIcon, -309, 164, 435, 205);
            v.cardIcon.preserveAspect = true;
            v.cardIcon.type = UnityEngine.UI.Image.Type.Filled;
            v.cardIcon.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
            v.cardIcon.fillOrigin = (int)UnityEngine.UI.Image.OriginHorizontal.Right;
            v.cardIcon.sprite = v.cardArt.plates[0].illustration;
            v.cardIcon.color = Color.white;
            var glow = v.cardIcon.GetComponent<Shadow>() ?? v.cardIcon.gameObject.AddComponent<Shadow>();
            glow.effectColor = new Color(.58f, .86f, .81f, .10f);
            glow.effectDistance = new Vector2(.9f, -.8f);
            CardType(v.cardName, -309, 27, 450, 56, 41, TextAlignmentOptions.Center, chalk, FontWeight.Bold);
            CardType(v.selectedValue, 171, 147, 151, 90, 81, right, chalk, FontWeight.Bold);
            CardType(v.availableValue, 319, 136, 129, 44, 27, left, secondary);
            v.laneCaption = CardLabel(page, "Active destination", "На переработку", 234, 93, 248, 38, 24, secondary);
            CardLabel(page, "Stock heading", "В запасе", 12, 161, 130, 35, 24, secondary);
            v.stockValue = CardLabel(page, "Stock quantity", "0", 12, 119, 157, 52, 40, chalk);
            CardLabel(page, "Free heading", "Свободно", 466, 161, 142, 35, 24, secondary);
            v.freeValue = CardLabel(page, "Free quantity", "0", 466, 119, 157, 52, 40, chalk);
            CardKey(v.backButton, ReservoirKeyInk.Key.Back, -507, 326, 77, 65, seaGlass);
            CardKey(v.sendFeed, ReservoirKeyInk.Key.Lane, 66, 229, 267, 54, Hex("DCC291"));
            CardKey(v.sendProcess, ReservoirKeyInk.Key.Lane, 374, 229, 320, 54, seaGlass);
            CardKey(v.decrement, ReservoirKeyInk.Key.Less, -28, 23, 52, 48, seaGlass);
            CardKey(v.increment, ReservoirKeyInk.Key.More, 440, 23, 52, 48, seaGlass);
            CardKey(v.selectAll, ReservoirKeyInk.Key.All, 508, 23, 64, 48, seaGlass);
            var slider = v.quantitySlider;
            Place(slider, 205, 23, 399, 48);
            var track = slider.transform.Find("Track").GetComponent<Image>();
            track.rectTransform.sizeDelta = new Vector2(0, 7);
            track.color = Hex("4B6464");
            var fillArea = (RectTransform)slider.fillRect.parent;
            fillArea.sizeDelta = new Vector2(-14, 7);
            var handleArea = (RectTransform)slider.handleRect.parent;
            handleArea.sizeDelta = new Vector2(-14, 0);
            slider.fillRect.GetComponent<Image>().color = Hex("528E89");
            slider.handleRect.sizeDelta = new Vector2(19, 30);
            var handle = slider.handleRect.GetComponent<Image>();
            handle.color = Color.clear;
            var gripLayer = slider.handleRect.Find("Grip") ?? Full(slider.handleRect, "Grip");
            var grip = gripLayer.GetComponent<ReservoirSliderGrip>() ?? gripLayer.gameObject.AddComponent<ReservoirSliderGrip>();
            grip.raycastTarget = false;
            grip.slider = slider;
            var trailNode = fillArea.Find("Lit fill");
            var trail = trailNode ? trailNode.GetComponent<Image>() :
                Image(fillArea, "Lit fill", Sprite("RoundedSurface"), seaGlass, Vector2.zero, Vector2.zero);
            trail.type = UnityEngine.UI.Image.Type.Sliced;
            trail.pixelsPerUnitMultiplier = 12;
            trail.preserveAspect = false;
            trail.rectTransform.pivot = new Vector2(0, .5f);
            trail.rectTransform.anchorMin = Vector2.zero;
            trail.rectTransform.anchorMax = new Vector2(0, 1);
            trail.rectTransform.offsetMin = trail.rectTransform.offsetMax = Vector2.zero;
            grip.litFill = trail;
            slider.transition = Selectable.Transition.None;

            var each = page.Find("Per one heading").GetComponent<TMP_Text>();
            each.text = "За 1 экз.";
            CardLabel(page, "Yield title", "Результат", -381, -44, 310, 35, 22, secondary, left);
            CardType(each, 44, -44, 240, 35, 22, right, secondary);
            CardType(v.selectedColumn, 375, -44, 309, 35, 22, right, secondary);
            CardRule(page, "Yield heading rule", -69, .31f, 1.3f);
            for (int i = 0; i < v.rowCaptions.Length; i++)
            {
                float y = -104 - 56 * i;
                var icon = v.rowIcons[i];
                Place(icon, -513, y, 37, 37);
                icon.sprite = ReservoirSprite(symbols[i]);
                icon.color = i == 4 ? Hex("CCB998") : secondary;
                v.rowCaptions[i].text = ReservoirCardArt.ResourceNames[i];
                CardType(v.rowCaptions[i], -257, y, 430, 45, 28, left, chalk);
                CardType(v.perOne[i], 44, y, 240, 45, 27, right, secondary);
                CardType(v.perSelection[i], 375, y, 309, 47, 33, right, seaGlass, FontWeight.Bold);
                if (i > 0) CardRule(page, "Rule " + i, y + 28, i == 4 ? .23f : .085f, 1);
            }
        }
    }
}
