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
        float height, speed, lived, facing=1f;
        /// 发酵炮's lump of mash: it wobbles as it flies.
        internal static RhinoMachineMissile LaunchMash(RhinoMachines owner,Vector2 start,float height,Enemy target,int damage,GameAssets assets)
        {
            var shot=new GameObject("酒糟").AddComponent<RhinoMachineMissile>();
            shot.machines=owner;shot.target=target;shot.damage=damage;
            shot.pos=start;shot.goal=new Vector2(target.X,target.Depth);
            shot.height=height;shot.speed=10f;
            shot.art=new GameObject("Mash").AddComponent<SpriteRenderer>();
            shot.art.transform.SetParent(shot.transform,false);
            shot.art.sprite=SummonDrop.Clip(assets,"rhino-mash","idle").body[0];
            if(ActorLighting.SharedMaterial) shot.art.sharedMaterial=ActorLighting.SharedMaterial;   // in the room's light, like the cannon
            shot.Place(new Vector2(shot.goal.x>=start.x?1f:-1f,.1f));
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
            if((goal-pos).sqrMagnitude<=.008f || lived>=2.4f)
            {
                machines.Splash(pos,height,facing,damage);
                Destroy(gameObject);
            }
        }
        void Place(Vector2 direction)
        {
            transform.position=Floor.Point(pos.x,pos.y,height);
            // it is drawn flying right; the squash comes and goes
            if(Mathf.Abs(direction.x)>.0001f) facing=Mathf.Sign(direction.x);
            float squash=.12f*Mathf.Sin(lived*26f), scale=1.35f*DepthBody.Scale(pos.y);
            art.flipX=facing<0f;
            art.transform.localScale=new Vector3(scale*(1f+squash),scale*(1f-squash),1f);
            art.sortingOrder=Floor.Order(pos.y)+11;
        }
        void OnDestroy(){if(machines)machines.Forget(this);}
    }
}

