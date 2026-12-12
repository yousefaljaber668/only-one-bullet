using System;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace OneBullet
{
    // Separate connectivity probe, not a gameplay lobby. No credentials are logged.
    public sealed class RelayBrowserSmoke : MonoBehaviour
    {
        NetworkManager manager;
        public NetworkManager Manager => manager;
        public bool requireNativeServer;
        public Func<bool> CanJoin;
        bool dedicated;
        public string RoomCode=>code;
        public bool SeatsReady=>seats.Count==manager.ConnectedClientsIds.Count;
        public bool CanStart(int slot)=>manager.IsHost
            ? seats.TryGetValue(NetworkManager.ServerClientId,out int owner)&&owner==slot
            : manager.IsServer&&slot==0;
        UnityTransport transport;
        string status = "Ready", code = "";
        bool busy, manual;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        System.Collections.IEnumerator MeasureIntroMix(){
            var buffer=new float[2048];
            float start=Time.realtimeSinceStartup;
            for(int i=0;i<12;i++){
                float peak=0;
                while(Time.realtimeSinceStartup-start<(i+1)*.4f){
                    AudioListener.GetOutputData(buffer,0);
                    foreach(float v in buffer)peak=Mathf.Max(peak,Mathf.Abs(v));
                    yield return null;
                }
                Debug.Log("MIX_CHECK "+i+" peak="+peak);
            }
        }
#endif
        readonly System.Collections.Generic.Dictionary<ulong,int> seats=new System.Collections.Generic.Dictionary<ulong,int>();
        public int Seat(ulong id,int fallback)=>seats.TryGetValue(id,out int slot)?slot:fallback;
        // Lobby seats are placeholders. Never accept a role or character from a client.
        bool Reserve(ulong id){
            if(!GetComponent<FactoryStage>())return true;
            for(int i=0;i<5;i++){
                if(seats.ContainsValue(i))continue;
                seats[id]=i;return true;
            }
            return false;
        }
        int sent, received;
        float nextPing;
        async void Start()
        {
            Application.runInBackground = true;
#if UNITY_WEBGL && !UNITY_EDITOR
            Debug.Log("WEB_GRAPHICS quality=" + QualitySettings.names[QualitySettings.GetQualityLevel()] + " pipeline=" + UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline + " api=" + SystemInfo.graphicsDeviceType);
            if(!GetComponent<FactoryStage>()) foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (Renderer renderer in root.GetComponentsInChildren(typeof(Renderer), true))
                    Debug.Log("WEB_RENDERER " + renderer.name + " enabled=" + renderer.enabled + " active=" + renderer.gameObject.activeInHierarchy + " material=" + renderer.sharedMaterial + " shader=" + (renderer.sharedMaterial == null ? "none" : renderer.sharedMaterial.shader.name + " supported=" + renderer.sharedMaterial.shader.isSupported + " passes=" + renderer.sharedMaterial.passCount));
#endif
#if !UNITY_WEBGL || UNITY_EDITOR
            dedicated = Array.IndexOf(Environment.GetCommandLineArgs(), "--onebullet-server") >= 0;
#endif
            if (dedicated) Application.targetFrameRate = 60;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if(!dedicated && Array.IndexOf(Environment.GetCommandLineArgs(),"--cast-test")>=0)StartCoroutine(CastTest());
#endif
            manager = gameObject.AddComponent<NetworkManager>();
            transport = gameObject.AddComponent<UnityTransport>();
            manager.NetworkConfig = new NetworkConfig {
                NetworkTransport = transport, EnableSceneManagement = false,
                ConnectionApproval = true, TickRate = 20, ProtocolVersion = (ushort)(GetComponent<FactoryStage>()?19:0)
            };
            manager.ConnectionApprovalCallback = (request, response) => {
                response.Approved = manager.ConnectedClientsIds.Count < 5 && (CanJoin == null || CanJoin()) && Reserve(request.ClientNetworkId);
                response.CreatePlayerObject = false;
                response.Pending = false;
                response.Reason = response.Approved ? "" : "Room full or round in progress";
            };
            manager.OnClientConnectedCallback += id => {
                status = manager.IsHost ? "Host connected players: " + manager.ConnectedClientsIds.Count : "Connected to Relay host";
                Debug.Log("ROOM_CONNECTED " + (manager.IsHost ? "host" : "client") + " local=" + manager.LocalClientId);
            };
            manager.OnClientDisconnectCallback += id => {
                seats.Remove(id);
                status = manager.IsHost ? "Player left" : "Disconnected. Check code or room capacity.";
                Debug.Log("ROOM_DISCONNECTED local=" + manager.LocalClientId);
            };
            #if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            var args=Environment.GetCommandLineArgs();
            int create=Array.IndexOf(args,"--cast-create");
            if(!dedicated&&create>=0&&create+2<args.Length){
                manual=true;Application.targetFrameRate=25;
                GetComponent<FactoryStage>().choice=int.Parse(args[create+1]);
                await Connect(true);return;
            }
            int join=Array.IndexOf(args,"--cast-join");
            if(!dedicated&&join>=0&&join+2<args.Length&&int.TryParse(args[join+2],out int pick)&&pick>=0&&pick<8){
                Application.runInBackground=true;
                Application.targetFrameRate=20;
                GetComponent<FactoryStage>().choice=pick;
                manual=true;code=args[join+1];
                await Connect(false);return;
            }
#endif
            string auto = Query("auto");
            if (dedicated || auto == "host") await Connect(true);
            else if (auto == "join") { code = Query("code"); await Connect(false); }
        }
        static string Query(string key)
        {
            Uri uri;
            if (!Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out uri)) return "";
            foreach (var item in uri.Query.TrimStart('?').Split('&'))
            {
                var pair = item.Split(new[] { '=' }, 2);
                if (pair.Length == 2 && pair[0] == key) return Uri.UnescapeDataString(pair[1]);
            }
            return "";
        }
        async Task Connect(bool host)
        {
            if (busy || manager.IsListening) return;
            if (host && requireNativeServer && !dedicated && !GetComponent<FactoryStage>()) { status = "Join the code from the native server; browser hosting is disabled for this scene."; return; }
            if (!host && string.IsNullOrWhiteSpace(code)) { status = "Enter room code"; return; }
            busy = true;
            seats.Clear();
            code=host?"":code.Trim().ToUpperInvariant();

            try
            {
                status = "Signing in anonymously...";
                if (UnityServices.State != ServicesInitializationState.Initialized)
                    await UnityServices.InitializeAsync(new InitializationOptions().SetProfile("smoke" + Guid.NewGuid().ToString("N").Substring(0, 24)));
                if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
                transport.UseWebSockets = true;
                if (host)
                {
                    // Explicit region avoids browser UDP quality-of-service probes.
                    var allocation = await RelayService.Instance.CreateAllocationAsync(dedicated ? 5 : 4, "europe-west4");
                    transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "wss"));
                    code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                    if (!(dedicated ? manager.StartServer() : manager.StartHost())) throw new InvalidOperationException("Host start failed");
                    status = (dedicated ? "Native server room: " : "Host room: ") + code;
                    Debug.Log("ROOM_CODE " + code + " protocol=wss capacity=5");
                }
                else
                {
                    var allocation = await RelayService.Instance.JoinAllocationAsync(code.Trim().ToUpperInvariant());
                    transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "wss"));

                    if (!manager.StartClient()) throw new InvalidOperationException("Client start failed");
                    status = "Connecting through WSS...";
                }
                manager.CustomMessagingManager.RegisterNamedMessageHandler("probe", (sender, reader) => {
                    if (!manager.IsServer || reader.Length - reader.Position != 4) return;
                    reader.ReadValueSafe(out int sequence);
                    received++;
                    if (manager.IsServer)
                    {
                        using (var writer = new FastBufferWriter(4, Allocator.Temp))
                        {
                            writer.WriteValueSafe(sequence);
                            manager.CustomMessagingManager.SendNamedMessage("ack", sender, writer, NetworkDelivery.ReliableSequenced);
                        }
                    }
                    if (received <= 3) Debug.Log("ROOM_PROBE_RX seq=" + sequence);
                });
                manager.CustomMessagingManager.RegisterNamedMessageHandler("ack", (sender, reader) => {
                    if (manager.IsServer || sender != NetworkManager.ServerClientId || reader.Length - reader.Position != 4) return;
                    reader.ReadValueSafe(out int sequence);
                    received++;
                    if (received <= 3) Debug.Log("ROOM_ACK_RX seq=" + sequence);
                });
            }
            catch (Exception e)
            {
                status = "Connection failed: " + e.Message;
                Debug.LogError("ROOM_FAILURE " + e.GetType().Name + ": " + e.Message);
                if (manager.IsListening) manager.Shutdown();
            }
            finally { busy = false; }
        }
        void Update()
        {
            #if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if(manager!=null&&manager.IsHost&&Application.isBatchMode){
                var args=Environment.GetCommandLineArgs();
                int i=Array.IndexOf(args,"--cast-create");
                if(i>=0&&manager.ConnectedClientsIds.Count>=int.Parse(args[i+2])&&Time.unscaledTime>=nextPing){
                    nextPing=Time.unscaledTime+2;
                    GetComponent<OnlineCombatController>().TestRoomStart();
                }
            }
