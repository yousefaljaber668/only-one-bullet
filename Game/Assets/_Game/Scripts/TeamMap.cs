using UnityEngine;
namespace OneBullet
{
    public sealed partial class OnlineCombatController
    {
        bool mapOpen;
        BoxCollider[] mapWalls;
        void DrawTeamMap()
        {
            if(localSlot<=0||!match.Running)return;
            if(mapWalls==null)mapWalls=FindObjectsByType<BoxCollider>(FindObjectsInactive.Include);
            var old=GUI.matrix;
            float scale=Mathf.Min(Screen.width/1080f,Screen.height/630f);
            GUI.color=new Color(.006f,.018f,.027f,.87f);
            GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
            GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1080*scale)/2,(Screen.height-630*scale)/2,0),Quaternion.identity,Vector3.one*scale);
            Color paper=new Color(.92f,.96f,.94f),gold=new Color(1,.74f,.29f),mint=new Color(.30f,.97f,.79f),blue=new Color(.45f,.76f,1),dark=new Color(.035f,.072f,.10f),gray=new Color(.57f,.69f,.72f),red=new Color(1,.37f,.25f);
            var style=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,padding=new RectOffset()};
            void Fill(float x,float y,float w,float h,Color c){
                GUI.color=c;GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);GUI.color=Color.white;
            }
            void Text(float x,float y,float w,string value,int size,Color color,bool centered=false){
                style.fontSize=size;style.normal.textColor=color;style.alignment=centered?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
                GUI.Label(new Rect(x,y,w,28),value,style);
            }
            Vector2 XY(Vector3 v)=>new Vector2(37+v.x*14,45-v.z*14);
            Fill(24,12,640,602,dark);Fill(668,12,388,602,dark);
            Text(48,26,380,"ONLY ONE BULLET    /    TEAM MAP",18,paper);
            Text(520,26,150,"NORTH  ^",13,gray);
            Fill(65,73,560,476,new Color(.09f,.18f,.205f));
            for(int j=1;j<10;j++)Fill(65+j*56,73,1,476,new Color(.14f,.23f,.255f));
            for(int j=1;j<9;j++)Fill(65,73+j*56,560,1,new Color(.14f,.23f,.255f));
            foreach(var c in mapWalls){
                if(!c||!c.enabled||!c.gameObject.activeInHierarchy||c.isTrigger||c.gameObject.layer!=0)continue;
                var b=c.bounds;var pt=XY(b.center);
                if(pt.x<60||pt.x>630||pt.y<68||pt.y>552||b.size.x>41||b.size.z>35||b.min.y>2)continue;
                float w=Mathf.Max(4,b.size.x*14),h=Mathf.Max(4,b.size.z*14);
                Fill(pt.x-w/2,pt.y-h/2,w,h,new Color(.32f,.44f,.46f));
            }
            var labels=new Rect[24];int used=0;
            var allies=new Vector3[5];
            for(int i=1;i<=4;i++){
                var member=match.players[i];
                if(!member.connected||member.escaped||member.eliminated)continue;
                allies[i]=member.position;
                if(!stage.practice)movement.TryGetSlot(i,out allies[i]);
                var q=XY(allies[i]);
                labels[used++]=new Rect(q.x-13,q.y-13,26,26);
            }
            void Mark(Vector3 pos,string name,Color color,float width){
                var q=XY(pos);float x=Mathf.Clamp(q.x-width/2,32,651-width),y=q.y;
                if(width>24){
                    for(int k=0;k<=16;k++){
                        float candidate=q.y+((k+1)/2)*28*(k%2==0?1:-1);
                        if(candidate<68||candidate>546)continue;
                        var r=new Rect(x-3,candidate-14,width+6,28);
                        bool occupied=false;
                        for(int j=0;j<used;j++)if(r.Overlaps(labels[j])){occupied=true;break;}
                        if(occupied)continue;
                        labels[used++]=r;y=candidate;break;
                    }
                    if(y!=q.y){
                        Fill(q.x-1,Mathf.Min(q.y,y),2,Mathf.Abs(q.y-y),color);
                        Fill(q.x-4,q.y-4,8,8,color);
                    }
                }
                Fill(x-2,y-13,width+4,26,dark);Fill(x,y-11,width,22,color);
                Text(x,y-14,width,name,12,dark,true);
            }
            for(int i=0;i<stage.supplies.Length;i++)if((match.claimed&(1<<i))==0)Mark(stage.supplies[i],ToolLabel(i+1),blue,70);
            int phase=match.gateOpening||match.phase==MatchPhase.Escape?4:match.cardInserted?3:match.circuitSolved?2:match.partOwners[0]>0?1:0;
            if(phase<=2){
                for(int i=0;i<3;i++)if(match.partOwners[i]==-1)Mark(match.partPositions[i],phase==2?"RELIC "+(i+1):"LANTERN",gold,76);
                Mark(settings.generatorPosition,"ALTAR",phase==0?gray:gold,64);
            }
            if(phase==3)for(int i=0;i<2;i++)Mark(settings.leverPositions[i],"BRAZIER "+(i+1),match.leverActors[i]<0?gold:mint,86);
            Mark(settings.exitPosition,phase==4?"EXIT":"GATE",phase==4?gold:gray,64);
            int t=Mathf.CeilToInt(match.clock);
            Text(692,25,216,"ESCAPE PLAN",21,paper);
            Text(950,25,90,(t/60).ToString("00")+":"+(t%60).ToString("00"),21,gold);
            string[] tasks={"Find the lantern","Light the altar","Return three relics","Light both braziers","Escape north"};
            string[] hints={"E  Pick it up at the gold marker.","E  Place it. Stand still for 5 seconds.","E  Take one, then E at the altar.","E  One teammate at each fire.","E  Leave when the gate opens."};
            if(match.StandingSurvivors==1)hints[3]="E  Stay at either fire until it lights.";
            if(phase==2){int done=0;foreach(int i in match.partOwners)if(i==-2)done++;tasks[2]+="    "+done+"/3";}
            for(int i=0;i<5;i++){
                float y=74+60*i;
                if(i==phase){Fill(684,y-3,356,56,new Color(.17f,.16f,.13f));Fill(684,y-3,4,56,gold);}
                Text(697,y,330,(i<phase?"OK":"0"+(i+1))+"    "+tasks[i],16,i<phase?mint:i==phase?gold:gray);
                Text(737,y+22,294,hints[i],13,i==phase?paper:gray);
            }
            Text(694,382,320,"YOUR TEAM",14,gray);
            for(int i=1;i<=4;i++){
                var p=match.players[i];if(!p.connected)continue;
                bool me=i==localSlot;
                var c=p.down?red:me?mint:paper;
                Vector3 at=allies[i];
                if(!p.escaped&&!p.eliminated)Mark(at,i.ToString(),c,22);
                string role=p.down?"DOWN":p.escaped?"SAFE":p.eliminated?"OUT":p.carriedPart>=0?(match.circuitSolved?"RELIC":"LANTERN"):Mathf.CeilToInt(p.health)+" HP";
                Text(695,380+i*34,242,i+"   "+movement.roster[i].characterId.ToUpper()+(me?"   (YOU)":""),15,c);
                Text(938,380+i*34,102,role,14,c);
            }
            Text(50,566,200,"GOLD   /   OBJECTIVE",13,gold);
            Text(260,566,180,"BLUE   /   CHEST",13,blue);
            Text(458,566,195,"RED   /   REVIVE",13,red);
            Text(692,566,350,"M   CLOSE      /      ROUND CONTINUES",14,paper);
            GUI.matrix=old;GUI.color=Color.white;
        }
    }
}