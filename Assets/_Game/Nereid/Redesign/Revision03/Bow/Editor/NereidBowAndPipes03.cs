using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static class NereidBowAndPipes03
    {
        const string Directory="Assets/_Game/Nereid/Redesign/Revision03/Bow/";
        const string Exterior="Assets/_Game/Nereid/Redesign/Exterior/Nereid pressure works.prefab";

        [MenuItem("RAID/NEREID/Bow/Fit mantle braces and bulkhead glands")]
        public static void FitOpenScene() => Install(UnityEngine.Object.FindAnyObjectByType<NereidVessel>()?.transform);

        public static void Install(Transform vessel)
        {
            if(!vessel || !vessel.GetComponent<NereidVessel>() || Application.isPlaying)
                throw new ArgumentException("Select a stopped NEREID scene with its vessel root.");
            var gland=LoadPrefab("Bulkhead packing gland");
            var braces=LoadPrefab("Mantle reaction forks");
            var routes=vessel.GetComponentsInChildren<NereidPipeRoute>(true);
            var fittings=vessel.GetComponentsInChildren<MeshFilter>(true);
            FitWall("Process arch sleeve flange",PipeCircuit.Processing,2);
            FitWall("Cargo inlet deck gasket",PipeCircuit.Cargo,1);
            FitWall("Gosha deck sleeve flange",PipeCircuit.GoshaPassage,1);

            using(var contents=new PrefabUtility.EditPrefabContentsScope(Exterior))
            {
                var hull=contents.prefabContentsRoot;
                Mount(hull.transform,braces,braces.name);
                NereidExteriorInstall.BakeDistanceMesh(hull);
            }
            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);

            void FitWall(string backing,PipeCircuit circuit,int axis)
            {
                var packing=fittings.FirstOrDefault(f=>f.sharedMesh &&
                    Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(f.sharedMesh))==backing);
                if(!packing) throw new InvalidOperationException("Missing opened wall or deck sleeve: "+backing);
                var box=packing.sharedMesh.bounds;
                var centre=vessel.InverseTransformPoint(packing.transform.TransformPoint(box.center));
                var surface=routes.FirstOrDefault(r=>r.IsConnected && r.Circuit==circuit);
                if(!surface) throw new InvalidOperationException("Missing connected route: "+circuit);
                float extent=0;
                for(int i=0;i<8;i++)
                {
                    Vector3 sign=new((i&1)==0 ? -1 : 1,(i&2)==0 ? -1 : 1,(i&4)==0 ? -1 : 1);
                    var corner=packing.transform.TransformPoint(box.center+Vector3.Scale(box.extents,sign));
                    extent=Mathf.Max(extent,Mathf.Abs(vessel.InverseTransformPoint(corner)[axis]-centre[axis]));
                }
                for(int face=-1;face<=1;face+=2)
                {
                    float target=centre[axis]+face*extent;
                    float t=FindCrossing(vessel,surface,centre,axis,target);
                    var point=surface.WorldPoint(t);
                    var tangent=surface.WorldPoint(Mathf.Min(1,t+.001f))-surface.WorldPoint(Mathf.Max(0,t-.001f));
                    if(vessel.InverseTransformVector(tangent)[axis]*face<0) tangent=-tangent;
                    var flange=Mount(surface.transform,gland,backing+(face<0 ? " | negative face" : " | positive face"));
                    var localAxis=surface.transform.InverseTransformVector(tangent).normalized;
                    flange.SetLocalPositionAndRotation(surface.transform.InverseTransformPoint(point),
                        Quaternion.LookRotation(localAxis,Mathf.Abs(localAxis.y)>.88f ? Vector3.forward : Vector3.up));
                    flange.localScale=Vector3.one*surface.radius;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(flange);
                    if(flange.GetComponentInChildren<Collider>(true))
                        throw new InvalidDataException("The dressing must leave the pressure line's original collision intact.");
                }
            }
        }

        [MenuItem("RAID/NEREID/Bow/Check mantle and pipe fittings")]
        static void CheckOpenScene() => Validate(UnityEngine.Object.FindAnyObjectByType<NereidVessel>()?.transform);

        public static void Validate(Transform vessel)
        {
            if(!vessel) throw new ArgumentNullException(nameof(vessel));
            var routes=vessel.GetComponentsInChildren<NereidPipeRoute>(true);
            var glands=routes.SelectMany(r=>r.GetComponentsInChildren<Transform>(true))
                .Where(t=>PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject)==Directory+"Bulkhead packing gland.prefab"
                    && PrefabUtility.GetNearestPrefabInstanceRoot(t.gameObject)==t.gameObject).Distinct().ToArray();
            if(glands.Length!=6) throw new InvalidDataException($"Expected six wall fittings; found {glands.Length}.");
            foreach(var gland in glands)
            {
                var route=gland.GetComponentInParent<NereidPipeRoute>(true);
                var dims=gland.localScale;
                if(!route || !route.IsConnected || !route.source.Fits || !route.destination.Fits ||
                    !Mathf.Approximately(dims.x,route.radius) || gland.GetComponentInChildren<Collider>(true))
                    throw new InvalidDataException("Detached or obstructed fitting: "+gland.name);
            }
            var motion=vessel.GetComponentInChildren<NereidCreatureMotion>(true);
            if(!motion) throw new InvalidDataException("Missing bow creature.");
            var body=motion.GetComponentsInChildren<MeshFilter>(true).Single(f=>f.name.Contains("CreatureSkin")).sharedMesh;
            if(!body || body.GetBlendShapeIndex("NereidInhale")<0 || body.GetBlendShapeIndex("NereidLids")<0)
                throw new InvalidDataException("The fitted creature has not imported the breathing or eyelid frames.");
            Debug.Log("NEREID bow: six open pipe glands, connected sockets, native eyelid and breathing frames.");
        }

        static float FindCrossing(Transform vessel,NereidPipeRoute pipe,Vector3 centre,int axis,float plane)
        {
            const int samples=160;
            float best=float.PositiveInfinity;
            float t=-1;
            Vector3 last=vessel.InverseTransformPoint(pipe.WorldPoint(0));
            for(int k=1;k<=samples;k++)
            {
                var next=vessel.InverseTransformPoint(pipe.WorldPoint(k/(float)samples));
                if((last[axis]-plane)*(next[axis]-plane)<=0 && Mathf.Abs(next[axis]-last[axis])>.00001f)
                {
                    float u=Mathf.InverseLerp(last[axis],next[axis],plane);
                    float error=(Vector3.Lerp(last,next,u)-centre).sqrMagnitude;
                    if(error<best){best=error;t=(k-1+u)/samples;}
                }
                last=next;
            }
            if(t<0) throw new InvalidDataException("The pressure route no longer crosses the sleeve near "+centre+" ("+pipe.Circuit+").");
            return t;
        }

        static GameObject LoadPrefab(string title) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(Directory+title+".prefab") ??
            throw new FileNotFoundException("Missing ship fitting",title);

        static Transform Mount(Transform parent,GameObject prefab,string name)
        {
            var mounted=parent.Find(name);
            if(!mounted)
            {
                mounted=((GameObject)PrefabUtility.InstantiatePrefab(prefab,parent)).transform;
                mounted.name=name;
            }
            return mounted;
        }
    }
}
