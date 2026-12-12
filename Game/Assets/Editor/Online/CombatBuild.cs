using System;
using System.IO;
using OneBullet;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CombatBuild
{
    public const string ScenePath="Assets/_Game/Networking/OnlineCombat.unity";
    public static MatchSettings Settings()
    {
        string path="Assets/_Game/Data/OneBullet/Match.asset";
        var data=AssetDatabase.LoadAssetAtPath<MatchSettings>(path);
        if(data==null){data=ScriptableObject.CreateInstance<MatchSettings>();data.round=AssetDatabase.LoadAssetAtPath<RoundDefinition>("Assets/_Game/Data/OneBullet/Round.asset");AssetDatabase.CreateAsset(data,path);}
        return data;
    }
    public static void CreateScene()
    {
        if(File.Exists(ScenePath))return;
        if(!AssetDatabase.CopyAsset("Assets/_Game/Networking/OnlineMovement.unity",ScenePath))throw new Exception("Could not copy owned movement scene");
        var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
        var previous=UnityEngine.SceneManagement.SceneManager.GetActiveScene();UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
        try
        {
            foreach(var root in scene.GetRootGameObjects())
            {
                var movement=root.GetComponent<OnlineMovementPrototype>();
                if(movement!=null)root.AddComponent<OnlineCombatController>().settings=Settings();
                var camera=root.GetComponent<Camera>();if(camera!=null)camera.tag="MainCamera";
            }
            for(int i=0;i<4;i++)
            {
                var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Diagnostic boundary "+i;
                wall.transform.position=i<2?new Vector3(i==0?-10:10,1,0):new Vector3(0,1,i==2?-10:10);
                wall.transform.localScale=i<2?new Vector3(.5f,2,20):new Vector3(20,2,.5f);
                wall.GetComponent<Renderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Networking/DiagnosticMarker.mat");
            }
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
        }
        finally{EditorSceneManager.CloseScene(scene,true);UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous);}
    }
    public static void ValidateRules()
    {
        var data=Settings(); var roster=new CharacterDefinition[5];string[] ids={"woody","jack","peter","patrick","mike"};
        for(int i=0;i<5;i++)roster[i]=AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/_Game/Data/OneBullet/"+ids[i]+".asset");
        Func<MatchSimulation> fresh=()=>{var m=new MatchSimulation(data,roster);for(int i=0;i<5;i++){m.players[i].connected=true;m.players[i].position=new Vector3(i*3,1,0);}if(!m.Start())throw new Exception("Start rejected full roster");m.Tick(data.countdownSeconds);m.Tick(data.killerDelaySeconds);return m;};
        int checks=0;
        Action<bool,string> check=(ok,label)=>{if(!ok)throw new Exception(label);checks++;};
        var match=fresh();check(match.Fire(Vector2.right),"First shot rejected");check(match.shots==1&&match.players[1].health==10&&match.bullet==BulletLocation.Ground,"First-hit damage/state");
        check(!match.Fire(Vector2.right)&&match.shots==1,"Duplicate bullet allowed");check(!match.BeginRecovery(),"Out-of-range recovery");
        match.players[0].position=new Vector3(2,1,0);check(match.BeginRecovery(),"Recovery in range rejected");match.Tick(2);check(match.bullet==BulletLocation.Loaded,"Ground recovery duration");
        check(match.Fire(Vector2.right)&&match.players[1].down&&match.bodySlot==1,"Down/body bullet");check(match.BeginRecovery(),"Body recovery rejected");match.Tick(2);check(match.bullet==BulletLocation.Recovering,"Body recovered too quickly");
        match.players[2].position=match.players[1].position;check(match.BeginRevive(2,1),"Revive start");match.Tick(8);check(!match.players[1].down&&match.players[1].health==30&&match.bullet==BulletLocation.Ground,"Revive/body race");
        match=fresh();match.players[1].health=1;
        check(match.Fire(Vector2.right)&&match.Magnet&&match.BeginRecovery(),"Remote magnet unlock");
        match.Tick(2);check(match.bullet==BulletLocation.Recovering,"Early magnet");
        match.Tick(.5f);check(match.bullet==BulletLocation.Loaded,"Magnet completion");
        match=fresh();match.wallDistance=(p,d,max)=>1;check(match.Fire(Vector2.right)&&match.players[1].health==110&&match.bullet==BulletLocation.Wall,"Shot through wall");
        check(match.BeginRecovery(),"Wall recovery rejected");match.Tick(2);match.players[0].position+=Vector3.right;match.Tick(.1f);check(match.bullet==BulletLocation.Wall&&match.recoveryProgress==0,"Moved recovery not cancelled");
        match=fresh();match.players[1].position=Vector3.right;check(match.Melee(1),"Melee rejected");check(!match.Melee(1),"Melee cooldown bypass");
        match=fresh();match.Fire(Vector2.right);match.players[0].position=Vector3.right*2+Vector3.up;match.BeginRecovery();match.Tick(2);match.Fire(Vector2.right);match.Disconnect(1);check(match.bodySlot==-1&&match.bullet==BulletLocation.Ground,"Disconnected body lost bullet");
        match=fresh();match.players[4].connected=false;match.phase=MatchPhase.Lobby;check(!match.Start(),"Round started without five");
        match=fresh();check(!match.Fire(new Vector2(float.NaN,1))&&match.shots==0,"Invalid aim accepted");
        Directory.CreateDirectory("../LocalAudit/Combat");File.WriteAllText("../LocalAudit/Combat/rules.txt","PASS checks="+checks+"; one bullet, health/down, wall occlusion, range/timing/cancel, revive race, melee cooldown, disconnect, five-player start, invalid aim.");
        Debug.Log("COMBAT_RULES_PASS checks="+checks);
    }
    [MenuItem("Jam/Online/Build Combat Prototype")]
    public static void Build()
    {
        ValidateRules();FactoryRuleChecks.Run();CreateScene();
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{ScenePath},target=BuildTarget.WebGL,locationPathName="Builds/OnlineCombat",options=BuildOptions.Development});
        File.WriteAllText("../LocalAudit/Combat/build-result.json",JsonUtility.ToJson(new Result{result=report.summary.result.ToString(),errors=report.summary.totalErrors,warnings=report.summary.totalWarnings,bytes=report.summary.totalSize},true));
        if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Combat build failed");
    }
    [Serializable]class Result{public string result;public int errors,warnings;public ulong bytes;}
}
