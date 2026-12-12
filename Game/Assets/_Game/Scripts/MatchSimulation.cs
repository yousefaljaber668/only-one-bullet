using System;
using UnityEngine;
namespace OneBullet
{
    public enum MatchPhase { Lobby, Countdown, Playing, Escape, SurvivorsWin, KillerWin, Draw, Aborted, Timeout }
    public enum BulletLocation { Loaded, Ground, Wall, Body, Recovering }
    public sealed partial class MatchSimulation
    {
        public sealed class Player
        {
            public int tool;
            public bool armed, kit, connected, down, eliminated, escaped;
            public float health, bleed, nextMelee;
            public Vector3 position;
            public int carriedPart=-1, reviveTarget=-1;
            public float reviveProgress;
            public Vector3 interactionOrigin;
        }
        public readonly Player[] players = new Player[5];
        public MatchSettings settings;
        public CharacterDefinition[] roster;
        public MatchPhase phase;
        public BulletLocation bullet=BulletLocation.Loaded, recoveryOrigin;
        public const float DeathPenalty=20f;
        public int roundSeconds=300;
        public static int Duration(int minutes)=>minutes==3||minutes==5||minutes==10||minutes==15?minutes*60:300;
        public int claimed;
        public bool Collect(int slot,int index,Vector3[] supplies){
            if(slot<1||slot>4||index<0||index>=(settings.blackout?4:3)||supplies==null||index>=supplies.Length||(claimed&(1<<index))!=0||!Active(slot)||(settings.blackout?players[slot].armed:players[slot].kit)||
               !Within(players[slot].position,supplies[index]))return false;
            claimed|=1<<index;players[slot].kit=true;
            if(settings.blackout){players[slot].armed=true;players[slot].tool=index+1;}
            return true;
        }
        public bool Heal(int slot){
            if(slot<1||slot>4||!Running)return false;
            var p=players[slot];
            if(!Standing(slot)||!p.kit||p.health>=roster[slot].maxHealth)return false;
            p.health=Mathf.Min(roster[slot].maxHealth,p.health+40*(1+roster[slot].healingBonusFraction));
            p.kit=false;return true;
        }
        public int downs;
        public bool Magnet => downs>=Mathf.Max(1,settings.round.downsToUnlockMagnet);
        public float RecoverySeconds {
            get {
                var r=settings.round;
                var origin=bullet==BulletLocation.Recovering?recoveryOrigin:bullet;
                Vector2 range=origin==BulletLocation.Body?(Magnet?r.bodyMagnetSeconds:r.bodyManualSeconds):
                    origin==BulletLocation.Wall?(Magnet?r.wallMagnetSeconds:r.wallManualSeconds):
                    (Magnet?r.groundMagnetSeconds:r.groundManualSeconds);
                return (range.x+range.y)*.5f;
            }
        }
        public Vector3 bulletPosition, recoveryStart;
        float dislodgeAt;
        public int bodySlot=-1, shots, acceptedHits;
        public float recoveryProgress, clock, elapsed, killerUnlockAt;
        public Func<Vector3,Vector3,bool> clearPath=(a,b)=>true;
        public Func<Vector3,Vector3,float,float> wallDistance=(p,d,max)=>max;
        public bool Running => phase==MatchPhase.Playing || phase==MatchPhase.Escape;
        public MatchSimulation(MatchSettings data, CharacterDefinition[] characters)
        { settings=data; roster=characters; for(int i=0;i<5;i++) players[i]=new Player(); ResetFactory(); }
        public bool Standing(int slot) => slot>=0 && slot<5 && players[slot].connected && !players[slot].down && !players[slot].eliminated && !players[slot].escaped;
        public bool Active(int slot) => Running && Standing(slot) && (slot!=0 || elapsed>=killerUnlockAt);
        public bool Start(int minutes=5)
        {
            if(phase!=MatchPhase.Lobby) return false;
            for(int i=0;i<5;i++) if(!players[i].connected) return false;
            for(int i=0;i<5;i++) { var p=players[i]; p.tool=0;p.armed=false;p.nextMelee=0;p.kit=i>0&&roster[i].startingMedkits>0;p.health=roster[i].maxHealth; p.down=p.eliminated=p.escaped=false; p.bleed=0; p.reviveTarget=-1; p.carriedPart=-1; }
            roundSeconds=Duration(minutes);claimed=0;phase=MatchPhase.Countdown; clock=settings.countdownSeconds; bullet=BulletLocation.Loaded; bodySlot=-1; downs=shots=acceptedHits=0; elapsed=0;
            ResetFactory();
            return true;
        }
        public float MovementFactor(int slot)
        {
            if(!Running || !players[slot].connected || players[slot].eliminated || players[slot].escaped || (slot==0 && elapsed<killerUnlockAt)) return 0;
            if(players[slot].reviveTarget>=0 || (slot==0 && bullet==BulletLocation.Recovering)) return 0;
            if(players[slot].down) return 1/roster[slot].moveSpeed;
            return players[slot].carriedPart>=0 ? .85f : 1;
        }
        public const float PunchDelay=1.2f;
        public float PunchMotion=>Mathf.Clamp01((players[0].nextMelee-elapsed-(PunchDelay-.5f))/.5f);
        void DamageSurvivor(int slot,float damage)
        {
            var p=players[slot];
            if(p.down)return;
            p.health=Mathf.Max(0,p.health-damage);
            CancelRevive(slot);CancelFactory(slot);
            if(p.health>0)return;
            downs++;p.down=true;p.bleed=settings.bleedSeconds;DropCargo(slot);
            ResolveWipe();
        }
        // A downed survivor cannot revive another. Preserve scoring for prior escapes.
        bool ResolveWipe()
        {
            if(!settings.blackout||!Running||StandingSurvivors!=0)return false;
            FinishEscapes();
            return true;
        }
        public bool Punch(Vector2 aim)
        {
            if(!settings.blackout||!Active(0)||bullet==BulletLocation.Recovering||elapsed<players[0].nextMelee)return false;
            aim=MovementSimulation.Sanitize(aim);
            if(aim.sqrMagnitude<.1f)return false;
            players[0].nextMelee=elapsed+PunchDelay;
            var forward=new Vector3(aim.x,0,aim.y).normalized;
            var origin=players[0].position;
            int victim=-1;float best=2.05f;
            for(int i=1;i<5;i++){
                if(!Standing(i))continue;
                var d=players[i].position-origin;
                if(d.magnitude>best||Vector3.Dot(forward,d.normalized)<.5f||!clearPath(origin,players[i].position))continue;
                best=d.magnitude;victim=i;
            }
            if(victim>0)DamageSurvivor(victim,25);
            return true;
        }
        public bool Fire(Vector2 aim)
        {
            if(!Active(0) || bullet!=BulletLocation.Loaded) return false;
            aim=MovementSimulation.Sanitize(aim); if(aim.sqrMagnitude<.1f) return false;
            Vector3 direction=new Vector3(aim.x,0,aim.y).normalized, origin=players[0].position;
            float distance=Mathf.Clamp(wallDistance(origin,direction,settings.bulletRange),0,settings.bulletRange);
            int hit=-1; float closest=distance;
            for(int i=1;i<5;i++)
            {
                var p=players[i]; if(!p.connected || p.eliminated || p.escaped) continue;
                var offset=p.position-origin; float along=Vector3.Dot(offset,direction);
                if(along<0 || along>closest || (offset-direction*along).sqrMagnitude>settings.hitRadius*settings.hitRadius) continue;
                closest=along; hit=i;
            }
            shots++; bodySlot=-1; recoveryProgress=0;
            bulletPosition=origin+direction*closest;
            if(hit>=0)
            {
                var p=players[hit];
                if(!p.down){acceptedHits++;DamageSurvivor(hit,settings.bulletDamage);}
                bulletPosition=p.position;
                bullet=p.down||settings.blackout ? BulletLocation.Body : BulletLocation.Ground;
                if(bullet==BulletLocation.Body){bodySlot=hit;dislodgeAt=elapsed+8f;}
            }
            else bullet=distance<settings.bulletRange-.01f ? BulletLocation.Wall : BulletLocation.Ground;
            return true;
        }
        public bool BeginRecovery()
        {
            if(!Active(0) || bullet==BulletLocation.Loaded || bullet==BulletLocation.Recovering || (!Magnet&&!Within(players[0].position,bulletPosition))) return false;
            recoveryOrigin=bullet; bullet=BulletLocation.Recovering; recoveryStart=players[0].position; return true;
        }
        public void CancelRecovery(bool reset=true)
        { if(bullet==BulletLocation.Recovering) bullet=recoveryOrigin; if(reset) recoveryProgress=0; }
        public float ToolDamage(int id)=>!settings.blackout?settings.meleeDamage:id switch{1=>28,2=>32,3=>16,4=>24,_=>settings.meleeDamage};
        public float ToolDelay(int id)=>!settings.blackout?settings.meleeCooldown:id switch{1=>1.25f,2=>1.45f,3=>.68f,4=>1f,_=>settings.meleeCooldown};
        public bool Melee(int slot)
        {
            if(slot<=0||!Active(slot)||!Standing(0))return false;
            var attacker=players[slot];
            var hunter=players[0];
            if((settings.blackout&&!attacker.armed)||elapsed<attacker.nextMelee||attacker.reviveTarget>=0)return false;
            // The distance is measured between roots. Include the hunter's body radius.
            float reach=settings.meleeRange+(settings.blackout?.36f:0f);
            if((attacker.position-hunter.position).sqrMagnitude>reach*reach||
                !clearPath(attacker.position,hunter.position))return false;
            // Only confirmed hits consume cooldown and trigger the replicated swing.
            attacker.nextMelee=elapsed+ToolDelay(attacker.tool);
            hunter.health=Mathf.Max(0,hunter.health-ToolDamage(attacker.tool));
            CancelRecovery(false);
            if(hunter.health<=0){hunter.eliminated=true;phase=MatchPhase.SurvivorsWin;}
            return true;
        }
        public bool BeginRevive(int actor,int target)
        {
            if(actor==0 || actor==altarActor || actor==leverActors[0] || actor==leverActors[1] || target<=0 || target>=5 || actor==target || !Active(actor) || players[actor].reviveTarget>=0 || !players[target].connected || !players[target].down || players[target].eliminated || !Within(players[actor].position,players[target].position)) return false;
            for(int i=1;i<5;i++) if(players[i].reviveTarget==target) return false;
            players[actor].reviveTarget=target; players[actor].reviveProgress=0; players[actor].interactionOrigin=players[actor].position; return true;
        }
        public void CancelRevive(int actor) {players[actor].reviveTarget=-1;players[actor].reviveProgress=0;}
        public bool Within(Vector3 a,Vector3 b) => Vector3.Distance(a,b)<=settings.interactionRange && clearPath(a,b);
        public void Disconnect(int slot)
        {
            players[slot].connected=false; CancelRevive(slot);
            CancelFactory(slot); DropCargo(slot);
            if(bodySlot==slot) DropBodyBullet();
            if(phase==MatchPhase.Countdown) phase=MatchPhase.Aborted;
            if(Running && slot==0) phase=MatchPhase.Aborted;
            else if(Running){players[slot].eliminated=true;ResolveWipe();}
        }
        void DropBodyBullet()
        { if(bodySlot>=0) bulletPosition=players[bodySlot].position; bodySlot=-1; bullet=BulletLocation.Ground; recoveryProgress=0; }
        public void Tick(float dt)
        {
            if(!MovementSimulation.IsFinite(dt) || dt<0) return;
            elapsed+=dt;
            if(phase==MatchPhase.Countdown) {clock-=dt;if(clock<=0){phase=MatchPhase.Playing;clock=settings.blackout?roundSeconds:settings.missionSeconds;killerUnlockAt=elapsed+settings.killerDelaySeconds;} return;}
            if(!Running||ResolveWipe()) return;
            if(bodySlot>=0){
                var carrier=players[bodySlot];
                bulletPosition=carrier.position;
                if(carrier.escaped||carrier.eliminated||(!carrier.down&&elapsed>=dislodgeAt&&bullet!=BulletLocation.Recovering))DropBodyBullet();
            }
            for(int i=1;i<5;i++)
            {
                var p=players[i]; if(p.reviveTarget<0) continue;
                var target=players[p.reviveTarget];
                if(!Standing(i) || !target.connected || !target.down || target.eliminated || !Within(p.position,target.position) || Vector3.Distance(p.position,p.interactionOrigin)>.1f) {CancelRevive(i);continue;}
                p.reviveProgress+=dt*(1+roster[i].rescueRateBonusFraction);
                if(p.reviveProgress>=settings.reviveSeconds) { target.down=false;target.bleed=0;target.health=settings.reviveHealth;if(bodySlot==p.reviveTarget) DropBodyBullet();CancelRevive(i); }
            }
            for(int i=1;i<5;i++) if(players[i].down && !players[i].eliminated)
            {players[i].bleed-=dt;if(players[i].bleed<=0){players[i].eliminated=true;players[i].down=false;
                if(settings.blackout)clock-=DeathPenalty;
                if(bodySlot==i)DropBodyBullet();}}
            if(bullet==BulletLocation.Recovering)
            {
                if(!Active(0) || (!Magnet&&!Within(players[0].position,bulletPosition)) || Vector3.Distance(players[0].position,recoveryStart)>.1f) CancelRecovery();
                else
                {
                    recoveryProgress+=dt;
                    if(recoveryProgress>=RecoverySeconds){bullet=BulletLocation.Loaded;bodySlot=-1;recoveryProgress=0;}
                }
            }
            bool opened=TickFactory(dt);
            if(!opened||settings.blackout)clock-=dt;
            if(settings.blackout&&clock<=0){clock=0;phase=MatchPhase.Timeout;return;}
            if(clock<=0) { if(phase==MatchPhase.Escape) FinishEscapes(); else phase=MatchPhase.KillerWin; }
            bool any=false; for(int i=1;i<5;i++) if(players[i].connected&&!players[i].eliminated&&!players[i].escaped) any=true;
            if(!any && Running) FinishEscapes();
        }
        public void FinishEscapes()
        { int count=0; for(int i=1;i<5;i++) {if(players[i].escaped) count++;else players[i].eliminated=true;} phase=count>=3?MatchPhase.SurvivorsWin:count==2?MatchPhase.Draw:MatchPhase.KillerWin; }
    }
}
