using System.Collections.Generic;
using System.Linq;
using System.IO;
using Newtonsoft.Json.Linq;
using OneBullet;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

public static partial class FactoryBuild
{
    const string Kit="Assets/_Game/Art/FactoryKit/";
    const string Local="Assets/_CharacterAudit/Prepared/";
    public const string Scene=Local+"OneBulletFactory.unity";
    static Transform ground,deck;
    static Material[] trim;
    static GameObject Place(string name,Vector3 bottom,float yaw=0,float width=0,float height=0,float depth=0)
    {
        var parent=bottom.y>=4?deck:ground;
        var root=new GameObject(name);
        root.transform.SetParent(parent);
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(Kit+name+".fbx");
        var model=Object.Instantiate(asset,root.transform);
        var renderers=model.GetComponentsInChildren<Renderer>();
        var b=renderers[0].bounds;
        foreach(var r in renderers){
            b.Encapsulate(r.bounds);
            if(!name.StartsWith("Door_Dark")&&name!="Prop_Chest"&&name!="Prop_AccessPoint")
                GameObjectUtility.SetStaticEditorFlags(r.gameObject,StaticEditorFlags.ReflectionProbeStatic);
            r.sharedMaterials=r.sharedMaterials.Select(m=>trim[m.name.Contains("02")?1:m.name.Contains("03")?2:0]).ToArray();
        }
        model.transform.position-=new Vector3(b.center.x,b.min.y,b.center.z);
        root.transform.localScale=new Vector3(width>0?width/b.size.x:1,height>0?height/b.size.y:1,depth>0?depth/b.size.z:1);
        root.transform.SetPositionAndRotation(bottom,Quaternion.Euler(0,yaw,0));
        return root;
    }
    static void Barrier(GameObject item,float w,float h,float d)
    {
        var box=item.AddComponent<BoxCollider>();
        var scale=item.transform.localScale;
        box.size=new Vector3(w/scale.x,h/scale.y,d/scale.z);
        box.center=Vector3.up*box.size.y*.5f;
    }
    static Vector3 Pos(JToken token,string field="pos_m",float y=-1)
    {
        var v=token[field];
        return new Vector3((float)v[0],y<0?((string)token["floor"]=="F1"?6:1):y,-(float)v[1]);
    }
    public static void BindCast(FactoryStage stage){
        var names=new[]{"Woody","Jack","Peter","Patrick","Mike","Jimmy","Grim","Krog"};
        stage.cast=names.Select(n=>AssetDatabase.LoadAssetAtPath<GameObject>(Local+"Characters/"+((n=="Jimmy"||n=="Patrick")?"Peter":n=="Mike"?"Jack":n)+".prefab")).ToArray();
        stage.bios=names.Select(n=>AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/_Game/Data/OneBullet/"+n.ToLowerInvariant()+".asset")).ToArray();
        stage.gear=new[]{"Musket1_2_1","AxeBasic1_2","Hammer1_1_3","Dagger1_3_5","Sword1_1_3"}.Select(n=>AssetDatabase.LoadAssetAtPath<GameObject>(Local+"Weapons/"+n+".prefab")).Concat(new[]{AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Equipment/Magnet/Magnet.prefab")}).ToArray();
        if(stage.bios.Any(b=>!b)||stage.cast.Any(c=>!c)||stage.gear.Any(g=>!g))throw new System.Exception("Missing cast reference");
        EditorUtility.SetDirty(stage);
    }
    [MenuItem("One Bullet/Open playable factory")]
    public static void Create()
    {
        if(EditorApplication.isPlaying||EditorApplication.isCompiling||EditorSceneManager.GetActiveScene().isDirty)
            throw new System.Exception("Stop play and save current scene first");
        NativeHostedBuild.Validate();
        var json=JObject.Parse(File.ReadAllText("../docs/factory-layout-candidate.json"));
        var scene=EditorSceneManager.OpenScene(NativeHostedBuild.ScenePath);
        if(!EditorSceneManager.SaveScene(scene,Scene))throw new System.Exception("Cannot create local scene");
        foreach(var obj in scene.GetRootGameObjects())if(obj.name.StartsWith("Diagnostic "))Object.DestroyImmediate(obj);
        var ctrl=Object.FindFirstObjectByType<OnlineCombatController>();
        var stage=ctrl.gameObject.AddComponent<FactoryStage>();
        BindCast(stage);
        var s=Object.Instantiate(ctrl.settings);
        ctrl.settings=s;
        AssetDatabase.CreateAsset(s,Local+"FactoryMatch.asset");
        stage.models=new[]{"Woody","Jack","Peter","Jack","Peter"}.Select(n=>AssetDatabase.LoadAssetAtPath<GameObject>(Local+"Characters/"+n+".prefab")).ToArray();
        foreach(var m in stage.models)if(!m||!m.GetComponentInChildren<Animator>().avatar.isValid)throw new System.Exception("Missing prepared humanoid");
        ground=new GameObject("Factory F0").transform;
        deck=stage.upperDeck=new GameObject("Factory F1").transform;
        trim=new Material[3];
        for(int i=0;i<3;i++){
            string file="T_Trim_0"+(i+1)+"_BaseColor";
            var material=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Kit+file+".png"));
            var normalPath=Kit+"T_Trim_0"+(i+1)+"_Normal.png";
            var importer=(TextureImporter)AssetImporter.GetAtPath(normalPath);
            if(importer.textureType!=TextureImporterType.NormalMap){
                importer.textureType=TextureImporterType.NormalMap;
                importer.maxTextureSize=1024;
                importer.SaveAndReimport();
            }
            material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            material.EnableKeyword("_NORMALMAP");
            material.SetFloat("_Metallic",.36f);
            material.SetFloat("_Smoothness",.43f);
            if(i==0){
                material.SetTexture("_EmissionMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Kit+"T_Trim_01_Emissive.png"));
                material.SetColor("_EmissionColor",new Color(.24f,.58f,.72f));
                material.EnableKeyword("_EMISSION");
            }
            material.SetFloat("_Cull",0);
            AssetDatabase.CreateAsset(material,Local+file+".mat");
            trim[i]=material;
        }
        var doors=new List<GameObject>();
        var used=new HashSet<string>();
        foreach(var room in json["areas"]){
            string id=(string)room["id"], floor=(string)room["floor"];
            var rect=room["rect_m"].Values<int>().ToArray();
            int x=rect[0],z=rect[1],w=rect[2],d=rect[3],y=floor=="F1"?5:0;
            for(int i=0;i<w;i+=4)for(int j=0;j<d;j+=4){
                float a=Mathf.Min(4,w-i),b=Mathf.Min(4,d-j);
                Place(id=="A01"||id=="A02"||id=="A07"?"Platform_DarkPlates":id.StartsWith("C")?"Platform_3Plates":"Platform_Metal",new Vector3(x+i+a/2,y,-z-j-b/2),0,a,0,b);
            }
            for(int side=0;side<4;side++){
                bool vertical=side<2;
                int fixedPos=vertical?x+(side==1?w:0):z+(side==3?d:0);
                int start=vertical?z:x,end=start+(vertical?d:w);
                var cuts=new SortedSet<float>{start,end};
                foreach(var neighbour in json["areas"]){
                    if((string)neighbour["floor"]!=floor)continue;
                    var other=neighbour["rect_m"].Values<int>().ToArray();
                    int axis=vertical?0:1,along=1-axis;
                    if(other[axis]!=fixedPos&&other[axis]+other[axis+2]!=fixedPos)continue;
                    foreach(int corner in new[]{other[along],other[along]+other[along+2]})
                        if(corner>start&&corner<end)cuts.Add(corner);
                }
                var gaps=new List<Vector2>();
                foreach(var door in json["doors"]){
                    if((string)door["a"]!=id&&(string)door["b"]!=id)continue;
                    var e=door["edge"];
                    if(((string)e[0]=="v")!=vertical||(int)e[1]!=fixedPos)continue;
                    float mid=((float)e[2]+(float)e[3])*.5f;
                    string kind=(string)door["type"];
                    float half=kind=="gap"?1.9f:1.2f;
                    cuts.Add(mid-half);cuts.Add(mid+half);
                    gaps.Add(new Vector2(mid-half,mid+half));
                    if((string)door["a"]==id)
                        Place("Door_Frame_SquareTall",vertical?new Vector3(fixedPos,y,-mid):new Vector3(mid,y,-fixedPos),vertical?90:0,half*2+.94f,4.5f,.55f);
                    if(kind=="locked:power"&&(string)door["a"]==id){
                        var barrier=Place("Door_DarkMetal",vertical?new Vector3(fixedPos,y,-mid):new Vector3(mid,y,-fixedPos),vertical?90:0,half*2,2.4f);
                        Barrier(barrier,half*2,2.4f,.2f);doors.Add(barrier);
                    }
                }
                // Each authored opening cuts a span out of the room edge.
                var edges=cuts.ToArray();
                for(int i=1;i<edges.Length;i++){
                    float a=edges[i-1],b=edges[i],mid=(a+b)/2;
                    if(gaps.Any(g=>mid>g.x&&mid<g.y))continue;
                    int pieces=Mathf.CeilToInt((b-a)/4);
                    float span=(b-a)/pieces;
                    for(int j=0;j<pieces;j++){
                        float t=a+(j+.5f)*span;
                        var point=vertical?new Vector3(fixedPos,y,-t):new Vector3(t,y,-fixedPos);
                        if(!used.Add(point.ToString("F2")+vertical+span))continue;
                        var wall=Place("WallBand_Straight",point,vertical?0:90,0,4.65f,span);
                        Barrier(wall,.21f,4.65f,span);
                    }
                }
            }
        }
        stage.powerDoors=doors.ToArray();
        stage.spawns=new[]{Pos(json["killer_spawn"])}.Concat(json["survivor_spawns"].Select(p=>Pos(p))).ToArray();
        var nodes=json["objectives"].ToDictionary(p=>(string)p["id"],p=>Pos(p));
        s.partPositions=new[]{nodes["M1-a"],nodes["M1-b"],nodes["M1-c"]};
        s.generatorPosition=nodes["M1-G"];s.circuitPosition=nodes["M2"];
        s.cardPosition=nodes["M3"];s.cardPanelPosition=nodes["M3-R"];
        s.leverPositions=new[]{nodes["M4-L"],nodes["M4-R"]};
        s.exitPosition=nodes["M5"];s.emergencyPosition=nodes["M5-E"];
        stage.parts=s.partPositions.Select(p=>Place("Prop_Chest",p-Vector3.up)).ToArray();
        stage.card=Place("Prop_AccessPoint",s.cardPosition-Vector3.up);
        Place("Column_Pipes",s.generatorPosition-Vector3.up,0,1.7f,2,1.7f);
        foreach(var p in new[]{s.circuitPosition,s.cardPanelPosition,s.leverPositions[0],s.leverPositions[1]})Place("Prop_Computer",p-Vector3.up,180);
        stage.gate=Place("Door_DarkMetal",s.exitPosition-Vector3.up,0,3,2.5f);
        stage.lower=json["vertical_links"].Select(v=>Pos(v,(string)v["type"]=="drop"?"to_pos_m":"from_pos_m",1)).ToArray();
        stage.upper=json["vertical_links"].Select(v=>Pos(v,(string)v["type"]=="drop"?"from_pos_m":"to_pos_m",6)).ToArray();
        foreach(var p in stage.lower.Concat(stage.upper))Place("Platform_Ramp_2",p-Vector3.up);
        foreach(var p in new[]{new Vector3(26,0,-32),new Vector3(38,0,-32),new Vector3(31,0,-20),new Vector3(11,0,-38),new Vector3(4,0,-32)}){
            var box=Place("Prop_Crate3",p,0,1.6f,1.5f,1.6f);Barrier(box,1.6f,1.5f,1.6f);
            Place("Prop_Barrel_Large",p+Vector3.right*1.2f);
        }
        stage.impact=AssetDatabase.LoadAssetAtPath<Texture2D>(Kit+"dirt_01.png");
        // Existing Quaternius fittings above the walkable route.
        Place("Prop_Vent_Big",new Vector3(4.4f,2.2f,-30.18f),180,2.3f,1.15f,.38f);
        Place("Prop_Light_Wide",new Vector3(5,3.53f,-30.2f),180,1.9f,.28f,.35f);
        Place("Prop_Cable_1",new Vector3(4.2f,3.05f,-30.28f),180,2.4f,.47f,.16f);
        Place("Prop_Light_Wide",new Vector3(54,3.35f,-13.75f),0,2.2f,.32f,.5f);
        // Dress the two starting bays with the supplied Quaternius fittings.
        Place("Column_MetalSupport",new Vector3(3,0,-30.35f),90,.56f,4.62f,.54f);
        Place("Column_MetalSupport",new Vector3(11.8f,0,-30.35f),90,.56f,4.62f,.54f);
        Place("Column_MetalSupport",new Vector3(54,0,-13.68f),90,.56f,4.62f,.54f);
        Place("Column_MetalSupport",new Vector3(60,0,-13.68f),90,.56f,4.62f,.54f);
        Place("TopCables_Straight_Hanging",new Vector3(8,3.35f,-30.6f),90,.6f,1.15f,11.8f);
        Place("TopCables_Straight_Hanging",new Vector3(57,3.35f,-13.4f),90,.6f,1.15f,9.8f);
        Place("Prop_Crate4",new Vector3(4,1.52f,-32),90,1.22f,.82f,1.25f);
        var sound=stage.gameObject.AddComponent<FactorySound>();
        sound.clips="MV-13 MV-14 MV-15 MV-16 MV-19 CB-01 CB-07 CB-15 EN-02 EN-03 EN-05 UI-03 UI-05 UI-08 UI-10 UI-14".Split(' ').Select(id=>AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Game/Audio/Factory/"+id+".wav")).ToArray();
        if(sound.clips.Any(c=>!c))throw new System.Exception("Incomplete factory sounds");
        var camera=Camera.main;
        foreach(var prop in new[]{new Vector3(3,0,-40),new Vector3(13,0,-40),new Vector3(53,0,-4),new Vector3(61,0,-4),new Vector3(16,0,-12),new Vector3(36,0,-9),new Vector3(60,0,-22),new Vector3(50,0,-28)}){
            var column=Place("Column_Pipes",prop,0,1,3,1);
            Barrier(column,1,3,1);
        }
        camera.transform.rotation=Quaternion.Euler(56,0,0);
        camera.transform.position=stage.spawns[1]-camera.transform.forward*9;
        camera.orthographic=false;camera.fieldOfView=36;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.012f,.022f,.035f);
        // Include linear fog in the saved build scene for URP shader stripping.
        RenderSettings.fog=true;
        RenderSettings.fogMode=FogMode.Linear;
        RenderSettings.fogStartDistance=3;
        RenderSettings.fogEndDistance=22;
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight=new Color(.43f,.49f,.58f);
        var sun=Object.FindFirstObjectByType<Light>();
        sun.color=new Color(.8f,.91f,1);sun.intensity=1.35f;
        foreach(var p in stage.spawns.Take(2).Concat(nodes.Values)){
            var light=new GameObject("Station light").AddComponent<Light>();
            light.type=LightType.Point;light.range=6;light.intensity=5;
            light.color=p==stage.spawns[0]||p==s.exitPosition?new Color(1,.14f,.03f):new Color(.1f,.78f,1);
            light.transform.position=p+Vector3.up*1.4f;
        }
        foreach(var anchor in new[]{new Vector3(8,3.1f,-30.8f),new Vector3(57,3.1f,-13.3f),new Vector3(26,3,-31),new Vector3(39,3,-32),new Vector3(10,3,-14),new Vector3(52,3,-24)}){
            var lamp=new GameObject("Service light").AddComponent<Light>();
            lamp.type=LightType.Point;
            lamp.range=6;lamp.intensity=6;
            lamp.color=new Color(1,.48f,.15f);
            lamp.transform.position=anchor;
        }
        var probe=new GameObject("Factory steel reflections").AddComponent<ReflectionProbe>();
        probe.transform.position=new Vector3(8,2,-34);
        probe.mode=UnityEngine.Rendering.ReflectionProbeMode.Custom;
        probe.renderDynamicObjects=true;
        probe.resolution=128;
        probe.hdr=false;
        probe.size=new Vector3(70,15,50);
        probe.center=new Vector3(24,2,12);
        probe.intensity=.72f;
        probe.clearFlags=UnityEngine.Rendering.ReflectionProbeClearFlags.SolidColor;
        probe.backgroundColor=new Color(.05f,.08f,.12f);
        probe.farClipPlane=26;
        string reflection=Local+"FactoryReflection.png";
        if(!Lightmapping.BakeReflectionProbe(probe,reflection))throw new System.Exception("Reflection capture failed");
        AssetDatabase.ImportAsset(reflection,ImportAssetOptions.ForceSynchronousImport);
        probe.customBakedTexture=AssetDatabase.LoadAssetAtPath<Cubemap>(reflection);
        if(!probe.customBakedTexture)throw new System.Exception("Missing reflection cubemap");
        // One captured room cubemap for the whole level, no per-object atlas on WebGL.
        RenderSettings.defaultReflectionMode=UnityEngine.Rendering.DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture=probe.customBakedTexture;
        RenderSettings.reflectionIntensity=.72f;
        Object.DestroyImmediate(probe.gameObject);
        EditorUtility.SetDirty(s);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("FACTORY_READY walls="+used.Count+" locks="+doors.Count);
    }
}
