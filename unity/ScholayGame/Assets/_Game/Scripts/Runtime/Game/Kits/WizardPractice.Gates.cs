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
            internal bool bursts;   // 元素之门: its 30th shot is out
            internal GateState(Vector2 cast,float face)
            {
                facing=face;
                float center=Mathf.Clamp(cast.y,DepthBody.MinDepth+Span*.5f,DepthBody.MaxDepth-Span*.5f);
                castDepth=Mathf.Clamp(cast.y,center-Span*.34f,center+Span*.34f);
                at=new Vector2(cast.x+face*(1.65f-Skew*(castDepth-center)/Span),center);
            }
            internal bool cut;   // she has left the room: no melting, it is gone at once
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
        /// One of her doors of light (主创 12-22/23: a sheet of light with no frame, soft on every side): its sheet, and
        /// <sheet>-floor for the light at its foot, hold the rise, the shimmer, the melting and, for some, the bursting
        /// (scripts/build_light_gate.py). <sheet>-dark is what the door takes away from the room behind it (八卦阵's ink).
        sealed class LightDoor
        {
            internal readonly string art;
            readonly int rise,loop,melt,burst; readonly float fps; readonly bool swings,spins; readonly Color tint;
            internal LightDoor(string art,int rise,int loop,int melt,float fps,Color tint,bool swings=false,bool spins=false,int burst=0)
            {
                this.art=art;this.rise=rise;this.loop=loop;this.melt=melt;this.fps=fps;this.tint=tint;this.swings=swings;this.spins=spins;this.burst=burst;
            }
            internal string Floor=>art+"-floor";
            internal string Dark=>art+"-dark";
            internal bool Owns(string id)=>id.StartsWith(art,System.StringComparison.Ordinal) && (id==art || id==Floor || id==Dark);
            internal float MeltSeconds=>melt/20f;
            internal GateView View(Transform parent,GateState gate)=>new(parent,gate,Motion(art),Motion(Floor),Motion(Dark),tint);
            /// The rise over the first .32 s (what it lets out leaves as it stands), then the shimmer: round and round, or
            /// back and forth (swings) when its last frame does not lead back into its first.
            internal int Pose(float time)
            {
                if(time<.32f) return Mathf.Min(rise-1,(int)(time/.32f*rise));
                int k=(int)((time-.32f)*fps);
                if(!swings) return rise+k%loop;
                k%=2*loop-2;
                return rise+(k<loop?k:2*loop-2-k);
            }
            /// Its end, from the moment `time` of its standing. A picture that turns or rolls (spins) first runs on, fast, to
            /// where the melting takes it up, or the picture would jump. bursting: torn outward at once instead.
            internal IEnumerable<int> End(float time,bool bursting)
            {
                if(bursting)
                {
                    for(float t=0f;t<burst/20f;t+=Time.deltaTime) yield return rise+loop+melt+Mathf.Min(burst-1,(int)(t*20f));
                    yield break;
                }
                if(spins && time>=.32f && Pose(time)-rise>3) for(float k=Pose(time)-rise;k<loop;k+=Time.deltaTime*SpinOut) yield return rise+(int)k;
                for(float t=0f;t<MeltSeconds;t+=Time.deltaTime) yield return rise+loop+Mathf.Min(melt-1,(int)(t*20f));
            }
            const float SpinOut=100f;   // frames a second: a whole turn of 八卦阵 in .6 s
        }
        // 符咒之门 (主创 12-22: a see-through sheet of light, standing on the floor in the room's own slant).
        // 召唤之门: moss-green water light, the shadows of her dogs pressing on it from inside (concept approved 12-23)
        // 木之灵's: sun through leaves, the hanging vines dark against it, swaying aside; it goes out and its leaves drift down.
        // 火焰之门: a thin dark red sheet with burning cracks; at the end it burns down like paper, shedding ash and sparks.
        // 元素之门: flames, frost and lightning painted on one sheet that rolls up, three rounds in its 15 s; torn outward by its
        // 30th shot, or gone quietly. 八卦阵: ink and milk turning; at the end wound together and gone in a few wisps of smoke.
        static readonly LightDoor TalismanDoor=new("talisman-light-gate",8,12,16,20f,new Color(1f,.92f,.75f,.43f),swings:true),
            RecallDoor=new("recall-light-gate",8,24,16,13f,new Color(1f,.94f,.88f,.5f)),
            WoodDoor=new("wood-light-gate",8,36,16,13f,new Color(.92f,1f,.8f,.30f)),
            FireDoor=new("fire-light-gate",8,24,16,13f,new Color(1f,.95f,.9f,.62f)),
            ElementDoor=new("element-light-gate",8,48,16,48f*3f/(UaSeconds-.32f),new Color(1f,1f,1f,.325f),spins:true,burst:8),
            TrigramDoor=new("trigram-light-gate",8,60,16,14f,new Color(1f,.97f,.9f,.56f),spins:true);
        static readonly LightDoor[] LightDoors={TalismanDoor,RecallDoor,WoodDoor,FireDoor,ElementDoor,TrigramDoor};
        const float SheetHeight=3.5f;   // of a door of light, its picture's 287 of 512
        /// A point of the sheet: u along the sill from its near end, v down from its top edge.
        static Vector3 OnSheet(GateState g,float u,float v)
        {
            var at=g.Mouth(g.at.y+(u-.5f)*GateState.Span);
            return Floor.Point(at.x,at.y,(1f-v)*SheetHeight);
        }
        /// What falls from a door while it goes (engine particles; each co-op guest rolls its own): `from`..`to` is the
        /// part of the melting this frame covers, 0-1.
        static void Shed(WizardSpell spell,GateState g,float from,float to)
        {
            int order=Floor.Order(g.at.y)+8;
            bool wood=spell==WizardSpell.Wood; int beats=wood?9:10;
            if(!wood && spell!=WizardSpell.FireGate) return;
            for(int i=0;i<beats;i++)
            {
                float at=wood ? i*.028f : (i+.5f)/beats*.86f;
                if(at<from || at>=to) continue;
                if(wood) FxBurst.Play("gate-leaves",OnSheet(g,(i+.5f)/beats,Random.Range(.25f,.6f)),order,left:Random.value<.5f,share:true);
                else FxBurst.Play("gate-ash",OnSheet(g,Mathf.Repeat(i*.382f+.1f,.84f)+.08f,Mathf.Clamp01(1.5f*at-.12f)),order,left:Random.value<.5f,share:true);
            }
        }
        /// A picture of one of her doors, for a co-op guest looking it up by name (ResolveSprite).
        static bool IsDoor(string id)
        {
            foreach(var door in LightDoors) if(door.Owns(id)) return true;
            return false;
        }
        // 火焰之门 (zebra.ustadi.charge.ult, Ub's ultimate; 主创 12-21 「照旧」, damage raised): the gate walks forward 7 s and
        // lays a strip of fire across its width every half second (14 strips); a strip burns 6 s, a tick every .6 s. An enemy
        // standing in the path sits in about four strips (the gate moves .56 a beat, a strip catches 1.46 plus the enemy's
        // width across): FireGateTick × about 38 ticks ≈ 720.
        internal const int FireGateTick = 19, FireGateStrips = 14;
        readonly Dictionary<WizardSpell,GateState> gates=new();
        IEnumerator Gate(WizardSpell spell)
        {
            var g=new GateState(At,hero.Facing);
            gates[spell]=g;
            var door=NewVisual(spell+" · 移动的门");
            var light=spell switch {WizardSpell.Wood=>WoodDoor,WizardSpell.FireGate=>FireDoor,_=>RecallDoor};
            var art=light.View(door.transform,g);
            GameAudio.Action(GameAudio.Cue.LightGateOpen,g.at.x);
            float time=0f,beat=.32f;
            var recalled=spell==WizardSpell.Recall?RecallPets():null;
            float trail=spell==WizardSpell.FireGate?PowerOf(spell):1f;
            LanVisual.Track(door.transform);   // co-op guests draw the door too, its pictures found by name (ResolveSprite)
            if(spell==WizardSpell.Wood) StartForm(spell,14f,g);
            int released=0, strips=0;
            float stripX=float.NaN;
            float stands=7f;   // seconds; 召唤之门 of light melts once its last summon is out
            while(Active && (time<stands || recalled!=null && released<recalled.Count) &&
                gates.TryGetValue(spell,out var current) && current==g)
            {
                float dt=Time.deltaTime;time+=dt;
                g.at.x=Mathf.Clamp(g.at.x+g.facing*1.12f*dt,hero.minX+GateState.Skew*.5f,hero.maxX-GateState.Skew*.5f);
                door.transform.position=Floor.Point(g.at.x,g.at.y);
                art.SetPose(light.Pose(time));
                if(time>=beat)
                {
                    switch(spell)
                    {
                        case WizardSpell.FireGate:
                            if(strips==0) SkillMoments.Release(hero,IdOf(spell),g.at);   // 出手时刻: the gate stands, the first strip
                            SkillMoments.Segment(hero,IdOf(spell),strips,FireGateStrips,g.at);   // 每段: each strip of fire
                            strips++;
                            // held up against the room's edge, it lays no more strips on top of the last one
                            if(float.IsNaN(stripX) || Mathf.Abs(g.at.x-stripX)>.28f)
                            {
                                stripX=g.at.x;
                                StartCoroutine(BurningTrail(g.at,g.facing,trail));
                            }
                            break;
                        case WizardSpell.Recall:
                            if(released<recalled.Count)
                            {   // the gate's own summons now: 15 s (主创 12-21), then they leave
                                var pet=recalled[released];
                                pet.by=WizardSpell.Recall; pet.leaveAt=Time.time+SkillRules.SummonSeconds;
                                RestorePet(pet,RecallExit(g,released),g.facing); released++;
                                StartCoroutine(OutOfShadow(pet.body));
                            }
                            else stands=Mathf.Min(stands,Mathf.Max(2f,time+.6f));
                            break;
                    }
                    beat+=spell==WizardSpell.Recall ? .09f : .5f;
                }
                yield return null;
            }
            if(gates.TryGetValue(spell,out var last) && last==g) gates.Remove(spell);
            if(g.cut) { RemoveVisual(door); yield break; }
            if(Active) GameAudio.Action(GameAudio.Cue.LightGateMelt,g.at.x);
            float gone=0f;
            foreach(int pose in light.End(time,false))
            {
                if(!Active) break;
                art.SetPose(pose);
                Shed(spell,g,gone,gone+=Time.deltaTime/light.MeltSeconds);
                yield return null;
            }
            RemoveVisual(door);
        }
        static readonly int FlashId=Shader.PropertyToID("_Flash"), FlashColorId=Shader.PropertyToID("_FlashColor");
        /// A summon leaves 召唤之门 in the colour of the shadows moving in it and takes on its own within half a second.
        /// (Their material does not read the renderer's colour, only its flash.)
        static IEnumerator OutOfShadow(SpriteRenderer body)
        {
            var block=new MaterialPropertyBlock();
            for(float t=0f;body;t+=Time.deltaTime)
            {
                float u=Mathf.Clamp01((t-.1f)/.4f);
                body.GetPropertyBlock(block);
                block.SetColor(FlashColorId,new Color(.27f,.23f,.13f).linear);
                block.SetFloat(FlashId,.94f*(1f-u*u*(3f-2f*u)));
                body.SetPropertyBlock(block);
                if(u>=1f) yield break;
                yield return null;
            }
        }
        /// Where the summons come out: three abreast, each later row a little off the one before, so that no two share a spot
        /// (and flicker in front of each other).
        static readonly float[] RowShift={0f,.12f,-.12f,.2f};
        static Vector2 RecallExit(GateState g,int index) =>
            g.Mouth(g.Exit(index).y+RowShift[index/3%RowShift.Length]*GateState.Span);
        IEnumerator BurningTrail(Vector2 at,float facing,float power)
        {
            int burn=Mathf.RoundToInt(FireGateTick*power);
            var zone=NewVisual("火门余烬");
            for(int i=0;i<5;i++)
            {
                float u=i*.25f-.5f;
                float width=Random.Range(1.3f,1.7f);   // no two alike, or their tongues line up across the room (总台 12-24); what burns is the same strip
                var scorch=DrawLoop(zone.transform,"灼痕","ground-fire","tele-ring",Color.white,width,SpriteFactory.Kind.Ring);
                if(scorch.TryGetComponent(out FxLoop loop)) loop.Skip((i+Random.value*.8f)*.2f);
                scorch.flipX=Random.value<.5f;
                u=Mathf.Clamp(u+Random.Range(-.12f,.12f),-.52f,.52f);   // off its rung: the next strips would else burn in five straight rows
                Place(scorch,at+new Vector2(facing*GateState.Skew*u+Random.Range(-.16f,.16f),GateState.Span*u),.04f,1);
            }
            LanVisual.Track(zone.transform);   // co-op guests see the strip burn too (library frames, resolved by name)
            for(int i=0;i<10 && Active;i++)
            {
                if(i%2==0) GameAudio.Action(GameAudio.Cue.FireStrip,at.x);
                foreach(var enemy in Enemy.AttackTargets.ToArray())
                {
                    if(!enemy || !enemy.Alive || enemy.Height>.40f) continue;
                    float u=(enemy.Depth-at.y)/GateState.Span;
                    if(Mathf.Abs(u)>.54f || Mathf.Abs(enemy.X-(at.x+facing*GateState.Skew*u))>.73f+enemy.halfWidth) continue;
                    Hit(enemy,burn,Element.Fire,status:StatusDef.Burn);
                }
                yield return new WaitForSeconds(.6f);
            }
            RemoveVisual(zone);
        }
        // Ua's three moves (元素陨落, 元素狂涌, 元素之门) live in WizardPractice.Rapid.cs.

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
            StartCoroutine(SealOn(e));   // the yellow talisman she throws, slapped on flat
            GameAudio.Action(GameAudio.Cue.PaperStick,e.X);
            StartCoroutine(SealStepBack(-.94f*hero.Facing));
            yield return new WaitForSeconds(.12f);
            if(!e || !e.Alive) yield break;
            int damage=Mathf.RoundToInt(48*power);
            GameAudio.Action(GameAudio.Cue.CharmBlast,e.X,caught==CatchResult.Tanked ? .88f : 1f,gain:caught==CatchResult.Tanked ? 1.25f : 1f);
            FxBurst.Play("paper-scraps",e.Center,e.Body.SortingOrder+13,left:hero.Facing<0f,share:true);
            if(caught==CatchResult.Tanked)
            {   // the bigger blast: everyone around the talisman
                Flash(AtEnemy(e),Ember,2.7f);
                Area(AtEnemy(e),SealBlastRadius,.8f,damage,Element.Fire,HitType.Heavy);
            }
            else {Flash(AtEnemy(e),Ember,1.6f);Hit(e,damage,Element.Fire,HitType.Heavy);}
        }
        IEnumerator SealOn(Enemy e)
        {
            var obj=NewVisual("爆炸符");
            var paper=Draw(obj.transform,"黄符","shot-talisman",Color.white,.52f,SpriteFactory.Kind.Square);
            paper.transform.rotation=Quaternion.Euler(0f,0f,hero.Facing*Random.Range(58f,84f));   // hanging nearly upright
            LanVisual.Track(obj.transform);
            for(float t=0f;t<.12f && Active && e && e.Alive;t+=Time.deltaTime)
            {
                paper.transform.position=e.Center;paper.sortingOrder=e.Body.SortingOrder+8;
                yield return null;
            }
            RemoveVisual(obj);
        }
        // The step back is drawn in frames 5–7 of zebra-seal-slap, which plays from frame 2 at 60 ms a frame: she covers the
        // ground while she takes it (12-25; before, she was there at once). A blow ends it where she is.
        const float SealStepAt=.18f,SealStepTime=.18f;
        IEnumerator SealStepBack(float way)
        {
            yield return new WaitForSeconds(SealStepAt);
            float gone=0f;
            for(float t=0f;t<SealStepTime;)
            {
                if(!Active || hero.State is PlayerState.Hurt or PlayerState.Down) yield break;
                t+=Time.deltaTime;
                float to=way*Mathf.SmoothStep(0f,1f,t/SealStepTime);
                hero.Body.x=Clamp(At+Vector2.right*(to-gone)).x;hero.Body.Sync();gone=to;
                yield return null;
            }
        }
        // The Ta moves (经文立柱, 纸人阵, 符咒之门) live in WizardPractice.Talismans.cs, the Tb stances (少阳拳, 少阴拳,
        // 八卦阵) in WizardPractice.Fists.cs.
        void OnAttack(AttackEvent a)
        {
            if(!Active || a.attacker!=(ICombatant)hero || hero.Companion != null) return;
            if(a.source==DamageSource.Melee && (form==WizardSpell.Earth || form==WizardSpell.Lava)) DrawFist();
        }
    }
}
