using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed partial class DiveInstruments
    {
        static readonly Color Pearl = new(.89f,.945f,.925f);
        static readonly Color Quiet = new(.74f,.81f,.80f);
        static readonly Sprite[] dialMarks = new Sprite[13];
        HudCrewIndicator[] indicators;
        RectTransform cycle;
        Image healthTrail, healing;
        float healingStart,healingUntil;
        Canvas hudCanvas;
        float trailUntil;
        int previousStock=-1,previousMinimum=-1,previousDepth=int.MinValue;
        long previousFood=-1;
        int previousRequirement=-1;
        int previousHealth=-1,previousAir=-1,previousPressure=-1;
        static readonly string[] Percentages=MakePercentages();
        static string[] MakePercentages()
        {
            var values=new string[101];
            for(int i=0;i<values.Length;i++) values[i]=i+"%";
            return values;
        }

        internal static Sprite ReservoirFishIcon => DialMark(6);

        static Sprite DialMark(int cell)
        {
            if(dialMarks[cell])return dialMarks[cell];
            var tex=Resources.Load<Texture2D>("UiOverhaul/DiveHudMarks");
            if(!tex)return null;
            float cellWidth=(float)tex.width/dialMarks.Length;
            for(int i=0;i<dialMarks.Length;i++)
                dialMarks[i]=Sprite.Create(tex,new Rect(i*cellWidth,0,cellWidth,tex.height),Center,100,0,SpriteMeshType.FullRect);
            return dialMarks[cell];
        }
        static void At(RectTransform rect,Vector2 anchor,Vector2 pivot,float x,float y,float width,float height)
            => UiKit.Place(rect,anchor,pivot,new Vector2(x,y),new Vector2(width,height));
        static void Type(TMP_Text label,float size,FontWeight weight,TextAlignmentOptions alignment,Color ink)
        {
            label.fontSize=size;
            label.fontWeight=weight;
            label.enableAutoSizing=false;
            label.alignment=alignment;
            label.color=ink;
            label.textWrappingMode=TextWrappingModes.NoWrap;
        }

        sealed class VitalAlarm
        {
            public Canvas Layer;
            public CanvasGroup Group;
            public Image Icon, Halo;
            public float Strength;
        }
        readonly VitalAlarm[] alarms = new VitalAlarm[2];

        void Awake()
        {
            hudCanvas=GetComponentInParent<Canvas>();
            cycle=(RectTransform)normalFeeding.parent;
            if (!cycle.TryGetComponent(out cycleOpacity)) cycleOpacity=cycle.gameObject.AddComponent<CanvasGroup>();
            // The canvas can be enabled before the first replicated player state arrives.
            // Keep the permanent instruments hidden until their first authoritative refresh.
            if (!vitals.TryGetComponent(out vitalOpacity)) vitalOpacity=vitals.gameObject.AddComponent<CanvasGroup>();
            vitalOpacity.alpha=crewGroup.alpha=0;
            Active(navigation,false);
            ApplyCycleOpacity();
            var crew=(RectTransform)crewGroup.transform;
            At(crew,Vector2.up,Vector2.up,36,-24,CrewPanelWidth,crewRows.Length*CrewRowStride);
            var oldLayout=crew.GetComponent<LayoutGroup>();
            if(oldLayout)oldLayout.enabled=false;
            indicators=new HudCrewIndicator[crewRows.Length];
            for(int i=0;i<crewRows.Length;i++)
            {
                var row=crewRows[i];
                At((RectTransform)row.transform,Vector2.up,Vector2.up,0,-i*CrewRowStride,305,92);
                row.transform.localScale=Vector3.one*crewRowScale;
                indicators[i]=row.gameObject.AddComponent<HudCrewIndicator>();
                indicators[i].Initialize(row,DialMark(3));
                row.gameObject.SetActive(false);
            }
            crew.Find("Shade").gameObject.SetActive(false);
            At(vitals,Vector2.zero,Vector2.zero,35,22,302,DiverMotor.PressureEnabled?108:72);
            SetGauge(healthBar,healthValue,0,DiverMotor.PressureEnabled?88:52);
            SetGauge(oxygenBar,oxygenValue,1,DiverMotor.PressureEnabled?54:18);
            SetGauge(pressureBar,pressureValue,2,20);
            healthTrail=Instantiate(healthBar,healthBar.transform.parent);
            healthTrail.name="Recent health change";
            healthTrail.transform.SetSiblingIndex(healthBar.transform.GetSiblingIndex());
            healthTrail.color=new Color(.79f,.68f,.63f,.60f);
            healthTrail.raycastTarget=false;
            healing=Instantiate(healthBar,healthBar.transform.parent);
            healing.name="Recovered health";
            healing.type=Image.Type.Simple;
            healing.raycastTarget=false; healing.enabled=false;
            healing.rectTransform.offsetMin=healing.rectTransform.offsetMax=Vector2.zero;
            vitals.Find("Shade").GetComponent<Image>().color=new Color(1,1,1,.46f);

            At(hotbar,new Vector2(.5f,0),new Vector2(.5f,0),0,23,800,72);
            var layout=hotbar.GetComponent<HorizontalLayoutGroup>();
            layout.spacing=8;
            foreach(var slot in slots)slot.Style();
            At(navigation,Vector2.right,Vector2.right,-32,18,278,300);
            At(radarDial,Center,Center,0,12,270,270);
            if(radarDial.Find("Own heading") is Transform heading)
            {
                var arrow=heading.GetComponent<Image>() ?? heading.gameObject.AddComponent<Image>();
                arrow.sprite=DiverMark(true); arrow.color=new Color32(236,244,244,255);
                arrow.raycastTarget=false; arrow.preserveAspect=true;
                At(arrow.rectTransform,Center,Center,0,0,24,25);
                submarine.transform.SetAsLastSibling();
                arrow.transform.SetAsLastSibling();
            }
            At(depth.rectTransform,Center,Center,0,-136,236,28);
            Type(depth,21,FontWeight.SemiBold,TextAlignmentOptions.Center,Pearl);
            foreach(var label in cardinals)Type(label,18,FontWeight.Medium,TextAlignmentOptions.Center,Pearl);
            At(cycle,Vector2.one,Vector2.one,-36,-23,250,138);
            At(normalFeeding,Vector2.one,Vector2.one,0,0,210,65);
            feedingGoal=normalFeeding.Find("MIN label").GetComponent<TMP_Text>();
            At(feedingGoal.rectTransform,Vector2.one,Vector2.one,0,2,202,34);
            feedingGoal.margin=Vector4.zero;
            feedingGoal.overflowMode=TextOverflowModes.Overflow;
            Type(feedingGoal,20,FontWeight.Medium,TextAlignmentOptions.MidlineRight,Quiet);
            Type(foodReserve,21,FontWeight.SemiBold,TextAlignmentOptions.MidlineLeft,Pearl);
            foodReserve.enableAutoSizing=true;
            foodReserve.fontSizeMin=16; foodReserve.fontSizeMax=21;
            At(minimum.rectTransform,Vector2.one,Vector2.one,0,-25,124,35);
            Active(maximum, false);
            Type(minimum,27,FontWeight.SemiBold,TextAlignmentOptions.MidlineRight,Pearl);
            minimum.overflowMode = TextOverflowModes.Overflow;
            At(stock.rectTransform,Vector2.one,Vector2.one,0,-69,82,30);
            At(stockIcon.rectTransform,Vector2.one,Vector2.one,-85,-68,34,30);
            Type(stock,21,FontWeight.SemiBold,TextAlignmentOptions.MidlineLeft,Pearl);
            stock.enableAutoSizing=true;
            stock.fontSizeMin=16; stock.fontSizeMax=21;
            stockIcon.sprite=ReservoirFishIcon;
            stockIcon.color=Quiet;
            At(urgentFeeding,Vector2.one,Vector2.one,0,0,232,64);
            At(urgentCaption.rectTransform,Vector2.one,Vector2.one,0,2,225,34);
            Type(urgentCaption,20,FontWeight.Bold,TextAlignmentOptions.MidlineRight,UiTheme.Amber);
            At(urgentValue.rectTransform,Vector2.one,Vector2.one,0,-23,139,47);
            Type(urgentValue,31,FontWeight.Bold,TextAlignmentOptions.MidlineRight,UiTheme.Amber);
            urgentCaption.overflowMode=urgentValue.overflowMode=TextOverflowModes.Overflow;
            At(urgentIcon.rectTransform,Vector2.one,Vector2.one,-123,-32,26,26);
            var cycleShade=cycle.Find("Shade").GetComponent<Image>();
            cycleShade.gameObject.SetActive(true);
            cycleShade.raycastTarget=false;
            cycleShade.color=Color.white;
            At(cycleShade.rectTransform,Vector2.one,Center,7,-24,650,430);
            cycleShade.transform.SetAsFirstSibling();
            // The wave presentation keeps its authored dimensions when its compact parent changes.
            InitializeDefenseReadout();
        }

        void SetGauge(Image fill,TMP_Text value,int cell,float y)
        {
            var track=fill.transform.parent.GetComponent<Image>();
            var row=(RectTransform)track.transform.parent;
            At(row,Vector2.zero,Vector2.zero,0,y-18,302,36);
            var icon=row.Find("Icon").GetComponent<Image>();
            At(icon.rectTransform,Vector2.zero,Vector2.zero,0,3,31,31);
            icon.sprite=DialMark(cell);
            icon.preserveAspect=true;
            icon.color=Pearl;
            if (cell < 2)
            {
                var layer = row.gameObject.AddComponent<Canvas>();
                var group = row.gameObject.AddComponent<CanvasGroup>();
                group.interactable = group.blocksRaycasts = false;
                var halo = UiKit.Panel(row, "Critical glow", Color.clear);
                halo.sprite = vitals.Find("Shade").GetComponent<Image>().sprite;
                UiKit.Fill(halo.rectTransform, -4);
                halo.transform.SetAsFirstSibling();
                alarms[cell] = new VitalAlarm { Layer = layer, Group = group, Icon = icon, Halo = halo };
            }
            At(track.rectTransform,Vector2.zero,Vector2.zero,44,15,168,7);
            track.color=new Color(.28f,.38f,.37f,.72f);
            At(value.rectTransform,Vector2.zero,Vector2.zero,222,2,75,31);
            Type(value,23,FontWeight.SemiBold,TextAlignmentOptions.MidlineLeft,Pearl);
        }

        void LayoutCycleCounts()
        {
            float width = Mathf.Max(stock.GetPreferredValues(stock.text).x, foodReserve.GetPreferredValues(foodReserve.text).x);
            width = Mathf.Clamp(Mathf.Ceil(width) + 2f, 62f, 200f);
            stock.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            foodReserve.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            stockIcon.rectTransform.anchoredPosition = new Vector2(-width - 5, stockIcon.rectTransform.anchoredPosition.y);
            foodIcon.rectTransform.anchoredPosition = new Vector2(-width - 5, foodIcon.rectTransform.anchoredPosition.y);
        }

        static void Percentage(TMP_Text field,ref int previous,int value)
        {
            value=Mathf.Clamp(value,0,100);
            if(value==previous)return;
            previous=value;
            Set(field,Percentages[value]);
        }

        void ResetReadings()
        {
            previousFood=previousRequirement=-1;
            previousStock=previousMinimum=-1;
            cycleHadGoal=cycleWasSatisfied=false;
            previousHealth=previousAir=previousPressure=-1;
            previousDepth=int.MinValue;
            trailUntil=0;
        }
    }
}
