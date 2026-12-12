using UnityEngine;
using UnityEngine.InputSystem;

namespace OneBullet
{
    public sealed partial class FactoryStage
    {
        bool titleDone;
        float titleTime;
        GameObject titleRig;
        Transform hero, prop;
        Vector3 titleScale;
        bool spoken, introImpact;
        void OnApplicationFocus(bool focused){
            if(titleRig&&sound&&spoken)sound.PauseTitle(!focused);
        }
        Light edge;
        Quaternion axis;
        CameraClearFlags savedFlags;
        Color savedBackground;

        static float EaseTitle(float t,float start,float finish)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,finish,t));
        void StartTitle(){
            titleTime=0;spoken=introImpact=false;
            if(sound)sound.PrepareTitle();
            titleRig=new GameObject("Opening credits");
            titleRig.transform.position=new Vector3(0,120,0);
            hero=Instantiate(roundModel,titleRig.transform).transform;
            hero.localRotation=Quaternion.identity;
            hero.localPosition=Vector3.zero;
            var rs=hero.GetComponentsInChildren<Renderer>();
            var b=rs[0].bounds;
            foreach(var r in rs)b.Encapsulate(r.bounds);
            var s=b.size;
            axis=Quaternion.FromToRotation(s.x>s.y&&s.x>s.z?Vector3.right:s.y>s.z?Vector3.up:Vector3.forward,Vector3.right);
            titleScale=hero.localScale*1.42f/Mathf.Max(.001f,s.x,s.y,s.z);
            Light Lamp(string name,Color color,Vector3 pos,float intensity){
                var l=new GameObject(name).AddComponent<Light>();
                l.transform.SetParent(titleRig.transform,false);
                l.type=LightType.Point;l.transform.localPosition=pos;l.color=color;
                l.range=4;l.intensity=intensity;return l;
            }
            if(gear!=null&&gear.Length>0&&gear[0]){
                prop=Instantiate(gear[0],titleRig.transform).transform;
                prop.localScale*=.64f;
            }
            edge=Lamp("Amber sweep",new Color(1,.38f,.09f),Vector3.zero,6);
            Lamp("Cool rim",new Color(.32f,.65f,1),new Vector3(1.2f,.7f,-.8f),3.5f);
            savedFlags=cam.clearFlags;savedBackground=cam.backgroundColor;

            AnimateTitle();
        }
        void AnimateTitle(){
            float t=titleTime;
            cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.013f,.022f,.034f);
            cam.fieldOfView=38;
            cam.transform.SetPositionAndRotation(titleRig.transform.position+new Vector3(0,0,-3.5f),Quaternion.identity);
            float fly=EaseTitle(t,.88f,1.92f),exit=EaseTitle(t,4.16f,4.92f);
            float kick=EaseTitle(t,.88f,.96f)*(1-EaseTitle(t,.96f,1.24f));
            if(prop){
                prop.localPosition=new Vector3(.38f+1.4f*(1-EaseTitle(t,0,.68f))+3.55f*EaseTitle(t,.96f,1.8f)+.16f*kick,.14f,0);
                prop.localRotation=Quaternion.Euler(0,0,-5*kick);
            }
            if(t>=.88f&&!introImpact){introImpact=true;if(sound)sound.TitleImpact();}
            if(t>=1.44f&&!spoken){spoken=true;if(sound)sound.Announce("TitleVoice");}
            hero.gameObject.SetActive(t>=.88f);
            hero.localScale=titleScale*Mathf.Lerp(.105f,1f,fly);
            hero.localPosition=new Vector3(-1.06f*(1-fly)-exit*5,.306f+.124f*fly,-.35f*Mathf.Sin(fly*Mathf.PI));
            hero.localRotation=Quaternion.Euler(0,0,6*fly)*Quaternion.AngleAxis(130*t,Vector3.right)*axis;
            edge.intensity=6+kick*18;
            edge.transform.localPosition=new Vector3(Mathf.Lerp(-2,2,EaseTitle(t,.36f,3.7f)),1,-.75f);
        }
        void TickTitle(){
            var k=Keyboard.current;
            if(titleTime>.7f&&sound&&!sound.TitleReady)return;
            titleTime+=Mathf.Min(.065f,Time.unscaledDeltaTime);
            if(titleTime>=5.12f||state!=null||k!=null&&(k.escapeKey.wasPressedThisFrame||k.spaceKey.wasPressedThisFrame||k.enterKey.wasPressedThisFrame)){
                titleDone=true;if(sound)sound.StopAnnouncement();
                titleRig.SetActive(false);Destroy(titleRig);titleRig=null;
                cam.clearFlags=savedFlags;cam.backgroundColor=savedBackground;

                return;
            }
            AnimateTitle();
        }
        public bool TitleFrame(){
            if(titleDone&&state==null&&Keyboard.current!=null&&Keyboard.current.f8Key.wasPressedThisFrame)titleDone=false;
            if(titleDone||!cam||Application.isBatchMode||!roundModel)return false;
            if(!titleRig)StartTitle();
            float w=Screen.width,h=Screen.height,k=Mathf.Min(w/1280f,h/720f);
            float t=titleTime;
            var ink=new Color(1,.94f,.84f);var copper=new Color(1,.41f,.13f);
            float fade=1-EaseTitle(t,4.28f,4.85f);
            void Bar(float x,float y,float width,float height,Color c){
                GUI.color=c;GUI.DrawTexture(new Rect(x,y,width,height),Texture2D.whiteTexture);GUI.color=Color.white;
            }
            var face=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,fontSize=Mathf.Max(12,(int)(96*k)),alignment=TextAnchor.MiddleCenter,wordWrap=false,padding=new RectOffset()};
            float one=EaseTitle(t,1.01f,1.65f),two=EaseTitle(t,1.48f,2.04f);
            var a=new GUIContent("Only One");var b=new GUIContent("Bullet");
            float left=face.CalcSize(a).x,right=face.CalcSize(b).x;
            float x=(w-left-right-27*k)*.5f,y=h*.585f-70*k;
            face.normal.textColor=new Color(ink.r,ink.g,ink.b,one*fade);
            GUI.Label(new Rect(x-(1-one)*112*k,y,left+3,140*k),"Only One",face);
            face.normal.textColor=new Color(copper.r,copper.g,copper.b,two*fade);
            GUI.Label(new Rect(x+left+27*k+(1-two)*112*k,y,right+3,140*k),"Bullet",face);
            float credit=EaseTitle(t,1.58f,2.18f)*fade;
            var small=new GUIStyle(GUI.skin.label){fontSize=(int)(21*k),alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
            small.normal.textColor=new Color(1,.95f,.86f,credit);
            GUI.Label(new Rect(0,h*.735f-20*k,w,40*k),"By Team 404 Errors",small);
            var rule=new Color(1,.42f,.12f,credit);
            Bar(w/2-128*k-credit*108*k,h*.735f,108*k*credit,2*k,rule);
            Bar(w/2+128*k,h*.735f,108*k*credit,2*k,rule);
            small.fontSize=(int)(13*k);small.normal.textColor=new Color(.72f,.77f,.8f,.8f*fade);
            GUI.Label(new Rect(w-170*k,h-54*k,155*k,30*k),"SPACE   /   SKIP",small);
            Bar(0,0,w,h,new Color(0,0,0,Mathf.Max(1-EaseTitle(t,0,.42f),EaseTitle(t,4.50f,5.10f))));
            return true;
        }
    }
}