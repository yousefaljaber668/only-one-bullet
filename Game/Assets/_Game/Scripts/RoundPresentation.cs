using UnityEngine;
using UnityEngine.InputSystem;

namespace OneBullet
{
    public sealed partial class FactoryStage
    {
        GameObject podium;
        MatchPhase displayed;
        public static bool Finished(MatchPhase p)=>p==MatchPhase.SurvivorsWin||p==MatchPhase.KillerWin||p==MatchPhase.Aborted||p==MatchPhase.Timeout||p==MatchPhase.Draw;
        string announcedResult;
        public void ResultVoice(bool won){
            string clip=won?"VictoryVoice":"DefeatVoice";
            if(announcedResult==clip||!sound)return;
            announcedResult=clip;
            sound.Announce(clip);
        }
        void CloseResults(){
            if(announcedResult!=null&&sound)sound.StopAnnouncement();
            announcedResult=null;
            if(podium){podium.SetActive(false);Destroy(podium);podium=null;}
        }
        void PlaceWinners(){
            if(!cam||Application.isBatchMode)return;
            ReleaseView();
            if(displayed!=state.phase)CloseResults();
            displayed=state.phase;
            if(!podium){
                podium=new GameObject("Round winners");
                bool team=displayed==MatchPhase.SurvivorsWin;
                for(int i=team?1:0;i<(team?5:displayed==MatchPhase.KillerWin?1:0);i++){
                    float x=team?(i-2.5f)*1.28f:0;
                    var model=Instantiate(cast[picks[i]],new Vector3(17+x,0,-26+.13f*Mathf.Abs(x)),Quaternion.Euler(0,180+x*7,0),podium.transform);
                    var driver=model.GetComponentInChildren<AnimationPreviewDriver>();if(driver)driver.enabled=false;
                    var a=model.GetComponentInChildren<Animator>();
                    if(a){a.applyRootMotion=false;a.Play("Idle",0,.21f*i);a.Update(0);Style(model,picks[i]);}
                }
                var key=new GameObject("Winner light").AddComponent<Light>();
                key.transform.SetParent(podium.transform);
                key.transform.position=new Vector3(17,3,-28);
                key.range=7;key.intensity=6;key.color=new Color(1,.84f,.66f);
            }
            foreach(var a in actors)if(a&&a.activeSelf)a.SetActive(false);
            fill.enabled=false;
            cam.fieldOfView=40;
            float z=Mathf.Max(4.65f,7.6f/cam.aspect);
            cam.transform.position=new Vector3(17,1.35f,-26-z);
            cam.transform.LookAt(new Vector3(17,.96f,-26));
        }
    }

