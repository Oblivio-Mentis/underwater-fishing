using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Raid.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HudInputGlyph : MaskableGraphic
    {
        internal enum Control { None, Left, LiftLeft, Right, Wheel, E, F, Q, R, One, H = 11, T = 13, Y, U, I, O, Middle, Back, Forward, Named, K }

        public TMP_Text legend;
        InstrumentFrame frame;
        Control fallback, control;
        string bindingPath;
        bool hasBinding;
        float width;

        internal void Initialize()
        {
            if (frame) return;
            raycastTarget = false;
            var outline = UiKit.Node(transform, "Instrument outline");
            outline.SetAsFirstSibling();
            frame = outline.gameObject.AddComponent<InstrumentFrame>();
            frame.raycastTarget = false;
            frame.stroke = 1.35f;
            frame.halo = 1.25f;
            frame.fill = .025f;
            frame.color = UiTheme.Text;
            legend.fontStyle = FontStyles.Bold;
            legend.alignment = TextAlignmentOptions.Center;
            legend.color = UiTheme.Text;
            legend.textWrappingMode = TextWrappingModes.NoWrap;
            legend.enableAutoSizing = true;
            legend.fontSizeMax = legend.fontSize;
            legend.fontSizeMin = Mathf.Min(12, legend.fontSize);
            UiKit.Fill(legend.rectTransform, 3);
        }

        internal float Set(Control requested, InputAction action)
        {
            bool bound = action != null && action.bindings.Count != 0;
            string path = bound ? action.bindings[0].effectivePath : null;
            if (requested == fallback && bound == hasBinding && path == bindingPath) return width;
            fallback = requested;
            hasBinding = bound;
            bindingPath = path;
            control = bound ? HudKeyLabel.MouseControl(path) : requested;
            if (bound && control == Control.None) control = Control.Named;
            if (control == Control.Left && requested == Control.LiftLeft) control = Control.LiftLeft;

            bool keycap = control != Control.None && !IsMouse(control);
            legend.enabled = keycap;
            width = control == Control.None ? 0 : 32;
            if (keycap)
            {
                string key = bound ? HudKeyLabel.FromPath(path) : HudKeyLabel.Name(control);
                UiKit.Set(legend, key);
                width = Mathf.Clamp(Mathf.Ceil(legend.GetPreferredValues(key).x) + 12, 32, 112);
            }

            var size = keycap ? new Vector2(width - 3, 26) : new Vector2(23, 29);
            frame.corner = keycap ? 5 : 10;
            UiKit.Place(frame.rectTransform, Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, size);
            frame.SetVerticesDirty();
            SetVerticesDirty();
            return width;
        }

        static bool IsMouse(Control value) => value is Control.Left or Control.LiftLeft or Control.Right
            or Control.Middle or Control.Wheel or Control.Back or Control.Forward;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!frame || control == Control.None) return;
            var center = GetPixelAdjustedRect().center;
            var half = frame.rectTransform.rect.size * .5f;
            float radius = frame.corner;
            // Keep the glass dark on bright water, inside the same contour that frames equipped items.
            int start = mesh.currentVertCount;
            var glass = UiTheme.Steel;
            mesh.AddVert(center, glass, Vector2.zero);
            for (int quadrant = 0; quadrant < 4; quadrant++)
            {
                var corner = new Vector2(quadrant == 0 || quadrant == 3 ? 1 : -1, quadrant < 2 ? 1 : -1);
                var arc = center + Vector2.Scale(half - Vector2.one * radius, corner);
                for (int step = 0; step < 5; step++)
                {
                    float angle = (quadrant + step / 4f) * Mathf.PI * .5f;
                    mesh.AddVert(arc + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, glass, Vector2.zero);
                }
            }
            for (int i = 0; i < 20; i++) mesh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % 20);
            if (!IsMouse(control)) return;

            // The button deck, wheel and active button are viewed from the player's side.
            void Quad(float x1, float y1, float x2, float y2, Color tint)
            {
                int i = mesh.currentVertCount;
                mesh.AddVert(center + new Vector2(x1, y1), tint, Vector2.zero);
                mesh.AddVert(center + new Vector2(x1, y2), tint, Vector2.zero);
                mesh.AddVert(center + new Vector2(x2, y2), tint, Vector2.zero);
                mesh.AddVert(center + new Vector2(x2, y1), tint, Vector2.zero);
                mesh.AddTriangle(i, i + 1, i + 2);
                mesh.AddTriangle(i, i + 2, i + 3);
            }
            Quad(-10, 0, 10, 1, UiTheme.Muted);
            Quad(-.5f, 1, .5f, 13, UiTheme.Muted);
            Quad(-1.5f, 4, 1.5f, 10, control is Control.Wheel or Control.Middle ? UiTheme.Cyan : UiTheme.Text);
            if (control == Control.Wheel)
            {
                int arrow = mesh.currentVertCount;
                mesh.AddVert(center + new Vector2(-4, -4), UiTheme.Cyan, Vector2.zero);
                mesh.AddVert(center + new Vector2(4, -4), UiTheme.Cyan, Vector2.zero);
                mesh.AddVert(center + new Vector2(0, -8), UiTheme.Cyan, Vector2.zero);
                mesh.AddTriangle(arrow, arrow + 1, arrow + 2);
                return;
            }
            if (control == Control.Middle) return;
            if (control is Control.Back or Control.Forward)
            {
                float y = control == Control.Back ? -7 : 0;
                Quad(-10, y, -7, y + 5, UiTheme.Cyan);
                return;
            }

            float side = control == Control.Right ? 1 : -1;
            var ink = control == Control.LiftLeft ? UiTheme.Amber : UiTheme.Cyan;
            int first = mesh.currentVertCount;
            void Point(float x, float y) => mesh.AddVert(center + new Vector2(side * x, y), ink, Vector2.zero);
            if (control == Control.LiftLeft)
            {
                Point(2, 7); Point(6, 12); Point(10, 7);
                mesh.AddTriangle(first, first + 1, first + 2);
                Quad(side * 5, 2, side * 7, 7, ink);
                return;
            }
            Point(3, 2); Point(3, 12); Point(6, 11); Point(8, 9); Point(9, 6); Point(9, 2);
            for (int i = 1; i < 5; i++) mesh.AddTriangle(first, first + i, first + i + 1);
        }
    }
}
