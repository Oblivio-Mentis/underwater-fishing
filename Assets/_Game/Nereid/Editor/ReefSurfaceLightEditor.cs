using UnityEditor;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    [CustomEditor(typeof(NereidReef))]
    public sealed class ReefSurfaceLightEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            if(DrawDefaultInspector()) ((NereidReef)target).PublishSunlight();
        }

        void OnSceneGUI()
        {
            serializedObject.Update();
            var openings=serializedObject.FindProperty("surfaceOpenings");
            var reef=((NereidReef)target).transform;
            for(int i=0;i<Mathf.Min(3,openings.arraySize);i++)
            {
                var field=openings.GetArrayElementAtIndex(i);
                var p=field.vector4Value;
                var centre=reef.TransformPoint(new Vector3(p.x,-17,p.y));
                using(new Handles.DrawingScope(new Color(.95f,.78f,.41f,.86f),Matrix4x4.TRS(centre,reef.rotation,
                    new Vector3(Mathf.Max(.25f,p.z)*Mathf.Abs(reef.lossyScale.x),1,Mathf.Max(.25f,p.w)*Mathf.Abs(reef.lossyScale.z)))))
                    Handles.DrawWireDisc(Vector3.zero,Vector3.up,1);
                EditorGUI.BeginChangeCheck();
                var moved=Handles.PositionHandle(centre,reef.rotation);
                if(EditorGUI.EndChangeCheck())
                {
                    Vector3 local=reef.InverseTransformPoint(moved);
                    field.vector4Value=new Vector4(local.x,local.z,p.z,p.w);
                }
            }
            if(serializedObject.ApplyModifiedProperties()) ((NereidReef)target).PublishSunlight();
        }
    }
}
