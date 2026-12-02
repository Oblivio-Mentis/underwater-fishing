using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // One padded quad covers the surface, outline, halo, separator and pictogram.
    internal sealed class PauseContour : Graphic
    {
        int symbol;
        internal void Paint(float focus, float pressed, int icon)
        {
            symbol = icon;
            color = new Color(focus, pressed, 1, 1);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            var min = rect.min - Vector2.one * 32;
            var max = rect.max + Vector2.one * 32;
            Color32 tint = color;
            var uvOffset = Vector2.right * (symbol * 2);
            mesh.AddVert(new Vector3(min.x, min.y), tint, uvOffset + Vector2.zero);
            mesh.AddVert(new Vector3(min.x, max.y), tint, uvOffset + Vector2.up);
            mesh.AddVert(new Vector3(max.x, max.y), tint, uvOffset + Vector2.one);
            mesh.AddVert(new Vector3(max.x, min.y), tint, uvOffset + Vector2.right);
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(2, 3, 0);
        }
    }
}
