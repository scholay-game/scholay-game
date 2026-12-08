using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class WizardPractice
    {
        sealed class Familiar
        {
            internal string name,art,sourceGuide;
            internal int gateLevel = 1;
            internal Sprite captured;
            internal float size,nextShot,emergeUntil,emergeFacing;
            internal Vector2 at;
            internal SpriteRenderer body;
            internal SummonSprite anim;   // the PixelLab cat, dog or 收服之灵 (a caught enemy); null only when that art is missing
            internal GameObject root;
            internal bool follower;   // added by the passive (AddFollower); a recall through the gate keeps it one (not its twin)
            internal Familiar Copy()=>new Familiar{name=name,art=art,captured=captured,size=size,sourceGuide=sourceGuide,gateLevel=gateLevel,follower=follower};
        }
        readonly List<Familiar> pets=new();
        static readonly string[] Cats={"persian","blue","siamese"},Dogs={"shepherd","doberman","retriever"};
        static readonly string[] CatNames={"波斯猫","蓝猫","暹罗猫"},DogNames={"德牧","杜宾","金毛"};
        static readonly Color[] Rasta={new Color32(170,53,62,255),new Color32(122,153,86,255),new Color32(214,166,64,255)};
        // 收服之灵: what the 宝贝球 turns a caught enemy into (PixelLab, 12-08). Drawn 1:1 like the cats and dogs, from one
        // sheet (Sprites/relie-capture-spirit): frames 0–7 idle, 8–15 gliding, 16–24 its lunge, 25–32 forming out of the
        // ball's mist. Its striped scarf is the Rasta mark that three code-drawn ribbons used to be. Co-op guests find its
        // frames by name (ResolveSprite).
        const string CaughtArt="shot-orb", CaptureArt="capture-spirit";
        static LayeredClip[] captureClips;
        static SummonSprite CaptureSpirit(Transform parent)
        {
            if(captureClips==null)
            {
                var frames=Motion(CaptureArt);
                LayeredClip Clip(int from,int count,float seconds)
                {
                    var clip=ScriptableObject.CreateInstance<LayeredClip>();
                    clip.hideFlags=HideFlags.DontUnloadUnusedAsset;
                    clip.body=new Sprite[count]; System.Array.Copy(frames,from,clip.body,0,count);
                    clip.frameSeconds=new float[count]; for(int i=0;i<count;i++) clip.frameSeconds[i]=seconds;
                    return clip;
                }
                captureClips=frames.Length>=33 ? new[]{Clip(0,8,.12f),Clip(8,8,.085f),Clip(16,9,.07f),Clip(25,8,.075f)} : new LayeredClip[0];
            }
            return captureClips.Length==0 ? null
                : SummonSprite.Create(parent,"收服之灵",captureClips[0],captureClips[1],captureClips[2],null,captureClips[3]);
        }
        int FamilyCount(string guide) => hero.AllGuideSkills ? 3 : RunSkillTuning.FamilyCount(hero.RunSkillLevel(guide));
        void SummonFamily(bool feline)
        {
            var kinds=feline?Cats:Dogs; var names=feline?CatNames:DogNames;
            string guide = feline ? RunSkillTuning.Cats : RunSkillTuning.Dogs;
            for(int i=0;i<FamilyCount(guide);i++)
            {
                var at=Clamp(At+new Vector2((i-1)*.7f, (i%2==0?1:-1)*.38f));
                string art="relie-practice-"+kinds[i];
                var existing=pets.Find(pet=>pet.art==art);
                if(existing!=null){existing.at=at;existing.nextShot=Time.time+.1f;continue;}
                RestorePet(new Familiar{name=names[i],art=art,size=1f,sourceGuide=guide},at);
            }
        }
        const float PetExitTime=.28f;
        void RestorePet(Familiar pet,Vector2 at,float gateFacing=0f)
        {
            pet.root=NewVisual(pet.name);
            pet.emergeFacing=gateFacing;
            pet.emergeUntil=gateFacing==0f?0f:Time.time+PetExitTime;
            pet.at=gateFacing==0f?Clamp(at+new Vector2(Random.Range(-.27f,.27f),Random.Range(-.2f,.2f))):at;
            float worldWidth=.77f*pet.size;
            bool caught=pet.art==CaughtArt, forming=caught && gateFacing==0f;
            pet.anim=caught ? CaptureSpirit(pet.root.transform)
                : SummonSprite.Create(pet.root.transform,hero.assets,"relie-"+pet.art.Replace("relie-practice-",""),"随从");
            if(pet.anim)
            {   // drawn at the heroes' pixel size; a recalled pet that came back bigger is scaled with it
                pet.body=pet.anim.Renderer;
                pet.body.transform.localScale=Vector3.one*pet.size;
                pet.body.transform.localPosition=Vector3.zero;
                pet.body.flipX=gateFacing<0f;
                if(forming) pet.anim.Appear();   // caught just now: it takes shape out of the ball's mist
            }
            else
            {   // its art is missing: a caught enemy's own frozen frame, or the drawn stand-in
                pet.body=Draw(pet.root.transform,"随从",pet.art,new Color(.79f,.76f,.71f),.72f,SpriteFactory.Kind.Blob);
                if(pet.captured)pet.body.sprite=pet.captured;
                pet.body.flipX=gateFacing<0f;
                pet.body.transform.localScale=Vector3.one*(worldWidth/pet.body.sprite.bounds.size.x);
                pet.body.transform.localPosition=new Vector3(0,.24f-pet.body.sprite.bounds.min.y*pet.body.transform.localScale.y);
                // co-op guests find the frame by name (GameAssets.BodyFrame); a SummonSprite tracks itself
                LanVisual.Track(pet.root.transform);
            }
            float formed=forming && pet.anim ? pet.anim.AppearSeconds : 0f;   // no shots before it has formed
            pet.nextShot=Mathf.Max(Time.time+formed,pet.emergeUntil)+Random.Range(.15f,.44f);
            pets.Add(pet);MovePet(pet);
        }
        void MovePet(Familiar p)
        {
            float u=Mathf.Clamp01(1f-(p.emergeUntil-Time.time)/PetExitTime);
            p.root.transform.position=Floor.Point(p.at.x,p.at.y,.22f*4f*u*(1f-u));
            p.body.sortingOrder=Floor.Order(p.at.y)+7;
        }
        void TickPets()
        {
            for(int i=0;i<pets.Count;i++)
            {
                var p=pets[i];
                if(p.emergeFacing!=0f)
                {
                    float step=Mathf.Min(Time.deltaTime,Mathf.Max(0f,p.emergeUntil-Time.time+Time.deltaTime));
                    p.at=Clamp(p.at+Vector2.right*p.emergeFacing*2.9f*step);MovePet(p);
                    if(Time.time>=p.emergeUntil) p.emergeFacing=0f;
                    continue;
                }
                var e=Nearest(p.at,12f);
                if(!e)continue;
                var to=AtEnemy(e);
                if(Distance(p.at,to)>5.8f*5.8f){p.at=Vector2.MoveTowards(p.at,to,Time.deltaTime*2.1f);MovePet(p);}
                p.body.flipX=to.x<p.at.x;
                if(Time.time<p.nextShot)continue;
                p.nextShot=Time.time+1.02f;
                if(p.anim)p.anim.Attack();
                float power = RunSkillTuning.Power(hero.RunSkillLevel(p.sourceGuide)) * RunSkillTuning.Power(p.gateLevel);
                StartCoroutine(Seeker(p.at,e,Rasta[i%3],Mathf.RoundToInt(10*p.size*power)));
            }
        }
        IEnumerator Seeker(Vector2 pos,Enemy target,Color color,int damage)
        {
            var root=NewVisual("随从飞弹");var projectile=Draw(root.transform,"飞弹","shot-homing",color,.43f,SpriteFactory.Kind.Bullet);
            LanVisual.Track(root.transform);
            float end=Time.time+2.2f;
            while(Active && Time.time<end)
            {
                if(!target || !target.Alive)target=Nearest(pos,8f);
                if(!target)break;
                var destination=AtEnemy(target);
                pos=Vector2.MoveTowards(pos,destination,8f*Time.deltaTime);
                Place(projectile,pos,.60f);
                if(Distance(pos,destination)<.07f)
                {Hit(target,damage,Element.Life,source:DamageSource.Summon);Flash(pos,color,.55f);break;}
                yield return null;
            }
            RemoveVisual(root);
        }
        List<Familiar> RecallPets()
        {
            var result=new List<Familiar>();
            int gateLevel = hero.RunSkillLevel(RunSkillTuning.Recall);
            foreach(var pet in pets)
            {
                pet.gateLevel = gateLevel;
                var returning=pet.Copy();
                if(Random.value<.5f)
                {
                    var twin=pet.Copy();
                    twin.follower=false;   // the passive's followers stay at most MaxFollowers; the gate's twin is the gate's own
                    result.Add(twin);
                }
                else returning.size+=.45f;
                result.Add(returning);RemoveVisual(pet.root);
            }
            pets.Clear();return result;
        }
        // 被动「多一个随从」(PlayerController.AddFollower): the summon core's 宝贝球 catches the enemy that fell; like any
        // caught enemy it becomes a 收服之灵 and fights as a familiar.
        internal int Followers
        {
            get { int count=0; foreach(var pet in pets) if(pet.follower) count++; return count; }
        }

        internal bool AddFollower(Enemy victim)
        {
            if(!hero || !Active) return false;
            var view=victim ? victim.GetComponent<LayeredCharacterView>() : null;
            var art=victim ? victim.IdleFrame ?? (view && view.clip && view.clip.FrameCount>0 ? view.clip.body[0] : null) : null;
            var at=victim ? AtEnemy(victim) : Clamp(At-Vector2.right*hero.Facing*.6f);
            RestorePet(new Familiar{name=victim ? victim.Name : "随从",art=CaughtArt,captured=art,size=1f,
                sourceGuide=RunSkillTuning.Capture,follower=true},at);
            Flash(at,Moss,1.1f);
            return true;
        }

        internal void ClearFollowers()
        {
            for(int i=pets.Count-1;i>=0;i--) if(pets[i].follower) { RemoveVisual(pets[i].root); pets.RemoveAt(i); }
        }

        internal static bool CanCapture(Enemy target) => target && !target.isBoss && !target.Held && target.OnHeld == null;

        IEnumerator ThrowBall()
        {
            int level = hero.RunSkillLevel(RunSkillTuning.Capture);
            float chance = hero.AllGuideSkills ? .65f : RunSkillTuning.CaptureChance(level);
            var root=NewVisual("宝贝球");
            var orb=Draw(root.transform,"收服球","shot-schoolbag-ball",Rasta[0],.48f,SpriteFactory.Kind.Circle);
            LanVisual.Track(root.transform);
            var pos=At;float face=hero.Facing;
            for(float t=0;t<1.3f && Active;t+=Time.deltaTime)
            {
                float old=pos.x;pos.x+=face*Time.deltaTime*8f;
                Place(orb,pos,.64f+Mathf.Sin(Mathf.Min(1,t*2f)*Mathf.PI)*.36f);
                Enemy target=null;
                foreach(var e in Enemy.AttackTargets)
                    if(e && e.Alive && e.X+e.halfWidth>=Mathf.Min(old,pos.x) && e.X-e.halfWidth<=Mathf.Max(old,pos.x)
                        && Mathf.Abs(pos.y-e.Depth)<.48f){target=e;break;}
                if(target)
                {
                    bool capturable = CanCapture(target);
                    if(capturable && Random.value < chance)
                    {
                        var view=target.GetComponent<LayeredCharacterView>();
                        var art=target.PracticeDummy?GameSprites.Get("camp-training-dummy"):
                            view && view.clip && view.clip.FrameCount>0 ?
                                view.clip.body[Mathf.Clamp(view.frame,0,view.clip.FrameCount-1)] : null;
                        var model=new Familiar{name=target.Name,art=CaughtArt,captured=art,size=1f,sourceGuide=RunSkillTuning.Capture};
                        RestorePet(model,AtEnemy(target));Flash(pos,Moss,1.2f);
                        if(!target.PracticeDummy)
                        {
                            if (target.Body.shadow) Destroy(target.Body.shadow.gameObject);
                            target.gameObject.SetActive(false);
                            Destroy(target.gameObject);
                        }
                        hero.Say(target.PracticeDummy?"收服成功 · 获得训练替身":"收服成功");
                    }
                    else
                    {
                        Hit(target, Mathf.RoundToInt(5 * RunSkillTuning.Power(level)));
                        hero.Say(capturable ? "宝贝球未收服" : "此目标不可收服");
                    }
                    break;
                }
                yield return null;
            }
            RemoveVisual(root);
        }
    }
}
