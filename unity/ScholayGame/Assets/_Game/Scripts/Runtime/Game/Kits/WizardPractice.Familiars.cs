using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class WizardPractice
    {
        sealed class Familiar
        {
            internal string name,art;
            internal Sprite captured;
            internal float size,nextShot,emergeUntil,emergeFacing;
            internal Vector2 at;
            internal SpriteRenderer body;
            internal SummonSprite anim;   // the PixelLab cat or dog; null for a captured enemy (its own frozen frame)
            internal GameObject root;
            internal Familiar Copy()=>new Familiar{name=name,art=art,captured=captured,size=size};
        }
        readonly List<Familiar> pets=new();
        static readonly string[] Cats={"persian","blue","siamese"},Dogs={"shepherd","doberman","retriever"};
        static readonly string[] CatNames={"波斯猫","蓝猫","暹罗猫"},DogNames={"德牧","杜宾","金毛"};
        static readonly Color[] Rasta={new Color32(170,53,62,255),new Color32(122,153,86,255),new Color32(214,166,64,255)};
        // Regular study teaches rank one. Practice and developer rooms showcase every breed.
        int FamiliarRank => hero && hero.AllGuideSkills ? 3 : 1;
        void SummonFamily(bool feline)
        {
            var kinds=feline?Cats:Dogs; var names=feline?CatNames:DogNames;
            for(int i=0;i<FamiliarRank;i++)
            {
                var at=Clamp(At+new Vector2((i-1)*.7f, (i%2==0?1:-1)*.38f));
                string art="relie-practice-"+kinds[i];
                var existing=pets.Find(pet=>pet.art==art);
                if(existing!=null){existing.at=at;existing.nextShot=Time.time+.1f;continue;}
                RestorePet(new Familiar{name=names[i],art=art,size=1f},at);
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
            pet.anim=pet.captured?null:SummonSprite.Create(pet.root.transform,hero.assets,
                "relie-"+pet.art.Replace("relie-practice-",""),"随从");
            if(pet.anim)
            {   // drawn at the heroes' pixel size; a recalled pet that came back bigger is scaled with it
                pet.body=pet.anim.Renderer;
                pet.body.transform.localScale=Vector3.one*pet.size;
                pet.body.transform.localPosition=Vector3.zero;
                pet.body.flipX=gateFacing<0f;
            }
            else
            {
                pet.body=Draw(pet.root.transform,"随从",pet.art,new Color(.79f,.76f,.71f),.72f,SpriteFactory.Kind.Blob);
                if(pet.captured)pet.body.sprite=pet.captured;
                pet.body.flipX=gateFacing<0f;
                pet.body.transform.localScale=Vector3.one*(worldWidth/pet.body.sprite.bounds.size.x);
                pet.body.transform.localPosition=new Vector3(0,.24f-pet.body.sprite.bounds.min.y*pet.body.transform.localScale.y);
                for(int i=0;i<3;i++)
                {
                    var ribbon=WorldUtil.Rect(pet.root.transform,"拉斯塔配色",Vector3.zero,
                        new Vector2(worldWidth*.46f,.047f),Rasta[i],Floor.Order(at.y)+9);
                    ribbon.transform.localPosition=new Vector3(0,.26f-.05f*i,0);
                }
            }
            pet.nextShot=Mathf.Max(Time.time,pet.emergeUntil)+Random.Range(.15f,.44f);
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
                StartCoroutine(Seeker(p.at,e,Rasta[i%3],Mathf.RoundToInt(10*p.size)));
            }
        }
        IEnumerator Seeker(Vector2 pos,Enemy target,Color color,int damage)
        {
            var root=NewVisual("随从飞弹");var projectile=Draw(root.transform,"飞弹","shot-homing",color,.43f,SpriteFactory.Kind.Bullet);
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
            foreach(var pet in pets)
            {
                var returning=pet.Copy();
                if(Random.value<.5f) result.Add(pet.Copy());
                else returning.size+=.45f;
                result.Add(returning);RemoveVisual(pet.root);
            }
            pets.Clear();return result;
        }
        IEnumerator ThrowBall()
        {
            var root=NewVisual("宝贝球");
            var orb=Draw(root.transform,"收服球","shot-schoolbag-ball",Rasta[0],.48f,SpriteFactory.Kind.Circle);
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
                    if(Random.value<.20f+.15f*FamiliarRank)
                    {
                        var view=target.GetComponent<LayeredCharacterView>();
                        var art=target.PracticeDummy?GameSprites.Get("camp-training-dummy"):
                            view && view.clip && view.clip.FrameCount>0 ?
                                view.clip.body[Mathf.Clamp(view.frame,0,view.clip.FrameCount-1)] : null;
                        var model=new Familiar{name=target.Name,art="shot-orb",captured=art,size=1f};
                        RestorePet(model,AtEnemy(target));Flash(pos,Moss,1.2f);
                        if(!target.PracticeDummy){target.gameObject.SetActive(false);Destroy(target.gameObject);}
                        hero.Say(target.PracticeDummy?"收服成功 · 获得训练替身":"收服成功");
                    }
                    else {Hit(target,5);hero.Say("宝贝球未收服");}
                    break;
                }
                yield return null;
            }
            RemoveVisual(root);
        }
    }
}
