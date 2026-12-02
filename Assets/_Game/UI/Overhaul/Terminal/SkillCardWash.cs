using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // One static patch of phosphor beneath the engraved artwork, masked inside the rounded face.
    public sealed class SkillCardWash : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = rectTransform.rect;
            const int columns = 12, rows = 6;
            for (int j = 0; j <= rows; j++)
            for (int i = 0; i <= columns; i++)
            {
                float u = i / (float)columns, v = j / (float)rows;
                float dx = (u - .10f) * 2.8f, dy = (v - 1.1f) * 1.65f;
                Color ink = color;
                ink.a *= .9f * Mathf.Exp(-dx * dx - dy * dy) + .1f * v;
                mesh.AddVert(new Vector2(r.xMin + r.width*u, r.yMin + r.height*v), ink, Vector2.zero);
                if (i == 0 || j == 0) continue;
                int a = j * (columns + 1) + i;
                mesh.AddTriangle(a-columns-2, a-1, a); mesh.AddTriangle(a-columns-2, a, a-columns-1);
            }
        }
    }
}
