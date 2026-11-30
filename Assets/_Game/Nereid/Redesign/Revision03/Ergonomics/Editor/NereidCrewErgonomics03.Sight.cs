using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    public static partial class NereidCrewErgonomics03
    {
        // Decorations can hide UI even when a valid command ray passes through them. Intersect
        // the actual opaque triangles of candidate props with the same operator samples.
        static int VisibleGlass(Transform vessel, Vector3 eye, List<Vector3> targets, out string obstruction)
        {
            var rays=targets.Select(t=>new Ray(eye,t-eye)).ToArray();
            var lengths=targets.Select(t=>Vector3.Distance(eye,t)-.036f).ToArray();
            var covered=new bool[rays.Length];
            obstruction=null;
            foreach(var surface in vessel.GetComponentsInChildren<MeshRenderer>())
            {
                if(!surface.enabled || surface.forceRenderingOff || !surface.TryGetComponent<MeshFilter>(out var filter) ||
                    !filter.sharedMesh || surface.GetComponent<TMPro.TMP_Text>())continue;
                var box=surface.bounds;
                bool candidate=false;
                for(int i=0;i<rays.Length;i++)
                    if(!covered[i] && box.IntersectRay(rays[i],out float first) && first<lengths[i]){candidate=true;break;}
                if(!candidate || !surface.sharedMaterials.Any(m=>m && m.renderQueue<2900))continue;
                var probe=new GameObject("Temporary visual sight test"){hideFlags=HideFlags.HideAndDontSave};
                try
                {
                    probe.transform.SetParent(surface.transform,false);
                    var collider=probe.AddComponent<MeshCollider>();
                    collider.sharedMesh=filter.sharedMesh;
                    Physics.SyncTransforms();
                    for(int i=0;i<rays.Length;i++)
                    {
                        if(covered[i] || !collider.Raycast(rays[i],out _,lengths[i]))continue;
                        covered[i]=true;
                        obstruction??=surface.name+" / "+surface.transform.parent.name+" (sample "+i+")";
                    }
                }
                finally{Object.DestroyImmediate(probe);}
            }
            return covered.Count(x=>!x);
        }
    }
}
