using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class TentacleInk : BaseMeshEffect
    {
        float phase, pulse = 2, nextSample;
        bool previouslyHovered;
        internal void Animate(bool hovered, bool reduced, int index)
        {
            float now = Time.unscaledTime;
            if (hovered && !previouslyHovered) pulse = 0;
            previouslyHovered = hovered;
            if (!reduced && now < nextSample) return;
            if (reduced && phase == 0 && pulse == 2) return;
            float elapsed = Mathf.Clamp(now - nextSample + .05f, 0, .1f);
            nextSample = now + .05f;
            phase = reduced ? 0 : now * .70f + index;
            pulse = reduced ? 2 : Mathf.Min(2, pulse + elapsed * 1.24f);
            graphic.SetVerticesDirty();
        }
        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || graphic is not Image art || !art.sprite) return;
            var uv = DataUtility.GetOuterUV(art.sprite);
            Rect r = art.GetPixelAdjustedRect();
            const int bands = 24;
            mesh.Clear();
            for (int i = 0; i <= bands; i++)
            {
                float t = i / (float)bands;
                float y = Mathf.Lerp(r.yMin, r.yMax, t);
                float ripple = .5f + .5f * Mathf.Sin(phase - 9 * t);
                float light = Mathf.Exp(-70 * (t - pulse) * (t - pulse));
                Color tint = Color.Lerp(Color.Lerp(graphic.color, Color.white, .34f), graphic.color, t);
                tint = Color.Lerp(tint, Color.white, .065f * ripple + .59f * light);
                float v = Mathf.Lerp(uv.y, uv.w, t);
                mesh.AddVert(new Vector2(r.xMin, y), tint, new Vector2(uv.x, v));
                mesh.AddVert(new Vector2(r.xMax, y), tint, new Vector2(uv.z, v));
                if (i == 0) continue;
                int a = 2 * i - 2;
                mesh.AddTriangle(a, a+2, a+1); mesh.AddTriangle(a+1, a+2, a+3);
            }
        }
    }
}