#endif
            if (manager == null || manager.IsHost || !manager.IsConnectedClient || Time.unscaledTime < nextPing) return;
            nextPing = Time.unscaledTime + 2;
            using (var writer = new FastBufferWriter(4, Allocator.Temp))
            {
                writer.WriteValueSafe(++sent);
                manager.CustomMessagingManager.SendNamedMessage("probe", NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }
        #if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        System.Collections.IEnumerator CastTest(){
            var stage=GetComponent<FactoryStage>();
            if(!stage)yield break;
            Application.runInBackground=true;
            var folder=System.IO.Path.Combine(Application.dataPath,"..","Playtest");
            System.IO.Directory.CreateDirectory(folder);
            StartCoroutine(MeasureIntroMix());
            yield return new WaitForSecondsRealtime(.79f);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"IntroProp.png"));
            yield return new WaitForSecondsRealtime(.43f);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Motion.png"));
            yield return new WaitForSecondsRealtime(1.63f);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Opening.png"));
            yield return new WaitForSecondsRealtime(3.6f);
            foreach(int id in new[]{0,1,2,3,4,5,6,7}){
                stage.choice=id;
                yield return new WaitForSeconds(1.35f);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Cast"+id+".png"));
                yield return new WaitForSeconds(.2f);
            }
            stage.minutes=10;stage.choice=5;stage.Rehearse();
            for(int i=0;i<55;i++){
                yield return new WaitForSeconds(1);
                if(i==6){
                    var ui=GetComponent<OnlineCombatController>();ui.TestMap(true);
                    yield return new WaitForSeconds(.25f);
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"TeamMap.png"));
                    yield return new WaitForSeconds(.25f);ui.TestMap(false);
                }
                if(i==7){
                    var keyboard=UnityEngine.InputSystem.Keyboard.current;
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.Space));
                    yield return null;
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    yield return new WaitForSeconds(.37f);
                    bool jumped=stage.JumpHeight(stage.actor)>.1f;
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Jump.png"));
                    Debug.Log("JUMP_CHECK "+jumped+" lift="+stage.JumpHeight(stage.actor)+" shots="+stage.state.shots);
                }
                if(i==9&&stage.actor>0){
                    var test=stage.state;
                    test.players[stage.actor].position=stage.supplies[3]+Vector3.back*1.55f;
                    stage.LookAtTestChest();
                }
                if(i==11&&stage.actor>0)Debug.Log("CHEST_CHECK "+stage.state.Collect(stage.actor,3,stage.supplies));
                if(i==11){
                    yield return new WaitForSeconds(.58f);
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Loot.png"));
                }
                if(i==13){
                    stage.actor=0;var sim=stage.state;
                    sim.players[0].position=new Vector3(17,1,-26);
                    sim.players[1].position=new Vector3(17,1,-24.4f);
                    sim.players[1].health=25;sim.players[1].down=false;
                    bool ok=sim.Punch(Vector2.up);
                    Debug.Log("PUNCH_CHECK "+ok+" down="+sim.players[1].down+" magnet="+sim.Magnet);
                    yield return null;stage.FaceTestTarget();
                    yield return new WaitForSeconds(.19f);
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Punch.png"));
                }
                if(i==14){
                    var test=stage.state;
                    stage.actor=0;
                    test.players[0].position=new Vector3(17,1,-26);
                    test.players[1].position=new Vector3(12,1,-26);
                    test.players[2].position=new Vector3(17,1,-22.8f);
                    test.players[2].down=false;test.players[2].health=90;
                    test.bullet=BulletLocation.Loaded;test.bodySlot=-1;
                    Debug.Log("MARK_CHECK "+test.Fire(Vector2.up)+" target="+test.bodySlot+" magnet="+test.Magnet);
                    yield return null;
                    stage.FaceTestTarget();
                    yield return new WaitForSeconds(.96f);
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Marked.png"));
                }
                if(i==16){
                    var kb=UnityEngine.InputSystem.Keyboard.current;
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.E));
                    yield return null;
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb,new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    yield return new WaitForSeconds(.7f);
                    Debug.Log("E_CHECK "+stage.state.bullet);
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Returning.png"));
                }
                if(i==19){
                    stage.state.bodySlot=-1;
                    stage.state.bullet=BulletLocation.Ground;
                    stage.state.bulletPosition=stage.state.players[0].position+Vector3.forward*2;
                    yield return new WaitForSeconds(.25f);
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Ground.png"));
                }
                if(i==20){
                    var test=stage.state;
                    stage.actor=0;
                    for(int j=1;j<5;j++){
                        test.players[j].down=j!=4;
                        test.players[j].health=j==4?25:0;
                        test.players[j].bleed=36;
                    }
                    test.players[0].position=new Vector3(17,1,-26);
                    test.players[4].position=test.players[0].position+1.45f*Vector3.forward;
                    test.Punch(Vector2.up);
                    Debug.Log("WIPE_CHECK "+test.phase+" remaining="+test.clock+" standing="+test.StandingSurvivors);
                    yield return new WaitForSeconds(.75f);
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Wipe.png"));
                    yield return new WaitForSeconds(.5f);
                    stage.actor=2;stage.state.phase=MatchPhase.SurvivorsWin;
                    yield return new WaitForSeconds(.7f);
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Survivors.png"));
                    yield return new WaitForSeconds(.5f);
                    stage.state.phase=MatchPhase.KillerWin;
                    yield return new WaitForSeconds(1.7f);
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Defeat.png"));
                    yield return new WaitForSeconds(.5f);
                    stage.actor=0;
                    yield return new WaitForSeconds(.5f);
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Hunter.png"));
                    yield return new WaitForSeconds(.5f);
                    break;
                }
                if(i==25)stage.actor=2;
                if(i==29&&stage.state.Running){
                    var sim=stage.state;
                    stage.actor=2;
                    sim.players[2].position=new Vector3(17,1,-26);
                    stage.LookAtTestChest();
                    sim.players[3].position=new Vector3(17,1,-24.35f);
                    sim.players[3].down=true;sim.players[3].bleed=36;sim.players[3].health=0;
                    sim.DropCargo(3);
                    Debug.Log("REVIVE_CHECK "+sim.BeginRevive(2,3));
                }
                if(i==1||i==10||i==5||i==8||i==12||i==16||i==30||i==32||i==52)ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,"Chase"+i+".png"));
                var s=stage.state;
                Debug.Log("CAST_CHECK "+s.phase+" "+s.players[0].position+" shots="+s.shots+" hp="+s.players[4].health+" parts="+string.Join(",",s.partOwners));
            }
            Application.Quit();
        }
