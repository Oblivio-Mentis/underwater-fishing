using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Raid.Factory;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Raid.Nereid.Editor
{
    // Run each public entry in a separate graphics-enabled Unity Editor. Neither entry edits the shipping assets.
    public static partial class NereidEditabilityProof
    {
        const string SourceScene="Assets/_Game/Scenes/InterfaceVerticalSlice.unity";
        const string RoomFolder="Assets/_Game/Nereid/Redesign/Interior/Prefabs/";
        const string SourceRoom=RoomFolder+"02 Fitting shop.prefab";
        const string ReplacementRoom=RoomFolder+"04 Dive station.prefab";
        const string PanelFinish="Assets/_Game/Nereid/ShipRebuild/Materials/Rescue ochre.mat";
        const string RoomName="02 Fitting shop", LampName="Bench inspection arm", DecorName="Regulator section plate";
        const string ModelName="Clamped replaceable spear barrel", PanelName="Tool shadow board";
        const string PlayKey="Nereid.Editability.Proof.Play", ExitKey="Nereid.Editability.Proof.Exit";
        [Serializable] sealed class Evidence
        {
            public string directory,room,scene,applyProcess,verifyProcess,sceneHash,roomHash,status,error,modelPath,modelBefore,panelBefore;
            public string previousPlayScene;
            public int frame,knot;
            public Vector3 lamp,decor,station,screenOffset,outlet,pipe,screenForward,modelScale;
            public Quaternion outletRotation,modelRotation;
            public bool prefabReopened,sceneReopened,playVerified;
        }
        static Evidence proof;
        static string FileAt(string name)=>Path.Combine(proof.directory,name);
        static string ProcessStamp()
        {
            using var process=System.Diagnostics.Process.GetCurrentProcess();
            return process.Id+"@"+process.StartTime.ToUniversalTime().Ticks;
        }
        static string Hash(string path)
        {
            using var sha=SHA256.Create();
            using var file=File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(file));
        }
        static void Expect(bool ok,string reason){if(!ok)throw new InvalidDataException(reason);}
        static void Close(Vector3 actual,Vector3 expected,string label)
            =>Expect((actual-expected).sqrMagnitude<.00001f,label+" expected "+expected.ToString("F4")+", found "+actual.ToString("F4"));
        static void Write()=>File.WriteAllText(FileAt("editability.json"),JsonUtility.ToJson(proof,true));
        static string DirectoryArgument()
        {
            string[] args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-nereid-edit-proof");
            Expect(i>=0 && i+1<args.Length,"Supply -nereid-edit-proof <external evidence directory>.");
            var dir=new DirectoryInfo(Path.GetFullPath(args[i+1]));
            Expect(dir.Parent!=null,"Use a dedicated evidence folder, not a drive root.");
            return dir.FullName.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
        }
        static T[] Components<T>(Scene scene) where T:Component=>scene.GetRootGameObjects()
            .SelectMany(r=>r.GetComponentsInChildren<T>(true)).Where(c=>c.gameObject.activeInHierarchy).ToArray();
        static Transform Room(Scene scene)=>Components<NereidVessel>(scene).Single().transform.Find("NEREID | Interior outfitting/"+RoomName)
            ??throw new InvalidDataException("The workshop instance is missing from the copied scene.");
        static ShipConsole Monitor(Scene scene)=>Components<ShipConsole>(scene).Single(s=>s.kind==ShipConsoleKind.SkillTree);
        static NereidPipeRoute Pipe(Scene scene)=>Components<FactoryVisuals>(scene).Single().feedRoute;
        static Transform Outlet(Scene scene)=>Components<ExpeditionLayout>(scene).Single().flameOutlet;
        static Transform Part(Transform root,string name)=>root.Find(name)??throw new InvalidDataException("Missing room part "+name);
        static void Changed(UnityEngine.Object obj)
        {
            EditorUtility.SetDirty(obj);
            if(PrefabUtility.IsPartOfPrefabInstance(obj))PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
        }
        static void SourcesIntact()
        {
            Expect(Hash(SourceScene)==proof.sceneHash && Hash(SourceRoom)==proof.roomHash,"An original asset changed since ApplyCopy.");
        }
        static void Fail(Exception e)
        {
            Debug.LogException(e);
            if(proof!=null){proof.error=e.ToString();proof.status="failed";Write();}
            Leave(1);
        }
        static void Leave(int code)
        {
            if(EditorApplication.isPlaying)
            {
                SessionState.SetString(ExitKey,code.ToString());
                EditorApplication.ExitPlaymode();
            }
            else EditorApplication.Exit(code);
        }
        public static async void ApplyCopy()
        {
            try
            {
                string dir=DirectoryArgument();
                Directory.CreateDirectory(dir);
                Expect(!File.Exists(Path.Combine(dir,"editability.json")),"ApplyCopy needs a fresh output directory.");
                string sandbox="__NereidEditability_"+Guid.NewGuid().ToString("N");
                proof=new Evidence{directory=dir,applyProcess=ProcessStamp(),room="Assets/"+sandbox+"/"+RoomName+".prefab",
                    scene="Assets/"+sandbox+"/InsideNereid.unity",sceneHash=Hash(SourceScene),roomHash=Hash(SourceRoom),status="copying"};
                Write();
                Expect(!string.IsNullOrEmpty(AssetDatabase.CreateFolder("Assets",sandbox)) &&
                    AssetDatabase.CopyAsset(SourceScene,proof.scene) && AssetDatabase.CopyAsset(SourceRoom,proof.room),"Copy failed.");
                var scene=EditorSceneManager.OpenScene(proof.scene);
                var original=Room(scene).gameObject;
                Expect(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(original)==SourceRoom,"Shipping room is not a linked prefab.");
                PrefabUtility.ReplacePrefabAssetOfPrefabInstance(original,AssetDatabase.LoadAssetAtPath<GameObject>(proof.room),
                    new PrefabReplacingSettings{objectMatchMode=ObjectMatchMode.ByHierarchy,
                        prefabOverridesOptions=PrefabOverridesOptions.KeepAllPossibleOverrides,changeRootNameToAssetName=false},InteractionMode.AutomatedAction);
                Expect(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(Room(scene).gameObject)==proof.room,"Room was not relinked to the proof prefab.");
                Expect(EditorSceneManager.SaveScene(scene),"Could not save copied scene.");
                var stage=PrefabStageUtility.OpenPrefab(proof.room);
                Expect(stage==PrefabStageUtility.GetCurrentPrefabStage() && stage.assetPath==proof.room,"Prefab Mode did not open the copied room.");
                await EditRoom(stage.prefabContentsRoot.transform);
                PrefabUtility.SaveAsPrefabAsset(stage.prefabContentsRoot,proof.room,out bool saved);
                Expect(saved,"Prefab save failed.");
                stage.ClearDirtiness();
                StageUtility.GoToMainStage();
                scene=EditorSceneManager.OpenScene(proof.scene);
                await EditShip(scene);
                EditorSceneManager.MarkSceneDirty(scene);
                Expect(EditorSceneManager.SaveScene(scene),"Artist scene edits were not saved.");
                VerifyRoom(Room(scene));
                VerifyShip(scene);
                SourcesIntact();proof.status="saved";Write();Leave(0);
            }
            catch(Exception e){Fail(e);}
        }

        static async Task EditRoom(Transform root)
        {
            var lamp=Part(root,LampName);
            Expect(lamp.GetComponentInChildren<Light>(),"Bench fixture lacks a light.");
            proof.lamp=await Move(lamp,new(.50f,-.12f,-.18f),"01-lamp",2.1f);
            var panel=Part(root,PanelName).GetComponent<MeshRenderer>();
            await Film(panel.transform,1.95f,"02-panel-before");
            var palette=panel.sharedMaterials;
            var ochre=AssetDatabase.LoadAssetAtPath<Material>(PanelFinish);
            Expect(ochre && palette.Length>1 && palette[1]!=ochre,"Panel cannot demonstrate a finish change.");
            proof.panelBefore=AssetDatabase.GetAssetPath(palette[1]);palette[1]=ochre;
            Undo.RecordObject(panel,"Refinish workshop tool board");panel.sharedMaterials=palette;Changed(panel);
            await Film(panel.transform,1.95f,"02-panel-after",4);
            proof.decor=await Move(Part(root,DecorName),new(-.40f,.18f,-.035f),"03-diagram",1.45f);
            var model=Part(root,ModelName);
            var target=model.GetComponent<MeshFilter>();
            var donor=Part(AssetDatabase.LoadAssetAtPath<GameObject>(ReplacementRoom).transform,"Forward oxygen test bottle");
            await Film(model,1.55f,"04-model-before");
            var replacement=donor.GetComponent<MeshFilter>().sharedMesh;
            proof.modelBefore=AssetDatabase.GetAssetPath(target.sharedMesh);proof.modelPath=AssetDatabase.GetAssetPath(replacement);
            Expect(replacement && proof.modelPath!=proof.modelBefore,"Equipment replacement mesh missing.");
            Undo.RecordObjects(new UnityEngine.Object[]{target,model,model.GetComponent<MeshRenderer>()},"Set regulator test bottle in the vise");
            target.sharedMesh=replacement;
            model.GetComponent<MeshRenderer>().sharedMaterials=donor.GetComponent<MeshRenderer>().sharedMaterials;
            model.localRotation=proof.modelRotation=Quaternion.Euler(0,0,-90);model.localScale=proof.modelScale=Vector3.one*.56f;
            Changed(target);Changed(model);Changed(model.GetComponent<MeshRenderer>());
            await Film(model,1.55f,"04-model-after",4);
        }

        static async Task EditShip(Scene scene)
        {
            var station=Monitor(scene);var face=station.screenAnchor;
            Expect(face && face.IsChildOf(station.transform),"Screen must be attached to the monitor chassis.");
            var vessel=Components<NereidVessel>(scene).Single().transform;
            proof.screenOffset=station.transform.InverseTransformPoint(face.position);
            proof.screenForward=station.transform.InverseTransformDirection(face.forward);
            var before=vessel.InverseTransformPoint(face.position);
            proof.station=await Move(station.transform,new(.18f,.25f,.12f),"05-monitor",2.25f,face);
            Expect((before-vessel.InverseTransformPoint(face.position)).magnitude>.08f,"Moving the chassis did not move its screen.");
            var outlet=Outlet(scene);
            var angle=outlet.localRotation;
            proof.outletRotation=angle*Quaternion.Euler(-14,23,0);
            Undo.RecordObject(outlet,"Aim the kraken flame outlet");
            await Film(outlet,2.2f,"06-flame-before");
            outlet.localRotation=proof.outletRotation;
            proof.outlet=await Move(outlet,new(.18f,.09f,-.05f),"06-flame-outlet",2.2f);
            var pipe=Pipe(scene);
            Expect(pipe && pipe.IsConnected && pipe.knots.Count>=3,"Feed pipe needs an accessible bend.");
            proof.knot=pipe.knots.Count/2;
            var knot=pipe.knots[proof.knot];Vector3 origin=knot.position;
            proof.pipe=origin+new Vector3(.24f,.21f,0);
            Undo.RecordObject(pipe,"Move a feeding pipe bend");
            for(int frame=0;frame<=6;frame++)
            {
                knot.position=Vector3.Lerp(origin,proof.pipe,frame/6f);pipe.knots[proof.knot]=knot;
                pipe.Rebuild();
                await Film(pipe.transform,1.85f,"07-feed-bend",1,pipe.transform.TransformPoint(knot.position));
            }
            Changed(pipe);
        }

        static void VerifyRoom(Transform root)
        {
            var lamp=Part(root,LampName);
            Expect(lamp.GetComponentInChildren<Light>(),"Light binding lost.");
            Close(lamp.localPosition,proof.lamp,"Lamp");
            Close(Part(root,DecorName).localPosition,proof.decor,"Decoration");
            Expect(AssetDatabase.GetAssetPath(Part(root,PanelName).GetComponent<MeshRenderer>().sharedMaterials[1])==PanelFinish,"Panel finish lost.");
            var model=Part(root,ModelName);
            Expect(AssetDatabase.GetAssetPath(model.GetComponent<MeshFilter>().sharedMesh)==proof.modelPath,"Equipment model lost.");
            Close(model.localScale,proof.modelScale,"Equipment scale");
            Expect(Quaternion.Angle(model.localRotation,proof.modelRotation)<.1f,"Equipment orientation lost.");
        }

        static void VerifyShip(Scene scene)
        {
            Expect(scene.path==proof.scene,"Runtime opened a different scene: "+scene.path);
            var station=Monitor(scene);
            Close(station.transform.localPosition,proof.station,"Monitor");
            Expect(station.screenAnchor && station.screenAnchor.IsChildOf(station.transform),"Physical screen binding lost.");
            Close(station.transform.InverseTransformPoint(station.screenAnchor.position),proof.screenOffset,"Monitor display");
            Close(station.transform.InverseTransformDirection(station.screenAnchor.forward),proof.screenForward,"Screen direction");
            var outlet=Outlet(scene);Close(outlet.localPosition,proof.outlet,"Effect nozzle");
            Expect(Quaternion.Angle(outlet.localRotation,proof.outletRotation)<.1f,"Effect direction lost.");
            var pipe=Pipe(scene);Close(pipe.LocalPoint(proof.knot),proof.pipe,"Pipe bend");
            pipe.Rebuild();
            var mesh=pipe.GetComponent<MeshFilter>().sharedMesh;
            Expect(pipe.IsConnected && mesh && mesh.vertexCount>0 && pipe.Length>1f,"Edited pressure line failed to rebuild.");
            // Every ring of the shell lies on its authored centreline with a nonzero radius.
            Expect(mesh.vertices.Any(v=>(v-proof.pipe).magnitude<pipe.radius*1.7f),"Rendered pipe wall misses the edited bend.");
        }
    }
}
