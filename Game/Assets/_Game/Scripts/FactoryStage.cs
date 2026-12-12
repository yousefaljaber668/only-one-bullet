using UnityEngine;
using UnityEngine.InputSystem;
namespace OneBullet
{
    public sealed partial class FactoryStage : MonoBehaviour
    {
        public GameObject[] models;
        public Texture2D impact;
        readonly float[] priorHp=new float[5], reactionUntil=new float[5], hitAt=new float[5];
        readonly bool[] wasDown=new bool[5];
        readonly int[] cargo=new int[5];
        readonly string[] reaction=new string[5];
        public static Vector2 Pace(Vector2 input)
        {
            var k=Keyboard.current;
            return MovementSimulation.Sanitize(input)*(k!=null&&k.leftShiftKey.isPressed ? .45f:1f);
        }
        public void ImpactFeedback(int slot)
        {
            if(!impact)return;
            float life=1-(Time.time-hitAt[slot])/.55f;
            if(life<=0)return;
            var prev=GUI.color;
            GUI.color=new Color(.65f,.012f,.018f,life);
            float size=Screen.height*.85f;
            GUI.DrawTexture(new Rect(-size*.24f,Screen.height-size*.7f,size,size),impact);
            GUI.DrawTexture(new Rect(Screen.width-size*.7f,-size*.31f,size,size),impact);
            GUI.color=prev;
        }
        public Vector3[] spawns, lower, upper;
        public Vector3[] supplies;
        public static Vector3[] ChestPositions()=>new[]{new Vector3(5,1,-26),new Vector3(38,1,-23),new Vector3(5,1,-6),new Vector3(22,1,-5)};
        public GameObject[] powerDoors, parts;
        public GameObject[] medical;
        readonly GameObject[] cases=new GameObject[4];
        public GameObject gate, card;
        public Transform upperDeck;
        public bool practice;
        public GameObject[] cast, gear;
        public CharacterDefinition[] bios;
        public int choice=1;
        public int[] picks={0,1,2,3,4};
        FactoryBots bots;
        GameObject portrait,magnet;
        int shown=-1;
        public bool Hunter(int id)=>id==0||id==6||id==7;
        public void Equip(int slot,int id){
            if(bios==null||id>=bios.Length)return;
            picks[slot]=id;
            models[slot]=cast[id];
            GetComponent<OnlineMovementPrototype>().roster[slot]=bios[id];
        }
        public void HideCast(){
            if(portrait){portrait.SetActive(false);Destroy(portrait);portrait=null;}
            shown=-1;
        }

