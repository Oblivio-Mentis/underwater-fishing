using TMPro;
using UnityEngine;

namespace Raid.UI
{
    public sealed class ProcessingReceiptHud : UiView
    {
        const float HoldSeconds = 5f;
        public CanvasGroup fade;
        public RectTransform panel;
        public TMP_Text title;
        public UiReceiptRowView[] rows;
        public UiSoundFeedback sound;
        RaidWorld world;
        MaterialCost previous, current;
        bool salvage;
        float displayedAt, updatedAt;

        internal bool Visible => gameObject.activeInHierarchy && fade.alpha > .1f;

        internal void Tick(RaidWorld source, bool connected)
        {
            if (world != source)
            {
                if (world != null) world.ProcessingFinished -= Credit;
                world = source;
                if (world != null) world.ProcessingFinished += Credit;
                Active(this, false);
            }
            if (!gameObject.activeSelf) return;
            float now = Time.unscaledTime;
            float sinceUpdate = now - updatedAt;
            if (!connected || sinceUpdate >= HoldSeconds)
            {
                Active(this, false);
                return;
            }
            float appear = Mathf.SmoothStep(0, 1, (now - displayedAt) / .28f);
            float advance = App.Settings.reduceInterfaceMotion ? 1 : Mathf.SmoothStep(0, 1, sinceUpdate / .55f);
            fade.alpha = UiInputGate.MonitorLook ? 0 : appear * Mathf.Clamp01((HoldSeconds - sinceUpdate) / .52f);
            panel.anchoredPosition = new Vector2(-42 + 36 * (1 - appear), -125);
            for (int i = 0; i < rows.Length; i++)
            {
                if (!rows[i].gameObject.activeSelf) continue;
                int from = rows[i].startBalance;
                int to = MaterialStrip.Amount(current, i);
                int value = (int)System.Math.Round(from + (to - from) * (double)advance);
                if (rows[i].shownBalance != value) RenderBalance(i, value, to);
            }
        }

        void RenderBalance(int index, int value, int total)
        {
            rows[index].shownBalance = value;
            Set(rows[index].balance, UiNumber.Integer(value));
            Set(rows[index].addition, value < total ? "+" + UiNumber.Integer(total - value) + " г" : "");
        }

        void Credit(MaterialCost yield, MaterialCost before, MaterialCost after, bool fromSalvage)
        {
            if (yield.IsEmpty) return;
            float now = Time.unscaledTime;
            bool merge = gameObject.activeSelf && fromSalvage == salvage && before.Equals(current) && now - updatedAt < HoldSeconds - .52f;
            if (!merge)
            {
                displayedAt = now;
                previous = before;
            }
            current = after;
            updatedAt = now;
            salvage = fromSalvage;
            Set(title, fromSalvage ? "ПОДНЯТЫЙ ГРУЗ · КАЗНА" : "ПЕРЕРАБОТКА · КАЗНА");
            int visible = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                int delta = MaterialStrip.Amount(current, i) - MaterialStrip.Amount(previous, i);
                bool wasVisible = merge && rows[i].gameObject.activeSelf;
                Active(rows[i], delta > 0);
                if (delta <= 0) continue;
                rows[i].startBalance = wasVisible ? rows[i].shownBalance : MaterialStrip.Amount(before, i);
                RenderBalance(i, rows[i].startBalance, MaterialStrip.Amount(after, i));
                visible++;
            }
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 79 + visible * 37);
            Active(this, visible > 0);
            if (visible > 0) sound?.PlayNotification();
        }

        internal void Dispose()
        {
            if (world != null) world.ProcessingFinished -= Credit;
            world = null;
        }
    }
}
