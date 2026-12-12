using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OneBullet
{
    public enum MatchAction { Start, Fire, Recover, Cancel, Melee, Revive, TakePart, InstallPart, Circuit, TakeCard, InsertCard, Lever, Exit, Traverse, Kit, Heal, Punch }
    public sealed partial class OnlineCombatController : MonoBehaviour
    {
        public MatchSettings settings;
        MatchSimulation match;
        OnlineMovementPrototype movement;
        NetworkManager network;
        bool registered;
        uint sequence;
        readonly uint[] lastSequence=new uint[5];
        readonly float[] nextAction=new float[5];
        readonly ulong[] slotSenders=new ulong[5];
        readonly bool[] senderKnown=new bool[5];
        float nextSnapshot, nextLog;
        string status="Waiting for connection";
        Vector2 aim=Vector2.right;
        GameObject bulletMarker;
        Vector2 panelScroll;
        const string ActionMessage="onebullet.action.v3", SnapshotMessage="onebullet.combat.v4";
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        internal void TestRoomStart(){
            if(match!=null&&match.phase==MatchPhase.Lobby){
                Send(MatchAction.Start);
                Debug.Log("ROOM_TEST players="+network.ConnectedClientsIds.Count+" phase="+match.phase);
            }
        }
#endif
        void Awake()
        {
            stage=GetComponent<FactoryStage>();
            movement=GetComponent<OnlineMovementPrototype>();
            movement.MovementFactor=slot=>match==null?0:match.MovementFactor(slot);
            GetComponent<RelayBrowserSmoke>().CanJoin=()=>match==null||match.phase==MatchPhase.Lobby;
        }
        void Update()
        {
            network=GetComponent<RelayBrowserSmoke>().Manager;
            if(stage&&stage.practice){
                match=stage.state;
                stage.PracticeTick();
                FactoryInput(stage.actor,match.players[stage.actor].position);
                if(stage.practice)ShowBullet();return;
            }
            if(network==null || !network.IsListening) {if(stage&&registered)stage.EndPractice();registered=false;match=null;if(bulletMarker!=null)bulletMarker.SetActive(false);return;}
            if(!registered)
            {
                match=new MatchSimulation(settings,movement.roster);
                if(stage)stage.state=match;
                match.clearPath=ClearPath; match.wallDistance=WallDistance;
                network.CustomMessagingManager.RegisterNamedMessageHandler(ActionMessage,ReceiveAction);
                network.CustomMessagingManager.RegisterNamedMessageHandler(SnapshotMessage,ReceiveSnapshot);
                Array.Clear(lastSequence,0,5); Array.Clear(nextAction,0,5); Array.Clear(senderKnown,0,5); sequence=0;registered=true;
                status="Connected; waiting for 3-5 players";
            }
            if(network.IsServer)
            {
                for(int slot=0;slot<5;slot++)
                {
                    Vector3 p; bool present=movement.TryGetSlot(slot,out p);
                    if(match.players[slot].connected&&!present) match.Disconnect(slot);
                    if(present) {match.players[slot].connected=true;match.players[slot].position=p;}
                }
                var before=match.phase; var bulletBefore=match.bullet;
                match.Tick(Mathf.Min(Time.unscaledDeltaTime,1f));
                if(before!=match.phase || bulletBefore!=match.bullet) LogState("transition");
                if(Time.unscaledTime>=nextSnapshot) { nextSnapshot=Time.unscaledTime+.1f;Broadcast(); }
            }
            if(stage&&network.IsConnectedClient&&movement.TryGetPawn(network.LocalClientId,out int local,out Vector3 pos))FactoryInput(local,pos);
            if(!stage&&network.IsConnectedClient && Application.isFocused)
            {
                if(Mouse.current!=null && Mouse.current.leftButton.wasPressedThisFrame) Send(MatchAction.Fire);
                if(Keyboard.current!=null && Keyboard.current.rKey.wasPressedThisFrame) Send(MatchAction.Recover);
                if(!settings.blackout && Keyboard.current!=null && Keyboard.current.fKey.wasPressedThisFrame) Send(MatchAction.Melee);
                int slot;Vector3 position;
                if(Mouse.current!=null && movement.TryGetPawn(network.LocalClientId,out slot,out position))
                {
                    var ray=Camera.main==null?default(Ray):Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
                    float distance; if(Camera.main!=null && new Plane(Vector3.up,new Vector3(0,1,0)).Raycast(ray,out distance))
                    { var delta=ray.GetPoint(distance)-position; aim=MovementSimulation.Sanitize(new Vector2(delta.x,delta.z)); }
                }
            }
            if(Time.unscaledTime>=nextLog) {nextLog=Time.unscaledTime+5;LogState("snapshot");}
            ShowBullet();
        }
        void ShowBullet(){
            if(stage){
                if(!bulletMarker){
                    bulletMarker=new GameObject("Recovery beacon");
                    var glow=bulletMarker.AddComponent<Light>();glow.type=LightType.Point;glow.range=2.6f;glow.color=new Color(1,.32f,.05f);glow.intensity=4;
                }
            }else if(bulletMarker==null){bulletMarker=GameObject.CreatePrimitive(PrimitiveType.Cube);bulletMarker.name="Single diagnostic bullet";Destroy(bulletMarker.GetComponent<Collider>());bulletMarker.transform.localScale=Vector3.one*.2f;bulletMarker.GetComponent<Renderer>().sharedMaterial=movement.markerMaterial;}
            bulletMarker.SetActive(match.bullet!=BulletLocation.Loaded);bulletMarker.transform.position=match.bulletPosition;
            if(stage&&settings.blackout)stage.PlaceRound(bulletMarker);
        }
        bool ClearPath(Vector3 a,Vector3 b)
        { var delta=b-a; return delta.sqrMagnitude<.001f || !Physics.Raycast(a,delta.normalized,Mathf.Max(0,delta.magnitude-.02f),~0,QueryTriggerInteraction.Ignore); }
        float WallDistance(Vector3 origin,Vector3 direction,float maximum)
        { RaycastHit hit;return Physics.Raycast(origin,direction,out hit,maximum,~0,QueryTriggerInteraction.Ignore)?hit.distance:maximum; }
        void Send(MatchAction action,int target=-1,Vector2? direction=null)
        {
            if(action==MatchAction.Start&&stage)target=stage.minutes;
            if(stage&&stage.practice){Resolve(stage.actor,(int)action,direction??aim,target);return;}
            if(network==null || !network.IsConnectedClient) return;
            Vector2 input=direction??aim;
            if(network.IsServer) Apply(network.LocalClientId,++sequence,(int)action,input,target);
            else using(var writer=new FastBufferWriter(20,Allocator.Temp))
            {writer.WriteValueSafe(++sequence);writer.WriteValueSafe((int)action);writer.WriteValueSafe(input);writer.WriteValueSafe(target);network.CustomMessagingManager.SendNamedMessage(ActionMessage,NetworkManager.ServerClientId,writer,NetworkDelivery.ReliableSequenced);}
        }
        void ReceiveAction(ulong sender,FastBufferReader reader)
        {
            if(!network.IsServer || reader.Length-reader.Position!=20) return;
            reader.ReadValueSafe(out uint seq);reader.ReadValueSafe(out int action);reader.ReadValueSafe(out Vector2 input);reader.ReadValueSafe(out int target);
            Apply(sender,seq,action,input,target);
        }
        void Apply(ulong sender,uint seq,int action,Vector2 input,int target)
        {
            int slot;Vector3 position;
            if(!movement.TryGetPawn(sender,out slot,out position) || action<0 || action>(int)MatchAction.Punch) return;
            if(!senderKnown[slot] || slotSenders[slot]!=sender)
            {senderKnown[slot]=true;slotSenders[slot]=sender;lastSequence[slot]=0;nextAction[slot]=0;}
            if(seq<=lastSequence[slot]) return;
            lastSequence[slot]=seq;
            if(Time.unscaledTime<nextAction[slot] && action!=(int)MatchAction.Cancel) return;
            nextAction[slot]=Time.unscaledTime+.1f;
            Resolve(slot,action,input,target);
            Broadcast();
        }
        void Resolve(int slot,int action,Vector2 input,int target)
        {
            bool accepted=false;
            switch((MatchAction)action)
            {
                case MatchAction.Traverse:
                    accepted=stage&&(stage.practice?stage.Traverse(slot,ref match.players[slot].position):movement.Transit(slot));break;
                case MatchAction.Start:
                    accepted=stage&&!stage.practice
                        ? GetComponent<RelayBrowserSmoke>().CanStart(slot)&&movement.StartRoom(match,target)
                        : slot==0&&match.Start(target);
                    break;
                case MatchAction.Fire: accepted=slot==0&&match.Fire(input);break;
                case MatchAction.Recover: accepted=slot==0&&match.BeginRecovery();break;
                case MatchAction.Punch: accepted=slot==0&&match.Punch(input);break;
                case MatchAction.Melee: accepted=match.Melee(slot);break;
                case MatchAction.Revive: accepted=match.BeginRevive(slot,target);break;
                case MatchAction.Cancel: if(slot==0)match.CancelRecovery();else {match.CancelRevive(slot);match.CancelFactory(slot);}accepted=true;break;
                case MatchAction.TakePart: accepted=match.TakePart(slot,target);break;
                case MatchAction.InstallPart: accepted=match.InstallPart(slot);break;
                case MatchAction.Circuit: accepted=match.SwitchCircuit(slot,target);break;
                case MatchAction.TakeCard: accepted=match.TakeCard(slot);break;
                case MatchAction.InsertCard: accepted=match.InsertCard(slot);break;
                case MatchAction.Lever: accepted=match.BeginLever(slot,target);break;
                case MatchAction.Kit: accepted=stage&&match.Collect(slot,target,stage.supplies);break;
                case MatchAction.Heal: accepted=match.Heal(slot);break;
                case MatchAction.Exit: accepted=match.Exit(slot,target);break;
            }
            status=((MatchAction)action)+": "+(accepted?"accepted":"rejected");
            Debug.Log("COMBAT_ACTION slot="+slot+" "+status); LogState("action");
        }
        void Broadcast()
        {
            using(var writer=new FastBufferWriter(512,Allocator.Temp))
            {
                writer.WriteValueSafe((int)match.phase);writer.WriteValueSafe((int)match.bullet);writer.WriteValueSafe(match.bodySlot);
                writer.WriteValueSafe(match.bulletPosition);writer.WriteValueSafe(match.recoveryProgress);writer.WriteValueSafe(match.clock);writer.WriteValueSafe(match.shots);writer.WriteValueSafe(match.downs);writer.WriteValueSafe(match.roundSeconds);writer.WriteValueSafe((int)match.recoveryOrigin);writer.WriteValueSafe(match.elapsed);
                for(int i=1;i<=4;i++)writer.WriteValueSafe((byte)match.players[i].tool);
                for(int i=0;i<5;i++)
                {var p=match.players[i];int flags=(p.connected?1:0)|(p.down?2:0)|(p.eliminated?4:0)|(p.escaped?8:0)|(p.kit?16:0)|((match.claimed&7)<<5)|((match.claimed&8)<<28)|(p.armed?256:0)|(Mathf.Clamp(Mathf.RoundToInt(p.nextMelee*100),0,4194303)<<9);writer.WriteValueSafe(flags);writer.WriteValueSafe(p.health);writer.WriteValueSafe(p.bleed);}
                for(int i=0;i<3;i++){writer.WriteValueSafe(match.partOwners[i]);writer.WriteValueSafe(match.partPositions[i]);}
                writer.WriteValueSafe(match.circuitMask);writer.WriteValueSafe(match.circuitSolved?1:0);writer.WriteValueSafe(match.cardHolder);writer.WriteValueSafe(match.cardPosition);writer.WriteValueSafe(match.cardInserted?1:0);
                writer.WriteValueSafe(match.leverActors[0]);writer.WriteValueSafe(match.leverActors[1]);writer.WriteValueSafe(match.leverProgress);writer.WriteValueSafe(match.gateProgress);writer.WriteValueSafe(match.gateOpening?1:0);writer.WriteValueSafe(match.escapeElapsed);
                writer.WriteValueSafe(match.altarActor);writer.WriteValueSafe(match.altarProgress);
                for(int i=1;i<5;i++){
                    writer.WriteValueSafe(match.players[i].reviveTarget);
                    writer.WriteValueSafe(match.players[i].reviveProgress);
                }
                foreach(var id in network.ConnectedClientsIds) if(id!=network.LocalClientId)network.CustomMessagingManager.SendNamedMessage(SnapshotMessage,id,writer,NetworkDelivery.ReliableSequenced);
            }
        }
        void ReceiveSnapshot(ulong sender,FastBufferReader reader)
        {
            if(network.IsServer || sender!=NetworkManager.ServerClientId || reader.Length-reader.Position!=256) return;
            reader.ReadValueSafe(out int phase);reader.ReadValueSafe(out int bullet);reader.ReadValueSafe(out int body);
            if(phase<0||phase>(int)MatchPhase.Timeout||bullet<0||bullet>4||body< -1||body>4)return;
            match.phase=(MatchPhase)phase;match.bullet=(BulletLocation)bullet;match.bodySlot=body;
            reader.ReadValueSafe(out match.bulletPosition);reader.ReadValueSafe(out match.recoveryProgress);reader.ReadValueSafe(out match.clock);reader.ReadValueSafe(out match.shots);reader.ReadValueSafe(out match.downs);reader.ReadValueSafe(out match.roundSeconds);reader.ReadValueSafe(out int origin);match.recoveryOrigin=(BulletLocation)origin;reader.ReadValueSafe(out match.elapsed);
            for(int i=1;i<=4;i++){reader.ReadValueSafe(out byte tool);match.players[i].tool=tool<=4?tool:0;}
            for(int i=0;i<5;i++){reader.ReadValueSafe(out int flags);var p=match.players[i];p.connected=(flags&1)!=0;p.down=(flags&2)!=0;p.eliminated=(flags&4)!=0;p.escaped=(flags&8)!=0;p.kit=(flags&16)!=0;match.claimed=((flags>>5)&7)|((flags>>28)&8);p.armed=(flags&256)!=0;p.nextMelee=((flags>>9)&4194303)*.01f;reader.ReadValueSafe(out p.health);reader.ReadValueSafe(out p.bleed);}
            for(int i=0;i<5;i++)match.players[i].carriedPart=-1;
            for(int i=0;i<3;i++){reader.ReadValueSafe(out match.partOwners[i]);reader.ReadValueSafe(out match.partPositions[i]);if(match.partOwners[i]>0&&match.partOwners[i]<5)match.players[match.partOwners[i]].carriedPart=i;}
            reader.ReadValueSafe(out match.circuitMask);reader.ReadValueSafe(out int solved);match.circuitSolved=solved!=0;
            reader.ReadValueSafe(out match.cardHolder);reader.ReadValueSafe(out match.cardPosition);reader.ReadValueSafe(out int inserted);match.cardInserted=inserted!=0;
            reader.ReadValueSafe(out match.leverActors[0]);reader.ReadValueSafe(out match.leverActors[1]);reader.ReadValueSafe(out match.leverProgress);reader.ReadValueSafe(out match.gateProgress);reader.ReadValueSafe(out int opening);match.gateOpening=opening!=0;reader.ReadValueSafe(out match.escapeElapsed);
            reader.ReadValueSafe(out match.altarActor);reader.ReadValueSafe(out match.altarProgress);
            for(int i=1;i<5;i++){
                reader.ReadValueSafe(out match.players[i].reviveTarget);
                reader.ReadValueSafe(out match.players[i].reviveProgress);
            }
        }
        void LogState(string reason)
        {
            if(match==null)return;
            Debug.Log("COMBAT_STATE "+reason+" phase="+match.phase+" bullet="+match.bullet+" shots="+match.shots+" hp="+string.Join(",",Array.ConvertAll(match.players,p=>p.health.ToString("F0")))+" body="+match.bodySlot);
            Debug.Log("FACTORY_STATE "+reason+" parts="+string.Join(",",match.partOwners)+" circuit="+match.circuitMask+" solved="+match.circuitSolved+" card="+match.cardHolder+" inserted="+match.cardInserted+" levers="+match.leverActors[0]+","+match.leverActors[1]+" progress="+match.leverProgress.ToString("F1")+" gate="+match.gateProgress.ToString("F1")+" phase="+match.phase+" escaped="+string.Join(",",Array.ConvertAll(match.players,p=>p.escaped?"1":"0")));
        }
        void OnGUI()
        {
            if(stage){FactoryHUD();return;}
            if(match==null || network==null || !network.IsConnectedClient)return;
            GUILayout.BeginArea(new Rect(750,30,410,600),GUI.skin.box);
            panelScroll=GUILayout.BeginScrollView(panelScroll);
            GUILayout.Label("ONE BULLET / NETWORK GAMEPLAY TEST");GUILayout.Label(match.phase+" | "+Mathf.CeilToInt(match.clock)+" sec");
            GUILayout.Label("Bullet: "+match.bullet+" | shots "+match.shots+" | recovery "+match.recoveryProgress.ToString("F1"));
            GUILayout.Label("Bullet position: "+match.bulletPosition.ToString("F1"));GUILayout.Label(status);
            int slot;Vector3 p;
            if(movement.TryGetPawn(network.LocalClientId,out slot,out p))
            {
                GUILayout.Label("You: "+movement.roster[slot].characterId+" HP "+match.players[slot].health);
                if(slot==0)
                {if(GUILayout.Button("Start round (requires five)"))Send(MatchAction.Start);if(GUILayout.Button("Fire east / Click aims at mouse"))Send(MatchAction.Fire,-1,Vector2.right);if(GUILayout.Button("Recover bullet / R"))Send(MatchAction.Recover);}
                else {if(!settings.blackout&&GUILayout.Button("Weak melee / F"))Send(MatchAction.Melee);for(int i=1;i<5;i++)if(match.players[i].down&&i!=slot)if(GUILayout.Button("Revive "+movement.roster[i].characterId))Send(MatchAction.Revive,i);}
                if(GUILayout.Button("Cancel interaction"))Send(MatchAction.Cancel);
                GUILayout.Label("Factory: parts "+string.Join(",",match.partOwners)+" | circuit "+match.circuitMask+" / "+settings.circuitTargetMask);
                GUILayout.Label("Card inserted "+match.cardInserted+" | levers "+match.leverProgress.ToString("F1")+" | gate "+match.gateProgress.ToString("F1"));
                if(slot>0)
                {
                    GUILayout.Label("Carrying part: "+match.players[slot].carriedPart+" | card: "+(match.cardHolder==slot));
                    for(int i=0;i<3;i++)if(match.partOwners[i]==-1&&Vector3.Distance(p,match.partPositions[i])<=settings.interactionRange)
                        if(GUILayout.Button("Pick up generator part "+i))Send(MatchAction.TakePart,i);
                    if(Vector3.Distance(p,settings.generatorPosition)<=settings.interactionRange&&GUILayout.Button("Install carried part"))Send(MatchAction.InstallPart);
                    if(Vector3.Distance(p,settings.circuitPosition)<=settings.interactionRange)
                        for(int i=0;i<3;i++)if(GUILayout.Button("Toggle circuit switch "+i))Send(MatchAction.Circuit,i);
                    if(Vector3.Distance(p,match.cardPosition)<=settings.interactionRange&&GUILayout.Button("Pick up unique keycard"))Send(MatchAction.TakeCard);
                    if(Vector3.Distance(p,settings.cardPanelPosition)<=settings.interactionRange&&GUILayout.Button("Insert keycard"))Send(MatchAction.InsertCard);
                    for(int i=0;i<2;i++)if(Vector3.Distance(p,settings.leverPositions[i])<=settings.interactionRange&&GUILayout.Button("Hold lever "+i))Send(MatchAction.Lever,i);
                    if(Vector3.Distance(p,settings.exitPosition)<=settings.interactionRange&&GUILayout.Button("Exit main gate"))Send(MatchAction.Exit,0);
                    if(Vector3.Distance(p,settings.emergencyPosition)<=settings.interactionRange&&GUILayout.Button("Emergency exit ("+match.EmergencyOpen+")"))Send(MatchAction.Exit,1);
                }
            }
            for(int i=0;i<5;i++)GUILayout.Label(i+" "+movement.roster[i].characterId+" HP="+match.players[i].health+" "+(match.players[i].escaped?"ESCAPED":match.players[i].eliminated?"OUT":match.players[i].down?"DOWN":""));
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            if(Camera.main!=null)
            {
                for(int i=0;i<3;i++)if(match.partOwners[i]==-1)NodeLabel(match.partPositions[i],"Part "+i);
                NodeLabel(settings.generatorPosition,"Generator");NodeLabel(settings.circuitPosition,"Circuit");NodeLabel(settings.cardPanelPosition,"Card panel");
                if(!match.cardInserted&&match.cardHolder<0)NodeLabel(match.cardPosition,"Card");
                for(int i=0;i<2;i++)NodeLabel(settings.leverPositions[i],"Lever "+i);
                NodeLabel(settings.exitPosition,"Exit");NodeLabel(settings.emergencyPosition,"Emergency");
            }
        }
        void NodeLabel(Vector3 position,string label)
        {var p=Camera.main.WorldToScreenPoint(position);if(p.z>0){var matrix=GUI.matrix;GUI.matrix=Matrix4x4.identity;GUI.Label(new Rect(p.x-40,Screen.height-p.y-18,100,22),label);GUI.matrix=matrix;}}
    }
}
