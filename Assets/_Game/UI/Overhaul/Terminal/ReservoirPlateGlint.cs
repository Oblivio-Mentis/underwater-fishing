using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace Raid.UI
{
    // Sample only the illuminated strip of the same transparent plate used by the portrait.
    public sealed class ReservoirPlateGlint : MaskableGraphic
    {
        public Image portrait;
        public float progress;
        public override Texture mainTexture => portrait && portrait.sprite ? portrait.sprite.texture : base.mainTexture;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!portrait || !portrait.sprite) return;
            Rect r = GetPixelAdjustedRect();
            var sprite = portrait.sprite;
            float scale = Mathf.Min(r.width / sprite.rect.width, r.height / sprite.rect.height);
            Vector2 size = sprite.rect.size * scale;
            var center = r.center;
            var uv = DataUtility.GetOuterUV(sprite);
            float peak = Mathf.Lerp(-.22f, 1.22f, progress);
            for (int i = 0; i < 5; i++)
            {
                float u = Mathf.Clamp01(peak + (i - 2) * .10f);
                float x = center.x + (u - .5f) * size.x;
                var tint = color;
                tint.a *= 1 - Mathf.Abs(i - 2) * .5f;
                float tex = Mathf.Lerp(uv.x, uv.z, u);
                mesh.AddVert(new Vector2(x, center.y-size.y*.5f), tint, new Vector2(tex,uv.y));
                mesh.AddVert(new Vector2(x, center.y+size.y*.5f), tint, new Vector2(tex,uv.w));
                int j = i * 2;
                if (i == 0) continue;
                mesh.AddTriangle(j-2,j-1,j); mesh.AddTriangle(j,j-1,j+1);
            }
        }
    }
}
