using UnityEditor;
using UnityEngine;

namespace Raid.Editor
{
    [CustomEditor(typeof(CreatureVfxRig))]
    public sealed class CreatureRigInspector : UnityEditor.Editor
    {
        int selected;
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var rig=(CreatureVfxRig)target;
            if(!rig.Profile || rig.Profile.anchors.Length==0)return;
            string[] names=System.Array.ConvertAll(rig.Profile.anchors,a=>a.part+" · "+a.effect);
            selected=EditorGUILayout.Popup("Scene handle",Mathf.Clamp(selected,0,names.Length-1),names);
            if(GUILayout.Button("Inspect species settings"))Selection.activeObject=rig.Profile;
            if(GUILayout.Button("Open Creature Showcase"))CreatureShowcase.Open();
        }

        void OnSceneGUI()
        {
            var rig=(CreatureVfxRig)target;
            if(!rig.Profile)return;
            for(int i=0;i<rig.Profile.anchors.Length;i++)
            {
                if(!rig.TrySampleIndex(i,out var sample))continue;
                var a=rig.Profile.anchors[i];
                var frame=rig.BindingFrame(i);
                bool active=i==selected;
                Handles.color=active?new Color(1,.72f,.26f):!a.enabled?Color.grey:new Color(.20f,.90f,.81f);
                var rotation=Quaternion.LookRotation(sample.direction);
                float size=Mathf.Max(.005f,sample.area);
                Handles.DrawWireDisc(sample.position,sample.direction,size);
                if(a.shape==CreatureEmitterShape.Cone)
                {
                    var rim=sample.position+sample.direction*size*2.1f;
                    Handles.DrawWireDisc(rim,sample.direction,size*1.45f);
                    var right=rotation*Vector3.right;
                    Handles.DrawLine(sample.position+right*size,rim+right*size*1.45f);
                    Handles.DrawLine(sample.position-right*size,rim-right*size*1.45f);
                }
                Handles.ArrowHandleCap(0,sample.position,rotation,size*2.1f,EventType.Repaint);
                if(!active)
                {
                    if(Handles.Button(sample.position,Quaternion.identity,size*.32f,size*.62f,Handles.SphereHandleCap)){selected=i;Repaint();}
                    continue;
                }
                Handles.Label(sample.position+Vector3.up*size*1.7f,a.part+" / "+a.trigger);
                if(a.groundReach>0)Handles.DrawDottedLine(sample.position,sample.position+Vector3.down*a.groundReach,3);
                EditorGUI.BeginChangeCheck();
                var point=Handles.PositionHandle(sample.position,frame.rotation);
                var facing=Handles.RotationHandle(frame.rotation*Quaternion.Euler(a.euler),point);
                if(EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(rig.Profile,"Adjust creature emission point");
                    a.position+=frame.InverseTransformVector(point-sample.position);
                    a.euler=(Quaternion.Inverse(frame.rotation)*facing).eulerAngles;
                    EditorUtility.SetDirty(rig.Profile);
                }
            }
        }
    }
}