using UnityEngine;
using UnityEngine.InputSystem;

namespace OneBullet
{
    public sealed partial class FactoryStage
    {
        readonly bool castTest=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"--cast-test")>=0;
        float pitch=4,eye=.55f,strideTime,sway;
        GameObject sleeves,held,recall,flame;
        readonly GameObject[] handTools=new GameObject[5];
        readonly int[] equippedTools=new int[5];
        static readonly float[] toolLength={0,.78f,.83f,.43f,1.03f};
        static readonly float[] gripOffset={0,.34f,.27f,.29f,.36f};
        Transform rightPivot,leftPivot;
        readonly GameObject[] carriedTools=new GameObject[5];
        Vector2 turnLag;
        float draw;
        int readyTool;
        public GameObject roundModel;
        int previousSlot=-1;
        Light sun;
        Material sky;
        bool released;
        void ReleaseView()
        {
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
            released=false;
            if(sleeves)sleeves.SetActive(false);
        }
        void OnDisable(){if(cam)ReleaseView();}
        void LookAround(Keyboard k)
        {
            if(castTest)return;
            if(Application.isBatchMode||!state.Running&&state.phase!=MatchPhase.Countdown||overhead){
                ReleaseView();return;
            }
            if(k!=null&&k.leftAltKey.wasPressedThisFrame)released=!released;
            if(released){Cursor.lockState=CursorLockMode.None;Cursor.visible=true;return;}
            Cursor.lockState=CursorLockMode.Locked;Cursor.visible=false;
            var m=Mouse.current;
            if(m!=null){
                var d=m.delta.ReadValue();
                yaw+=Mathf.Clamp(d.x*.115f,-45,45);
                pitch=Mathf.Clamp(pitch-Mathf.Clamp(d.y*.115f,-30,30),-65,68);
            }
            if(k!=null)yaw+=((k.rightArrowKey.isPressed?1:0)-(k.leftArrowKey.isPressed?1:0))*120*Time.deltaTime;
        }
        Vector3 EyePosition(Vector3 p)
        {
            bool playing=state!=null&&followed>=0;
            bool low=playing&&state.players[followed].down;
            bool moving=playing&&movingUntil[followed]>Time.time;
            bool slow=Keyboard.current!=null&&Keyboard.current.leftShiftKey.isPressed;
            float dt=Mathf.Min(Time.unscaledDeltaTime,.06f);
            eye=Mathf.MoveTowards(eye,low?-.45f:.55f,dt*3.3f);
            sway=Mathf.MoveTowards(sway,moving&&!low?1:0,dt*6);
            strideTime+=dt*(slow?6:10)*sway;
            cam.fieldOfView=Mathf.Lerp(cam.fieldOfView,68+sway*(slow?0:4),1-Mathf.Exp(-12*dt));
            cam.transform.rotation=Quaternion.Euler(pitch,yaw,Mathf.Sin(strideTime)*.36f*sway);
            return p+Vector3.up*(eye+Mathf.Sin(2*strideTime)*.018f*sway);
        }
        GameObject ViewProp(GameObject original,Vector3 offset,Vector3 angle,float length)
        {
            var g=Instantiate(original,sleeves.transform);
            foreach(var c in g.GetComponentsInChildren<Collider>())c.enabled=false;
            var rs=g.GetComponentsInChildren<Renderer>(true);
            if(rs.Length==0)return g;
            if(original.name.StartsWith("arm-"))foreach(var r in rs)r.material.color*=new Color(.62f,.63f,.65f,1);
            g.transform.localRotation=Quaternion.Euler(angle);
            var bounds=rs[0].bounds;
            foreach(var r in rs){bounds.Encapsulate(r.bounds);r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;}
            g.transform.localScale*=length/Mathf.Max(.001f,bounds.size.magnitude);
            bounds=rs[0].bounds;foreach(var r in rs)bounds.Encapsulate(r.bounds);
            g.transform.position+=sleeves.transform.TransformPoint(offset)-bounds.center;
            return g;
        }
        void ViewArms(int slot)
        {
            if(Application.isBatchMode)return;
            if(!sleeves){
                Transform Wrist(string label,float side){
                    var t=new GameObject(label).transform;
                    t.SetParent(sleeves.transform,false);
                    t.localPosition=new Vector3(.16f*side,-.137f,.3f);
                    return t;
                }
                sleeves=new GameObject("First person");
                sleeves.transform.SetParent(cam.transform,false);
                rightPivot=Wrist("Right grip",1);leftPivot=Wrist("Left grip",-1);
                var limbs=cast[0].GetComponentsInChildren<Transform>(true);
                foreach(var t in limbs){
                    if(t.name!="arm-right"&&t.name!="arm-left")continue;
                    int side=t.name=="arm-right"?1:-1;
                    ViewProp(t.gameObject,new Vector3(.171f*side,-.161f,.242f),new Vector3(0,-side*112,side*13),.305f).transform.SetParent(side==1?rightPivot:leftPivot,true);
                }
                held=ViewProp(gear[0],new Vector3(.159f,-.127f,.35f),new Vector3(0,90,0),.34f);
                recall=ViewProp(gear[5],new Vector3(-.149f,-.11f,.312f),Vector3.zero,.13f);
                flame=ViewProp(parts[0],new Vector3(.174f,-.102f,.374f),Vector3.zero,.174f);
                void Tool(int id,Vector3 angles,float length){
                    var axis=Quaternion.Euler(angles)*(id==3?Vector3.down:Vector3.up);
                    var center=rightPivot.localPosition+axis*(gripOffset[id]*length);
                    var tool=handTools[id]=ViewProp(gear[id],center,angles,length);
                    tool.transform.SetParent(rightPivot,true);
                    tool.SetActive(false);
                }
                Tool(1,new Vector3(17,-34,-12),.345f);
                Tool(2,new Vector3(20,-31,-13),.36f);
                Tool(3,new Vector3(34,-12,185),.245f);
                Tool(4,new Vector3(24,-27,-6),.39f);
                held.transform.SetParent(rightPivot,true);
                recall.transform.SetParent(leftPivot,true);
                flame.transform.SetParent(leftPivot,true);
                flame.transform.localPosition+=Vector3.left*.338f;
                var glow=sleeves.AddComponent<Light>();glow.range=.85f;glow.intensity=.026f;
            }
            var me=state.players[slot];
            sleeves.SetActive(!overhead&&!me.escaped&&!me.eliminated);
            UpdateTools();
            int equipped=slot>0&&!me.down&&me.tool>=1&&me.tool<=4?me.tool:0;
            bool armed=equipped!=0;
            held.SetActive(slot==0);
            for(int i=1;i<=4;i++)if(handTools[i].activeSelf!=(equipped==i))handTools[i].SetActive(equipped==i);
            bool pulling=slot==0&&state.bullet==BulletLocation.Recovering;
            recall.SetActive(slot==0&&state.Magnet&&state.PunchMotion<=0);
            flame.SetActive(slot>0&&!me.down&&me.carriedPart==0&&!state.circuitSolved);
            bool work=state.altarActor==slot||me.reviveTarget>0||System.Array.IndexOf(state.leverActors,slot)>=0;
            if(previousSlot!=slot||readyTool!=equipped){
                previousSlot=slot;readyTool=equipped;draw=1;turnLag=Vector2.zero;
            }
            float dt=Mathf.Min(Time.deltaTime,.05f);
            draw=Mathf.MoveTowards(draw,0,dt*3.6f);
            var delta=Mouse.current==null||released||castTest?Vector2.zero:Mouse.current.delta.ReadValue();
            turnLag=Vector2.Lerp(turnLag,Vector2.ClampMagnitude(delta*.0006f,.018f),1-Mathf.Exp(-15*dt));
            float recoil=slot==0?Mathf.Clamp01((flash-Time.time)/.45f):0;
            recoil=recoil*recoil*recoil;
            float swing=armed&&reaction[slot]=="Melee"?Mathf.Clamp01(1-(reactionUntil[slot]-Time.time)/.66f):0;
            float windup=Mathf.Sin(Mathf.PI*Mathf.Clamp01(swing*4));
            float hit=Mathf.Sin(Mathf.PI*Mathf.Clamp01((swing-.24f)/.76f));
            float reach=pulling?Mathf.Sin(Mathf.PI*Mathf.Clamp01(state.recoveryProgress/Mathf.Max(.01f,state.RecoverySeconds))):0;
            float bob=work?.025f*Mathf.Sin(Time.time*6):0;
            sleeves.transform.localPosition=new Vector3(.011f*Mathf.Sin(strideTime)*sway-turnLag.x,
                .008f*Mathf.Cos(strideTime*2)*sway+.0025f*Mathf.Sin(Time.time*2.2f)-turnLag.y-(me.down?.053f:0),0);
            rightPivot.localPosition=new Vector3(.16f+.035f*windup-.131f*hit,-.137f+bob+.029f*recoil-.195f*draw+.038f*hit,
                .3f-.044f*recoil-.024f*windup+.112f*hit);
            rightPivot.localRotation=Quaternion.Euler(-14*recoil-28*windup+64*hit+36*draw,12*windup-26*hit,18*hit);
            if(equipped==3){
                rightPivot.localPosition+=new Vector3(.04f*hit,0,.095f*hit);
                rightPivot.localRotation*=Quaternion.Euler(-23*hit,15*hit,0);
            }else if(equipped==4||equipped==1){
                rightPivot.localRotation*=Quaternion.Euler(0,0,(equipped==4?37:16)*(hit-windup));
            }
            leftPivot.localPosition=new Vector3(-.16f+.07f*reach,-.137f-bob+.05f*reach,.3f+.115f*reach);
            leftPivot.localRotation=Quaternion.Euler(-12*reach,18*reach,9*reach);
            if(slot==0&&state.PunchMotion>0){
                float t=1-state.PunchMotion;
                float hitL=Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-.12f)/.88f));
                leftPivot.localPosition+=new Vector3(.11f,.105f,.195f)*hitL;
                leftPivot.localRotation*=Quaternion.Euler(-12*hitL,19*hitL,-26*hitL);
            }
        }
        void UpdateTools()
        {
            for(int i=1;i<5;i++){
                var p=state.players[i];
                int id=p.tool;
                bool show=id>=1&&id<=4&&!p.down&&!p.eliminated&&!p.escaped;
                if(carriedTools[i]&&equippedTools[i]!=id){
                    carriedTools[i].SetActive(false);Destroy(carriedTools[i]);carriedTools[i]=null;
                }
                if(show&&!carriedTools[i]&&anim[i]){
                    var hand=System.Array.Find(anim[i].GetComponentsInChildren<Transform>(true),t=>t.name=="RightHand");
                    if(!hand)continue;
                    equippedTools[i]=id;
                    var tool=carriedTools[i]=Instantiate(gear[id],hand);
                    foreach(var col in tool.GetComponentsInChildren<Collider>())col.enabled=false;
                    var r=tool.GetComponentInChildren<Renderer>(true);
                    tool.transform.rotation=Quaternion.identity;
                    var center=tool.transform.InverseTransformPoint(r.bounds.center);
                    tool.transform.localScale*=toolLength[id]/Mathf.Max(.001f,r.bounds.size.y);
                    tool.transform.localRotation=Quaternion.Euler(0,0,id==3?110:-70);
                    var axis=id==3?-tool.transform.up:tool.transform.up;
                    tool.transform.position+=hand.position+axis*(gripOffset[id]*toolLength[id])-tool.transform.TransformPoint(center);
                }
                if(carriedTools[i])carriedTools[i].SetActive(show);
            }
        }
        public void PlaceRound(GameObject beacon)
        {
            if(state==null||Application.isBatchMode||!beacon.activeSelf)return;
            if(roundModel&&beacon.transform.childCount==0){
                var model=Instantiate(roundModel,beacon.transform);
                foreach(var c in model.GetComponentsInChildren<Collider>())c.enabled=false;
                var rs=model.GetComponentsInChildren<Renderer>();
                if(rs.Length>0){
                    var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);
                    model.transform.localScale*=.19f/Mathf.Max(.001f,b.size.magnitude);
                    b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);
                    model.transform.position+=beacon.transform.position-b.center;
                }
            }
            if(state.bullet!=BulletLocation.Recovering||!state.Magnet)return;
            float t=Mathf.SmoothStep(0,1,state.recoveryProgress/Mathf.Max(.01f,state.RecoverySeconds));
            Vector3 palm=followed==0&&FirstPerson&&leftPivot?leftPivot.position:
                magnet&&magnet.activeInHierarchy?magnet.transform.position:state.players[0].position;
            beacon.transform.position=Vector3.Lerp(state.bulletPosition,palm,t)+Vector3.up*(1.8f*t*(1-t));
        }
        void UpdateSky()
        {
            if(!cam||Application.isBatchMode||!RenderSettings.skybox)return;
            if(!sky){
                sky=new Material(RenderSettings.skybox);RenderSettings.skybox=sky;
                cam.clearFlags=CameraClearFlags.Skybox;
                foreach(var l in FindObjectsByType<Light>(FindObjectsSortMode.None))if(l.type==LightType.Directional){sun=l;break;}
            }
            float elapsed=state==null?0:state.phase==MatchPhase.Escape?60:state.Running?Mathf.Max(0,state.roundSeconds-state.clock):0;
            float day=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(8,48,elapsed));
            float amber=4*day*(1-day);
            sky.SetFloat("_Exposure",Mathf.Lerp(.016f,.62f,day));
            sky.SetColor("_Tint",Color.Lerp(new Color(.19f,.26f,.47f),new Color(.58f,.56f,.53f),day));
            RenderSettings.ambientLight=Color.Lerp(new Color(.19f,.23f,.34f),new Color(.56f,.60f,.66f),day);
            RenderSettings.fogColor=Color.Lerp(new Color(.055f,.088f,.15f),new Color(.57f,.65f,.72f),day)+new Color(.17f,.04f,0,0)*amber;
            RenderSettings.fogStartDistance=overhead?8:4;RenderSettings.fogEndDistance=24+day*14;
            if(sun){
                sun.color=Color.Lerp(Color.Lerp(new Color(.46f,.59f,1),new Color(1,.92f,.79f),day),new Color(1,.4f,.18f),amber);
                sun.intensity=.5f+day*1.05f;
                sun.transform.rotation=Quaternion.Euler(20+day*28,-47+day*34,0);
            }
        }
    }
}