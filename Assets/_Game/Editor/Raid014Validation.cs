using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Raid.Editor
{
    // Explicit batch entry points for validating the current playable scene.
    [InitializeOnLoad]
    public static class Raid014Validation
    {
        const string Scene = "Assets/_Game/Scenes/InterfaceVerticalSlice.unity";
        const string Pending = "RAID014.FishingTrial";
        static double deadline;

        static Raid014Validation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
                SessionState.SetBool(Pending, false);
                deadline = EditorApplication.timeSinceStartup + 600;
                EditorApplication.update += WaitForCrew;
            };
        }

        static void WaitForCrew()
        {
            if (EditorApplication.timeSinceStartup > deadline) { EditorApplication.Exit(3); return; }
            if (DiverMotor.ServerDivers.Count != 2 || RaidWorld.Instance == null || !RaidWorld.Instance.IsClientInitialized) return;
            EditorApplication.update -= WaitForCrew;
            FishingTrial.Begin(Path.GetFullPath("Logs/RAID014/client"), Path.GetFullPath("Logs/RAID014/fishing.json"));
            EditorApplication.update += PollTrial;
        }

        public static void Build()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = "Builds/RAID014/UnderwaterFishing.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            });
            Debug.Log($"RAID014_BUILD {report.summary.result} errors={report.summary.totalErrors} warnings={report.summary.totalWarnings}");
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("RAID014 build failed");
        }

        [MenuItem("RAID/Open current playable")]
        public static void OpenPlayable() => EditorSceneManager.OpenScene(Scene);

        public static void RunFishing()
        {
            FishCollisionChecks.Run();
            Directory.CreateDirectory("Logs/RAID014/client");
            if (File.Exists("Logs/RAID014/fishing.json")) File.Delete("Logs/RAID014/fishing.json");
            EditorSceneManager.OpenScene(Scene);
            SessionState.SetBool(Pending, true);
            EditorApplication.isPlaying = true;
        }

        static void PollTrial()
        {
            var path = "Logs/RAID014/fishing.json";
            var result = File.Exists(path) ? File.ReadAllText(path) : "";
            if (result.Contains("\"status\": \"passed\"")) EditorApplication.Exit(0);
            else if (result.Contains("\"status\": \"failed\"")) EditorApplication.Exit(2);
            else if (EditorApplication.timeSinceStartup > deadline) EditorApplication.Exit(3);
        }
    }
}
