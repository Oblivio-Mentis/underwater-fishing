using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static partial class NereidWatchPolish03
    {
        const int Width=192,Height=512;
        const float Left=-9, Aft=-34, Span=19, Length=51;
        const string PlanName="/Hull contact and foot traffic.asset";

        [MenuItem("RAID/NEREID/Revision 03/Rebake deck contacts from scene")]
        static void RebuildContacts()
        {
            var vessel=Object.FindFirstObjectByType<NereidVessel>();
            if(!vessel || !vessel.GetComponentInChildren<NereidWatchLighting03>())return;
            BakeContactPlan(vessel.transform);AssetDatabase.SaveAssets();
        }

        static Texture2D BakeContactPlan(Transform vessel)
        {
            string path=Folder+PlanName;
            var plan=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            bool fresh=!plan;
            if(fresh)plan=new Texture2D(Width,Height,TextureFormat.RGBA32,true,true){name="Hull contact and foot traffic",wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color32[Width*Height];
            (Vector2 a,Vector2 b,float radius)[] traffic={
                (new(-4.3f,3.6f),new(-4.3f,-6.9f),.64f),(new(4.35f,3.6f),new(4.35f,-6.9f),.68f),
                (new(-4.3f,-7.35f),new(4.4f,-7.35f),.62f),(new(-4.35f,3.55f),new(4.60f,3.55f),.63f),
                (new(0,-7.3f),new(0,-24),.81f),(new(-3.57f,-8.9f),new(-3.57f,-14.3f),.44f),
                (new(0,-13.95f),new(9.15f,-13.95f),.68f),(new(1.6f,-19.6f),new(3.55f,-18.4f),.60f),
                (new(-2.58f,-20.6f),new(-2.58f,-25.6f),.57f),(new(-2.58f,-25.6f),new(1.6f,-27.9f),.64f),
                (new(.65f,-9.1f),new(4.38f,-10.5f),.64f),(new(-.7f,3.5f),new(.1f,7.2f),.78f)};
            for(int z=0;z<Height;z++)for(int x=0;x<Width;x++)
            {
                Vector2 p=new(Left+(x+.5f)*Span/Width,Aft+(z+.5f)*Length/Height);
                float wear=0;
                foreach(var lane in traffic)
                {
                    var d=lane.b-lane.a;
                    var foot=lane.a+d*Mathf.Clamp01(Vector2.Dot(p-lane.a,d)/d.sqrMagnitude);
                    wear=Mathf.Max(wear,1-Mathf.SmoothStep(0,1,Vector2.Distance(foot,p)/lane.radius));
                }
                pixels[z*Width+x]=new Color32(255,255,(byte)(wear*255),255);
            }
            int stations=0;
            foreach(var col in vessel.GetComponentsInChildren<Collider>(false))
            {
                if(!col.enabled || col.isTrigger)continue;
                // Use the collider's own bounds in vessel metres, independent of ship bearing.
                Bounds shape=col switch { BoxCollider box=>new Bounds(box.center,box.size),
                    MeshCollider mesh when mesh.sharedMesh=>mesh.sharedMesh.bounds,_=>default };
                if(shape.size==Vector3.zero)continue;
                Bounds hull=default;
                var matrix=vessel.worldToLocalMatrix*col.transform.localToWorldMatrix;
                for(int mask=0;mask<8;mask++)
                {
                    var corner=shape.center+Vector3.Scale(shape.extents,new Vector3((mask&1)==0?-1:1,(mask&2)==0?-1:1,(mask&4)==0?-1:1));
                    var p=matrix.MultiplyPoint3x4(corner);
                    if(mask==0)hull=new Bounds(p,Vector3.zero);else hull.Encapsulate(p);
                }
                bool upper=Mathf.Abs(hull.min.y-4.85f)<.45f;
                if(!upper && Mathf.Abs(hull.min.y)>.40f || hull.size.y<.18f ||
                   hull.size.x*hull.size.z>7 && Mathf.Min(hull.size.x,hull.size.z)>.53f)continue;
                stations++;
                const float spread=.38f;
                int i0=Mathf.Max(0,Mathf.FloorToInt((hull.min.x-spread-Left)/Span*Width));
                int i1=Mathf.Min(Width-1,Mathf.CeilToInt((hull.max.x+spread-Left)/Span*Width));
                int j0=Mathf.Max(0,Mathf.FloorToInt((hull.min.z-spread-Aft)/Length*Height));
                int j1=Mathf.Min(Height-1,Mathf.CeilToInt((hull.max.z+spread-Aft)/Length*Height));
                for(int z=j0;z<=j1;z++)for(int x=i0;x<=i1;x++)
                {
                    float px=Left+(x+.5f)*Span/Width,pz=Aft+(z+.5f)*Length/Height;
                    float dx=Mathf.Max(0,Mathf.Abs(px-hull.center.x)-hull.extents.x);
                    float dz=Mathf.Max(0,Mathf.Abs(pz-hull.center.z)-hull.extents.z);
                    byte shade=(byte)(255*Mathf.Lerp(.40f,1,Mathf.SmoothStep(0,1,Mathf.Sqrt(dx*dx+dz*dz)/spread)));
                    ref var pixel=ref pixels[z*Width+x];
                    if(upper)pixel.g=System.Math.Min(pixel.g,shade);else pixel.r=System.Math.Min(pixel.r,shade);
                }
            }
            plan.SetPixels32(pixels);plan.Apply(true,false);
            if(fresh)AssetDatabase.CreateAsset(plan,path);else EditorUtility.SetDirty(plan);
            Debug.Log($"[WATCH 03] Contact plan baked from {stations} native deck contacts.");
            return plan;
        }
    }
}
