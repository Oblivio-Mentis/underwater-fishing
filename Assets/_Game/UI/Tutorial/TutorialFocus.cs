using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // An annular feather around a transparent ellipse leaves the real instrument
    // untouched. The outer mesh extends beyond every corner of the local overlay.
    sealed class TutorialFocus : MaskableGraphic
    {
        const int Segments = 80;
        Vector2 centre, radius, desiredCentre, desiredRadius;
        float opacity;
        readonly Vector3[] corners = new Vector3[4];

        void Include(RectTransform target, ref Vector2 min, ref Vector2 max)
        {
            if (!target) return;
            target.GetWorldCorners(corners);
            foreach (var corner in corners)
            {
                Vector2 local = rectTransform.InverseTransformPoint(corner);
                min = Vector2.Min(min,local);
                max = Vector2.Max(max,local);
            }
        }
        internal void Present(RectTransform target, RectTransform end, bool reduced)
        {
            float dt = Time.unscaledDeltaTime;
            if (target)
            {
                var min = Vector2.positiveInfinity;
                var max = Vector2.negativeInfinity;
                Include(target,ref min,ref max);
                Include(end,ref min,ref max);
                desiredCentre = (min+max)*.5f;
                desiredRadius = (max-min)*.70f + new Vector2(12,9);
            }
            if (opacity <= 0 || reduced) { centre=desiredCentre; radius=desiredRadius; }
            else
            {
                float move = 1-Mathf.Exp(-dt*12);
                centre=Vector2.Lerp(centre,desiredCentre,move);
                radius=Vector2.Lerp(radius,desiredRadius,move);
            }
            float next = Mathf.MoveTowards(opacity,target?1:0,dt*4);
            if (opacity==0 && next==0) return;
            opacity = next;
            SetVerticesDirty();
        }
        internal void Clear() { opacity=0; SetVerticesDirty(); }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (opacity<=0) return;
            float outer = rectTransform.rect.size.magnitude * 2;
            for (int i=0;i<Segments;i++)
            {
                float angle = 2*Mathf.PI*i/Segments;
                Vector2 normal = new(Mathf.Cos(angle),Mathf.Sin(angle));
                Vector2 boundary = centre+Vector2.Scale(normal,radius);
                mesh.AddVert(boundary-normal*3,Color.clear,Vector2.zero);
                mesh.AddVert(boundary,new Color(.90f,.94f,.95f,.48f*opacity),Vector2.zero);
                mesh.AddVert(boundary+normal*3,new Color(.90f,.94f,.95f,.09f*opacity),Vector2.zero);
                mesh.AddVert(boundary+normal*11,new Color(0,0,0,.27f*opacity),Vector2.zero);
                mesh.AddVert(centre+normal*outer,new Color(0,0,0,.27f*opacity),Vector2.zero);
            }
            for (int i=0;i<Segments;i++)
                for (int j=0;j<4;j++)
                {
                    int a=i*5+j, b=((i+1)%Segments)*5+j;
                    mesh.AddTriangle(a,b,a+1); mesh.AddTriangle(a+1,b,b+1);
                }
        }
    }
}
