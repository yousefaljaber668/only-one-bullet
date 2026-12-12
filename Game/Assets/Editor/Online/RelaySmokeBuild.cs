using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RelaySmokeBuild
{
    public const string ScenePath = "Assets/_Game/Networking/RelaySmoke.unity";
    [MenuItem("Jam/Online/Create Smoke Scene")]
    public static void CreateScene()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode");
        if (File.Exists(ScenePath)) return;
        var previous = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
        var camera = new GameObject("Camera").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.08f,.1f,.14f);
        new GameObject("Relay Smoke").AddComponent<OneBullet.RelayBrowserSmoke>();
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorSceneManager.CloseScene(scene, true);
        UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous);
    }
    [MenuItem("Jam/Online/Build Browser Smoke")]
    public static void Build()
    {
        CreateScene();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[]{ScenePath}, target = BuildTarget.WebGL,
            locationPathName = "Builds/OnlineSmoke", options = BuildOptions.Development
        });
        Directory.CreateDirectory("../LocalAudit/Online");
        File.WriteAllText("../LocalAudit/Online/build-result.json", JsonUtility.ToJson(new Result {
            result=report.summary.result.ToString(), errors=report.summary.totalErrors,
            warnings=report.summary.totalWarnings, bytes=report.summary.totalSize
        }, true));
        if (report.summary.result != BuildResult.Succeeded) throw new Exception("Online smoke build failed");
    }
    [Serializable] class Result { public string result; public int errors, warnings; public ulong bytes; }
}
