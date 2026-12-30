using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 雅美's summons as redrawn 12-24, each with one thing it does. 枯木之手 (the core, and the passive's followers): no legs; it
    /// comes up out of the floor under an enemy, makes a fist, and goes under to come up elsewhere when that one has walked off.
    /// 金雕: swoops in from outside the picture and dives on the enemy her arrow marked. 豪猪: stops a few steps off and throws
    /// three quills, level and straight. 鬣狗: two spotted, two striped, run it down and bite.
    internal sealed partial class YamiPracticeCombat
    {
        Enemy arrowMark;
        sealed class Pet
        {
            internal int type,index;
            internal GameObject visual;   // the root; its body stands under it
            internal SummonSprite art;
            internal Enemy engaged;       // the enemy it is closing on; pets on the same enemy take separate slots
            internal Vector2 position;
            internal float next;
            internal readonly SummonLegs legs = new();   // 豪猪 and 鬣狗: round fences and water
            internal bool going,strolling;   // on its way; on a walk
            internal bool follower;       // added by the passive (AddFollower); the core's own cast leaves it alone
            internal float until=float.PositiveInfinity;   // a cast summon leaves then (SkillRules.SummonSeconds); followers burn a fuse
            internal float power=1f;      // its move's level when it came (RunSkillTuning.Power)
            internal float born=Time.time;
            internal float blowAt;        // when the strike it is in lands; 0: none
            internal float freeAt;        // it stands still until then
            internal Enemy struck;        // whom that strike is for
            internal bool under;          // 枯木之手 below the floor
            internal float gone;          // 金雕 on its way out of the picture: when it left
            internal float from=1f;       // 金雕: the side it came in from, the way it leaves
        }
        readonly List<Pet> pets = new();
        readonly List<Quill> quills = new();

        static readonly string[] PetArt = { "yami-withered-hand", "yami-golden-eagle", "yami-porcupine", "yami-hyena" };
        static string ArtOf(int type,int index) => type==3 ? index%2==0 ? "yami-hyena-spot" : "yami-hyena-stripe" : PetArt[type];
        static readonly float[] PetShade = { 0f, .8f, 1.35f, 1.35f }, PetSpeed = { 0f, 9f, 4.2f, 8f }, PetEvery = { 1.1f, 1.1f, 1.1f, .8f };
        static readonly int[] PetDamage = { 17, 17, 17, 8 };
        const float EagleHeight=1.25f, EagleIn=.75f, EagleOut=.8f;
        const float HandReach=.75f, HandDeep=.45f, HandFar=4.5f;
        const float QuillNear=2.3f, QuillFar=5.2f, QuillSpeed=17f, QuillWay=9f;

        sealed class Quill { internal SpriteRenderer art; internal Vector2 at; internal float face,height,flown; internal int damage; }

        Pet AddPet(int type,int index,Vector2 at,float wait)
        {
            string name=ArtOf(type,index);
            var root=new GameObject("雅美随从 "+type);
            root.transform.SetParent(effects,false);
            LayeredClip Clip(string part) => SummonDrop.Clip(p.assets,name,part);
            var art=type==0 ? SummonSprite.Create(root.transform,name,Clip("idle"),null,Clip("attack"),Clip("leave"),Clip("appear"))
                : SummonSprite.Create(root.transform,p.assets,name,name);
            var pet=new Pet{type=type,index=index,visual=root,art=art,position=at,next=Time.time+wait,from=p.Facing};
            art.Face(p.Facing);
            if(type==0) { art.Appear(); pet.freeAt=Time.time+art.AppearSeconds; Emerge(at); }
            else
            {
                art.StandOn(PetShade[type]);
                if(type>=2) art.DropIn(Clip("appear"),wait);
            }
            pets.Add(pet); SetPet(pet);
            return pet;
        }

        /// Earth thrown up where a hand comes out or goes under.
        void Emerge(Vector2 at)
        {
            FxClip.Play("land-dust",Floor.Point(at.x,at.y),Floor.Order(at.y)-1,width:1.3f,first:1,share:true);
            GameAudio.Action(GameAudio.Cue.HandRise,at.x);
        }

        void SetPet(Pet pet)
        {
            var root=pet.visual.transform;
            float scale=DepthBody.Scale(pet.position.y);
            root.localScale=Vector3.one*scale;
            var at=pet.position; float height=0f;
            if(pet.type==1)
            {   // down out of the picture behind her in one long curve; out of it again the same way ahead
                float u=pet.gone>0f ? (Time.time-pet.gone)/EagleOut : 1f-(Time.time-pet.born)/EagleIn;
                u=Mathf.Clamp01(u);
                at.x+=(pet.gone>0f ? 1f : -1f)*pet.from*9f*u;
                height=EagleHeight+6.5f*u*u;
            }
            root.position=Floor.Point(at.x,at.y,height);
            pet.art.Renderer.sortingOrder=Floor.Order(at.y)+6+(pet.type==0 ? 2 : 0);
            pet.art.Ground(at.x,at.y);
        }

        // 三种召唤各一个手势 (主创 12-28): an arm flung up for 金雕, a palm on the floor for 豪猪, a whistle and an arm thrown out for 鬣狗.
        // Up to its impact frame a gesture is the wind-up, stretched over the cast (SkillCastPresentation); CallSettle plays the rest.
        internal static LayeredClip CallClip(GameAssets assets,string skillId) => skillId switch
        {
            "giraffe.fumbo.summon.a" => assets.Clip("giraffe-call-eagle"),
            "giraffe.fumbo.summon.b" => assets.Clip("giraffe-call-porcupine"),
            "giraffe.fumbo.summon.ult" => assets.Clip("giraffe-call-hyena"),
            _ => null
        };

        /// A picture only: anything she does takes over at once.
        IEnumerator CallSettle(LayeredClip clip)
        {
            if(!clip || form>=0) yield break;
            for(float t=clip.FrameStart(clip.impactFrame),end=clip.FrameStart(clip.FrameCount);t<end;t+=Time.deltaTime)
            {
                if(!p || p.State!=PlayerState.Free || p.Moving || p.CastingSkill!=null || p.Body.height>.05f || performing || form>=0) yield break;
                p.PracticeFrame(clip,clip.FrameAt(t));
                yield return null;
            }
        }

        void SummonPet(int type)
        {
            StartCoroutine(CallSettle(CallClip(p.assets,PracticeSkillBook.GuideId("giraffe",1,type))));
            for(int i=pets.Count-1;i>=0;i--) if(pets[i].type==type && !pets[i].follower) SendOff(i);
            int count=type==3?4:1;
            float power=PowerOf(1,type), until=Time.time+SkillRules.SummonSeconds;
            for(int i=0;i<count;i++)
            {
                var pos=type==3 ? At+new Vector2(p.Facing*(1.5f-.95f*i),(i%2-.5f)*.5f) : At+new Vector2(p.Facing*(type==1 ? .6f : 1.3f),.1f);
                pos=Clamp(pos);
                if(type!=1) pos=SummonLegs.Beside(At,pos);
                var pet=AddPet(type,i,pos,i*.11f);
                pet.until=until; pet.power=power;
            }
            Sound(GameAudio.Cue.Magic);
            if(type==1) GameAudio.Action(GameAudio.Cue.EagleCall,p.X,1f,.1f);
            else if(type==3) GameAudio.Action(GameAudio.Cue.HyenaCall,p.X,1f,SummonDrop.FallSeconds);   // the pack once, as the first lands
        }

        /// A cast summon of this kind (1 金雕, 2 豪猪, 3 鬣狗) still on the field: its card's cooldown waits for it.
        bool PetsOut(int type)
        {
            foreach(var pet in pets) if(pet.type==type && !pet.follower && pet.gone==0f) return true;
            return false;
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
            pos=SummonLegs.Beside(victim ? new Vector2(victim.X,victim.Depth) : At,pos);
            var pet=AddPet(0,rank,pos,0f);
            pet.follower=true; pet.power=PowerOf(1,0);
            pet.visual.AddComponent<SummonEntrance>();
            lastFollower=pet.visual;
            return true;
        }

        /// The follower AddFollower just made, for its fuse (FollowerFuse): 6 s, blink, blast.
        internal GameObject LastFollower => lastFollower;
        GameObject lastFollower;

        /// Its fuse ran out: off the list (and the guests' screens); the fuse destroys the object.
        internal void DropFollower(GameObject follower)
        {
            for(int i=pets.Count-1;i>=0;i--) if(pets[i].follower && pets[i].visual==follower)
            { if(follower) LanVisual.End(follower.transform); pets.RemoveAt(i); }
            if(lastFollower==follower) lastFollower=null;
        }

        internal void ClearFollowers()
        {
            for(int i=pets.Count-1;i>=0;i--) if(pets[i].follower) RemovePet(i);
        }

        /// She walks into another room alone: her summons and the quills in the air are gone at once, her three calls ready again.
        internal void SendSummonsAway()
        {
            for(int i=pets.Count-1;i>=0;i--) RemovePet(i);
            foreach(var q in quills) if(q.art) { LanVisual.End(q.art); Destroy(q.art.gameObject); }
            quills.Clear(); lastFollower=null; arrowMark=null;
            for(int slot=0;slot<4;slot++) if(cards.TryGetValue(PracticeSkillBook.GuideId("giraffe",1,slot),out var skill)) skill.Refund();
        }

        void RemovePet(int i)
        {
            if(pets[i].visual) { LanVisual.End(pets[i].visual.transform); Destroy(pets[i].visual); }
            pets.RemoveAt(i);
        }

        /// Its time is up, or its card calls a new one: 金雕 flies off (it stays on the list until it is out of the picture),
        /// the others jump out of it, a hand goes under.
        void SendOff(int i)
        {
            var pet=pets[i];
            if(pet.type==1)
            {
                if(pet.gone==0f) { pet.gone=Time.time; pet.from=pet.art.Renderer.flipX ? -1f : 1f; }
                return;
            }
            if(pet.type!=0)
                SummonLeaving.Play(effects,p.assets,ArtOf(pet.type,pet.index),pet.position.x,pet.position.y,pet.art.Renderer.flipX,
                    pet.art.Renderer.sortingOrder,PetShade[pet.type]);
            else if(!pet.under)
            {
                pet.art.Die(); Emerge(pet.position);
                Destroy(pet.visual,pet.art.DeathSeconds); pets.RemoveAt(i);
                return;
            }
            RemovePet(i);
        }

        void OnHit(HitEvent hit)
        {
            RiderHit(hit);
            if(ReferenceEquals(hit.owner,p) && hit.target is Enemy enemy && hit.damage>0 &&
                (hit.source==DamageSource.Weapon || hit.source==DamageSource.AirShot)) arrowMark=enemy;
        }

        void TickPets(float dt)
        {
            for(int i=pets.Count-1;i>=0;i--)
            {   // 主创 12-21: a cast summon leaves after SkillRules.SummonSeconds
                var pet=pets[i];
                if(!pet.visual || pet.gone>0f && Time.time-pet.gone>=EagleOut) RemovePet(i);
                else if(pet.gone==0f && Time.time>=pet.until) SendOff(i);
            }
            int behind=0;
            foreach(var pet in pets)
            {
                if(pet.gone==0f && !pet.art.Arriving)
                {
                    if(pet.type==0) TickHand(pet);
                    else TickBeast(pet,dt,ref behind);
                }
                SetPet(pet);
            }
            TickQuills(dt);
        }

        void TickHand(Pet hand)
        {
            if(hand.blowAt>0f && Time.time>=hand.blowAt)
            {   // the fingers close on whoever is still there
                hand.blowAt=0f;
                var caught=InHand(hand,hand.struck) ? hand.struck : null;
                if(!caught) foreach(var e in Enemy.AttackTargets) if(InHand(hand,e)) { caught=e; break; }
                if(caught) Bite(hand,caught);
            }
            if(Time.time<hand.freeAt) return;
            if(hand.under)
            {   // up again under an enemy, or beside her
                var prey=Nearest(hand.position,24f);
                hand.position=prey ? Under(prey) : SummonLegs.Beside(At,Clamp(At+new Vector2(p.Facing*(1.1f+.5f*hand.index),.12f)));
                hand.engaged=prey; hand.under=false;
                hand.art.Renderer.enabled=true;
                hand.art.Face(prey ? prey.X>=p.X ? 1f : -1f : p.Facing);
                hand.art.Rise(); Emerge(hand.position);
                hand.freeAt=Time.time+hand.art.AppearSeconds;
                hand.next=Mathf.Min(hand.next,hand.freeAt);
                return;
            }
            Enemy near=null;
            foreach(var e in Enemy.AttackTargets) if(InHand(hand,e)) { near=e; break; }
            if(near)
            {
                if(Time.time<hand.next) return;
                hand.art.Attack();
                hand.struck=near;
                hand.blowAt=Time.time+hand.art.HitSeconds(1);
                hand.freeAt=Time.time+hand.art.AttackSeconds;
                hand.next=Time.time+PetEvery[0];
                GameAudio.Action(GameAudio.Cue.HandGrip,hand.position.x,1f,Mathf.Max(0f,hand.art.HitSeconds(1)-.06f));
            }
            else if(Nearest(hand.position,24f) || (At-hand.position).sqrMagnitude>HandFar*HandFar)
            {   // out of its reach: under, and up again somewhere else
                hand.art.Die(); hand.under=true;
                hand.freeAt=Time.time+hand.art.DeathSeconds;
            }
        }
        /// Where an enemy will be by the time the fingers are up: a little in front of it, so the hand is not hidden behind it.
        Vector2 Under(Enemy prey) => SummonLegs.Beside(new Vector2(prey.X,prey.Depth),Clamp(new Vector2(prey.X,prey.Depth-.05f)));
        static bool InHand(Pet hand,Enemy e) => Valid(e) && !e.Cage &&
            Mathf.Abs(e.X-hand.position.x)<=HandReach+e.halfWidth*.5f && Mathf.Abs(e.Depth-hand.position.y)<=HandDeep;

        void Bite(Pet pet,Enemy target)
        {
            Deal(target,Mathf.RoundToInt(PetDamage[pet.type]*pet.power),HitType.Light,Element.None,null,DamageSource.Summon,by:PlayMoves.YamiPet(pet.type));
            if(pet.type==1) Pulse(target.Center,Gold,.7f,.15f);   // a bite and a fist have the hit's own sparks: more would hide them
        }

        void TickBeast(Pet pet,float dt,ref int behind)
        {
            int type=pet.type;
            if(type==1 && Time.time-pet.born<EagleIn) return;
            if(pet.blowAt>0f && Time.time>=pet.blowAt)
            {
                pet.blowAt=0f;
                if(type==2) Volley(pet);
                else if(Valid(pet.struck) && Mathf.Abs(pet.struck.X-pet.position.x)<=1.75f+pet.struck.halfWidth && Mathf.Abs(pet.struck.Depth-pet.position.y)<=.5f)
                    Bite(pet,pet.struck);
            }
            if(Time.time<pet.freeAt) return;
            // 豪猪 and 鬣狗 stay with the one they picked: in a crowd the nearest would change at every step
            var target=type==1 ? arrowMark : Valid(pet.engaged) && Mathf.Abs(pet.engaged.X-pet.position.x)<8f ? pet.engaged : Nearest(pet.position,24f);
            if(!Valid(target)) target=null;
            // the eagle dives on the marked enemy; the others fan out around theirs (SummonSlots)
            int slot=0;
            foreach(var other in pets){ if(other==pet) break; if(other.type>=2 && other.engaged==target) slot++; }
            pet.engaged=type==1 ? null : target;
            Vector2 goal; bool there=false; float look=0f;
            if(target)
            {
                var foe=new Vector2(target.X,target.Depth);
                float dx=foe.x-pet.position.x, dd=Mathf.Abs(foe.y-pet.position.y);
                look=dx;
                if(type==1) { goal=new Vector2(foe.x+(dx>0f ? -.36f : .36f),foe.y); there=(goal-pet.position).sqrMagnitude<=.85f; }
                else if(type==2)
                {   // on its row, a few steps off
                    float side=dx>=0f ? -1f : 1f, away=Mathf.Clamp(Mathf.Abs(dx),QuillNear+.5f,3.7f);
                    goal=SummonLegs.Beside(foe,Clamp(new Vector2(foe.x+side*away,foe.y)));
                    there=dd<=.2f && Mathf.Abs(dx)<=QuillFar && (Mathf.Abs(dx)>=QuillNear || (goal-pet.position).sqrMagnitude<.04f || Time.time>pet.next+1f);
                }
                else
                {
                    goal=SummonLegs.Beside(foe,SummonSlots.Around(target,slot,p.X,target.halfWidth+2f,.85f));
                    there=(goal-pet.position).sqrMagnitude<.06f || Mathf.Abs(dx)>=.45f && Mathf.Abs(dx)<=1.5f+target.halfWidth && dd<=.42f;
                }
            }
            else
            {   // nobody to fight: after her
                goal=SummonSlots.Follow(p.X,p.Depth,p.Facing,behind);
                goal.x-=p.Facing*.45f*behind++;
                goal=type==1 ? Clamp(goal) : pet.legs.Follow(At,Clamp(goal));
                // it waits until she has gone a little way, then comes all the way after her
                if((goal-pet.position).sqrMagnitude<(pet.going ? .0025f : .5f) && look==0f && Time.time>pet.next) goal=pet.position;
                else pet.next=Mathf.Max(pet.next,Time.time);
            }
            if(there && Time.time>=pet.next)
            {
                pet.art.Face(look);
                pet.art.Attack();
                pet.struck=target;
                float lands=pet.art.HitSeconds(type==1 ? 7 : 2);   // 金雕: when the claws are out in front of it
                pet.blowAt=Time.time+Mathf.Max(.0001f,lands);
                pet.freeAt=type==1 ? 0f : Time.time+pet.art.AttackSeconds;
                pet.next=Time.time+PetEvery[type];
                if(type==1) GameAudio.Action(GameAudio.Cue.EagleTalon,pet.position.x,1f,Mathf.Max(0f,lands-.06f));
                else if(type==3) GameAudio.Action(GameAudio.Cue.HyenaBite,pet.position.x,1f,Mathf.Max(0f,lands-.06f));
                return;
            }
            var was=pet.position;
            if(type==1) pet.position=Vector2.MoveTowards(pet.position,goal,dt*PetSpeed[1]);
            else if((goal-pet.position).sqrMagnitude>.0025f)   // between bites on to its own place in the ring
            {
                // a step or two on the spot, with the enemy within its reach: it walks them
                float far=(goal-pet.position).magnitude;
                pet.strolling=there && target && far<(pet.strolling ? 1f : pet.going ? 0f : .6f);
                pet.going=true;
                var aim=pet.legs.Aim(ref pet.position,goal,At);
                pet.position=SummonLegs.Hold(pet.position,Vector2.MoveTowards(pet.position,aim,dt*(pet.strolling ? SummonStride.StrollPace : PetSpeed[type])));
            }
            else pet.going=pet.strolling=false;
            float went=pet.position.x-was.x;
            if(Mathf.Abs(went)>.002f && (look==0f || type>=2 && !pet.strolling)) look=went;   // it runs the way it looks
            if(look==0f) look=p.Facing;
            pet.art.Face(look);
        }

        /// 豪猪: three quills off the fan it has thrown over its head, one over another, level and straight; each stops in the first it meets.
        void Volley(Pet pet)
        {
            float face=pet.art.Renderer.flipX ? -1f : 1f, s=DepthBody.Scale(pet.position.y);
            int total=Mathf.RoundToInt(PetDamage[2]*pet.power);
            var picture=SummonDrop.Clip(p.assets,PetArt[2],"quill").body[0];
            for(int i=0;i<3;i++)
            {
                var art=new GameObject("豪猪刺").AddComponent<SpriteRenderer>();
                art.transform.SetParent(effects,false);
                art.sprite=picture; art.flipX=face<0f;
                art.transform.localScale=Vector3.one*s;
                var q=new Quill{art=art,face=face,damage=total/3+(i<total%3 ? 1 : 0),height=(.38f+.17f*i)*s,
                    at=pet.position+new Vector2(face*(1.15f-.22f*(i==1 ? 0 : 1)-.12f*i)*s,0f)};
                quills.Add(q); SetQuill(q);
                LanVisual.Track(art);
            }
            GameAudio.Action(GameAudio.Cue.QuillVolley,pet.position.x);
        }
        static void SetQuill(Quill q)
        {
            q.art.transform.position=Floor.Point(q.at.x,q.at.y,q.height);
            q.art.sortingOrder=Floor.Order(q.at.y)+9;
        }
        void TickQuills(float dt)
        {
            for(int i=quills.Count-1;i>=0;i--)
            {
                var q=quills[i];
                float way=QuillSpeed*dt, from=q.at.x;
                q.at.x+=q.face*way; q.flown+=way;
                Enemy met=null;
                foreach(var e in Enemy.AttackTargets)
                {   // whoever stands on its row between where it was and where it is
                    if(!Valid(e) || e.Cage || Mathf.Abs(e.Depth-q.at.y)>.42f) continue;
                    float ahead=(e.X-from)*q.face;
                    if(ahead<-e.halfWidth-.6f || ahead>way+e.halfWidth*.6f || met && (met.X-e.X)*q.face<0f) continue;
                    met=e;
                }
                SetQuill(q);
                if(met) Deal(met,q.damage,HitType.Light,Element.None,null,DamageSource.Summon,knock:.2f,by:PlayMoves.Porcupine);
                if(!met && q.flown<QuillWay) continue;
                if(q.art) { LanVisual.End(q.art); Destroy(q.art.gameObject); }
                quills.RemoveAt(i);
            }
        }
    }
}
