using UnityEngine;
namespace OneBullet
{
    // Solo or server-controlled empty seats. Decisions use the same actions and collision sweeps as a player.
    public sealed class FactoryBots
    {
        readonly FactoryStage stage;
        readonly MatchSimulation m;
        readonly MatchSettings cfg;
        readonly float[] rethink=new float[5], fleeUntil=new float[5];
        readonly Vector3[] way=new Vector3[5];
        readonly Vector3[] goals=new Vector3[5];
        readonly int[] assignments=new int[5];
        float grace, aimTime, nextShot, nextSwitch;
        int victim=-1;
        bool powered;

        public FactoryBots(FactoryStage owner)
        {
            stage=owner;
            m=owner.state;
            cfg=m.settings;
            Physics.SyncTransforms();
            var near=new Vector3(8,1,-31.2f);
            if(!cfg.blackout&&!Physics.CheckSphere(near,.35f,1)&&m.clearPath(near,m.players[1].position))
                m.players[0].position=near;
            for(int i=0;i<5;i++)assignments[i]=-1;
        }

        public void Tick(int actor,float dt,int humans=0)
        {
            if(!m.Running)return;
            human=actor;grace+=dt;
            humanMask=humans==0?1<<actor:humans;
            if(!powered&&m.circuitSolved){
                powered=true;
                // Re-evaluate closed edges after the stage deactivates its power doors.
                System.Array.Clear(edges,0,edges.Length);
            }
            if(Bot(0)&&m.Active(0))Hunt(dt);
            // Stagger chase jumps, never interrupt an interaction.
            if(cfg.blackout&&m.Active(0)){
                for(int i=1;i<5;i++){
                    if(!m.Active(i)||(m.players[i].position-m.players[0].position).sqrMagnitude>18)continue;
                    if(Bot(i)&&(grace+i*1.7f)%8<dt)stage.TryJump(i);
                    if(Bot(0)&&grace%10<dt)stage.TryJump(0);
                }
            }
            for(int i=1;i<5;i++)
                if(Bot(i)&&m.Active(i))Survive(i,dt);
        }

        void Hunt(float dt)
        {
            if(grace<9f||m.bullet==BulletLocation.Recovering)return;
            if(m.bullet!=BulletLocation.Loaded){
                if(!m.BeginRecovery())Go(0,m.bulletPosition,dt);
                return;
            }
            var pos=m.players[0].position;
            int target=-1;
            float best=float.MaxValue;
            for(int i=1;i<5;i++){
                if(!m.Standing(i))continue;
                var p=m.players[i].position;
                float cost=Vector3.Distance(p,pos)+(p.y!=pos.y?24:m.clearPath(pos,p)?0:9);
                if(i==victim)cost-=3;
                if(i==human&&grace<13&&p.y==pos.y&&m.clearPath(pos,p))cost-=18;
                if(cost<best){best=cost;target=i;}
            }
            if(target<0)return;
            if(target!=victim){victim=target;aimTime=0;}
            var goal=m.players[target].position;
            var delta=goal-pos;
            if(delta.y==0&&delta.magnitude<13&&m.clearPath(pos,goal)&&grace>9&&grace>=nextShot){
                aimTime+=dt;
                if(aimTime>1.2f&&m.Fire(new Vector2(delta.x,delta.z).normalized)){
                    aimTime=0;nextShot=grace+4;
                    return;
                }
            }else aimTime=0;
            if(delta.magnitude>2.4f||!m.clearPath(pos,goal))Go(0,goal,dt);
        }

