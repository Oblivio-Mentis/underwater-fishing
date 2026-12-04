using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    // One-time fit of the room pressure liners and of the truncated afterbody around the relocated sea door.
    // The resulting assemblies, hard-faced meshes and colliders are serialized and independently editable.
    public static class PressureBoundaryRepair
    {
        const string Scene = "Assets/_Game/Scenes/InterfaceVerticalSlice.unity";
        const string Base = "Assets/_Game/Nereid/ShipRebuild";
        const string Dir = Base + "/Meshes/Pressure liners";
        const string GroupName = "Fitted pressure boundaries";
        const float Stern = -34.975f;
        static readonly Vector2 DoorCentre = new(0, 1);
        static Material deck, frame, trim, enamel, ceiling, outer, alloy, keel, lens;
        static Transform ship, group;

        static Material Finish(string path) => AssetDatabase.LoadAssetAtPath<Material>(Base + "/" + path + ".mat")
            ?? throw new InvalidOperationException("Missing finish " + path);

        public static void Bake()
        {
            var scene = EditorSceneManager.OpenScene(Scene);
            Apply();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save pressure boundaries");
            AssetDatabase.SaveAssets();
        }

        public static void Apply()
        {
            ship = Object.FindAnyObjectByType<NereidVessel>().transform;
            if (ship.Find(GroupName))
            {
                SternCastingDetails.Apply();
                PressureGlazingFinish.Apply();
                return;
            }
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder(Base + "/Meshes", "Pressure liners");
            deck = Finish("Materials/Matte graphite deck");
            ceiling = Finish("Materials/Atlantic blue pressure steel");
            frame = Finish("Materials/Graphite forged frames");
            trim = Finish("Materials/Machined titanium");
            enamel = Finish("Materials/Petrol marine enamel");
            outer = Finish("OceanEnvelope/Materials/Heat-treated hull steel");
            alloy = Finish("OceanEnvelope/Materials/Oxidised pressure plate");
            keel = Finish("OceanEnvelope/Materials/Keel bituminous coat");
            lens = Finish("OceanEnvelope/Materials/Amber flood lens");
            group = new GameObject(GroupName).transform;
            group.SetParent(ship, false);
            var hull = ship.Find("NEREID_Rebuilt/PressureHull/NereidOceanEnvelope");
            if (!hull) throw new InvalidOperationException("Missing ocean envelope");
            var edges = new List<(Vector2 a, Vector2 b)>();
            foreach (string hand in new[] {"Port", "Starboard"})
                foreach (string source in new[] {"bathysphere plating", "dorsal ceramic shield", "side fairings and window reveals"})
                    TrimAtTransom(hull.Find(hand + " " + source).GetComponent<MeshFilter>(), edges);
            FitTransom(edges);
            FitBridge();
            FitRooms();
            SternCastingDetails.Apply();
            PressureGlazingFinish.Apply();
            Debug.Log("Pressure fittings installed: six trimmed shell skins, " + edges.Count + " welded contour segments, " + group.childCount + " modules.");
        }

        struct Vertex
        {
            public Vector3 pos, normal; public Vector2 uv; public Color color;
            public static Vertex Between(Vertex a, Vertex b, float t) => new Vertex {
                pos = Vector3.LerpUnclamped(a.pos,b.pos,t), normal = Vector3.LerpUnclamped(a.normal,b.normal,t).normalized,
                uv = Vector2.LerpUnclamped(a.uv,b.uv,t), color = Color.LerpUnclamped(a.color,b.color,t)
            };
        }

        // A single transverse cut leaves a full closed contour around the aperture. Sampling actual
        // skin edges also captures the planar facets between the hull's loft stations.
        static void TrimAtTransom(MeshFilter filter, List<(Vector2 a,Vector2 b)> edges)
        {
            var mesh = filter.sharedMesh;
            var toHull = ship.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var positions = mesh.vertices; var normals = mesh.normals; var uvs = mesh.uv; var colors = mesh.colors;
            var vertices = new List<Vertex>(); var output = new List<int>[mesh.subMeshCount];
            var poly = new Vertex[4]; var face = new Vertex[3]; var hits = new Vector2[3];
            Vertex Read(int index) => new Vertex {
                pos = positions[index], normal = normals.Length == positions.Length ? normals[index] : Vector3.up,
                uv = uvs.Length == positions.Length ? uvs[index] : Vector2.zero,
                color = colors.Length == positions.Length ? colors[index] : Color.white
            };
            for (int sub = 0; sub < output.Length; sub++)
            {
                var indices = mesh.GetTriangles(sub); var dest = output[sub] = new List<int>();
                for (int i = 0; i < indices.Length; i += 3)
                {
                    for (int j = 0; j < 3; j++) face[j] = Read(indices[i+j]);
                    int count = 0, crossed = 0;
                    for (int j = 0; j < 3; j++)
                    {
                        var a = face[(j+2)%3]; var b = face[j];
                        float da = toHull.MultiplyPoint3x4(a.pos).z-Stern, db = toHull.MultiplyPoint3x4(b.pos).z-Stern;
                        if ((da >= 0) != (db >= 0))
                        {
                            var v = Vertex.Between(a,b,da/(da-db));
                            poly[count++] = v; hits[crossed++] = toHull.MultiplyPoint3x4(v.pos);
                        }
                        if (db >= 0) poly[count++] = b;
                    }
                    if (crossed == 2 && (hits[0]-hits[1]).sqrMagnitude > 1e-10f) edges.Add((hits[0],hits[1]));
                    if (count < 3) continue;
                    int first = vertices.Count;
                    for (int j = 0; j < count; j++) vertices.Add(poly[j]);
                    for (int j = 2; j < count; j++) { dest.Add(first); dest.Add(first+j-1); dest.Add(first+j); }
                }
            }
            var fitted = new Mesh { name=filter.name + " with transom", indexFormat=vertices.Count>65534 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            fitted.SetVertices(vertices.Select(v=>v.pos).ToList()); fitted.SetNormals(vertices.Select(v=>v.normal).ToList());
            fitted.SetUVs(0,vertices.Select(v=>v.uv).ToList());
            if (colors.Length == positions.Length) fitted.SetColors(vertices.Select(v=>v.color).ToList());
            fitted.subMeshCount = output.Length;
            for (int i=0;i<output.Length;i++) fitted.SetTriangles(output[i],i,false);
            fitted.RecalculateBounds(); fitted.RecalculateTangents();
            string path=Dir+"/"+filter.name+" - afterbody.asset";
            var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(saved) {EditorUtility.CopySerialized(fitted,saved); Object.DestroyImmediate(fitted); fitted=saved;}
            else AssetDatabase.CreateAsset(fitted,path);
            filter.sharedMesh=fitted; PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
            foreach(var collider in filter.GetComponents<MeshCollider>()) if(collider.sharedMesh==mesh)
            { collider.sharedMesh=fitted; PrefabUtility.RecordPrefabInstancePropertyModifications(collider); }
        }

        static float Cross(Vector2 a, Vector2 b) => a.x*b.y-a.y*b.x;

        static float Radius(Vector2 d, List<(Vector2 a,Vector2 b)> segments, Vector2 center)
        {
            float best=-1f;
            foreach(var (a,b) in segments)
            {
                var v=b-a; float det=Cross(d,v); if(Mathf.Abs(det)<1e-7f)continue;
                float t=Cross(a-center,v)/det, u=Cross(a-center,d)/det;
                if (u>=-.0005f && u<=1.0005f && t>best) best=t;
            }
            if(best<=0)throw new InvalidOperationException("Open intersection contour near angle "+Mathf.Atan2(d.y,d.x));
            return best;
        }

        static void FitTransom(List<(Vector2 a,Vector2 b)> skin)
        {
            var inset=new List<(Vector2 a,Vector2 b)>();
            // The steel return runs into the existing machined sea flange around the two sliding leaves.
            Vector2[] rim = {new(1.59f,1.05f),new(1.59f,1.78f),new(1.13f,2.095f),new(-1.13f,2.095f),new(-1.59f,1.78f),
                new(-1.59f,1.05f), new(-1.59f,.19f),new(-1.24f,-.21f),new(1.24f,-.21f),new(1.59f,.19f)};
            for(int i=0;i<rim.Length;i++) inset.Add((rim[i],rim[(i+1)%rim.Length]));
            var angles=skin.SelectMany(s=>new[]{s.a,s.b}).Concat(rim).Select(p=>Mathf.Atan2(p.y-DoorCentre.y,p.x))
                .Concat(Enumerable.Range(0,32).Select(i=>Mathf.PI*(i/16f-1))).OrderBy(a=>a).ToList();
            var unique=new List<float>();
            foreach(var a in angles)if(unique.Count==0 || a-unique[unique.Count-1]>.00003f)unique.Add(a);
            var port=Part("Welded stern transom and boarding throat",new(0,1,Stern));
            var weld=Part("Transom weld and recessed boarding lights",new(0,1,Stern));
            Vector3 Point(float angle,float t,float depth)
            {
                var d=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                float a=Radius(d,skin,DoorCentre), b=Radius(d,inset,DoorCentre);
                var p=DoorCentre+d*Mathf.LerpUnclamped(a,b,t);
                return new(p.x,p.y,depth);
            }
            for(int i=0;i<unique.Count;i++)
            {
                float a=unique[i], b=unique[(i+1)%unique.Count];
                void Band(float ta,float tb,float za,float zb,Material m)
                {
                    var p=Point(a,ta,za);var q=Point(b,ta,za);var r=Point(b,tb,zb);var s=Point(a,tb,zb);
                    port.Quad(m,p,q,r,s,Vector3.back);
                }
                Band(-.015f,0,Stern+.045f,Stern,keel); Band(0,.15f,Stern,Stern-.085f,alloy);
                Band(.15f,.78f,Stern-.085f,Stern-.23f,outer); Band(.78f,.86f,Stern-.23f,Stern-.215f,alloy);
                Band(.86f,1,Stern-.215f,-34.84f,keel);
                // Inner sheet faces the pressure vessel. Stops a grazing player camera seeing the sea through its back.
                port.Quad(keel,Point(a,0,Stern+.049f),Point(b,0,Stern+.049f),Point(b,1,-34.76f),Point(a,1,-34.76f),Vector3.forward);
            }
            foreach(int side in new[]{-1,1})
            {
                Vector3 p=new(side*2.00f,1.21f,Stern-.20f),q=p+Vector3.up*.39f;
                weld.Ring(keel,t=>Vector3.Lerp(p,q,t),.063f,1,6);
                weld.Ring(lens,t=>Vector3.Lerp(p+Vector3.down*.004f,q+Vector3.up*.004f,t)+Vector3.back*.05f,.021f,1,6);
            }
            Save(port,true); Save(weld,false);
        }

        static OceanEnvelopeMesh Part(string name,Vector3 pivot) => new(group,name,pivot);
        static void Save(OceanEnvelopeMesh assembly,bool solid)=>assembly.Save(Dir+"/"+assembly.node.name+".asset",solid);

        // A positive-thickness profiled plate. The two skins have opposite normals,
        // including the edge seen when approaching the ship from below.
        static void Sheet(OceanEnvelopeMesh mesh, Material face, Material reverse, Material edge, Vector3 a,Vector3 b,Vector3 c,Vector3 d, Vector3 front,float depth)
        {
            var n=front.normalized;
            mesh.Quad(face,a,b,c,d,n);
            var offset=-n*depth;
            mesh.Quad(reverse,a+offset,b+offset,c+offset,d+offset,-n);
            var pts=new[]{a,b,c,d};var center=(a+b+c+d)*.25f;
            for(int i=0;i<4;i++){var p=pts[i];var q=pts[(i+1)%4];if((p-q).sqrMagnitude<1e-10f)continue;
                mesh.Quad(edge,p,q,q+offset,p+offset,(p+q)*.5f-center);}
        }

        static void FitBridge()
        {
            var shell=Part("Command screen pressure sill",new(0,5,-31));
            var trimRails=Part("Command window glazing seats",new(0,6,-31));
            foreach(int side in new[]{-1,1})
            {
                // Three exact facets per half match the ocean envelope's windscreen, including its splayed upper edge.
                Vector3 Pane(float t,float v)=>new(side*(4.95f+.21f*v)*t,Mathf.Lerp(5.43f+.11f*(1-t*t),6.98f+.30f*(1-t*t),v),
                    -30.51f-(1-t*t)*(1.20f+.39f*v));
                Vector3 Inner(float t,float v)=>new(side*4.34f*t,v<.5f?5.33f:6.90f,-30.415f);
                for(int i=0;i<3;i++)
                {
                    float t=i/3f,u=(i+1)/3f;
                    var a=Pane(t,0);var b=Pane(u,0);
                    var footA=new Vector3(a.x*.95f,4.14f,a.z-.64f);var footB=new Vector3(b.x*.95f,4.14f,b.z-.64f);
                    Sheet(shell,outer,ceiling,keel,footA,footB,b-Vector3.up*.025f,a-Vector3.up*.025f,
                        new Vector3(side*.22f,.33f,-1),.093f);
                    foreach(float v in new[]{0f,1f})
                    {
                        Vector3 normal=v==0?Vector3.up:Vector3.down;
                        Vector3 offset=v==0?Vector3.down*.032f:Vector3.up*.032f;
                        Sheet(trimRails,v==0?enamel:frame,keel,trim,Pane(t,v)+offset,Pane(u,v)+offset,Inner(u,v),Inner(t,v),normal,.06f);
                    }
                }
                // Side flat glazing and outer glazing differ in width, leaving a hollow channel visible at the corners.
                float[] zz={-30.505f,-29.10f,-27.69f,-26.28f,-24.76f};
                float[] lowerX={5.025f,5.21f,5.34f,5.385f,5.37f};
                float[] upperX={5.25f,5.75f,5.90f,5.928f,5.71f};
                float[] top={6.83f,6.81f,6.82f,6.86f,6.80f};
                for(int i=0;i<zz.Length-1;i++)
                {
                    float za=zz[i],zb=zz[i+1];
                    Sheet(trimRails,enamel,keel,frame,new(side*4.32f,5.43f,za),new(side*4.32f,5.43f,zb),
                        new(side*lowerX[i+1],5.49f,zb),new(side*lowerX[i],5.49f,za),Vector3.up,.075f);
                    Sheet(trimRails,frame,outer,trim,new(side*4.32f,6.91f,za),new(side*4.32f,6.91f,zb),
                        new(side*upperX[i+1],top[i+1],zb),new(side*upperX[i],top[i],za),Vector3.down,.072f);
                }
            }
            Save(shell,true); Save(trimRails,true);
        }

        static float Outside(float z)
        {
            float[] zz={-16.2f,-13,-8,-1,4.4f,8.2f};
            float[] xx={6.97f,7.23f,7.42f,7.46f,7.36f,6.91f};
            int i=0;while(i<zz.Length-2 && z>zz[i+1])i++;
            return Mathf.Lerp(xx[i],xx[i+1],Mathf.InverseLerp(zz[i],zz[i+1],z));
        }

        static void FitRooms()
        {
            foreach(int side in new[]{-1,1})
            {
                string hand=side<0?"Port":"Starboard";
                // Use the physical cuts, not the bounds of individual decorative coamings.
                FitWindow(hand+" process window return",side,-15.86f,-8.22f,3.64f,.16f,2.68f,.13f,3.56f);
                FitWindow(hand+" observation window return",side,-8.08f,4.47f,4.50f,.16f,3.80f,.13f,4.43f);
                FitWindow(hand+" containment window return",side,4.66f,8.115f,4.59f,.86f,3.65f,.82f,3.96f);
            }
        }

        static void FitWindow(string label,int side,float za,float zb,float height,float outerLow,float outerHigh,float innerLow,float innerHigh)
        {
            var bay=Part(label,new(side*6.43f,height*.5f,(za+zb)*.5f));
            const float cabin=5.908f;
            var up=Vector3.up;
            int steps=Mathf.CeilToInt((zb-za)/1.15f);
            Vector3 P(float x,float y,float z)=>new(side*x,y,z);
            for(int i=0;i<steps;i++)
            {
                float z0=Mathf.Lerp(za,zb,(float)i/steps),z1=Mathf.Lerp(za,zb,(i+1f)/steps);
                float e0=Outside(z0),e1=Outside(z1);
                // The lower deck return has a visible bevel at the pane and a painted tread further out.
                float breakX=6.125f;
                Sheet(bay,trim,frame,frame,P(cabin,innerLow,z0),P(cabin,innerLow,z1),P(breakX,innerLow+.012f,z1),P(breakX,innerLow+.012f,z0),up,.062f);
                Sheet(bay,enamel,keel,frame,P(breakX,innerLow+.012f,z0),P(breakX,innerLow+.012f,z1),P(e1,outerLow+.011f,z1),P(e0,outerLow+.011f,z0),up,.083f);
                Sheet(bay,frame,outer,frame,P(cabin,innerHigh,z0),P(cabin,innerHigh,z1),P(e1,outerHigh-.016f,z1),P(e0,outerHigh-.016f,z0),-up,.092f);
                // These liners close the hollow hull thickness when looking down past the floor edge or up past a transom.
                Sheet(bay,deck,keel,frame,P(5.93f,-.027f,z0),P(5.93f,-.027f,z1),P(e1-.12f,-.11f,z1),P(e0-.12f,-.11f,z0),up,.10f);
                Sheet(bay,ceiling,outer,frame,P(5.91f,height-.012f,z0),P(5.91f,height-.012f,z1),P(e1-.12f,height-.048f,z1),P(e0-.12f,height-.048f,z0),-up,.082f);
            }
            foreach(float z in new[]{za,zb})
            {
                var n=z==za?Vector3.forward:Vector3.back;float outside=Outside(z);
                Sheet(bay,frame,outer,trim,P(cabin,innerLow,z),P(cabin,innerHigh,z),P(outside,outerHigh,z),P(outside,outerLow,z),n,.08f);
            }
            Save(bay,true);
        }
    }
}


