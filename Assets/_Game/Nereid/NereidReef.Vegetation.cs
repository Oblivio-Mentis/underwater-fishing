using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    public sealed partial class NereidReef
    {
        Mesh generatedVegetation;

        void EnsureDeepVegetation()
        {
            if(generatedVegetation || !deepBed || !deepBed.TryGetComponent<MeshRenderer>(out var floor) ||
                abyss.GetComponentInChildren<OceanVegetation>())return;

            var bounds=deepBed.bounds;
            var seed=new System.Random(946521);
            var centres=new List<Vector3>();
            var growth=new ReefGeometry();
            var root=new GameObject("Deep ribbon algae");
            root.transform.SetParent(abyss.transform,false);
            float Sample(float minimum,float maximum)=>Mathf.Lerp(minimum,maximum,(float)seed.NextDouble());

            for(int attempt=0;attempt<360 && centres.Count<28;attempt++)
            {
                var point=new Vector3(Sample(bounds.min.x,bounds.max.x),bounds.max.y+1,Sample(bounds.min.z,bounds.max.z));
                if(!DeepGrowthFloor(point,bounds,out var site) || NereidSalvage.Reserved(point.x,point.z))continue;
                float heightChange=0;
                for(int side=0;side<4;side++)
                {
                    var foot=point+Quaternion.AngleAxis(side*90,Vector3.up)*Vector3.forward*3;
                    if(DeepGrowthFloor(foot,bounds,out var nearby))heightChange=Mathf.Max(heightChange,nearby.point.y-site.point.y);
                }
                if(heightChange<.55f || heightChange>5.8f || centres.Exists(old=>(old-site.point).sqrMagnitude<11*11))continue;
                centres.Add(site.point);
                var hideout=new GameObject("Algae cover");
                hideout.transform.SetParent(root.transform,false);
                hideout.transform.position=site.point+Vector3.up*1.25f;
                hideout.AddComponent<OceanVegetation>().depth=2;
                for(int i=0;i<17;i++)
                {
                    var local=point+MarineSpawn.Scatter(seed,2.35f);
                    if(!DeepGrowthFloor(local,bounds,out var bed))continue;
                    growth.Kelp(root.transform.InverseTransformPoint(bed.point-Vector3.up*.045f),
                        Sample(.64f,1.72f),Sample(0,2*Mathf.PI),new Color(.021f,.064f,.074f),new Color(.13f,.29f,.23f));
                }
            }

            generatedVegetation=growth.Mesh(root.name);
            root.AddComponent<MeshFilter>().sharedMesh=generatedVegetation;
            var leaves=root.AddComponent<MeshRenderer>();
            leaves.sharedMaterial=floor.sharedMaterial;
            leaves.shadowCastingMode=ShadowCastingMode.Off;
            leaves.receiveShadows=false;
        }

        bool DeepGrowthFloor(Vector3 start,Bounds bounds,out RaycastHit floor) =>
            deepBed.Raycast(new Ray(start,Vector3.down),out floor,bounds.size.y+2) && floor.normal.y>.52f;

        void OnDestroy()
        {
            if(generatedVegetation)Destroy(generatedVegetation);
        }
    }
}
