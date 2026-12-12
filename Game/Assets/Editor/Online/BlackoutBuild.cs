using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using System.Linq;
using OneBullet;

public static partial class FactoryBuild
{
    const string People="Assets/_Game/Art/Protagonists/";
    static void Crew(FactoryStage stage){
        string path=Local+"Crew.controller";
        var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if(!controller){
            controller=AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm=controller.layers[0].stateMachine;
            void Motion(string state,string clip,bool cycle=false){
                var src=AssetDatabase.LoadAllAssetsAtPath(People+clip.ToLowerInvariant()+".fbx").OfType<AnimationClip>().First(a=>a.name=="Root|"+clip);
                var copy=Object.Instantiate(src);copy.name=state;
                var opt=AnimationUtility.GetAnimationClipSettings(copy);opt.loopTime=cycle;
                AnimationUtility.SetAnimationClipSettings(copy,opt);
                AssetDatabase.AddObjectToAsset(copy,controller);
                sm.AddState(state).motion=copy;
            }
            Motion("Idle","Idle",true);Motion("Walk","Walk",true);Motion("Run","Run",true);
            Motion("Down","Death");Motion("Crawl","Crouch");Motion("Pickup","Crouch");
            Motion("Hurt","Crouch");Motion("GetUp","Idle");Motion("Melee","Punch");
        }
        void Bind(int slot,string shape,string skin,float height){
            var wrapper=new GameObject(skin);
            var go=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(People+"character-"+shape+".fbx"),wrapper.transform);
            foreach(var old in go.GetComponentsInChildren<Animator>())Object.DestroyImmediate(old);
            var r=go.GetComponentInChildren<SkinnedMeshRenderer>();
            var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(People+skin+".png");
            mat.SetFloat("_Smoothness",.14f);
            AssetDatabase.CreateAsset(mat,Local+skin+".mat");r.sharedMaterial=mat;
            go.transform.localScale*=height/r.bounds.size.y;
            go.transform.localPosition-=Vector3.up*r.bounds.min.y;
            var root=go.GetComponentsInChildren<Transform>().First(t=>t.name=="Root");
            root.gameObject.AddComponent<Animator>().runtimeAnimatorController=controller;
            stage.cast[slot]=PrefabUtility.SaveAsPrefabAsset(wrapper,Local+skin+".prefab");
            Object.DestroyImmediate(wrapper);
        }
        Bind(1,"feminine","skater-feminine",1.86f);
        Bind(2,"feminine","cyborg-feminine",1.84f);
        Bind(3,"medium","adventurer",1.88f);
        Bind(4,"large","criminal-masculine",2.04f);
        Bind(5,"small","skater-masculine",1.81f);
    }
    public const string BlackoutScene=Local+"Blackout.unity";
    static GameObject TeamModel(string id){
        const string path="Assets/_Game/Art/TeamArt/";
        string prefix=path+id+"_Low_DefaultMaterial_";
        Texture2D Load(string suffix){
            string name=prefix+suffix+".png";
            var ti=AssetImporter.GetAtPath(name) as TextureImporter;
            if(!ti)throw new System.Exception("Missing team texture "+name);
            var type=suffix=="Normal"?TextureImporterType.NormalMap:TextureImporterType.Default;
            bool srgb=suffix=="BaseMap"||suffix=="Emissive";
            if(ti.textureType!=type||ti.sRGBTexture!=srgb||ti.maxTextureSize>1024){
                ti.textureType=type;ti.sRGBTexture=srgb;ti.maxTextureSize=1024;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(name);
        }
        var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.mainTexture=Load("BaseMap");
        mat.SetTexture("_BumpMap",Load("Normal"));mat.EnableKeyword("_NORMALMAP");
        mat.SetTexture("_MetallicGlossMap",Load("MaskMap"));mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetFloat("_Smoothness",.62f);
        mat.SetTexture("_EmissionMap",Load("Emissive"));mat.SetColor("_EmissionColor",Color.white*1.45f);mat.EnableKeyword("_EMISSION");
        AssetDatabase.CreateAsset(mat,Local+id+"Team.mat");
        var root=new GameObject("Team "+id);
        var visual=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path+id+".fbx"),root.transform);
        var rs=visual.GetComponentsInChildren<Renderer>();
        var bounds=rs[0].bounds;
        foreach(var r in rs){
            bounds.Encapsulate(r.bounds);
            r.sharedMaterials=Enumerable.Repeat(mat,r.sharedMaterials.Length).ToArray();
        }
        visual.transform.position-=bounds.center;
        if(id=="Rifle"){
            var size=bounds.size;
            if(size.z>size.x&&size.z>size.y)visual.transform.RotateAround(Vector3.zero,Vector3.up,-90);
            else if(size.y>size.x)visual.transform.RotateAround(Vector3.zero,Vector3.forward,90);
        }
        var result=PrefabUtility.SaveAsPrefabAsset(root,Local+id+"Team.prefab");
        Object.DestroyImmediate(root);
        return result;
    }
    [MenuItem("One Bullet/Build Blackout district")]
    public static void Blackout(){
        if(EditorApplication.isPlaying||EditorSceneManager.GetActiveScene().isDirty)throw new System.Exception("Save before building");
        var sc=EditorSceneManager.OpenScene(Scene);
        if(!EditorSceneManager.SaveScene(sc,BlackoutScene))throw new System.Exception("Copy failed");
        var f=Object.FindFirstObjectByType<FactoryStage>();
        BindCast(f);Crew(f);
        f.gear[0]=TeamModel("Rifle");
        f.roundModel=TeamModel("Bullet");
        foreach(var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            if(light.type==LightType.Point)Object.DestroyImmediate(light.gameObject);
        Object.DestroyImmediate(GameObject.Find("Factory F0"));
        Object.DestroyImmediate(f.upperDeck.gameObject);
        ground=new GameObject("Last Light churchyard").transform;
        deck=f.upperDeck=new GameObject("Exterior").transform;
        const string art="Assets/_Game/Art/Graveyard/";
        var stone=new Material(Shader.Find("Universal Render Pipeline/Lit"));
        stone.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(art+"colormap.png");
        stone.SetFloat("_Smoothness",.25f);stone.SetFloat("_Cull",0);
        AssetDatabase.CreateAsset(stone,Local+"Cemetery.mat");
        void Hunter(int slot,string id){
            string source=art+"character-"+id+".fbx",path=Local+id+"_v12.controller";
            var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if(!controller){
                controller=AnimatorController.CreateAnimatorControllerAtPath(path);
                var sm=controller.layers[0].stateMachine;
                void Motion(string state,string clip,bool cycle=false){
                    var src=AssetDatabase.LoadAllAssetsAtPath(source).OfType<AnimationClip>().First(a=>a.name==clip);
                    var copy=Object.Instantiate(src);copy.name=state;
                    var opt=AnimationUtility.GetAnimationClipSettings(copy);opt.loopTime=cycle;
                    AnimationUtility.SetAnimationClipSettings(copy,opt);
                    AssetDatabase.AddObjectToAsset(copy,controller);
                    sm.AddState(state).motion=copy;
                }
                Motion("Idle","idle",true);Motion("Run","sprint",true);Motion("Walk","walk",true);
                Motion("Punch","attack-melee-left");Motion("Shoot","holding-right-shoot");Motion("Hurt","fall");Motion("Down","die");
                Motion("GetUp","idle");Motion("Crawl","crouch");Motion("Pickup","pick-up");
            }
            var wrapper=new GameObject(id);
            var go=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(source),wrapper.transform);
            foreach(var old in go.GetComponentsInChildren<Animator>())Object.DestroyImmediate(old);
            var rs=go.GetComponentsInChildren<Renderer>();
            var b=rs[0].bounds;
            foreach(var r in rs){r.sharedMaterial=stone;b.Encapsulate(r.bounds);}
            float scale=2f/b.size.y;
            go.transform.localScale*=scale;go.transform.localPosition-=Vector3.up*(b.min.y*scale);
            go.AddComponent<Animator>().runtimeAnimatorController=controller;
            f.cast[slot]=PrefabUtility.SaveAsPrefabAsset(wrapper,Local+id+".prefab");
            Object.DestroyImmediate(wrapper);
        }
        Hunter(0,"keeper");Hunter(6,"vampire");Hunter(7,"zombie");
        f.models=f.cast.Take(5).ToArray();
        const string skyPath=art+"sky.hdr";
        var ti=(TextureImporter)AssetImporter.GetAtPath(skyPath);
        ti.textureShape=TextureImporterShape.Texture2D;ti.sRGBTexture=false;ti.SaveAndReimport();
        var clouds=new Material(Shader.Find("Skybox/Panoramic"));
        clouds.SetTexture("_MainTex",AssetDatabase.LoadAssetAtPath<Texture2D>(skyPath));
        AssetDatabase.CreateAsset(clouds,Local+"Clouds.mat");RenderSettings.skybox=clouds;
        const string camp="Assets/_Game/Art/Survival/";
        var bark=new Material(stone);
        bark.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(camp+"colormap.png");
        AssetDatabase.CreateAsset(bark,Local+"Camp.mat");
        var soil=new Material(Shader.Find("Universal Render Pipeline/Lit"));
        soil.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(art+"diff.jpg");
        var normal=(TextureImporter)AssetImporter.GetAtPath(art+"nor_gl.jpg");
        if(normal.textureType!=TextureImporterType.NormalMap){normal.textureType=TextureImporterType.NormalMap;normal.SaveAndReimport();}
        soil.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(art+"nor_gl.jpg"));
        soil.EnableKeyword("_NORMALMAP");soil.SetFloat("_Smoothness",.22f);
        soil.mainTextureScale=new Vector2(14,14);
        AssetDatabase.CreateAsset(soil,Local+"Soil.mat");
        var field=GameObject.CreatePrimitive(PrimitiveType.Plane);
        field.name="Forest ground";field.transform.SetParent(ground);field.transform.position=new Vector3(18,-.02f,-16);
        field.transform.localScale=Vector3.one*7;
        Object.DestroyImmediate(field.GetComponent<Collider>());field.GetComponent<Renderer>().sharedMaterial=soil;
        var masonry=new Material(soil);
        masonry.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(art+"wall-diff.jpg");
        masonry.mainTextureScale=Vector2.one;
        var surface=(TextureImporter)AssetImporter.GetAtPath(art+"wall-nor_gl.jpg");
        if(surface.textureType!=TextureImporterType.NormalMap){
            surface.textureType=TextureImporterType.NormalMap;surface.SaveAndReimport();
        }
        masonry.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(art+"wall-nor_gl.jpg"));
        masonry.SetColor("_BaseColor",new Color(.65f,.69f,.73f));
        AssetDatabase.CreateAsset(masonry,Local+"StoneWall.mat");
        int mapped=0;
        void MapStone(GameObject root){
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>()){
                var mesh=Object.Instantiate(filter.sharedMesh);
                var v=mesh.vertices;var n=mesh.normals;
                var coords=new Vector2[v.Length];
                for(int i=0;i<v.Length;i++){
                    var world=filter.transform.TransformPoint(v[i]);
                    var normal=filter.transform.TransformDirection(n[i]);
                    coords[i]=(Mathf.Abs(normal.y)>.65f?new Vector2(world.x,world.z):
                        Mathf.Abs(normal.x)>Mathf.Abs(normal.z)?new Vector2(world.z,world.y):new Vector2(world.x,world.y))/2.8f;
                }
                mesh.uv=coords;mesh.RecalculateTangents();
                AssetDatabase.CreateAsset(mesh,Local+"Masonry"+(mapped++)+".asset");
                filter.sharedMesh=mesh;
                var r=filter.GetComponent<MeshRenderer>();
                r.sharedMaterials=r.sharedMaterials.Select(x=>masonry).ToArray();
            }
        }
        GameObject Prop(string id,Vector3 pos,float angle=0,float width=0,float height=0,float depth=0){
            var root=new GameObject(id);root.transform.SetParent(ground);
            bool hiking=id=="chest"||id=="bottle"||id=="grass-large"||id=="patch-grass";
            var mesh=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>((hiking?camp:art)+id+".fbx"),root.transform);
            var rs=mesh.GetComponentsInChildren<Renderer>();var bounds=rs[0].bounds;
            foreach(var r in rs){bounds.Encapsulate(r.bounds);r.sharedMaterials=r.sharedMaterials.Select(x=>hiking?bark:stone).ToArray();}
            mesh.transform.position-=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            float scale=height>0?height/bounds.size.y:1;
            root.transform.localScale=new Vector3(width>0?width/bounds.size.x:scale,scale,depth>0?depth/bounds.size.z:scale);
            root.transform.SetPositionAndRotation(pos-Vector3.up,Quaternion.Euler(0,angle,0));
            if(id=="stone-wall"||id=="crypt-a"||id=="crypt-b"||id=="altar-stone"||id=="crypt-large")MapStone(root);
            return root;
        }
        var c=f.GetComponent<OnlineCombatController>();
        var s=Object.Instantiate(c.settings);
        s.blackout=true;
        s.missionSeconds=420;s.escapeSeconds=50;s.gateSeconds=8;s.leverSeconds=5;s.reviveSeconds=4;s.bleedSeconds=45;
        f.lower=f.upper=new Vector3[0];f.powerDoors=new GameObject[0];
        Vector3 At(float x,float z)=>new Vector3(x,1,-z);
        f.spawns=new[]{At(38,6),At(16,26),At(20,26),At(15,28),At(21,28)};
        s.partPositions=new[]{At(6,23),At(6,23),At(6,23)};
        s.generatorPosition=At(30,9);
        s.circuitPosition=s.cardPosition=s.cardPanelPosition=s.generatorPosition;
        s.leverPositions=new[]{At(12,7),At(23,7)};
        s.exitPosition=s.emergencyPosition=At(18,4);
        void Wall(float x,float z,float span,bool across=false){
            int segments=Mathf.CeilToInt(span/2);
            float len=span/segments;
            for(int i=0;i<segments;i++){
                float u=(i+.5f)*len-span*.5f;
                var point=At(across?x+u:x,across?z:z+u);
                var go=Prop(span>15?"iron-fence-border":"stone-wall",point,across?0:90,len,1.6f,.24f);
                Barrier(go,len,1.6f,.24f);
            }
        }
        Wall(9,2,14,true);Wall(31,2,22,true);Wall(22,36,40,true);Wall(2,19,34);Wall(42,19,34);
        Wall(36,11,8,true);Wall(34,22,10);Wall(27,31,8,true);Wall(11,30,6,true);
        foreach(var v in new[]{At(38,15),At(39,26),At(17,33),At(5,32),At(35,33)})
            Prop("lightpost-double",v,0,0,3);
        Tomb(38,20,"crypt-a",90);Tomb(30,34,"crypt-b",180);Tomb(9,33,"crypt-a",0);
        foreach(var v in new[]{At(40,9),At(36,16),At(40,24),At(36,29),At(21,32),At(14,34),At(6,34)})
            Barrier(Prop("pine-crooked",v,0,3,5.4f,3),1.2f,3,1.2f);
        var threshold=Prop("iron-fence-border-gate",At(18,2),0,4,2.9f,.5f);
        Barrier(threshold,4,2.9f,.5f);
        Wall(10,12,11);Wall(26,20,11);Wall(7,20,6,true);Wall(29,13,6,true);
        Wall(17,11,7,true);Wall(14,21,4,true);Wall(22,21,4,true);
        void Tomb(float x,float z,string name,float angle){
            var a=Prop(name,At(x,z),angle,2,2.55f,2);Barrier(a,2,2.55f,2);
        }
        Tomb(6,16,"crypt-a",90);Tomb(13,15,"crypt-b",180);Tomb(22,17,"crypt-a",180);
        Tomb(29,23,"crypt-b",90);Tomb(8,7,"crypt-a",180);Tomb(24,27,"crypt-b",270);
        foreach(var v in new[]{At(3,10),At(33,18),At(14,3),At(24,3),At(9,29),At(28,29)}){
            var col=Prop("pine-crooked",v,0,3,5.4f,3);Barrier(col,1.35f,3,1.35f);
        }
        foreach(var v in new[]{At(5,27),At(9,23),At(13,19),At(21,24),At(29,16),At(6,12),At(14,9),At(22,14),At(28,6)}){
            Barrier(Prop("gravestone-round",v,180,.86f,1.1f,.4f),.86f,1.1f,.4f);
            Barrier(Prop("gravestone-broken",v+Vector3.right*1.3f,180,.85f,.73f,.38f),.85f,1.1f,.38f);
            Prop("candle-multiple",v-Vector3.forward*.5f,0,0,.31f);
        }
        foreach(var v in new[]{At(1,6),At(0,15),At(1,24),At(35,10),At(35,24),At(12,32),At(20,32),At(10,0),At(21,0),At(26,0)})
            Prop("pine",v,30,0,6);
        Prop("crypt-large",At(18,-1),180,6,4,5);
        Prop("crypt-large-roof",At(18,-1)+Vector3.up*4,180,6.3f,1.8f,5.3f);
        foreach(var v in new[]{At(12,22),At(24,22),At(10,6),At(26,13),At(10,18),At(26,26)}){
            var post=Prop("lightpost-double",v,0,0,3);Barrier(post,.25f,3,.25f);
        }
        foreach(var p in new[]{At(13,22),At(20,22),At(24,26),At(4,14),At(9,16),At(12,10),At(29,21),At(21,12),At(4,27),At(9,6),At(18,29),At(30,6)}){
            Prop("grass-large",p,18,0,.65f);
            Prop("patch-grass",p+Vector3.right*.77f,0,0,.32f);
        }
        var aid=FactoryStage.ChestPositions();
        f.medical=new GameObject[aid.Length];
        for(int j=0;j<aid.Length;j++){
            var chest=Prop("chest",aid[j],180,1.1f,.64f,.7f);
            Prop("bottle",aid[j]+Vector3.up*.64f,0,0,.36f).transform.SetParent(chest.transform,true);
            Barrier(chest,.84f,.62f,.65f);f.medical[j]=chest;
        }
        f.parts=s.partPositions.Select(p=>Prop("lantern-candle",p,0,0,1.1f)).ToArray();
        f.card=Prop("candle",s.generatorPosition,0,0,.4f);
        Barrier(Prop("altar-stone",s.generatorPosition,0,1.7f,1.4f,1),1.44f,.75f,.8f);
        foreach(var p in s.leverPositions)Barrier(Prop("fire-basket",p,180,0,1.25f),.68f,.72f,.68f);
        f.gate=Prop("iron-fence",At(18,2.5f),0,4,2.4f,.25f);
        RenderSettings.customReflectionTexture=null;
        RenderSettings.defaultReflectionMode=UnityEngine.Rendering.DefaultReflectionMode.Skybox;
        void Lamp(Vector3 p,Color color){
            var l=new GameObject("Terminal").AddComponent<Light>();l.type=LightType.Point;l.color=color;
            l.range=7;l.intensity=6;l.transform.position=p+Vector3.up*1.6f;
        }
        Color ice=new Color(.46f,.67f,.9f),red=new Color(1,.29f,.085f),gold=new Color(1,.52f,.08f);
        Lamp(s.partPositions[0],gold);Lamp(s.generatorPosition,gold);Lamp(s.exitPosition,red);
        Lamp(At(17,25),ice);Lamp(At(18,15),red);Lamp(At(5,5),red);Lamp(At(30,26),ice);
        Lamp(At(12,7),ice);Lamp(At(23,7),ice);Lamp(At(5,14),ice);Lamp(At(29,16),red);
        Lamp(At(38,15),ice);Lamp(At(39,26),red);Lamp(At(17,33),gold);Lamp(At(5,32),ice);Lamp(At(35,33),red);
        foreach(var p in aid)Lamp(p,new Color(.18f,.64f,.4f));
        AssetDatabase.CreateAsset(s,Local+"BlackoutSettings.asset");
        c.settings=s;
        EditorUtility.SetDirty(c);EditorUtility.SetDirty(s);AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(sc);EditorSceneManager.SaveScene(sc);
        var saved=EditorSceneManager.OpenScene(BlackoutScene);
        var check=Object.FindFirstObjectByType<OnlineCombatController>().settings;
        if(!check.blackout||check.missionSeconds!=420||check.generatorPosition!=At(30,9))throw new System.Exception("Blackout settings failed to persist");
    }
}
