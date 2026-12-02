using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static class NereidExteriorRevision02
    {
        const string Folder = "Assets/_Game/Nereid/Redesign/Exterior/";
        const string Subassembly = Folder + "Industrial exterior refit.prefab";
        const string Exterior = Folder + "Nereid pressure works.prefab";

        [MenuItem("RAID/NEREID/Exterior/Install industrial exterior refit")]
        public static void InstallInOpenScene()
        {
            Install(UnityEngine.Object.FindAnyObjectByType<NereidVessel>());
        }

        public static void Install(NereidVessel vessel)
        {
            if (Application.isPlaying || !vessel)
                throw new InvalidOperationException("Open a stopped scene with NereidVessel.");
            if (!vessel.transform.Find("NEREID_Rebuilt/PressureHull/Nereid pressure works"))
                throw new InvalidOperationException("Install the twin-keel exterior on this vessel first.");
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(Subassembly))
                throw new FileNotFoundException("Industrial exterior prefab missing.", Subassembly);

            using (var source = new PrefabUtility.EditPrefabContentsScope(Subassembly))
            {
                var fixtures = source.prefabContentsRoot.transform.Find("Starboard docking portal");
                if (!fixtures) throw new InvalidOperationException("Missing starboard docking portal.");
                InstallLamp(fixtures, "Fairlead port approach lamp", new Vector3(7.89f,3.12f,-15.56f),
                    new Vector3(1,-.24f,-.21f), 19, 51, 11);
                InstallLamp(fixtures, "Lock threshold work lamp", new Vector3(7.89f,3.12f,-12.42f),
                    new Vector3(-.47f,-1,-.74f), 11, 55, 9);
            }
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Subassembly);
            using var contents = new PrefabUtility.EditPrefabContentsScope(Exterior);
            var root = contents.prefabContentsRoot;
            bool mounted = false;
            foreach (Transform t in root.transform)
                if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) == Subassembly)
                    mounted = true;
            if (!mounted) PrefabUtility.InstantiatePrefab(asset,root.transform);
            var tendon=AssetDatabase.LoadAssetAtPath<Material>(Folder+"Saddle tendon.mat");
            if (!tendon) throw new FileNotFoundException("Missing saddle tendon material.");
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                if (!filter.sharedMesh || !filter.sharedMesh.name.StartsWith("Outer mantle lobe ",StringComparison.Ordinal)) continue;
                var renderer=filter.GetComponent<MeshRenderer>();
                if (renderer && renderer.sharedMaterial && renderer.sharedMaterial.name=="Rooted graft tissue")
                    renderer.sharedMaterial=tendon;
            }
            NereidExteriorInstall.BakeDistanceMesh(root);
        }

        static void InstallLamp(Transform group,string title,Vector3 location,Vector3 direction,
                                float range,float angle,float intensity)
        {
            if (group.Find(title)) return;
            var mount = new GameObject(title,typeof(Light));
            mount.transform.SetParent(group,false);
            mount.transform.SetLocalPositionAndRotation(location,Quaternion.LookRotation(direction));
            var light = mount.GetComponent<Light>();
            light.type = LightType.Spot;
            light.color = NereidPracticalBeam.WorkLightColour;
            light.range = range;
            light.spotAngle = angle;
            light.innerSpotAngle = angle*.53f;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }
    }
}
