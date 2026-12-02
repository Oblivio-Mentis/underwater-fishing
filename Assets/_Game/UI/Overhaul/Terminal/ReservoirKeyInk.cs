using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // Ink is a child of the original Selectable. Only the original face receives the reticle.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ReservoirKeyInk : MaskableGraphic
    {
        public enum Key { Back, Less, More, All, Lane }
        public Key kind;
        public InstrumentTarget target;
        public InstrumentFrame surface;
        public Button button;
        public TMP_Text label;
        public Image symbol;
        public Color accent;
        float focus = -1, selection = -1, opacity = -1;

        void LateUpdate()
        {
            bool available = button.IsInteractable();
            float step = UiRoot.Instance?.Settings?.reduceInterfaceMotion == true ? 1 : Time.unscaledDeltaTime * 8;
            float f = Mathf.MoveTowards(Mathf.Max(0, focus), available && target.IsHovered ? 1 : 0, step);
            float s = Mathf.MoveTowards(Mathf.Max(0, selection), target.selected ? 1 : 0, step);
            float a = target.IsPressed && available ? .84f : available || target.selected ? 1f : .42f;
            if (focus == f && selection == s && opacity == a) return;
            focus = f; selection = s; opacity = a;
            Color ink = Color.Lerp(accent, Color.white, .18f + .46f*f);
            if (surface)
            {
                float down = target.IsPressed && available ? 1 : 0;
                Color rim = accent;
                rim.a = Mathf.Lerp(.35f, .84f, Mathf.Max(f, s)) * a;
                surface.color = rim;
                surface.fill = 0;
                var wash = accent;
                wash.a = (.045f + .075f*s + .09f*f + .24f*down) * a;
                button.image.color = wash;
                surface.SetVerticesDirty();
            }
            if (symbol) symbol.color = ink;
            if (label) label.color = Color.Lerp(ink, Color.white, .18f);
            canvasRenderer.SetAlpha(a);
            if (label) label.canvasRenderer.SetAlpha(a);
            if (symbol) symbol.canvasRenderer.SetAlpha(a);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = rectTransform.rect;
            var center = r.center;
            Color ink = Color.Lerp(accent, Color.white, Mathf.Clamp01(focus));
            if (kind == Key.Lane || kind == Key.All)
            {
                float emphasis = Mathf.Clamp01(Mathf.Max(focus * .65f, selection));
                float half = r.width * .5f - 7, y = r.yMin + 2;
                if (emphasis > .001f)
                {
                    ink.a = emphasis;
                    Line(mesh, new Vector2(-half,y), new Vector2(Mathf.Lerp(-half,half,emphasis),y), 2.8f, ink);
                }
                if (kind == Key.Lane && selection > .01f)
                {
                    var p = new Vector2(r.xMax - 23, 0);
                    ink.a = selection;
                    Line(mesh,p + new Vector2(-6,0),p + new Vector2(-2,-4),2.3f,ink);
                    Line(mesh,p + new Vector2(-2,-4),p + new Vector2(6,5),2.3f,ink);
                }
                return;
            }
            float halfWidth = kind == Key.Back ? 15 : 8;
            Line(mesh, center - Vector2.right * halfWidth, center + Vector2.right * halfWidth, 2.4f, ink);
            if (kind == Key.More)
                Line(mesh, center - Vector2.up * 8, center + Vector2.up * 8, 2.4f, ink);
            if (kind == Key.Back)
            {
                Vector2 tip = center - Vector2.right * halfWidth;
                Line(mesh, tip, tip + new Vector2(11,10), 2.4f, ink);
                Line(mesh, tip, tip + new Vector2(11,-10), 2.4f, ink);
            }
        }

        static void Line(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color ink)
        {
            Vector2 side = Vector2.Perpendicular((b-a).normalized) * (width * .5f);
            int i = mesh.currentVertCount;
            mesh.AddVert(a-side,ink,Vector2.zero); mesh.AddVert(a+side,ink,Vector2.zero);
            mesh.AddVert(b+side,ink,Vector2.zero); mesh.AddVert(b-side,ink,Vector2.zero);
            mesh.AddTriangle(i,i+1,i+2); mesh.AddTriangle(i,i+2,i+3);
        }
    }
}
