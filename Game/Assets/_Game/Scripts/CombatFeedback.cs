using UnityEngine;
namespace OneBullet
{
    public sealed partial class FactoryStage
    {
        readonly bool[] outPreviously=new bool[5], tinted=new bool[5];
        readonly Renderer[][] skins=new Renderer[5][];
        MaterialPropertyBlock damageBlock;
        void BindDamage(int i,GameObject model)
        {
            skins[i]=model.GetComponentsInChildren<Renderer>(true);
            outPreviously[i]=tinted[i]=false;
            damageBlock??=new MaterialPropertyBlock();
        }
        void PaintDamage(int i)
        {
            if(skins[i]==null)return;
            bool marked=state.bodySlot==i&&state.bullet!=BulletLocation.Loaded;
            float power=Mathf.Clamp01(1-(Time.time-hitAt[i])/.58f);
            if(marked)power=1;
            if(!tinted[i]&&power<=0)return;
            tinted[i]=power>0;
            foreach(var r in skins[i]){
                if(!r)continue;
                if(power==0){r.SetPropertyBlock(null);continue;}
                r.GetPropertyBlock(damageBlock);
                if(marked){
                    damageBlock.SetTexture("_BaseMap",Texture2D.whiteTexture);
                    damageBlock.SetColor("_BaseColor",new Color(6f+1.2f*Mathf.Sin(Time.time*7),.005f,.012f));
                }else{
                    if(tinted[i])damageBlock.Clear();
                    damageBlock.SetColor("_BaseColor",Color.Lerp(Color.white,new Color(4.7f,.024f,.035f),power));
                }
                r.SetPropertyBlock(damageBlock);
            }
        }
    }
    public sealed partial class OnlineCombatController
    {
        bool previousUnlock;
        float bannerUntil;
        void HunterStatus()
        {
            if(!previousUnlock&&match.Magnet)bannerUntil=Time.time+3f;
            previousUnlock=match.Magnet;
            bool attached=match.bodySlot>0&&match.bodySlot<5&&match.bullet!=BulletLocation.Loaded;
            bool pulling=match.bullet==BulletLocation.Recovering;
            var amber=new Color(1,.79f,.33f);
            float mid=Screen.width*.5f;
            var font=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontSize=14,fontStyle=FontStyle.Bold};
            void Badge(float x,float y,float w,string text,Color ink,bool danger=false){
                GUI.color=danger?new Color(.65f,.024f,.046f,.96f):new Color(.02f,.035f,.06f,.94f);
                GUI.DrawTexture(new Rect(x,y,w,30),Texture2D.whiteTexture);
                GUI.color=Color.white;font.normal.textColor=ink;
                GUI.Label(new Rect(x,y,w,30),text,font);
            }
            string mode=match.Magnet?"MAGNET":"MANUAL";
            string tip=match.bullet==BulletLocation.Loaded?"READY":pulling?"HOLD STILL":"E   RECOVER";
            Badge(9,Screen.height-74-19*Mathf.CeilToInt(movement.roster[0].maxHealth/100f),236,mode+"  /  "+tip,amber);
            if(!match.Magnet)Badge(mid-147,Screen.height-90,294,"FIRST DOWN UNLOCKS MAGNET",amber);
            else if(pulling)Badge(mid-147,Screen.height-90,294,"RECALL  /  STAY STILL   "+Mathf.Max(0,match.RecoverySeconds-match.recoveryProgress).ToString("F1")+" s",amber);
            else if(Time.time<bannerUntil)Badge(mid-160,Screen.height-90,320,"MAGNET UNLOCKED   /   PRESS E",amber);
            float wait=match.players[0].nextMelee-match.elapsed;
            if(wait>0)Badge(Screen.width-242,Screen.height-90,228,"LEFT PUNCH  /  "+wait.ToString("F1")+" s",amber);
            if(!attached)return;
            string name=movement.roster[match.bodySlot].characterId.ToUpper();
            Badge(mid-183,83,366,"BULLET   /   "+name+"   /   "+Compass(match.bulletPosition),Color.white,true);
            var pt=Camera.main.WorldToScreenPoint(match.bulletPosition+Vector3.up*(match.players[match.bodySlot].down?.03f:1f));
            if(pt.z>0&&pt.x>0&&pt.x<Screen.width&&pt.y>0&&pt.y<Screen.height)
                Badge(Mathf.Clamp(pt.x-84,6,Screen.width-174),Mathf.Clamp(Screen.height-pt.y-48,118,Screen.height-165),168,name+"   /   BULLET",Color.white,true);
            else {
                var local=Camera.main.transform.InverseTransformPoint(match.bulletPosition);
                bool left=local.x<0;
                Badge(left?10:Screen.width-206,Screen.height*.46f,196,left?"<<   "+name:name+"   >>",Color.white,true);
            }
        }
    }
}