        void Survive(int i,float dt)
        {
            var self=m.players[i];
            if(self.reviveTarget>=0||m.altarActor==i)return;
            var pos=self.position;
            // Loot only while passing a chest. Keep one for the human survivor.
            if(cfg.blackout&&!self.armed&&stage.supplies!=null&&
               (human==0||m.players[human].armed||m.claimed==0||(m.claimed&(m.claimed-1))==0)){
                for(int chest=0;chest<3;chest++)
                    if(m.Collect(i,chest,stage.supplies))break;
            }
            if(cfg.blackout&&self.kit&&self.health<=m.roster[i].maxHealth-30)m.Heal(i);
            var away=pos-m.players[0].position;
            if(m.Active(0)&&away.y==0&&away.magnitude<7&&m.clearPath(pos,m.players[0].position)){
                if((!cfg.blackout||self.armed)&&away.magnitude<=cfg.meleeRange)m.Melee(i);
                // Brief staggered dodges leave time to push past a camping hunter.
                if(grace>=fleeUntil[i]+4 || fleeUntil[i]==0)fleeUntil[i]=grace+.75f+i*.23f;
                if(grace<fleeUntil[i]&&m.bullet==BulletLocation.Loaded&&!m.gateOpening&&m.phase!=MatchPhase.Escape){
                    // Choose a clear escape lane rather than running straight into a wall.
                    var dir=away.sqrMagnitude>.01f?away.normalized:Vector3.forward;
                    float best=0;
                    Vector3 escape=pos;
                    for(int n=-3;n<=3;n++){
                        var d=Quaternion.Euler(0,n*38,0)*dir;
                        float len=Physics.SphereCast(pos,.34f,d,out var hit,6,1)?hit.distance:6;
                        float score=len*(1-.18f*Mathf.Abs(n));
                        if(score>best){best=score;escape=pos+d*len;}
                    }
                    if(best>.4f){Go(i,escape,dt);return;}
                }
            }
            if(m.phase==MatchPhase.Escape){
                bool alt=m.EmergencyOpen&&(pos-cfg.emergencyPosition).sqrMagnitude<(pos-cfg.exitPosition).sqrMagnitude;
                if(!m.Exit(i,alt?1:0))Go(i,alt?cfg.emergencyPosition:cfg.exitPosition,dt);
                return;
            }
            if(m.leverActors[0]==i||m.leverActors[1]==i)return;
            for(int j=1;j<5;j++){
                var other=m.players[j];
                if(!other.down||other.eliminated||!other.connected)continue;
                int helper=-1;
                float best=float.MaxValue;
                for(int k=1;k<5;k++){
                    if(m.players[k].reviveTarget==j){helper=k;break;}
                    if(!m.Active(k)||!Bot(k)||m.altarActor==k||m.players[k].reviveTarget>=0)continue;
                    float cost=(m.players[k].position-other.position).sqrMagnitude;
                    if(cost<best){helper=k;best=cost;}
                }
                if(helper==i){if(!m.BeginRevive(i,j))Go(i,other.position,dt);return;}
            }
            if(self.carriedPart>=0){
                if(m.altarActor>0&&m.altarActor!=i&&m.Within(pos,cfg.generatorPosition))return;
                if(!m.InstallPart(i))Go(i,cfg.generatorPosition,dt);
            }else if(!m.GeneratorReady){
                int part=assignments[i];
                if(part<0||m.partOwners[part]!=-1){
                    part=-1;
                    for(int j=0;j<3;j++){
                        int candidate=(i-1+j)%3;
                        if(m.partOwners[candidate]!=-1)continue;
                        bool taken=false;
                        for(int k=1;k<5;k++)
                            if(k!=i&&Bot(k)&&m.Active(k)&&assignments[k]==candidate&&m.players[k].carriedPart<0)taken=true;
                        if(!taken){part=candidate;break;}
                    }
                    assignments[i]=part;
                }
                if(part>=0){
                    if(cfg.blackout&&human>0&&m.Active(human)&&grace<12){
                        Go(i,m.partPositions[part]+Vector3.right*2.8f,dt);
                        return;
                    }
                    if(!m.TakePart(i,part))Go(i,m.partPositions[part],dt);
                }else if(cfg.blackout){
                    // Keep the altar approaches free for carriers.
                    Vector3 wait=cfg.leverPositions[i%2]+new Vector3(i<=2?-2.5f:2.5f,0,-1.6f);
                    if((pos-wait).sqrMagnitude>2.25f)Go(i,wait,dt);
                }else Go(i,cfg.circuitPosition,dt);
            }else if(!m.circuitSolved){
                if(!m.Within(pos,cfg.circuitPosition))Go(i,cfg.circuitPosition,dt);
                else if(grace>=nextSwitch){
                    for(int bit=0;bit<3;bit++)
                        if(((m.circuitMask^cfg.circuitTargetMask)&(1<<bit))!=0){
                            m.SwitchCircuit(i,bit);nextSwitch=grace+.85f;break;
                        }
                }
            }else if(!m.cardInserted){
                if(m.cardHolder==i){if(!m.InsertCard(i))Go(i,cfg.cardPanelPosition,dt);}
                else if(m.cardHolder<0){if(!m.TakeCard(i))Go(i,m.cardPosition,dt);}
                else Go(i,cfg.leverPositions[i%2],dt);
            }else if(!m.gateOpening){
                int lever=m.leverActors[0]>=0?1:m.leverActors[1]>=0?0:i%2;
                if(cfg.blackout&&human>0&&m.Active(human)&&grace<35&&m.leverActors[0]+m.leverActors[1]>=0&&
                   m.leverActors[0]!=human&&m.leverActors[1]!=human)return;
                if(m.leverActors[lever]<0&&!m.BeginLever(i,lever))Go(i,cfg.leverPositions[lever],dt);
            }else Go(i,cfg.exitPosition,dt);
        }

