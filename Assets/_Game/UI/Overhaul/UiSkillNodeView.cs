using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace Raid.UI
{
    public sealed class UiSkillNodeView : MonoBehaviour
    {
        public SkillPurchaseButton button;
        public InstrumentFrame frame;
        public Image background, outline, icon;
        public Sprite structuralBackground, structuralOutline, cardBackground, cardOutline;
        public Vector2 structuralSize = new(148,148);
        internal Vector2 CardSize { get; private set; }
        public static readonly Vector2 FullCard = new(340,222);
        void Awake() { CardSize=FullCard; ApplyCardLayout(); }
        public void ApplyCardLayout()
        {
            var center=Vector2.one*.5f;
            void Place(RectTransform r,float x,float y,float w,float h) => UiKit.Place(r,center,center,new Vector2(x,y),new Vector2(w,h));
            ((RectTransform)transform).sizeDelta=FullCard;
            Place(icon.rectTransform,-132,72,38,38); icon.preserveAspect=true;
            Place(caption.rectTransform,24,71,258,64);
            caption.enableAutoSizing=true;
            caption.fontSizeMax=23;
            caption.fontSizeMin=18;
            caption.maxVisibleLines=2;
            caption.overflowMode=TextOverflowModes.Overflow;
            caption.textWrappingMode=TextWrappingModes.Normal;
            Place(effect.rectTransform,0,10,306,60); effect.enableAutoSizing=true;
            effect.fontSizeMin=18; effect.fontSizeMax=20;
            if (rankLabel) {Place(rankLabel.rectTransform,0,-89,306,21); rankLabel.fontSize=16;}
            if (metric) metric.gameObject.SetActive(false);
            if (transform.Find("Cost divider") is RectTransform rule) Place(rule,0,-28,306,1);
        }
        [Min(0)] public float iconCaptionInset = 54;
        public TMP_Text caption, effect, structuralCaption, rankLabel, metric;
        public SkillCardWash wash;
        public Image structuralIcon;
        public Image[] costIcons;
        public TMP_Text[] costs;
        [HideInInspector] public SkillId skill;
        [HideInInspector] public TechItem technology;
        [HideInInspector] public TechUpgrade upgrade;
        [HideInInspector] public int rank;
        public CanvasGroup revealGroup;
        CanvasRenderer divider;
        float previousDetail=-1;
        public CanvasGroup descriptionGroup;
        internal void Detail(float amount)
        {
            if(Mathf.Abs(amount-previousDetail)<.008f && amount!=0 && amount!=1 || previousDetail==amount)return;
            previousDetail=amount;
            if(descriptionGroup)descriptionGroup.alpha=amount;
            if(!divider)divider=transform.Find("Cost divider")?.GetComponent<CanvasRenderer>();
            if(divider)divider.SetAlpha(amount);
        }
        internal void Reveal(bool reducedMotion, float delay = 0)
        {
            if (!revealGroup || reducedMotion) return;
            revealGroup.alpha = .22f;
            revealAt = Time.unscaledTime + delay;
        }
        float revealAt;
        void LateUpdate()
        {
            if (!revealGroup || revealGroup.alpha >= 1) return;
            revealGroup.alpha = Mathf.Lerp(.22f, 1, Mathf.SmoothStep(0, 1, (Time.unscaledTime - revealAt) / .38f));
        }
        void OnDisable()
        {
            if (revealGroup) revealGroup.alpha = 1; previousDetail=-1;
        }
        public Action Purchase { set => button.Purchase = value; }
    }
}
