using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class SkillPurchaseButton : Button
    {
        public Action Purchase;
        [Min(.15f)] public float holdSeconds = .85f;
        public Image charge;
        public InstrumentFrame holdFrame;
        float started;
        bool holding;
        float visible, fadeFrom, fadeStarted;
        public Func<bool> Eligible;
        public void ConfirmPurchase()
        {
            if (!isActiveAndEnabled) return;
            holding=false;
            Paint(1);
            BeginFade();
        }
        void Paint(float value, float opacity = 1)
        {
            visible=value;
            if (holdFrame) holdFrame.SetCharge(value * opacity);
            if (!charge) return;
            charge.canvasRenderer.SetAlpha(opacity);
            charge.fillAmount=value;
            charge.enabled=value>.001f;
        }
        void BeginFade() { fadeFrom=visible; fadeStarted=Time.unscaledTime; }
        void LateUpdate()
        {
            if (holding || visible<=0) return;
            float remaining = 1 - Mathf.SmoothStep(0, 1, (Time.unscaledTime - fadeStarted) / .16f);
            Paint(fadeFrom * remaining, remaining);
        }
        public override void OnPointerDown(PointerEventData data)
        {
            base.OnPointerDown(data);
            if (!IsInteractable() || data.button != PointerEventData.InputButton.Left || Purchase == null || Eligible?.Invoke()==false) return;
            Paint(0);
            started = Time.unscaledTime;
            holding = true;
        }

        public override void OnPointerUp(PointerEventData data) { CancelHold(); base.OnPointerUp(data); }
        protected override void OnDisable() { holding=false; Paint(0); base.OnDisable(); }

        internal bool AdvanceHold()
        {
            if (!holding || !IsInteractable() || Eligible?.Invoke()==false) { CancelHold(); return false; }
            float t = Mathf.Clamp01((Time.unscaledTime-started)/holdSeconds);
            Paint(t);
            if (t < 1) return false;
            CancelHold();
            Purchase?.Invoke();
            return true;
        }

        internal void CancelHold()
        {
            if (!holding) return;
            holding = false;
            BeginFade();
        }
    }
}