        int human,humanMask;
        bool Bot(int i)=>(humanMask&(1<<i))==0;
        void Go(int i,Vector3 goal,float dt)
        {
            var player=m.players[i];
            var pos=player.position;
            if((pos-goal).sqrMagnitude<.09f)return;
            if(Clear(pos,goal)){way[i]=goal;rethink[i]=0;}
            else if(grace>=rethink[i]||(way[i]-pos).sqrMagnitude<.12f||(goals[i]-goal).sqrMagnitude>4){
                way[i]=Route(pos,goal);
                goals[i]=goal;
                rethink[i]=grace+.42f;
            }
            if(way[i].y!=pos.y){
                stage.Traverse(i,ref player.position);
                rethink[i]=0;
                return;
            }
            var d=way[i]-pos;
            float speed=m.roster[i].moveSpeed*m.MovementFactor(i)*(i==0?.86f:.90f);
            player.position=stage.JumpStep(i,pos,new Vector2(d.x,d.z).normalized,speed,Mathf.Min(dt,d.magnitude/Mathf.Max(.01f,speed)));
        }

        // One-metre cell centres, two floors. Cache walkable cardinal edges and
        // use the actual level's traversal links, including the one-way drop.
        const int W=66, Floor=W*46, Count=Floor*2;
        readonly byte[] edges=new byte[Count];
        readonly int[] queue=new int[Count], parent=new int[Count];
        static readonly int[] offsets={1,-1,W,-W};
        static int Cell(Vector3 p)=>Mathf.Clamp(Mathf.FloorToInt(p.x),0,W-1)+W*Mathf.Clamp(Mathf.FloorToInt(-p.z),0,45)+(p.y>4?Floor:0);
        static Vector3 Point(int n)=>new Vector3(n%W+.5f,n>=Floor?6:1,-(n%Floor/W)-.5f);
        static bool Clear(Vector3 a,Vector3 b)=>FactoryCollision.Clear(a,b);
        Vector3 Route(Vector3 pos,Vector3 goal)
        {
            System.Array.Clear(parent,0,Count);
            int start=Cell(pos), tail=0, best=start;
            float distance=float.MaxValue;
            if(!Clear(pos,Point(start))){
                float nearest=9;
                for(int i=-2;i<=2;i++)for(int j=-2;j<=2;j++){
                    int check=start+i+j*W;
                    if(check<0||check>=Count)continue;
                    float d=(Point(check)-pos).sqrMagnitude;
                    if(d<nearest&&Clear(pos,Point(check))){nearest=d;best=check;}
                }
                start=best;
            }
            queue[tail++]=start;parent[start]=-1;
            for(int head=0;head<tail;head++){
                int id=queue[head];
                var p=Point(id);
                float score=(p-goal).sqrMagnitude;
                if(score<distance){distance=score;best=id;}
                if(score<cfg.interactionRange*cfg.interactionRange*.85f&&m.clearPath(p,goal)){best=id;break;}
                if(edges[id]==0){
                    byte mask=16;
                    for(int k=0;k<4;k++){
                        int next=id+offsets[k];
                        if(next>=0&&next<Count&&(Point(next)-p).sqrMagnitude<2&&Clear(p,Point(next)))mask|=(byte)(1<<k);
                    }
                    edges[id]=mask;
                }
                for(int k=0;k<4;k++)if((edges[id]&(1<<k))!=0){
                    int next=id+offsets[k];
                    if(parent[next]==0){parent[next]=id+1;queue[tail++]=next;}
                }
                int link=stage.Link(p);
                if(link<0||(link==3&&!m.circuitSolved)||(link==4&&p.y<4))continue;
                int dest=Cell(p.y>4?stage.lower[link]:stage.upper[link]);
                if(parent[dest]==0){parent[dest]=id+1;queue[tail++]=dest;}
            }
            while(best!=start){
                int prev=parent[best]-1;
                if(Clear(pos,Point(best)))break;
                if(prev==start){if(Point(best).y==pos.y||(pos-Point(start)).sqrMagnitude>.12f)best=start;break;}
                best=prev;
            }
            return Point(best);
        }
    }
}
