using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // Concentric vertex bands keep the border and its soft shoulder crisp on a world-space Canvas.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class InstrumentFrame : MaskableGraphic
    {
        public bool ellipse;
        [Min(0)] public float corner = 15, halo = 3, stroke = 1.4f;
        [Range(0, 1)] public float fill = .12f;

        bool focused;
        float hover;
        float charge;
        internal void SetCharge(float value)
        {
            if (Mathf.Approximately(value, charge)) return;
            charge = value;
            SetVerticesDirty();
        }
        float celebrationStart, celebrationDuration;
        internal void Celebrate(float seconds)
        {
            celebrationStart = Time.unscaledTime;
            celebrationDuration = Mathf.Max(.1f, seconds);
            SetVerticesDirty();
        }

        protected override void OnDisable()
        {
            celebrationDuration = 0;
            base.OnDisable();
        }

        void Update()
        {
            if (celebrationDuration > 0)
            {
                if (Time.unscaledTime - celebrationStart >= celebrationDuration) celebrationDuration = 0;
                SetVerticesDirty();
            }
            float target = focused ? 1 : 0;
            if (Mathf.Approximately(hover,target)) return;
            hover = Mathf.MoveTowards(hover,target,Time.unscaledDeltaTime*7);
            SetVerticesDirty();
        }
        internal void Focus(bool active)
        {
            if (focused == active) return;
            focused = active;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (rect.width < 2 || rect.height < 2) return;
            float width = stroke + hover * .75f + charge * .85f;
            Band(mesh, rect, -halo * (1 + .8f * hover + .7f * charge), 0);
            Band(mesh, rect, 0, .8f);
            Band(mesh, rect, width, .94f);
            Band(mesh, rect, width + halo, fill + .075f * hover);
            int center = mesh.currentVertCount;
            mesh.AddVert(rect.center, Ink(fill * .30f), Vector2.zero);
            for (int i = 0; i < Samples; i++)
                mesh.AddTriangle(center, center - Samples + i, center - Samples + (i + 1) % Samples);
            if (celebrationDuration > 0)
            {
                float t = Mathf.Clamp01((Time.unscaledTime - celebrationStart) / celebrationDuration);
                float wave = Mathf.Sin(t * Mathf.PI);
                Band(mesh, rect, -4 - 9 * t, 0, t);
                Band(mesh, rect, -2 - 5 * t, wave * .96f, t);
                Band(mesh, rect, 1, 0, t);
            }
        }

        const int Samples = 64;
        Color Ink(float alpha)
        {
            var tint = Color.Lerp(color, Color.white, charge * .27f);
            tint.a = color.a * alpha;
            return tint;
        }

        void Band(VertexHelper mesh, Rect rect, float inset, float opacity, float sweep = -1)
        {
            Vector2 half = rect.size * .5f - Vector2.one * inset;
            half = Vector2.Max(half, Vector2.zero);
            float radius = Mathf.Clamp(corner - inset, 0, Mathf.Min(half.x, half.y));
            int start = mesh.currentVertCount;
            for (int i = 0; i < Samples; i++)
            {
                int quadrant = i / 16;
                float angle = ellipse ? i * Mathf.PI * 2 / Samples :
                    (quadrant + (i % 16) / 15f) * Mathf.PI * .5f;
                Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 offset = new(quadrant == 0 || quadrant == 3 ? 1 : -1, quadrant < 2 ? 1 : -1);
                Vector2 point = ellipse ? Vector2.Scale(half, direction) :
                    Vector2.Scale(half - Vector2.one * radius, offset) + direction * radius;
                Color tint = Ink(opacity);
                if (sweep >= 0)
                {
                    float distance = Mathf.Abs(i / (float)Samples * 2 - 1);
                    float crest = Mathf.Clamp01(1 - Mathf.Abs(distance - sweep) * 4.5f);
                    tint = Color.Lerp(tint, Color.white, crest * .8f);
                    tint.a = opacity * (.23f + .77f * crest);
                }
                mesh.AddVert(rect.center + point, tint, Vector2.zero);
                // The celebration starts a new strip outside the regular face.
                if (start == 0 || (sweep >= 0 && opacity == 0 && inset < 0)) continue;
                int a = start + i, b = start + (i + 1) % Samples;
                mesh.AddTriangle(a - Samples, b - Samples, a);
                mesh.AddTriangle(b - Samples, b, a);
            }
        }
    }
}
