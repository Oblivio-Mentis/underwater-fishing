#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Raid
{
    public sealed partial class CatchFishModel
    {
        // Two independent physics hits are kept live through all the same poses. Compare each bolt to
        // the barycentric point on the rendered triangle, including the nonuniform object transform.
        public static float VerifyTwoBarbs(string species,out int samples)
        {
            var fixture=new GameObject("Two moving harpoon contacts");
            var state=UnityEngine.Random.state;
            samples=0;
            float maximum=0;
            try
            {
                var model=Create(fixture.transform,species,0,true).GetComponent<CatchFishModel>();
                var tr=model.transform;
                var surface=model.gameObject.AddComponent<MeshCollider>();
                surface.sharedMesh=model.shape.body;
                var bind=new HarpoonContact[2];
                var weights=new Vector3[2];var face=new int[2];
                var tri=surface.sharedMesh.triangles;
                for(int side=0;side<2;side++)
                {
                    float sign=side==0?1:-1;
                    var start=new Vector3(1.5f*sign,.006f,side==0?.16f:-.21f);
                    Physics.SyncTransforms();
                    var ray=new Ray(tr.TransformPoint(start),tr.TransformDirection(Vector3.left*sign));
                    if(!surface.Raycast(ray,out var hit,3))throw new InvalidOperationException("Second-harpoon fixture missed "+species);
                    face[side]=hit.triangleIndex*3;weights[side]=hit.barycentricCoordinate;
                    bind[side]=HarpoonContact.FromHit(null,tr,false,hit,ray.direction);
                }
                foreach(FishBehaviour phase in Enum.GetValues(typeof(FishBehaviour)))
                {
                    if(phase==FishBehaviour.None)continue;
                    for(int frame=0;frame<90;frame++)
                    {
                        float t=frame/60f;
                        fixture.transform.localScale=new Vector3(.92f,1.13f,1.37f);
                        fixture.transform.SetPositionAndRotation(new Vector3(12+t,-11+t*.20f,9),
                            Quaternion.Euler(4*Mathf.Sin(t*2),20+t*13,8*Mathf.Cos(t)));
                        model.PreviewPose(phase,t);
                        for(int j=0;j<2;j++)
                        {
                            int f=face[j];var w=weights[j];
                            var expected=tr.TransformPoint(model.spineWork[tri[f]]*w.x+model.spineWork[tri[f+1]]*w.y+model.spineWork[tri[f+2]]*w.z);
                            bind[j].ResolveOn(tr,out var actual,out var normal,out var direction);
                            float drift=Vector3.Distance(actual,expected);
                            if(float.IsNaN(drift) || drift>.0003f || normal.sqrMagnitude<.99f || direction.sqrMagnitude<.99f)
                                throw new InvalidOperationException(species+" / "+phase+" lost harpoon #"+j+" at "+t);
                            maximum=Mathf.Max(maximum,drift);samples++;
                        }
                    }
                }
            }
            finally{DestroyImmediate(fixture);UnityEngine.Random.state=state;}
            return maximum;
        }
    }
}
#endif