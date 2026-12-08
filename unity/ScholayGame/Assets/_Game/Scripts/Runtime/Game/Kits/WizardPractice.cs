using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace ScholayGame
{
    internal enum WizardSpell {
        Water, Earth, Lava, Wood, Capture, Cats, Dogs, Recall,
        StaffFlick, Falling, Waves, ElementGate, Charge, Meteor, Geyser, FireGate,
        Seal, Pillar, Paper, TalismanGate, Polarity, Yang, Yin, TrigramGate
    }

    // These skills live on the practice hero, so cooldowns, pets and spell ownership survive hotbar sorting.
    internal sealed partial class WizardPractice : MonoBehaviour
    {
        static readonly string[] Routes = { "fumbo.transform", "fumbo.summon", "ustadi.rapid",
            "ustadi.charge", "tajriba.technique", "tajriba.combo" };
        static readonly string[] Stages = { "core", "a", "b", "ult" };
        static readonly Color Soot = new Color32(51,43,65,255), Bone = new Color32(221,210,177,255),
            Moss = new Color32(131,167,107,255), Ember = new Color32(222,100,52,255),
            Tide = new Color32(111,190,188,255), Violet = new Color32(161,128,181,255);
        // 两仪掌法's 阴 (WizardPractice.Palms.cs), also laid by the black fists of 少阳拳 and 少阴拳: up to 8 on an enemy,
        // all gone 3 seconds after the last one (every new one restarts the clock), shown as 8 pips
        static readonly StatusDef YinMark = new StatusDef {
            id="relie-yin",name="阴印",maxStacks=YinLayers,duration=3f,pips=YinLayers, color=new Color32(106,85,125,255),
            perStack=new[] { StatMod.Pct(Stat.MoveSpeed,-.012f) } };
        readonly Dictionary<WizardSpell,Skill> skills = new();
        PlayerController hero;
        internal static bool TrySpell(string id, out WizardSpell spell)
        {
            spell=default;
            if (id==null || !id.StartsWith("zebra.",StringComparison.Ordinal)) return false;
            int last=id.LastIndexOf('.');
            if(last<=6) return false;
            int r=Array.IndexOf(Routes,id.Substring(6,last-6)), s=Array.IndexOf(Stages,id.Substring(last+1));
            if(r<0 || s<0) return false;
            spell=(WizardSpell)(r*4+s); return true;
        }
        void Awake() { hero=GetComponent<PlayerController>(); CombatEvents.Attacked+=OnAttack; }
        void OnDestroy() { CombatEvents.Attacked-=OnAttack; ResetPractice(); }
        internal bool MeleeBuffActive => fistSequence.HasValue || gates.ContainsKey(WizardSpell.TrigramGate)
            || Time.time < paperUntil;
        internal static float BaseCooldown(int stage) => stage == 3 ? 9f : stage == 0 ? 1.4f : 4f;

        internal Skill MakeSkill(WizardSpell spell, string id)
        {
            if (skills.TryGetValue(spell,out var known)) return known;
            var skill=new Skill { id=id, name=PracticeSkillBook.Name(id), desc=PracticeSkillBook.Detail(id),
                cooldown=spell==WizardSpell.StaffFlick ? 3f : BaseCooldown((int)spell % 4),   // 杖挑, the J+L 居合
                castAnim=false, passive=spell==WizardSpell.Charge,
                cooldownOnEnd=spell is WizardSpell.Falling or WizardSpell.ElementGate };   // J-driven supplies
            if (skill.passive)
            {
                skill.cooldown=0f;
                skill.desc="短按 J 发射普通法弹。按住 J 举杖蓄力，松手发射贯穿沿线敌人的青白法弹。";
            }
            else skill.activate=()=>Cast(spell,id);
            skills.Add(spell,skill); return skill;
        }
        Vector2 At => new Vector2(hero.X,hero.Depth);
        Vector2 Clamp(Vector2 at) => new Vector2(Mathf.Clamp(at.x,hero.minX,hero.maxX),
            Mathf.Clamp(at.y,DepthBody.MinDepth,DepthBody.MaxDepth));
        bool Active => hero && hero.IsAlive && hero.Def?.id=="zebra";
        static Vector2 AtEnemy(Enemy e) => new Vector2(e.X,e.Depth);
        static float Distance(Vector2 one,Vector2 other)
        {
            var d=one-other; d.y*=1.5f; return d.sqrMagnitude;
        }
        static Enemy Nearest(Vector2 from,float range)
        {
            Enemy best=null; float distance=range*range;
            foreach(var e in Enemy.AttackTargets)
            {
                if(!e || !e.Alive) continue;
                float next=Distance(from,AtEnemy(e));
                if(next<=distance){best=e;distance=next;}
            }
            return best;
        }
        static bool Within(Enemy e,Vector2 point,float x,float d) =>
            e && e.Alive && Mathf.Abs(e.X-point.x)<=x && Mathf.Abs(e.Depth-point.y)<=d;
        static void Flash(Vector2 at,Color color,float size,float h=.4f)
        {
            if(!FxClip.Play("spell-flash",Floor.Point(at.x,at.y,h),Floor.Order(at.y)+12,width:size,tint:color,seconds:.3f,share:true))
                Fx.Spawn(SpriteFactory.Kind.Ring,Floor.Point(at.x,at.y,h),color,.24f,size*.35f,
                    growTo:size,order:Floor.Order(at.y)+12);
        }
        void Hit(Enemy e,int damage,Element element=Element.None,HitType type=HitType.Light,
            StatusDef status=null,DamageSource source=DamageSource.Skill,Vector3? contact=null,float power=0f)
        {
            if(!e || !e.Alive) return;
            DamageSystem.Deal(new DamagePacket {attacker=hero,owner=hero,source=source,min=damage,max=damage,
                element=element,status=status,statusStacks=1,procCoef=.45f,
                reaction=new HitInfo {type=type,dirX=e.X>=hero.X?1f:-1f,knock=1.3f,
                    point=contact??e.Center,shake=.05f,chargePower=power,chargeAccent=power>1f}},e);
        }
        void Area(Vector2 at,float x,float d,int damage,Element element,HitType type=HitType.Light,StatusDef status=null)
        {
            Floor.HitArea(hero,at.x,at.y,x,d,damage,damage,type,1.6f,.45f,status,1,element);
        }

        /// Learned here: the camp's practice grants every skill, a run its learned ones, the solo camp the unlocked ones.
        bool Knows(string id) => LanMenu.CampPractice!=null || hero.Kit.KnowsGuide(id) ||
            hero.Level && hero.Level.SoloCampaignCamp && LanProgress.HasUnlockedSkill(id);

        bool Cast(WizardSpell spell,string id)
        {
            if(!Active || (hero.Companion != null && !hero.UsesRunSkills)) return false;
            if(!Knows(id)) return false;
            if(spell==WizardSpell.Recall && gates.ContainsKey(spell)) return false;
            if(aiming.HasValue) { if(aiming==spell){ReleaseAim();return true;} CancelAim(); }
            switch(spell)
            {
                case WizardSpell.Water: StartForm(spell,1.1f); break;
                case WizardSpell.Earth: StartForm(spell,13f); break;
                case WizardSpell.Lava: StartForm(spell,13f); break;
                case WizardSpell.Wood: StartCoroutine(Gate(spell)); break;
                case WizardSpell.Capture: StartCoroutine(ThrowBall()); break;
                case WizardSpell.Cats: SummonFamily(true); break;
                case WizardSpell.Dogs: SummonFamily(false); break;
                case WizardSpell.Recall: StartCoroutine(Gate(spell)); break;
                case WizardSpell.Falling:   // 10 seconds; every J (held or mashed) calls down a pair of bolts
                    return FireSupply.Begin(hero, skills[spell], "zebra.ustadi.rapid", 20, "次", 10f, .45f, _ => FallPair());
                case WizardSpell.Waves: StartCoroutine(RainWaves()); break;
                case WizardSpell.ElementGate: case WizardSpell.FireGate:
                case WizardSpell.TalismanGate: case WizardSpell.TrigramGate: StartCoroutine(Gate(spell)); break;
                case WizardSpell.Meteor: case WizardSpell.Geyser: BeginAim(spell); break;
                case WizardSpell.Seal:
                {
                    var caught=hero.TakeCatch(id,out float catchPower);
                    StartCoroutine(BlastSeal(caught,catchPower*RunSkillTuning.Power(hero.RunSkillLevel(id))));
                    break;
                }
                case WizardSpell.StaffFlick: if(!StaffFlick(id)) return false; break;
                case WizardSpell.Pillar: StartCoroutine(Gather()); break;
                case WizardSpell.Paper: paperUntil=Time.time+5f; StartCoroutine(PaperCircle()); break;
                case WizardSpell.Polarity: if(!YangPalm(id)) return false; break;   // 两仪掌法's 阳掌 (K+L)
                case WizardSpell.Yang: case WizardSpell.Yin:
                    fistSequence=spell; fistBeat=0; hero.Say(spell==WizardSpell.Yang?"黑 · 黑 · 黑 · 白":"黑 · 白 · 白 · 白");break;
                default:return false;
            }
            return true;
        }

        readonly List<GameObject> visuals=new();
        GameObject NewVisual(string label)
        {
            var obj=new GameObject(label); visuals.Add(obj); return obj;
        }
        /// Co-op guests drop their copy of it at once (a recalled pet, a closed door), not a moment later.
        void RemoveVisual(GameObject obj)
        {
            visuals.Remove(obj);
            if(obj) { LanVisual.End(obj.transform); Destroy(obj); }
        }
        SpriteRenderer Draw(Transform parent,string label,string art,Color color,float width,SpriteFactory.Kind shape)
        {
            return GameSprites.World(parent,label,art,Vector3.zero,width,color,0,shape,Vector2.one*width);
        }
        /// Draw, animated through a library loop at the same width; flat lays it on the floor (y squashed), 0 keeps
        /// the clip's own proportions. Falls back to the drawn sprite when the clip is missing.
        SpriteRenderer DrawLoop(Transform parent,string label,string clip,string art,Color color,float width,SpriteFactory.Kind shape,float flat=0f)
        {
            var sr=Draw(parent,label,art,color,width,shape);
            if(FxClip.Loop(sr,clip))
            {
                float k=width/FxClip.Size(clip).x;
                sr.transform.localScale=new Vector3(k,flat>0f?k*flat:k,1f);
            }
            return sr;
        }
        /// A landing marker painted on the floor in its perspective (FloorDecal), width across.
        SpriteRenderer TargetMark(Transform parent,Color color,float width,Vector2 at,int order=8)
        {
            var obj=new GameObject("落点");obj.transform.SetParent(parent,false);
            var sr=obj.AddComponent<SpriteRenderer>();
            PlaceTarget(sr,at,width,color,order);
            return sr;
        }
        static void PlaceTarget(SpriteRenderer sr,Vector2 at,float width,Color color,int order=8)
        {
            FloorDecal.Target(sr,at.x,at.y,width*.5f,color);sr.sortingOrder=Floor.Order(at.y)+order;
        }
        static void Place(SpriteRenderer sr,Vector2 at,float h,int order=8)
        {
            sr.transform.position=Floor.Point(at.x,at.y,h);sr.sortingOrder=Floor.Order(at.y)+order;
        }
        void Update()
        {
            if(!Active) { if(visuals.Count>0 || fistSequence.HasValue || aiming.HasValue) ResetPractice(); return; }
            if (LanMenu.SoloPaused || Time.deltaTime<=0f) return;
            TickForm(); TickPets();
        }
        internal void ResetPractice()
        {
            StopAllCoroutines(); CancelAim(); EndForm();
            if(flicking && hero) hero.Body.height=0f;   // 杖挑 cut off mid-hop: back on the floor, the controls free
            flicking=palming=false;
            foreach(var o in visuals) if(o) Destroy(o);
            visuals.Clear(); pets.Clear(); gates.Clear(); fistSequence=null; paperUntil=0;
        }

        WizardSpell? aiming;
        /// Aiming a spell, carrying the wood gate, in the water form or in a move of her own (杖挑, 阳掌): K and the arrows
        /// belong to the practice (AimInput), so holding K takes no 接招 stance.
        internal bool OccupiesControls => aiming.HasValue || woodGate!=null || form==WizardSpell.Water || flicking || palming;
        Vector2 aimPoint;
        float aimStarted;
        ButtonControl aimKey;
        SpriteRenderer reticle;
        static ButtonControl HeldAction()
        {
            var k=Keyboard.current;
            if(k!=null) foreach(var key in k.allKeys)
                if(key.keyCode>=Key.Digit1 && key.keyCode<=Key.Digit0 && key.isPressed) return key;
            var pad=Gamepad.current?.rightShoulder;
            return pad?.isPressed==true?pad:null;
        }
        void BeginAim(WizardSpell spell)
        {
            aiming=spell; aimStarted=Time.time; aimKey=HeldAction();
            aimPoint=Clamp(At+Vector2.right*hero.Facing*3f);
            var obj=NewVisual("热烈 · 蓄力落点");
            reticle=TargetMark(obj.transform,spell==WizardSpell.Geyser?Ember:Tide,1.3f,aimPoint); hero.Say("方向键瞄准，松开技能键或按 J / K 释放");
        }
        internal bool AimInput(float dt,Vector2 move,bool melee)
        {
            if(flicking || palming) { hero.CancelRangedInput(); return true; }   // 杖挑 and 阳掌 run their own clip and step
            if(woodGate!=null || form==WizardSpell.Water)
            {
                hero.CancelRangedInput();
                if(woodGate!=null && Time.time-formStart<.16f) hero.ShowWizardToss((Time.time-formStart)/.16f);
                return true;
            }
            if(!aiming.HasValue) return false;
            if(hero.State is PlayerState.Hurt or PlayerState.Down)
            {   // A hit breaks the aim, so the hurt and down timers run as usual.
                hero.Say("瞄准被打断"); CancelAim(); hero.CancelRangedInput();
                return false;
            }
            aimPoint=Clamp(aimPoint+new Vector2(move.x*5f,move.y*2.6f)*dt);
            PlaceTarget(reticle,aimPoint,1.3f,reticle.color);
            if(aimKey!=null&&!aimKey.isPressed || melee || Keyboard.current?.jKey.wasPressedThisFrame==true ||
                Gamepad.current?.buttonWest.wasPressedThisFrame==true) ReleaseAim();
            return true;
        }
        void CancelAim()
        {
            aiming=null;aimKey=null;
            if(reticle) RemoveVisual(reticle.transform.parent.gameObject);
            reticle=null;
        }
        void ReleaseAim()
        {
            var spell=aiming.Value;
            float power=1.35f+.65f*Mathf.Clamp01((Time.time-aimStarted)/1.2f);
            CancelAim(); hero.CancelRangedInput();
            StartCoroutine(Impact(aimPoint,spell==WizardSpell.Geyser,power));
        }
        void Orb(Vector2 at,float facing,Color tint)
        {
            Shot.Spawn(hero.Def,at.x,at.y,.85f,facing,0,false,PlayerController.DepthTolerance,
                owner:hero,source:DamageSource.Skill,tint:tint);
            GameAudio.Action(GameAudio.Cue.Magic,at.x,.93f);
        }
    }
}
