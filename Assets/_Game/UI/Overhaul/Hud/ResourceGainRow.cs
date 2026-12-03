using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class ResourceGainRow : MonoBehaviour
    {
        public Image icon;
        public TMP_Text amount;
        public CanvasGroup opacity;
        public Color gainColor = new Color32(167, 229, 198, 255);
        public RectTransform Root => (RectTransform)transform;
        float requiredWidth;
        string widthSample;

        double displayed, peakRate;
        int target, lastDisplayed, lastRemaining;
        float previewLeft, elapsed, settled, entrance;
        internal float EntranceOffset => 9f * (1f - entrance);
        bool food;
        string gainPrefix;

        internal void Initialize(Sprite sprite, bool isFood)
        {
            icon.sprite = sprite;
            food = isFood;
            gainPrefix = "  <color=#" + ColorUtility.ToHtmlStringRGB(gainColor) + ">+";
        }

        internal void Apply(int before, int after, float preview, float transfer)
        {
            bool active = gameObject.activeSelf;
            if (after < before)
            {
                if (!active) return;
                // Spending is immediate. Preserve only the untransferred gain still owned.
                displayed = Math.Max(0, displayed - (before - after));
                target = after;
                Draw();
                return;
            }

            bool freshTransfer = !active || displayed >= target || target != before;
            if (freshTransfer)
            {
                displayed = before;
                elapsed = 0;
                previewLeft = preview;
                peakRate = 0;
                requiredWidth = 0;
            }
            target = after;
            settled = 0;
            int remaining = target - (int)displayed;
            // Keep the ramp when more of the same resource arrives mid-transfer.
            peakRate = Math.Max(peakRate, remaining * 1.65 / Math.Max(.05, transfer));
            if (!active)
            {
                entrance = opacity.alpha = 0;
                gameObject.SetActive(true);
            }
            widthSample = WidthSample(after) + gainPrefix + WidthSample(remaining) + "</color>";
            lastDisplayed = lastRemaining = -1;
            Draw();
        }

        // A gain can arrive while a menu hides the canvas. Measure only after the
        // text has entered the active hierarchy and TextMeshPro has initialized it.
        internal float MeasureWidth()
        {
            if (widthSample == null) return requiredWidth;
            float chrome = Root.rect.width - amount.rectTransform.rect.width;
            requiredWidth = Mathf.Max(requiredWidth, Mathf.Ceil(amount.GetPreferredValues(widthSample).x + chrome + 3));
            widthSample = null;
            return requiredWidth;
        }

        string WidthSample(int value) => food
            ? UiNumber.Integer(value / TeamProgress.FoodScale) + ",99" : Format(value);

        internal void Advance(float dt, bool reduceMotion, float hold, float fade)
        {
            if (entrance < 1f)
            {
                entrance = reduceMotion ? 1f : Mathf.MoveTowards(entrance, 1f, dt / fade);
                opacity.alpha = Mathf.SmoothStep(0f, 1f, entrance);
            }
            else if (settled == 0) opacity.alpha = 1f;
            if (previewLeft > 0)
            {
                previewLeft -= dt;
                return;
            }
            if (displayed < target)
            {
                elapsed += dt;
                double ramp = .25 + .75 * Mathf.Clamp01(elapsed / .45f);
                displayed = reduceMotion ? target : Math.Min(target, displayed + peakRate * ramp * dt);
                Draw();
                return;
            }
            settled += dt;
            if (settled <= hold) return;
            if (reduceMotion || settled >= hold + fade) gameObject.SetActive(false);
            else opacity.alpha = 1f - Mathf.SmoothStep(0f, 1f, (settled - hold) / fade);
        }

        string Format(int value) => food ? TeamProgress.FoodText(value) : UiNumber.Integer(value);

        void Draw()
        {
            int balance = (int)displayed;
            int remaining = target - balance;
            if (balance == lastDisplayed && remaining == lastRemaining) return;
            lastDisplayed = balance;
            lastRemaining = remaining;
            amount.text = remaining > 0
                ? Format(balance) + gainPrefix + Format(remaining) + "</color>"
                : Format(balance);
        }
    }
}
