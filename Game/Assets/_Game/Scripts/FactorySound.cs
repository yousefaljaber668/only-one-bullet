using UnityEngine;
using UnityEngine.InputSystem;

namespace OneBullet
{
    // Events come from replicated match state, never from an unconfirmed action key.
    public sealed class FactorySound : MonoBehaviour
    {
        public AudioClip[] clips;
        enum Cue { RunA, RunB, RunC, RunD, Fall, Shot, Metal, Swing, Engine, Crash, Air, Creak, Pickup, Confirm, Tick, Gate }
        AudioSource bed, bus;
        VoidEventChannelSO recovered;
        int lastKits;
        void OnDestroy(){if(recovered)Destroy(recovered);}
        readonly AudioSource[] voice=new AudioSource[5];
        readonly float[] stride=new float[5];
        readonly int[] step=new int[5];
        readonly bool[] dead=new bool[5];
        MatchSimulation tracked;
        bool muted, power, opened, inserted;
        bool pendingBed;
        float noticeUntil;
        void OnGUI()
        {
            if(!bus||Time.unscaledTime>=noticeUntil)return;
            GUI.Box(new Rect(Screen.width/2-74,Screen.height-96,148,28),muted?"SOUND OFF":"SOUND ON");
        }
        int shots, second, installed;
        float creak;
        BulletLocation bullet;
        public int Events {get;private set;}
        void Awake()
        {
            if(Application.isBatchMode||!Camera.main)return;
            if(!Camera.main.GetComponent<AudioListener>())Camera.main.gameObject.AddComponent<AudioListener>();
            foreach(var clip in clips)if(clip.loadState==AudioDataLoadState.Unloaded)clip.LoadAudioData();
            recovered=ScriptableObject.CreateInstance<VoidEventChannelSO>();
            recovered.OnEventRaised+=()=>Play(Cue.Pickup,.55f);
            bed=gameObject.AddComponent<AudioSource>();
            bed.playOnAwake=false;bed.loop=true;bed.volume=.21f;bed.clip=clips[(int)Cue.Air];
            bus=gameObject.AddComponent<AudioSource>();bus.playOnAwake=false;
        }
        AudioSource announcer;
        AudioClip titleTake;
        public void PrepareTitle(){
            if(!bus)return;
            titleTake=Resources.Load<AudioClip>("TitleVoice");
            if(titleTake)titleTake.LoadAudioData();
        }
        public void TitleImpact(){
            Play(Cue.Shot,.94f);
        }
        public bool TitleReady=>!titleTake||titleTake.loadState!=AudioDataLoadState.Loading;
        public void PauseTitle(bool pause){
            if(!announcer||announcer.clip!=titleTake)return;
            if(pause)announcer.Pause();else announcer.UnPause();
        }
        public void Announce(string id){
            if(!bus)return;
            if(!announcer){
                announcer=gameObject.AddComponent<AudioSource>();
                announcer.playOnAwake=false;
            }
            announcer.Stop();
            announcer.mute=muted;
            announcer.spatialBlend=0;
            announcer.priority=0;
            announcer.clip=id=="TitleVoice"&&titleTake?titleTake:Resources.Load<AudioClip>(id);
            if(!announcer.clip){Debug.LogError("Missing "+id);return;}
            announcer.Play();
            if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"--cast-test")>=0)
                Debug.Log("VOICE_CHECK "+id+" playing="+announcer.isPlaying);
        }
        public void StopAnnouncement(){if(announcer)announcer.Stop();}
        public void Bind(int slot,GameObject root)
        {
            if(!bus)return;
            var v=voice[slot]=root.AddComponent<AudioSource>();
            v.playOnAwake=false;v.spatialBlend=.84f;v.minDistance=3.5f;v.maxDistance=19;
            v.rolloffMode=AudioRolloffMode.Linear;v.dopplerLevel=0;v.mute=muted;
            stride[slot]=0;dead[slot]=false;
        }
        void Play(Cue cue,float volume,int slot=-1)
        {
            var source=slot<0?bus:voice[slot];
            if(!source||muted||clips[(int)cue].loadState!=AudioDataLoadState.Loaded)return;
            if(Events<4)Debug.Log("FACTORY_AUDIO "+cue+" loaded");
            source.PlayOneShot(clips[(int)cue],volume);
            Events++;
        }
        public void Motion(int slot,Vector3 delta,bool walking,bool down,bool hit,bool rose,bool pickup,bool eliminated)
        {
            if(!bus||!voice[slot])return;
            if(eliminated&&!dead[slot]){Play(Cue.Crash,.8f,slot);Play(Cue.Fall,.95f,slot);}
            dead[slot]=eliminated;
            if(eliminated)return;
            if(hit){
                Play(Cue.Swing,.6f,slot);
                Play(down?Cue.Fall:Cue.Crash,.8f,slot);
            }
            if(rose)Play(Cue.Confirm,.55f,slot);
            if(pickup)Play(Cue.Pickup,.62f,slot);
            if(delta.sqrMagnitude>9||delta.sqrMagnitude<.000001f)return;
            stride[slot]+=delta.magnitude;
            float length=down ? .93f:walking?1.1f:1.65f;
            if(stride[slot]<length)return;
            stride[slot]%=length;
            Play((Cue)((slot+step[slot]++)%4),down ? .12f:walking ? .23f:slot==0 ? .62f:.46f,slot);
        }
        void Update()
        {
            if(!bus)return;
            if(Keyboard.current!=null&&Keyboard.current.nKey.wasPressedThisFrame){
                noticeUntil=Time.unscaledTime+1.4f;muted=!muted;bed.mute=bus.mute=muted;
                if(announcer)announcer.mute=muted;
                foreach(var source in voice)if(source)source.mute=muted;
            }
        }
        public void Sync(MatchSimulation s)
        {
            if(!bus)return;
            if(s==null||!s.Running){
                if(bed.isPlaying)bed.Stop();
                tracked=null;return;
            }
            if(s.claimed!=lastKits&&tracked==s)recovered.RaiseEvent();
            lastKits=s.claimed;
            int parts=0;
            foreach(int owner in s.partOwners)if(owner==-2)parts++;
            int now=Mathf.CeilToInt(s.clock);
            if(tracked!=s){
                tracked=s;pendingBed=true;creak=Time.time+7;
            }else{
                if(s.shots>shots)Play(Cue.Shot,.88f,0);
                if(s.bullet!=bullet&&s.bullet==BulletLocation.Recovering)Play(Cue.Metal,.55f,0);
                if(s.bullet!=bullet&&s.bullet==BulletLocation.Loaded)Play(Cue.Pickup,.6f,0);
                if(!power&&s.circuitSolved)Play(Cue.Engine,.6f);
                if(parts>installed||(!inserted&&s.cardInserted))Play(Cue.Confirm,.58f);
                if(!opened&&s.gateOpening)Play(Cue.Gate,.82f);
                if(now!=second&&now<=10&&now>0)Play(Cue.Tick,.42f);
                if(Time.time>=creak){Play(Cue.Creak,.25f);creak=Time.time+Random.Range(14f,29f);}
            }
            if(pendingBed&&bed.clip.loadState==AudioDataLoadState.Loaded){
                bed.Play();
                pendingBed=false;
                Debug.Log("FACTORY_AUDIO factory ambience started");
            }
            shots=s.shots;power=s.circuitSolved;opened=s.gateOpening;inserted=s.cardInserted;
            installed=parts;second=now;bullet=s.bullet;
        }
    }
}
