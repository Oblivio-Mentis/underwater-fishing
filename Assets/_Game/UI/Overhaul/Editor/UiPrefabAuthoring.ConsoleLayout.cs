using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        static void ConsoleLayout(TerminalView v)
        {
            Place(v.quantitySlider,135,85,402,60);
            Place(v.decrement,-104,85,59,57);
            Place(v.increment,373,85,59,57);
            Place(v.selectAll,469,85,99,57);
            Place(v.backButton,-482,325,124,56);
            var label=v.backButton.GetComponentInChildren<TMP_Text>();
            label.text="‹ Назад";
            FitLabel(label,112,45,19,24);
            v.backButton.gameObject.AddComponent<InstrumentTarget>().frame=Frame(v.backButton,Cyan,false,.18f);
            Place(v.cardMaterials[0],-307,325,221,90);
            Refine(v);
        }

        static void ConsoleLayout(SkillTreeView v)
        {
            v.columnSpacing=345; v.rowSpacing=208;
            v.rootHeight=154; v.componentHeight=38; v.firstPerkHeight=-130;
            v.openingZoom=1.07f; v.openingPan=new Vector2(0,-29);
            v.capstonePosition=new Vector2(0,-2180);
            var legacy=v.branchPage.Find("Selected upgrade");
            if (legacy) Object.DestroyImmediate(legacy.gameObject);
            var guide=v.branchPage.Find("Graph controls").GetComponent<TMP_Text>();
            guide.text="Наведите на навык и удерживайте ЛКМ";
            guide.fontSize=19;
            var mouth=(RectTransform)v.hubPage.Find("Central mouth");
            mouth.sizeDelta=new Vector2(196,196);
            foreach(var category in v.categories)
            {
                var point=(RectTransform)category.transform;
                var radial=point.anchoredPosition-mouth.anchoredPosition;
                var dir=radial.normalized;
                var rotation=Quaternion.Euler(0,0,Mathf.Atan2(-dir.x,dir.y)*Mathf.Rad2Deg);
                var arm=category.tentacle;
                arm.sprite=GeneratedSprite("TentacleCrown");
                arm.preserveAspect=false;
                arm.type=UnityEngine.UI.Image.Type.Sliced;
                arm.rectTransform.pivot=new Vector2(.5f,0);
                arm.rectTransform.anchoredPosition=-dir*(radial.magnitude-79);
                arm.rectTransform.sizeDelta=new Vector2(158,radial.magnitude+5);
                arm.rectTransform.localRotation=rotation;
                category.crown=arm;
                Place(category.button,0,0,157,140);
                category.rim.enabled=false;
                category.button.GetComponent<InstrumentTarget>().art=category.icon;
                Place(category.icon,0,18,45,45);
                Place(category.caption,0,-18,119,35);
                FitLabel(category.caption,119,35,13,20);
                category.icon.transform.SetAsLastSibling(); category.caption.transform.SetAsLastSibling();
            }
            mouth.SetAsLastSibling();
            var glow=v.transform.Find("Surface/Screen glow");
            if (glow) glow.gameObject.SetActive(false);
            Refine(v);
        }

        static void ConsoleLayout(UiSkillNodeView v)
        {
            ((RectTransform)v.transform).sizeDelta=new Vector2(319,194);
            v.structuralSize=new Vector2(205,83);
            Place(v.structuralIcon,-66,0,42,42);
            Place(v.structuralCaption,20,0,139,62);
            FitLabel(v.structuralCaption,139,62,15,23);
            v.structuralCaption.textWrappingMode=TextWrappingModes.Normal;
            Place(v.icon,-127,67,34,34);
            Place(v.caption,18,66,250,51);
            FitLabel(v.caption,250,51,17,26);
            v.caption.textWrappingMode=TextWrappingModes.Normal;
            Place(v.effect,0,3,287,74);
            FitLabel(v.effect,287,74,14,20);
            v.effect.textWrappingMode=TextWrappingModes.Normal;
            v.effect.overflowMode=TextOverflowModes.Ellipsis;
            for(int i=0;i<v.costs.Length;i++)
                Place(v.costs[i].transform.parent,i%2==0?-72:72,-50-i/2*24,123,24);
            Image(v,"Cost divider",null,new Color(.35f,.57f,.55f,.52f),new Vector2(0,-34),new Vector2(277,1)).preserveAspect=false;
            var charge=Image(v,"Learning progress",Sprite("RoundedSurface"),Cyan,new Vector2(0,-89),new Vector2(289,6));
            charge.type=UnityEngine.UI.Image.Type.Filled; charge.fillMethod=UnityEngine.UI.Image.FillMethod.Horizontal;
            charge.preserveAspect=false; charge.enabled=false;
            v.button.charge=charge;
            Refine(v);
        }

        static void LayoutFishingArc(HudView hud)
        {
            var reel=hud.reel;
            reel.Root.SetParent(hud.reticle.transform.parent,false);
            reel.Root.anchorMin=reel.Root.anchorMax=reel.Root.pivot=new Vector2(.5f,.5f);
            reel.Root.anchoredPosition=reel.screenOffset=Vector2.zero;
            var tension=reel.tensionArc;
            tension.radius=76; tension.thickness=10;
            tension.thinEnd=.27f; tension.loadExpansion=1.6f;
            tension.easy=Hex("32F68C"); tension.loaded=Hex("FFDC34"); tension.critical=Hex("FF3846");
            var stamina=reel.staminaArc;
            stamina.radius=58; stamina.thickness=5.5f; stamina.stamina=Hex("12BAFF");
            foreach(var arc in new[]{tension,stamina})
            {
                arc.startAngle=180; arc.endAngle=90;
                arc.track=new Color(.009f,.041f,.062f,.91f);
                arc.SetVerticesDirty();
            }
        }

        static void ConsoleLayout(HudView hud)
        {
            var v=hud.instruments;
            foreach(var slot in v.slots)
            {
                Place(slot.key,-18,19,18,16);
                Place(slot.amount,6,-18,39,16);
                FitLabel(slot.amount,39,16,10,14);
                slot.icon.rectTransform.sizeDelta=Vector2.one*38;
                slot.selectionFrame.transform.SetAsFirstSibling();
            }
            LayoutFishingArc(hud);
            var dial=v.radarDial;
            v.navigation.sizeDelta=new Vector2(247,260);
            v.navigation.anchoredPosition=new Vector2(-14,10);
            Place(dial,0,4,220,220);
            Place(v.depth,0,-119,184,30);
            v.navigation.Find("Shade").gameObject.SetActive(false);
            var face=dial.GetComponent<Image>();
            var overlay=Image(dial,"Bearing grid",face.sprite,new Color(.73f,.90f,.86f,.39f),Vector2.zero,new Vector2(218,218));
            overlay.gameObject.SetActive(false); face.enabled=false;
            dial.Find("Phosphor rim").gameObject.SetActive(false);
            var map=Full(dial,"Live bathymetry");
            map.sizeDelta=-Vector2.one*12;
            map.SetAsFirstSibling();
            v.chart=map.gameObject.AddComponent<SonarChart>(); v.chart.raycastTarget=false;
            v.chart.material=Resources.Load<Material>("UiOverhaul/SonarRelief");
            Text(dial,"Own heading","▲",17,TextColor,Vector2.zero,new Vector2(24,25),TextAlignmentOptions.Center);
            v.predators=new Image[32];
            for(int i=0;i<v.predators.Length;i++)
            {
                v.predators[i]=Image(dial,"Predator "+i,Sprite("Disc"),Hex("FFA55F"),Vector2.zero,new Vector2(6,6));
                v.predators[i].enabled=false;
            }
            v.submarine.rectTransform.sizeDelta=new Vector2(21,17);
            Refine(hud);
        }
    }
}