#endif
        void OnGUI()
        {
            var stage=GetComponent<FactoryStage>();
            if(stage){
                if(stage.practice||manager==null||manager.IsConnectedClient||dedicated)return;
                if(!manual&&stage.TitleFrame())return;
                stage.Preview();
                float scale=Mathf.Min(Screen.height/620f,Screen.width/1080f);
                var old=GUI.matrix;
                GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
                float x=Screen.width/scale*.062f,y=Screen.height/scale*.5f-283;
                var white=new Color(.94f,.95f,.95f);
                var teal=new Color(.33f,.93f,.82f);
                var muted=new Color(.62f,.72f,.76f);
                var hot=new Color(1,.41f,.24f);
                var accent=stage.Hunter(stage.choice)?hot:teal;
                void Panel(float dx,float dy,float w,float h,Color color){
                    GUI.color=color;GUI.DrawTexture(new Rect(x+dx,y+dy,w,h),Texture2D.whiteTexture);GUI.color=Color.white;
                }
                void Label(float dx,float dy,string value,int size,Color color,bool bold=false){
                    var t=new GUIStyle(GUI.skin.label){fontSize=size,fontStyle=bold?FontStyle.Bold:FontStyle.Normal};
                    t.normal.textColor=color;
                    GUI.Label(new Rect(x+dx,y+dy,420,size*1.55f+7),value,t);
                }
                bool Button(float dx,float dy,float w,float h,string value,bool chosen=false){
                    var rect=new Rect(x+dx,y+dy,w,h);
                    bool hover=GUI.enabled&&rect.Contains(Event.current.mousePosition);
                    Panel(dx,dy,w,h,chosen?(hover?Color.white:accent):hover?new Color(.19f,.27f,.31f):new Color(.09f,.14f,.17f));
                    var st=new GUIStyle(GUI.skin.label){fontSize=h>40?15:12,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter};
                    st.normal.textColor=chosen?Color.black:white;
                    GUI.Label(rect,value,st);
                    return GUI.Button(rect,"",GUIStyle.none);
                }
                Panel(0,0,426,566,new Color(.016f,.035f,.049f,.96f));
                Panel(26,22,32,3,accent);
                Label(66,12,"By Team 404 Errors",13,accent,true);
                Label(21,36,"Only One Bullet",46,white,true);
                Label(25,109,"SOLO ONLY    /    SELECT A HUNTER",12,muted,true);
                GUI.enabled=!busy&&!manager.IsListening;
                void Row(int[] ids,float top){
                    float w=380f/ids.Length;
                    for(int j=0;j<ids.Length;j++){
                        int id=ids[j];
                        if(Button(26+j*w,top,w-6,34,stage.bios[id].characterId.ToUpper(),stage.choice==id)){
                            stage.choice=id;stage.Preview();
                        }
                    }
                }
                Row(new[]{0,6,7},137);
                Label(25,180,"SOLO ONLY    /    OR JOIN THE SURVIVORS",12,muted,true);
                Row(new[]{1,2,3,4,5},207);
                var bio=stage.bios[stage.choice];
                string[] roles={"HUNTER","FIGHTER","HACKER","MEDIC","HEAVY","RUNNER","MUTANT","BEAST"};
                Label(25,250,roles[stage.choice]+"     /     "+bio.maxHealth+" HP     /     "+bio.moveSpeed+" m/s",14,accent,true);
                Label(25,276,stage.Hunter(stage.choice)?"Stop three escapes. Recover your only shot.":"Carry the flame. Light both braziers. Get three out.",14,white);
                Label(25,308,"ROUND   /   MIN",12,muted,true);
                int[] choices={3,5,10,15};
                for(int j=0;j<choices.Length;j++)
                    if(Button(136+j*67,305,62,34,choices[j].ToString(),stage.minutes==choices[j]))stage.minutes=choices[j];
                Label(25,341,"ONLINE    /    Random roles and characters    /    Host sets time",11,muted);
                if(Button(26,371,177,48,"PLAY SOLO",true))stage.Rehearse();
                if(Button(211,371,189,48,"CREATE ROOM")){manual=true;_=Connect(true);}
                Panel(26,438,374,1,new Color(.21f,.27f,.30f));
                Label(25,446,"PRIVATE ROOM    /    3 - 5 PLAYERS    /    RANDOM ROLES",11,muted,true);
                code=GUI.TextField(new Rect(x+26,y+473,145,34),code,6,new GUIStyle(GUI.skin.textField){fontSize=16,alignment=TextAnchor.MiddleCenter});
                GUI.enabled=GUI.enabled&&System.Text.RegularExpressions.Regex.IsMatch(code.Trim(),"^[A-Za-z0-9]{6}$");
                if(Button(178,473,222,34,"JOIN ROOM")){manual=true;_=Connect(false);}
                GUI.enabled=true;
                if(manager.IsListening){if(Button(26,516,374,30,"CANCEL"))manager.Shutdown();}
                else Label(25,520,status=="Ready"?"F8  Replay intro    F11  Fullscreen    M  Map    N  Sound":status,12,muted);
                GUI.matrix=old;
                return;
            }
            GUILayout.BeginArea(new Rect(30, 30, 700, 350), GUI.skin.box);
            GUILayout.Label("ONE BULLET - INTERNET CONNECTIVITY TEST");
            GUILayout.Label(requireNativeServer ? "Native server / five browser players / keep server running" : "Diagnostic room only / WSS / max 5 / host loss ends room");
            GUILayout.Label(status);
            GUILayout.Label("Code: " + code + " | Sent: " + sent + " | Received: " + received);
            GUI.enabled = !busy && manager != null && !manager.IsListening;
            code = GUILayout.TextField(code, 12);
            if (!requireNativeServer && GUILayout.Button("Create room")) _ = Connect(true);
            if (GUILayout.Button("Join by code")) _ = Connect(false);
            GUI.enabled = manager != null && manager.IsListening;
            if (GUILayout.Button("Leave")) { manager.Shutdown(); status = "Left room"; }
            GUI.enabled = true;
            GUILayout.EndArea();
        }
        void OnDestroy() { if (manager != null && manager.IsListening) manager.Shutdown(); }
    }
}
