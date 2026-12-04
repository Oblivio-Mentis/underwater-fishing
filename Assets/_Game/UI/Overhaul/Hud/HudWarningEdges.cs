using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HudWarningEdges : MaskableGraphic
    {
        [SerializeField, Range(.02f, .20f)] float reach = .093f;
        const int SegmentsPerSide = 16;
        const int Layers = 5;
        Vector2 bearing, hitBearing;
        float danger, hit, neutral;
        Color vitalTint;

        internal void Present(Vector2 direction, float warning, Vector2 impactDirection, float impact,
            Color vital, float vitalStrength)
        {
            if (warning < .002f && impact < .002f && vitalStrength < .002f)
            {
                if (enabled) enabled = false;
                return;
            }
            if (enabled && (bearing - direction).sqrMagnitude < .00004f &&
                (hitBearing - impactDirection).sqrMagnitude < .00004f &&
                Mathf.Abs(danger - warning) < .002f && Mathf.Abs(hit - impact) < .002f &&
                Mathf.Abs(neutral - vitalStrength) < .002f && vitalTint == vital) return;
            bearing = direction;
            hitBearing = impactDirection;
            danger = warning;
            hit = impact;
            neutral = vitalStrength;
            vitalTint = vital;
            enabled = true;
            SetVerticesDirty();
        }

        // A continuous perimeter lets the hot spot cross corners and the rear azimuth seam.
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            var half = rect.size * .5f;
            float depth = Mathf.Min(rect.width, rect.height) * reach;
            const int count = 4 * SegmentsPerSide;
            for (int i = 0; i <= count; i++)
            {
                int index = i % count;
                float t = (index % SegmentsPerSide) * (2f / SegmentsPerSide) - 1f;
                Vector2 rim = (index / SegmentsPerSide) switch
                {
                    0 => new Vector2(t, 1),
                    1 => new Vector2(1, -t),
                    2 => new Vector2(-t, -1),
                    _ => new Vector2(-1, t)
                };
                Vector2 normal = rim.normalized;
                float alert = Mathf.Max(danger * Lobe(bearing, normal), hit * Lobe(hitBearing, normal));
                float vital = neutral * Mathf.Abs(rim.x) * (1f - rim.y * rim.y);
                Color pigment = Color.Lerp(vitalTint, UiTheme.Red, alert / Mathf.Max(.0001f, alert + vital));
                for (int layer = 0; layer < Layers; layer++)
                {
                    float inward = layer / (float)(Layers - 1);
                    float remaining = 1f - inward;
                    pigment.a = Mathf.Max(alert, vital) * remaining * remaining;
                    Vector2 inset = Vector2.Max(Vector2.zero, half - Vector2.one * (depth * inward));
                    mesh.AddVert(rect.center + Vector2.Scale(rim, inset), pigment, Vector2.zero);
                    if (i == 0 || layer == 0) continue;
                    int corner = mesh.currentVertCount - 1;
                    mesh.AddTriangle(corner - Layers - 1, corner - 1, corner);
                    mesh.AddTriangle(corner - Layers - 1, corner, corner - Layers);
                }
            }
        }

        static float Lobe(Vector2 direction, Vector2 normal)
        {
            if (direction == Vector2.zero) return .52f; // Known hit without a usable azimuth.
            float alignment = Mathf.Clamp01((Vector2.Dot(direction, normal) - .16f) / .84f);
            return alignment * alignment * (3f - 2f * alignment);
        }
    }
}
