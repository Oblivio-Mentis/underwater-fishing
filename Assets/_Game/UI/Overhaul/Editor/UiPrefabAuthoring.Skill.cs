using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        static GameObject BuildSkillTree()
        {
            var root = Full(null, "SkillTreeView");
            var view = root.gameObject.AddComponent<SkillTreeView>();
            root.gameObject.AddComponent<CanvasGroup>();
            view.sound = root.gameObject.AddComponent<UiSoundFeedback>();
            var surface = Panel(root, "Surface", Steel, Vector2.zero, Board, true);
            StyleMonitor(surface);
            view.treasury = new UiMaterialView[4];
            for (int i = 0; i < 4; i++) view.treasury[i] = Material(surface.transform, "Treasury " + i, MaterialStrip.Icon(i), new Vector2(-280 + i * 255, 337), new Vector2(235, 88), false);
            view.hubPage = Full(surface.transform, "Hub");
            view.branchPage = Full(surface.transform, "Branch");
            BuildSkillHub(view, view.hubPage);
            BuildSkillBranch(view, view.branchPage);
            BuildEquipment(view, view.hubPage);
            PolishSkillTree(view);
            RedesignSkills(view);
            ConsoleLayout(view);
            view.branchPage.gameObject.SetActive(false);
            return Save(root.gameObject, "SkillTreeView");
        }

        static void BuildSkillHub(SkillTreeView view, Transform page)
        {
            var centre = Node(page, "Central mouth", new Vector2(0, -22), new Vector2(210, 210));
            Image(centre, "Glow", Sprite("SoftGlow"), new Color(1, 1, 1, .6f), Vector2.zero, new Vector2(270, 270));
            Image(centre, "Mouth", Sprite("Disc"), new Color(Steel.r, Steel.g, Steel.b, .98f), Vector2.zero, new Vector2(200, 200));
            Image(centre, "Rim", Sprite("Ring"), TextColor, Vector2.zero, new Vector2(205, 205));
            Image(centre, "Kraken", Sprite("Kraken"), TextColor, new Vector2(0, 25), new Vector2(85, 85));
            view.hubTitle = Text(centre, "Title", "УЛУЧШЕНИЯ", 20, TextColor, new Vector2(0, -48), new Vector2(175, 32), TextAlignmentOptions.Center);
            view.categories = new UiSkillCategoryView[9];
            for (int i = 0; i < 9; i++)
            {
                float angle = i * 40f;
                float radians = angle * Mathf.Deg2Rad;
                var position = new Vector2(Mathf.Sin(radians) * 405, Mathf.Cos(radians) * 225 - 22);
                var root = Node(page, "Category " + i, position, new Vector2(210, 190));
                var category = root.gameObject.AddComponent<UiSkillCategoryView>();
                category.branch = i;
                category.tentacle = Image(root, "Tentacle", Sprite("Tentacle"), Color.white, Vector2.zero, new Vector2(210, 210));
                category.tentacle.rectTransform.localRotation = Quaternion.Euler(0, 0, -angle);
                category.icon = Image(root, "Icon", Existing(DiveInstruments.Mark.Spear), TextColor, new Vector2(0, 20), new Vector2(68, 68));
                category.caption = Text(root, "Caption", "", 19, TextColor, new Vector2(0, -50), new Vector2(200, 36), TextAlignmentOptions.Center);
                var hit = Panel(root, "Hit area", new Color(1, 1, 1, .015f), Vector2.zero, new Vector2(190, 170), true);
                category.button = hit.gameObject.AddComponent<Button>();
                category.button.targetGraphic = hit;
                category.button.onClick.AddListener(() => { });
                hit.gameObject.AddComponent<UiSoundFeedback>();
                view.categories[i] = category;
            }
        }

        static void BuildSkillBranch(SkillTreeView view, Transform page)
        {
            view.backButton = Button(page, "Back", "←", new Vector2(-520, 260), new Vector2(74, 58));
            view.branchTitle = Text(page, "Title", "", 29, TextColor, new Vector2(-385, 260), new Vector2(270, 46));
            var viewport = Panel(page, "Graph viewport", new Color(Steel.r, Steel.g, Steel.b, .35f), new Vector2(0, -60), new Vector2(1100, 540), true);
            viewport.gameObject.AddComponent<RectMask2D>();
            view.graphViewport = viewport.rectTransform;
            view.graphInput = viewport.gameObject.AddComponent<SkillGraphPan>();
            view.graph = Node(viewport, "Graph", Vector2.zero, new Vector2(1100, 760));
            view.wires = view.graph.gameObject.AddComponent<SkillWires>();
            view.wires.raycastTarget = false;
            view.nodePrefab = (ExistingPrefab("SkillNode") ?? BuildSkillNode()).GetComponent<UiSkillNodeView>();
            view.response = Text(page, "Response", "", 19, UiTheme.Amber, new Vector2(0, -355), new Vector2(800, 32), TextAlignmentOptions.Center);
        }

        static GameObject BuildSkillNode()
        {
            var root = Node(null, "Skill Node", Vector2.zero, new Vector2(230, 150));
            var view = root.gameObject.AddComponent<UiSkillNodeView>();
            view.background = Panel(root, "Background", PanelTint, Vector2.zero, new Vector2(230, 150), true);
            view.outline = Image(root, "Outline", Sprite("RoundedFrame"), Cyan, Vector2.zero, new Vector2(230, 150));
            foreach (var image in new[] { view.background, view.outline })
            {
                image.rectTransform.anchorMin = Vector2.zero;
                image.rectTransform.anchorMax = Vector2.one;
                image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
                image.preserveAspect = false;
            }
            view.outline.type = UnityEngine.UI.Image.Type.Sliced;
            view.icon = Image(root, "Icon", Existing(DiveInstruments.Mark.Spear), TextColor, new Vector2(-91, 50), new Vector2(32, 32));
            view.caption = Text(root, "Caption", "", 20, TextColor, new Vector2(15, 48), new Vector2(190, 40), TextAlignmentOptions.Center);
            view.effect = Text(root, "Effect", "", 17, Muted, new Vector2(0, 7), new Vector2(204, 48), TextAlignmentOptions.Top);
            view.costIcons = new Image[4]; view.costs = new TMP_Text[4];
            for (int i = 0; i < 4; i++)
            {
                var row = Node(root, "Cost " + i, new Vector2(0, -43 - i * 20), new Vector2(205, 22));
                view.costIcons[i] = Image(row, "Icon", Existing(MaterialStrip.Icon(i)), Cyan, new Vector2(-88, 0), new Vector2(20, 20));
                view.costs[i] = Text(row, "Amount", "", 16, TextColor, new Vector2(10, 0), new Vector2(170, 22), TextAlignmentOptions.MidlineRight);
            }
            PolishSkillNode(view);
            view.button = root.gameObject.AddComponent<SkillPurchaseButton>();
            view.button.targetGraphic = view.background;
            view.structuralBackground = Sprite("Disc");
            view.structuralOutline = Sprite("Ring");
            view.cardBackground = Sprite("RoundedSurface");
            view.cardOutline = Sprite("RoundedFrame");
            RedesignNode(view);
            ConsoleLayout(view);
            root.gameObject.AddComponent<UiSoundFeedback>();
            return Save(root.gameObject, "SkillNode");
        }

        static void PolishMaterial(UiMaterialView material)
        {
            material.caption.fontSize = 19;
            material.value.fontSize = 28;
            material.value.fontWeight = FontWeight.SemiBold;
            material.forecast.fontSize = 23;
            float width = material.value.rectTransform.rect.width;
            FitLabel(material.value, width, 41, 15, 28);
            FitLabel(material.forecast, width, 38, 13, 23);
            material.forecast.rectTransform.anchoredPosition -= new Vector2(0, 4);
        }

        static void PolishSkillTree(SkillTreeView view)
        {
            foreach (var material in view.treasury) PolishMaterial(material);
            view.branchTitle.fontSize = 34;
            view.branchTitle.fontWeight = FontWeight.SemiBold;
            view.branchTitle.rectTransform.anchoredPosition = new Vector2(-284, 237);
            view.branchTitle.rectTransform.sizeDelta = new Vector2(395, 48);
            ((RectTransform)view.backButton.transform).anchoredPosition = new Vector2(-520, 237);
            view.graphViewport.anchoredPosition = new Vector2(0, -63);
            view.graphViewport.sizeDelta = new Vector2(1112, 532);
            view.equipmentStatus.fontSize = 21;

            StyleHub(view);
        }

        static void StyleHub(SkillTreeView view)
        {
            var mouth = (RectTransform)view.hubPage.Find("Central mouth");
            var mouthRim = mouth.Find("Rim").GetComponent<Image>();
            mouthRim.sprite = GeneratedSprite("HubRim");
            mouthRim.color = Color.white;
            mouthRim.rectTransform.sizeDelta = Vector2.one * 212;
            for (int i = mouth.childCount - 1; i >= 0; i--)
            {
                var child = mouth.GetChild(i);
                if (child.name.StartsWith("Tooth ", StringComparison.Ordinal)) UnityEngine.Object.DestroyImmediate(child.gameObject);
            }
            var kraken = mouth.Find("Kraken").GetComponent<Image>();
            kraken.sprite = GeneratedSprite("Jaw");
            kraken.rectTransform.anchoredPosition = new Vector2(0, 16);
            kraken.rectTransform.sizeDelta = new Vector2(76, 76);
            view.hubTitle.fontWeight = FontWeight.SemiBold;
            view.hubTitle.rectTransform.anchoredPosition = new Vector2(0, -40);
            FitLabel(view.hubTitle, 142, 36, 14, 21);

            string[] art = { "Spear", "Helmet", "Fins", "Submarine", "Crate", "Recycle", "Lantern", "Gosha", "Wrench" };
            view.branchIcons = Array.ConvertAll(art, GeneratedSprite);
            var arm = GeneratedSprite("HubArm");
            for (int i = 0; i < view.categories.Length; i++)
            {
                var category = view.categories[i];
                var root = (RectTransform)category.transform;
                var radius = root.anchoredPosition - mouth.anchoredPosition;
                var direction = radius.normalized;
                var artwork = category.tentacle.rectTransform;
                artwork.pivot = new Vector2(.58f, .027f);
                artwork.anchoredPosition = direction * (69 - radius.magnitude);
                artwork.sizeDelta = new Vector2(Mathf.Min(150, radius.magnitude * .45f), radius.magnitude - 12);
                artwork.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-direction.x, direction.y) * Mathf.Rad2Deg);
                category.tentacle.sprite = arm;
                category.tentacle.preserveAspect = false;
                category.button.targetGraphic.color = new Color(0, 0, 0, .012f);
                category.icon.sprite = view.branchIcons[i] ?? category.icon.sprite;
                category.icon.rectTransform.anchoredPosition = new Vector2(0, 0);
                category.icon.rectTransform.sizeDelta = Vector2.one * 50;
                category.caption.rectTransform.anchoredPosition = new Vector2(0, -43);
                FitLabel(category.caption, 188, 42, 15, 22);
                var existing = root.Find("Category glow");
                var field = existing ? existing.GetComponent<Image>() :
                    Image(category, "Category glow", Sprite("SoftGlow"), Color.white, Vector2.zero, new Vector2(190, 166));
                field.color = new Color(.15f, .52f, .55f, .21f);
                field.transform.SetAsFirstSibling();
            }
            mouth.SetAsLastSibling();
        }

        static void PolishSkillNode(UiSkillNodeView view)
        {
            view.structuralIcon = Image(view, "Component icon", Existing(DiveInstruments.Mark.Spear), TextColor,
                new Vector2(0, 16), new Vector2(52, 52));
            view.structuralCaption = Text(view, "Component name", "", 20, TextColor,
                new Vector2(0, -32), new Vector2(128, 45), TextAlignmentOptions.Center);
            view.structuralIcon.gameObject.SetActive(false);
            view.structuralCaption.gameObject.SetActive(false);
            FitSkillText(view);
            view.caption.fontWeight = FontWeight.SemiBold;
            view.effect.fontSize = 18;
            for (int i = 0; i < view.costs.Length; i++)
            {
                var cell = (RectTransform)view.costs[i].transform.parent;
                cell.anchoredPosition = new Vector2(i % 2 == 0 ? -55 : 55, -34 - i / 2 * 22);
                cell.sizeDelta = new Vector2(105, 22);
                view.costIcons[i].rectTransform.anchoredPosition = new Vector2(-43, 0);
                view.costIcons[i].rectTransform.sizeDelta = new Vector2(18, 18);
                view.costs[i].rectTransform.anchoredPosition = new Vector2(9, 0);
                view.costs[i].rectTransform.sizeDelta = new Vector2(86, 22);
                view.costs[i].enableAutoSizing = true;
                view.costs[i].fontSizeMin = 10;
                view.costs[i].fontSizeMax = 16;
                view.costs[i].textWrappingMode = TextWrappingModes.NoWrap;
            }
        }

        static void FitSkillText(UiSkillNodeView view)
        {
            FitLabel(view.structuralCaption, 126, 40, 11, 19);
            FitLabel(view.caption, 191, 38, 13, 20);
            FitLabel(view.effect, 204, 53, 12, 18);
            view.effect.textWrappingMode = TextWrappingModes.Normal;
        }

        static void BuildEquipment(SkillTreeView view, Transform parent)
        {
            var panel = Panel(parent, "Equipment", new Color(Steel.r, Steel.g, Steel.b, .94f), new Vector2(300, -225), new Vector2(530, 210), true);
            view.equipmentPanel = panel.rectTransform;
            view.equipmentStatus = Text(panel, "Status", "", 18, TextColor, new Vector2(-30, 25), new Vector2(430, 110), TextAlignmentOptions.Top);
            view.previousRig = Button(panel, "Previous rig", "‹", new Vector2(-225, -70), new Vector2(42, 42));
            view.nextRig = Button(panel, "Next rig", "›", new Vector2(-175, -70), new Vector2(42, 42));
            view.robotCamera = Button(panel, "Robot camera", "Камера", new Vector2(15, -70), new Vector2(170, 42));
            view.trapDispatch = Button(panel, "Dispatch traps", "Сдать улов", new Vector2(175, -70), new Vector2(170, 42), true);
            panel.gameObject.SetActive(false);
        }
    }
}
