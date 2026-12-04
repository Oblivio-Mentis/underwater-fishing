using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    /// <summary>Creates ordinary editable room prefabs in vessel-local metres. Existing artist assets take precedence.</summary>
    public static partial class NereidRedesignInterior
    {
        public const string PathRoot="Assets/_Game/Nereid/Redesign/Interior";
        const string Prefabs=PathRoot+"/Prefabs", Meshes=PathRoot+"/Meshes";
        const string Assembly="NEREID | Interior outfitting";
        static readonly Vector3 X=Vector3.right,Y=Vector3.up,Z=Vector3.forward;
        static readonly (string id,Vector3 pivot,Action<Room> draw)[] plan={
            ("01 Graft hall",new(0,0,5.8f),Hall),
            ("02 Fitting shop",new(3.7f,0,-10.8f),Workshop),
            ("03 Dressing plant",new(-3.7f,0,-12),Processing),
            ("04 Dive station",new(2.8f,0,-21),Equipment),
            ("05 Flood chamber",new(5.65f,0,-14f),Airlock),
            ("06 Chart bridge",new(0,4.85f,-27.6f),Bridge)
        };

        [MenuItem("NEREID/Redesign/Bake missing interior room prefabs")]
        public static void Bake()
        {
            Folder(Prefabs); Folder(Meshes);
            foreach(var entry in plan)
            {
                var path=Prefabs+"/"+entry.id+".prefab";
                if(AssetDatabase.LoadAssetAtPath<GameObject>(path))continue;
                Folder(Meshes+"/"+entry.id);
                var room=new Room(entry.id,entry.pivot);
                try
                {
                    entry.draw(room);
                    room.Store();
                    if(!PrefabUtility.SaveAsPrefabAsset(room.root.gameObject,path))
                        throw new IOException("Could not save NEREID interior "+path);
                }
                finally{Object.DestroyImmediate(room.root.gameObject);}
            }
            AssetDatabase.SaveAssets();
        }

        public static Transform Install(Transform vessel)
        {
            if(!vessel || !vessel.GetComponent<NereidVessel>() || !vessel.gameObject.scene.IsValid() || Application.isPlaying)
                throw new InvalidOperationException("Select the NereidVessel of a stopped gameplay scene.");
            Bake();
            Transform assembly=vessel.Find(Assembly);
            if(!assembly)
            {
                var go=new GameObject(Assembly);
                Undo.RegisterCreatedObjectUndo(go,"Place NEREID room outfitting");
                assembly=go.transform;
                assembly.SetParent(vessel,false);
            }
            foreach(var entry in plan)
            {
                string path=Prefabs+"/"+entry.id+".prefab";
                bool present=false;
                foreach(Transform child in assembly)
                    if(child.name==entry.id || PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(child.gameObject)==path)
                    {present=true;break;}
                if(present)continue;
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var room=(GameObject)PrefabUtility.InstantiatePrefab(prefab,assembly);
                Undo.RegisterCreatedObjectUndo(room,"Install "+entry.id);
                room.transform.localPosition=entry.pivot;
                PrefabUtility.RecordPrefabInstancePropertyModifications(room.transform);
                EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);
            }
            return assembly;
        }

        static void Folder(string path)
        {
            if(AssetDatabase.IsValidFolder(path))return;
            int cut=path.LastIndexOf('/');
            Folder(path.Substring(0,cut));
            AssetDatabase.CreateFolder(path.Substring(0,cut),path.Substring(cut+1));
        }

        sealed class Room
        {
            internal readonly Transform root;
            readonly string name;
            readonly Vector3 pivot;
            readonly List<ShipSectionMesh> sections=new();
            readonly HashSet<string> ids=new(StringComparer.OrdinalIgnoreCase);
            internal readonly Material hull=Finish("Atlantic blue pressure steel"),frame=Finish("Graphite forged frames"),
                deck=Finish("Matte graphite deck"),blue=Finish("Petrol marine enamel"),ivory=Finish("Ivory ceramic panels"),
                steel=Finish("Machined titanium"),ochre=Finish("Rescue ochre"),warm=Finish("Amber work light"),
                ice=Finish("Reservoir teal light"),alarm=Finish("Containment signal"),rubber=Finish("Reinforced hose rubber");
            static Material Finish(string id)=>AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Game/Nereid/ShipRebuild/Materials/"+id+".mat") ?? throw new IOException("Missing NEREID finish "+id);
            internal Room(string id,Vector3 origin){name=id;pivot=origin;root=new GameObject(id).transform;}
            internal ShipSectionMesh Part(string id,Vector3 at)
            {
                if(!ids.Add(id))throw new InvalidOperationException(name+" has two parts named "+id);
                var part=new ShipSectionMesh(root,pivot,id,at);
                sections.Add(part);return part;
            }
            internal void Store()
            {
                foreach (var piece in sections)
                {
                    piece.Store(Meshes + "/" + name + "/" + piece.node.name + ".asset");
                    GameObjectUtility.SetStaticEditorFlags(piece.node.gameObject, StaticEditorFlags.BatchingStatic);
                }
            }
            internal void Sign(string id,string label,Vector3 at,Vector3 normal,float width,float height,Material plate)
            {
                var part=Part(id,at);
                var look=Quaternion.LookRotation(-normal,Y);
                part.Box(plate,at,new(width,height,.035f),look,.05f);
                var go=new GameObject("Editable lettering");
                var t=go.transform;t.SetParent(part.node,false);t.localPosition=normal*.021f;t.localRotation=look;
                var text=go.AddComponent<TextMeshPro>();
                text.font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Game/UI/Overhaul/Fonts/Jura/Jura-Regular.asset");
                text.text=label;text.fontSize=height*5.55f;text.color=new Color(.90f,.85f,.68f);
                text.alignment=TextAlignmentOptions.Center;text.textWrappingMode=TextWrappingModes.NoWrap;
                text.rectTransform.sizeDelta=new Vector2(width*.95f,height);
                text.overflowMode=TextOverflowModes.Ellipsis; text.raycastTarget=false;
            }
            internal void TaskLamp(string id,Vector3 mount,Vector3 target,float width,bool amber,float power,float range)
            {
                var part=Part(id,mount);
                var axis=(target-mount).normalized;
                var rot=Quaternion.LookRotation(axis,Mathf.Abs(axis.y)>.94f?Z:Y);
                part.Box(frame,mount-axis*.063f,new(width+.18f,.27f,.23f),rot,.075f);
                part.Box(steel,mount+axis*.024f,new(width+.08f,.20f,.10f),rot,.04f);
                part.Box(amber?warm:ice,mount+axis*.077f,new(width,.108f,.028f),rot,.02f);
                foreach(float u in new[]{-.39f,0,.39f})
                    part.Box(frame,mount+axis*.10f+rot*X*(width*u),new(.026f,.17f,.060f),rot);
                var light=part.Lamp("Adjustable work spot",amber?new Color(1,.74f,.48f):new Color(.68f,.86f,.91f),
                    mount+axis*.15f,power,range);
                light.type=LightType.Spot;light.transform.localRotation=rot;light.spotAngle=82;light.innerSpotAngle=43;
            }
        }

        // A folded, bevelled casting, extruded perpendicular to its cross section.
        static void Cast(ShipSectionMesh part,Material face,Material edge,Vector3 origin,Vector3 right,Vector3 up,
            float depth,params Vector2[] outline)
        {
            Vector3 normal=Vector3.Cross(right,up).normalized;
            var back=new Vector3[outline.Length];var front=new Vector3[outline.Length];var shoulder=new Vector3[outline.Length];
            Vector2 centre=Vector2.zero;
            foreach(var corner in outline)centre+=corner;
            centre/=outline.Length;
            for(int i=0;i<outline.Length;i++)
            {
                var v=outline[i];var bevel=Vector2.MoveTowards(v,centre,Mathf.Min(.037f,depth*.24f));
                back[i]=origin+right*v.x+up*v.y-normal*(depth*.5f);
                shoulder[i]=origin+right*v.x+up*v.y+normal*(depth*.5f-.027f);
                front[i]=origin+right*bevel.x+up*bevel.y+normal*(depth*.5f);
            }
            part.Face(face,front);
            for(int i=0;i<outline.Length;i++)
            {
                int j=(i+1)%outline.Length;
                part.Face(edge,back[i],back[j],shoulder[j],shoulder[i]);
                part.Face(edge,shoulder[i],shoulder[j],front[j],front[i]);
            }
            Array.Reverse(back);part.Face(edge,back);
        }

        // An actual open annulus. Each segment carries its bevel around the empty bore.
        static void Arc(ShipSectionMesh part,Material front,Material edge,Vector3 at,Vector3 right,Vector3 up,
            float outer,float inner,float depth,float start,float end,int segments)
        {
            Vector3 normal=Vector3.Cross(right,up).normalized;
            for(int i=0;i<segments;i++)
            {
                float a=Mathf.Lerp(start,end,i/(float)segments)*Mathf.Deg2Rad;
                float b=Mathf.Lerp(start,end,(i+1f)/segments)*Mathf.Deg2Rad;
                Vector3 ra=right*Mathf.Cos(a)+up*Mathf.Sin(a),rb=right*Mathf.Cos(b)+up*Mathf.Sin(b);
                Vector3 p=at+ra*outer,q=at+rb*outer,r=at+rb*inner,s=at+ra*inner,n=normal*depth;
                part.Face(front,p+n,q+n,r+n,s+n);part.Face(edge,s,r,q,p);
                part.Face(edge,p,q,q+n,p+n);part.Face(edge,r,s,s+n,r+n);
                if(i==0)part.Face(edge,s,p,p+n,s+n);
                if(i==segments-1)part.Face(edge,q,r,r+n,q+n);
            }
        }
    }
}
