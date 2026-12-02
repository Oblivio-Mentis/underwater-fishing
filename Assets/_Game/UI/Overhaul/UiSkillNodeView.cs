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
            if (revealGroup) revealGroup.alpha = 1;
        }
        public Action Purchase { set => button.Purchase = value; }
    }
}
