using UnityEngine;

namespace OneBullet
{
    public sealed partial class FactoryStage
    {
        // Authoritative capsule height and presentation share the same arc.
        // Keep the floor coordinate stable for objectives and traversal links.
        internal const int AirMillis=860;
        const float AirTime=AirMillis*.001f, Peak=1.24f, LandingDelay=.14f;
        readonly float[] landing=new float[5];

        readonly Vector3[] safeLanding=new Vector3[5];
        readonly bool[] checkLanding=new bool[5];
        void ResetJump(int slot){landing[slot]=0;checkLanding[slot]=false;}

        internal Vector3 JumpStep(int slot,Vector3 ground,Vector2 input,float speed,float dt)
        {
            float lift=JumpHeight(slot);
            // When descending onto an obstacle, use the last clear footing.
            // No search across walls, and no horizontal movement through a barrier.
            ground=LandingCheck(slot,ground,lift);
            var raised=ground+Vector3.up*lift;
            var result=FactoryCollision.Step(raised,input,speed,dt);
            result.y=ground.y;
            return result;
        }

        internal Vector3 LandingCheck(int slot,Vector3 ground,float lift)
        {
            if(!checkLanding[slot])return ground;
            if(FactoryCollision.Fits(ground)){
                safeLanding[slot]=ground;
                if(lift<=0&&Time.unscaledTime>=landing[slot])checkLanding[slot]=false;
                return ground;
            }
            if(!FactoryCollision.Fits(ground+Vector3.up*lift)){
                checkLanding[slot]=lift>0;
                return safeLanding[slot];
            }
            return ground;
        }

        public bool TryJump(int slot)
        {
            if(state==null||!state.Active(slot)||state.MovementFactor(slot)<=0||
                state.altarActor==slot||state.leverActors[0]==slot||state.leverActors[1]==slot)return false;
            float now=Time.unscaledTime;
            if(landing[slot]>0&&now<landing[slot]+LandingDelay)return false;
            safeLanding[slot]=state.players[slot].position;
            checkLanding[slot]=true;
            landing[slot]=now+AirTime;
            return true;
        }

        public float JumpHeight(int slot)
        {
            if(state==null||!state.Active(slot))return 0;
            float remaining=Mathf.Clamp01((landing[slot]-Time.unscaledTime)/AirTime);
            return 4f*Peak*remaining*(1f-remaining);
        }

        // Remaining flight time is repeated with every movement snapshot so
        // dropped updates never leave anyone airborne. Render between packets.
        internal int JumpMillis(int slot)
        {
            if(state==null||!state.Active(slot))return 0;
            return Mathf.Clamp(Mathf.RoundToInt((landing[slot]-Time.unscaledTime)*1000f),0,AirMillis);
        }

        internal void SyncJump(int slot,int millis)
        {
            if(millis==0){ResetJump(slot);return;}
            float end=Time.unscaledTime+millis*.001f;
            if(Mathf.Abs(landing[slot]-end)>.085f)landing[slot]=end;
        }
    }
}
