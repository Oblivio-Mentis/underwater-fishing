using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Raid.Editor
{
    // Produces regular editable materials, meshes and prefabs. The rigged GLBs are the art masters.
    public static class TripoFaunaBake
    {
        const string Root="Assets/_Game/Fishing/TripoFauna";
        const string Prefabs=Root+"/Resources/TripoFauna";
        const string Old="Assets/_Game/Threats/DefenseCreatures/Resources/DefensePredators/";
        [Serializable] class Geometry { public float[] xyz,normals,uv,weights; public int[] joints,faces; }
        [Serializable] class Specimen { public string species; public string[] names; public int[] parents; public float[] pivots; public Geometry mesh,lod; }
        static Vector3 Point(float[] array,int i)=>new(array[i*3],array[i*3+1],array[i*3+2]);

        [MenuItem("RAID/Art/Import prepared Tripo fauna")]
        public static void Bake()
        {
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-raidFaunaInput");
            var input=at>=0?args[at+1]:EditorUtility.OpenFolderPanel("Prepared Tripo fauna","","");
            if(string.IsNullOrEmpty(input))return;
            Directory.CreateDirectory(Prefabs);
            AssetDatabase.Refresh();
            foreach(var file in Directory.GetFiles(input,"mesh.json",SearchOption.AllDirectories))
                Bake(JsonUtility.FromJson<Specimen>(File.ReadAllText(file)),Path.GetDirectoryName(file));
            AssetDatabase.SaveAssets();
        }

        static void Bake(Specimen model,string folder)
        {
            string species=model.species, output=Root+"/"+species;
            Directory.CreateDirectory(output);
            var material=Paint(folder,output,species);
            bool predator=Enum.TryParse(species,out DefenseSpecies kind);
            var original=predator?AssetDatabase.LoadAssetAtPath<GameObject>(Old+species+".prefab"):null;
            // Copy the named gameplay markers (jaw, suction pad, fins and squid arms) into
            // the new prefab. Existing VFX, tongue and passive ragdoll address these markers.
            var root=new GameObject(species);
            try
            {
                var drivers=new List<Transform>();
                if(original)
                    foreach(Transform child in original.transform) CopyDriver(child,root.transform,drivers);
                var reference=original?original.GetComponent<SkinnedMeshRenderer>().sharedMesh.bounds:default;
                var geo=model.mesh;
                var raw=new Bounds(Point(geo.xyz,0),Vector3.zero);
                for(int i=3;i<geo.xyz.Length;i+=3)raw.Encapsulate(Point(geo.xyz,i/3));
                (float aft,float front)=species switch
                {
                    "Needlefish"=>(-.78f,.78f),"Sailray"=>(-.88f,.50f),"NetEel"=>(-3.70f,.65f),
                    "Bristlefish"=>(-.77f,.58f),"Lanternfish"=>(-.75f,.54f),
                    _ when original=>(reference.min.z,reference.max.z),_=>(-.5f,.5f)
                };
                float length=(front-aft)/raw.size.z;
                var scale=Vector3.one*length;
                if(species=="Sailray")scale.x=1.82f/raw.size.x;
                if(original)
                {
                    // Fit legacy strike volumes and shield clearance, keeping the new painted silhouette.
                    scale.x=reference.size.x/raw.size.x;
                    scale.y=reference.size.y/raw.size.y;
                }
                var centre=new Vector3(0,original?reference.center.y:0,(aft+front)*.5f);
                Vector3 Fit(Vector3 v)=>centre+Vector3.Scale(v-raw.center,scale);
                Mesh MakeMesh(Geometry g)
                {
                    int count=g.xyz.Length/3;
                    var points=new Vector3[count];var normals=new Vector3[count];var uv=new Vector2[count];
                    for(int i=0;i<count;i++)
                    {
                        points[i]=Fit(Point(g.xyz,i));
                        var n=Point(g.normals,i);
                        normals[i]=new Vector3(n.x/scale.x,n.y/scale.y,n.z/scale.z).normalized;
                        uv[i]=new Vector2(g.uv[i*2],g.uv[i*2+1]);
                    }
                    var mesh=new Mesh();
                    if(count>65535)mesh.indexFormat=IndexFormat.UInt32;
                    mesh.vertices=points;mesh.normals=normals;mesh.uv=uv;mesh.triangles=g.faces;
                    mesh.RecalculateTangents();mesh.RecalculateBounds();return mesh;
                }
                var surface=MakeMesh(geo);
                var rig=root.AddComponent<TripoSwimRig>();
                rig.skin=root.AddComponent<SkinnedMeshRenderer>();
                rig.skin.sharedMaterial=material;
                rig.joints=new Transform[model.names.Length];rig.bindPoints=new Vector3[rig.joints.Length];
                rig.enabled=original!=null;
                rig.poseDrivers=original?new Transform[rig.joints.Length]:Array.Empty<Transform>();
                rig.driverOffsets=new Vector3[rig.poseDrivers.Length];
                var armature=new GameObject("Tripo armature").transform;armature.SetParent(root.transform,false);
                var bind=new Matrix4x4[rig.joints.Length];
                for(int i=0;i<rig.joints.Length;i++)
                {
                    var joint=new GameObject(model.names[i].Replace("tripo::","")).transform;
                    joint.SetParent(model.parents[i]<0?armature:rig.joints[model.parents[i]],false);
                    var p=Fit(Point(model.pivots,i));
                    joint.position=p;rig.joints[i]=joint;rig.bindPoints[i]=p;
                    bind[i]=joint.worldToLocalMatrix;
                    if(original)
                    {
                        var driver=Driver(model.names[i],p,drivers,root.transform,kind);
                        rig.poseDrivers[i]=driver;rig.driverOffsets[i]=driver.InverseTransformPoint(p);
                    }
                }
                if(original && kind==DefenseSpecies.Abductor)
                {
                    int head=Array.FindIndex(model.names,n=>n.EndsWith("Head_0",StringComparison.Ordinal));
                    if (head >= 0)
                    {
                        var arms = root.AddComponent<SquidArmMotion>();
                        arms.head = rig.joints[head];
                        arms.crown = arms.head.parent;
                        arms.body = root.transform.Find("Body");
                    }
                    rig.beak=head>=0?rig.bindPoints[head]:root.transform.Find("MouthSocket").localPosition;
                    root.transform.Find("MouthSocket").localPosition=rig.beak;
                    rig.armFlex=rig.bindPoints.Select(p=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(rig.beak.z,front,p.z))).ToArray();
                }
                var weights=new BoneWeight[surface.vertexCount];
                for(int i=0;i<weights.Length;i++)
                {
                    int k=i*4;var w=geo.weights;var b=geo.joints;
                    weights[i]=new BoneWeight {boneIndex0=b[k],boneIndex1=b[k+1],boneIndex2=b[k+2],boneIndex3=b[k+3],
                        weight0=w[k],weight1=w[k+1],weight2=w[k+2],weight3=w[k+3]};
                }
                surface.boneWeights=weights;surface.bindposes=bind;
                surface=Save(surface,output+"/Swim.asset");
                rig.skin.sharedMesh=surface;
                rig.skin.bones=rig.joints;rig.skin.rootBone=root.transform;
                var bounds=surface.bounds; bounds.Expand(bounds.size*.55f+Vector3.one*.55f);
                rig.skin.localBounds=bounds;rig.skin.shadowCastingMode=ShadowCastingMode.Off;
                rig.nose=surface.vertices.OrderByDescending(p=>p.z).First();
                var lod=MakeMesh(model.lod);
                if(original)
                {
                    var oldSchool=Nereid.DefenseAtmosphereView.Stock.silhouetteMeshes[(int)kind];
                    // The authored paired eye patches keep the distant glow and its two halo centres.
                    var previous=AssetDatabase.LoadAssetAtPath<Mesh>(
                        "Assets/_Game/Threats/DefenseCreatures/Tripo/"+kind+"Shoal.asset");
                    AddEyes(lod,previous?previous:oldSchool);
                }
                rig.shoalMesh=Save(lod,output+"/Shoal.asset");
                BakeDistantSkin(rig,output);
                if(original)
                {
                    Nereid.DefenseAtmosphereView.Stock.silhouetteMeshes[(int)kind]=rig.shoalMesh;
                    EditorUtility.SetDirty(Nereid.DefenseAtmosphereView.Stock);
                }
                if(species=="Remora")
                {
                    SaveRemoraPart(surface,material,output,true);
                    SaveRemoraPart(surface,material,output,false);
                }
                if(CatchFishModel.Supports(species)) CatchSurfaces(root,rig,output);
                PrefabUtility.SaveAsPrefabAsset(root,Prefabs+"/"+species+".prefab");
                Debug.Log($"[Tripo fauna] {species}: {geo.faces.Length/3} triangles, {rig.joints.Length} weighted joints");
            }
            finally {Object.DestroyImmediate(root);}
        }

        static void CopyDriver(Transform source,Transform parent,List<Transform> drivers)
        {
            var t=new GameObject(source.name).transform;t.SetParent(parent,false);
            t.localPosition=source.localPosition;t.localRotation=source.localRotation;t.localScale=source.localScale;
            if(t.name!="MouthSocket")drivers.Add(t);
            foreach(Transform child in source)CopyDriver(child,t,drivers);
        }
        static Transform Driver(string name,Vector3 p,List<Transform> drivers,Transform root,DefenseSpecies species)
        {
            if(name.EndsWith("Root",StringComparison.Ordinal))return root.Find("Body");
            if(species!=DefenseSpecies.Abductor && p.z<-.26f && name.Contains("Tail"))
                return name.EndsWith("_0",StringComparison.Ordinal)?root.Find("Tail"):root.Find("Tail/TailTip");
            if(species!=DefenseSpecies.Abductor && name.Contains("Spine"))
                return p.z<-.50f?root.Find("Tail"):root.Find("Body");
            return drivers.OrderBy(t=>(t.position-p).sqrMagnitude).First();
        }
        [MenuItem("RAID/Art/Rebuild distant fish skins")]
        public static void BakeExistingDistantSkins()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { Prefabs }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var go = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (!go.TryGetComponent<TripoSwimRig>(out var rig)) continue;
                    BakeDistantSkin(rig,Root+"/"+go.name);
                    PrefabUtility.SaveAsPrefabAsset(go,path);
                }
                finally { PrefabUtility.UnloadPrefabContents(go); }
            }
            AssetDatabase.SaveAssets();
        }

        static void BakeDistantSkin(TripoSwimRig rig, string output)
        {
            var full = rig.skin.sharedMesh;
            var shoal = rig.shoalMesh;
            if (!full || !shoal || shoal.GetIndexCount(0) >= full.GetIndexCount(0)) return;
            var far = Object.Instantiate(shoal);
            far.name = "Distant swim";
            // Secondary shoal submeshes carry eye markings for the silhouette shader.
            // The skinned material uses the species' own painted eyes and UVs.
            far.subMeshCount = 1;
            var vertices = far.vertices;
            var source = full.vertices;
            var weights = full.boneWeights;
            var colors = full.colors32;
            var distantWeights = new BoneWeight[vertices.Length];
            var distantColors = new Color32[vertices.Length];
            for (int i=0; i<vertices.Length; i++)
            {
                int nearest=0;
                float best=float.PositiveInfinity;
                for (int j=0; j<source.Length; j++)
                {
                    float distance=(vertices[i]-source[j]).sqrMagnitude;
                    if (distance >= best) continue;
                    best=distance;
                    nearest=j;
                }
                distantWeights[i]=weights[nearest];
                distantColors[i]=colors.Length==source.Length ? colors[nearest] : new Color32(255,255,255,255);
            }
            far.colors32=distantColors;
            far.bindposes=full.bindposes;
            far.boneWeights=distantWeights;
            far.bounds=full.bounds;
            rig.fullSkin=full;
            rig.distantSkin=Save(far,output+"/DistantSwim.asset");
        }

        static void CatchSurfaces(GameObject root,TripoSwimRig rig,string folder)
        {
            var surface=rig.skin.sharedMesh;
            var verts=surface.vertices;var faces=surface.triangles;
            var bodyFaces=new List<int>();var tailFaces=new List<int>();
            for(int i=0;i<faces.Length;i+=3)
            {
                float z=(verts[faces[i]].z+verts[faces[i+1]].z+verts[faces[i+2]].z)/3;
                var ids=z<-.43f?tailFaces:bodyFaces;
                ids.Add(faces[i]);ids.Add(faces[i+1]);ids.Add(faces[i+2]);
            }
            var body=new Mesh {vertices=verts,triangles=bodyFaces.ToArray()};
            root.AddComponent<MeshFilter>().sharedMesh=Save(body,folder+"/Body contact.asset");
            var tail=new GameObject("Caudal fin").transform;
            tail.SetParent(root.transform,false);tail.localPosition=Vector3.back*.43f;
            var caudal=new Mesh {vertices=verts.Select(v=>v-tail.localPosition).ToArray(),triangles=tailFaces.ToArray()};
            tail.gameObject.AddComponent<MeshFilter>().sharedMesh=Save(caudal,folder+"/Tail contact.asset");
            rig.flankRings=new Vector3[12];
            for(int i=0;i<rig.flankRings.Length;i++)
            {
                float z=Mathf.Lerp(-.51f,.08f,i/11f);
                var slice=verts.Where(p=>Mathf.Abs(p.z-z)<.037f).ToArray();
                rig.flankRings[i]=new Vector3(z,slice.Length==0?.02f:slice.Max(p=>Mathf.Abs(p.x)),
                                                  slice.Length==0?.02f:slice.Max(p=>Mathf.Abs(p.y)));
            }
        }
        static void SaveRemoraPart(Mesh skin,Material pigment,string path,bool head)
        {
            var mesh=Object.Instantiate(skin);
            var v=mesh.vertices;var indices=mesh.triangles;var faces=new List<int>();
            for(int i=0;i<indices.Length;i+=3)
            {
                float z=(v[indices[i]].z+v[indices[i+1]].z+v[indices[i+2]].z)/3;
                if((z>.10f)==head){faces.Add(indices[i]);faces.Add(indices[i+1]);faces.Add(indices[i+2]);}
            }
            mesh.triangles=faces.ToArray();
            string name=head?"Remora ink head":"Remora ink tail";
            var part=new GameObject(name);
            try
            {
                part.AddComponent<MeshFilter>().sharedMesh=Save(mesh,path+"/"+name+".asset");
                part.AddComponent<MeshRenderer>().sharedMaterial=pigment;
                Directory.CreateDirectory(Root+"/Resources/TripoFragments");
                AssetDatabase.Refresh();
                PrefabUtility.SaveAsPrefabAsset(part,Root+"/Resources/TripoFragments/"+name+".prefab");
            }
            finally{Object.DestroyImmediate(part);}
        }

        static void AddEyes(Mesh mesh,Mesh reference)
        {
            var old=reference.vertices;var oldNormals=reference.normals;var oldColors=reference.colors;
            var points=mesh.vertices.ToList();var normals=mesh.normals.ToList();var uv=mesh.uv.ToList();var body=mesh.triangles;
            var colors=points.Select(p=>Color.Lerp(new Color(.09f,.14f,.17f),new Color(.23f,.32f,.34f),
                Mathf.InverseLerp(mesh.bounds.max.y,mesh.bounds.min.y,p.y))).ToList();
            var eyes=new List<int>();
            var eyeIndices=reference.GetIndices(1);
            var offsets=new Vector3[2];
            // The old rig supplies the markings. Align each patch to the new flank,
            // or a bright eye can hang in open water beside a differently shaped head.
            var guide=new GameObject("Shoal eye projection"){hideFlags=HideFlags.HideAndDontSave};
            try
            {
                var hull=guide.AddComponent<MeshCollider>();
                hull.sharedMesh=mesh;
                for(int side=0;side<2;side++)
                {
                    var patch=eyeIndices.Where(i=>(old[i].x>=0)==(side==1)).ToArray();
                    if(patch.Length==0)continue;
                    var center=patch.Aggregate(Vector3.zero,(sum,i)=>sum+old[i])/patch.Length;
                    offsets[side]=FlankOffset(hull,center,side==0?-1:1);
                }
            }
            finally {Object.DestroyImmediate(guide);}
            foreach(int i in eyeIndices)
            {
                eyes.Add(points.Count);points.Add(old[i]+offsets[old[i].x<0?0:1]);
                normals.Add(oldNormals[i]);colors.Add(oldColors[i]);uv.Add(Vector2.zero);
            }
            mesh.Clear();mesh.SetVertices(points);mesh.SetNormals(normals);mesh.SetColors(colors);mesh.SetUVs(0,uv);
            mesh.subMeshCount=2;mesh.SetTriangles(body,0);mesh.SetTriangles(eyes,1);mesh.RecalculateBounds();
        }
        static Vector3 FlankOffset(MeshCollider hull,Vector3 center,int side)
        {
            float length=hull.sharedMesh.bounds.size.z;
            float outer=Mathf.Max(Mathf.Abs(hull.bounds.min.x),Mathf.Abs(hull.bounds.max.x))+1;
            for(int ring=0;ring<22;ring++)
            for(int step=0;step<(ring==0?1:16);step++)
            {
                float angle=step*Mathf.PI/8;
                var at=new Vector3(0,center.y,center.z)+
                    new Vector3(0,-Mathf.Sin(angle),Mathf.Cos(angle))*(ring*length*.013f);
                if(!hull.Raycast(new Ray(at-Vector3.right*outer,Vector3.right),out var left,outer*2) ||
                    !hull.Raycast(new Ray(at+Vector3.right*outer,Vector3.left),out var right,outer*2) ||
                    left.point.x>=-length*.025f || right.point.x<=length*.025f)continue;
                return (side<0?left.point:right.point)+Vector3.right*(side*.014f)-center;
            }
            return Vector3.zero;
        }

        static Material Paint(string folder,string output,string species)
        {
            var mat=new Material(Shader.Find("RAID/Nereid Predator Hide"));
            var light=species switch
            {
                "Lanternfish"=>(new Color(.20f,.98f,.76f),.78f),
                "NetEel" or "Rammer"=>(new Color(1f,.55f,.18f),.34f),
                "Abductor" or "Remora"=>(new Color(1f,.37f,.36f),.29f),
                "DeepShoal"=>(new Color(.16f,.92f,.88f),.55f),
                _=>(new Color(.54f,.81f,1f),.07f)
            };
            mat.SetColor("_LuminousTint",light.Item1);
            mat.SetFloat("_LuminousStrength",light.Item2);
            mat.SetFloat("_PigmentLift",species is "Abductor" or "Remora"?.36f:.13f);
            mat.EnableKeyword("_TRIPO_SKIN");mat.SetFloat("_PaintedSkin",1);
            foreach(var (name,key) in new[]{("Color","_PaintMap"),("NormalGL","_FineNormal"),("ORM","_SurfaceMap")})
            {
                string file=Directory.GetFiles(folder,name+".*").Single();
                string path=output+"/"+Path.GetFileName(file);File.Copy(file,path,true);
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                var imp=(TextureImporter)AssetImporter.GetAtPath(path);
                imp.sRGBTexture=name=="Color";
                imp.textureType=name=="NormalGL"?TextureImporterType.NormalMap:TextureImporterType.Default;
                imp.maxTextureSize=species.Contains("Shoal")?512:1024;
                imp.mipmapEnabled=true;imp.SaveAndReimport();
                mat.SetTexture(key,AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            }
            return Save(mat,output+"/Skin.mat");
        }
        static T Save<T>(T asset,string path) where T:Object
        {
            asset.name=Path.GetFileNameWithoutExtension(path);
            var existing=AssetDatabase.LoadAssetAtPath<T>(path);
            if(!existing){AssetDatabase.CreateAsset(asset,path);return asset;}
            EditorUtility.CopySerialized(asset,existing);EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(asset);return existing;
        }
    }
}