    public sealed partial class OnlineCombatController
    {
        void Results(){
            var phase=match.phase;
            bool team=phase==MatchPhase.SurvivorsWin,hunter=phase==MatchPhase.KillerWin;
            int resultSlot=stage&&stage.practice?stage.actor:localSlot;
            bool win=team&&resultSlot>0||hunter&&resultSlot==0;
            if(stage&&phase!=MatchPhase.Draw&&phase!=MatchPhase.Aborted)stage.ResultVoice(win);
            string title=phase==MatchPhase.Draw?"DRAW":phase==MatchPhase.Aborted?"DISCONNECTED":win?"VICTORY":"DEFEAT";
            string caption=team?"WINNERS    /    SURVIVORS":hunter?"WINNER    /    HUNTER":phase==MatchPhase.Timeout?"TIME UP    /    NO WINNERS":"ROUND ENDED";
            var ink=win?new Color(.42f,1,.8f):new Color(1,.43f,.22f);
            float w=Screen.width,h=Screen.height,k=Mathf.Clamp(Mathf.Min(w/1280f,h/720f),.58f,2.4f);
            var style=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter};
            void Line(string msg,float y,float height,int size,Color color){
                style.normal.textColor=color;style.fontSize=(int)(size*k);
                GUI.Label(new Rect(0,y*k,w,height*k),msg,style);
            }
            GUI.color=new Color(.018f,.035f,.055f,.93f);
            GUI.DrawTexture(new Rect(0,0,w,142*k),Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0,h-132*k,w,132*k),Texture2D.whiteTexture);
            GUI.color=Color.white;
            Line(title,5,86,66,ink);Line(caption,88,40,24,Color.white);
            string names="";
            for(int i=team?1:0;i<(team?5:hunter?1:0);i++)
                names+=(names.Length==0?"":"     /     ")+movement.roster[i].characterId.ToUpper();
            Line(names,h/k-124,38,22,Color.white);
            Rect button=new Rect((w-330*k)*.5f,h-76*k,330*k,54*k);
            GUI.color=ink;GUI.DrawTexture(button,Texture2D.whiteTexture);GUI.color=Color.white;
            style.normal.textColor=Color.black;style.fontSize=(int)(19*k);
            GUI.Label(button,"RETURN TO MENU    [ ENTER ]",style);
            if(GUI.Button(button,GUIContent.none,GUIStyle.none))LeaveResults();
        }
        void LeaveResults(){
            if(stage.practice)stage.EndPractice();else if(network!=null)network.Shutdown();
        }
        void ActionCard(string key,string action,string detail,float progress=-1){
            float k=Mathf.Clamp(Mathf.Min(Screen.width/1120f,Screen.height/670f),.58f,2.3f);
            float x=Screen.width*.5f-247*k,y=Screen.height*.74f-42*k;
            Color warm=new Color(1,.72f,.33f);
            void Bar(float a,float b,float w,float h,Color ink){
                GUI.color=ink;GUI.DrawTexture(new Rect(x+a*k,y+b*k,w*k,h*k),Texture2D.whiteTexture);GUI.color=Color.white;
            }
            var st=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,padding=new RectOffset(),wordWrap=false,clipping=TextClipping.Clip};
            void Caption(string text,float a,float b,float w,float h,int size,Color ink){
                st.normal.textColor=ink;st.fontSize=Mathf.RoundToInt(size*k);
                var content=new GUIContent(text);
                var rect=new Rect(x+a*k,y+b*k,w*k,h*k);
                while(st.fontSize>8){
                    var measured=st.CalcSize(content);
                    if(measured.x<=rect.width-4&&measured.y<=rect.height-2)break;
                    st.fontSize--;
                }
                GUI.Label(rect,content,st);
            }
            Bar(0,0,494,86,new Color(.017f,.034f,.05f,.96f));
            Bar(12,12,62,62,warm);
            st.alignment=TextAnchor.MiddleCenter;Caption(key,12,12,62,62,key.Length>1?17:36,Color.black);
            st.alignment=TextAnchor.MiddleLeft;
            Caption(action.ToUpper(),90,7,392,35,23,Color.white);
            Caption(detail,90,44,392,29,16,warm);
            if(progress>=0)Bar(0,80,494*Mathf.Clamp01(progress),6,new Color(.27f,1,.75f));
        }
        void RecoveryCard(){
            if(match.bullet==BulletLocation.Loaded)return;
            bool pulling=match.bullet==BulletLocation.Recovering;
            var type=pulling?match.recoveryOrigin:match.bullet;
            string from=match.bodySlot>0?movement.roster[match.bodySlot].characterId.ToUpper():type==BulletLocation.Wall?"WALL":"GROUND";
            bool nearby=Near(match.bulletPosition)&&!Physics.Linecast(here,Vector3.MoveTowards(match.bulletPosition,here,.03f),1,QueryTriggerInteraction.Ignore);
            float duration=Mathf.Max(.01f,match.RecoverySeconds);
            if(pulling)ActionCard("Q","Recovering from "+from,"Stay still   /   "+Mathf.Max(0,duration-match.recoveryProgress).ToString("F1")+" s left   /   Q cancels",match.recoveryProgress/duration);
            else if(!nearby&&!match.Magnet)ActionCard("E","Move closer to the bullet",from+"   /   "+Compass(match.bulletPosition)+"   /   then press E");
            else ActionCard("E",(match.Magnet?"Recall":"Take")+" bullet   /   "+from,(match.Magnet?"MAGNET":"MANUAL")+"   /   Press once, then stay still   "+duration.ToString("F1")+" s");
        }
    }
}