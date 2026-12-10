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
        public Color lossColor = new Color32(246, 147, 132, 255);
        public RectTransform Root => (RectTransform)transform;
        float requiredWidth;
        string widthSample;

        double displayed, peakRate;
        int target, lastDisplayed, lastRemaining;
        float previewLeft, elapsed, settled, entrance;
        internal float EntranceOffset => 9f * (1f - entrance);
        bool food, loss;
        string deltaPrefix;

        internal void Initialize(Sprite sprite, bool isFood, bool isLoss)
        {
            icon.sprite = sprite;
            food = isFood;
            loss = isLoss;
            deltaPrefix = "  <color=#" + ColorUtility.ToHtmlStringRGB(loss ? lossColor : Color.white) + (loss ? ">−" : ">+");
        }

        internal void Apply(int current, int amountToAnimate, float preview, float transfer)
        {
            bool active = gameObject.activeSelf;
            if (!active && amountToAnimate == 0) return;
            double pending = active ? Math.Abs(displayed - target) : 0;
            if (amountToAnimate > 0)
            {
                if (pending == 0)
                {
                    elapsed = 0;
                    previewLeft = preview;
                    peakRate = 0;
                    requiredWidth = 0;
                }
                pending += amountToAnimate;
                peakRate = Math.Max(peakRate, pending * 1.65 / Math.Max(.05, transfer));
                settled = 0;
            }
            // Rebase the unfinished transfer on the authoritative balance. Deposits,
            // feeding and processing can change it while a loss is still visible.
            target = current;
            displayed = loss ? current + pending : Math.Max(0, current - pending);
            if (!active)
            {
                entrance = opacity.alpha = 0;
                gameObject.SetActive(true);
            }
            int balance = DisplayBalance;
            widthSample = WidthSample(Math.Max(balance, current)) + deltaPrefix + WidthSample(Math.Abs(current - balance)) + "</color>";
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
            if (displayed != target)
            {
                elapsed += dt;
                double ramp = .25 + .75 * Mathf.Clamp01(elapsed / .45f);
                double step = peakRate * ramp * dt;
                double remaining = target - displayed;
                displayed += reduceMotion ? remaining : Math.Sign(remaining) * Math.Min(Math.Abs(remaining), step);
                Draw();
                return;
            }
            settled += dt;
            if (settled <= hold) return;
            if (reduceMotion || settled >= hold + fade) gameObject.SetActive(false);
            else opacity.alpha = 1f - Mathf.SmoothStep(0f, 1f, (settled - hold) / fade);
        }

        string Format(int value) => food ? TeamProgress.FoodText(value) : UiNumber.Integer(value);
        int DisplayBalance => loss ? (int)Math.Ceiling(displayed) : (int)displayed;

        void Draw()
        {
            int balance = DisplayBalance;
            int remaining = Math.Abs(target - balance);
            if (balance == lastDisplayed && remaining == lastRemaining) return;
            lastDisplayed = balance;
            lastRemaining = remaining;
            amount.text = remaining > 0
                ? Format(balance) + deltaPrefix + Format(remaining) + "</color>"
                : Format(balance);
        }
    }
}
