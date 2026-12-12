using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OneBullet
{
    // Diagnostic integration slice: authoritative positions and roles; no final art/combat.
    public sealed class OnlineMovementPrototype : MonoBehaviour
    {
        public CharacterDefinition[] roster; // Woody, Jack, Peter, Patrick, Mike.
        public Material markerMaterial;
        public System.Func<int,float> MovementFactor;
        public bool TryGetPawn(ulong id,out int slot,out Vector3 position)
        { Pawn p; if(pawns.TryGetValue(id,out p)){slot=p.slot;position=p.position;return true;} slot=-1;position=Vector3.zero;return false; }
        public bool TryGetSlot(int slot,out Vector3 position)
        { foreach(var p in pawns.Values) if(p.slot==slot){position=p.position;return true;} position=Vector3.zero;return false; }
        sealed class Pawn
        {
            public ulong id;
            public int slot;
            public Vector3 position;
            public Vector2 input;
            public float lastInput;
            public uint sequence;
            public GameObject marker;
        }
        readonly Dictionary<ulong, Pawn> pawns = new Dictionary<ulong, Pawn>();
        NetworkManager network;
        bool registered;
        FactoryBots onlineBots;
        int humans;
        bool assigned;
        static void Shuffle<T>(T[] values){
            for(int i=values.Length-1;i>0;i--){
                int j=UnityEngine.Random.Range(0,i+1);
                T temp=values[i];values[i]=values[j];values[j]=temp;
            }
        }
        void ClearLobbyPawns(){
            foreach(var pawn in pawns.Values)if(pawn.marker){
                pawn.marker.SetActive(false);Destroy(pawn.marker);
            }
            pawns.Clear();
        }
        const ulong FirstBot=ulong.MaxValue-4;
        public bool StartRoom(MatchSimulation match,int minutes){
            if(!network.IsServer||match.phase!=MatchPhase.Lobby)return false;
            var room=GetComponent<RelayBrowserSmoke>();
            int count=network.ConnectedClientsIds.Count;
            if(count<3||count>5||!room.SeatsReady||pawns.Count!=count||
                network.ConnectedClientsIds.Any(id=>!pawns.ContainsKey(id)))return false;
            // Shuffle human ids separately so the hunter cannot be a bot.
            var ids=network.ConnectedClientsIds.ToArray();
            var survivors=new[]{1,2,3,4,5};
            Shuffle(ids);Shuffle(survivors);
            int hunter=new[]{0,6,7}[UnityEngine.Random.Range(0,3)];
            humans=(1<<count)-1;
            ClearLobbyPawns();
            assigned=true;
            for(int slot=0;slot<5;slot++){
                ulong id=slot<count?ids[slot]:FirstBot+(ulong)slot;
                int choice=slot==0?hunter:survivors[slot-1];
                stage.Equip(slot,choice);
                AddPawn(id,slot,stage.spawns[slot]);
                match.players[slot].connected=true;
                match.players[slot].position=stage.spawns[slot];
                Debug.Log("ROOM_DRAW id="+id+" slot="+slot+" pick="+choice);
            }
            onlineBots=count<5?new FactoryBots(stage):null;
            bool accepted=match.Start(minutes);
            Debug.Log("ROOM_START humans="+count+" bots="+(5-count)+" accepted="+accepted);
            return accepted;
        }
        readonly FactoryCollision collision=new FactoryCollision();
        float accumulator, nextSend, pulseUntil, nextDiagnostic;
        uint sequence;
        Vector2 pulseDirection=Vector2.right;
        int snapshotCount;
        const string InputMessage = "onebullet.move.input.v1", StateMessage = "onebullet.move.state.v1";

        const string JumpMessage="onebullet.move.jump.v1";
        FactoryStage stage;
        void ReceiveJump(ulong sender, FastBufferReader reader)
        {
            if(!stage||!network.IsServer||reader.Length-reader.Position!=1||
                !pawns.TryGetValue(sender,out var pawn))return;
            reader.ReadValueSafe(out byte pressed);
            if(pressed==1)stage.TryJump(pawn.slot);
        }
        void Awake(){stage=GetComponent<FactoryStage>();}
        public bool Transit(int slot)
        {
            foreach(var pawn in pawns.Values)
                if(pawn.slot==slot)return stage.Traverse(slot,ref pawn.position);
            return false;
        }
        void Update()
        {
            network = GetComponent<RelayBrowserSmoke>().Manager;
            if (network == null || !network.IsListening)
            {
                registered = false;onlineBots=null;humans=0;assigned=false;
                foreach (var p in pawns.Values) if (p.marker != null) Destroy(p.marker);
                pawns.Clear();
                return;
            }
            if (!registered)
            {
                network.CustomMessagingManager.RegisterNamedMessageHandler(InputMessage, ReceiveInput);
                network.CustomMessagingManager.RegisterNamedMessageHandler(StateMessage, ReceiveState);
                if(stage)network.CustomMessagingManager.RegisterNamedMessageHandler(JumpMessage,ReceiveJump);
                registered = true;
                sequence = 0;
            }
            if (network.IsServer) SynchronizeRoster();
            // Sample the key edge every frame, independently of the 20 Hz movement cadence.
            if(stage&&network.IsConnectedClient&&Application.isFocused&&Keyboard.current!=null&&
               (Keyboard.current.spaceKey.wasPressedThisFrame||Keyboard.current.jKey.wasPressedThisFrame)&&pawns.TryGetValue(network.LocalClientId,out var localPawn)){
                if(network.IsServer)stage.TryJump(localPawn.slot);
                else using(var jump=new FastBufferWriter(1,Allocator.Temp)){
                    jump.WriteValueSafe((byte)1);
                    network.CustomMessagingManager.SendNamedMessage(JumpMessage,NetworkManager.ServerClientId,jump,NetworkDelivery.ReliableSequenced);
                }
            }
            if (network.IsConnectedClient && Time.unscaledTime >= nextSend)
            {
                nextSend = Time.unscaledTime + .05f;
                var input = Vector2.zero;
                var keyboard = Keyboard.current;
                if (Application.isFocused && keyboard != null)
                    input = new Vector2((keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
                        (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0));
                if(stage) input=stage.Relative(FactoryStage.Pace(input));
                if (Time.unscaledTime < pulseUntil) input = pulseDirection;
                input = MovementSimulation.Sanitize(input);
                if (network.IsServer) AcceptInput(network.LocalClientId, ++sequence, input);
                else using (var writer = new FastBufferWriter(12, Allocator.Temp))
                {
                    writer.WriteValueSafe(++sequence); writer.WriteValueSafe(input);
                    network.CustomMessagingManager.SendNamedMessage(InputMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.UnreliableSequenced);
                }
            }
            if (network.IsServer)
            {
                // Never catch up an unbounded amount after a background browser pause.
                accumulator = Mathf.Min(accumulator + Time.unscaledDeltaTime, .1f);
                while (accumulator >= .05f)
                {
                    accumulator -= .05f;
                    if(stage&&stage.state!=null){
                        foreach(var p in pawns.Values)stage.state.players[p.slot].position=p.position;
                        collision.Begin(stage.state);
                    }
                    foreach (var p in pawns.Values)
                    {
                        if(p.id>=FirstBot)continue;
                        var input = Time.unscaledTime - p.lastInput <= .25f ? p.input : Vector2.zero;
                        p.position = stage ? stage.JumpStep(p.slot,p.position,input,roster[p.slot].moveSpeed*MovementFactor(p.slot),.05f) : MovementSimulation.Step(p.position, input, roster[p.slot].moveSpeed*(MovementFactor==null?1:MovementFactor(p.slot)), .05f);
                    }
                    if(stage&&stage.state!=null){
                        foreach(var p in pawns.Values)stage.state.players[p.slot].position=p.position;
                        if(onlineBots!=null&&stage.state.Running)
                            onlineBots.Tick(0,.05f,humans);
                        collision.Resolve(stage.state,stage);
                        foreach(var p in pawns.Values)p.position=stage.state.players[p.slot].position;
                    }
                    BroadcastState();
                }
            }
            foreach (var p in pawns.Values) if(stage)stage.Present(p.slot,p.position);else p.marker.transform.position = p.position;
            if (Time.unscaledTime >= nextDiagnostic && pawns.Count > 0)
            {
                nextDiagnostic = Time.unscaledTime + 5;
                Debug.Log("MOVE_STATE players=" + pawns.Count + " killers=" + pawns.Values.Count(p=>p.slot==0) + " " +
                    string.Join(";", pawns.Values.OrderBy(p=>p.id).Select(p=>p.id+":"+p.position.x.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+","+p.position.z.ToString("F2",System.Globalization.CultureInfo.InvariantCulture))));
            }
        }
        void SynchronizeRoster()
        {
            foreach (var id in pawns.Keys.Where(id=>id<FirstBot&&!network.ConnectedClientsIds.Contains(id)).ToArray())
            { Destroy(pawns[id].marker); pawns.Remove(id); }
            foreach (var id in network.ConnectedClientsIds)
            {
                if (pawns.ContainsKey(id)) continue;
                int slot = PlayerSlotAllocation.Choose(network.IsHost, id == NetworkManager.ServerClientId, pawns.Values.Select(p=>p.slot));
                var room=GetComponent<RelayBrowserSmoke>();
                if(stage)slot=room.Seat(id,slot);
                if (slot < 0) continue;
                if(stage){stage.HideCast();stage.Equip(slot,slot);}
                AddPawn(id, slot, stage?stage.spawns[slot]:new Vector3(-6 + slot*3,1,0));
                Debug.Log("MOVE_ROLE client="+id+" character="+roster[slot].characterId+" role="+roster[slot].role);
            }
        }
        void AddPawn(ulong id, int slot, Vector3 position)
        {
            if(stage){pawns.Add(id,new Pawn{id=id,slot=slot,position=position,marker=stage.Spawn(slot,position)});return;}
            var marker = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            marker.name = "Diagnostic " + roster[slot].characterId + " " + id;
            Destroy(marker.GetComponent<Collider>());
            marker.GetComponent<Renderer>().sharedMaterial = markerMaterial;
            pawns.Add(id,new Pawn { id=id,slot=slot,position=position,marker=marker });
        }
        void ReceiveInput(ulong sender, FastBufferReader reader)
        {
            if (!network.IsServer || reader.Length - reader.Position != 12) return;
            reader.ReadValueSafe(out uint seq); reader.ReadValueSafe(out Vector2 input);
            AcceptInput(sender, seq, input);
        }
        void AcceptInput(ulong sender, uint seq, Vector2 input)
        {
            Pawn p;
            if (!pawns.TryGetValue(sender,out p) || seq <= p.sequence) return;
            p.sequence = seq; p.input = MovementSimulation.Sanitize(input); p.lastInput = Time.unscaledTime;
        }
        void BroadcastState()
        {
            using (var writer = new FastBufferWriter(256, Allocator.Temp))
            {
                writer.WriteValueSafe(assigned?-pawns.Count:pawns.Count);
                foreach(var p in pawns.Values){
                    // Low three bits = slot, next three = character, then jump time.
                    int packed=stage?p.slot|(stage.picks[p.slot]<<3)|(stage.JumpMillis(p.slot)<<6):p.slot;
                    writer.WriteValueSafe(p.id);writer.WriteValueSafe(packed);writer.WriteValueSafe(p.position);
                }
                foreach(var id in network.ConnectedClientsIds)
                    if(id != network.LocalClientId) network.CustomMessagingManager.SendNamedMessage(StateMessage,id,writer,NetworkDelivery.UnreliableSequenced);
            }
        }
        void ReceiveState(ulong sender, FastBufferReader reader)
        {
            if(network.IsServer || sender != NetworkManager.ServerClientId || reader.Length - reader.Position < 4) return;
            reader.ReadValueSafe(out int count);
            if(count<0&&count>=-5&&stage){
                count=-count;
                if(!assigned&&reader.Length-reader.Position==count*24){ClearLobbyPawns();assigned=true;}
            }else if(assigned)return;
            if(count < 1 || count > 5 || reader.Length - reader.Position != count*24) return;
            var seen = new HashSet<ulong>();
            for(int i=0;i<count;i++)
            {
                reader.ReadValueSafe(out ulong id); reader.ReadValueSafe(out int slot); reader.ReadValueSafe(out Vector3 position);
                int jumpMillis=stage?slot>>6:0;
                if(jumpMillis<0||jumpMillis>FactoryStage.AirMillis)return;
                int choice=(slot>>3)&7;
                if(stage)slot&=7;
                if(stage&&(choice<0||choice>7||stage.Hunter(choice)!=(slot==0)))return;
                if(slot < 0 || slot >= roster.Length || !MovementSimulation.IsFinite(position.x) || !MovementSimulation.IsFinite(position.z)) return;
                seen.Add(id);
                if(!pawns.ContainsKey(id)){
                    if(stage){
                        stage.HideCast();stage.Equip(slot,choice);
                        if(assigned)Debug.Log("ROOM_DRAW id="+id+" slot="+slot+" pick="+choice);
                    }
                    AddPawn(id,slot,position);
                }
                if(stage)stage.SyncJump(slot,jumpMillis);
                pawns[id].position=position;
                if(stage&&stage.state!=null)stage.state.players[slot].position=position;
            }
            foreach(var id in pawns.Keys.Where(id=>!seen.Contains(id)).ToArray()) { Destroy(pawns[id].marker); pawns.Remove(id); }
            if(++snapshotCount==1) Debug.Log("MOVE_SNAPSHOT_RECEIVED players="+count);
        }
        void OnGUI()
        {
            if(stage||network==null || !network.IsConnectedClient) return;
            GUILayout.BeginArea(new Rect(30,390,700,230),GUI.skin.box);
            GUILayout.Label("MOVEMENT PROTOTYPE / WASD / host-authoritative / diagnostic capsules");
            GUILayout.Label("Players: "+pawns.Count+"/5. First player = Woody; survivors auto-assigned for this test.");
            Pawn local;
            if(pawns.TryGetValue(network.LocalClientId,out local))
                GUILayout.Label("You: "+roster[local.slot].characterId+" | Position: "+local.position.ToString("F2"));
            if(GUILayout.Button("Test movement: +X for 1 second")) { pulseDirection=Vector2.right;pulseUntil=Time.unscaledTime+1; Debug.Log("MOVE_TEST_PULSE client="+network.LocalClientId); }
            if(MovementFactor!=null)
            {
                GUILayout.BeginHorizontal();
                PulseButton("West",Vector2.left,1);PulseButton("East",Vector2.right,1);PulseButton("North",Vector2.up,1);PulseButton("South",Vector2.down,1);
                GUILayout.EndHorizontal();GUILayout.BeginHorizontal();
                PulseButton("West .25s",Vector2.left,.25f);PulseButton("East .25s",Vector2.right,.25f);PulseButton("North .25s",Vector2.up,.25f);PulseButton("South .25s",Vector2.down,.25f);
                GUILayout.EndHorizontal();
            }
            if(MovementFactor==null) GUILayout.Label("Movement diagnostic only; no combat/objectives.");
            GUILayout.EndArea();
        }
        void PulseButton(string label,Vector2 direction,float seconds){if(GUILayout.Button(label)){pulseDirection=direction;pulseUntil=Time.unscaledTime+seconds;}}
    }
}
