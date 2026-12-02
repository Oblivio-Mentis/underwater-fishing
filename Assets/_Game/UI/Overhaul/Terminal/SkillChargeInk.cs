using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // One UI material for all nodes. The moving lip and softer body use vertex colours.
    [RequireComponent(typeof(Image))]
    public sealed class SkillChargeInk : BaseMeshEffect
    {
        Image source;
        InstrumentFrame frame;
        public override void ModifyMesh(VertexHelper mesh)
        {
            if(!IsActive()) return;
            source ??= GetComponent<Image>();
            Rect r=source.GetPixelAdjustedRect();
            float top=Mathf.Lerp(r.yMin,r.yMax,source.fillAmount);
            mesh.Clear();
            if(top<=r.yMin) return;
            if (!frame) frame = GetComponentInParent<SkillPurchaseButton>().holdFrame;
            Row(mesh,r,r.yMin,.16f);
            if (frame && frame.ellipse)
            {
                float bodyTop = Mathf.Max(r.yMin, top - 12);
                for (int slice = 1; slice < 24; slice++)
                {
                    float y = r.yMin + r.height * slice / 24;
                    if (y >= bodyTop) break;
                    Row(mesh, r, y, Mathf.Lerp(.16f, .31f, Mathf.InverseLerp(r.yMin, bodyTop, y)));
                }
            }
            Row(mesh,r,Mathf.Max(r.yMin,top-12),.31f);
            Row(mesh,r,Mathf.Max(r.yMin,top-2),.48f);
            Row(mesh,r,top,.68f);
        }
        void Row(VertexHelper mesh,Rect rect,float y,float opacity)
        {
            var ink=source.color; ink.a*=opacity;
            int n=mesh.currentVertCount;
            float halfWidth = rect.width * .5f;
            if (frame && frame.ellipse)
            {
                float level = (y - rect.center.y) / (rect.height * .5f);
                halfWidth *= Mathf.Sqrt(Mathf.Max(0, 1 - level * level));
            }
            mesh.AddVert(new Vector2(rect.center.x - halfWidth,y),ink,Vector2.zero);
            mesh.AddVert(new Vector2(rect.center.x + halfWidth,y),ink,Vector2.zero);
            if(n<2) return;
            mesh.AddTriangle(n-2,n,n+1);
            mesh.AddTriangle(n-2,n+1,n-1);
        }
    }
}
