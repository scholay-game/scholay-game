using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class YamiPracticeCombat
    {
        bool RapidSupply(Skill skill,bool tracking)
        {
            if (!p || !p.IsAlive || performing || aimRoute>=0 || form>=0) return false;
            return FireSupply.Begin(p,skill,"giraffe.ustadi.rapid",tracking?15:8,tracking?"支":"组",15f,tracking?.11f:.42f,
                _=>{ if(tracking) TrackingArrow(); else StartCoroutine(Volley(false)); });
        }

        // One tracking arrow; from the ground Yami springs up first, so holding J keeps her hopping and shooting.
        void TrackingArrow()
        {
            if (p.State!=PlayerState.Air && p.Body.height<.05f) { p.Teleport(p.X,p.Depth,p.Facing); p.Leap(0f,8.9f); }
            var target=Nearest(At,22f);
            StartCoroutine(Flight(At,At+Vector2.right*p.Facing*12f,11,Leaf,homing:target,loft:.55f,initialHeight:.79f+p.Body.height));
        }

        IEnumerator Volley(bool tracking)
        {
            if(tracking)
            {
                p.Teleport(p.X,p.Depth,p.Facing);
                p.Leap(0f,8.9f);
            }
            int count=tracking?15:3;
            for(int i=0;i<count && p.IsAlive;i++)
            {
                var target=tracking?Nearest(At,22f):null;
                StartCoroutine(Flight(At,At+Vector2.right*p.Facing*12f,tracking?11:16,tracking?Leaf:Gold,
                    homing:target,loft:tracking?.55f:0f,initialHeight:.79f+p.Body.height));
                yield return new WaitForSeconds(tracking?.048f:.11f);
            }
        }

        IEnumerator Flight(Vector2 from,Vector2 to,int damage,Color color,bool pierce=false,Enemy homing=null,
            float loft=0f,float initialHeight=.8f,bool mortar=false,float speed=18f)
        {
            var arrow=GameSprites.World(effects,"雅美箭矢","shot-arrow",Floor.Point(from.x,from.y,initialHeight),
                pierce?.98f:.61f,color,1600,SpriteFactory.Kind.Bullet,new Vector2(.55f,.12f));
            var struck=new HashSet<Enemy>();
            if(Valid(homing)) to=new Vector2(homing.X,homing.Depth);
            float duration=Mathf.Clamp(Vector2.Distance(from,to)/speed,.09f,1.4f);
            float age=0f;
            Vector2 prev=from;
            var oldScreen=arrow.transform.position;
            while(age<duration && p.IsAlive)
            {
                yield return null;
                age+=Time.deltaTime;
                if(Valid(homing)) to=new Vector2(homing.X,homing.Depth);
                float t=Mathf.Clamp01(age/duration);
                Vector2 pos=Vector2.Lerp(from,to,t);
                float h=Mathf.Lerp(initialHeight,mortar?.08f:.65f,t)+Mathf.Sin(t*Mathf.PI)*loft;
                var screen=Floor.Point(pos.x,pos.y,h);
                var direction=screen-oldScreen;
                if(direction.sqrMagnitude>.0001f) arrow.transform.right=direction;
                arrow.transform.position=screen; arrow.sortingOrder=Floor.Order(pos.y)+9;
                bool stop=false;
                foreach(var e in Enemy.AttackTargets.ToArray())
                {
                    if(!Valid(e) || struck.Contains(e) || (homing && homing!=e)) continue;
                    var line=pos-prev;
                    var target=new Vector2(e.X,e.Depth);
                    float f=Mathf.Clamp01(Vector2.Dot(target-prev,line)/Mathf.Max(.0001f,line.sqrMagnitude));
                    var delta=target-(prev+line*f);
                    if(Mathf.Abs(delta.x)>e.halfWidth+.18f || Mathf.Abs(delta.y)>.42f ||
                        (!pierce && h>e.Height+e.bodyHeight+.22f)) continue;
                    struck.Add(e); Deal(e,damage,HitType.Light,Element.None,null,DamageSource.Skill,true,pierce);
                    if(!pierce) {stop=true;break;}
                }
                oldScreen=screen; prev=pos;
                if(stop) break;
            }
            Destroy(arrow.gameObject);
            if(mortar && p.IsAlive)
            {
                Area(to,1.85f,.95f,59,HitType.Down,Element.Fire);
                Pulse(Floor.Point(to.x,to.y,.38f),Ember,3.5f);
                Sound(GameAudio.Cue.GroundSlam);
            }
        }

        IEnumerator HolyRain(Vector2 center)
        {
            Pulse(Floor.Point(center.x,center.y,.03f),Gold,3.8f,.55f);
            for(int i=0;i<18 && p.IsAlive;i++)
            {
                var pos=i%4==0?center:Clamp(center+new Vector2(Random.Range(-1.5f,1.5f),Random.Range(-.66f,.66f)));
                Fx.Spawn(SpriteFactory.Kind.Bullet,Floor.Point(pos.x,pos.y,2.6f),Gold,.16f,.76f,Vector2.down*16f,angle:-90,order:1600,art:"shot-arrow");
                yield return new WaitForSeconds(.09f);
                foreach(var e in Enemy.AttackTargets.ToArray())
                    if(Valid(e) && Mathf.Abs(e.X-pos.x)<.7f+e.halfWidth && Mathf.Abs(e.Depth-pos.y)<.56f)
                        Deal(e,12,arrow:true);
            }
        }

        void ReleaseCharged(int slot,Vector2 target)
        {
            Sound(GameAudio.Cue.ChargeRelease);
            var dir=target-At;
            if(dir.sqrMagnitude<.04f) dir=Vector2.right*p.Facing;
            if(slot==2)
            {
                StartCoroutine(Flight(At,target,30,Ember,true,loft:2.8f,mortar:true,speed:9f));
                return;
            }
            var end=At+dir.normalized*13f;
            StartCoroutine(Flight(At,end,78,Ember,true));
            StartCoroutine(Fissure(At,Clamp(end)));
        }

        IEnumerator Fissure(Vector2 from,Vector2 to)
        {
            var trace=new GameObject("燃烧沟壑"); trace.transform.SetParent(effects,false);
            var line=trace.AddComponent<LineRenderer>();
            line.sharedMaterial=p.Body.shadow.GetComponent<SpriteRenderer>().sharedMaterial;
            line.startColor=Ember;line.endColor=new Color32(206,61,29,255);line.widthMultiplier=.18f;
            line.sortingOrder=Floor.Order(from.y)+1;line.positionCount=13;
            for(int i=0;i<13;i++)
            {
                var pos=Vector2.Lerp(from,to,i/12f);
                line.SetPosition(i,Floor.Point(pos.x,pos.y+(i%2==0?.18f:-.18f),.06f));
            }
            var v=to-from;
            float until=Time.time+5f;
            while(Time.time<until && p.IsAlive)
            {
                foreach(var e in Enemy.AttackTargets.ToArray())
                {
                    if(!Valid(e)) continue;
                    var pos=new Vector2(e.X,e.Depth);
                    var q=from+v*Mathf.Clamp01(Vector2.Dot(pos-from,v)/Mathf.Max(.001f,v.sqrMagnitude));
                    if((pos-q).sqrMagnitude<.46f) Deal(e,10,HitType.Light,Element.Fire,StatusDef.Burn);
                }
                yield return new WaitForSeconds(.5f);
            }
            Destroy(trace);
        }

        internal Enemy Strongest()
        {
            Enemy best=null;
            foreach(var e in Enemy.AttackTargets)
                if(Valid(e) && (!best || e.CombatLevel>best.CombatLevel ||
                    (e.CombatLevel==best.CombatLevel && e.hp>best.hp))) best=e;
            return best;
        }

        bool SealStrongest(bool stone)
        {
            var target=Strongest();
            if(!target) {p.Say("范围内没有目标");return false;}
            AscendArrow(); StartCoroutine(Seal(target,stone)); return true;
        }

        IEnumerator Seal(Enemy target,bool stone)
        {
            var center=new Vector2(target.X,target.Depth);
            var pillars=new List<GameObject>();
            for(int i=0;i<6;i++)
            {
                float angle=i*Mathf.PI/3f;
                var pos=center+new Vector2(Mathf.Cos(angle)*1.05f,Mathf.Sin(angle)*.5f);
                // a stone spike or a pillar of light rises around the target and stays until the seal ends
                var pillar=FxClip.Play(stone?"stone-pillar":"light-pillar",Floor.Point(pos.x,pos.y),Floor.Order(pos.y)+1,
                    width:stone?.75f:.6f,seconds:.35f,hold:30f,share:true);
                if(pillar) { pillars.Add(pillar.gameObject); continue; }
                var sr=Shape(stone?"墓碑":"封锁光剑",Floor.Point(pos.x,pos.y,.62f),new Vector2(stone?.4f:.11f,1.25f),stone?new Color(.51f,.49f,.60f):Gold);
                sr.sortingOrder=Floor.Order(pos.y)+1; pillars.Add(sr.gameObject);
            }
            var sealToken=new object();
            target.Stats.AddFlags(ActorFlag.Frozen,sealToken);
            sealedEnemies.Add((target,sealToken));
            float end=Time.time+.78f;
            while(Time.time<end && Valid(target) && p.IsAlive) {target.Body.x=center.x;target.Body.depth=center.y;yield return null;}
            if(Valid(target) && p.IsAlive)
            {
                if(stone)
                {
                    // the judgment sword drops onto the target (the library clip falls and strikes in its first fifth of a second)
                    var drop=FxClip.Play("holy-sword",target.Body.GroundPoint,target.Body.SortingOrder+8,width:2.2f,seconds:.6f,share:true);
                    SpriteRenderer sword=null;
                    if(!drop)
                    {
                        sword=Shape("审判石重剑",target.Center+Vector3.up*3.8f,new Vector2(.53f,2.8f),new Color(.68f,.65f,.73f));
                        var guard=Shape("石剑护手",sword.transform.position+Vector3.up*.97f,new Vector2(1.32f,.22f),Gold);
                        guard.transform.SetParent(sword.transform,true);
                    }
                    float t=0f;var top=sword?sword.transform.position:Vector3.zero;
                    while(t<1 && Valid(target) && p.IsAlive)
                    { t+=Time.deltaTime*5f; if(sword) sword.transform.position=Vector3.Lerp(top,target.Center,t);yield return null; }
                    if(Valid(target) && p.IsAlive) {Deal(target,136,HitType.Down);Pulse(target.Center,Gold,3.1f);Sound(GameAudio.Cue.GroundSlam);}
                    if(sword) Destroy(sword.gameObject,.17f);
                }
                else for(int j=0;j<8 && Valid(target) && p.IsAlive;j++)
                {
                    var pos=target.Center+Vector3.right*((j%3-1)*.28f);
                    Fx.Spawn(SpriteFactory.Kind.Bullet,pos+Vector3.up*1.7f,Gold,.13f,1.2f,Vector2.down*16f,angle:-90,order:1600,art:"shot-arrow");
                    if(j%3==0 && !FxClip.Play("lightning-strike",Floor.Point(pos.x,target.Depth),target.Body.SortingOrder+6,width:.9f,seconds:.32f,share:true))
                        {var bolt=Shape("落雷",pos+Vector3.up*.9f,new Vector2(.15f,2.2f),Water);Destroy(bolt.gameObject,.11f);}
                    Deal(target,18,HitType.Light,Element.Shock);yield return new WaitForSeconds(.085f);
                }
            }
            if(target) target.Stats.RemoveSource(sealToken);
            sealedEnemies.Remove((target,sealToken));
            foreach(var pillar in pillars) Destroy(pillar);
        }
        readonly List<(Enemy enemy,object token)> sealedEnemies=new();

        void ClearSeals()
        {
            foreach(var seal in sealedEnemies) if(seal.enemy) seal.enemy.Stats.RemoveSource(seal.token);
            sealedEnemies.Clear();
        }
    }
}

