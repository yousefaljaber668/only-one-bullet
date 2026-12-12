using UnityEngine;
using UnityEngine.InputSystem;
namespace OneBullet
{
    public sealed partial class FactoryStage
    {
        readonly Transform[] lids=new Transform[4], rewards=new Transform[4];
        readonly Quaternion[] closed=new Quaternion[4];
        readonly float[] openTime=new float[4];
        void Chests()
        {
            for(int i=0;i<cases.Length;i++){
                var chest=cases[i];if(!chest)continue;
                bool active=state!=null&&state.Running;
                bool opened=active&&(state.claimed&(1<<i))!=0;
                chest.SetActive(active&&(!opened||state.settings.blackout));
                if(!active){openTime[i]=0;continue;}
                if(!state.settings.blackout||Application.isBatchMode)continue;
                if(!lids[i]){
                    lids[i]=System.Array.Find(chest.GetComponentsInChildren<Transform>(true),t=>t.name=="lid");
                    if(!lids[i])continue;
                    closed[i]=lids[i].rotation;
                    foreach(var t in chest.GetComponentsInChildren<Transform>())if(t.name=="bottle")t.gameObject.SetActive(false);
                    if(gear[i+1]){
                        var reward=Instantiate(gear[i+1],chest.transform);
                        foreach(var c in reward.GetComponentsInChildren<Collider>())c.enabled=false;
                        var rs=reward.GetComponentsInChildren<Renderer>();
                        if(rs.Length>0){
                            var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);
                            reward.transform.localScale*=.68f/Mathf.Max(.01f,b.size.magnitude);
                        }
                        rewards[i]=reward.transform;
                    }
                }
                float t0=openTime[i]=opened?Mathf.Min(1.35f,openTime[i]+Time.deltaTime):0;
                lids[i].rotation=Quaternion.AngleAxis(Mathf.SmoothStep(0,102,t0/.38f),Vector3.right)*closed[i];
                if(rewards[i]){
                    rewards[i].gameObject.SetActive(t0>.12f&&t0<1.3f);
                    rewards[i].position=supplies[i]+Vector3.up*(-.66f+Mathf.SmoothStep(0,1.03f,t0/.68f));
                    rewards[i].rotation=Quaternion.Euler(0,240*t0,i==2?232:52);
                }
            }
        }
    }

    public sealed partial class OnlineCombatController
    {
        int searching=-1;
        float search,notice,lastConfirmed,hitUntil;
        int hitSlot=-1;
        int lastTool;
        static string ToolLabel(int id)=>id switch {1=>"AXE",2=>"HAMMER",3=>"DAGGER",4=>"SWORD",_=>"MELEE"};
        Font hearts;
        void Search(int slot,Keyboard k)
        {
            var me=match.players[slot];
            if(!match.Running){notice=search=0;lastTool=0;searching=-1;return;}
            if(me.tool!=lastTool)notice=me.tool>0?Time.time+2:0;
            lastTool=me.tool;
            int target=-1;
            if(slot>0&&!me.down&&!me.eliminated&&!me.escaped&&!me.armed)
                for(int j=0;j<stage.supplies.Length;j++)if((match.claimed&(1<<j))==0&&Near(stage.supplies[j])){target=j;break;}
            if(searching!=target||!k.gKey.isPressed)search=0;
            searching=target;
            if(target<0||!k.gKey.isPressed)return;
            search+=Time.deltaTime;
            if(search>=.85f){Send(MatchAction.Kit,target);search=0;}
        }
        void VitalHUD(int seconds)
        {
            var me=match.players[localSlot];
            var max=movement.roster[localSlot].maxHealth;
            var gold=new Color(1,.76f,.37f);
            var red=new Color(1,.22f,.23f);
            var panel=new Color(.02f,.035f,.053f,.9f);
            float mid=Screen.width*.5f,baseY=Screen.height;
            var style=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold,padding=new RectOffset()};
            void Box(float x,float y,float w,float h,Color ink){
                GUI.color=ink;GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);GUI.color=Color.white;
            }
            void Label(float x,float y,float w,float h,string str,int size,Color ink){
                style.fontSize=size;style.normal.textColor=ink;GUI.Label(new Rect(x,y,w,h),str,style);
            }
            if(match.Running){
                Color tint=seconds<=60?red:gold;
                Box(mid-79,8,158,66,panel);
                Label(mid-79,12,158,16,match.phase==MatchPhase.Escape?"EXIT OPEN":"ROUND TIME",11,tint);
                Label(mid-79,26,158,42,(seconds/60).ToString("00")+":"+(seconds%60).ToString("00"),32,Color.white);
                Box(mid-79,71,158*Mathf.Clamp01(seconds/(float)match.roundSeconds),3,tint);
            }else if(match.phase==MatchPhase.Timeout)Label(mid-200,105,400,40,"TIME UP   /   EVERYONE LOST",22,red);
            int total=Mathf.CeilToInt(max/10f),rows=(total+9)/10;
            Box(9,baseY-41-rows*19,236,33+rows*19,panel);
            if(!hearts)hearts=Font.CreateDynamicFontFromOSFont("Segoe UI Symbol",20);
            style.font=hearts;style.fontStyle=FontStyle.Normal;
            for(int j=0;j<total;j++){
                float x=16+j%10*22,y=baseY-53-j/10*19;
                float f=Mathf.Clamp01((me.health-j*10)/10f);
                Label(x,y,22,22,"\u2665",20,new Color(.32f,.24f,.26f));
                if(f>0){GUI.BeginGroup(new Rect(x,y,22*f,22));Label(0,0,22,22,"\u2665",20,red);GUI.EndGroup();}
            }
            style.font=null;style.fontStyle=FontStyle.Bold;
            if(localSlot==0&&match.Running)HunterStatus();
            if(match.Running&&stage.JumpHeight(localSlot)>.06f)Label(mid-60,baseY-85,120,26,"JUMP",14,gold);
            if(localSlot>0&&match.Running&&!me.down&&!me.eliminated&&!me.escaped){
                Label(9,baseY-65-rows*19,236,22,(me.tool>0?"LMB  "+ToolLabel(me.tool):"G   SEARCH CHESTS")+(me.kit?"    H  HEAL":""),14,gold);
                if(me.armed){
                    if(hitSlot!=localSlot||lastConfirmed>me.nextMelee){hitSlot=localSlot;lastConfirmed=me.nextMelee;hitUntil=0;}
                    if(me.nextMelee>lastConfirmed){lastConfirmed=me.nextMelee;hitUntil=Time.time+.52f;}
                    var hunter=match.players[0];
                    var d=Vector3.Distance(here,hunter.position);
                    if(d<5||Time.time<hitUntil){
                        bool close=d<=settings.meleeRange+.36f&&!Physics.Linecast(here,hunter.position,1,QueryTriggerInteraction.Ignore);
                        float wait=me.nextMelee-match.elapsed;
                        string msg=Time.time<hitUntil?"HIT  -"+match.ToolDamage(me.tool):!close?"GET CLOSER":wait>0?wait.ToString("F1")+" s":"LMB   STRIKE";
                        Box(mid-121,baseY-220,242,32,panel);
                        Label(mid-121,baseY-220,242,32,msg+"   /   HUNTER "+Mathf.CeilToInt(hunter.health)+" HP",14,Time.time<hitUntil?red:gold);
                    }
                }
                if(notice>Time.time){
                    Box(mid-130,baseY-176,260,36,panel);
                    Label(mid-130,baseY-176,260,34,notice>Time.time?ToolLabel(me.tool)+" EQUIPPED":"HOLD  G   /   "+ToolLabel(searching+1)+" + MEDKIT",15,gold);
                    Box(mid-130,baseY-143,260*Mathf.Clamp01(search/.85f),3,gold);
                }
            }
        }
        void Waypoint(Vector3 point,string label)
        {
            var p=Camera.main.WorldToScreenPoint(point+Vector3.up*1.1f);
            if(p.z<=0||p.x<0||p.x>Screen.width)return;
            var box=new Rect(Mathf.Clamp(p.x-91,8,Screen.width-190),Mathf.Clamp(Screen.height-p.y,100,Screen.height-210),182,28);
            GUI.color=new Color(.04f,.035f,.025f,.91f);GUI.DrawTexture(box,Texture2D.whiteTexture);GUI.color=Color.white;
            var st=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontSize=13,fontStyle=FontStyle.Bold};
            st.normal.textColor=new Color(1,.8f,.39f);
            GUI.Label(box,label+"  /  "+Mathf.CeilToInt(Vector3.Distance(point,here))+" m",st);
        }
    }
}