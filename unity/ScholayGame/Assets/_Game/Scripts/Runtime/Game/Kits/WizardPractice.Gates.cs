using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class PlayerController
    {
        internal void ShowWizardToss(float progress)
        {
            if(c.cast) Frame(c.cast,Mathf.RoundToInt(Mathf.Clamp01(progress)*(c.cast.FrameCount-1)));
        }
    }
    internal sealed partial class WizardPractice
    {
        sealed class GateState
        {
            internal const float Span=2.64f, Skew=4.50f;
            internal Vector2 at;
            internal readonly float facing,castDepth;
            internal int glyph;
            internal GateState(Vector2 cast,float face)
            {
                facing=face;
                float center=Mathf.Clamp(cast.y,DepthBody.MinDepth+Span*.5f,DepthBody.MaxDepth-Span*.5f);
                castDepth=Mathf.Clamp(cast.y,center-Span*.34f,center+Span*.34f);
                at=new Vector2(cast.x+face*(1.65f-Skew*(castDepth-center)/Span),center);
            }
            internal Vector2 Mouth(float depth)
            {
                depth=Mathf.Clamp(depth,at.y-Span*.5f,at.y+Span*.5f);
                return new Vector2(at.x+facing*Skew*(depth-at.y)/Span,depth);
            }
            internal Vector2 Exit(int index)
            {
                return Mouth(index%3==0?castDepth:at.y+(index%3==1?-.28f:.28f)*Span);
            }
        }
        const string GateArt="spirit-gate";
        readonly Dictionary<WizardSpell,GateState> gates=new();
        IEnumerator Gate(WizardSpell spell)
        {
            var g=new GateState(At,hero.Facing);
            gates[spell]=g;
            Color color=spell switch {WizardSpell.FireGate=>Ember,WizardSpell.Wood=>Moss,
                WizardSpell.TalismanGate=>new Color32(192,155,73,255),WizardSpell.TrigramGate=>Bone,
                WizardSpell.ElementGate=>Tide,_=>Violet};
            var door=NewVisual(spell+" · 移动的门");
            var art=new GateView(door.transform,g,Motion(GateArt),Color.Lerp(Color.white,color,.30f));
            float time=0f,beat=.32f;
            var recalled=spell==WizardSpell.Recall?RecallPets():null;
            LanVisual.Track(door.transform);   // co-op guests draw the door too; they cut its strips by name (ResolveSprite)
            if(spell==WizardSpell.Wood) StartForm(spell,14f,g);
            int released=0,volley=0;
            bool driven=spell==WizardSpell.ElementGate;   // the element gate fires only while J is held or mashed
            if(driven && !FireSupply.Begin(hero,skills[spell],"zebra.ustadi.rapid",38,"发",7f,.18f,
                _=>Orb(g.Exit(volley++),g.facing,Tide),()=>{ if(gates.TryGetValue(spell,out var open) && open==g) gates.Remove(spell); }))
            { gates.Remove(spell); RemoveVisual(door); yield break; }
            while(Active && (time<7f || recalled!=null && released<recalled.Count) &&
                gates.TryGetValue(spell,out var current) && current==g)
            {
                float dt=Time.deltaTime;time+=dt;
                g.at.x=Mathf.Clamp(g.at.x+g.facing*1.12f*dt,hero.minX+GateState.Skew*.5f,hero.maxX-GateState.Skew*.5f);
                door.transform.position=Floor.Point(g.at.x,g.at.y);
                art.SetPose(time<.14f?0:time<.32f?1:2+((int)((time-.32f)*2f)%2));
                if(time>=beat)
                {
                    switch(spell)
                    {
                        case WizardSpell.FireGate: StartCoroutine(BurningTrail(g.at,g.facing)); break;
                        case WizardSpell.Recall:
                            if(released<recalled.Count)
                            { RestorePet(recalled[released],g.Exit(released),g.facing); released++; }
                            break;
                    }
                    beat+=spell==WizardSpell.Recall ? .09f : spell==WizardSpell.ElementGate ? .18f : .5f;
                }
                yield return null;
            }
            if(gates.TryGetValue(spell,out var last) && last==g) gates.Remove(spell);
            if(driven && hero.TryGetComponent<FireSupply>(out var supply) && supply.IsUsing(skills[spell])) supply.End();
            RemoveVisual(door);
        }
        IEnumerator BurningTrail(Vector2 at,float facing)
        {
            var zone=NewVisual("火门余烬");
            for(int i=0;i<5;i++)
            {
                float u=i*.25f-.5f;
                var scorch=DrawLoop(zone.transform,"灼痕","ground-fire","tele-ring",Color.white,1.5f,SpriteFactory.Kind.Ring);
                Place(scorch,at+new Vector2(facing*GateState.Skew*u,GateState.Span*u),.04f,1);
            }
            for(int i=0;i<10 && Active;i++)
            {
                foreach(var enemy in Enemy.AttackTargets.ToArray())
                {
                    if(!enemy || !enemy.Alive || enemy.Height>.40f) continue;
                    float u=(enemy.Depth-at.y)/GateState.Span;
                    if(Mathf.Abs(u)>.54f || Mathf.Abs(enemy.X-(at.x+facing*GateState.Skew*u))>.73f+enemy.halfWidth) continue;
                    Hit(enemy,5,Element.Fire,status:StatusDef.Burn);
                }
                yield return new WaitForSeconds(.6f);
            }
            RemoveVisual(zone);
        }
        IEnumerator Impact(Vector2 at,bool lava,float power)
        {
            const float top=5.2f;
            Color color=lava?Ember:Violet;
            var root=NewVisual(lava?"地火喷发":"天外陨石");
            TargetMark(root.transform,color,2f,at,3);
            if(lava) yield return new WaitForSeconds(.55f);
            if(!Active) { RemoveVisual(root); yield break; }

            var front=DrawLoop(root.transform,"弹道",lava?"geyser-loop":"meteor-loop",lava?"relie-geyser":"relie-meteor",Color.white,
                lava?1.15f:1.05f,SpriteFactory.Kind.Star);
            var struck=new HashSet<Enemy>();
            var contacts=new List<Enemy>();
            int damage=Mathf.RoundToInt((lava?48f:42f)*power);
            float height=lava?0f:top;
            if(lava) ResolveFront(0f,0f,true);
            for(float elapsed=0; Active && elapsed<.48f;)
            {
                float previous=height;
                elapsed+=Time.deltaTime;
                float t=Mathf.Clamp01(elapsed/.48f);
                height=top*(lava ? 1f-(1f-t)*(1f-t) : 1f-t*t);
                if(lava)
                    front.transform.localScale=new Vector3(front.transform.localScale.x,
                        Mathf.Max(.01f,height)/front.sprite.bounds.size.y,1f);
                Place(front,at,lava?0f:height,12);
                ResolveFront(previous,height,false);
                if(t>=1f) break;
                yield return null;
            }
            if(Active)
            {
                if(!lava) { ResolveFront(0f,0f,true); front.enabled=false; }
                Flash(at,color,2.4f,.06f);
                yield return new WaitForSeconds(.13f);
            }
            RemoveVisual(root);

            void ResolveFront(float previous,float next,bool ground)
            {
                float radius=ground?(lava?.95f:1.45f):(lava?.42f:.4f);
                float lane=ground?.68f:.42f;
                float low=ground?0f:Mathf.Min(previous,next);
                float high=ground?.32f:Mathf.Max(previous,next);
                contacts.Clear();
                foreach(var e in Enemy.AttackTargets)
                    if(e && e.Alive && !struck.Contains(e) && Mathf.Abs(e.X-at.x)<=radius+e.halfWidth &&
                        Mathf.Abs(e.Depth-at.y)<=lane && e.Height<=high && e.Height+e.bodyHeight>=low)
                        contacts.Add(e);
                if(contacts.Count>1)
                    contacts.Sort((one,two)=>lava ? one.Height.CompareTo(two.Height) :
                        (two.Height+two.bodyHeight).CompareTo(one.Height+one.bodyHeight));
                foreach(var e in contacts)
                {
                    struck.Add(e);
                    float hitHeight=Mathf.Clamp(previous,e.Height,e.Height+e.bodyHeight);
                    Hit(e,damage,Element.Fire,lava?HitType.Launch:HitType.Heavy,lava?StatusDef.Burn:null,
                        contact:Floor.Point(Mathf.Clamp(at.x,e.X-e.halfWidth,e.X+e.halfWidth),e.Depth,hitHeight),power:power);
                }
            }
        }
        IEnumerator FallAt(Vector2 at,int damage,float radius,Color color)
        {
            var obj=NewVisual("坠落的法弹");
            var art=DrawLoop(obj.transform,"弹体","orb-loop","shot-orb",color,.48f,SpriteFactory.Kind.Circle);
            float t=0;
            while(Active && t<.48f){t+=Time.deltaTime;Place(art,at,Mathf.Lerp(4.9f,.16f,t/.48f));yield return null;}
            if(Active){Flash(at,color,radius*1.6f);Area(at,radius,radius*.55f,damage,Element.Shock);}
            RemoveVisual(obj);
        }
        void FallPair()
        {
            if(!Active) return;
            var e=Nearest(At,16f);
            var point=e?AtEnemy(e):Clamp(At+Vector2.right*hero.Facing*3f);
            StartCoroutine(FallAt(point,12,.9f,Tide));
            StartCoroutine(FallAt(Clamp(point+new Vector2(Random.Range(-3f,3f),Random.Range(-1f,1f))),10,.8f,Bone));
        }
        IEnumerator RainWaves()
        {
            for(int wave=0;wave<3 && Active;wave++)
            {
                var camera=Camera.main;
                float left=camera?camera.ViewportToWorldPoint(new Vector3(0,.5f,10)).x:hero.X-9f;
                float right=camera?camera.ViewportToWorldPoint(new Vector3(1,.5f,10)).x:hero.X+9f;
                for(int lane=0;lane<3;lane++)
                    for(int col=0;col<10;col++)
                    {
                        float depth=Mathf.Lerp(DepthBody.MinDepth+.2f,DepthBody.MaxDepth-.2f,lane*.5f);
                        var target=new Vector2(Mathf.Lerp(left,right,(col+.25f+.5f*(lane%2))/10f),depth);
                        StartCoroutine(FallAt(target,14,Mathf.Max(.9f,(right-left)/17f),wave==1?Violet:Tide));
                    }
                yield return new WaitForSeconds(.85f);
            }
        }

        // 爆炸符 (长按 K 接招·化, M3): let go untouched, she slaps a talisman on the one in front, steps back and it goes
        // off. 硬扛: the talisman took the blow and goes off bigger, catching those around the target. 精准: the
        // talisman turned the blow aside (a bullet too) and goes back onto whoever struck, wherever they stand.
        internal const float SealBlastRadius = 1.5f;
        /// The catch outcome of the last 爆炸符 and whom it went on, for tests.
        internal CatchResult LastSeal { get; private set; }
        internal Enemy LastSealTarget { get; private set; }

        IEnumerator BlastSeal(CatchResult caught,float power)
        {
            LastSeal=caught;
            Enemy e=null;
            if(caught==CatchResult.Precise && hero.CatchAttacker is Enemy striker && striker && striker.Alive) e=striker;
            if(!e) e=Nearest(At+Vector2.right*hero.Facing*.65f,1.9f);
            LastSealTarget=e;
            if(!e){Flash(At,Bone,.7f);yield break;}
            LanVisual.Track(Fx.Spawn(SpriteFactory.Kind.Square,e.Center,Bone,.24f,.4f,angle:12,order:e.Body.SortingOrder+8));
            if(caught==CatchResult.Precise) hero.Say("精准接招 · 符贴回去");
            else if(caught==CatchResult.Tanked) hero.Say("攒劲 · 爆炸符");
            float facing=hero.Facing;
            var back=Clamp(At-Vector2.right*facing*.94f);
            hero.Body.x=back.x;hero.Body.Sync();
            yield return new WaitForSeconds(.12f);
            if(!e || !e.Alive) yield break;
            int damage=Mathf.RoundToInt(48*power);
            if(caught==CatchResult.Tanked)
            {   // the bigger blast: everyone around the talisman
                Flash(AtEnemy(e),Ember,2.7f);
                Area(AtEnemy(e),SealBlastRadius,.8f,damage,Element.Fire,HitType.Heavy);
            }
            else {Flash(AtEnemy(e),Ember,1.6f);Hit(e,damage,Element.Fire,HitType.Heavy);}
        }
        IEnumerator Gather()
        {
            var at=At;var root=NewVisual("经文立柱");
            var book=Draw(root.transform,"经书","book-open",Bone,1f,SpriteFactory.Kind.Square);
            Place(book,at,1.65f);
            WorldUtil.Rect(root.transform,"经柱",Floor.Point(at.x,at.y,1f),new Vector2(.22f,2f),Violet,Floor.Order(at.y)+5);
            for(int tick=0;tick<16 && Active;tick++)
            {
                foreach(var e in Enemy.AttackTargets.ToArray())
                {
                    if(!Within(e,at,3.1f,1.9f)) continue;
                    if(!e.PracticeDummy) {var pos=Vector2.MoveTowards(AtEnemy(e),at,.26f);e.Teleport(pos.x,pos.y);}
                    Hit(e,4);
                }
                Flash(at,Violet,2.3f,.1f);yield return new WaitForSeconds(.25f);
            }
            RemoveVisual(root);
        }
        float paperUntil;
        IEnumerator PaperCircle()
        {
            var obj=NewVisual("纸人法阵");var ring=DrawLoop(obj.transform,"法阵","summon-circle","tele-ring",Bone,6.5f,SpriteFactory.Kind.Ring,.42f);
            float end=paperUntil;
            while(Active && Time.time<end) {Place(ring,At,.035f,1);yield return null;}
            RemoveVisual(obj);
        }
        void OnAttack(AttackEvent a)
        {
            if(!Active || a.attacker!=(ICombatant)hero || hero.Companion != null) return;
            bool melee=a.source==DamageSource.Melee;
            if(melee && (form==WizardSpell.Earth || form==WizardSpell.Lava)) windupAt=Time.time;
            if(!melee && a.source!=DamageSource.Weapon && a.source!=DamageSource.AirShot) return;
            if(gates.TryGetValue(WizardSpell.TalismanGate,out var t))
                for(int i=0;i<10;i++)
                    StartCoroutine(FlyingSeal(t.Mouth(t.at.y+(i-4.5f)*.16f),t.facing,i,false));
            if(!melee) return;
            if(Time.time<paperUntil)
                foreach(var e in Enemy.AttackTargets.ToArray())
                    if(e && e.Alive && Distance(At,AtEnemy(e))<3.25f*3.25f)
                        for(int n=0;n<2;n++) StartCoroutine(PaperPursuit(e,n));
            if(gates.TryGetValue(WizardSpell.TrigramGate,out var g))
            {
                StartCoroutine(FlyingSeal(g.Mouth(g.castDepth),g.facing,g.glyph,true));
                g.glyph=(g.glyph+1)%8;
            }
        }
        IEnumerator FlyingSeal(Vector2 from,float face,int index,bool trigram)
        {
            var obj=NewVisual(trigram?"八卦飞符":"黄符纸");
            if(trigram)
            {
                for(int row=0;row<3;row++)
                {
                    bool split=(index&(1<<row))!=0;
                    for(int side=0;side<(split?2:1);side++)
                    {
                        var mark=WorldUtil.Rect(obj.transform,"爻",new Vector3(split?(side==0?-.16f:.16f):0,row*.12f),
                            new Vector2(split?.22f:.53f,.07f),Bone,Floor.Order(from.y)+12);
                    }
                }
            }
            else
            {
                WorldUtil.Rect(obj.transform,"黄纸",Vector3.zero,new Vector2(.16f,.34f),new Color32(209,173,77,255),Floor.Order(from.y)+12);
                WorldUtil.Rect(obj.transform,"朱砂",Vector3.zero,new Vector2(.05f,.20f),Ember,Floor.Order(from.y)+13);
            }
            float end=Time.time+1.45f;
            while(Active && Time.time<end)
            {
                float before=from.x;from.x+=face*Time.deltaTime*(trigram?12f:9f);
                obj.transform.position=Floor.Point(from.x,from.y,.65f+(trigram?0:(index%3)*.09f));
                Enemy hit=null;
                foreach(var e in Enemy.AttackTargets)
                    if(e && e.Alive && e.X+e.halfWidth>=Mathf.Min(before,from.x) && e.X-e.halfWidth<=Mathf.Max(before,from.x) && Mathf.Abs(e.Depth-from.y)<.5f){hit=e;break;}
                if(hit) {Flash(AtEnemy(hit),trigram?Violet:Ember,trigram?.75f:1f);
                    if(trigram)Hit(hit,32);else Area(AtEnemy(hit),.72f,.4f,7,Element.Fire);break;}
                yield return null;
            }
            RemoveVisual(obj);
        }
        IEnumerator PaperPursuit(Enemy target,int index)
        {
            var obj=NewVisual("自爆纸人");
            var body=Draw(obj.transform,"折纸身体",null,Bone,.28f,SpriteFactory.Kind.Square);
            var dot=Draw(obj.transform,"头",null,Bone,.16f,SpriteFactory.Kind.Circle);
            Vector2 pos=At+new Vector2(index==0?-.3f:.3f,.12f);
            float until=Time.time+5f;
            while(Active && Time.time<until)
            {
                if(!target || !target.Alive) target=Nearest(pos,12);
                if(!target) break;
                pos=Vector2.MoveTowards(pos,AtEnemy(target),Time.deltaTime*6.3f);
                Place(body,pos,.23f); Place(dot,pos,.44f);
                if(Distance(pos,AtEnemy(target))<.1f)
                {
                    float explode=Time.time+2f;
                    while(Active && target && target.Alive && Time.time<explode)
                    {pos=AtEnemy(target)+new Vector2(index==0?-.16f:.16f,0);Place(body,pos,.56f);Place(dot,pos,.78f);yield return null;}
                    if(Active){Flash(pos,Ember,1.15f);Area(pos,.77f,.40f,13,Element.Fire);}
                    break;
                }
                yield return null;
            }
            RemoveVisual(obj);
        }
    }
}
