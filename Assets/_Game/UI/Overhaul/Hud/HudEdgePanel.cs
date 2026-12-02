using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Mark = Raid.UI.DiveInstruments.Mark;
using Key = Raid.UI.HudInputGlyph.Control;

namespace Raid.UI
{
    internal readonly struct HudBinding
    {
        public readonly Key key;
        public readonly string label;
        public HudBinding(Key key, string label) { this.key = key; this.label = label; }
    }

    internal struct HudHint
    {
        public Mark symbol;
        public HudBinding first, second, third;
        public string note;
        public float progress;
        public bool caution, idle;
        public bool spatial;
        public Transform anchor;
        public Vector3 point;
        public long targetId;
        public bool fixedPoint;
        public bool cargoProgress;
        public UnityEngine.InputSystem.InputAction inputAction;
        public HudHint BoundTo(UnityEngine.InputSystem.InputAction action)
        {
            inputAction = action;
            return this;
        }
        public HudHint At(Transform target, Vector3 localPoint = default)
        {
            spatial = true;
            anchor = target;
            point = localPoint;
            return this;
        }
        public HudHint AtPoint(Vector3 position, long id)
        {
            spatial = fixedPoint = true;
            targetId = id;
            point = position;
            return this;
        }
        public HudHint WithCargoHold()
        {
            cargoProgress = true;
            return this;
        }
        public bool Empty => string.IsNullOrEmpty(first.label) && string.IsNullOrEmpty(note);
        public HudHint(Mark symbol, HudBinding first = default, HudBinding second = default, HudBinding third = default, string note = null) : this()
        { this.symbol = symbol; this.first = first; this.second = second; this.third = third; this.note = note; }
    }

    public sealed class HudEdgePanel : UiView
    {
        public static readonly Color Surface = new(.018f, .052f, .068f, .91f);
        public RectTransform safe;
        public Image symbol, track, progress;
        public TMP_Text note;
        public TMP_Text[] labels;
        public HudInputGlyph[] keys;
        public RectTransform[] rows;
        Canvas canvas;

        public void Initialize()
        {
            canvas = GetComponentInParent<Canvas>();
            foreach (var key in keys) key.Initialize();
        }

        internal void Show(HudHint hint, bool visible, bool aboveLegacyCargo)
        {
            visible &= !hint.Empty;
            Active(this, visible);
            if (!visible) return;
            float scale = ReadableScale(canvas);
            Root.localScale = Vector3.one * scale;
            float width = Mathf.Min(342, Mathf.Max(202, safe.rect.width * .39f / scale));
            AtTop(symbol.rectTransform, 8, -9, 28, 28);
            float top = 9;
            void Row(int i, HudBinding binding)
            {
                bool use = !string.IsNullOrEmpty(binding.label);
                Active(rows[i], use);
                if (!use) return;
                AtTop(rows[i], 44, -top, width - 54, 32);
                keys[i].Set(binding.key);
                keys[i].gameObject.SetActive(binding.key != Key.None);
                var label = labels[i].rectTransform;
                label.anchorMin = Vector2.zero;
                label.anchorMax = Vector2.one;
                label.offsetMin = new Vector2(binding.key == Key.None ? 0 : 42, -3);
                label.offsetMax = new Vector2(0, 3);
                var glyph = (RectTransform)keys[i].transform;
                glyph.anchorMin = glyph.anchorMax = glyph.pivot = new Vector2(0,.5f);
                glyph.anchoredPosition = Vector2.zero;
                Set(labels[i], binding.label);
                top += 34;
            }
            Row(0, hint.first); Row(1, hint.second); Row(2, hint.third);
            bool hasNote = !string.IsNullOrEmpty(hint.note);
            Active(note, hasNote);
            if (hasNote)
            {
                float height = hint.note.Length > 36 ? 43 : 25;
                AtTop(note.rectTransform, 44, -top, width - 54, height);
                Set(note, hint.note);
                top += height;
            }
            bool rescue = hint.progress > 0;
            Active(track, rescue);
            if (rescue) { AtTop(track.rectTransform, 44, -top, width - 60, 5); Fraction(progress, hint.progress); top += 8; }
            UiKit.Place(Root, Vector2.right, Vector2.right, new Vector2(-24, aboveLegacyCargo ? 166 : 32), new Vector2(width, Mathf.Max(47, top + 7)));
            if (!aboveLegacyCargo && App?.hud?.instruments?.navigation?.gameObject.activeInHierarchy == true)
                Root.anchoredPosition += Vector2.up * (App.hud.instruments.navigation.rect.height + 16);
            symbol.sprite = DiveInstruments.Art(hint.symbol);
            symbol.color = hint.caution ? UiTheme.Amber : UiTheme.Cyan;
        }

        internal static float ReadableScale(Canvas canvas) => Mathf.Clamp(.76f / Mathf.Max(.1f, canvas.scaleFactor), 1, 1.75f);
        internal static void AtTop(RectTransform item, float x, float y, float w, float h) => UiKit.Place(item, Vector2.up, Vector2.up, new Vector2(x, y), new Vector2(w, h));
    }
}
