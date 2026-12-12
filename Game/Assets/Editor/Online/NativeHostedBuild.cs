using System;
using System.IO;
using OneBullet;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NativeHostedBuild
{
    public const string ScenePath="Assets/_Game/Networking/NativeHosted.unity";
    public static void Validate()
    {
        int checks=0;
        Action<bool> check=ok=>{if(!ok)throw new Exception("Native slot allocation failed at "+checks);checks++;};
        var used=new System.Collections.Generic.List<int>();
        for(int i=0;i<5;i++){int slot=PlayerSlotAllocation.Choose(false,false,used);check(slot==i);used.Add(slot);}
        check(PlayerSlotAllocation.Choose(false,false,used)==-1);
        used.Remove(2);check(PlayerSlotAllocation.Choose(false,false,used)==2);
        check(PlayerSlotAllocation.Choose(true,true,new int[0])==0);
        check(PlayerSlotAllocation.Choose(true,false,new[]{0})==1);
        check(PlayerSlotAllocation.Choose(true,false,new[]{0,1,2,3,4})==-1);
        CombatBuild.ValidateRules();FactoryRuleChecks.Run();
        Debug.Log("NATIVE_HOST_RULES_PASS checks="+checks);
    }
    public static void CreateScene()
    {
        if(File.Exists(ScenePath))return;
        if(!AssetDatabase.CopyAsset(CombatBuild.ScenePath,ScenePath))throw new Exception("Copy combat scene failed");
        var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
        try
        {
            bool found=false;
            foreach(var root in scene.GetRootGameObjects())
            {var relay=root.GetComponent<RelayBrowserSmoke>();if(relay!=null){relay.requireNativeServer=true;found=true;EditorUtility.SetDirty(relay);}}
            if(!found)throw new Exception("Relay component missing");
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
        }
        finally{EditorSceneManager.CloseScene(scene,true);}
    }
    public static void Windows(){Build(BuildTarget.StandaloneWindows64,"Builds/NativeHost/OneBulletServer.exe","windows");}
    public static void Browser(){Build(BuildTarget.WebGL,"Builds/NativeHosted","web");}
    static void Build(BuildTarget target,string output,string label)
    {
        Validate();CreateScene();
        Directory.CreateDirectory("../LocalAudit/NativeHost");
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{ScenePath},target=target,locationPathName=output,options=BuildOptions.Development});
        File.WriteAllText("../LocalAudit/NativeHost/"+label+"-build.json",JsonUtility.ToJson(new Result{result=report.summary.result.ToString(),errors=report.summary.totalErrors,warnings=report.summary.totalWarnings,bytes=report.summary.totalSize},true));
        if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Native-hosted "+label+" build failed");
    }
    [Serializable]class Result{public string result;public int errors,warnings;public ulong bytes;}
}
