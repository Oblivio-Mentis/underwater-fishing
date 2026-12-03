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
        public readonly UnityEngine.InputSystem.InputAction action;
        public HudBinding(Key key, string label, UnityEngine.InputSystem.InputAction action = null)
        { this.key = key; this.label = label; this.action = action; }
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

        internal void Show(HudHint hint, bool visible)
        {
            visible &= !hint.Empty;
            Active(this, visible);
            if (!visible) return;
            float width = Mathf.Min(700f, safe.rect.width * .53f);
            float top = ProcessingReceiptHud.TopInset(App);
            if (App.processingReceipt.HasReceipt) top += ProcessingReceiptHud.ReceiptHeight;
            var anchor = new Vector2(.5f, 1f);
            UiKit.Place(Root, anchor, anchor, new Vector2(0, -top), new Vector2(width, 120));
            Root.localScale = Vector3.one;
            Active(symbol, false);
            float offset = 0;
            void Row(int index, HudBinding binding)
            {
                bool show = !string.IsNullOrEmpty(binding.label);
                Active(rows[index], show);
                if (!show) return;
                Active(keys[index], false);
                AtTop(rows[index], 0, -offset, width, 30);
                var label = labels[index];
                AtTop(label.rectTransform, 0, 0, width, 30);
                label.alignment = TextAlignmentOptions.Center;
                label.color = Color.white;
                string key = binding.key switch
                {
                    Key.Left or Key.LiftLeft => "ЛКМ", Key.Right => "ПКМ", Key.One => "1",
                    Key.Wheel => "Колесо", Key.None => "", _ => binding.key.ToString()
                };
                key = HudKeyLabel.For(binding.action ?? (index == 0 ? hint.inputAction : null), key);
                Set(label, key.Length == 0 ? binding.label : key + "  ·  " + binding.label);
                offset += 30;
            }
            Row(0, hint.first); Row(1, hint.second); Row(2, hint.third);
            Active(note, !string.IsNullOrEmpty(hint.note));
            if (note.gameObject.activeSelf)
            {
                note.alignment = TextAlignmentOptions.Center;
                note.color = Color.white;
                AtTop(note.rectTransform, 0, -offset, width, 42);
                Set(note, hint.note);
                offset += 42;
            }
            Active(track, hint.progress > 0);
            if (hint.progress > 0)
            {
                AtTop(track.rectTransform, width * .25f, -offset, width * .5f, 4);
                Fraction(progress, hint.progress);
            }
        }

        internal static float ReadableScale(Canvas canvas) => Mathf.Clamp(.76f / Mathf.Max(.1f, canvas.scaleFactor), 1, 1.75f);
        internal static void AtTop(RectTransform item, float x, float y, float w, float h) => UiKit.Place(item, Vector2.up, Vector2.up, new Vector2(x, y), new Vector2(w, h));
    }
}
