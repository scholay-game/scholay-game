using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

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
        // 两仪掌法's 阴 (WizardPractice.Palms.cs), also laid by the black fists of 少阳拳 and 少阴拳 (WizardPractice.Fists.cs): up to 8 on an enemy,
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
        /// No K buff of hers is left: 少阳拳, 少阴拳 and 八卦阵 are ComboStance stances (12-21), which take K themselves.
        internal bool MeleeBuffActive => false;
        internal static float BaseCooldown(int route, int stage) => stage == 0 ? 1.4f : SkillRules.Cooldown(route, stage, 1f);

        internal Skill MakeSkill(WizardSpell spell, string id)
        {
            if (skills.TryGetValue(spell,out var known)) return known;
            var skill=new Skill { id=id, name=PracticeSkillBook.Name(id), desc=PracticeSkillBook.Detail(id),
                cooldown=spell==WizardSpell.StaffFlick ? 3f : BaseCooldown((int)spell / 4, (int)spell % 4),   // 剑挑, the J+L 居合
                castAnim=false, passive=spell==WizardSpell.Charge,
                cooldownOnEnd=spell is WizardSpell.Falling or WizardSpell.Waves or WizardSpell.ElementGate };   // Ua: J-driven supplies (FireSupply)
            if (skill.passive)
            {
                skill.cooldown=0f;
                skill.desc="短按 J 发射普通法弹。按住 J 举杖蓄力，松手发射贯穿沿线敌人的青白法弹。";
            }
            else skill.activate=()=>Cast(spell,id);
            // 主创 12-21: the cooldown starts when the effect ends (Ta, Tb are rebuilt elsewhere; the J supplies run their own)
            switch(spell)
            {
                case WizardSpell.Earth: case WizardSpell.Lava: skill.Lasting(()=>form==spell); break;
                case WizardSpell.Wood: skill.Lasting(()=>form==WizardSpell.Wood || gates.ContainsKey(WizardSpell.Wood)); break;
                case WizardSpell.Cats: case WizardSpell.Dogs: skill.Lasting(()=>pets.Exists(p=>p.by==spell)); break;
                case WizardSpell.Recall: skill.Lasting(()=>gates.ContainsKey(spell) || pets.Exists(p=>p.by==spell)); break;
                case WizardSpell.FireGate: case WizardSpell.TalismanGate: skill.Lasting(()=>gates.ContainsKey(spell)); break;
                // Ta (12-21): one hit each; the cooldown waits the second or so until the pillar has gone off and the last
                // paper figure has burst
                case WizardSpell.Pillar: skill.Lasting(()=>pillarUp); break;
                case WizardSpell.Paper: skill.Lasting(()=>papers>0); break;
                // Tb (12-21): ComboStance stances; the stance starts the cooldown when its segments or 15 s run out
                case WizardSpell.Yang: case WizardSpell.Yin: case WizardSpell.TrigramGate: skill.cooldownOnEnd=true; break;
            }
            if(spell is WizardSpell.Earth or WizardSpell.Lava or WizardSpell.Wood) skill.turnBack=()=>TurnBack(spell);
            skills.Add(spell,skill); return skill;
        }
        static string IdOf(WizardSpell spell) => "zebra."+Routes[(int)spell/4]+"."+Stages[(int)spell%4];
        /// 主创 12-21: every move's damage grows with its skill level; taken when it is cast.
        float PowerOf(WizardSpell spell) => RunSkillTuning.Power(hero,IdOf(spell));
        Vector2 At => new Vector2(hero.X,hero.Depth);
        Vector2 Clamp(Vector2 at) => new Vector2(Mathf.Clamp(at.x,hero.minX,hero.maxX),
            Mathf.Clamp(at.y,DepthBody.MinDepth,DepthBody.MaxDepth));
        bool Active => hero && hero.IsAlive && hero.Def?.id=="zebra";
        static Vector2 AtEnemy(Enemy e) => new Vector2(e.X,e.Depth);
        static float Distance(Vector2 one,Vector2 other)
        {
            var d=one-other; d.y*=1.5f; return d.sqrMagnitude;
        }
        static Enemy Nearest(Vector2 from,float range,Enemy but=null)
        {
            Enemy best=null; float distance=range*range;
            foreach(var e in Enemy.AttackTargets)
            {
                if(!e || !e.Alive || e.Cage || but && e==but) continue;
                float next=Distance(from,AtEnemy(e));
                if(next<=distance){best=e;distance=next;}
            }
            return best;
        }
        static bool Within(Enemy e,Vector2 point,float x,float d) =>
            e && e.Alive && Mathf.Abs(e.X-point.x)<=x && Mathf.Abs(e.Depth-point.y)<=d;
        static void Flash(Vector2 at,Color color,float size,float h=.4f)
        {
            if(FxBurst.Flash(Floor.Point(at.x,at.y,h),Floor.Order(at.y)+12,size,color,share:true)) return;
            if(!FxClip.Play("spell-flash",Floor.Point(at.x,at.y,h),Floor.Order(at.y)+12,width:size,tint:color,seconds:.3f,share:true))
                Fx.Spawn(SpriteFactory.Kind.Ring,Floor.Point(at.x,at.y,h),color,.24f,size*.35f,
                    growTo:size,order:Floor.Order(at.y)+12);
        }
        void Hit(Enemy e,int damage,Element element=Element.None,HitType type=HitType.Light,
            StatusDef status=null,DamageSource source=DamageSource.Skill,Vector3? contact=null,float power=0f,
            float knock=1.3f,float? from=null,string move=null,[System.Runtime.CompilerServices.CallerMemberName] string by=null)
        {
            if(!e || !e.Alive) return;
            DamageSystem.Deal(new DamagePacket {attacker=hero,owner=hero,source=source,min=damage,max=damage,
                element=element,status=status,statusStacks=1,procCoef=.45f,move=move??PlayMoves.Relie(by),
                reaction=new HitInfo {type=type,dirX=e.X>=(from??hero.X)?1f:-1f,knock=knock,
                    point=contact??e.Center,shake=.05f,chargePower=power,chargeAccent=power>1f}},e);
        }
        void Area(Vector2 at,float x,float d,int damage,Element element,HitType type=HitType.Light,StatusDef status=null,
            [System.Runtime.CompilerServices.CallerMemberName] string by=null)
        {
            Floor.HitArea(hero,at.x,at.y,x,d,damage,damage,type,1.6f,.45f,status,1,element,move:by==nameof(OnStrike) ? FormGuide : PlayMoves.Relie(by));
        }

        /// Learned here: the camp's practice grants every skill, a run its learned ones, the solo camp the unlocked ones.
        bool Knows(string id) => LanMenu.CampPractice!=null || hero.Kit.KnowsGuide(id) ||
            hero.Level && hero.Level.SoloCampaignCamp && LanProgress.HasUnlockedSkill(id);

        bool Cast(WizardSpell spell,string id)
        {
            if(!Active || (hero.Companion != null && !hero.UsesRunSkills)) return false;
            if(!Knows(id)) return false;
            if(spell==WizardSpell.Recall && gates.ContainsKey(spell)) return false;
            // its effect still on, its cooldown not started yet: no second cast to stretch it
            if(skills.TryGetValue(spell,out var own) && own.lasting!=null && own.WaitingForEnd) return false;
            if(heaving) return false;   // an Ub move's wind-up: nothing else until it has gone off
            switch(spell)
            {
                case WizardSpell.Water: StartForm(spell,1.1f); break;
                case WizardSpell.Earth: StartForm(spell,13f); break;
                case WizardSpell.Lava: StartForm(spell,13f); break;
                case WizardSpell.Wood: StartCoroutine(Gate(spell)); ThrowWoodGate(0f); break;
                case WizardSpell.Capture: StartCoroutine(ThrowBall()); break;
                case WizardSpell.Cats: SummonFamily(true); break;
                case WizardSpell.Dogs: SummonFamily(false); break;
                case WizardSpell.Recall: StartCoroutine(Gate(spell)); Settle(RecallClip); break;
                // Ua (主创 12-21): cast, get N shots, mash J (WizardPractice.Gates.cs)
                case WizardSpell.Falling: return BeginFalling();
                case WizardSpell.Waves: return BeginSurge();
                case WizardSpell.ElementGate: return OpenElementGate();
                case WizardSpell.FireGate: StartCoroutine(Gate(spell)); Settle(FireGateClip); break;
                case WizardSpell.TalismanGate: ReleaseMotion(TalismanGateClip); StartCoroutine(TalismanFlood(PowerOf(spell))); break;
                // Ub (主创 12-21): one big hit after a short wind-up, nothing aimed (WizardPractice.Heavy.cs)
                case WizardSpell.Meteor: StartCoroutine(MeteorRain(PowerOf(spell))); break;
                case WizardSpell.Geyser: StartCoroutine(GroundFire(PowerOf(spell))); break;
                case WizardSpell.Seal:
                {
                    var caught=hero.TakeCatch(id,out float catchPower);
                    ReleaseMotion(SealSlapClip);
                    StartCoroutine(BlastSeal(caught,catchPower*RunSkillTuning.Power(hero.RunSkillLevel(id))));
                    break;
                }
                case WizardSpell.StaffFlick: if(!StaffFlick(id)) return false; break;
                case WizardSpell.Pillar: StartCoroutine(ScripturePillar(PowerOf(spell))); Settle(PillarClip); break;
                case WizardSpell.Paper: ReleaseMotion(PaperThrowClip); ThrowPaper(PowerOf(spell)); break;
                case WizardSpell.Polarity: if(!YangPalm(id)) return false; break;   // 两仪掌法's 阳掌 (K+L)
                case WizardSpell.Yang: case WizardSpell.Yin: case WizardSpell.TrigramGate:
                    if(!BeginFists(spell)) return false;
                    if(spell==WizardSpell.TrigramGate) Settle(TrigramClip);
                    break;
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
            if(!Active) { if(visuals.Count>0 || fisting || heaving) ResetPractice(); return; }
            if (LanMenu.SoloPaused || Time.deltaTime<=0f) return;
            TickForm(); TickPets();
        }
        internal void ResetPractice()
        {
            StopAllCoroutines(); EndForm();
            if(flicking && hero) hero.Body.height=0f;   // 剑挑 cut off mid-hop: back on the floor, the controls free
            flicking=palming=fisting=heaving=false;
            foreach(var o in visuals) if(o) Destroy(o);
            visuals.Clear(); pets.Clear(); lying.Clear(); gates.Clear(); lastFollower=null;
            pillarUp=false; papers=0; talismansFlying=0; trigrams.Clear(); trigramsFlying=0; trigramsLanded=false; yinSnapshot.Clear();
        }

        /// Carrying the wood gate, in the water or the wood form, in a move of her own (剑挑, 阳掌, a stance's fist) or in an Ub move's
        /// wind-up: K and the arrows belong to the practice (AimInput), so holding K takes no 接招 stance.
        internal bool OccupiesControls => heaving || woodGate!=null || form is WizardSpell.Water or WizardSpell.Wood || flicking || palming || fisting;
        /// PlayerController's per-frame hand-over (the name is older than the moves: nothing is aimed any more since 12-21).
        internal bool AimInput(float dt,Vector2 move,ref bool melee)
        {
            if(flicking || palming || fisting || releasing) { hero.CancelRangedInput(); return true; }   // 剑挑, 阳掌 and a stance's fist run their own clip and step
            if(woodGate!=null || form==WizardSpell.Water)
            {
                hero.CancelRangedInput();
                if(woodGate!=null && Time.time-formStart<.16f) ThrowWoodGate((Time.time-formStart)/.16f);
                return true;
            }
            if(form==WizardSpell.Wood) melee=false;   // K is only held (TickGallop)
            if(!heaving) return false;
            if(hero.State is PlayerState.Hurt or PlayerState.Down)
            {   // a hit in an Ub wind-up loses the move (nothing goes off; WizardPractice.Heavy.cs) and the hurt and down timers run as usual
                heaving=false; Flash(At,Bone,.9f); GameAudio.Action(GameAudio.Cue.Block,hero.X,.8f); hero.CancelRangedInput();
                return false;
            }
            hero.CancelRangedInput();
            ShowHeave((Time.time-heaveStart)/HeaveSeconds);   // she raises the sword over the wind-up
            return true;
        }
    }
}
