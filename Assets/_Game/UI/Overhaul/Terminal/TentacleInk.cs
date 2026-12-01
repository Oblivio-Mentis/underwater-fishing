using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // Keep the illustrated arm's alpha. Its white root picks up the branch colour at the tip.
    public sealed class TentacleInk : BaseMeshEffect
    {
        public override void ModifyMesh(VertexHelper mesh)
        {
            if(!IsActive()) return;
            Rect r=graphic.rectTransform.rect;
            UIVertex v=default;
            for(int i=0;i<mesh.currentVertCount;i++)
            {
                mesh.PopulateUIVertex(ref v,i);
                float t=Mathf.InverseLerp(r.yMin,r.yMax,v.position.y);
                v.color=Color.Lerp(new Color(.82f,.90f,.87f),graphic.color,Mathf.SmoothStep(0,1,t));
                mesh.SetUIVertex(v,i);
            }
        }
    }
}
