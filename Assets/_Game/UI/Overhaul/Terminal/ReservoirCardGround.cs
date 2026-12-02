using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // Static vertex colours keep the specimen field on the regular Canvas material.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ReservoirCardGround : MaskableGraphic
    {
        public Color baseInk = new Color32(9, 22, 26, 255);
        public Color lightInk = new Color32(23, 54, 57, 255);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            const int columns = 20, rows = 12;
            for (int y = 0; y <= rows; y++)
            for (int x = 0; x <= columns; x++)
            {
                float u = (float)x / columns, v = (float)y / rows;
                float dx = (u - .23f) * 2.8f, dy = (v - .67f) * 3.4f;
                float pool = Mathf.Exp(-dx * dx - dy * dy);
                Color depth = Color.Lerp(baseInk, new Color32(35,63,74,255), .32f + .50f*v);
                mesh.AddVert(new Vector2(rect.xMin + u * rect.width, rect.yMin + v * rect.height),
                    Color.Lerp(depth, lightInk, pool), Vector2.zero);
                if (x == 0 || y == 0) continue;
                int topRight = y * (columns + 1) + x, bottomRight = topRight - columns - 1;
                mesh.AddTriangle(bottomRight - 1, topRight - 1, topRight);
                mesh.AddTriangle(bottomRight - 1, topRight, bottomRight);
            }
        }
    }
}
