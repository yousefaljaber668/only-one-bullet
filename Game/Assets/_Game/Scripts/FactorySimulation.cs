using UnityEngine;
namespace OneBullet
{
    public sealed partial class MatchSimulation
    {
        // -1 = in world; -2 = installed; 1..4 = survivor carrying this unique item.
        public readonly int[] partOwners=new int[3];
        public readonly Vector3[] partPositions=new Vector3[3];
        public int circuitMask, cardHolder=-1;
        public bool circuitSolved, cardInserted, gateOpening;
        public Vector3 cardPosition;
        public readonly int[] leverActors={-1,-1};
        readonly Vector3[] leverOrigins=new Vector3[2];
        public float leverProgress, gateProgress, escapeElapsed;
        public static readonly Vector3[] RelicPositions={
            new Vector3(14,1,-25),new Vector3(32,1,-18),new Vector3(7,1,-10)
        };
        public const float AltarSeconds=5f;
        public int altarActor=-1;
        public float altarProgress;
        Vector3 altarOrigin;
        int previousStanding=-1;
        public bool GeneratorReady => partOwners[0]==-2&&partOwners[1]==-2&&partOwners[2]==-2;
        public int StandingSurvivors {get{int count=0;for(int i=1;i<5;i++)if(Standing(i))count++;return count;}}
        public bool EmergencyOpen => phase==MatchPhase.Escape && (escapeElapsed>=settings.emergencyDelaySeconds||StandingSurvivors==1);
        void ResetFactory()
        {
            for(int i=0;i<3;i++){partOwners[i]=-1;partPositions[i]=settings.partPositions[i];}
            if(settings.blackout){partOwners[1]=partOwners[2]=-2;}
            circuitMask=0;circuitSolved=false;cardHolder=-1;cardInserted=false;cardPosition=settings.blackout?settings.generatorPosition:settings.cardPosition;
            altarActor=-1;altarProgress=0;
            gateOpening=false;leverActors[0]=leverActors[1]=-1;leverProgress=gateProgress=escapeElapsed=0;previousStanding=-1;
        }
        bool CanWork(int slot) => slot>0&&slot<5&&Active(slot)&&players[slot].reviveTarget<0;
        public bool TakePart(int slot,int part)
        {
            if(!CanWork(slot)||phase!=MatchPhase.Playing||part<0||part>=3||partOwners[part]!=-1||players[slot].carriedPart>=0||!Within(players[slot].position,partPositions[part]))return false;
            partOwners[part]=slot;players[slot].carriedPart=part;return true;
        }
        public bool InstallPart(int slot)
        {
            if(!CanWork(slot)||phase!=MatchPhase.Playing||players[slot].carriedPart<0||!Within(players[slot].position,settings.generatorPosition))return false;
            int part=players[slot].carriedPart;if(partOwners[part]!=slot)return false;
            if(settings.blackout){
                if(altarActor==slot)return true; // Repeated input must not restart the timer.
                if(altarActor!=-1||(!circuitSolved&&part!=0))return false;
                altarOrigin=players[slot].position;
                altarActor=slot;
                altarProgress=0;
                return true;
            }
            CompletePart(slot,part);
            return true;
        }
        void CompletePart(int slot,int part)
        {
            partOwners[part]=-2;players[slot].carriedPart=-1;
            if(!settings.blackout)return;
            if(!circuitSolved){
                // The lantern stays at the altar. Reuse the three replicated slots for relics.
                circuitSolved=true;
                circuitMask=settings.circuitTargetMask;
                cardPosition=settings.generatorPosition;
                for(int i=0;i<3;i++){partOwners[i]=-1;partPositions[i]=RelicPositions[i];}
            }else if(GeneratorReady)cardInserted=true;
        }
        public bool SwitchCircuit(int slot,int bit)
        {
            if(!CanWork(slot)||phase!=MatchPhase.Playing||!GeneratorReady||circuitSolved||bit<0||bit>2||!Within(players[slot].position,settings.circuitPosition))return false;
            circuitMask^=1<<bit;circuitSolved=circuitMask==settings.circuitTargetMask;return true;
        }
        public bool TakeCard(int slot)
        {
            if(settings.blackout||!CanWork(slot)||phase!=MatchPhase.Playing||!circuitSolved||cardInserted||cardHolder!=-1||!Within(players[slot].position,cardPosition))return false;
            cardHolder=slot;return true;
        }
        public bool InsertCard(int slot)
        {
            if(settings.blackout||!CanWork(slot)||phase!=MatchPhase.Playing||cardInserted||cardHolder!=slot||!Within(players[slot].position,settings.cardPanelPosition))return false;
            cardHolder=-1;cardInserted=true;return true;
        }
        public bool BeginLever(int slot,int lever)
        {
            if(!CanWork(slot)||phase!=MatchPhase.Playing||!cardInserted||gateOpening||lever<0||lever>1||leverActors[lever]>=0||!Within(players[slot].position,settings.leverPositions[lever]))return false;
            if(leverActors[0]==slot||leverActors[1]==slot)return false;
            leverActors[lever]=slot;leverOrigins[lever]=players[slot].position;return true;
        }
        public void CancelFactory(int slot)
        {
            if(altarActor==slot){altarActor=-1;altarProgress=0;}
            for(int i=0;i<2;i++)if(leverActors[i]==slot){leverActors[i]=-1;leverProgress=0;}
        }
        public void DropCargo(int slot)
        {
            for(int i=0;i<3;i++)if(partOwners[i]==slot){partOwners[i]=-1;partPositions[i]=players[slot].position;}
            players[slot].carriedPart=-1;
            if(cardHolder==slot){cardHolder=-1;cardPosition=players[slot].position;}
        }
        public bool Exit(int slot,int exit)
        {
            if(!CanWork(slot)||phase!=MatchPhase.Escape||exit<0||exit>1||(exit==1&&!EmergencyOpen)||!Within(players[slot].position,exit==0?settings.exitPosition:settings.emergencyPosition))return false;
            DropCargo(slot);CancelFactory(slot);players[slot].escaped=true;
            if(ResolveWipe())return true;
            bool remaining=false;for(int i=1;i<5;i++)if(players[i].connected&&!players[i].eliminated&&!players[i].escaped)remaining=true;
            if(!remaining||(settings.blackout&&System.Array.FindAll(players,p=>p.escaped).Length>=3))FinishEscapes();return true;
        }
        bool TickFactory(float dt)
        {
            if(phase==MatchPhase.Escape){escapeElapsed+=dt;return false;}
            if(phase!=MatchPhase.Playing)return false;
            if(altarActor>0){
                int actor=altarActor;
                var p=players[actor];
                if(!CanWork(actor)||p.carriedPart<0||partOwners[p.carriedPart]!=actor||
                   Vector3.Distance(p.position,altarOrigin)>.1f||!Within(p.position,settings.generatorPosition)){
                    CancelFactory(actor);
                }else{
                    altarProgress+=dt;
                    if(altarProgress>=AltarSeconds){
                        CompletePart(actor,p.carriedPart);
                        CancelFactory(actor);
                    }
                }
            }
            if(gateOpening)
            {
                gateProgress+=dt;
                if(gateProgress>=settings.gateSeconds){phase=MatchPhase.Escape;if(!settings.blackout)clock=settings.escapeSeconds;escapeElapsed=0;return true;}
                return false;
            }
            int standing=StandingSurvivors;
            if(standing!=previousStanding){leverProgress=0;previousStanding=standing;}
            for(int i=0;i<2;i++)
            {
                int actor=leverActors[i];if(actor<0)continue;
                if(!CanWork(actor)||!Within(players[actor].position,settings.leverPositions[i])||Vector3.Distance(players[actor].position,leverOrigins[i])>.1f){leverActors[i]=-1;leverProgress=0;}
            }
            bool holding=standing==1?(leverActors[0]>=0||leverActors[1]>=0):(standing>1&&leverActors[0]>=0&&leverActors[1]>=0&&leverActors[0]!=leverActors[1]);
            if(!holding){leverProgress=0;return false;}
            float bonus=0;
            foreach(int slot in leverActors)
                if(slot>0)bonus=Mathf.Max(bonus,roster[slot].objectiveRateBonusFraction);
            leverProgress+=dt*(1+bonus);
            if(leverProgress>=settings.leverSeconds*(standing==1?2:1)) {gateOpening=true;gateProgress=0;leverActors[0]=leverActors[1]=-1;}
            return false;
        }
    }
}
