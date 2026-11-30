using System;
using System.IO;
using System.Linq;
using Raid.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Raid.Nereid.Editor
{
    public static partial class NereidEditabilityProof
    {
        public static async void VerifyCopy()
        {
            try
            {
                string dir=DirectoryArgument();
                proof=JsonUtility.FromJson<Evidence>(File.ReadAllText(Path.Combine(dir,"editability.json")));
                Expect(proof.status=="saved","Run ApplyCopy first. Status: "+proof.status);
                proof.verifyProcess=ProcessStamp();
                Expect(proof.applyProcess!=proof.verifyProcess,"Restart Unity between editing and verification.");
                SourcesIntact();
                var scene=EditorSceneManager.OpenScene(proof.scene);
                var stage=PrefabStageUtility.OpenPrefab(proof.room);
                Expect(stage==PrefabStageUtility.GetCurrentPrefabStage() && stage.assetPath==proof.room,"Copied room did not reopen in Prefab Mode.");
                VerifyRoom(stage.prefabContentsRoot.transform);proof.prefabReopened=true;
                await Film(Part(stage.prefabContentsRoot.transform,PanelName),2.5f,"08-reopened-prefab",4);
                StageUtility.GoToMainStage();
                scene=EditorSceneManager.OpenScene(proof.scene);
                Expect(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(Room(scene).gameObject)==proof.room,"Copied scene lost its workshop link.");
                VerifyRoom(Room(scene));VerifyShip(scene);proof.sceneReopened=true;
                var station=Monitor(scene);
                await Film(station.transform,2.4f,"09-reopened-monitor",3,station.screenAnchor.position,station.screenAnchor);
                proof.previousPlayScene=AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene);
                string[] args=Environment.GetCommandLineArgs();
                string Value(string key)
                {
                    int i=Array.IndexOf(args,key);return i>=0 && i+1<args.Length?args[i+1]:null;
                }
                string save=Value("-raid-save");
                Expect(args.Contains("-raid-host") && Guid.TryParse(Value("-raid-profile"),out _) && !string.IsNullOrEmpty(save) &&
                    string.Equals(Path.GetDirectoryName(Path.GetFullPath(save)),dir,StringComparison.OrdinalIgnoreCase) && !File.Exists(save),
                    "VerifyCopy requires -raid-host, a disposable -raid-profile GUID and a new -raid-save file inside the evidence folder.");
                proof.status="entering Play Mode";Write();
                EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>(proof.scene);
                SessionState.SetString(PlayKey,dir);
                SessionState.SetString(ExitKey,"");
                EditorApplication.EnterPlaymode();
            }
            catch(Exception e){Fail(e);}
        }

        [InitializeOnLoadMethod]
        static void RegisterProofResume()
        {
            EditorApplication.playModeStateChanged-=Transition;EditorApplication.playModeStateChanged+=Transition;
            if(EditorApplication.isPlaying && !string.IsNullOrEmpty(SessionState.GetString(PlayKey,"")))
                EditorApplication.delayCall+=StartRuntimeCheck;
        }
        static void Transition(PlayModeStateChange change)
        {
            string directory=SessionState.GetString(PlayKey,"");
            if(string.IsNullOrEmpty(directory))return;
            if(change==PlayModeStateChange.EnteredPlayMode)StartRuntimeCheck();
            if(change!=PlayModeStateChange.EnteredEditMode)return;
            proof=JsonUtility.FromJson<Evidence>(File.ReadAllText(Path.Combine(directory,"editability.json")));
            EditorSceneManager.playModeStartScene=string.IsNullOrEmpty(proof.previousPlayScene)?null:AssetDatabase.LoadAssetAtPath<SceneAsset>(proof.previousPlayScene);
            string outcome=SessionState.GetString(ExitKey,"");
            SessionState.EraseString(PlayKey);SessionState.EraseString(ExitKey);
            if(!int.TryParse(outcome,out int code)){proof.status="failed";proof.error="Play Mode ended before the owned camera was verified.";Write();code=1;}
            int result=code;EditorApplication.delayCall+=()=>EditorApplication.Exit(result);
        }
        static double deadline;
        static bool watching;
        static void StartRuntimeCheck()
        {
            if(watching)return;
            string dir=SessionState.GetString(PlayKey,"");
            if(string.IsNullOrEmpty(dir))return;
            watching=true;proof=JsonUtility.FromJson<Evidence>(File.ReadAllText(Path.Combine(dir,"editability.json")));
            deadline=EditorApplication.timeSinceStartup+90;
            EditorApplication.update+=CheckRuntime;
        }
        static async void CheckRuntime()
        {
            try
            {
                var player=UiRoot.Instance?UiRoot.Instance.Context.Player:null;
                if(!EditorApplication.isPlaying || !player || !player.IsOwner || Time.frameCount<8)
                {
                    Expect(EditorApplication.timeSinceStartup<deadline,"The QA scene failed to start an owned diver in 90 seconds.");return;
                }
                EditorApplication.update-=CheckRuntime;
                var scene=SceneManager.GetActiveScene();var room=Room(scene);
                VerifyRoom(room);VerifyShip(scene);
                UiQaProbe.CapturePeerCamera(FileAt("play-camera.png"),960,true);
                await Film(Part(room,PanelName),3.65f,"10-live-workshop",5);
                var console=Monitor(scene);
                await Film(console.transform,2.4f,"11-live-monitor",4,console.screenAnchor.position,console.screenAnchor);
                var pipe=Pipe(scene);
                await Film(pipe.transform,2.35f,"12-live-pipe",4,pipe.transform.TransformPoint(proof.pipe));
                await Film(Outlet(scene),2.2f,"13-live-effect-nozzle",4);
                SourcesIntact();proof.playVerified=true;proof.status="passed";Write();
                Leave(0);
            }
            catch(Exception e){EditorApplication.update-=CheckRuntime;Fail(e);}
        }
    }
}
