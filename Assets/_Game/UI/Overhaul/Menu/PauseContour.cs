using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // One padded quad covers the surface, outline, halo, separator and pictogram.
    internal sealed class PauseContour : Graphic
    {
        internal const float Padding = 36;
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
            var min = rect.min;
            var max = rect.max;
            Color32 tint = color;
            // Supply canvas distances directly so the gradient does not depend on texture stretching.
            Vector2 origin = rect.center - Vector2.right * (symbol * 2048);
            void Corner(float x, float y)
            {
                var point = new Vector2(x, y);
                mesh.AddVert(point, tint, point - origin);
            }
            Corner(min.x, min.y);
            Corner(min.x, max.y);
            Corner(max.x, max.y);
            Corner(max.x, min.y);
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(2, 3, 0);
        }
    }
}
