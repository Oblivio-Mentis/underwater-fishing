using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
public static class BuildLab {
    public static void Build() {
        var settings=SteamAudio.SteamAudioSettings.Singleton;
        settings.SOFAFiles=Array.Empty<SteamAudio.SOFAFile>();
        EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        var camera = new GameObject("Listener").AddComponent<Camera>();
        camera.gameObject.AddComponent<AudioListener>();
        camera.gameObject.AddComponent<SpatialAB>();
        EditorSceneManager.SaveScene(scene, "Assets/SpatialAB.unity");
        PlayerSettings.companyName="Audio01Lab";
        PlayerSettings.productName="SpatialAB";
        PlayerSettings.runInBackground=true;
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes=new[]{"Assets/SpatialAB.unity"}, target=BuildTarget.StandaloneWindows64,
            locationPathName=Environment.GetEnvironmentVariable("AUDIO01_LAB_EXE"), options=BuildOptions.Development });
        if(report.summary.result!=BuildResult.Succeeded)throw new Exception(report.summary.result.ToString());
        string output=Path.GetDirectoryName(report.summary.outputPath);
        foreach (string notice in new[] {"SteamAudio-LICENSE.md","SteamAudio-THIRDPARTY.md"})
            File.Copy(Path.Combine(Application.dataPath,"..",notice),Path.Combine(output,notice),true);
    }
}