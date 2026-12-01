using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // One UI material for all nodes. The moving lip and softer body use vertex colours.
    [RequireComponent(typeof(Image))]
    public sealed class SkillChargeInk : BaseMeshEffect
    {
        Image source;
        public override void ModifyMesh(VertexHelper mesh)
        {
            if(!IsActive()) return;
            source ??= GetComponent<Image>();
            Rect r=source.GetPixelAdjustedRect();
            float top=Mathf.Lerp(r.yMin,r.yMax,source.fillAmount);
            mesh.Clear();
            if(top<=r.yMin) return;
            Row(mesh,r,r.yMin,.16f);
            Row(mesh,r,Mathf.Max(r.yMin,top-12),.31f);
            Row(mesh,r,Mathf.Max(r.yMin,top-2),.48f);
            Row(mesh,r,top,.68f);
        }
        void Row(VertexHelper mesh,Rect rect,float y,float opacity)
        {
            var ink=source.color; ink.a*=opacity;
            int n=mesh.currentVertCount;
            mesh.AddVert(new Vector2(rect.xMin,y),ink,Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax,y),ink,Vector2.zero);
            if(n<2) return;
            mesh.AddTriangle(n-2,n,n+1);
            mesh.AddTriangle(n-2,n+1,n-1);
        }
    }
}
