using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class SkillPurchaseButton : Button
    {
        public Action Purchase;
        public Image charge;
        public InstrumentFrame holdFrame;
        float flashAt, strength;
        public Func<bool> Eligible;
        public void ConfirmPurchase() => Flash(1f);
        void Flash(float amount) { strength=amount; flashAt=Time.unscaledTime; }
        void LateUpdate()
        {
            if (strength<=0) return;
            float light=strength*Mathf.Clamp01(1-(Time.unscaledTime-flashAt)/.22f);
            if (holdFrame) holdFrame.SetCharge(light);
            if (light<=0) strength=0;
        }
        public override void OnPointerDown(PointerEventData data)
        {
            base.OnPointerDown(data);
            if(data.button==PointerEventData.InputButton.Left && IsInteractable()) Flash(.45f);
        }
        public override void OnPointerClick(PointerEventData data)
        {
            if (data.button!=PointerEventData.InputButton.Left || data.dragging || !data.eligibleForClick ||
                !IsInteractable() || Eligible?.Invoke()==false) return;
            Purchase?.Invoke();
        }
        protected override void OnDisable()
        {
            strength=0;
            if(holdFrame)holdFrame.SetCharge(0);
            if(charge)charge.enabled=false;
            base.OnDisable();
        }
    }
}
