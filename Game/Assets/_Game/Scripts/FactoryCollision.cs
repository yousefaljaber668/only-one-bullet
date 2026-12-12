using UnityEngine;

namespace OneBullet
{
    // Per-match scratch space. Resolve on the authority, never on a receiving client.
    public sealed class FactoryCollision
    {
        const float Radius=.36f, Skin=.002f;
        readonly float[] bodyRadius=new float[5];
        readonly Collider[] nearby=new Collider[16];
        static Vector3 Feet(Vector3 p)=>p-Vector3.up*.52f;
        internal static bool Fits(Vector3 p)=>!Physics.CheckCapsule(Feet(p),p,Radius,1,QueryTriggerInteraction.Ignore);
        readonly float[] lift=new float[5];
        Vector3 MoveBody(int slot,Vector3 p,Vector3 delta)
        {
            var result=Slide(p+Vector3.up*lift[slot],delta);
            result.y=p.y;
            return result;
        }
        public static bool Clear(Vector3 a,Vector3 b)
        {
            return a.y==b.y&&!Physics.CheckCapsule(a,b,Radius-.001f,1,QueryTriggerInteraction.Ignore)
                &&!Physics.CheckCapsule(Feet(a),Feet(b),Radius-.001f,1,QueryTriggerInteraction.Ignore);
        }
        readonly Vector3[] initial=new Vector3[5], travel=new Vector3[5];
        readonly bool[] solid=new bool[5], anchored=new bool[5];

        public static Vector3 Step(Vector3 position,Vector2 input,float speed,float dt)
        {
            if(!MovementSimulation.IsFinite(speed)||!MovementSimulation.IsFinite(dt)||speed<=0||dt<=0)
                return position;
            Vector2 v=MovementSimulation.Sanitize(input);
            Vector3 delta=new Vector3(v.x,0,v.y)*(speed*Mathf.Min(dt,.25f));
            return Slide(position,delta);
        }

        static Vector3 Slide(Vector3 p,Vector3 d)
        {
            // Swept axes stop at the first surface and keep the tangential component.
            if(Mathf.Abs(d.x)>.000001f)p=Sweep(p,Vector3.right*Mathf.Sign(d.x),Mathf.Abs(d.x));
            if(Mathf.Abs(d.z)>.000001f)p=Sweep(p,Vector3.forward*Mathf.Sign(d.z),Mathf.Abs(d.z));
            return p;
        }

        static Vector3 Sweep(Vector3 p,Vector3 axis,float distance)
        {
            if(Physics.CapsuleCast(Feet(p),p,Radius,axis,out var hit,distance+Skin,1,QueryTriggerInteraction.Ignore))
                distance=Mathf.Max(0,hit.distance-Skin);
            var end=p+axis*distance;
            return Physics.CheckCapsule(Feet(end),end,Radius,1,QueryTriggerInteraction.Ignore)?p:end;
        }

        // A down animation occupies more horizontal space. Move its centre away
        // from nearby walls without ever teleporting past the opposite side.
        Vector3 WallClearance(Vector3 p,float wanted)
        {
            var sample=p-Vector3.up*.5f;
            int n=Physics.OverlapSphereNonAlloc(sample,wanted,nearby,1,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++){
                var box=nearby[i] as BoxCollider;
                if(!box)continue;
                var normal=sample-box.ClosestPoint(sample);
                normal.y=0;
                float d=normal.magnitude;
                if(d>=wanted||d<.0001f)continue;
                p=Slide(p,normal*((wanted-d)/d));
                sample=p-Vector3.up*.5f;
            }
            return p;
        }

        public void Begin(MatchSimulation state)
        {
            for(int i=0;i<5;i++)initial[i]=state.players[i].position;
        }

        public void Resolve(MatchSimulation state,FactoryStage stage=null)
        {
            if(!state.Running)return;
            var players=state.players;
            float longest=0;
            bool close=false;
            for(int i=0;i<5;i++){
                var p=players[i];
                solid[i]=p.connected&&!p.eliminated&&!p.escaped;
                if(!solid[i])continue;
                lift[i]=stage?stage.JumpHeight(i):0;
                if(stage){
                    var landed=stage.LandingCheck(i,p.position,lift[i]);
                    if(landed!=p.position)initial[i]=landed;
                    p.position=landed;
                }
                bodyRadius[i]=p.down?.82f:.52f;
                bool receiving=false;
                if(p.down){
                    for(int k=1;k<5;k++)if(players[k].reviveTarget==i&&state.Standing(k)){receiving=true;break;}
                    p.position=receiving?initial[i]:WallClearance(p.position,bodyRadius[i]);
                }
                // Traversals are discrete. Never interpolate across stories.
                if(initial[i].y!=p.position.y)initial[i]=p.position;
                travel[i]=p.position-initial[i];
                longest=Mathf.Max(longest,travel[i].magnitude);
                anchored[i]=receiving||state.altarActor==i||p.reviveTarget>=0||state.leverActors[0]==i||state.leverActors[1]==i||
                    (i==0&&state.bullet==BulletLocation.Recovering);
                for(int j=0;j<i;j++){
                    if(!solid[j]||initial[i].y!=initial[j].y)continue;
                    var start=initial[i]-initial[j];
                    var rel=travel[i]-travel[j];
                    float t=Mathf.Clamp01(-Vector3.Dot(start,rel)/Mathf.Max(rel.sqrMagnitude,.000001f));
                    float separation=bodyRadius[i]+bodyRadius[j];
                    if((start+rel*t).sqrMagnitude<separation*separation)close=true;
                }
            }
            if(!close)return;

            // Only replay long steps near another body. Keep the original wall slide
            // on the normal 20 Hz host path, including when a pawn grazes a corner.
            int steps=Mathf.Clamp(Mathf.CeilToInt(longest/.25f),1,32);
            if(steps>1)for(int i=0;i<5;i++)if(solid[i])players[i].position=initial[i];
            for(int tick=0;tick<steps;tick++){
                if(steps>1)for(int i=0;i<5;i++)if(solid[i])
                    players[i].position=MoveBody(i,players[i].position,travel[i]/steps);
                for(int pass=0;pass<16;pass++){
                    bool changed=false;
                    for(int i=0;i<4;i++)for(int j=i+1;j<5;j++){
                        if(!solid[i]||!solid[j])continue;
                        ref Vector3 a=ref players[i].position;
                        ref Vector3 b=ref players[j].position;
                        if(a.y!=b.y)continue;
                        float separation=bodyRadius[i]+bodyRadius[j];
                        var diff=a-b;
                        if(diff.sqrMagnitude>=separation*separation)continue;
                        float length=diff.magnitude;
                        var n=length>.0001f?diff/length:((i+j+pass)%2==0?Vector3.right:Vector3.forward);
                        float penetration=separation+Skin-length;
                        float intoA=Mathf.Max(0,-Vector3.Dot(n,travel[i]));
                        float intoB=Mathf.Max(0,Vector3.Dot(n,travel[j]));
                        float share=anchored[i]?0:anchored[j]?1:intoA+intoB>.0001f?intoA/(intoA+intoB):.5f;
                        if(!anchored[i])a=MoveBody(i,a,n*(penetration*share));
                        if(!anchored[j])b=MoveBody(j,b,-n*Mathf.Max(0,separation+Skin-Vector3.Dot(a-b,n)));
                        // If the second pawn was pinned against a wall, return the remainder.
                        if(!anchored[i])a=MoveBody(i,a,n*Mathf.Max(0,separation+Skin-Vector3.Dot(a-b,n)));
                        changed=true;
                    }
                    if(!changed)break;
                }
            }
        }
    }
}
