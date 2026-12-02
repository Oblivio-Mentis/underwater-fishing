using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class CopyCodeIcon : MaskableGraphic
    {
        float feedback;
        public void SetFeedback(float value)
        {
            if (Mathf.Approximately(feedback,value)) return;
            feedback=value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            void Stroke(Vector2 a, Vector2 b, float alpha)
            {
                if (alpha<=0) return;
                Vector2 n = Vector2.Perpendicular((b-a).normalized)*.9f;
                Color ink = color; ink.a *= alpha;
                int first=mesh.currentVertCount;
                mesh.AddVert(a-n,ink,Vector2.zero); mesh.AddVert(a+n,ink,Vector2.zero);
                mesh.AddVert(b+n,ink,Vector2.zero); mesh.AddVert(b-n,ink,Vector2.zero);
                mesh.AddTriangle(first,first+1,first+2); mesh.AddTriangle(first,first+2,first+3);
            }
            float f=1-feedback;
            Stroke(new(-9,-7),new(4,-7),f); Stroke(new(4,-8),new(4,6),f);
            Stroke(new(5,6),new(-9,6),f); Stroke(new(-9,7),new(-9,-8),f);
            Stroke(new(-4,6),new(-4,11),f); Stroke(new(-5,11),new(9,11),f);
            Stroke(new(9,12),new(9,-2),f); Stroke(new(10,-2),new(4,-2),f);
            Stroke(new(-9,0),new(-3,-6),feedback); Stroke(new(-3,-6),new(10,9),feedback);
        }
    }
}
