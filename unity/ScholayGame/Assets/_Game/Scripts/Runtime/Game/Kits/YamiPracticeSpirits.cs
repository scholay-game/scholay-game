using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class YamiPracticeCombat
    {
        Enemy arrowMark;
        sealed class Pet
        {
            internal int type,index;
            internal GameObject visual;
            internal SummonSprite art;   // the PixelLab body; null falls back to the prototype outline
            internal Enemy engaged;       // the enemy it is closing on; pets on the same enemy take separate slots
            internal Vector2 position;
            internal float next;
            internal bool follower;       // added by the passive (AddFollower); the core's own cast leaves it alone
        }
        readonly List<Pet> pets = new();

        static readonly string[] PetArt = { "yami-wood-hand", "yami-golden-eagle", "yami-boar", "yami-hyena" };

        // Prototype outlines, used only when a summon's PixelLab clips are missing.
        GameObject Spirit(string name,Vector2[] outline,Color color,float size)
        {
            var obj=new GameObject(name);
            obj.transform.SetParent(effects,false);
            var line=obj.AddComponent<LineRenderer>();
            line.sharedMaterial=p.Body.shadow.GetComponent<SpriteRenderer>().sharedMaterial;
            line.useWorldSpace=false; line.loop=true; line.widthMultiplier=.065f;
            line.startColor=line.endColor=color; line.sortingOrder=1330;
            line.numCornerVertices=2; line.numCapVertices=2; line.positionCount=outline.Length;
            for(int i=0;i<outline.Length;i++) line.SetPosition(i,new Vector3(outline[i].x,outline[i].y,0f));
            obj.transform.localScale=Vector3.one*size;
            return obj;
        }

        static readonly Vector2[] Hand={new(-.46f,.04f),new(-.4f,.54f),new(-.61f,.89f),new(-.49f,.95f),new(-.23f,.74f),new(-.3f,1.26f),new(-.17f,1.29f),new(-.03f,.87f),new(.03f,1.47f),new(.16f,1.45f),new(.2f,.92f),new(.41f,1.29f),new(.52f,1.2f),new(.37f,.65f),new(.24f,.06f)};
        static readonly Vector2[] Eagle={new(-1,.99f),new(-.67f,1.42f),new(-.18f,.98f),new(.03f,.84f),new(.48f,1.37f),new(.82f,1.47f),new(.59f,.95f),new(.33f,.77f),new(.77f,.79f),new(.92f,.67f),new(.43f,.56f),new(.1f,.4f),new(-.39f,.27f),new(-.22f,.54f),new(-.65f,.72f)};
        static readonly Vector2[] Boar={new(-.97f,.57f),new(-.78f,.95f),new(-.12f,1.16f),new(.39f,.93f),new(.45f,1.14f),new(.68f,.93f),new(.89f,.68f),new(1.08f,.81f),new(1.02f,.56f),new(.62f,.42f),new(.43f,.41f),new(.39f,.03f),new(.21f,.03f),new(.10f,.41f),new(-.51f,.37f),new(-.64f,.03f),new(-.82f,.03f),new(-.8f,.39f)};
        static readonly Vector2[] Hyena={new(-1.18f,.48f),new(-.84f,.8f),new(-.15f,1.15f),new(.3f,1.23f),new(.42f,1.45f),new(.52f,1.24f),new(.72f,1.33f),new(.72f,1.09f),new(1.04f,.96f),new(.78f,.82f),new(.48f,.76f),new(.45f,.06f),new(.25f,.06f),new(.11f,.62f),new(-.53f,.49f),new(-.77f,.06f),new(-.92f,.06f),new(-.74f,.55f)};

        /// A card form, or the arrow that carries her to it, stands in for her: co-op guests hide their copy of her too.
        internal bool Concealed { get; private set; }
        void HideArcher()
        {
            Concealed=true;
            foreach(var sr in p.View.GetComponentsInChildren<SpriteRenderer>())
            {
                if(sr.forceRenderingOff) continue;
                sr.forceRenderingOff=true; hidden.Add(sr);
            }
        }
        void ShowArcher()
        {
            Concealed=false;
            foreach(var sr in hidden) if(sr) sr.forceRenderingOff=false;
            hidden.Clear();
        }

        IEnumerator CardTravel(int slot,Vector2 destination)
        {
            performing=true;
            float facing = Mathf.Abs(destination.x-p.X) > .1f ? Mathf.Sign(destination.x-p.X) : p.Facing;
            var from = p.YamiCardReleasePose(facing);
            var to = Floor.Point(destination.x, destination.y, .07f);
            var arrow=GameSprites.World(effects,"化形箭","shot-arrow",from,.75f,Gold,p.Body.SortingOrder+8,SpriteFactory.Kind.Bullet,new Vector2(.65f,.12f));
            LanVisual.Track(arrow);
            Sound(GameAudio.Cue.Shot);
            for(float t=0;p.IsAlive;t=Mathf.Min(1f,t+Time.deltaTime/.28f))
            {
                arrow.transform.position=Vector3.Lerp(from,to,t)+Vector3.up*(3f*t*(1f-t));
                Vector3 tangent = to-from+Vector3.up*(3f-6f*t);
                if(tangent.sqrMagnitude>.0001f) arrow.transform.right=tangent;
                arrow.sortingOrder=Floor.Order(Mathf.Lerp(p.Depth,destination.y,t))+8;
                if(t>0f && hidden.Count==0) HideArcher();
                if(t>=1f) break;
                yield return null;
            }
            LanVisual.End(arrow); Destroy(arrow.gameObject); performing=false; ShowArcher();
            if(!p.IsAlive) yield break;
            p.Teleport(destination.x,destination.y,facing);
            BeginForm(slot);
        }

        void BeginForm(int slot)
        {
            float height=p.Body.height;
            EndForm(); form=slot; formTime=slot==0?.78f:slot==3?15f:10f;
            p.Teleport(p.X,p.Depth,p.Facing);
            diveFrom=slot==0 ? height : 0f;   // 空格+L at the jump's peak: the archerfish dives from there
            p.Body.height=diveFrom; p.Body.Sync();
            fieldBeat=jumpSpeed=0; start=At;
            HideArcher();
            var color=slot switch {0=>Water,1=>Ember,2=>Gold,_=>Frost};
            formVisual=new GameObject(FormNames[slot]).AddComponent<SpriteRenderer>();
            formVisual.transform.SetParent(effects,false);
            LanVisual.Track(formVisual);   // co-op guests draw the form too; they find its frames by name (ResolveSprite)
            gait=0f; mountAttackAt=mountHurtAt=float.NegativeInfinity; mountBlow=true; formHits=p.HitsTaken;
            lastTrail=At; yakSpeed=0; yakVictims.Clear();
            PlaceForm(0f); Pulse(p.Center,color,1.6f); Sound(GameAudio.Cue.Magic);
        }

        void EndForm()
        {
            if(rider) Dismount();
            if(formVisual) { LanVisual.End(formVisual); Destroy(formVisual.gameObject); }
            formVisual=null;
            if(form>=0 && p) { p.Body.height=0; p.Body.Sync(); }
            form=-1; ShowArcher();
        }

        Vector2 lastTrail;
        float yakSpeed, diveFrom;
        readonly HashSet<Enemy> yakVictims = new();
        void FormControls(float dt,Vector2 move,bool jump,bool melee)
        {
            p.CancelRangedInput();
            Vector2 previous=At;
            float previousTime=formTime;
            formTime-=dt;
            if(form==0)
            {
                p.Body.x=Clamp(start+Vector2.right*p.Facing*3.3f*Mathf.Clamp01((.78f-formTime)/.62f)).x;
                if(formVisual.enabled && Submerged) LanVisual.End(formVisual);   // under the floor: off the guests' screens at once
                formVisual.enabled=!Submerged;
                if(previousTime>.58f && formTime<=.58f) Pulse(p.Body.GroundPoint,Water,1.1f);
                if(formTime<.25f && fieldBeat==0f)
                {
                    fieldBeat=1; Area(At,1.05f,.68f,36,HitType.Launch,Element.Ice);
                    FxClip.Play("water-splash",Floor.Point(p.X,p.Depth),p.Body.SortingOrder+4,width:2.1f,share:true);
                    for(int i=-3;i<=3;i++)
                        LanVisual.Track(Fx.Spawn(SpriteFactory.Kind.Circle,Floor.Point(p.X,p.Depth,.1f),i%2==0?Water:Color.white,
                            .33f,.16f,new Vector2(i*.69f,7.4f-Mathf.Abs(i)*.84f),16f,.035f,order:p.Body.SortingOrder+4));
                    Pulse(p.Body.GroundPoint,Water,1.6f);
                }
                float dive=Mathf.Clamp01((.78f-formTime)/.2f);   // forward and down into the floor, gathering speed
                p.Body.height=formTime>.58f ? diveFrom*(1f-dive*dive) : formTime<.2f?Mathf.Sin(Mathf.PI*Mathf.Clamp01(formTime/.2f))*.68f:0;
            }
            else
            {
                if(Mathf.Abs(move.x)>.15f) p.Face(move.x);
                if(form==2) yakSpeed=Mathf.MoveTowards(yakSpeed,move.sqrMagnitude>.1f?9f:0f,dt*12f);
                float speed=form==2?yakSpeed:form==1?7.2f:4.7f;
                Vector2 pos=Clamp(At+new Vector2(move.x*speed,move.y*speed*.57f)*dt);
                p.Body.x=pos.x; p.Body.depth=pos.y;
                if(jump && p.Body.height<=.01f) jumpSpeed=7.4f;
                jumpSpeed-=dt*23f; p.Body.height=Mathf.Max(0,p.Body.height+jumpSpeed*dt); if(p.Body.height==0f) jumpSpeed=0f;
                if(form==1 && (At-lastTrail).sqrMagnitude>.35f && p.Body.height<.3f)
                {
                    lastTrail=At; StartCoroutine(FireTrail(At,1.7f));
                }
                float attackLength=MountMotion[form][5]*AttackSeconds[form];
                if(form==2)
                {
                    if(yakSpeed<1f) yakVictims.Clear();
                    bool tossed=false;
                    foreach(var e in Enemy.AttackTargets.ToArray())
                        if(Valid(e) && yakSpeed>3 && Mathf.Abs(e.X-p.X)<1.1f && Mathf.Abs(e.Depth-p.Depth)<.65f && yakVictims.Add(e))
                            { Deal(e,50,HitType.Launch); tossed=true; }
                    if(tossed && Time.time-mountAttackAt>=attackLength) mountAttackAt=Time.time;   // its horns toss what it runs into
                }
                else
                {   // K: the deer tosses its antlers, the giraffe swings its neck, about as hard as her own K strike
                    if(melee && Time.time-mountAttackAt>=attackLength)
                    {
                        mountAttackAt=Time.time; mountBlow=false;
                        Sound(form==1?GameAudio.Cue.SwingHoof:GameAudio.Cue.SwingHeavy);
                    }
                    if(!mountBlow && Time.time-mountAttackAt>=AttackHitFrame[form]*AttackSeconds[form]) { mountBlow=true; MountBlow(); }
                }
                if(form==3 && (fieldBeat-=dt)<=0)
                {
                    fieldBeat=.45f;
                    Area(At,1.7f,.8f,8,HitType.Light,Element.Ice,StatusDef.Chill);
                    foreach(var ally in p.Level.Heroes)
                        if(ally && ally.gameObject.activeInHierarchy && ally!=p && !ally.IsAlive && Near(ally)) { ally.Revive(); Pulse(ally.Center,Frost,1.55f); }
                }
            }
            p.Body.Sync(); PlaceForm(Vector2.Distance(previous,At));
            // not while a skill winds up: it may be the card that turns her back (Cast), which must still find her in the form
            if(formTime<=0 && p.CastingSkill==null) EndForm();
        }
        void MountBlow()
        {
            float reach=p.MeleeReach(0);
            foreach(var e in Enemy.AttackTargets.ToArray())
            {
                if(!Valid(e)) continue;
                float ahead=(e.X-p.X)*p.Facing;
                if(ahead<-.3f || ahead>reach || Mathf.Abs(e.Depth-p.Depth)>.55f || Mathf.Abs(e.Height-p.Body.height)>1.9f) continue;
                Deal(e,p.Def.meleeDamage,form==1?HitType.Launch:HitType.Heavy,source:DamageSource.Melee);
            }
        }
        IEnumerator FireTrail(Vector2 pos,float duration)
        {
            emberFrames ??= LoadFrames("embers");
            var fire=new GameObject("梅花鹿 · 蹄火").AddComponent<SpriteRenderer>();
            fire.transform.SetParent(effects,false);
            LanVisual.Track(fire);
            fire.transform.position=Floor.Point(pos.x,pos.y,.025f);
            fire.sortingOrder=Floor.Order(pos.y)+1;
            float nextHit=0f;
            for(float t=0;t<duration && p && p.IsAlive;t+=Time.deltaTime)
            {
                fire.sprite=emberFrames[(int)(t*13f)%emberFrames.Length];
                fire.color=new Color(1f,1f,1f,Mathf.Clamp01((duration-t)/.25f));
                if(t>=nextHit)
                {
                    Area(pos,.62f,.44f,8,HitType.Light,Element.Fire,StatusDef.Burn);
                    nextHit+=.45f;
                }
                yield return null;
            }
            Destroy(fire.gameObject);
        }

        bool Near(PlayerController actor) => Mathf.Abs(actor.X-p.X)<1.75f && Mathf.Abs(actor.Depth-p.Depth)<.85f;
        PlayerController NearbyPassenger()
        {
            PlayerController best=null; float nearest=float.PositiveInfinity;
            foreach(var hero in p.Level.Heroes)
            {
                if(!hero || !hero.gameObject.activeInHierarchy || hero==p || !hero.IsAlive || !Near(hero)) continue;
                float d=(At-new Vector2(hero.X,hero.Depth)).sqrMagnitude;
                if(d<nearest) {nearest=d;best=hero;}
            }
            return best;
        }
        static YamiPracticeCombat MountFor(PlayerController actor)
        {
            if(!actor || !actor.IsAlive || !actor.Level) return null;
            foreach(var hero in actor.Level.Heroes)
                if(hero && hero.Kit is YamiKit kit && kit.Practice && kit.Practice.form==3)
                {
                    var mount=kit.Practice;
                    if(mount.rider==actor || (actor==hero && (mount.rider || mount.NearbyPassenger())) ||
                        (!mount.rider && actor!=hero && mount.Near(actor))) return mount;
                }
            return null;
        }
        internal static string RideHint(PlayerController actor)
        {
            var mount=MountFor(actor);
            return !mount?null:mount.rider?"E 下坐骑":actor==mount.p?"E 邀请队友骑乘":"E 骑乘精灵长颈鹿";
        }
        internal static bool TryRide(PlayerController actor)
        {
            var mount=MountFor(actor); if(!mount) return false;
            if(mount.rider) mount.Dismount();
            else
            {
                mount.rider=actor==mount.p?mount.NearbyPassenger():actor;
                if(!mount.rider) return false;
                ((ICombatant)mount.rider).Heal(Mathf.Max(1,mount.rider.maxHp/4)); mount.PlaceRider();
                mount.Pulse(mount.rider.Center,Leaf,1.4f);
            }
            return true;
        }
        void LateUpdate()
        {
            if(rider)
            {
                if(p && p.IsAlive && rider.IsAlive && form==3) PlaceRider();
                else Dismount();
            }
        }
        void PlaceRider()
        {   // on the giraffe's saddle in this frame (SaddleX/Y), at its size for this depth
            int f=Mathf.Clamp(formFrame,0,SaddleX.Length-1);
            float k=DepthBody.Scale(p.Depth);
            rider.Body.x=p.X+SaddleX[f]/100f*k*p.Facing; rider.Body.depth=p.Depth-.04f;
            rider.Body.seatLift=p.Body.height+(SaddleY[f]/100f-.51f)*k-rider.Body.height;
            rider.Body.Sync();
            rider.YamiSaddlePose(p.Facing);
        }
        void Dismount()
        {
            if(!rider) return;
            rider.Body.seatLift=0;
            if(p) {var pos=Clamp(At+Vector2.left*p.Facing*1.3f); rider.Body.x=pos.x; rider.Body.depth=pos.y; }
            rider.Body.Sync(); rider=null;
        }

        void SummonPet(int type)
        {
            for(int i=pets.Count-1;i>=0;i--) if(pets[i].type==type && !pets[i].follower)
            { LanVisual.End(pets[i].visual.transform); Destroy(pets[i].visual); pets.RemoveAt(i); }
            int count=type==3?4:1;
            for(int i=0;i<count;i++)
            {
                var pos=Clamp(At+new Vector2((i-1)*.35f-p.Facing*.6f,(i%2-.5f)*.35f));
                var art=SummonSprite.Create(effects,p.assets,PetArt[type],"雅美随从 "+type);
                var obj=art ? art.gameObject : Spirit("雅美随从 "+type,type switch{0=>Hand,1=>Eagle,2=>Boar,_=>Hyena},
                    type switch{0=>Leaf,1=>Gold,2=>new Color(.76f,.48f,.26f),_=>new Color(.94f,.76f,.49f)},type==3?.65f:.87f);
                var pet=new Pet{type=type,index=i,visual=obj,art=art,position=pos,next=Time.time+i*.13f};
                pets.Add(pet); obj.transform.position=Floor.Point(pos.x,pos.y,type==1?1.45f:0);
                if (art) { art.Place(obj.transform.position,Floor.Order(pos.y)+6); art.Face(p.Facing); }
            }
            Pulse(p.Center,Leaf,1.5f); Sound(GameAudio.Cue.Magic);
        }

        // 被动「多一个随从」(PlayerController.AddFollower): one more 枯木之手 of the summon core, rising where the enemy fell.
        internal int Followers
        {
            get { int count=0; foreach(var pet in pets) if(pet.follower) count++; return count; }
        }

        internal bool AddFollower(Enemy victim)
        {
            if(!p || !effects) return false;
            int rank=Followers;
            var pos=Clamp(victim ? new Vector2(victim.X,victim.Depth) : At+new Vector2(-p.Facing*(.6f+.35f*rank),(rank%2==0?.18f:-.18f)));
            var art=SummonSprite.Create(effects,p.assets,PetArt[0],"雅美随从 被动");
            var obj=art ? art.gameObject : Spirit("雅美随从 被动",Hand,Leaf,.87f);
            var pet=new Pet{type=0,index=rank,visual=obj,art=art,position=pos,next=Time.time+.3f,follower=true};
            pets.Add(pet); obj.transform.position=Floor.Point(pos.x,pos.y,0);
            if (art) { art.Place(obj.transform.position,Floor.Order(pos.y)+6); art.Face(p.Facing); }
            Pulse(Floor.Point(pos.x,pos.y,.5f),Leaf,1.1f);
            return true;
        }

        internal void ClearFollowers()
        {
            for(int i=pets.Count-1;i>=0;i--) if(pets[i].follower)
            { LanVisual.End(pets[i].visual.transform); Destroy(pets[i].visual); pets.RemoveAt(i); }
        }

        void OnHit(HitEvent hit)
        {
            if(ReferenceEquals(hit.owner,p) && hit.target is Enemy enemy && hit.damage>0 &&
                (hit.source==DamageSource.Weapon || hit.source==DamageSource.AirShot)) arrowMark=enemy;
        }
        void TickPets(float dt)
        {
            foreach(var pet in pets)
            {
                var target=pet.type==1 ? arrowMark : Nearest(pet.position,24f);
                if(!Valid(target)) continue;
                // the eagle dives on the marked enemy; the walkers fan out around theirs (SummonSlots)
                int slot=0;
                foreach(var other in pets){ if(other==pet) break; if(other.type!=1 && other.engaged==target) slot++; }
                pet.engaged=pet.type==1 ? null : target;
                var towards=pet.type==1 ? new Vector2(target.X+(pet.index%2==0?-.36f:.36f),target.Depth) :
                    SummonSlots.Around(target,slot,p.X,1.3f);
                pet.position=Vector2.MoveTowards(pet.position,towards,dt*(pet.type==1?9f:pet.type==0?3.3f:5.5f));
                var at=Floor.Point(pet.position.x,pet.position.y,pet.type==1?1.25f:pet.art?0f:.035f);
                if (pet.art) { pet.art.Place(at,Floor.Order(pet.position.y)+6); pet.art.Face(target.X-pet.position.x); }
                else
                {
                    pet.visual.transform.position=at;
                    var size=pet.visual.transform.localScale;
                    size.x=Mathf.Abs(size.x)*(target.X>=pet.position.x?1:-1); pet.visual.transform.localScale=size;
                }
                if((towards-pet.position).sqrMagnitude>.85f || Time.time<pet.next) continue;
                pet.next=Time.time+(pet.type==3?.8f:1.1f);
                if (pet.art) pet.art.Attack();
                Deal(target,pet.type==3?8:17,HitType.Light,Element.None,null,DamageSource.Summon);
                Pulse(target.Center,pet.type==1?Gold:Leaf,.7f,.15f);
            }
        }
    }
}

