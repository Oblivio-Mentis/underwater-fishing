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
        public bool Empty => string.IsNullOrEmpty(first.label) && string.IsNullOrEmpty(second.label) &&
            string.IsNullOrEmpty(third.label) && string.IsNullOrEmpty(note) && progress <= 0;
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

        readonly float[] keyWidths = new float[3];

        public void Initialize()
        {
            canvas = GetComponentInParent<Canvas>();
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i].Initialize();
                labels[i].alignment = TextAlignmentOptions.MidlineLeft;
            }
            note.alignment = TextAlignmentOptions.MidlineLeft;
        }

        internal void Show(HudHint hint, bool visible)
        {
            visible &= !hint.Empty;
            Active(this, visible);
            if (!visible) return;

            float scale = ReadableScale(canvas);
            Root.localScale = Vector3.one * scale;
            float maxWidth=Mathf.Min(440,safe.rect.width*.88f/scale);
            float column = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                var binding = i == 0 ? hint.first : i == 1 ? hint.second : hint.third;
                bool show = !string.IsNullOrEmpty(binding.label);
                Active(rows[i], show);
                if (!show) continue;
                keyWidths[i] = keys[i].Set(binding.key, binding.action ?? (i == 0 ? hint.inputAction : null));
                Active(keys[i], keyWidths[i] > 0);
                column = Mathf.Max(column, keyWidths[i]);
                Set(labels[i], binding.label);
            }

            float contentWidth=string.IsNullOrEmpty(hint.note) ? 0 : note.GetPreferredValues(hint.note).x;
            for (int i=0;i<rows.Length;i++)
                if (rows[i].gameObject.activeSelf)
                    contentWidth=Mathf.Max(contentWidth,labels[i].GetPreferredValues(labels[i].text).x+(keyWidths[i]>0?column+9:0));
            float width=Mathf.Min(maxWidth,Mathf.Max(132,Mathf.Ceil(contentWidth)+60));
            AtTop(symbol.rectTransform, 8, -9, 28, 28);
            symbol.sprite = DiveInstruments.Art(hint.symbol);
            symbol.color = hint.caution ? UiTheme.Amber : UiTheme.Cyan;
            float top = 9;
            float rowWidth = width - 54;
            for (int i = 0; i < rows.Length; i++)
            {
                if (!rows[i].gameObject.activeSelf) continue;
                float inset = keyWidths[i] > 0 ? column + 9 : 0;
                float height = FitText(labels[i], inset, 0, rowWidth - inset, 32);
                AtTop(rows[i], 44, -top, rowWidth, height);
                if (keyWidths[i] > 0)
                    AtTop(keys[i].rectTransform, 0, 0, keyWidths[i], 32);
                top += height + 2;
            }

            bool hasNote = !string.IsNullOrEmpty(hint.note);
            Active(note, hasNote);
            if (hasNote)
            {
                Set(note, hint.note);
                top += FitText(note, 44, -top, rowWidth, 25);
            }
            Active(track, hint.progress > 0);
            if (hint.progress > 0)
            {
                AtTop(track.rectTransform, 44, -top, rowWidth - 6, 5);
                Fraction(progress, hint.progress);
                top += 8;
            }

            float heightTotal = Mathf.Max(30, top + 7);
            var hotbar=App.hud.instruments.hotbar;
            var topEdge=hotbar.TransformPoint(new Vector3(hotbar.rect.center.x,hotbar.rect.yMax,0));
            float aboveSlots=safe.InverseTransformPoint(topEdge).y-safe.rect.yMin+9;
            var bottomCentre=new Vector2(.5f,0);
            UiKit.Place(Root,bottomCentre,bottomCentre,new Vector2(0,aboveSlots),new Vector2(width,heightTotal));
        }

        static float FitText(TMP_Text text, float x, float y, float width, float minimumHeight)
        {
            var rect = text.rectTransform;
            AtTop(rect, x, y, width, rect.sizeDelta.y);
            float height = Mathf.Max(minimumHeight, Mathf.Ceil(text.preferredHeight) + 4);
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            return height;
        }

        internal static float ReadableScale(Canvas canvas) => Mathf.Clamp(.76f / Mathf.Max(.1f, canvas.scaleFactor), 1, 1.75f);
        internal static void AtTop(RectTransform item, float x, float y, float w, float h) => UiKit.Place(item, Vector2.up, Vector2.up, new Vector2(x, y), new Vector2(w, h));
    }
}
