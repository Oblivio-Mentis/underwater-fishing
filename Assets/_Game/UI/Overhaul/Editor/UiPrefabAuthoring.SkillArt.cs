using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        const string SkillArtFolder = "Assets/_Game/UI/Overhaul/Art/SkillTree/";

        public static void ApplySkillArt()
        {
            LoadAuthoringFont();
            foreach (var name in new[] { "SkillNode", "SkillTreeView" })
            {
                string path = PrefabFolder + "/" + name + ".prefab";
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (root.TryGetComponent<UiSkillNodeView>(out var node)) StyleAbility(node);
                    else StyleProgression(root.GetComponent<SkillTreeView>());
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
        }

        static void StyleAbility(UiSkillNodeView n)
        {
            var root = (RectTransform)n.transform;
            root.sizeDelta = new Vector2(340, 199);
            n.structuralSize = new Vector2(195, 59);
            n.frame.stroke = 1.15f; n.frame.halo = 1.3f;
            var left = TextAlignmentOptions.MidlineLeft;
            var pale = Hex("DAE8E2");
            Place(n.icon, -127, 54, 65, 65);
            var field = root.Find("Phosphor wash") ?? Full(root, "Phosphor wash");
            field.SetSiblingIndex(n.background.transform.GetSiblingIndex() + 1);
            var bounds = (RectTransform)field;
            bounds.offsetMin = new Vector2(5, 5); bounds.offsetMax = new Vector2(-5, -5);
            n.wash = EnsureComponent<SkillCardWash>(field.gameObject);
            n.wash.raycastTarget = false;
            CardType(n.caption, 32, 54, 236, 56, 27, left, pale, FontWeight.SemiBold);
            n.caption.textWrappingMode = TextWrappingModes.Normal;
            n.rankLabel = CardLabel(root, "Purchase status", "", 26, 83, 225, 21, 15, pale, left);
            CardType(n.effect, 0, 0, 307, 52, 23, left, pale);
            n.effect.enableAutoSizing = true;
            n.effect.fontSizeMin = 14;
            n.effect.fontSizeMax = 23;
            n.effect.textWrappingMode = TextWrappingModes.Normal;
            n.metric = CardLabel(root,"Effect value","", -102, -1, 106, 52, 33, pale, left);
            n.metric.fontWeight = FontWeight.SemiBold;
            n.effect.overflowMode = TextOverflowModes.Ellipsis;
            Place(n.structuralIcon, -68, 0, 45, 45);
            CardType(n.structuralCaption, 24, 0, 135, 49, 24, left, pale, FontWeight.SemiBold);
            n.structuralCaption.textWrappingMode = TextWrappingModes.Normal;
            var rule = n.transform.Find("Cost divider").GetComponent<Image>();
            Place(rule, 0, -32, 304, 1);
            rule.color = new Color(.61f, .8f, .78f, .21f);
            for (int i = 0; i < n.costs.Length; i++)
            {
                var cell = n.costs[i].transform.parent;
                Place(cell, -78 + 155 * (i % 2), -49 - 27 * (i / 2), 151, 26);
                Place(n.costIcons[i], -62, 0, 24, 24);
                CardType(n.costs[i], 18, 0, 125, 25, 18, left, pale, FontWeight.Medium);
                n.costs[i].textWrappingMode = TextWrappingModes.NoWrap;
            }
            // Fade only secondary information when the player pulls out to the overview.
            var detail = root.Find("Detailed engraving") as RectTransform ?? Full(root,"Detailed engraving");
            if(!detail.TryGetComponent(out n.descriptionGroup))n.descriptionGroup=detail.gameObject.AddComponent<CanvasGroup>();
            n.descriptionGroup.blocksRaycasts=false;
            n.effect.rectTransform.SetParent(detail,false);
            n.metric.rectTransform.SetParent(detail,false);
            foreach(var amount in n.costs)amount.transform.parent.SetParent(detail,false);
            detail.SetSiblingIndex(n.caption.transform.GetSiblingIndex());
            n.ApplyCardLayout();
        }

        static void SkillKey(Button key, ReservoirKeyInk.Key symbol, float x, float y, float width, float height, bool reverse = false)
        {
            if (!key.TryGetComponent<InstrumentTarget>(out _)) key.gameObject.AddComponent<InstrumentTarget>();
            var face = key.transform.Find("Key surface") as RectTransform;
            if (!face) face = Full(key, "Key surface");
            if (!face.TryGetComponent<InstrumentFrame>(out _)) face.gameObject.AddComponent<InstrumentFrame>();
            foreach (var old in key.GetComponentsInChildren<InstrumentFrame>(true))
                if (old.transform != face) old.enabled = false;
            var glyph = key.transform.Find("Key ink") as RectTransform;
            if (!glyph) glyph = Full(key, "Key ink");
            if (!glyph.TryGetComponent<ReservoirKeyInk>(out _)) glyph.gameObject.AddComponent<ReservoirKeyInk>();
            key.image.sprite = Sprite("RoundedSurface");
            CardKey(key, symbol, x, y, width, height, Hex("BCDAD1"));
            glyph.localScale = new Vector3(reverse ? -1 : 1, 1, 1);
        }

        static void StyleSkillKeys(SkillTreeView v)
        {
            const float header = 231;
            SkillKey(v.hubBack, ReservoirKeyInk.Key.Back, -519, header, 77, 50);
            SkillKey(v.backButton, ReservoirKeyInk.Key.Back, -519, header, 77, 50);
            SkillKey(v.previousColumn, ReservoirKeyInk.Key.Back, 230, header, 53, 46);
            SkillKey(v.nextColumn, ReservoirKeyInk.Key.Back, 290, header, 53, 46, true);
            SkillKey(v.zoomOut, ReservoirKeyInk.Key.Less, 367, header, 51, 46);
            SkillKey(v.zoomIn, ReservoirKeyInk.Key.More, 425, header, 51, 46);
            SkillKey(v.centerGraph, ReservoirKeyInk.Key.All, 518, header, 107, 46);
            SkillKey(v.previousRig, ReservoirKeyInk.Key.Back, 145, -21, 51, 44);
            SkillKey(v.nextRig, ReservoirKeyInk.Key.Back, 204, -21, 51, 44, true);
            SkillKey(v.robotCamera, ReservoirKeyInk.Key.All, 368, -21, 177, 44);
            SkillKey(v.trapDispatch, ReservoirKeyInk.Key.All, 368, -21, 177, 44);
        }

        static void StyleProgression(SkillTreeView v)
        {
            var surface = (RectTransform)v.transform.Find("Surface");
            surface.Find("Screen border").gameObject.SetActive(false);
            var glass = surface.Find("Glass field") ?? Full(surface, "Glass field");
            glass.SetAsFirstSibling();
            var ground = EnsureComponent<ReservoirCardGround>(glass.gameObject);
            ground.baseInk = Hex("18323C"); ground.lightInk = Hex("376D70"); ground.raycastTarget = false;
            v.perkIconKeys=AssetDatabase.LoadAssetAtPath<TextAsset>(SkillArtFolder+"PerkIconKeys.txt");
            string materialPath=SkillArtFolder+"LivingInk.mat";
            v.armMaterial=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(!v.armMaterial){
                v.armMaterial=new Material(AssetDatabase.LoadAssetAtPath<Shader>(SkillArtFolder+"LivingInk.shader"));
                AssetDatabase.CreateAsset(v.armMaterial,materialPath);
            }
            v.marksTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(SkillArtFolder + "SkillMarks.png");
            v.personalAccent = Hex("EC7586"); v.teamAccent = Hex("659FCB"); v.technologyAccent = Hex("B481EA");
            v.transitionSeconds = .46f; v.columnSpacing = 369; v.rowSpacing = 248;
            v.openingZoom = 1.06f; v.wires.width = 1.75f; v.wires.halo = .16f;
            var resources = new[] { "MarkBiomass", "MarkChitin", "MarkScrap", "MarkElectronics" };
            var chalk = Hex("E9F0E7"); var secondary = Hex("ACC8C2");
            v.resourceMarks = new Sprite[4];
            for (int i = 0; i < v.treasury.Length; i++)
            {
                var cell = v.treasury[i];
                v.resourceMarks[i] = cell.icon.sprite = ReservoirSprite(resources[i]);
                Place(cell, -417 + 272 * i, 325, 246, 78);
                cell.transform.Find("Column rule")?.gameObject.SetActive(false);
                Place(cell.icon, -88, 0, 45, 45);
                cell.icon.color = secondary;
                CardType(cell.caption, 33, 17, 179, 32, 22, TextAlignmentOptions.MidlineLeft, secondary);
                CardType(cell.value, 33, -14, 179, 37, 29, TextAlignmentOptions.MidlineLeft, chalk, FontWeight.Bold);
            }
            Place(v.graphViewport, 0, -49, 1132, 510);
            if (v.graphViewport.TryGetComponent<Image>(out var viewport)) viewport.color = new Color(0, .04f, .07f, .06f);
            CardType(v.branchTitle, -225, 233, 478, 52, 35, TextAlignmentOptions.MidlineLeft, chalk, FontWeight.Bold);
            Place(v.backButton, -524, 234, 73, 44);
            Place(v.hubBack, -518, 233, 84, 44);
            foreach (var back in new[] { v.backButton, v.hubBack })
            {
                var label = back.GetComponentInChildren<TMP_Text>(true);
                label.text = "←";
                CardType(label, 0, 0, 55, 37, 26, TextAlignmentOptions.Center, chalk);
            }
            var nav = new[] { v.previousColumn, v.nextColumn, v.zoomOut, v.zoomIn, v.centerGraph };
            float[] x = { 300, 345, 403, 448, 523 };
            for (int i = 0; i < nav.Length; i++)
            {
                Place(nav[i], x[i], 233, i == 4 ? 92 : 40, 39);
                var label = nav[i].GetComponentInChildren<TMP_Text>(true);
                CardType(label, 0, 0, i == 4 ? 76 : 34, 34, i == 4 ? 21 : 25, TextAlignmentOptions.Center, chalk);
            }
            Place(v.branchPage.Find("Graph controls"), -187, -326, 728, 32);
            var mouth = (RectTransform)v.hubPage.Find("Central mouth");
            Place(mouth, 0, -28, 223, 223);
            var emblem = mouth.Find("Kraken").GetComponent<Image>();
            emblem.gameObject.SetActive(true);
            emblem.color = Hex("CAEAE0"); Place(emblem,0,12,64,59);
            var legend=CardLabel(mouth,"Mouth legend","Улучшения",0,-28,128,30,18,chalk,TextAlignmentOptions.Center);
            legend.raycastTarget=false;
            var rim = mouth.Find("Rim").GetComponent<Image>();
            rim.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(SkillArtFolder + "jaw.png");
            rim.type = UnityEngine.UI.Image.Type.Simple;
            rim.color = Color.white;
            Place(rim, 0, 0, 223, 223);
            var disk = mouth.Find("Mouth").GetComponent<Image>();
            disk.color = Hex("142D35");
            Place(disk, 0, 0, 173, 173);
            v.hubTitle.rectTransform.SetParent(v.hubPage, false);
            CardType(v.hubTitle, -224, 233, 478, 50, 30, TextAlignmentOptions.MidlineLeft, chalk, FontWeight.SemiBold);
            v.hubTitle.textWrappingMode = TextWrappingModes.Normal;
            Place(v.equipmentPanel, 0, -267, 1064, 134);
            v.equipmentPanel.GetComponent<Image>().color = Color.clear;
            CardRule(v.equipmentPanel, "Equipment rule", 66, .22f, 1);
            CardType(v.equipmentStatus, -204, 0, 615, 111, 21, TextAlignmentOptions.MidlineLeft, secondary);
            v.equipmentStatus.textWrappingMode = TextWrappingModes.Normal;
            Place(v.previousRig, 152, -21, 43, 42);
            Place(v.nextRig, 204, -21, 43, 42);
            Place(v.robotCamera, 368, -21, 177, 42);
            Place(v.trapDispatch, 368, -21, 177, 42);
            var arm = AssetDatabase.LoadAssetAtPath<Sprite>(SkillArtFolder + "arm.png");
            foreach (var c in v.categories)
            {
                c.tentacle.type = UnityEngine.UI.Image.Type.Simple; c.tentacle.sprite = arm;
                c.tentacle.preserveAspect = false;
                Place(c.button, 0, 0, 192, 106);
                Place(c.icon, 0, 24, 62, 62);
                Place(c.focusGlow, 0, 0, 220, 141);
                CardType(c.caption, 0, -23, 173, 52, 23, TextAlignmentOptions.Center, chalk, FontWeight.Medium);
                c.caption.textWrappingMode = TextWrappingModes.Normal;
                c.focusGlow.enabled=false;
                c.button.targetGraphic.color=new Color(0,0,0,.001f);
                var target=c.button.GetComponent<InstrumentTarget>();
                target.art=null;target.frame=null;target.label=null;
                Place(c.icon,0,22,55,50);
                c.caption.rectTransform.sizeDelta=new Vector2(158,55);
                c.caption.fontSizeMin=17;c.caption.fontSizeMax=23;
                c.rim.enabled = false; c.rim.ellipse = true;
                c.rim.stroke = .95f; c.rim.halo = 1.3f; c.rim.fill = .055f;
                c.rim.rectTransform.anchorMin = c.rim.rectTransform.anchorMax = Vector2.one * .5f;
                Place(c.rim, 0, 2, 214, 137);
                c.rim.raycastTarget = false;
            }
            StyleSkillKeys(v);
        }
    }
}