        static void Style(GameObject root,int id){
            if(id<3||id>5||!root.GetComponentInChildren<Animator>().isHuman)return;
            var tint=id==3?new Color(.24f,1,.53f):id==4?new Color(1,.43f,.19f):new Color(1,.32f,.50f);
            foreach(var r in root.GetComponentsInChildren<SkinnedMeshRenderer>()){
                var block=new MaterialPropertyBlock();
                r.GetPropertyBlock(block);block.SetColor("_BaseColor",tint);r.SetPropertyBlock(block);
            }
        }
        void Outfit(Animator a,int id,bool preview){
            if(!Hunter(id)||!a||gear==null||gear.Length<6)return;
            var hand=a.isHuman?a.GetBoneTransform(HumanBodyBones.RightHand):System.Array.Find(a.GetComponentsInChildren<Transform>(),t=>t.name=="RightHand"||t.name=="arm-right");
            if(!hand)return;
            void Prop(GameObject prefab, Transform parent,float size){
                if(!prefab||!parent)return;
                bool main=parent==hand;
                var grip=new GameObject(main?"Right grip":"Left grip").transform;
                grip.SetParent(parent,false);
                var arm=parent.GetComponent<MeshFilter>();
                if(!a.isHuman&&arm&&arm.sharedMesh){
                    // Kenney arms pivot at the shoulder. Mount near the outside end of the mitten.
                    var bounds=arm.sharedMesh.bounds;
                    grip.localPosition=bounds.center+(main?Vector3.right:Vector3.left)*(bounds.extents.x*.77f);
                }else{
                    var middle=a.isHuman&&main?a.GetBoneTransform(HumanBodyBones.RightMiddleProximal):null;
                    grip.position=middle?Vector3.Lerp(hand.position,middle.position,.83f):
                        parent.position+(parent.position-parent.parent.position).normalized*.075f;
                }
                grip.rotation=a.transform.rotation;
                if(main&&!a.isHuman){
                    // Follow the animated wrist, stabilizing the prop against shoulder roll.
                    var orient=grip.gameObject.AddComponent<UnityEngine.Animations.RotationConstraint>();
                    orient.AddSource(new UnityEngine.Animations.ConstraintSource{sourceTransform=a.transform,weight=1f});
                    orient.rotationOffset=Vector3.zero;
                    orient.weight=1f;orient.locked=true;orient.constraintActive=true;
                }
                var g=Instantiate(prefab,grip);
                foreach(var c in g.GetComponentsInChildren<Collider>())c.enabled=false;
                var rs=g.GetComponentsInChildren<Renderer>();
                if(rs.Length==0)return;
                g.transform.rotation=Quaternion.identity;
                var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);
                var center=g.transform.InverseTransformPoint(b.center);
                g.transform.localScale*=size/Mathf.Max(.001f,Mathf.Max(b.size.x,Mathf.Max(b.size.y,b.size.z)));
                var display=preview?Quaternion.Euler(12,-68,0):Quaternion.identity;
                g.transform.localRotation=display*Quaternion.Euler(0,90,0);
                // The authored model origin lies in its middle. Leave the upper silhouette clear.
                var offset=main?new Vector3(.045f,.175f,.31f):new Vector3(-.055f,.045f,.14f);
                g.transform.position+=grip.position+grip.rotation*(display*offset)-g.transform.TransformPoint(center);
                if(prefab==gear[5]){magnet=g;g.SetActive(false);}
            }
            Prop(gear[0],hand,1.24f);
            if(!preview&&Hunter(id))Prop(gear[5],a.isHuman?a.GetBoneTransform(HumanBodyBones.LeftHand):System.Array.Find(a.GetComponentsInChildren<Transform>(),t=>t.name=="arm-left"),.35f);
        }
        public void Preview(){
            if(practice||!cam||cast==null||cast.Length<8||state!=null)return;
            if(shown==choice&&portrait)return;
            HideCast();shown=choice;fill.enabled=false;
            foreach(var r in deck)r.enabled=false;
            upstairs=false;
            var p=spawns[1]+Vector3.forward*.65f;
            RefreshLights(p,true);
            cam.fieldOfView=39;
            cam.transform.rotation=Quaternion.Euler(8,0,0);
            cam.transform.position=p+new Vector3(-Mathf.Clamp(cam.aspect*.54f,.8f,1.35f),.48f,-3.65f);
            portrait=Instantiate(cast[choice],p-Vector3.up,Quaternion.Euler(0,197,0));
            var driver=portrait.GetComponentInChildren<AnimationPreviewDriver>();if(driver)driver.enabled=false;
            var a=portrait.GetComponentInChildren<Animator>();
            if(!a.runtimeAnimatorController)a.runtimeAnimatorController=cast[0].GetComponentInChildren<Animator>().runtimeAnimatorController;
            a.applyRootMotion=false;
            Style(portrait,choice);a.Play("Idle");a.Update(0);
            Outfit(a,choice,true);
            var key=new GameObject("Cast key").AddComponent<Light>();
            key.transform.SetParent(portrait.transform);
            key.transform.position=p+new Vector3(-1,.95f,-1.45f);
            key.range=4;key.intensity=4;key.color=new Color(1,.81f,.65f);
        }
        public int minutes=5;
        public int actor=1;
        public MatchSimulation state;
        readonly GameObject[] actors=new GameObject[5];
        readonly Animator[] anim=new Animator[5];
        readonly float[] lastSwing=new float[5];
        readonly float[] movingUntil=new float[5];
        readonly string[] last=new string[5];
        readonly float[] transit=new float[5];
        int shots;
        float flash;
        Camera cam;
        Renderer[] deck;
        bool upstairs=true;
        readonly FactoryCollision collision=new FactoryCollision();
        public static Vector3 Step(Vector3 p,Vector2 input,float speed,float dt)=>FactoryCollision.Step(p,input,speed,dt);
        public int Link(Vector3 p)
        {
            for(int i=0;i<lower.Length;i++)
                if((p-lower[i]).sqrMagnitude<2.25f||(p-upper[i]).sqrMagnitude<2.25f)return i;
            return -1;
        }
        public bool Traverse(int slot,ref Vector3 p)
        {
            int i=Link(p);
            if(i<0||Time.time<transit[slot]||!state.Active(slot)||state.MovementFactor(slot)<=0||
               (i==3&&!state.circuitSolved)||(i==4&&p.y<4))return false;
            p=p.y>4?lower[i]:upper[i];
            transit[slot]=Time.time+.6f;
            return true;
        }
        FactorySound sound;
        Light[] fixtures;
        Light fill,beacon;
        Vector3 lightAnchor;
        void RefreshLights(Vector3 target,bool force=false)
        {
            if(fixtures==null||(!force&&(lightAnchor-target).sqrMagnitude<4))return;
            lightAnchor=target;
            System.Array.Sort(fixtures,(a,b)=>(a.transform.position-target).sqrMagnitude.CompareTo((b.transform.position-target).sqrMagnitude));
            for(int i=0;i<fixtures.Length;i++){
                var light=fixtures[i];
                bool on=i<10&&(light.transform.position-target).sqrMagnitude<625;
                if(light.enabled!=on)light.enabled=on;
            }
        }
        void Awake()
        {
            var combat=GetComponent<OnlineCombatController>();
            combat.settings=Instantiate(combat.settings);
            combat.settings.countdownSeconds=5;
            if(!combat.settings.blackout)combat.settings.missionSeconds=600;
            combat.settings.killerDelaySeconds=0;
            supplies=combat.settings.blackout?ChestPositions():new[]{spawns[2]+Vector3.forward,lower[0]+Vector3.right*.6f,upper[1]+Vector3.right*.6f};
            if(!Application.isBatchMode)for(int i=0;i<supplies.Length;i++){
                if(medical!=null&&i<medical.Length&&medical[i]){
                    cases[i]=medical[i];cases[i].SetActive(false);continue;
                }
                cases[i]=Instantiate(parts[0],supplies[i]-Vector3.up,Quaternion.identity);
                cases[i].transform.localScale*=.42f;
                foreach(var c in cases[i].GetComponentsInChildren<Collider>())c.enabled=false;
                cases[i].SetActive(false);
            }
            sound=GetComponent<FactorySound>();
            deck=upperDeck.GetComponentsInChildren<Renderer>(true);
            cam=Camera.main;
            if(cam){
                RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight=new Color(.16f,.22f,.29f);
                RenderSettings.fog=true;
                RenderSettings.fogMode=FogMode.Linear;
                RenderSettings.fogStartDistance=overhead?8:3;
                RenderSettings.fogEndDistance=22;
                cam.backgroundColor=RenderSettings.fogColor=new Color(.09f,.13f,.16f);
                foreach(var light in FindObjectsByType<Light>(FindObjectsSortMode.None)){
                    if(light.type==LightType.Directional){
                        light.color=new Color(.57f,.74f,1);
                        light.intensity=.45f;
                        light.shadows=Application.platform==RuntimePlatform.WebGLPlayer?LightShadows.None:LightShadows.Soft;
                        light.transform.rotation=Quaternion.Euler(32,-42,0);
                    }else if(light.name=="Station light"){
                        light.range=7.5f;
                        light.intensity=7;
                    }
                }
                var rim=new GameObject("Emergency reflection").AddComponent<Light>();
                rim.type=LightType.Point;
                rim.color=new Color(1,.22f,.055f);
                rim.range=5;rim.intensity=3;
                rim.transform.position=spawns[1]+new Vector3(-2,1.3f,3);
                cam.transform.rotation=Quaternion.Euler(9,0,0);
                cam.orthographic=false;
                cam.fieldOfView=58;
                cam.farClipPlane=40;
                cam.nearClipPlane=.035f;
                cam.useOcclusionCulling=false;
                fixtures=System.Array.FindAll(FindObjectsByType<Light>(FindObjectsSortMode.None),l=>l.type==LightType.Point);
                RefreshLights(spawns[1],true);
                fill=new GameObject("Shoulder bounce").AddComponent<Light>();
                fill.type=LightType.Point;fill.range=4.8f;fill.color=new Color(.78f,.86f,1);fill.intensity=2.6f;
                fill.enabled=false;
                cam.transform.position=Framing(spawns[1]);
            }
        }
        public GameObject Spawn(int slot,Vector3 p)
        {
            ResetJump(slot);
            var root=new GameObject("Player "+slot);
            root.transform.position=p;
            if(slot==0)root.transform.rotation=Quaternion.Euler(0,180,0);
            actors[slot]=root;
            if(sound)sound.Bind(slot,root);
            last[slot]=null;lastSwing[slot]=0;
            priorHp[slot]=-1;hitAt[slot]=-2;reactionUntil[slot]=0;wasDown[slot]=false;cargo[slot]=-1;
            if(Application.isBatchMode)return root;
            var model=Instantiate(models[slot],root.transform);
            model.transform.localPosition=Vector3.down;

            var preview=model.GetComponentInChildren<AnimationPreviewDriver>();
            if(preview)preview.enabled=false;
            anim[slot]=model.GetComponentInChildren<Animator>();
            if(!anim[slot].runtimeAnimatorController&&cast!=null&&cast.Length>0)anim[slot].runtimeAnimatorController=cast[0].GetComponentInChildren<Animator>().runtimeAnimatorController;
            anim[slot].applyRootMotion=false;
            BindDamage(slot,model);Style(model,picks[slot]);anim[slot].Update(0);
            Outfit(anim[slot],picks[slot],false);
            anim[slot].cullingMode=AnimatorCullingMode.AlwaysAnimate;
            anim[slot].keepAnimatorStateOnDisable=true;
            return root;
        }
        public void Present(int i,Vector3 p)
        {
            if(state!=null&&Finished(state.phase))return;
            var root=actors[i];
            Vector3 delta=p-root.transform.position;delta.y=0;
            root.transform.position=p+Vector3.up*JumpHeight(i);
            if(!anim[i]||state==null)return;
            var body=root.transform.GetChild(0);
            // The end of the Kenney fall clip lies behind the root. Center the prone pose on its collision footprint.
            var offset=state.players[i].down&&state.settings.blackout?new Vector3(-.04f,-1.085f,.5f):Vector3.down;
            body.localPosition=Vector3.MoveTowards(body.localPosition,offset,Time.deltaTime*1.55f);
            var player=state.players[i];
            bool hurt=priorHp[i]>player.health;
            if(hurt||player.eliminated&&!outPreviously[i]&&priorHp[i]>=0)hitAt[i]=Time.time;
            outPreviously[i]=player.eliminated;
            PaintDamage(i);
            root.SetActive(!player.escaped&&(!player.eliminated||Time.time-hitAt[i]<.55f));
            delta.y=0;
            if(delta.sqrMagnitude>.00001f){
                if(delta.sqrMagnitude>9)root.transform.rotation=Quaternion.LookRotation(delta);
                else
                root.transform.rotation=Quaternion.RotateTowards(root.transform.rotation,Quaternion.LookRotation(delta),Mathf.Max(12f,900f*Time.deltaTime));
                movingUntil[i]=Time.time+.14f;
            }
            bool moving=Time.time<movingUntil[i];
            if(i==0&&state.shots!=shots){shots=state.shots;flash=Time.time+.45f;
                var direction=state.bulletPosition-p;direction.y=0;
                if(direction.sqrMagnitude>.001f)root.transform.rotation=Quaternion.LookRotation(direction);}
            bool rose=wasDown[i]&&!player.down;
            bool pickup=player.carriedPart>=0&&cargo[i]<0;
            if(player.nextMelee>lastSwing[i]&&!anim[i].isHuman){
                lastSwing[i]=player.nextMelee;reaction[i]=i==0?"Punch":"Melee";reactionUntil[i]=Time.time+(i==0?.5f:.66f);
            }
            if(rose||hurt||pickup){
                reaction[i]=rose?"GetUp":hurt?"Hurt":"Pickup";
                reactionUntil[i]=Time.time+(rose ? .9f:hurt ? .38f:.52f);
            }
            priorHp[i]=player.health;wasDown[i]=player.down;cargo[i]=player.carriedPart;
            bool walking=i==followed&&Keyboard.current!=null&&Keyboard.current.leftShiftKey.isPressed;
            if(sound)sound.Motion(i,delta,walking,player.down,hurt,rose,pickup,player.eliminated);
            string next=player.down||player.eliminated?"Down":i==0&&Time.time<flash?"Shoot":
                Time.time<reactionUntil[i]&&(!moving||reaction[i]=="Hurt"||reaction[i]=="Punch")?reaction[i]:
                moving?(walking?"Walk":"Run"):"Idle";
            anim[i].speed=next=="Down"?2.4f:next=="Run"?Mathf.Clamp(state.roster[i].moveSpeed/5.7f,.85f,1.26f):next=="Walk"?1.16f:1f;
            if(last[i]!=next||(!player.down&&(hurt||rose))){
                anim[i].CrossFadeInFixedTime(next,next=="Hurt" ? .05f:.14f,0,0);
                last[i]=next;
            }
        }
        public void Rehearse()
        {
            var move=GetComponent<OnlineMovementPrototype>();
            var combat=GetComponent<OnlineCombatController>();
            HideCast();
            practice=true;
            actor=Hunter(choice)?0:Mathf.Min(choice,4);
            for(int i=0;i<5;i++)Equip(i,i==actor?choice:i);
            state=new MatchSimulation(combat.settings,move.roster);
            state.clearPath=(a,b)=>!Physics.Linecast(a,Vector3.MoveTowards(b,a,.03f),1);
            state.wallDistance=(p,d,max)=>Physics.Raycast(p,d,out var hit,max,1)?hit.distance:max;
            for(int i=0;i<5;i++){
                var player=state.players[i];
                player.connected=true;
                player.position=spawns[i];

            }
            state.Start(minutes);
            state.clock=5;
            bots=new FactoryBots(this);
            for(int i=0;i<5;i++)Spawn(i,state.players[i].position);
            state.killerUnlockAt=0;
        }
        public void PracticeTick()
        {
            collision.Begin(state);
            var k=Keyboard.current;
            if(k!=null&&Application.isFocused&&!Finished(state.phase)){
                if(k.tabKey.wasPressedThisFrame)actor=(actor+1)%5;
                if(k.spaceKey.wasPressedThisFrame||k.jKey.wasPressedThisFrame)TryJump(actor);
                var input=new Vector2((k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0),(k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0));
                var player=state.players[actor];
                player.position=JumpStep(actor,player.position,Relative(Pace(input)),state.roster[actor].moveSpeed*state.MovementFactor(actor),Time.deltaTime);
            }
            if(state.Running)bots.Tick(actor,Mathf.Min(.25f,Time.deltaTime));
            collision.Resolve(state,this);
            state.Tick(Time.deltaTime);
            state.killerUnlockAt=0;
            if(magnet)magnet.SetActive(state.Magnet&&state.PunchMotion<=0);
            for(int i=0;i<5;i++)Present(i,state.players[i].position);
        }
        float yaw;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        internal void FaceTestTarget(){yaw=0;pitch=21;}
        internal void LookAtTestChest(){yaw=0;pitch=29;}
#endif
        bool overhead;
        public bool FirstPerson=>!overhead;
        public Vector2 Relative(Vector2 input)
        {
            var d=Quaternion.Euler(0,yaw,0)*new Vector3(input.x,0,input.y);
            return new Vector2(d.x,d.z);
        }
        void Update()
        {
            if(!cam||!Application.isFocused)return;
            if(Keyboard.current!=null&&Keyboard.current.f11Key.wasPressedThisFrame){
                if(Screen.fullScreen)Screen.SetResolution(Mathf.Min(1600,Display.main.systemWidth-80),Mathf.Min(900,Display.main.systemHeight-100),FullScreenMode.Windowed);
                else Screen.SetResolution(Display.main.systemWidth,Display.main.systemHeight,FullScreenMode.FullScreenWindow);
            }
            if(titleRig){TickTitle();return;}
            if(state!=null&&Finished(state.phase))return;
            if(state==null){
                if(portrait)portrait.transform.rotation=Quaternion.Euler(0,195+Mathf.Sin(Time.time*.65f)*19,0);
                return;
            }
            if(magnet)magnet.SetActive(state.Magnet&&state.PunchMotion<=0);
            var k=Keyboard.current;
            if(k!=null&&k.bKey.wasPressedThisFrame){
                overhead=!overhead;yaw=0;
                Debug.Log("Overview "+overhead);
            }
            LookAround(k);
        }
        Vector3 Framing(Vector3 p)
        {
            if(overhead){
                cam.transform.rotation=Quaternion.Euler(52,yaw,0);
                cam.fieldOfView=42;
                return p-cam.transform.forward*9.6f;
            }
            return EyePosition(p);
        }
        int followed=-1;
        public void FocusPlayer(Vector3 p,int slot)
        {
            if(!cam||Finished(state.phase))return;
            if(followed!=slot){
                followed=slot;yaw=slot==0?180:0;pitch=4;eye=.55f;
                if(!overhead){
                    var d=(slot==0?new Vector3(36,1,-19):state.settings.partPositions[0])-p;
                    yaw=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
                }
            }
            bool above=p.y>4;
            if(above!=upstairs){upstairs=above;foreach(var r in deck)r.enabled=above;}
            foreach(var a in actors)if(a&&a.transform.childCount>0){
                var model=a.transform.GetChild(0).gameObject;
                bool visible=(a.transform.position.y>4)==above&&(overhead||a!=actors[slot]);
                if(model.activeSelf!=visible){
                    model.SetActive(visible);
                    if(visible)for(int k=1;k<5;k++)if(actors[k]==a&&state.players[k].down&&anim[k]){
                        anim[k].Play("Down",0,.99f);anim[k].Update(0);
                    }
                }
            }
            RefreshLights(p);
            var nextCam=Framing(p)+Vector3.up*JumpHeight(slot);
            cam.transform.position=overhead&&(cam.transform.position-nextCam).sqrMagnitude<9
                ?Vector3.Lerp(cam.transform.position,nextCam,1-Mathf.Exp(-16*Time.deltaTime)):nextCam;
            ViewArms(slot);
            fill.enabled=true;
            fill.transform.position=p+Vector3.up*1.22f-cam.transform.forward*1.6f+cam.transform.right*.83f;
            float recoil=Mathf.Clamp01(1-(Time.time-hitAt[slot])/.32f);
            if(recoil>0)cam.transform.Rotate(-2.1f*recoil,0,1.3f*recoil);
            if(slot==0&&flash>Time.time)cam.transform.Rotate(-3f*Mathf.Pow((flash-Time.time)/.45f,3),0,0);

        }
        public void EndPractice()
        {
            CloseResults();
            foreach(var a in actors)if(a){a.SetActive(false);Destroy(a);}
            if(beacon)Destroy(beacon.gameObject);
            ReleaseView();
            practice=false;
            for(int i=0;i<5;i++)Equip(i,i);
            foreach(var door in powerDoors)door.SetActive(true);
            gate.SetActive(true);
            state=null;
            followed=-1;yaw=0;actor=1;shots=0;flash=0;
            System.Array.Clear(transit,0,5);
            System.Array.Clear(movingUntil,0,5);
        }
        Renderer[] foreground;
        readonly RaycastHit[] obstacles=new RaycastHit[10];
        readonly System.Collections.Generic.List<Renderer> faded=new System.Collections.Generic.List<Renderer>();
        void LateUpdate()
        {
            if(state!=null&&Finished(state.phase)){PlaceWinners();return;}
            if(titleRig)return;
            Chests();
            if(sound)sound.Sync(state);
            UpdateSky();
            foreach(var r in faded)if(r)r.forceRenderingOff=false;
            faded.Clear();
            if(overhead&&state!=null&&cam&&followed>=0){
                if(foreground==null)foreground=System.Array.FindAll(FindObjectsByType<Renderer>(FindObjectsSortMode.None),
                    r=>r.bounds.size.y>3.5f&&r.transform.root.name=="Last Light churchyard");
                foreach(var r in foreground){
                    if(!r)continue;
                    var screen=cam.WorldToViewportPoint(r.bounds.center);
                    if(screen.z>0&&screen.z<9&&screen.y<.52f&&screen.x>-.15f&&screen.x<1.15f){
                        r.forceRenderingOff=true;faded.Add(r);
                    }
                }
                var center=state.players[followed].position;
                var dir=center-cam.transform.position;
                int n=Physics.SphereCastNonAlloc(cam.transform.position,.64f,dir.normalized,obstacles,dir.magnitude-.5f,1,QueryTriggerInteraction.Ignore);
                for(int j=0;j<n;j++){
                    foreach(var r in obstacles[j].collider.GetComponentsInChildren<Renderer>()){
                        r.forceRenderingOff=true;faded.Add(r);
                    }
                }
            }
            if(state==null)return;
            foreach(var door in powerDoors)door.SetActive(!state.circuitSolved);
            gate.SetActive(state.phase!=MatchPhase.Escape);
            for(int i=0;i<3;i++){
                parts[i].SetActive(state.partOwners[i]==-1);
                parts[i].transform.position=state.partPositions[i]-Vector3.up;
            }
            card.SetActive(state.settings.blackout?state.circuitSolved:!state.cardInserted&&state.cardHolder<0);
            card.transform.position=state.cardPosition+Vector3.up*(state.settings.blackout ? .4f:-1);
            if(state.settings.blackout){
                if(!beacon){
                    beacon=new GameObject("Last flame").AddComponent<Light>();
                    beacon.type=LightType.Point;beacon.range=4;beacon.intensity=5;beacon.color=new Color(1,.48f,.1f);
                }
                int owner=state.circuitSolved?-2:state.partOwners[0];
                var location=owner>0?state.players[owner].position+Vector3.up*.75f:owner==-2?state.settings.generatorPosition:state.partPositions[0];
                beacon.transform.position=location+Vector3.up*.55f;
                if(owner>0&&(overhead||owner!=followed)){parts[0].SetActive(true);parts[0].transform.position=location;}
            }
        }
    }
}
