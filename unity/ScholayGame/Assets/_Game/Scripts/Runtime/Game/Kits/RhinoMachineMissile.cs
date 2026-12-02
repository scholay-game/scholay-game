using UnityEngine;

namespace ScholayGame
{
    internal sealed class RhinoMachineMissile : MonoBehaviour
    {
        RhinoMachines machines;
        Enemy target;
        Vector2 pos, goal;
        SpriteRenderer art;
        int damage;
        Color color;
        RhinoFieldFx.Clip flight, impact;
        bool familiar;
        float height, speed, lived;
        internal static RhinoMachineMissile Launch(RhinoMachines owner,Vector2 start,Enemy target,int damage,Color tint,bool familiar,bool bus)
        {
            var shot=new GameObject("Rhino guided shot").AddComponent<RhinoMachineMissile>();
            shot.machines=owner;shot.target=target;shot.damage=damage;shot.familiar=familiar;shot.color=tint;
            shot.pos=start;shot.goal=new Vector2(target.X,target.Depth);
            shot.height=familiar?.8f:1.1f;shot.speed=familiar?10f:12.5f;
            if (familiar)
                shot.art=GameSprites.World(shot.transform,"Missile","shot-schoolbag-ball",Vector3.zero,.40f,
                    Color.white,Floor.Order(start.y)+11,SpriteFactory.Kind.Bullet,new Vector2(.55f,.18f));
            else
            {
                shot.flight=bus ? RhinoFieldFx.BusShot : RhinoFieldFx.LiquidShot;
                shot.impact=bus ? RhinoFieldFx.AmberImpact : RhinoFieldFx.LiquidHit;
                shot.art=RhinoFieldFx.Layer(shot.transform,"Missile",shot.flight);
                float width=bus ? 1.80f : 1.14f;
                RhinoFieldFx.Fit(shot.art,width,bus ? width/3f : width*56f/76f);
            }
            shot.Place(new Vector2(shot.goal.x>=start.x?1f:-1f,.1f));
            GameAudio.Action(GameAudio.Cue.Magic,start.x,familiar?.8f:1.24f);
            LanVisual.Track(shot);
            return shot;
        }
        void Update()
        {
            float dt=Time.deltaTime;
            if(dt<=0 || LanMenu.SoloPaused)return;
            if(!machines){Destroy(gameObject);return;}
            lived+=dt;
            if(target && target.Alive)goal=new Vector2(target.X,target.Depth);
            var next=Vector2.MoveTowards(pos,goal,speed*dt);
            float y1=height;
            height=Mathf.MoveTowards(height,.71f,1.9f*dt);
            var dir=new Vector2(next.x-pos.x,(next.y-pos.y)*DepthBody.DepthToScreen+height-y1);
            pos=next;Place(dir);
            if(flight!=null) art.sprite=flight.At(Mathf.FloorToInt(lived*flight.Fps));
            if((goal-pos).sqrMagnitude<=.008f || lived>=2.4f)
            {
                machines.Strike(pos,.86f,.48f,damage,HitType.Heavy,familiar?Element.None:Element.Ice,familiar);
                if(impact!=null)
                    RhinoFieldFx.Play(impact,transform.position,1.7f,1.7f,art.sortingOrder+1);
                else RhinoMachines.Pulse(pos,color,1.05f);
                Destroy(gameObject);
            }
        }
        void Place(Vector2 direction)
        {
            transform.position=Floor.Point(pos.x,pos.y,height);
            if(direction.sqrMagnitude>.000001f)art.transform.rotation=Quaternion.Euler(0,0,Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg);
            art.sortingOrder=Floor.Order(pos.y)+11;
        }
        void OnDestroy(){if(machines)machines.Forget(this);}
    }
}

