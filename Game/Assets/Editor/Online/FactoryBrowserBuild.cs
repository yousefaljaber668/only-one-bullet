using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

// The browser scene runs the Mobile Forward renderer. A Windows editor otherwise
// includes PC Forward+ variants with clustered buffers that WebGL never binds.
public sealed class FactoryBrowserBuild : IPreprocessShaders
{
    static bool building;
    static int kept, removed;
    public int callbackOrder => 10000;
    public void OnProcessShader(Shader shader, ShaderSnippetData pass, IList<ShaderCompilerData> variants)
    {
        if(!building||pass.passName!="ForwardLit"||!shader.name.StartsWith("Universal Render Pipeline/"))return;
        int before=variants.Count;
        var cluster=new ShaderKeyword("_CLUSTER_LIGHT_LOOP");
        var ssao=new ShaderKeyword("_SCREEN_SPACE_OCCLUSION");
        var extra=new ShaderKeyword("_ADDITIONAL_LIGHT_SHADOWS");
        for(int i=variants.Count-1;i>=0;i--){
            var set=variants[i].shaderKeywordSet;
            if(set.IsEnabled(cluster)||set.IsEnabled(ssao)||set.IsEnabled(extra))variants.RemoveAt(i);
        }
        kept+=variants.Count;removed+=before-variants.Count;

    }

    [MenuItem("One Bullet/Build browser factory")]
    public static void Build()=>BuildWeb(false);

    [MenuItem("One Bullet/Build Only One Bullet for itch.io")]
    public static void Rooms()=>BuildWeb(true);

    static void BuildWeb(bool rooms)
    {
        if(EditorApplication.isPlaying||EditorApplication.isCompiling||BuildPipeline.isBuildingPlayer)throw new BuildFailedException("Editor busy");
        var mobile=AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
        if(!mobile)throw new BuildFailedException("Mobile renderer missing");
        var original=GraphicsSettings.defaultRenderPipeline;
        var level=QualitySettings.GetQualityLevel();
        try{
            kept=removed=0;building=true;
            QualitySettings.SetQualityLevel(0,true);
            GraphicsSettings.defaultRenderPipeline=mobile;
            var report=BuildPipeline.BuildPlayer(new[]{rooms?FactoryBuild.BlackoutScene:FactoryBuild.Scene},
                rooms?"Builds/RoomsWeb":"Builds/Forward/FactoryWeb", BuildTarget.WebGL,rooms?BuildOptions.None:BuildOptions.Development);
            System.IO.Directory.CreateDirectory("../LocalAudit");
            System.IO.File.WriteAllText(rooms?"../LocalAudit/RoomsForward.txt":"../LocalAudit/ForwardPass.txt",report.summary.result+" kept "+kept+" removed "+removed+" errors "+report.summary.totalErrors+" warnings "+report.summary.totalWarnings);
            if(report.summary.result!=BuildResult.Succeeded)throw new BuildFailedException("Browser build failed");
            if(rooms)return;
            System.IO.File.Copy("../tools/online/factory.html","Builds/Forward/FactoryWeb/index.html",true);
        }
        finally{
            building=false;
            GraphicsSettings.defaultRenderPipeline=original;
            QualitySettings.SetQualityLevel(level,true);
        }
    }
}
