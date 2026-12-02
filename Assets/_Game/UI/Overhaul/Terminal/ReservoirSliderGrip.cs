using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ReservoirSliderGrip : MaskableGraphic
    {
        public Slider slider;
        public Image litFill;
        float focus = -1;
        float displayed = -1;
        bool pressed, available;
        protected override void OnEnable() { base.OnEnable(); displayed = focus = -1; }
        void LateUpdate()
        {
            bool enabledNow = slider.IsInteractable(), down = enabledNow && slider.IsPressed();
            bool aim = enabledNow && (slider.IsHighlighted() || down);
            bool reduced = UiRoot.Instance?.Settings?.reduceInterfaceMotion == true;
            float step = reduced ? 1 : Time.unscaledDeltaTime * 9;
            float fill = slider.normalizedValue;
            float travel = displayed < 0 || reduced || down ? fill : Mathf.MoveTowards(displayed, fill, Time.unscaledDeltaTime * 6.5f);
            if (litFill && (displayed != travel || available != enabledNow || focus < 0))
            {
                litFill.rectTransform.anchorMax = new Vector2(travel,1);
                litFill.canvasRenderer.SetAlpha(enabledNow ? 1 : .45f);
            }
            displayed = travel;
            float next = Mathf.MoveTowards(Mathf.Max(0, focus), aim ? 1 : 0, step);
            if (next == focus && pressed == down && available == enabledNow) return;
            pressed = down; available = enabledNow;
            focus = next;
            canvasRenderer.SetAlpha(enabledNow ? 1 : .5f);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float t = Mathf.Clamp01(focus);
            float h = pressed ? 12 : 15;
            Capsule(mesh, 14 + 2*t, h + 4, new Color(.60f,.91f,.86f,.10f + .17f*t));
            Capsule(mesh, 10, h, Color.Lerp(new Color32(193,240,222,255),Color.white,t));
            Capsule(mesh, 1.5f, 6, new Color32(49,105,101,255));
        }

        static void Capsule(VertexHelper mesh, float x, float y, Color ink)
        {
            const int segments = 28;
            int first = mesh.currentVertCount;
            mesh.AddVert(Vector3.zero, ink, Vector2.zero);
            for (int i = 0; i < segments; i++)
            {
                float angle = -2 * Mathf.PI * i / segments;
                var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float radius = Mathf.Min(x, y) * .55f;
                var corner = new Vector2(Mathf.Sign(axis.x) * (x - radius), Mathf.Sign(axis.y) * (y - radius));
                mesh.AddVert(corner + radius * axis, ink, Vector2.zero);
                mesh.AddTriangle(first, first + 1 + i, first + 1 + (i + 1) % segments);
            }
        }
    }
}
