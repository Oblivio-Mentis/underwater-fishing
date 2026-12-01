using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        static void Place(Component item, float x, float y, float width, float height)
        {
            var rect = (RectTransform)item.transform;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        static InstrumentFrame Frame(Component parent, Color ink, bool ellipse, float fill)
        {
            var rect = Full(parent, "Phosphor rim");
            rect.SetAsFirstSibling();
            var frame = rect.gameObject.AddComponent<InstrumentFrame>();
            frame.raycastTarget = false;
            frame.ellipse = ellipse;
            frame.color = ink;
            frame.fill = fill;
            return frame;
        }

        static Button Key(Component parent, string name, string caption, float x, float y, float width, float height, Color ink)
        {
            var button = Button(parent, name, caption, new Vector2(x, y), new Vector2(width, height));
            button.targetGraphic.color = Hex("244247");
            button.gameObject.AddComponent<InstrumentTarget>().frame = Frame(button, ink, false, .18f);
            var label = button.GetComponentInChildren<TMP_Text>();
            FitLabel(label, width - 10, height - 8, 17, 26);
            label.fontWeight = FontWeight.Medium;
            return button;
        }

        static void RedesignTerminal(TerminalView v)
        {
            var page = v.cardPage;
            Place(v.cardIcon, -348, 166, 335, 170);
            Place(v.cardName, -348, 58, 345, 43);
            v.cardIcon.color = Color.white;
            Place(v.selectedValue, 190, 207, 440, 73);
            Place(v.availableValue, 190, 152, 440, 46);
            Place(v.quantitySlider, 162, 85, 460, 64);
            v.decrement = Key(page, "Decrease quantity", "−", -123, 85, 68, 64, Cyan);
            v.increment = Key(page, "Increase quantity", "+", 447, 85, 68, 64, Cyan);
            v.selectAll = Key(page, "Select stock", "Все", 528, 85, 78, 64, Cyan);
            page.Find("Yield heading rule").localPosition = new Vector3(0, -27);
            Place(page.Find("Per one heading"), 120, -3, 220, 38);
            Place(v.selectedColumn, 401, -3, 238, 38);
            for (int i = 0; i < v.rowCaptions.Length; i++)
            {
                float y = -53 - i * 44;
                Place(v.rowIcons[i], -482, y, 34, 34);
                Place(v.rowCaptions[i], -259, y, 354, 39);
                Place(v.perOne[i], 120, y, 220, 39);
                Place(v.perSelection[i], 401, y, 238, 39);
                if (i > 0) Place(page.Find("Rule " + i), 0, y + 22, 1050, 1);
            }
            v.sendFeed = Key(page, "Feed selected species", "Кракену", -263, -328, 492, 66, Hex("EDC8A0"));
            v.sendProcess = Key(page, "Process selected species", "На переработку", 263, -328, 492, 66, Cyan);
            Image(v.sendFeed, "Destination", GeneratedSprite("Jaw"), Hex("EDC8A0"), new Vector2(-190, 0), Vector2.one * 43);
            Image(v.sendProcess, "Destination", GeneratedSprite("Recycle"), Cyan, new Vector2(-190, 0), Vector2.one * 43);
            v.dispatchHint = Text(page, "Dispatch status", "", 23, TextColor, new Vector2(0, -269), new Vector2(1050, 39), TextAlignmentOptions.Center);
            var grid = v.gridContent.GetComponent<GridLayoutGroup>();
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.cellSize = new Vector2(249, 242);
            grid.spacing = Vector2.one * 14;
            grid.padding = new RectOffset(8, 8, 9, 9);
            Place(v.catalogScroll, 0, -63, 1092, 608);
            foreach (var header in v.catalogMaterials) HeaderCell(header);
            foreach (var header in v.cardMaterials) HeaderCell(header);
            foreach (var depth in v.depths)
                Frame(depth, Hex("579C9E"), false, .10f);
        }

        static void HeaderCell(UiMaterialView header)
        {
            var width = ((RectTransform)header.transform).sizeDelta.x;
            var separator = Image(header, "Column rule", null, new Color(.37f,.64f,.65f,.4f),
                new Vector2(width / 2 + 3, 0), new Vector2(1.5f, 60));
            separator.preserveAspect = false;
            header.icon.color = Cyan;
            header.caption.color = Hex("C9DEDA");
            header.value.color = Color.white;
        }

        static void RedesignTile(UiFishTileView tile)
        {
            tile.background.color = Hex("193B40");
            StretchTile(tile);
            tile.transform.Find("Background/Outline").gameObject.SetActive(false);
            var frame = Frame(tile.background, Hex("68ADAD"), false, .08f);
            frame.transform.SetAsLastSibling();
            tile.button.gameObject.AddComponent<InstrumentTarget>().frame = frame;
            Place(tile.icon, 0, 31, 222, 146);
            tile.icon.color = Color.white;
            Place(tile.caption, 0, -56, 233, 37);
            Place(tile.count, 0, -93, 229, 41);
            Image(tile.background, "Stock rule", null, new Color(.48f,.78f,.76f,.45f), new Vector2(0,-75), new Vector2(210,1.4f));
        }

        static void StretchTile(UiFishTileView tile)
        {
            foreach (var image in new[] {tile.background,tile.selectionFill})
            {
                var rect = image.rectTransform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.one * 2; rect.offsetMax = -Vector2.one * 2;
            }
        }

        static void RedesignSkills(SkillTreeView v)
        {
            foreach (var header in v.treasury) HeaderCell(header);
            var hub = v.hubPage;
            v.hubBack = Key(hub, "Return to parent", "← Назад", -474, 330, 158, 58, Cyan);
            v.hubBack.gameObject.SetActive(false);
            v.personalAccent = Hex("FF868C"); v.teamAccent = Hex("70D3F9"); v.technologyAccent = Hex("DA99F1");
            v.harpoonComponents = System.Array.ConvertAll(new[] { "Reel","Cable","Spring","Barb","Winch","Clutch" }, GeneratedSprite);
            var points = new[] { new Vector2(-160,177), new Vector2(160,177), new Vector2(391,95),
                new Vector2(358,-211), new Vector2(83,-287), new Vector2(-183,-250), new Vector2(-410,-132),
                new Vector2(-389,65), new Vector2(430,-65) };
            var mouth = (RectTransform)hub.Find("Central mouth");
            for (int i=0; i<v.categories.Length; i++)
            {
                var node = v.categories[i];
                var anchor = (RectTransform)node.transform;
                anchor.anchoredPosition = points[i];
                Vector2 radial = points[i] - mouth.anchoredPosition;
                var dir = radial.normalized;
                var arm = node.tentacle.rectTransform;
                arm.anchoredPosition = dir * (73-radial.magnitude);
                arm.sizeDelta = new Vector2(Mathf.Min(135,radial.magnitude*.41f),radial.magnitude-39);
                arm.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-dir.x, dir.y)*Mathf.Rad2Deg);
                Place(node.button, 0, 0, 191, 131);
                node.rim = Frame(node.button, Color.white, true, .13f);
                node.rim.halo = 5;
                node.button.gameObject.AddComponent<InstrumentTarget>().frame = node.rim;
                node.button.transform.SetSiblingIndex(node.tentacle.transform.GetSiblingIndex()+1);
                Place(node.icon, 0, 14, 58, 57);
                Place(node.caption, 0, -29, 177, 42);
                FitLabel(node.caption,177,42,19,25);
                node.caption.fontWeight = FontWeight.Medium;
            }
            var p = v.branchPage;
            Place(v.backButton,-469,320,172,60);
            var backCaption = v.backButton.GetComponentInChildren<TMP_Text>();
            backCaption.text = "← Все ветки";
            FitLabel(backCaption, 164, 52, 18, 24);
            Place(v.branchTitle,-326,225,415,50);
            v.previousColumn = Key(p,"Pan left","←", 125,226,68,51,Cyan);
            v.nextColumn = Key(p,"Pan right","→", 205,226,68,51,Cyan);
            v.zoomOut = Key(p,"Zoom out","−", 296,226,63,51,Cyan);
            v.zoomIn = Key(p,"Zoom in","+", 370,226,63,51,Cyan);
            v.centerGraph = Key(p,"Overview","Обзор",475,226,125,51,Cyan);
            Place(v.graphViewport,0,-68,1102,510);
            v.columnSpacing = 280; v.rowSpacing = 162;
            v.componentHeight = 25; v.rootHeight = 148; v.firstPerkHeight = -122;
            v.openingZoom = 1.22f; v.openingPan = new Vector2(0,-5);
            v.capstonePosition = new Vector2(0,-1680);
            v.response.alignment = TextAlignmentOptions.MidlineRight;
            Place(v.response,327,-357,447,39);
            Text(p,"Graph controls","ЛКМ — подробнее   ·   ПКМ — изучить",22,Muted,new Vector2(-225,-357),new Vector2(625,40));
        }

        static void RedesignNode(UiSkillNodeView v)
        {
            ((RectTransform)v.transform).sizeDelta = new Vector2(262,149);
            v.structuralSize = new Vector2(128,115);
            v.frame = Frame(v.transform, Color.white, false, .2f);
            v.frame.transform.SetSiblingIndex(v.outline.transform.GetSiblingIndex()+1);
            v.outline.enabled = false;
            v.button.gameObject.AddComponent<InstrumentTarget>().frame = v.frame;
            Place(v.icon,-105,47,37,37);
            Place(v.caption,16,46,207,42);
            FitLabel(v.caption,207,42,17,25);
            Place(v.effect,0,9,242,43);
            FitLabel(v.effect,242,43,16,20);
            v.effect.textWrappingMode = TextWrappingModes.Normal;
            v.effect.alignment = TextAlignmentOptions.Center;
            Place(v.structuralIcon,0,16,54,49);
            FitLabel(v.structuralCaption,117,43,13,19);
            Place(v.structuralCaption,0,-25,117,43);
            for (int i=0; i<v.costs.Length; i++)
            {
                Place(v.costs[i].transform.parent, i%2==0?-62:62,-30-i/2*25,119,24);
                Place(v.costIcons[i],-48,0,23,22);
                FitLabel(v.costs[i],90,24,12,19);
            }
        }

        static void RedesignHud(HudView hud)
        {
            var v = hud.instruments;
            hud.reel.tensionArc.radius = 117;
            hud.reel.tensionArc.thickness = 10;
            hud.reel.staminaArc.radius = 90;
            hud.reel.staminaArc.thickness = 7;
            hud.reel.minimumScale = .87f;
            hud.reel.screenOffset = new Vector2(-89, 49);
            foreach (var gauge in new[] {v.healthBar, v.oxygenBar, v.pressureBar})
                ((RectTransform)gauge.transform.parent).sizeDelta = new Vector2(258,10);
            foreach (var slot in v.slots)
            {
                slot.selectionFrame = Frame(slot, Cyan, false, .12f);
                slot.selectionFrame.rectTransform.sizeDelta = new Vector2(-3,-8);
                slot.selectionFrame.transform.SetAsLastSibling();
            }
            foreach (var label in new[] {v.minimum, v.maximum, v.stock, v.defenseWave, v.defenseShield, v.defenseEnemies, v.defenseStock})
                FitLabel(label, label.rectTransform.sizeDelta.x, 46, 22, 28);
            FitLabel(v.urgentValue, 192, 65, 33, 42);
            FitLabel(v.urgentCaption, 320, 38, 17, 20);
            foreach (var label in v.cardinals) label.fontSize = 21;
            var dial = v.radarDial;
            var face = Frame(dial, new Color(.70f,.89f,.85f,.70f),true,.035f);
            face.stroke = 1; face.halo = 2;
            foreach (var marker in hud.defenseSignals.markers)
            {
                marker.GetComponent<Image>().color = new Color(.03f,.06f,.065f,.55f);
                marker.caption.fontSize = 20;
                marker.icon.rectTransform.sizeDelta = Vector2.one * 27;
            }
        }
    }
}
