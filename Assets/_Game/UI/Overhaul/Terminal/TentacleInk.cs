using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // Keep the illustrated arm's alpha. Its white root picks up the branch colour at the tip.
    public sealed class TentacleInk : BaseMeshEffect
    {
        float signal;
        internal void SetSignal(float value)
        {
            if (Mathf.Approximately(signal, value)) return;
            signal = value;
            graphic.SetVerticesDirty();
        }
        public override void ModifyMesh(VertexHelper mesh)
        {
            if(!IsActive()) return;
            Rect r=graphic.rectTransform.rect;
            UIVertex v=default;
            for(int i=0;i<mesh.currentVertCount;i++)
            {
                mesh.PopulateUIVertex(ref v,i);
                float t=Mathf.InverseLerp(r.yMin,r.yMax,v.position.y);
                var ink = Color.Lerp(new Color(.87f,.94f,.91f), graphic.color, Mathf.SmoothStep(0,1,t));
                float crest = Mathf.Clamp01(1 - Mathf.Abs(t - signal) * 3);
                v.color = Color.Lerp(ink, Color.white, crest * Mathf.Sin(signal * Mathf.PI) * .68f);
                mesh.SetUIVertex(v,i);
            }
        }
    }
}
