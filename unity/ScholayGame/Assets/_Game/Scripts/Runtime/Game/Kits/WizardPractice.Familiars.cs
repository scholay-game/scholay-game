using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class WizardPractice
    {
        /// How one of them fights. 主创 12-23「狗应该是近战吧 怎么全是远程的攻击」: all of 热烈's summons walk up and strike by
        /// hand (tooth, paw, or whatever a puppet did as an enemy); nobody throws darts any more.
        sealed class Manner
        {
            internal float speed;           // its walk, world units a second
            internal float legs = 1f;       // a puppet: how much faster than drawn its walk plays at that speed (the others: SummonStride)
            internal float ahead;           // from its feet to where its teeth or its paw land
            internal int lands = -1;        // the frame of its attack that does (the clip's own impact frame goes first)
            internal float leap;            // how far it throws itself forward into the bite; it is back where it stood after it
            internal float knock = 1.3f;
            internal HitType type = HitType.Light;
            internal bool two;              // whoever stands right beside the one it strikes is caught too
            internal float shade;           // width of the dark patch under it
        }
        const string LionArt="relie-lion";
        const string CaptureArt="capture-spirit";   // the 收服之灵 of 12-08, drawn no more: a caught enemy is a puppet now
        static readonly Color BallRed=new Color32(170,53,62,255);
        static readonly string[] Dogs={"relie-shepherd","relie-doberman","relie-retriever"}, DogNames={"德牧","杜宾","金毛"};
        static readonly Manner[] DogManners={
            new(){speed=5.5f,ahead=.62f,leap=.5f,lands=5,two=true,shade=1.15f},
            new(){speed=5.5f,ahead=.55f,leap=.5f,lands=7,two=true,shade=1f},
            new(){speed=5.5f,ahead=.55f,leap=.5f,lands=6,two=true,shade=1.05f}};
        // 脏辫狮子: one swat that throws them back. 主创 12-23「狮子太小了 不够威武」: half as large again as it was drawn, a head
        // above 热烈 and the mechs
        const float LionScale=1.5f;
        static readonly Manner LionManner=new(){speed=3.2f,ahead=1.1f*LionScale,leap=.45f,knock=5.5f,type=HitType.Heavy,two=true,shade=2f*LionScale};

        sealed class Familiar
        {
            internal string name,art,sourceGuide;
            internal Manner manner;
            internal int gateLevel = 1;
            internal bool gated;      // out of the 召唤之门: its hits count with the gate's strength too
            internal float share = 1f;   // of its family's damage: the dogs share one move's between them
            internal string puppet;      // 傀儡: the prefix of the caught enemy's clips; it walks and strikes as it did, in the puppets' colour
            internal float scale = 1f;   // how much larger than its picture it is drawn (a puppet: as large as the enemy was)
            internal float size,nextShot,emergeUntil,emergeFacing;
            internal Vector2 at;
            internal Enemy prey;         // the one it is after; the pack spreads over the enemies there are
            internal float strikeAt,hitAt,strikeEnd;   // when its teeth close (0: not biting; hitAt keeps it), and when it moves again
            internal bool trailing;      // on its way back to 热烈
            internal bool strolling;     // 脏辫狮子 a step or two from its place: it walks them
            internal SpriteRenderer body;
            internal SummonSprite anim;
            internal GameObject root;
            internal readonly SummonLegs legs=new();
            internal bool follower;   // added by the passive (AddFollower): its fuse (FollowerFuse) ends it; the gate leaves it be
            internal WizardSpell? by;   // the move that keeps it out (its cooldown waits for it); null for the passive's
            internal float leaveAt;   // an active summon leaves then (SkillRules.SummonSeconds); 0: never by time
            internal Familiar Copy()=>new Familiar{name=name,art=art,manner=manner,puppet=puppet,scale=scale,size=size,sourceGuide=sourceGuide,gateLevel=gateLevel,gated=gated,share=share,follower=follower};
        }
        readonly List<Familiar> pets=new();
        readonly List<Familiar> lying=new();   // dogs whose time is up, lying down

        /// 宝贝球's catch as a puppet: the enemy's own body and moves. Nobody in particular, or a camp dummy: a 持盾机甲.
        static Familiar Puppet(Enemy caught)
        {
            bool real=caught && !caught.PracticeDummy;
            float scale=real ? caught.visualScale : Enemy.MobScale;
            float half=real ? caught.halfWidth : .45f*Enemy.MobScale;
            // in a hurry, legs and all: at an enemy's own walk half of its six seconds went by on the way
            const float Hurry=1.7f;
            return new Familiar{name=caught ? caught.Name : "随从",puppet=real ? caught.Look : "shieldmech",scale=scale,size=1f,
                sourceGuide=RunSkillTuning.Capture,
                manner=new Manner{speed=Hurry*(real ? caught.moveSpeed : Enemy.TunedMoveSpeed),legs=Hurry,ahead=half+.2f,shade=Mathf.Max(.75f*scale,half*1.6f)}};
        }

        int FamilyCount(string guide) => hero.AllGuideSkills ? 3 : RunSkillTuning.FamilyCount(hero.RunSkillLevel(guide));
        void SummonFamily(bool lion)
        {
            string guide = lion ? RunSkillTuning.Cats : RunSkillTuning.Dogs;
            var by=lion ? WizardSpell.Cats : WizardSpell.Dogs;
            int count=lion ? 1 : FamilyCount(guide);
            // 主创 12-22: more of them reach more enemies, but the family deals what its move does (its level's power), not that
            // times how many came
            float share=1f/count;
            bool called=false;   // one call for the family, as the first lands
            for(int i=0;i<count;i++)
            {
                var at=SummonLegs.Beside(At,Clamp(At+(lion ? new Vector2(hero.Facing*2.2f,.1f) : new Vector2((i-1)*.7f, (i%2==0?1:-1)*.38f))));
                string art=lion ? LionArt : Dogs[i];
                float leave=Time.time+SkillRules.SummonSeconds;
                var existing=pets.Find(pet=>pet.art==art && !pet.gated);
                if(existing!=null){existing.leaveAt=leave;existing.share=share;continue;}
                RestorePet(new Familiar{name=lion ? "脏辫狮子" : DogNames[i],art=art,manner=lion ? LionManner : DogManners[i],size=1f,scale=lion ? LionScale : 1f,
                    sourceGuide=guide,share=share,by=by,leaveAt=leave},at,0f,i*.13f);
                if(!called) { called=true; GameAudio.Action(lion ? GameAudio.Cue.LionCall : GameAudio.Cue.DogCall,at.x,1f,SummonDrop.FallSeconds+i*.13f); }
            }
        }
        const float PetExitTime=.28f;
        void RestorePet(Familiar pet,Vector2 at,float gateFacing=0f,float wait=0f)
        {
            pet.root=NewVisual(pet.name);
            pet.emergeFacing=gateFacing;
            pet.emergeUntil=gateFacing==0f?0f:Time.time+PetExitTime;
            pet.at=pet.puppet!=null || gateFacing!=0f ? at : Clamp(at+new Vector2(Random.Range(-.2f,.2f),Random.Range(-.12f,.12f)));
            pet.at=SummonLegs.Beside(at,pet.at);
            var assets=hero.assets;
            pet.anim=pet.puppet!=null
                ? SummonSprite.Create(pet.root.transform,pet.name,assets.Clip(pet.puppet+"-idle","shieldmech-idle"),assets.Clip(pet.puppet+"-move"),
                    assets.Clip(pet.puppet+"-attack"),null,null)
                : SummonSprite.Create(pet.root.transform,assets,pet.art,"随从");
            if(!pet.anim) { RemoveVisual(pet.root); return; }
            // drawn at the heroes' pixel size, a puppet at the enemy's; one that came out of the gate bigger is scaled with it
            pet.body=pet.anim.Renderer;
            pet.body.transform.localScale=Vector3.one*pet.size*pet.scale;
            pet.body.transform.localPosition=Vector3.zero;
            pet.body.flipX=(gateFacing!=0f ? gateFacing : hero.Facing)<0f;
            if(pet.puppet!=null && ActorLighting.PuppetMaterial) pet.body.sharedMaterial=ActorLighting.PuppetMaterial;
            pet.anim.StandOn(pet.manner.shade*pet.size);
            if(gateFacing==0f && pet.puppet==null) pet.anim.DropIn(SummonDrop.Clip(assets,pet.art,"appear"),wait);
            pet.nextShot=Mathf.Max(Time.time,pet.emergeUntil)+Random.Range(.05f,.2f);
            pets.Add(pet);MovePet(pet);
        }
        void MovePet(Familiar p)
        {
            float u=Mathf.Clamp01(1f-(p.emergeUntil-Time.time)/PetExitTime);
            float x=p.at.x+Leap(p);
            p.root.transform.position=Floor.Point(x,p.at.y,.22f*4f*u*(1f-u));
            p.root.transform.localScale=Vector3.one*DepthBody.Scale(p.at.y);
            p.body.sortingOrder=Floor.Order(p.at.y)+7;
            p.anim.Ground(x,p.at.y);
        }
        /// Off its feet in the last moment before the teeth close, back again by the end of the strike.
        static float Leap(Familiar p)
        {
            if(p.manner.leap<=0f || Time.time>=p.strikeEnd) return 0f;
            float to=p.hitAt-Time.time, far=to>0f ? 1f-Mathf.Clamp01(to/.16f) : 1f-Mathf.Clamp01((-to-.08f)/Mathf.Max(.05f,p.strikeEnd-p.hitAt-.08f));
            return (p.body.flipX ? -1f : 1f)*p.manner.leap*p.size*Mathf.SmoothStep(0f,1f,far);
        }
        /// Its time is up: the lion jumps out of the picture, a dog lies down, a puppet goes back into the ball's green light.
        void SendOff(Familiar p)
        {
            if(p.puppet!=null) Flash(p.at,Moss,.8f);
            else if(p.art==LionArt) SummonLeaving.Play(p.root.transform.parent,hero.assets,p.art,p.at.x,p.at.y,p.body.flipX,p.body.sortingOrder,p.manner.shade*p.size,p.size*p.scale);
            else { p.anim.Die(); lying.Add(p); return; }
            RemoveVisual(p.root);
        }
        /// The enemy this one goes for: one that few of those before it in the pack are after, then the nearest.
        Enemy Prey(int index)
        {
            var p=pets[index]; Enemy best=null; float least=float.PositiveInfinity;
            foreach(var e in Enemy.AttackTargets)
            {
                if(!e || !e.Alive || e.Cage) continue;
                float away=Distance(p.at,AtEnemy(e));
                if(away>12f*12f) continue;
                if(e==p.prey) away*=.5f;   // it does not turn back half way for one a step nearer
                for(int k=0;k<index;k++) if(pets[k].prey==e) away+=1000f;
                if(away<least) { least=away; best=e; }
            }
            return best;
        }
        void TickPets()
        {
            for(int i=pets.Count-1;i>=0;i--)
            {   // 主创 12-21: an active summon leaves after SkillRules.SummonSeconds; one whose object is gone (a fuse) drops out
                var gone=pets[i];
                if(!gone.root) pets.RemoveAt(i);
                else if(gone.leaveAt>0f && Time.time>=gone.leaveAt) { pets.RemoveAt(i); SendOff(gone); }
            }
            for(int i=lying.Count-1;i>=0;i--) if(!lying[i].root || lying[i].anim.DeathDone) { if(lying[i].root) RemoveVisual(lying[i].root); lying.RemoveAt(i); }
            int behind=0;
            for(int i=0;i<pets.Count;i++)
            {
                var p=pets[i];
                if(p.emergeFacing!=0f)
                {
                    float out_=Mathf.Min(Time.deltaTime,Mathf.Max(0f,p.emergeUntil-Time.time+Time.deltaTime));
                    p.at=SummonLegs.Hold(p.at,Clamp(p.at+Vector2.right*p.emergeFacing*2.9f*out_));
                    MovePet(p);
                    if(Time.time>=p.emergeUntil) p.emergeFacing=0f;
                    continue;
                }
                if(p.anim.Arriving) { MovePet(p); continue; }
                if(p.strikeAt>0f && Time.time>=p.strikeAt) Land(p);
                p.prey=Prey(i);
                if(Time.time<p.strikeEnd) { MovePet(p); continue; }
                Vector2 goal; float near, look=0f;
                if(p.prey)
                {
                    int slot=0;
                    for(int k=0;k<i;k++) if(pets[k].prey==p.prey) slot++;
                    goal=SummonLegs.Beside(AtEnemy(p.prey),SummonSlots.Around(p.prey,slot,hero.X,p.prey.halfWidth+3f,p.manner.ahead*p.size));
                    near=.12f; look=p.prey.X-p.at.x; p.trailing=true;
                }
                else
                {   // nobody to fight: after 热烈
                    goal=SummonSlots.Follow(hero.X,hero.Depth,hero.Facing,behind);
                    goal.x-=hero.Facing*(.45f*behind+++Mathf.Max(0f,p.manner.shade*p.size-1.2f)*.6f);   // long bodies need more room than the slots leave
                    goal=p.legs.Follow(At,Clamp(goal));
                    float back=(goal-p.at).magnitude;
                    if(back>.8f) p.trailing=true; else if(back<.1f) p.trailing=false;
                    near=p.trailing ? .1f : .8f;
                }
                var way=goal-p.at;
                if(way.magnitude>near)
                {
                    // one left far behind hurries
                    float hurry=!p.prey && way.magnitude>3f ? 1.7f : 1f, speed=p.manner.speed*hurry;
                    // within reach of what it is after: the last step or two on a walk
                    p.strolling=p.art==LionArt && p.prey && Mathf.Abs(way.x)<=.3f && Mathf.Abs(way.y)<=.24f;
                    if(p.strolling) speed=SummonStride.StrollPace;
                    p.anim.MoveRate=p.manner.legs*hurry;
                    var was=p.at; var aim=p.legs.Aim(ref p.at,goal,At);
                    p.at=SummonLegs.Hold(p.at,Vector2.MoveTowards(p.at,aim,Time.deltaTime*speed));
                    if(Mathf.Abs(p.at.x-was.x)>.002f) look=p.at.x-was.x;
                }
                else if(!p.prey) look=hero.Facing;
                p.anim.Face(look);
                MovePet(p);
                if(!p.prey || Time.time<p.nextShot || Mathf.Abs(way.x)>.3f || Mathf.Abs(way.y)>.24f) continue;
                p.anim.Face(p.prey.X-p.at.x);
                p.anim.Attack();
                p.nextShot=Time.time+StrikeEvery;
                p.strikeAt=p.hitAt=Time.time+p.anim.HitSeconds(p.manner.lands);
                p.strikeEnd=Time.time+p.anim.AttackSeconds;
                if(p.puppet!=null) GameAudio.Action(GameAudio.Cue.EnemySwipe,p.at.x,1f,0f,.8f);
                else
                {
                    bool lion=p.art==LionArt;
                    GameAudio.Action(lion ? GameAudio.Cue.LionPaw : GameAudio.Cue.DogBite,p.at.x,1f,Mathf.Max(0f,p.anim.HitSeconds(p.manner.lands)-(lion ? .08f : .06f)));
                }
            }
        }
        const float StrikeEvery=.95f;   // from the first bite on: as many in its 15 s as darts flew before (12-23)
        /// The teeth close, the paw comes down: whoever is there now is hit, the one it went for first.
        void Land(Familiar p)
        {
            p.strikeAt=0f;
            float face=p.body.flipX ? -1f : 1f;
            var mouth=new Vector2(p.at.x+face*(p.manner.ahead+p.manner.leap*.4f)*p.size,p.at.y);
            bool There(Enemy e) => e && e.Alive && !e.Cage && Mathf.Abs(e.X-mouth.x)<=e.halfWidth+.5f && Mathf.Abs(e.Depth-mouth.y)<=.55f;
            var first=There(p.prey) ? p.prey : null; Enemy second=null; float one=float.PositiveInfinity, other=float.PositiveInfinity;
            if(!first) foreach(var e in Enemy.AttackTargets) if(There(e) && Distance(mouth,AtEnemy(e))<one) { one=Distance(mouth,AtEnemy(e)); first=e; }
            if(!first) return;
            if(p.manner.two) foreach(var e in Enemy.AttackTargets)
                if(e!=first && e && e.Alive && !e.Cage && Mathf.Abs(e.X-first.X)<=BesideX && Mathf.Abs(e.Depth-first.Depth)<=BesideDepth
                    && Distance(mouth,AtEnemy(e))<other) { other=Distance(mouth,AtEnemy(e)); second=e; }
            float power=RunSkillTuning.Power(hero,p.sourceGuide)*p.share*RunSkillTuning.Power(p.gateLevel)*
                (p.gated ? RunSkillTuning.StrengthOf(RunSkillTuning.Recall) : 1f);
            int damage=Mathf.Max(1,Mathf.RoundToInt(10*p.size*power));
            foreach(var e in new[]{first,second}) if(e)
                Hit(e,damage,Element.None,p.manner.type,source:DamageSource.Summon,knock:p.manner.knock,from:p.at.x,move:p.gated ? RunSkillTuning.Recall : p.sourceGuide);
        }
        const float BesideX=1.5f, BesideDepth=.6f;   // how close beside the one it strikes a second one must stand
        List<Familiar> RecallPets()
        {
            var result=new List<Familiar>();
            int gateLevel = hero.RunSkillLevel(RunSkillTuning.Recall);
            for(int i=pets.Count-1;i>=0;i--)
            {
                var pet=pets[i];
                // the passive's followers keep their fuse and stay (FollowerFuse); one already gone is skipped
                if(pet.follower && pet.root) continue;
                pets.RemoveAt(i);
                if(!pet.root) continue;
                pet.gateLevel = gateLevel; pet.gated = true;
                var returning=pet.Copy();
                if(Random.value<.5f) result.Add(pet.Copy());
                else returning.size+=.45f;
                result.Add(returning);RemoveVisual(pet.root);
            }
            result.Reverse();return result;
        }
        // 被动「多一个随从」(PlayerController.AddFollower): the summon core's 宝贝球 catches the enemy that fell; like any
        // caught enemy it fights on for her as a puppet.
        internal int Followers
        {
            get { int count=0; foreach(var pet in pets) if(pet.follower) count++; return count; }
        }

        internal bool AddFollower(Enemy victim)
        {
            if(!hero || !Active) return false;
            var at=victim ? AtEnemy(victim) : Clamp(At-Vector2.right*hero.Facing*.6f);
            var made=Puppet(victim); made.follower=true;
            RestorePet(made,at);
            lastFollower=made.root;   // PlayerController.AddFollower lights its fuse (LastFollower)
            Flash(at,Moss,1.1f);
            return true;
        }

        GameObject lastFollower;
        internal GameObject LastFollower => lastFollower;

        /// Its fuse ran out (FollowerFuse): off the list and off the guests' screens; the fuse destroys the object.
        internal void DropFollower(GameObject follower)
        {
            if(!follower) return;
            if(lastFollower==follower) lastFollower=null;
            int i=pets.FindIndex(pet=>pet.root==follower);
            if(i>=0) pets.RemoveAt(i);
            RemoveVisual(follower);
        }

        /// She walks into another room alone: her summons are gone at once, 召唤之门 lets no more out, and all of them can be called again.
        internal void SendSummonsAway()
        {
            foreach(var pet in pets) RemoveVisual(pet.root);
            foreach(var pet in lying) RemoveVisual(pet.root);
            pets.Clear(); lying.Clear(); lastFollower=null;
            if(gates.Remove(WizardSpell.Recall,out var door)) door.cut=true;
            foreach(var spell in new[]{WizardSpell.Capture,WizardSpell.Cats,WizardSpell.Dogs,WizardSpell.Recall})
                if(skills.TryGetValue(spell,out var skill)) skill.Refund();
        }

        internal void ClearFollowers()
        {
            for(int i=pets.Count-1;i>=0;i--) if(pets[i].follower) { RemoveVisual(pets[i].root); pets.RemoveAt(i); }
            lastFollower=null;
        }

        internal static bool CanCapture(Enemy target) => target && !target.Cage && !target.isBoss && !target.Held && target.OnHeld == null;

        IEnumerator ThrowBall()
        {
            int level = hero.RunSkillLevel(RunSkillTuning.Capture);
            float chance = hero.AllGuideSkills ? .65f : RunSkillTuning.CaptureChance(level);
            var root=NewVisual("宝贝球");
            var orb=Draw(root.transform,"收服球","shot-schoolbag-ball",BallRed,.48f,SpriteFactory.Kind.Circle);
            LanVisual.Track(root.transform);
            var pos=At;float face=hero.Facing;
            for(float t=0;t<1.3f && Active;t+=Time.deltaTime)
            {
                float old=pos.x;pos.x+=face*Time.deltaTime*8f;
                Place(orb,pos,.64f+Mathf.Sin(Mathf.Min(1,t*2f)*Mathf.PI)*.36f);
                Enemy target=null;
                foreach(var e in Enemy.AttackTargets)
                    if(e && e.Alive && e.X+e.halfWidth>=Mathf.Min(old,pos.x) && e.X-e.halfWidth<=Mathf.Max(old,pos.x)
                        && Mathf.Abs(pos.y-e.Depth)<.48f)
                    {
                        if(e.LetsPast) { Hit(e, Mathf.RoundToInt(5 * RunSkillTuning.Power(level))); continue; }   // a crate: it flies on
                        target=e;break;
                    }
                if(target)
                {
                    bool capturable = CanCapture(target);
                    if(capturable && Random.value < chance)
                    {
                        var model=Puppet(target);
                        model.by=WizardSpell.Capture; model.leaveAt=Time.time+SkillRules.SummonSeconds;   // an active summon: 15 s
                        RestorePet(model,AtEnemy(target));Flash(pos,Moss,1.2f);
                        if(!target.PracticeDummy)
                        {
                            if (target.Body.shadow) Destroy(target.Body.shadow.gameObject);
                            target.gameObject.SetActive(false);
                            Destroy(target.gameObject);
                        }
                        GameAudio.Action(GameAudio.Cue.Bounty,hero.X,1.2f);
                    }
                    else
                    {
                        Hit(target, Mathf.RoundToInt(5 * RunSkillTuning.Power(level)));
                        GameAudio.Action(GameAudio.Cue.Denied,hero.X);
                    }
                    break;
                }
                yield return null;
            }
            RemoveVisual(root);
        }
    }
}
