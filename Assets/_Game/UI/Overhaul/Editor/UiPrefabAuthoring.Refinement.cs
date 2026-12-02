using System;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        public static void ApplyInteractionPolish()
        {
            LoadAuthoringFont();
            foreach (var name in new[]{"SkillNode","SkillTreeView","FishTile","TerminalView","HudView"})
            {
                string path=PrefabFolder+"/"+name+".prefab";
                var root=PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if(root.TryGetComponent<UiSkillNodeView>(out var node)) Refine(node);
                    if(root.TryGetComponent<SkillTreeView>(out var tree)) Refine(tree);
                    if(root.TryGetComponent<HudView>(out var hud)) Refine(hud);
                    if(root.TryGetComponent<UiFishTileView>(out var tile)) Refine(tile);
                    if(root.TryGetComponent<TerminalView>(out var terminal)) Refine(terminal);
                    PrefabUtility.SaveAsPrefabAsset(root,path);
                }
                finally{PrefabUtility.UnloadPrefabContents(root);}
            }
        }

        static void QuietFrame(Transform surface)
        {
            var border=surface.Find("Screen border").GetComponent<Image>();
            border.color=new Color(.49f,.65f,.63f,.085f);
            border.pixelsPerUnitMultiplier=6;
            var rule=surface.Find("Header rule").GetComponent<Image>();
            rule.color=new Color(.55f,.71f,.69f,.28f);
            rule.rectTransform.sizeDelta=new Vector2(1128,1);
        }

        static void QuietKey(Button key)
        {
            if (key.targetGraphic is Image face)
            {
                face.color = Hex("142628");
                face.pixelsPerUnitMultiplier = 4;
            }
            var target = key.GetComponent<InstrumentTarget>();
            if (!target || !target.frame) return;
            target.frame.stroke = 1;
            target.frame.halo = 1.4f;
            target.frame.fill = .025f;
            target.frame.color = Hex("748C8D");
        }

        static void Refine(UiSkillNodeView n)
        {
            ((RectTransform)n.transform).sizeDelta = new Vector2(394, 222);
            if (!n.TryGetComponent(out n.revealGroup)) n.revealGroup = n.gameObject.AddComponent<CanvasGroup>();
            n.structuralSize = new Vector2(242, 87);
            n.frame.stroke=1.4f; n.frame.halo=1.7f; n.frame.fill=.05f;
            Place(n.structuralIcon, -93, 0, 34, 34);
            Place(n.structuralCaption, 23, 0, 176, 67);
            FitWrapped(n.structuralCaption, 176, 67, 14, 22);
            Place(n.icon, -158, 77, 42, 42);
            Place(n.caption, 0, 77, 362, 48);
            FitWrapped(n.caption, 362, 48, 16, 25);
            Place(n.effect, 0, 16, 362, 67);
            FitWrapped(n.effect, 362, 67, 14, 21);

            var divider = n.transform.Find("Cost divider");
            Place(divider, 0, -29, 350, 1);
            divider.gameObject.SetActive(false);
            for (int i = 0; i < n.costs.Length; i++)
            {
                Place(n.costs[i].transform.parent, i % 2 == 0 ? -94 : 94, -53 - 29 * (i / 2), 178, 26);
                Place(n.costIcons[i], -79, 0, 18, 18);
                Place(n.costs[i], 11, 0, 154, 26);
                FitLabel(n.costs[i], 154, 26, 12, 19);
                n.costs[i].alignment = TextAlignmentOptions.MidlineLeft;
            }
            n.button.holdFrame = n.frame;
            var fill=n.button.charge;
            fill.sprite=null; fill.preserveAspect=false; fill.raycastTarget=false;
            fill.type=UnityEngine.UI.Image.Type.Filled;
            fill.fillMethod=UnityEngine.UI.Image.FillMethod.Vertical; fill.fillOrigin=0;
            fill.rectTransform.anchorMin=Vector2.zero; fill.rectTransform.anchorMax=Vector2.one;
            fill.rectTransform.offsetMin=new Vector2(6,5); fill.rectTransform.offsetMax=new Vector2(-6,-5);
            fill.transform.SetSiblingIndex(n.background.transform.GetSiblingIndex()+1);
            if(!fill.TryGetComponent<SkillChargeInk>(out _)) fill.gameObject.AddComponent<SkillChargeInk>();
            fill.enabled=false; fill.fillAmount=0;
            StyleAbility(n);
        }

        static void FitWrapped(TMP_Text label, float width, float height, float min, float max)
        {
            FitLabel(label, width, height, min, max);
            label.textWrappingMode = TextWrappingModes.Normal;
            label.alignment = TextAlignmentOptions.Center;
            label.margin = Vector4.zero;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }

        static void Refine(SkillTreeView v)
        {
            var surface = v.transform.Find("Surface");
            QuietFrame(surface);
            v.branchIcons[7] = GeneratedSprite("Gosha");
            foreach (var key in new[]{v.previousColumn, v.nextColumn, v.zoomIn, v.zoomOut, v.centerGraph, v.backButton, v.hubBack})
                QuietKey(key);
            if (!v.hubPage.TryGetComponent(out v.hubContent))
                v.hubContent = v.hubPage.gameObject.AddComponent<CanvasGroup>();
            if (!v.branchPage.TryGetComponent(out v.branchContent))
                v.branchContent = v.branchPage.gameObject.AddComponent<CanvasGroup>();
            if (!v.pageSweep)
            {
                var sweep = Node(surface, "Page transition light", new Vector2(0, -50), new Vector2(1096, 584));
                v.pageSweep = sweep.gameObject.AddComponent<SkillScreenSweep>();
                v.pageSweep.raycastTarget = false;
                v.pageSweep.enabled = false;
            }
            if (!v.pageSweep.TryGetComponent<CanvasRenderer>(out _))
                v.pageSweep.gameObject.AddComponent<CanvasRenderer>();
            v.personalAccent=Hex("C4777B"); v.teamAccent=Hex("69B4CE"); v.technologyAccent=Hex("B18ACD");
            v.transitionSeconds = .24f;
            Place(v.graphViewport,0,-66,1128,532);
            v.openingZoom = 1.02f;
            v.columnSpacing=430; v.rowSpacing=250; v.firstPerkHeight=-148;
            v.capstonePosition=new Vector2(0,-2660);
            v.openingPan = new Vector2(0, 30);
            v.wires.width=1.4f; v.wires.halo=.13f;
            var guide=v.branchPage.Find("Graph controls").GetComponent<TMP_Text>();
            guide.text="Удерживать ЛКМ — изучить     ·     Тянуть — сдвиг";
            FitLabel(guide,630,35,16,20);
            foreach(var c in v.categories)
            {
                c.focusGlow = c.transform.Find("Category glow").GetComponent<Image>();
                Place(c.focusGlow, 0, 3, 141, 103);
                Place(c.icon,0,22,55,55); Place(c.caption,0,-27,151,46);
                FitWrapped(c.caption,151,46,15,20);
                if(!c.tentacle.TryGetComponent<TentacleInk>(out _)) c.tentacle.gameObject.AddComponent<TentacleInk>();
            }
            var mouth=v.hubPage.Find("Central mouth");
            var rim=mouth.Find("Rim").GetComponent<Image>();
            rim.sprite=GeneratedSprite("MawOutline"); rim.color=Hex("C3D2CF");
            Place(mouth.Find("Kraken"), 0, 19, 57, 57);
            Place(v.hubTitle, 0, -20, 112, 31);
            FitWrapped(v.hubTitle, 112, 31, 11, 17);
            var glow=mouth.Find("Glow").GetComponent<Image>(); glow.color=new Color(.70f,.87f,.82f,.16f);
            StyleProgression(v);
        }

        static void Refine(UiFishTileView t)
        {
            t.background.color=Hex("102528");
            t.selectionFill.color=new Color(.47f,.71f,.65f,.055f);
            t.background.transform.Find("Stock rule").gameObject.SetActive(false);
            var target=t.button.GetComponent<InstrumentTarget>();
            target.art=t.icon; target.label=t.caption;
            target.frame.stroke=.95f; target.frame.fill=.02f; target.frame.halo=1.6f;
            target.frame.color=Hex("567977");
            t.count.fontWeight=FontWeight.Medium;
            t.count.color=Hex("E6F3EF");
            Place(t.icon,0,25,175,96); Place(t.caption,0,-34,220,27);
            FitLabel(t.caption,220,27,15,20);
            Place(t.count,0,-67,212,37); FitLabel(t.count,212,37,21,30);
            StyleCatalogTile(t);
        }

        static void Refine(TerminalView v)
        {
            QuietFrame(v.transform.Find("Surface"));
            foreach (var key in new[]{v.backButton, v.decrement, v.increment, v.selectAll}) QuietKey(key);
            if (!v.catalogPage.TryGetComponent(out v.catalogInk)) v.catalogInk = v.catalogPage.gameObject.AddComponent<CanvasGroup>();
            if (!v.cardPage.TryGetComponent(out v.detailInk)) v.detailInk = v.cardPage.gameObject.AddComponent<CanvasGroup>();
            // A diffuse pool separates the specimen from the table without framing the illustration.
            var art = v.cardIcon.rectTransform;
            var light = art.parent.Find("Specimen light");
            if (!light)
                light = Image(art.parent, "Specimen light", Sprite("SoftGlow"), Color.white, art.anchoredPosition, art.sizeDelta).transform;
            var specimen = light.GetComponent<Image>();
            specimen.color = new Color(.40f,.69f,.64f,.13f);
            specimen.raycastTarget = false;
            light.SetSiblingIndex(0);
            foreach (var header in v.catalogMaterials)
                if (header.transform.Find("Column rule") is Transform rule)
                    rule.GetComponent<Image>().color = new Color(.42f,.60f,.58f,.24f);
            Place(v.catalogScroll,0,-58,1130,618);
            var grid = v.gridContent.GetComponent<GridLayoutGroup>();
            grid.spacing = new Vector2(14,14);
            grid.padding = new RectOffset(6,6,6,6);
            v.compactTile=new Vector2(261,182); v.featuredTile=new Vector2(262,182);
            v.dispatchHint.gameObject.SetActive(false);
            Place(v.selectedValue,195,206,440,65);
            Place(v.availableValue,195,154,440,34);
            int i=0;
            foreach(var tab in new[]{v.sendFeed,v.sendProcess})
            {
                Place(tab,i++==0?44:338,112,278,45);
                Place(tab.transform.Find("Destination"),-112,0,26,26);
                var label=tab.GetComponentInChildren<TMP_Text>(); Place(label,15,0,237,39);
                FitLabel(label,237,39,15,21);
                tab.targetGraphic.color=Hex("192B2D");
                var target=tab.GetComponent<InstrumentTarget>();
                if(target && target.frame) { target.frame.stroke=1; target.frame.halo=1.7f; target.frame.fill=.026f; }
            }
            Place(v.decrement,-104,55,59,47); Place(v.quantitySlider,135,55,402,46);
            Place(v.increment,373,55,59,47); Place(v.selectAll,469,55,99,47);
            for(int row=0;row<v.rowCaptions.Length;row++)
            {
                float y=-67-57*row;
                Place(v.rowCaptions[row],-259,y,354,45); Place(v.rowIcons[row],-482,y,30,30);
                Place(v.perOne[row],120,y,224,45); Place(v.perSelection[row],399,y,256,45);
                if(row>0) Place(v.cardPage.Find("Rule "+row),0,y+28,1050,1);
            }
            ArtDirectFishCard(v);
            StyleCatalog(v);
        }

        static void Refine(HudView hud)
        {
            var v=hud.instruments;
            foreach(var fill in new[]{v.healthBar,v.oxygenBar})
            {
                var track=(RectTransform)fill.transform.parent;
                Place(track,-42,0,182,7);
                var value=fill==v.healthBar?v.healthValue:v.oxygenValue;
                Place(value,96,0,78,32);
                var trackImage=track.GetComponent<Image>();
                trackImage.sprite=Sprite("RoundedSurface"); trackImage.type=UnityEngine.UI.Image.Type.Sliced;
                trackImage.pixelsPerUnitMultiplier=12;
            }
            foreach(var slot in v.slots)
            {
                slot.icon.rectTransform.sizeDelta=Vector2.one*46;
                slot.rim.pixelsPerUnitMultiplier=2.2f;
                slot.selectionFrame.stroke=1.15f; slot.selectionFrame.fill=.035f; slot.selectionFrame.halo=2;
                var glow=slot.icon.GetComponent<Shadow>() ?? slot.icon.gameObject.AddComponent<Shadow>();
                glow.effectColor=new Color(.84f,.94f,.91f,.20f); glow.effectDistance=new Vector2(.8f,-.8f);
            }
            var min=v.normalFeeding.Find("MIN label").GetComponent<TMP_Text>();
            min.text="Кормление"; Place(min,-64,21,133,31);
            v.normalFeeding.Find("MAX label").gameObject.SetActive(false);
            Place(v.minimum,-67,-12,110,38); Place(v.maximum,24,-12,94,38);
            v.minimum.alignment=v.maximum.alignment=TextAlignmentOptions.Center;
            foreach (var value in new[]{v.healthValue,v.oxygenValue,v.minimum,v.maximum})
            {
                if (!value.TryGetComponent<Shadow>(out var shadow)) shadow=value.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(.015f,.046f,.05f,.75f);
                shadow.effectDistance = new Vector2(.8f,-1.2f);
            }
            hud.reel.screenOffset = Vector2.zero;
            hud.reel.tensionArc.easy=Hex("9ACAA8"); hud.reel.tensionArc.loaded=Hex("E6CE91");
            hud.reel.tensionArc.critical=Hex("D88789"); hud.reel.staminaArc.stamina=Hex("D7E5DF");
        }
    }
}
