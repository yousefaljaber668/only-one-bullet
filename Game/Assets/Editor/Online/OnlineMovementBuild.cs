using System;
using System.IO;
using System.Linq;
using OneBullet;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class OnlineMovementBuild
{
    const string ScenePath="Assets/_Game/Networking/OnlineMovement.unity";
    [MenuItem("Jam/Online/Create Movement Prototype")]
    public static void CreateScene()
    {
        if(EditorApplication.isPlaying) throw new Exception("Exit Play mode first");
        if(File.Exists(ScenePath)) return;
        var previous=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
        try
        {
            var camera=new GameObject("Camera").AddComponent<Camera>();
            camera.transform.position=new Vector3(0,26,-14); camera.transform.LookAt(Vector3.zero);
            camera.orthographic=true; camera.orthographicSize=15;
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.gray;
            var light=new GameObject("Directional Light").AddComponent<Light>();
            light.type=LightType.Directional; light.transform.rotation=Quaternion.Euler(60,-30,0);
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            if(shader==null) throw new Exception("URP Lit unavailable");
            string materialPath="Assets/_Game/Networking/DiagnosticMarker.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(material==null) { material=new Material(shader); AssetDatabase.CreateAsset(material,materialPath); }
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube); floor.name="Diagnostic arena bounds: 18m";
            floor.transform.position=new Vector3(0,-.1f,0); floor.transform.localScale=new Vector3(20,.2f,20);
            floor.GetComponent<Renderer>().sharedMaterial=material;
            // Runtime diagnostic markers use CreatePrimitive(Capsule). Keep its native
            // collider type in the build even though markers remove collision afterward.
            var preservation=GameObject.CreatePrimitive(PrimitiveType.Capsule);
            preservation.name="Preserve diagnostic CapsuleCollider";
            preservation.GetComponent<Renderer>().sharedMaterial=material;
            preservation.SetActive(false);
            var session=new GameObject("Online movement session"); session.AddComponent<RelayBrowserSmoke>();
            var movement=session.AddComponent<OnlineMovementPrototype>(); movement.markerMaterial=material;
            movement.roster=new[]{"woody","jack","peter","patrick","mike"}.Select(id=>AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/_Game/Data/OneBullet/"+id+".asset")).ToArray();
            if(movement.roster.Any(c=>c==null)) throw new Exception("Missing roster data");
            EditorSceneManager.SaveScene(scene,ScenePath); AssetDatabase.SaveAssets();
        }
        finally { EditorSceneManager.CloseScene(scene,true); UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous); }
    }
    public static void ValidateRules()
    {
        var start=new Vector3(0,1,0);
        var diagonal=MovementSimulation.Step(start,Vector2.one,5,.05f);
        if(Mathf.Abs(Vector3.Distance(start,diagonal)-.25f)>.0001f) throw new Exception("Diagonal speed exploit");
        if(MovementSimulation.Sanitize(new Vector2(float.NaN,1))!=Vector2.zero) throw new Exception("NaN accepted");
        if(MovementSimulation.Sanitize(new Vector2(float.PositiveInfinity,1))!=Vector2.zero) throw new Exception("Infinity accepted");
        var oversized=MovementSimulation.Step(start,new Vector2(1000,0),5,5);
        if(Mathf.Abs(oversized.x-.25f)>.0001f) throw new Exception("Input/time bounds failed");
        var edge=MovementSimulation.Step(new Vector3(9,1,9),Vector2.one,5,.05f);
        if(edge.x!=9 || edge.z!=9) throw new Exception("Arena boundary escape");
        if(MovementSimulation.Step(start,Vector2.right,-1,.05f)!=start) throw new Exception("Negative speed accepted");
        Directory.CreateDirectory("../LocalAudit/OnlineMovement");
        File.WriteAllText("../LocalAudit/OnlineMovement/rules.txt","PASS: diagonal normalization, NaN/Infinity rejection, oversized input and dt clamp, arena bounds, invalid speed.");
        Debug.Log("MOVE_RULES_PASS checks=6");
    }
    [MenuItem("Jam/Online/Build Movement Prototype")]
    public static void Build()
    {
        ValidateRules(); CreateScene();
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes=new[]{ScenePath},target=BuildTarget.WebGL,locationPathName="Builds/OnlineMovement",options=BuildOptions.Development });
        File.WriteAllText("../LocalAudit/OnlineMovement/build-result.json",JsonUtility.ToJson(new Result{result=report.summary.result.ToString(),errors=report.summary.totalErrors,warnings=report.summary.totalWarnings,bytes=report.summary.totalSize},true));
        if(report.summary.result!=BuildResult.Succeeded) throw new Exception("Movement browser build failed");
    }
    [Serializable] class Result { public string result; public int errors,warnings; public ulong bytes; }
}
