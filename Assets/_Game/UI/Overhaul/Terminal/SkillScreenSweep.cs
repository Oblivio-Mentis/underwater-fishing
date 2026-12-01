using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // A soft instrument scan on the page artwork. Its geometry never moves an interaction target.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SkillScreenSweep : MaskableGraphic
    {
        [Range(.04f, .35f)] public float widthFraction = .15f;
        [Range(0, .35f)] public float peakOpacity = .14f;
        float progress;

        internal void Show(float t, Color accent)
        {
            enabled = t < 1;
            if (!enabled) return;
            color = accent;
            progress = t;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = rectTransform.rect;
            float width = r.width * widthFraction;
            float center = Mathf.Lerp(r.xMin - width, r.xMax + width, Mathf.SmoothStep(0, 1, progress));
            float alpha = peakOpacity * Mathf.Sin(Mathf.PI * progress);
            const int rows = 12;
            for (int i = 0; i <= rows; i++)
            {
                float v = i / (float)rows;
                float crest = center + Mathf.Sin(v * Mathf.PI) * width * .38f;
                float y = Mathf.Lerp(r.yMin, r.yMax, v);
                float intensity = alpha * Mathf.Sin(Mathf.PI * v);
                AddPoint(mesh, r, crest - width, y, 0);
                AddPoint(mesh, r, crest - 4, y, intensity * .6f);
                AddPoint(mesh, r, crest, y, intensity);
                AddPoint(mesh, r, crest + width * .3f, y, 0);
                if (i == 0) continue;
                int a = (i - 1) * 4;
                for (int j = 0; j < 3; j++, a++)
                {
                    mesh.AddTriangle(a, a + 4, a + 1);
                    mesh.AddTriangle(a + 1, a + 4, a + 5);
                }
            }
        }

        void AddPoint(VertexHelper mesh, Rect r, float x, float y, float alpha)
        {
            Color ink = color;
            ink.a = alpha;
            mesh.AddVert(new Vector2(Mathf.Clamp(x, r.xMin, r.xMax), y), ink, Vector2.zero);
        }
    }
}
