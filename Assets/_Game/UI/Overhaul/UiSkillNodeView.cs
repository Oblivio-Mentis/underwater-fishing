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
        void Awake() => CardSize = ((RectTransform)transform).sizeDelta;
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
            icon.rectTransform.anchoredPosition=Vector2.Lerp(new Vector2(-110,5),new Vector2(-127,54),amount);
            icon.rectTransform.localScale=Vector3.one*Mathf.Lerp(1.48f,1,amount);
            caption.rectTransform.anchoredPosition=Vector2.Lerp(new Vector2(43,6),new Vector2(32,54),amount);
            caption.rectTransform.localScale=Vector3.one*Mathf.Lerp(1.15f,1,amount);
            if (!rankLabel) return;
            rankLabel.rectTransform.anchoredPosition=Vector2.Lerp(new Vector2(43,-55),new Vector2(26,83),amount);
            rankLabel.rectTransform.localScale=Vector3.one*Mathf.Lerp(1.38f,1,amount);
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
