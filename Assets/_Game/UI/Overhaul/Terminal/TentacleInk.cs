using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // One unbranched strip runs from the outer jaw to the tip of the category curl.
    public sealed class TentacleInk : BaseMeshEffect
    {
        const int Stem = 24, Curl = 52;
        Vector2 centre, ring;
        int slot;
        readonly Vector2[] path = new Vector2[Stem + Curl + 1];

        internal void Layout(Vector2 offset, Vector2 aperture, int index)
        {
            centre = offset;
            ring = aperture;
            slot = index;
            graphic.SetVerticesDirty();
        }

        internal void CopyPath(TentacleInk source) => Layout(source.centre, source.ring, source.slot);

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive()) return;
            mesh.Clear();
            if (centre.sqrMagnitude < 1) return;
            Vector2 axis = centre.normalized;
            float hand = centre.x < -1 ? -1 : 1;
            float near = Mathf.Atan2(-axis.y / ring.y, -axis.x / ring.x);
            float startAngle = near + hand * .83f;
            Vector2 Rim(float a) => centre + new Vector2(ring.x * Mathf.Cos(a), ring.y * Mathf.Sin(a));
            Vector2 end = Rim(startAngle);
            Vector2 tangent = new Vector2(-ring.x * Mathf.Sin(startAngle), ring.y * Mathf.Cos(startAngle)).normalized * hand;
            Vector2 root = axis * 68;
            float length = Vector2.Distance(root, end);
            Vector2 a = root + (axis + .22f * hand * Vector2.Perpendicular(axis)) * (length * .5f);
            Vector2 b = end - tangent * Mathf.Min(length * .39f, 85);
            for (int i = 0; i <= Stem; i++)
            {
                float t = i / (float)Stem, s = 1 - t;
                path[i] = s*s*s*root + 3*s*s*t*a + 3*s*t*t*b + t*t*t*end;
            }
            for (int i = 1; i <= Curl; i++)
            {
                float t = i / (float)Curl;
                Vector2 outside = Rim(startAngle + hand * t * 5.08f);
                path[Stem+i] = Vector2.Lerp(outside, centre, .18f*Mathf.SmoothStep(0,1,(t-.84f)/.16f));
            }
            float total = 0;
            for (int i=1;i<path.Length;i++) total+=Vector2.Distance(path[i-1],path[i]);
            float distance = 0;
            for (int i=0;i<path.Length;i++)
            {
                if(i>0) distance+=Vector2.Distance(path[i-1],path[i]);
                float t=distance/total;
                var direction=path[Mathf.Min(path.Length-1,i+1)]-path[Mathf.Max(0,i-1)];
                float width = Mathf.Lerp(17.5f, 2.4f, Mathf.Pow(t,.65f)) * (1-Mathf.SmoothStep(0,1,(t-.94f)/.06f));
                var side=Vector2.Perpendicular(direction.normalized)*width;
                mesh.AddVert(path[i]-side,graphic.color,new Vector2(slot*2+t,0));
                mesh.AddVert(path[i]+side,graphic.color,new Vector2(slot*2+t,1));
                if(i==0) continue;
                int j=i*2;
                mesh.AddTriangle(j-2,j-1,j); mesh.AddTriangle(j,j-1,j+1);
            }
        }
    }
}