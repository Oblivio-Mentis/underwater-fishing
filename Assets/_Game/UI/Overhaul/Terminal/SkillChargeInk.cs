using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    [RequireComponent(typeof(Image))]
    public sealed class SkillChargeInk : BaseMeshEffect
    {
        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || graphic is not Image image) return;
            Rect r = image.GetPixelAdjustedRect();
            float progress = image.fillAmount;
            mesh.Clear();
            if (progress <= 0) return;
            const int strips = 28;
            float amplitude = Mathf.Sin(progress * Mathf.PI) * 5;
            for (int i = 0; i <= strips; i++)
            {
                float u = i / (float)strips, x = Mathf.Lerp(r.xMin, r.xMax, u);
                float wave = Mathf.Sin(8 * u - progress * 5) + .43f * Mathf.Sin(14 * u + progress * 6);
                float top = Mathf.Clamp(r.yMin + r.height * progress + amplitude * wave, r.yMin, r.yMax);
                Vertex(r.yMin, .21f); Vertex(Mathf.Max(r.yMin, top - 13), .38f);
                Vertex(Mathf.Max(r.yMin, top - 2.4f), .59f); Vertex(top, .86f);
                void Vertex(float y, float alpha)
                {
                    Color ink = image.color; ink.a *= alpha; mesh.AddVert(new Vector2(x,y), ink, Vector2.zero);
                }
                if (i == 0) continue;
                for (int j = 0; j < 3; j++)
                {
                    int a = (i - 1) * 4 + j;
                    mesh.AddTriangle(a,a+1,a+4); mesh.AddTriangle(a+4,a+1,a+5);
                }
            }
        }
    }
}
