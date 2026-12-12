using UnityEngine;
using UnityEngine.InputSystem;
namespace OneBullet
{
    public sealed partial class OnlineCombatController
    {
        FactoryStage stage;
        int localSlot;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        float nextAutoStart;
#endif
        Vector3 here;
        string prompt;
        MatchAction actionHere;
        int targetHere;
        #if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        internal void TestMap(bool visible)=>mapOpen=visible&&localSlot>0;
        #endif
        bool Near(Vector3 p)=>Vector3.Distance(here,p)<=settings.interactionRange;
        void Offer(string label,MatchAction action,int target=-1)
        {prompt=label;actionHere=action;targetHere=target;}
        void FactoryInput(int slot,Vector3 p)
        {
            localSlot=slot; here=p;
            if(FactoryStage.Finished(match.phase)){
                var key=Keyboard.current;
                if(Application.isFocused&&key!=null&&(key.enterKey.wasPressedThisFrame||key.escapeKey.wasPressedThisFrame))LeaveResults();
                return;
            }
            if(match.phase!=MatchPhase.Lobby)stage.FocusPlayer(p,slot);
            var me=match.players[slot];
            prompt=null;
            #if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if(Application.isBatchMode&&network!=null&&!network.IsServer&&slot==0&&match.phase==MatchPhase.Lobby&&
                System.Array.TrueForAll(match.players,player=>player.connected)&&Time.unscaledTime>=nextAutoStart){
                nextAutoStart=Time.unscaledTime+2;Send(MatchAction.Start);
            }
#endif
            if(match.phase==MatchPhase.Lobby){
                var key=Keyboard.current;
                if(key!=null&&Application.isFocused){
                    if(key.escapeKey.wasPressedThisFrame){network.Shutdown();return;}
                    if(key.eKey.wasPressedThisFrame)Send(MatchAction.Start);
                }
                return;
            }
            if(match.Running&&!me.down&&!me.eliminated&&!me.escaped){
                int link=stage.Link(p);if(link>=0&&(link!=3||match.circuitSolved)&&(link!=4||p.y>4))Offer(p.y>4?"Descend":"Ascend",MatchAction.Traverse);
                if(slot>0){
                    if(me.carriedPart<0)for(int i=0;i<3;i++)
                        if(match.partOwners[i]==-1&&Near(match.partPositions[i]))Offer(match.circuitSolved?"Take relic":"Pick up the only lantern",MatchAction.TakePart,i);
                    if(me.carriedPart>=0&&Near(settings.generatorPosition))Offer(match.circuitSolved?"Place relic   /   5 s":"Light altar   /   5 s",MatchAction.InstallPart);
                    if(!settings.blackout&&match.circuitSolved&&!match.cardInserted&&match.cardHolder<0&&Near(match.cardPosition))Offer("Take pass",MatchAction.TakeCard);
                    if(match.cardHolder==slot&&Near(settings.cardPanelPosition))Offer("Scan pass",MatchAction.InsertCard);
                    if(match.cardInserted&&!match.gateOpening)for(int i=0;i<2;i++)
                        if(Near(settings.leverPositions[i]))Offer("Light brazier - stand still",MatchAction.Lever,i);
                    if(match.phase==MatchPhase.Escape&&Near(settings.exitPosition))Offer("Escape",MatchAction.Exit,0);
                    if(match.EmergencyOpen&&Near(settings.emergencyPosition))Offer("Escape",MatchAction.Exit,1);
                    for(int i=1;i<5;i++)if(i!=slot&&match.players[i].down&&!match.players[i].eliminated&&
                        (stage.practice?Near(match.players[i].position):movement.TryGetSlot(i,out var other)&&Near(other)))
                            Offer("Revive "+movement.roster[i].characterId,MatchAction.Revive,i);
                }
            }
            if(match.altarActor==slot||me.reviveTarget>0||System.Array.IndexOf(match.leverActors,slot)>=0)prompt=null;
            var k=Keyboard.current;
            if(!Application.isFocused||k==null)return;
            if(!match.Running){previousUnlock=false;bannerUntil=0;}
            if(slot<=0||!match.Running)mapOpen=false;
            else if(k.mKey.wasPressedThisFrame)mapOpen=!mapOpen;
            if(mapOpen){if(k.escapeKey.wasPressedThisFrame)mapOpen=false;search=0;return;}
            if(stage.practice&&k.escapeKey.wasPressedThisFrame){stage.EndPractice();return;}
            if(slot>0&&k.hKey.wasPressedThisFrame)Send(MatchAction.Heal);
            if(settings.blackout)Search(slot,k);
            else if(slot>0&&k.gKey.wasPressedThisFrame)
                for(int j=0;j<3;j++)if((match.claimed&(1<<j))==0&&Near(stage.supplies[j])){Send(MatchAction.Kit,j);break;}
            if(k.eKey.wasPressedThisFrame&&prompt!=null)Send(actionHere,targetHere);
            if(k.qKey.wasPressedThisFrame)Send(MatchAction.Cancel);
            if(slot==0){
                if(stage.FirstPerson){
                    Vector3 forward=Camera.main.transform.forward;
                    aim=new Vector2(forward.x,forward.z).normalized;
                }else if(Mouse.current!=null){
                    Ray ray=Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
                    if(ray.direction.y>=-.01f)aim=new Vector2(ray.direction.x,ray.direction.z).normalized;
                    else if(new Plane(Vector3.up,p).Raycast(ray,out float dist)){
                        Vector3 d=ray.GetPoint(dist)-p;
                        aim=new Vector2(d.x,d.z).normalized;
                    }
                }
                if(Mouse.current!=null&&Mouse.current.rightButton.wasPressedThisFrame)Send(MatchAction.Punch);
                else if(Mouse.current!=null&&Mouse.current.leftButton.wasPressedThisFrame)Send(MatchAction.Fire);
                if(match.Running&&match.bullet!=BulletLocation.Loaded&&(k.rKey.wasPressedThisFrame||k.eKey.wasPressedThisFrame))Send(MatchAction.Recover);
            }else{
                if((!settings.blackout||me.armed)&&(k.fKey.wasPressedThisFrame||(Mouse.current!=null&&Mouse.current.leftButton.wasPressedThisFrame)))Send(MatchAction.Melee);
                if(!settings.blackout&&Near(settings.circuitPosition)){
                    if(k.digit1Key.wasPressedThisFrame)Send(MatchAction.Circuit,0);
                    if(k.digit2Key.wasPressedThisFrame)Send(MatchAction.Circuit,1);
                    if(k.digit3Key.wasPressedThisFrame)Send(MatchAction.Circuit,2);
                }
            }
        }
        void Tag(Vector3 p,string label)
        {
            if(Mathf.Abs(p.y-here.y)>2)return;
            var camera=Camera.main;
            var marker=p+Vector3.up*.85f;
            if((marker-camera.transform.position).sqrMagnitude>225||Physics.Linecast(camera.transform.position,marker,1,QueryTriggerInteraction.Ignore))return;
            var pt=camera.WorldToScreenPoint(marker);
            if(pt.z>0&&pt.x>0&&pt.x<Screen.width&&pt.y>60&&pt.y<Screen.height-76)GUI.Box(new Rect(pt.x-51,Screen.height-pt.y,102,24),label);
        }
        string Compass(Vector3 dest)
        {
            Vector3 delta=dest-here;
            int sector=Mathf.RoundToInt(Mathf.DeltaAngle(Camera.main.transform.eulerAngles.y,Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg)/45);
            string bearing=bearings[(sector+8)%8];
            string floor=delta.y>3?"  UPSTAIRS":delta.y< -3?"  DOWNSTAIRS":"";
            return bearing+"   "+Mathf.CeilToInt(new Vector2(delta.x,delta.z).magnitude)+" m"+floor;
        }
        static readonly string[] bearings={"AHEAD","AHEAD RIGHT","RIGHT","BACK RIGHT","BEHIND","BACK LEFT","LEFT","AHEAD LEFT"};
        Vector3 ClosestPart(){
            Vector3 dest=settings.generatorPosition;float best=float.MaxValue;
            for(int j=0;j<3;j++)if(match.partOwners[j]==-1){
                float d=(match.partPositions[j]-here).sqrMagnitude;
                if(d<best){best=d;dest=match.partPositions[j];}
            }
            return dest;
        }
        string RitualGuide(){
            if(match.players[localSlot].carriedPart>=0)return "PLACE AT ALTAR   "+Compass(settings.generatorPosition);
            return System.Array.IndexOf(match.partOwners,-1)<0?"ESCORT   "+Compass(settings.generatorPosition):"RELIC   "+Compass(ClosestPart());
        }
        string Guide()
        {
            if(match.players[localSlot].down){
                float bestDist=float.MaxValue;int ally=-1;
                for(int i=1;i<5;i++)if(match.Standing(i)){
                    float d=Vector3.Distance(here,match.players[i].position);
                    if(d<bestDist){bestDist=d;ally=i;}
                }
                return ally<0?"NO STANDING ALLY":movement.roster[ally].characterId.ToUpper()+"   "+Compass(match.players[ally].position);
            }
            if(localSlot==0){
                if(match.bullet!=BulletLocation.Loaded)return (match.Magnet?"E   MAGNET   ":"RECOVER   /   E   ")+Compass(match.bulletPosition);
                return "ONE SHOT   /   E TO RECOVER";
            }
            if(!settings.blackout&&match.EmergencyOpen && (here-settings.emergencyPosition).sqrMagnitude<(here-settings.exitPosition).sqrMagnitude)return "EMERGENCY   "+Compass(settings.emergencyPosition);
            if(match.phase==MatchPhase.Escape||match.gateOpening)return "EXIT   "+Compass(settings.exitPosition);
            if(match.cardInserted && System.Array.IndexOf(match.leverActors,localSlot)>=0)return "HOLD POSITION";
            if(match.cardInserted)return "E   HOLD BRAZIER   "+Compass(settings.leverPositions[match.leverActors[0]>=0?1:0]);
            if(settings.blackout&&match.circuitSolved)return RitualGuide();
            if(match.circuitSolved)return (match.cardHolder<0?"PASS   ":"SCANNER   ")+Compass(match.cardHolder<0?match.cardPosition:settings.cardPanelPosition);
            if(settings.blackout&&match.partOwners[0]>0)return (match.partOwners[0]==localSlot?"DELIVER   ":"ESCORT   ")+Compass(settings.generatorPosition);
            if(match.GeneratorReady)return "CIRCUIT   "+Compass(settings.circuitPosition);
            if(match.players[localSlot].carriedPart>=0)return "GENERATOR   "+Compass(settings.generatorPosition);
            string goal="GENERATOR";float best=float.MaxValue;Vector3 target=settings.generatorPosition;
            for(int i=0;i<3;i++)if(match.partOwners[i]==-1){
                float distance=Vector3.Distance(here,match.partPositions[i]);
                if(distance<best){goal=settings.blackout?"LANTERN":"PART "+(i+1);best=distance;target=match.partPositions[i];}
            }
            return goal+"   "+Compass(target);
        }
        // Only display authoritative progress. A waiting partner has no elapsed time.
        bool TaskProgress()
        {
            if(!match.Running||localSlot<=0)return false;
            var me=match.players[localSlot];
            if(me.escaped||me.eliminated)return false;
            string label=null, hint="Stay still    /    Q   Cancel";
            float elapsed=0,total=1;
            if(match.altarActor==localSlot){
                label=match.circuitSolved?"PLACING RELIC":"LIGHTING ALTAR";elapsed=match.altarProgress;total=MatchSimulation.AltarSeconds;
            }else if(me.reviveTarget>0){
                label="REVIVING "+movement.roster[me.reviveTarget].characterId.ToUpper();
                elapsed=me.reviveProgress;total=settings.reviveSeconds;
                hint="Hold position    /    Q   Cancel";
            }else if(me.down){
                for(int i=1;i<5;i++)if(match.players[i].reviveTarget==localSlot){
                    label="BEING REVIVED";elapsed=match.players[i].reviveProgress;total=settings.reviveSeconds;
                    hint="Stay close to "+movement.roster[i].characterId.ToUpper();break;
                }
            }else if(System.Array.IndexOf(match.leverActors,localSlot)>=0){
                bool alone=match.StandingSurvivors==1;
                bool waiting=!alone&&(match.leverActors[0]<0||match.leverActors[1]<0);
                label=waiting?"WAITING FOR PARTNER":settings.blackout?"LIGHTING BRAZIER":"HOLDING LEVER";
                elapsed=match.leverProgress;total=settings.leverSeconds*(alone?2:1);
            }
            if(label==null)return false;
            float fraction=Mathf.Clamp01(elapsed/Mathf.Max(total,.01f));
            ActionCard(me.down?"+":"Q",label+"   "+Mathf.FloorToInt(fraction*100)+"%",hint,fraction);
            return true;
        }
        void FactoryHUD()
        {
            if(match==null||(!stage.practice&&(network==null||!network.IsConnectedClient)))return;
            if(FactoryStage.Finished(match.phase)){Results();return;}
            if(match.phase==MatchPhase.Lobby){
                int joined=0;

                for(int i=0;i<5;i++)if(match.players[i].connected){
                    joined++;

                }
                string room=GetComponent<RelayBrowserSmoke>().RoomCode;
                string hint=joined<3?"WAITING FOR "+(3-joined)+" MORE":network.IsHost?"E   START   /   "+stage.minutes+" MIN":"WAITING FOR HOST";
                float w=Mathf.Min(620,Screen.width-20);
                var card=new Rect((Screen.width-w)/2,Screen.height*.5f-126,w,252);
                GUI.color=new Color(.006f,.012f,.022f,1);
                GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
                GUI.color=new Color(.015f,.024f,.04f,.96f);
                GUI.DrawTexture(card,Texture2D.whiteTexture);GUI.color=Color.white;
                void Line(float top,string value,int size,Color color){
                    var style=new GUIStyle(GUI.skin.label){fontSize=size,alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
                    style.normal.textColor=color;
                    GUI.Label(new Rect(card.x,card.y+top,w,44),value,style);
                }
                Line(10,"ROOM    "+room,32,new Color(1,.54f,.2f));
                Line(57,joined+" / 5 PLAYERS     •     MIN 3     •     "+(5-joined)+" BOT SLOTS",16,Color.white);
                Line(98,"RANDOM DRAW AT START    /    ONE HUMAN HUNTER",15,Color.white);
                Line(148,hint,21,new Color(.5f,1,.88f));
                Line(193,"ESC   LEAVE ROOM",14,Color.gray);
                return;
            }
            stage.ImpactFeedback(localSlot);
            if(mapOpen&&match.Running&&localSlot>0){DrawTeamMap();return;}
            void Shade(Rect r){
                GUI.color=new Color(.012f,.031f,.047f,.84f);GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=Color.white;
            }
            Shade(new Rect(9,7,Mathf.Min(430,Screen.width-120),match.Running?84:36));
            Shade(new Rect(Screen.width-496,Screen.height-52,486,44));
            if(match.phase==MatchPhase.Countdown){
                Shade(new Rect(Screen.width*.5f-196,Screen.height*.5f-50,392,100));
                GUI.Box(new Rect(Screen.width*.5f-182,Screen.height*.5f-45,364,90),
                    movement.roster[localSlot].characterId.ToUpper()+"   /   "+(localSlot==0?"HUNTER":"SURVIVOR")+"    /    "+Mathf.CeilToInt(match.clock)+"\n"+(localSlot==0?"Track the four survivors. Recover after each shot.":"One flame. One exit. Get 3 survivors out.")+"\n"+(localSlot==0?"LMB  Fire    RMB  Punch    E  Recover":"Lantern > Altar > 3 relics > Braziers > Exit"),
                    new GUIStyle(GUI.skin.box){alignment=TextAnchor.MiddleCenter,fontSize=14,fontStyle=FontStyle.Bold});
            }
            int count=0,installed=0;
            foreach(var player in match.players)if(player.connected)count++;
            foreach(int part in match.partOwners)if(part==-2)installed++;
            var me=match.players[localSlot];
            string task=match.phase==MatchPhase.Lobby?"WAITING    "+count+" / 5":!match.Running?match.phase.ToString():
                match.phase==MatchPhase.Escape?(match.EmergencyOpen?"ESCAPE   /   BOTH EXITS":"ESCAPE   /   EAST GATE"):match.gateOpening?"GATE    "+(int)match.gateProgress+" s":
                match.cardInserted?(match.StandingSurvivors==1?"HOLD ONE BRAZIER    ":"HOLD BOTH BRAZIERS    ")+Mathf.FloorToInt(100*match.leverProgress/(settings.leverSeconds*(match.StandingSurvivors==1?2:1)))+"%":match.circuitSolved?
                (match.cardHolder<0?"GET PASS   /   UPSTAIRS NW":"SCAN PASS   /   SE"):
                match.GeneratorReady?"CIRCUIT    1  0  1    /    press 1, 2, 3   ["+System.Convert.ToString(match.circuitMask,2).PadLeft(3,'0')+"]":
                me.carriedPart>=0?"DELIVER TO GENERATOR   /   NE":"E   TAKE PART  >  INSTALL AT GENERATOR     "+installed+" / 3";
            if(settings.blackout&&match.Running){
                if(match.phase==MatchPhase.Escape)task="05   /   E    ESCAPE AT THE NORTH GATE";
                else if(match.gateOpening)task="05   /   GATE OPENS IN "+Mathf.CeilToInt(settings.gateSeconds-match.gateProgress);
                else if(match.circuitSolved&&!match.cardInserted)task="03   /   "+(me.carriedPart>=0?"E   PLACE RELIC AT ALTAR":"FIND RELICS   /   RETURN TO ALTAR")+"   "+installed+" / 3";
                else if(!match.cardInserted)task=match.partOwners[0]<0?"01   /   E    COLLECT THE LANTERN":me.carriedPart==0?"02   /   E    LIGHT THE ALTAR":"02   /   ESCORT THE CARRIER TO THE ALTAR";
                else task="04   /   E    "+task;
            }
            if(me.down&&match.Running)task="DOWN   /   CRAWL TO A TEAMMATE FOR REVIVE";
            if(me.eliminated&&match.Running)task="ELIMINATED";
            if(me.escaped&&match.Running)task="ESCAPED";
            int t=Mathf.Max(0,Mathf.CeilToInt(match.clock));
            var title=new GUIStyle(GUI.skin.label){fontSize=14,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleLeft};
            void TextAt(Rect r,string value,Color ink){
                GUI.color=Color.black;GUI.Label(new Rect(r.x+1,r.y+2,r.width,r.height),value,title);
                GUI.color=ink;GUI.Label(r,value,title);GUI.color=Color.white;
            }
            TextAt(new Rect(18,10,Screen.width-175,26),localSlot==0&&match.Running?"HUNT   /   STOP THE ESCAPE":task,new Color(1,.84f,.57f));
            VitalHUD(t);
            TextAt(new Rect(18,Screen.height-34,245,28),movement.roster[localSlot].characterId.ToUpper()+"   /   "+(me.escaped?"SAFE":me.eliminated?"OUT":me.down?"DOWN "+(int)me.bleed:"HP "+(int)me.health)+(settings.blackout?"":"    "+(here.y>4?"F1":"F0")),Color.white);
            if(match.Running&&!me.escaped&&!me.eliminated){
                if(localSlot>0&&Vector3.Distance(here,match.players[0].position)<12)
                    TextAt(new Rect(18,63,365,26),"HUNTER   /   "+Compass(match.players[0].position),new Color(1,.32f,.22f));
                string guide=Guide();
                if(guide.Length>0){
                    TextAt(new Rect(18,36,320,26),guide,Color.white);
                }
                else if(localSlot>0)TextAt(new Rect(18,63,365,26),"LANTERN    >    ALTAR    >    BRAZIERS    >    EXIT",new Color(.45f,.89f,.87f));
                }
            if(match.Running&&localSlot>0&&!me.down&&!me.eliminated&&!me.escaped&&!me.armed){
                for(int j=0;j<stage.supplies.Length;j++)if((match.claimed&(1<<j))==0)Tag(stage.supplies[j],"G   SEARCH");
            }
            if(match.Running&&localSlot==0&&(stage.FirstPerson||Mouse.current!=null)){
                var mouse=stage.FirstPerson?new Vector2(Screen.width*.5f,Screen.height*.5f):Mouse.current.position.ReadValue();
                GUI.Label(new Rect(mouse.x-15,Screen.height-mouse.y-15,30,30),"+",new GUIStyle(GUI.skin.label){fontSize=21,alignment=TextAnchor.MiddleCenter,padding=new RectOffset()});
            }
            if(stage.practice)GUI.Box(new Rect(Screen.width-202,48,188,24),"TAB   Switch    ESC   Leave");
            else if(GUI.Button(new Rect(Screen.width-96,56,84,28),"Leave"))network.Shutdown();
            if(localSlot>0)for(int i=0;i<5;i++)if(i!=localSlot&&match.players[i].connected&&!match.players[i].eliminated&&!match.players[i].escaped){
                Vector3 at=match.players[i].position;
                if(stage.practice||movement.TryGetSlot(i,out at))Tag(at+Vector3.up*.6f,movement.roster[i].characterId.ToUpper());
            }
            if(me.down||me.eliminated||me.escaped){
                if(me.down)TaskProgress();
                if(me.down)GUI.Label(new Rect(Screen.width-260,Screen.height-38,252,28),"WASD    Crawl      Mouse    Look");
                return;
            }
            if(settings.blackout&&match.Running&&localSlot>0){
                if(match.gateOpening||match.phase==MatchPhase.Escape)Waypoint(settings.exitPosition,"NORTH GATE");
                else if(match.cardInserted){
                    for(int j=0;j<2;j++)if(match.leverActors[j]<0)Waypoint(settings.leverPositions[j],"LIGHT BRAZIER");
                }else if(me.carriedPart>=0||System.Array.IndexOf(match.partOwners,-1)<0)
                    Waypoint(settings.generatorPosition,me.carriedPart>=0?"E   PLACE HERE":"ESCORT TO ALTAR");
                else Waypoint(ClosestPart(),match.circuitSolved?"TAKE RELIC":"TAKE LANTERN");
            }
            for(int i=0;i<stage.lower.Length;i++){
                if(i==4&&here.y<4)continue;
                Tag(here.y>4?stage.upper[i]:stage.lower[i],i==3&&!match.circuitSolved?"LOCKED":here.y>4?"DOWN":"UP");
            }
            if(!settings.blackout){
                if(!match.GeneratorReady)Tag(settings.generatorPosition,"GENERATOR");
                else if(!match.circuitSolved)Tag(settings.circuitPosition,"CIRCUIT");
                if(match.circuitSolved&&match.cardHolder<0&&!match.cardInserted)Tag(match.cardPosition,"PASS");
                if(match.cardHolder>=0)Tag(settings.cardPanelPosition,"SCANNER");
            }
            if(!settings.blackout&&match.EmergencyOpen)Tag(settings.emergencyPosition,"EMERGENCY");
            if(localSlot==0&&match.bullet!=BulletLocation.Loaded&&match.bodySlot<0)Tag(match.bulletPosition,"BULLET");
            if(localSlot==0&&match.Running)RecoveryCard();
            else if(!TaskProgress()){
                if(prompt!=null)ActionCard("E",prompt,"Press once to interact");
                else if(localSlot>0&&match.Running&&searching>=0)
                    ActionCard("G","Search chest   /   "+ToolLabel(searching+1),"Hold G to collect the item and medkit",search/.85f);
                else if(localSlot>0&&match.Running&&me.kit&&me.health<movement.roster[localSlot].maxHealth)
                    ActionCard("H","Use medkit","Press H to recover up to 40 HP");
            }
            GUI.Label(new Rect(Screen.width-488,Screen.height-44,480,30),localSlot==0?"LMB  Fire     RMB  Left punch     E  Recover":settings.blackout?"M   Map     Space/J  Jump     E   Use     Q   Cancel":"WASD Move   RMB Look   E Use   Q Cancel   F Melee",new GUIStyle(GUI.skin.label){fontSize=17,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter});
        }
    }
}
