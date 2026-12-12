using System;
using System.IO;
using OneBullet;
using UnityEditor;
using UnityEngine;
public static class FactoryRuleChecks
{
    public static void Run()
    {
        var data=CombatBuild.Settings();var roster=new CharacterDefinition[5];string[] ids={"woody","jack","peter","patrick","mike"};
        for(int i=0;i<5;i++)roster[i]=AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/_Game/Data/OneBullet/"+ids[i]+".asset");
        Func<MatchSimulation> fresh=()=>{var m=new MatchSimulation(data,roster);for(int i=0;i<5;i++){m.players[i].connected=true;m.players[i].position=new Vector3(-6+3*i,1,0);}m.Start();m.Tick(data.countdownSeconds);m.Tick(data.killerDelaySeconds);return m;};
        int checks=0;Action<bool,string> check=(ok,label)=>{if(!ok)throw new Exception("Factory: "+label);checks++;};
        var m=fresh();
        check(!m.Exit(1,0),"Early escape");check(!m.TakePart(0,0),"Killer took objective");check(!m.TakePart(1,9),"Invalid part index");check(!m.TakeCard(1),"Card before power");
        check(!m.TakePart(1,0),"Remote pickup");m.players[1].position=data.partPositions[0];m.clearPath=(a,b)=>false;check(!m.TakePart(1,0),"Pickup through wall");m.clearPath=(a,b)=>true;
        check(m.TakePart(1,0),"Pickup rejected");m.players[2].position=data.partPositions[0];check(!m.TakePart(2,0),"Duplicated part");check(m.MovementFactor(1)==.85f,"Carry speed");
        m.players[1].position=data.partPositions[1];check(!m.TakePart(1,1),"Two carried parts");m.Disconnect(1);check(m.partOwners[0]==-1&&m.partPositions[0]==data.partPositions[1],"Disconnect lost cargo");
        m=fresh();m.players[1].position=data.partPositions[0];m.TakePart(1,0);m.players[1].health=90;m.players[0].position=m.players[1].position-Vector3.right;m.Fire(Vector2.right);check(m.players[1].down&&m.partOwners[0]==-1&&m.players[1].carriedPart==-1,"Down did not drop cargo");
        m=fresh();m.players[1].position=data.circuitPosition;check(!m.SwitchCircuit(1,0),"Circuit before generator");
        Action<MatchSimulation> install=state=>{for(int i=0;i<3;i++){state.players[1].position=state.partPositions[i];check(state.TakePart(1,i),"Take part "+i);state.players[1].position=data.generatorPosition;check(state.InstallPart(1),"Install part "+i);}};
        install(m);check(m.GeneratorReady,"Generator incomplete");check(!m.InstallPart(1),"Duplicate installation");m.players[1].position=data.circuitPosition;
        check(!m.SwitchCircuit(1,3),"Invalid circuit bit");check(m.SwitchCircuit(1,0)&&!m.circuitSolved,"Puzzle prematurely complete");check(m.SwitchCircuit(1,2)&&m.circuitSolved,"Puzzle solution");
        m.players[1].position=data.cardPosition;check(m.TakeCard(1),"Take powered card");m.players[2].position=data.cardPosition;check(!m.TakeCard(2),"Duplicate card");m.Disconnect(1);check(m.cardHolder==-1&&!m.cardInserted,"Card disconnect lost");
        check(m.TakeCard(2),"Reclaim dropped card");m.players[2].position=data.cardPanelPosition;check(m.InsertCard(2),"Insert card");
        m.players[2].position=data.leverPositions[0];check(m.BeginLever(2,0),"First lever");check(!m.BeginLever(2,1),"Same actor both levers");m.Tick(10);check(!m.gateOpening&&m.leverProgress==0,"One of two levers opened gate");
        m.players[3].position=data.leverPositions[1];check(m.BeginLever(3,1),"Second lever");m.Tick(4);check(Mathf.Approximately(m.leverProgress,5.2f)&&!m.gateOpening,"Early lever completion");m.players[3].position+=Vector3.right;m.Tick(.1f);check(m.leverProgress==0&&m.leverActors[1]==-1,"Moving lever did not reset");
        m.players[3].position=data.leverPositions[1];m.BeginLever(3,1);m.Tick(data.leverSeconds);check(m.gateOpening,"Paired levers failed");m.clock=data.gateSeconds;m.Tick(data.gateSeconds);check(m.phase==MatchPhase.Escape&&m.clock==data.escapeSeconds,"Gate/timeout priority or independent escape window");
        check(!m.EmergencyOpen,"Emergency early");m.Tick(data.emergencyDelaySeconds);check(m.EmergencyOpen,"Emergency delayed unlock");
        m.players[2].position=data.exitPosition;m.players[2].down=true;check(!m.Exit(2,0),"Downed escaped");m.players[2].down=false;check(m.Exit(2,0)&&!m.Exit(2,0),"Escape duplicate");
        m.players[3].position=data.exitPosition;check(m.Exit(3,0),"Second escape");m.Tick(data.escapeSeconds);check(m.phase==MatchPhase.Draw&&m.players[4].eliminated,"Two-escape result");
        m=fresh();m.cardInserted=true;m.players[2].down=m.players[3].down=m.players[4].down=true;for(int i=2;i<5;i++)m.players[i].bleed=90;
        m.players[1].position=data.leverPositions[0];m.BeginLever(1,0);m.Tick(data.leverSeconds);check(!m.gateOpening,"Solo eight seconds");m.Tick(data.leverSeconds);check(m.gateOpening,"Solo sixteen seconds");
        m=fresh();m.cardInserted=true;m.players[1].position=data.leverPositions[0];m.players[2].position=data.leverPositions[1];m.BeginLever(1,0);m.BeginLever(2,1);m.Tick(4);m.players[4].down=true;m.players[4].bleed=90;m.Tick(1);check(Mathf.Approximately(m.leverProgress,1.3f)&&!m.gateOpening,"Standing count reset with Peter");
        m.Tick(data.leverSeconds/1.3f-.99f);check(m.gateOpening,"Peter paired objective bonus");
        m=fresh();m.gateOpening=true;m.clock=1;m.Tick(1);check(m.phase==MatchPhase.KillerWin,"Unfinished gate beat deadline");
        for(int count=0;count<=4;count++){m=fresh();for(int i=1;i<=count;i++)m.players[i].escaped=true;m.FinishEscapes();check(m.phase==(count>=3?MatchPhase.SurvivorsWin:count==2?MatchPhase.Draw:MatchPhase.KillerWin),"Escape outcome "+count);}
        Directory.CreateDirectory("../LocalAudit/Combat");File.WriteAllText("../LocalAudit/Combat/factory-rules.txt","PASS checks="+checks+"; ordering, authority, range/LOS, item uniqueness/drop, carry speed, circuit, card, paired/solo levers, interruptions, gate/deadline priority, emergency, downed escape rejection, results.");
        Debug.Log("FACTORY_RULES_PASS checks="+checks);
    }
}
