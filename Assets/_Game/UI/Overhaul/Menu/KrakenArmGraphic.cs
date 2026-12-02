using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // Path points are in the cropped painting's local pixels, from attachment to tip.
    public sealed class KrakenArmGraphic : RawImage
    {
        public Vector2[] spine;
        [Min(8)] public float gridSpacing = 12f;
        [Header("Distal curl")]
        [Range(.35f,.92f)] public float curlFrom = .70f;
        [Range(0,40)] public float curlDegrees = 18f;
        [Min(1)] public float curlPeriod = 9f;
        [Range(0,6.2832f)] public float curlPhase;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            if (spine == null || spine.Length < 2) { base.OnPopulateMesh(mesh); return; }
            mesh.Clear();
            Rect area = rectTransform.rect;
            int cols = Mathf.CeilToInt(area.width / gridSpacing);
            int rows = Mathf.CeilToInt(area.height / gridSpacing);
            float length = 0;
            for (int i = 1; i < spine.Length; i++) length += Vector2.Distance(spine[i - 1], spine[i]);
            float toHinge = length * curlFrom;
            Vector2 hinge = spine[0];
            for (int i = 1; i < spine.Length; i++)
            {
                float segment = Vector2.Distance(spine[i-1], spine[i]);
                if (toHinge <= segment)
                {
                    hinge = Vector2.Lerp(spine[i-1], spine[i], toHinge / Mathf.Max(.001f, segment));
                    break;
                }
                toHinge -= segment;
            }
            for (int y = 0; y <= rows; y++)
            for (int x = 0; x <= cols; x++)
            {
                var uv = new Vector2((float)x / cols, (float)y / rows);
                var pixel = new Vector2(uv.x * area.width, (1 - uv.y) * area.height);
                float best = float.MaxValue, travel = 0, along = 0;
                for (int i = 1; i < spine.Length; i++)
                {
                    Vector2 edge = spine[i] - spine[i - 1];
                    float t = Mathf.Clamp01(Vector2.Dot(pixel - spine[i - 1], edge) / Mathf.Max(.001f, edge.sqrMagnitude));
                    float distance = (pixel - spine[i - 1] - t * edge).sqrMagnitude;
                    if (distance < best) { best = distance; along = travel + t * edge.magnitude; }
                    travel += edge.magnitude;
                }
                var v = UIVertex.simpleVert;
                v.position = area.min + Vector2.Scale(uv, area.size);
                v.uv0 = uv;
                float progress = along / Mathf.Max(1f, length);
                float distal = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(curlFrom, .99f, progress));
                // The broad transparent bleed around a curled tip must not twist the neighbouring stem.
                distal *= 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(42, 93, Mathf.Sqrt(best)));
                v.uv1 = new Vector4(progress, distal, pixel.x-hinge.x, hinge.y-pixel.y);
                mesh.AddVert(v);
                if (x == 0 || y == 0) continue;
                int a = y * (cols + 1) + x;
                mesh.AddTriangle(a - cols - 2, a - 1, a);
                mesh.AddTriangle(a - cols - 2, a, a - cols - 1);
            }
        }
    }
}
