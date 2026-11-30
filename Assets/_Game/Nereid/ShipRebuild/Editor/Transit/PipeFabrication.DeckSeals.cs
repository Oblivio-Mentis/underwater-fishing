using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    public static partial class PipeFabrication
    {
        [MenuItem("NEREID/Seal the observation deck pipe ports")]
        public static void SealDeckPorts()
        {
            var vessel=Object.FindAnyObjectByType<NereidVessel>();
            if(!vessel || Application.isPlaying || !FitDeckSeals(vessel))
                throw new InvalidOperationException("Open the NEREID with its authored deck ports in Edit Mode.");
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);
        }

        static bool FitDeckSeals(NereidVessel vessel)
        {
            var hull=vessel.transform;
            var aisle=Find(hull,"Starboard inspection aisle");
            var solid=aisle?aisle.Find("Inclined collision")?.GetComponent<BoxCollider>():null;
            var inlet=vessel.authoredRail?vessel.authoredRail.inlet:null;
            var receiver=vessel.GetComponentInChildren<GoshaReceiver>(true);
            var service=receiver?receiver.ServicePipe:null;
            if(!solid || !inlet || !service)return false;
            float y=hull.InverseTransformPoint(solid.transform.TransformPoint(solid.center)).y;
            if(!Crossing(hull,inlet,1,y,out var inletAt) || !Crossing(hull,service,1,y,out var serviceAt))return false;
            float depth=Mathf.Abs(hull.InverseTransformVector(solid.transform.TransformVector(Vector3.up*solid.size.y)).y);
            if(depth<.02f)return false;
            FitInletBushing(hull,aisle,inlet,inletAt,depth);
            FitServiceBlank(hull,receiver,service,serviceAt,depth);
            return true;
        }

        static void FitInletBushing(Transform hull,Transform aisle,NereidPipeRoute inlet,Vector3 at,float depth)
        {
            const string name="Cargo inlet gasket under the deck";
            var gasket=aisle.Find(name);
            if(!gasket)
            {
                var part=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer),typeof(MeshCollider));
                gasket=part.transform;
                gasket.SetParent(aisle,false);
                Undo.RegisterCreatedObjectUndo(part,"Seal cargo pipe sleeve");
            }
            var slope=Vector3.zero;
            if(Crossing(hull,inlet,1,at.y-.035f,out var before) && Crossing(hull,inlet,1,at.y+.035f,out var after))
                slope=(after-before)/.07f;
            float radius=hull.InverseTransformVector(inlet.transform.TransformVector(Vector3.right*inlet.radius)).magnitude;
            var mesh=Store(SleeveMesh(hull,gasket,at,slope,radius,0,2,1,.649f,.649f,depth+.025f),"Cargo inlet deck gasket.asset");
            gasket.GetComponent<MeshFilter>().sharedMesh=mesh;
            gasket.GetComponent<MeshRenderer>().sharedMaterials=new[]{inlet.metal,inlet.enamel};
            gasket.GetComponent<MeshCollider>().sharedMesh=mesh;
        }

        static void FitServiceBlank(Transform hull,GoshaReceiver receiver,NereidPipeRoute service,Vector3 at,float depth)
        {
            const string name="Locked service port pressure blank";
            var blank=hull.Find(name);
            if(!blank)
            {
                var part=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                part.name=name;
                blank=part.transform;
                blank.SetParent(hull,false);
                Object.DestroyImmediate(part.GetComponent<Collider>());
                part.AddComponent<MeshCollider>().sharedMesh=part.GetComponent<MeshFilter>().sharedMesh;
                Undo.RegisterCreatedObjectUndo(part,"Seal unopened service route");
            }
            blank.localPosition=at;
            blank.localScale=new Vector3(1.18f,depth*.49f,1.18f);
            blank.GetComponent<MeshRenderer>().sharedMaterial=service.metal;
            var props=new SerializedObject(receiver);
            props.FindProperty("serviceDeckSeal").objectReferenceValue=blank.gameObject;
            props.ApplyModifiedProperties();
            PrefabUtility.RecordPrefabInstancePropertyModifications(receiver);
        }
    }
}
