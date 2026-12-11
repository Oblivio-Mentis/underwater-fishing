using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    internal sealed class UiSystemNotice
    {
        const float Duration = 4.5f;
        readonly RectTransform surface, panel;
        readonly TMP_Text caption;
        readonly CanvasGroup fade;
        readonly Sprite shade;
        readonly Material ink;
        float expires;
        Rect lastSafeArea, lastSurface;
        Vector2Int lastScreen;
        bool lastInGame, layoutDirty;

        internal UiSystemNotice(Canvas canvas, Image backing, TMP_Text text)
        {
            surface = (RectTransform)canvas.transform;
            panel = backing.rectTransform;
            panel.SetParent(surface, false);
            fade = panel.gameObject.AddComponent<CanvasGroup>();
            fade.interactable = fade.blocksRaycasts = false;
            backing.raycastTarget = false;
            backing.color = Color.white;
            shade = TutorialCaptionStyle.ApplyBacking(backing);
            backing.enabled = shade != null;

            caption = text;
            caption.font = UiKit.Font;
            caption.color = Color.white;
            caption.richText = false;
            caption.enableAutoSizing = false;
            caption.fontSize = 26;
            caption.fontWeight = FontWeight.Medium;
            caption.alignment = TextAlignmentOptions.Center;
            caption.textWrappingMode = TextWrappingModes.Normal;
            caption.overflowMode = TextOverflowModes.Overflow;
            caption.raycastTarget = false;
            caption.margin = Vector4.zero;
            ink = TutorialCaptionStyle.ApplyInk(caption);
            Hide();
        }

        internal void Show(string message, bool inGame)
        {
            UiKit.Set(caption, message);
            bool alreadyVisible = panel.gameObject.activeSelf;
            panel.gameObject.SetActive(true);
            if (!alreadyVisible) fade.alpha = 0;
            expires = Time.unscaledTime + Duration;
            layoutDirty = true;
            Tick(inGame);
        }

        internal void Tick(bool inGame)
        {
            if (!panel.gameObject.activeSelf) return;
            float remaining = expires - Time.unscaledTime;
            if (remaining <= 0) { Hide(); return; }
            var safe = Screen.safeArea;
            var screen = new Vector2Int(Screen.width, Screen.height);
            var area = surface.rect;
            if (screen.x <= 0 || screen.y <= 0 || area.width <= 0 || area.height <= 0) return;
            if (layoutDirty || lastSafeArea != safe || lastSurface != area || lastScreen != screen || lastInGame != inGame)
            {
                lastSafeArea = safe;
                lastSurface = area;
                lastScreen = screen;
                lastInGame = inGame;
                layoutDirty = false;
                Vector2 scale = new(area.width / screen.x, area.height / screen.y);
                float width = Mathf.Clamp(safe.width * scale.x - 84, 80, 980);
                var preferred = caption.GetPreferredValues(caption.text, width, Mathf.Infinity);
                Vector2 size = new(Mathf.Min(width, Mathf.Ceil(preferred.x) + 2), Mathf.Ceil(preferred.y) + 4);
                Vector2 anchor = new(.5f, 1);
                float inset = safe.height * scale.y * (inGame ? .23f : .055f);
                Vector2 position = new((safe.center.x - screen.x * .5f) * scale.x, (safe.yMax - screen.y) * scale.y - inset);
                UiKit.Place(panel, anchor, anchor, position, size + new Vector2(62, 43));
                UiKit.Place(caption.rectTransform, Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, size);
            }
            fade.alpha = remaining < .65f ? Mathf.SmoothStep(0, 1, remaining / .65f) :
                Mathf.MoveTowards(fade.alpha, 1, Time.unscaledDeltaTime / .16f);
        }

        internal void Hide() => panel.gameObject.SetActive(false);

        internal void Dispose()
        {
            if (shade) Object.Destroy(shade);
            if (ink) Object.Destroy(ink);
        }
    }
}
