using System;
using System.Collections.Generic;
using UnityEngine;
using OneBullet;

public static class FactoryPlayChecks
{
    // Sample a half-metre grid with the actual player clearance in the loaded scene.
    public static string Run()
    {
        var f=UnityEngine.Object.FindFirstObjectByType<FactoryStage>();
        var s=f.GetComponent<OnlineCombatController>().settings;
        try {
            foreach(bool powered in new[]{false,true}){
                foreach(var d in f.powerDoors)d.SetActive(!powered);
                Physics.SyncTransforms();
                var seen=new HashSet<Vector3Int>();
                var queue=new Queue<Vector3Int>();
                Action<Vector3> visit=p=>{
                    var key=Vector3Int.RoundToInt(p*2);
                    if(seen.Contains(key)||Physics.CheckSphere((Vector3)key*.5f,.32f,1))return;
                    if(key.x<0||key.x>128||key.z>0||key.z< -88)throw new Exception("Outside map "+key);
                    seen.Add(key);queue.Enqueue(key);
                };
                visit(f.spawns[1]);
                while(queue.Count>0){
                    var p=queue.Dequeue();
                    foreach(var d in new[]{Vector3Int.left,Vector3Int.right,new Vector3Int(0,0,1),new Vector3Int(0,0,-1)})
                        visit((Vector3)(p+d)*.5f);
                    for(int i=0;i<3;i++){
                        if(p==Vector3Int.RoundToInt(f.lower[i]*2))visit(f.upper[i]);
                        if(p==Vector3Int.RoundToInt(f.upper[i]*2))visit(f.lower[i]);
                    }
                }
                Action<Vector3> check=p=>{
                    if(!seen.Contains(Vector3Int.RoundToInt(p*2)))throw new Exception("Blocked "+p);
                };
                foreach(var p in f.spawns)check(p);
                foreach(var p in s.partPositions)check(p);
                foreach(var p in s.leverPositions)check(p);
                check(s.generatorPosition);check(s.circuitPosition);check(s.cardPanelPosition);check(s.exitPosition);check(s.emergencyPosition);
                if(seen.Contains(Vector3Int.RoundToInt(s.cardPosition*2))!=powered)throw new Exception("Card lock incorrect");
            }
        }finally{foreach(var d in f.powerDoors)d.SetActive(true);Physics.SyncTransforms();}
        return "PASS factory collision routes and powered card access";
    }
}
