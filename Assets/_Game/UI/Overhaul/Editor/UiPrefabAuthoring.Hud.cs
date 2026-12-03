using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        static GameObject BuildHud()
        {
            var root = Full(null, "HudView");
            var view = root.gameObject.AddComponent<HudView>();
            var canvasGroup = root.gameObject.AddComponent<CanvasGroup>();
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
            var pull = Full(root, "Line pull").gameObject.AddComponent<FishingPullEdges>();
            pull.raycastTarget = false;
            view.pullEdges = pull;
            var safe = Full(root, "HUD safe area");
            view.safe = safe.gameObject.AddComponent<HudSafeArea>();
            view.instruments = BuildInstruments(root);
            view.reel = BuildReel(root);
            view.defenseSignals = BuildDefenseSignals(root);
            view.warnings = BuildWarnings(safe);
            view.prompts = BuildPrompts(safe);
            var reticle = Node(root, "Harpoon Reticle", Vector2.zero, new Vector2(72, 72));
            view.reticle = reticle.gameObject.AddComponent<AimReticle>();
            view.reticle.raycastTarget = false;
            StyleHudArtwork(view);
            RedesignHud(view);
            ConsoleLayout(view);
            var hold = Panel(root, "Cargo hold track", new Color(.02f, .06f, .07f, .7f), new Vector2(0, -25), new Vector2(108, 7));
            view.cageHold = Bar(hold.transform, "Progress", Vector2.zero, new Vector2(104, 5), UiTheme.Amber);
            hold.gameObject.SetActive(false);
            view.scanMarker = Text(root, "Detected signal", "", 20, Cyan, Vector2.zero, new Vector2(260, 32), TextAlignmentOptions.Center);
            view.scanMarker.gameObject.SetActive(false);
            var cargo = Panel(safe, "HUD Cargo", new Color(Steel.r, Steel.g, Steel.b, .78f), Vector2.zero, new Vector2(352, 120));
            Anchor(cargo.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-24, 24), new Vector2(352, 120));
            view.cargoPanel = cargo.rectTransform;
            Text(cargo.transform, "Heading", UiText.HudCargo, 16, Muted, new Vector2(0, 40), new Vector2(320, 22));
            view.cargoCount = Text(cargo.transform, "Count", "", 20, TextColor, new Vector2(0, 13), new Vector2(320, 28));
            view.cargoBar = Bar(cargo.transform, "Progress", new Vector2(0, -12), new Vector2(320, 5), UiTheme.Amber);
            view.cargoPhase = Text(cargo.transform, "Phase", "", 16, Muted, new Vector2(0, -39), new Vector2(320, 24));
            cargo.gameObject.SetActive(false);
            return Save(root.gameObject, "HudView");
        }

        static void StyleHudArtwork(HudView view)
        {
            AlignHotbar(view.instruments.hotbar);
            view.instruments.stockIcon = view.instruments.normalFeeding.parent.Find("Fish icon").GetComponent<Image>();
            view.reticle.normalArtwork = Image(view.reticle, "Sight artwork", GeneratedSprite("Reticle"), TextColor,
                Vector2.zero, Vector2.one * 48);
            var radar = view.instruments.radarDial.GetComponent<Image>();
            radar.color = new Color(.86f, .94f, .93f, .69f);
        }

        static void AlignHotbar(RectTransform hotbar)
        {
            var layout = hotbar.GetComponent<HorizontalLayoutGroup>();
            if (!layout) layout = hotbar.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 12;
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        }

        static DiveInstruments BuildInstruments(Transform parent)
        {
            var root = Full(parent, "Dive Instruments");
            var view = root.gameObject.AddComponent<DiveInstruments>();
            view.instrumentIcons = new Sprite[(int)DiveInstruments.Mark.UnknownFish + 1];
            for (int i = 0; i < view.instrumentIcons.Length; i++)
                view.instrumentIcons[i] = Existing((DiveInstruments.Mark)i);
            var crew = Node(root, "Crew", Vector2.zero, new Vector2(245, 430));
            Anchor(crew, new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, -24), new Vector2(245, 430));
            Image(crew, "Shade", Sprite("SoftShade"), Color.white, new Vector2(75, -170), new Vector2(380, 490));
            view.crewGroup = crew.gameObject.AddComponent<CanvasGroup>();
            view.crewRows = new UiCrewRowView[5];
            for (int i = 0; i < 5; i++) view.crewRows[i] = CrewRow(crew, i);
            var vitals = Node(root, "Vitals", Vector2.zero, new Vector2(390, 145));
            Anchor(vitals, Vector2.zero, Vector2.zero, new Vector2(30, 26), new Vector2(390, 145));
            view.vitals = vitals;
            Image(vitals, "Shade", Sprite("SoftShade"), Color.white, new Vector2(125, 20), new Vector2(460, 230));
            var vitalBars = new List<Image>();
            var vitalValues = new List<TMP_Text>();
            for (int i = 0; i < 3; i++)
            {
                var row = Node(vitals, i == 0 ? "Health" : i == 1 ? "Oxygen" : "Pressure", new Vector2(0, 48 - i * 46), new Vector2(380, 38));
                if (i == 2) view.pressureRow = row;
                Image(row, "Icon", Sprite(i == 0 ? "Heart" : i == 1 ? "Oxygen" : "Gauge"), TextColor, new Vector2(-174, 0), new Vector2(30, 30));
                vitalBars.Add(Bar(row, "Gauge", new Vector2(10, 0), new Vector2(270, 6), TextColor));
                vitalValues.Add(Text(row, "Value", "100%", 20, TextColor, new Vector2(192, 0), new Vector2(78, 32)));
            }
            view.healthBar = vitalBars[0]; view.oxygenBar = vitalBars[1]; view.pressureBar = vitalBars[2];
            view.healthValue = vitalValues[0]; view.oxygenValue = vitalValues[1]; view.pressureValue = vitalValues[2];
            view.hotbar = BuildHotbar(root, out view.slots);
            BuildCycle(root, view);
            BuildRadar(root, view);
            return view;
        }

        static UiCrewRowView CrewRow(Transform parent, int index)
        {
            var root = Node(parent, "Crew Slot " + index, Vector2.zero, new Vector2(230, 82));
            var view = root.gameObject.AddComponent<UiCrewRowView>();
            view.icon = Image(root, "Person", Sprite("Person"), TextColor, new Vector2(-102, 18), new Vector2(34, 34));
            view.caption = Text(root, "Name", "", 17, TextColor, new Vector2(13, 29), new Vector2(174, 25));
            view.state = Text(root, "State", "", 14, UiTheme.Amber, new Vector2(102, 29), new Vector2(42, 22), TextAlignmentOptions.MidlineRight);
            view.health = Bar(root, "Health", new Vector2(15, 5), new Vector2(166, 5), TextColor);
            view.oxygen = Bar(root, "Oxygen", new Vector2(15, -14), new Vector2(166, 5), TextColor);
            view.pressure = Bar(root, "Pressure", new Vector2(15, -33), new Vector2(166, 5), TextColor);
            Image(root, "Health icon", Sprite("Heart"), Muted, new Vector2(-75, 5), new Vector2(17, 17));
            Image(root, "Oxygen icon", Sprite("Oxygen"), Muted, new Vector2(-75, -14), new Vector2(18, 18));
            Image(root, "Pressure icon", Sprite("Gauge"), Muted, new Vector2(-75, -33), new Vector2(18, 18));
            root.gameObject.SetActive(false);
            return view;
        }

        static RectTransform BuildHotbar(Transform parent, out UiHotbarSlotView[] slots)
        {
            var root = Node(parent, "Equipment", Vector2.zero, new Vector2(840, 90));
            Anchor(root, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 18), new Vector2(840, 90));
            slots = new UiHotbarSlotView[10];
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = Node(root, "Slot " + (i + 1), new Vector2(-378 + i * 84, 0), new Vector2(72, 78));
                var view = slot.gameObject.AddComponent<UiHotbarSlotView>();
                view.rim = Image(slot, "Rim", Existing(DiveInstruments.Mark.SlotOutline), Edge, Vector2.zero, new Vector2(70, 70));
                view.rim.type = UnityEngine.UI.Image.Type.Sliced;
                view.well = Panel(view.rim.transform, "Well", new Color(Steel.r, Steel.g, Steel.b, .56f), Vector2.zero, new Vector2(62, 62));
                view.icon = Image(view.well.transform, "Item", Existing(DiveInstruments.Mark.Spear), TextColor, Vector2.zero, new Vector2(48, 48));
                view.key = Text(slot, "Key", i == 9 ? "0" : (i + 1).ToString(), 14, TextColor, new Vector2(-25, 28), new Vector2(20, 20), TextAlignmentOptions.Center);
                view.key.fontSharedMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/UI/Overhaul/Fonts/HudStatus.mat");
                view.amount = Text(slot, "Stack", "", 15, TextColor, new Vector2(20, -28), new Vector2(45, 22), TextAlignmentOptions.MidlineRight);
                slot.gameObject.SetActive(false);
                slots[i] = view;
            }
            return root;
        }

        static void BuildCycle(Transform parent, DiveInstruments view)
        {
            var root = Node(parent, "Cycle", Vector2.zero, new Vector2(340, 160));
            Anchor(root, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-30, -24), new Vector2(340, 160));
            Image(root, "Shade", Sprite("SoftShade"), Color.white, new Vector2(-100, -45), new Vector2(390, 240));
            var normal = Node(root, "Normal", Vector2.zero, new Vector2(310, 100));
            view.normalFeeding = normal;
            Text(normal, "MIN label", "MIN", 17, Muted, new Vector2(-125, 25), new Vector2(70, 28));
            view.minimum = Text(normal, "MIN", "00:00", 23, TextColor, new Vector2(15, 25), new Vector2(130, 32));
            view.foodIcon = Image(normal, "Kraken", Sprite("Kraken"), Muted, Vector2.zero, new Vector2(34, 30));
            Anchor(view.foodIcon, Vector2.one, Vector2.one, new Vector2(-85, -99), new Vector2(34, 30));
            view.foodReserve = Text(normal, "Food reserve", "0 / 0", 21, TextColor, Vector2.zero, new Vector2(82, 30), TextAlignmentOptions.MidlineLeft);
            Anchor(view.foodReserve.rectTransform, Vector2.one, Vector2.one, new Vector2(0, -100), new Vector2(82, 30));
            view.maximum = Text(normal, "MAX", "00:00", 23, TextColor, new Vector2(15, -10), new Vector2(130, 32));
            var urgent = Node(root, "Urgent", Vector2.zero, new Vector2(310, 100));
            view.urgentFeeding = urgent;
            view.urgentCaption = Text(urgent, "Caption", UiText.FeedTheKraken, 15, UiTheme.Amber, new Vector2(0, 32), new Vector2(300, 24), TextAlignmentOptions.Center);
            view.urgentValue = Text(urgent, "Time", "00:45", 34, UiTheme.Amber, new Vector2(0, -2), new Vector2(180, 46), TextAlignmentOptions.Center);
            view.urgentIcon = Image(urgent, "Icon", Existing(DiveInstruments.Mark.Jaw), UiTheme.Amber, new Vector2(-140, 0), new Vector2(30, 30));
            Image(root, "Fish icon", GeneratedSprite("FishCounter"), TextColor, new Vector2(-130, -63), new Vector2(32, 32));
            view.stock = Text(root, "Stock", "0 / 0", 22, TextColor, new Vector2(20, -63), new Vector2(180, 32));
            var defense = Node(root, "Defense", Vector2.zero, new Vector2(320, 140));
            view.defense = defense;
            string[] captions = { UiText.WaveLabel, "", "", "" };
            Sprite[] icons = { null, Existing(DiveInstruments.Mark.Shield), Sprite("Enemy"), GeneratedSprite("FishCounter") };
            var values = new List<TMP_Text>();
            for (int i = 0; i < 4; i++)
            {
                float y = 50 - i * 34;
                if (icons[i] != null) Image(defense, "Icon " + i, icons[i], TextColor, new Vector2(-135, y), new Vector2(26, 26));
                else Text(defense, "Wave", captions[i], 17, TextColor, new Vector2(-112, y), new Vector2(90, 28));
                values.Add(Text(defense, "Value " + i, "", 21, TextColor, new Vector2(25, y), new Vector2(170, 30)));
            }
            view.defenseWave = values[0]; view.defenseShield = values[1]; view.defenseEnemies = values[2]; view.defenseStock = values[3];
            normal.gameObject.SetActive(false); urgent.gameObject.SetActive(false); defense.gameObject.SetActive(false);
        }

        static void BuildRadar(Transform parent, DiveInstruments view)
        {
            var root = Node(parent, "Navigation", Vector2.zero, new Vector2(360, 390));
            Anchor(root, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-26, 24), new Vector2(360, 390));
            view.navigation = root;
            Image(root, "Shade", Sprite("SoftShade"), Color.white, new Vector2(-135, 165), new Vector2(400, 400));
            view.radarDial = Image(root, "Radar", Sprite("Radar"), TextColor, new Vector2(-135, 170), new Vector2(310, 310)).rectTransform;
            view.cardinals = new TMP_Text[4];
            string[] names = { "N", "E", "S", "W" };
            for (int i = 0; i < 4; i++) view.cardinals[i] = Text(view.radarDial, names[i], names[i], 17, TextColor, Vector2.zero, new Vector2(30, 30), TextAlignmentOptions.Center);
            view.submarine = Image(view.radarDial, "Submarine", Existing(DiveInstruments.Mark.Submarine), Cyan, Vector2.zero, new Vector2(34, 34));
            view.contacts = new Image[5];
            for (int i = 0; i < 5; i++) view.contacts[i] = Image(view.radarDial, "Crew contact " + i, Sprite("Disc"), TextColor, Vector2.zero, new Vector2(8, 8));
            view.depth = Text(root, "Depth", "−0 м", 21, TextColor, new Vector2(-135, -12), new Vector2(180, 32), TextAlignmentOptions.Center);
            root.gameObject.SetActive(false);
        }

        static ReelReadout BuildReel(Transform parent)
        {
            var root = Node(parent, "Reeling", Vector2.zero, new Vector2(210, 210));
            var view = root.gameObject.AddComponent<ReelReadout>();
            view.tensionArc = root.gameObject.AddComponent<LineTensionArc>();
            view.tensionArc.mode = LineTensionArc.Mode.Tension;
            view.tensionArc.radius = 88;
            view.tensionArc.raycastTarget = false;
            var inner = Node(root, "Stamina", Vector2.zero, new Vector2(210, 210));
            view.staminaArc = inner.gameObject.AddComponent<LineTensionArc>();
            view.staminaArc.mode = LineTensionArc.Mode.Stamina;
            view.staminaArc.radius = 65;
            view.staminaArc.thickness = 5;
            view.staminaArc.raycastTarget = false;
            root.gameObject.SetActive(false);
            return view;
        }

        static HudDefenseSignals BuildDefenseSignals(Transform parent)
        {
            var root = Full(parent, "Defense contacts");
            var view = root.gameObject.AddComponent<HudDefenseSignals>();
            view.markers = new UiDefenseMarkerView[4];
            for (int i = 0; i < 4; i++)
            {
                var marker = Panel(root, "Contact " + i, new Color(Steel.r, Steel.g, Steel.b, .65f), Vector2.zero, new Vector2(112, 30));
                var item = marker.gameObject.AddComponent<UiDefenseMarkerView>();
                item.icon = Image(marker.transform, "Icon", Existing(DiveInstruments.Mark.Shield), UiTheme.Red, new Vector2(-42, 0), new Vector2(22, 22));
                item.caption = Text(marker.transform, "Distance", "", 16, UiTheme.Red, new Vector2(12, 0), new Vector2(78, 24));
                item.stem = Image(marker.transform, "Stem", null, UiTheme.Red, new Vector2(0, -18), new Vector2(3, 8));
                marker.gameObject.SetActive(false);
                view.markers[i] = item;
            }
            return view;
        }

        static HudWarnings BuildWarnings(Transform parent)
        {
            var root = Full(parent, "Warnings");
            var view = root.gameObject.AddComponent<HudWarnings>();
            view.safe = (RectTransform)parent;
            view.edges = Full(root, "Peripheral warning light").gameObject.AddComponent<HudWarningEdges>();
            view.edges.raycastTarget = false;
            view.edges.enabled = false;
            var card = Panel(root, "HUD Alert", HudEdgePanel.Surface, Vector2.zero, new Vector2(340, 80));
            view.card = card.rectTransform;
            view.rule = Panel(card.transform, "Rule", UiTheme.Amber, new Vector2(-160, 0), new Vector2(3, 55));
            view.glyph = Image(card.transform, "Glyph", Existing(DiveInstruments.Mark.Bottle), UiTheme.Amber, new Vector2(-132, 0), new Vector2(30, 30));
            view.title = Text(card.transform, "Title", "", 21, TextColor, new Vector2(20, 17), new Vector2(260, 32));
            view.detail = Text(card.transform, "Detail", "", 17, TextColor, new Vector2(20, -19), new Vector2(260, 36));
            view.escapeTrack = Bar(card.transform, "Escape", Vector2.zero, new Vector2(250, 5), UiTheme.Cyan);
            view.escapeFill = view.escapeTrack;
            card.gameObject.SetActive(false);
            return view;
        }

        static HudEdgePanel BuildPrompts(Transform parent)
        {
            var root = Node(parent, "HUD Context", Vector2.zero, new Vector2(340, 100));
            var view = root.gameObject.AddComponent<HudEdgePanel>();
            view.safe = (RectTransform)parent;
            view.symbol = Image(root, "Action symbol", Existing(DiveInstruments.Mark.Glove), Cyan, Vector2.zero, new Vector2(30, 30));
            view.labels = new TMP_Text[3]; view.keys = new HudInputGlyph[3]; view.rows = new RectTransform[3];
            for (int i = 0; i < 3; i++)
            {
                var row = Node(root, "Action " + i, Vector2.zero, new Vector2(270, 32));
                view.rows[i] = row;
                var key = Node(row, "Input", Vector2.zero, new Vector2(32, 31));
                var glyph = key.gameObject.AddComponent<HudInputGlyph>();
                glyph.legend = Text(key, "Key", "", 18, TextColor, Vector2.zero, new Vector2(32, 31), TextAlignmentOptions.Center);
                view.keys[i] = glyph;
                view.labels[i] = Text(row, "Label", "", 20, TextColor, new Vector2(30, 0), new Vector2(220, 32));
            }
            view.note = Text(root, "Context Reason", "", 17, Muted, Vector2.zero, new Vector2(270, 40));
            var promptMaterial = HudPromptMaterial();
            view.note.fontSharedMaterial = promptMaterial;
            foreach (var label in view.labels) label.fontSharedMaterial = promptMaterial;
            view.track = Panel(root, "Rescue progress", Edge, Vector2.zero, new Vector2(250, 5));
            view.progress = Bar(view.track.transform, "Completed", Vector2.zero, new Vector2(250, 5), UiTheme.Green);
            root.gameObject.SetActive(false);
            return view;
        }

        static Material HudPromptMaterial()
        {
            const string asset = "Assets/_Game/UI/Overhaul/Fonts/HudPrompt.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(asset);
            if (material) return material;
            material = new Material(font.material) { name = "HUD prompt" };
            material.SetFloat(ShaderUtilities.ID_OutlineWidth,.24f);
            material.SetColor(ShaderUtilities.ID_OutlineColor,new Color32(8,19,23,255));
            if (material.HasProperty(ShaderUtilities.ID_UnderlayColor))
            {
                material.EnableKeyword("UNDERLAY_ON");
                material.SetColor(ShaderUtilities.ID_UnderlayColor,new Color(.01f,.025f,.03f,.94f));
                material.SetFloat(ShaderUtilities.ID_UnderlayOffsetX,.25f);
                material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY,-.38f);
                material.SetFloat(ShaderUtilities.ID_UnderlaySoftness,.12f);
            }
            AssetDatabase.CreateAsset(material,asset);
            return material;
        }

        static void Anchor(Component component, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)component.transform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
