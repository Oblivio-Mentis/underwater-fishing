using UnityEngine;

namespace Raid
{
    public sealed partial class CatchFishModel
    {
        struct SkinHit
        {
            public Vector3 point, barycentric;
            public int a,b,c;
            public bool valid;
        }

        // Two independently pinned harpoons, plus spare slots for local impact previews.
        readonly SkinHit[] contactCache=new SkinHit[4];
        int replaceContact;

        public bool SampleContact(Vector3 restPoint,Vector3 restNormal,Vector3 restDirection,
            out Vector3 point,out Vector3 normal,out Vector3 direction)
        {
            point=restPoint; normal=restNormal; direction=restDirection;
            if ((!spineMesh && !importedRig) || shape==null) return false;
            SkinHit hit=default;
            foreach (var cached in contactCache)
                if (cached.valid && (cached.point-restPoint).sqrMagnitude<1e-12f) { hit=cached; break; }
            if (!hit.valid)
            {
                // The physics surface remains in its authored bind pose. Recover the containing face
                // once from the existing replicated coordinates (older contacts have no face index).
                var vertices=shape.restVertices;
                shape.faces ??= shape.body.triangles;
                var faces=shape.faces;
                float best=.00001f;
                for (int i=0;i<faces.Length;i+=3)
                {
                    int a=faces[i],b=faces[i+1],c=faces[i+2];
                    var edge=vertices[b]-vertices[a]; var arm=vertices[c]-vertices[a]; var rel=restPoint-vertices[a];
                    var cross=Vector3.Cross(edge,arm); float denom=cross.sqrMagnitude;
                    if (denom<1e-14f) continue;
                    float v=Vector3.Dot(Vector3.Cross(rel,arm),cross)/denom;
                    float z=Vector3.Dot(Vector3.Cross(edge,rel),cross)/denom;
                    float u=1-v-z;
                    if (Mathf.Min(u,Mathf.Min(v,z))<-.0008f) continue;
                    float err=(restPoint-vertices[a]*u-vertices[b]*v-vertices[c]*z).sqrMagnitude;
                    if (err>=best) continue;
                    best=err;
                    hit=new SkinHit{valid=true,a=a,b=b,c=c,point=restPoint,barycentric=new Vector3(u,v,z)};
                }
                if (hit.valid) { contactCache[replaceContact]=hit; replaceContact=(replaceContact+1)%contactCache.Length; }
            }
            if (!hit.valid)
            {
                point=Displace(restPoint);
                direction=SkinDirection(restPoint,restDirection);
                return true;
            }
            var weights=hit.barycentric;
            Vector3 Vertex(int i) => importedRig?importedRig.SkinVertex(i,shape.restVertices[i]):spineWork[i];
            Vector3 pa=Vertex(hit.a),pb=Vertex(hit.b),pc=Vertex(hit.c);
            point=pa*weights.x+pb*weights.y+pc*weights.z;
            var oldN=Vector3.Cross(shape.restVertices[hit.b]-shape.restVertices[hit.a],shape.restVertices[hit.c]-shape.restVertices[hit.a]);
            normal=Vector3.Cross(pb-pa,pc-pa).normalized;
            if (Vector3.Dot(oldN,restNormal)<0) normal=-normal;
            direction=SkinDirection(restPoint,restDirection);
            return true;
        }
    }
}