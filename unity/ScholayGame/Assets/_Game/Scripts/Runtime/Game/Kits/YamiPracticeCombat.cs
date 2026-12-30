using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // The guide and the practice loadout share these six routes and their live skills.
    internal sealed partial class YamiPracticeCombat : MonoBehaviour, ISkillSupply, ITimedForm
    {
        // The card forms that last (crane, mantis, white giraffe) show their seconds on the shared bar; the archerfish dive is a dodge.
        public bool FormActive => form > 0;
        public float FormSecondsLeft => Mathf.Max(0f, formTime);
        public float FormSeconds => formFull;
        float formFull = 10f;   // taken as the form begins (BeginForm)
        /// The lamps over her head make room for the giraffe, which is taller, and for whoever rides it.
        internal float BarLift => form == 3 ? 2.4f : TwoLegged ? barLift : 0f;   // over the giraffe's horns and its rider's head
        public string FormName => form >= 0 ? FormNames[form] : "";
        public string FormGuide => form >= 0 ? PracticeSkillBook.GuideId("giraffe", 0, form) : null;
        static readonly Color Water = new Color32(74,203,243,255), Ember = new Color32(252,117,47,255),
            Frost = new Color32(181,235,255,255), Gold = new Color32(255,212,109,255),
            Leaf = new Color32(138,212,118,255), Violet = new Color32(197,108,255,255);
        static readonly string[] FormNames = { "射水鱼", "白鹤镖客", "螳螂忍者", "白色精灵长颈鹿" };
        readonly Dictionary<string, Skill> cards = new();
        PlayerController p;
        Transform effects;
        int form = -1;
        float formTime, jumpSpeed, fieldBeat;
        Vector2 start;
        SpriteRenderer formVisual;
        readonly List<SpriteRenderer> hidden = new();
        PlayerController rider;
        bool performing;
        public string Readout => form >= 0 ? $"卡牌变身 · {FormNames[form]}　{FormSecondsLeft:0.0}秒" : "雅美";   // route names stay out of play (主创 12-21: players see codes)
        // 主创 12-21: none of her moves aims any more (Ub's 恶魔之剑 and 迫击箭 used to), so there is no aim gauge
        internal float Progress => -1f;
        internal bool OccupiesControls => form >= 0 && !TwoLegged || performing;   // on two legs her keys are her own (YamiTwoLegged)
        internal bool Submerged => form == 0 && formTime <= .58f && formTime >= .2f;
        /// The archerfish of 空格+L, from the dive to the jet out (PlayerController.AirEvade).
        internal bool Diving => form == 0;
        // 主创 12-21: 形意拳, 无影腿 and 黑手 are counted stances now (ComboStance), not timed melee buffs. These stay
        // for the shared callers (MeleeHoldRepeat, the meter, MeleeReachGrowth) and are always off.
        internal bool MeleeBuffActive => false;
        public bool SupplyActive => false;
        public int SupplyRemaining => 0;
        public int SupplyCapacity => 0;
        public bool SupplyExpiring => false;
        public string SupplyLabel => "";
        internal float ReachBonus => 0f;
        Vector2 At => new(p.X,p.Depth);
        internal void Bind(PlayerController owner)
        {
            if (p) Unbind();
            p = owner;
            effects = new GameObject("雅美 · 试炼技能").transform;
            effects.SetParent(p.Level.transform, false);
            CombatEvents.Hit += OnHit;
        }

        internal void Unbind()
        {
            if (ReferenceEquals(p,null)) return;
            CombatEvents.Hit -= OnHit;
            StopAllCoroutines(); ClearSeals();
            EndForm();
            if (effects) Destroy(effects.gameObject);
            if (performing && p) p.Body.height = 0f;   // a move cut off mid-hop (居合, 侧身挑弓) lands
            if (p) ComboStance.Withdraw(p);   // a Tb stance ends with her moves (its cooldown starts)
            pets.Clear(); quills.Clear(); arrowMark = null; performing = false; lastFollower = null; travelSlot = -1;
            p = null;
        }

        void OnDestroy() => Unbind();

        // Ua's three moves (supplies) start their timers when they run out; 古式居合 (the J+L 居合) is instant
        internal static float BaseCooldown(int route, int stage) => stage > 0 ? SkillRules.Cooldown(route, stage, 1f) : route == 2 ? 3f : .35f;

        internal Skill Resolve(string id)
        {
            if (!PracticeSkillBook.TryFind("giraffe", id, out int route, out int slot)) return null;
            if (!cards.TryGetValue(id, out var skill))
            {
                skill = new Skill { id=id, name=PracticeSkillBook.Name(id), desc=PracticeSkillBook.Detail(id),
                    cooldown=BaseCooldown(route, slot), castAnim=false, activate=()=>Cast(route,slot) };
                if (route==2 && slot>0)
                {   // Ua (主创 12-21): 浮空追踪箭, 神圣箭雨 and 神剑御雷 are J supplies (FireSupply, YamiPracticeArchery)
                    var supply=skill;
                    supply.cooldownOnEnd=true;
                    supply.activate=()=>RapidSupply(supply,slot);
                }
                else if(route<=1 && slot>0) Lasting(skill,route,slot);
                // Ub (route 3, 主创 12-21): one big blow, cooled down from the cast (YamiPracticeArchery.HeavyShot)
                else if(route==5 && slot>0)
                {   // Tb: the skill enters the stance; ComboStance starts the cooldown when the segments or the 15 s run out
                    var stance=skill;
                    stance.cooldownOnEnd=true;
                    stance.activate=()=>BeginCombo(stance,slot);
                }
                // on two legs she casts her cards and what her own keys do on that body (侧身挑弓); the rest leaves the keys alone
                if(route!=0 && !(route==4 && slot==0)) { var why=skill.blocked; skill.blocked=()=>TwoLegged ? "变身中" : why?.Invoke(); }
                cards.Add(id,skill);
            }
            return skill;
        }

        // 主创 12-21: a move whose effect outlasts the cast starts its cooldown when the effect ends (Skill.Lasting). A card's
        // flight and its form count as its effect; the card forms can still be pressed to turn back. Pets cannot be called
        // again while they are out. Ub (route 3) and Ta (route 4) cool down from the cast; Tb (route 5) is a ComboStance (YamiPracticeMartial).
        void Lasting(Skill skill,int route,int slot)
        {
            if(route==0) { skill.Lasting(()=>travelSlot==slot || form==slot || divedFrom==slot); return; }
            skill.Lasting(()=>PetsOut(slot)); skill.blocked=()=>PetsOut(slot) ? "召唤物还在场" : null;
        }

        /// 主创 12-21: every move's damage grows with its own level (RunSkillTuning.Power), taken when it is cast.
        float PowerOf(int route,int stage) => RunSkillTuning.Power(p,PracticeSkillBook.GuideId("giraffe",route,stage));
        int Scaled(int route,int stage,int damage) => Mathf.RoundToInt(damage*PowerOf(route,stage));

        bool Cast(int route, int slot)
        {
            if (!p || !p.IsAlive || performing) return false;
            if (TwoLegged && route==4 && slot==0) return BowFlick();
            if (TwoLegged && route==0 && slot==0) { DiveFrom(); return true; }
            if (form >= 0)
            {
                if (route != 0) { GameAudio.Action(GameAudio.Cue.Denied, p.X); return false; }
                bool same = form == slot;
                if (TwoLegged) LeaveTwoLegged(); else EndForm();
                if (same) { if (slot==3) TurnBack(slot); return true; }
            }
            switch (route)
            {
                case 0:
                    // 主创 12-21: no aiming a card; its arrow flies a fixed way ahead and she lands where it stops
                    if (slot==0) BeginForm(0); else StartCoroutine(CardTravel(slot));
                    break;
                case 1: SummonPet(slot); break;
                case 2: return slot==0 && AncientIai();   // the other three are supplies (RapidSupply)
                case 3: return slot>0 && HeavyShot(slot);   // Ub: draw half a second, one big blow (no aim, no homing)
                case 4: return Technique(slot);
                case 5: return BodyArt(slot);
                default: return false;
            }
            return true;
        }

        internal bool Controls(float dt,Vector2 move,bool jump,bool melee)
        {
            if (!p || !p.IsAlive) return false;
            if(TwoLegged) return performing;
            if(form>0 && p.State==PlayerState.Down) { FormDown(dt); return false; }
            if(form>=0) { FormControls(dt,move,jump,melee); return true; }
            return performing;
        }

        internal void Tick(float dt)
        {
            if (!p.IsAlive)
            {
                if (form>=0) EndForm();
                return;
            }
            // A skill's wind-up skips Controls (PlayerController.TickSkillWindup): no keys reach the form, as for any hero
            // winding up, but it goes on as if she had let go of them instead of holding one picture until the cast lands.
            if (TwoLegged) TickTwoLegged(dt);
            else if (form>=0 && p.CastingSkill!=null) FormControls(dt,Vector2.zero,false,false);
            TickPets(dt);
        }

        Vector2 Clamp(Vector2 pos) => new(Mathf.Clamp(pos.x,p.minX,p.maxX), Mathf.Clamp(pos.y,DepthBody.MinDepth,DepthBody.MaxDepth));
        static bool Valid(Enemy e) => e && e.Alive && e.isActiveAndEnabled;
        static Enemy Nearest(Vector2 pos,float range)
        {
            Enemy best=null; float distance=range*range;
            foreach(var enemy in Enemy.AttackTargets)
            {
                if(!Valid(enemy) || enemy.Cage) continue;
                float d=(pos-new Vector2(enemy.X,enemy.Depth)).sqrMagnitude;
                if(d<distance) { distance=d; best=enemy; }
            }
            return best;
        }

        void Deal(Enemy enemy,int damage,HitType hit=HitType.Light, Element element=Element.None,
            StatusDef status=null, DamageSource source=DamageSource.Skill,bool arrow=false,bool charged=false,float knock=-1f,
            [System.Runtime.CompilerServices.CallerMemberName] string by=null)
        {
            if(!p || !p.IsAlive || !Valid(enemy)) return;
            var result=DamageSystem.Deal(new DamagePacket {attacker=p,owner=p,source=source,element=element,
                min=damage,max=damage,procCoef=source==DamageSource.Summon ? CombatEvents.SummonProcCoef : .65f,
                status=status,statusStacks=1,move=PlayMoves.Yami(by),reaction=new HitInfo{type=hit,dirX=Mathf.Sign(enemy.X-p.X),
                knock=knock>=0f ? knock : hit==HitType.Launch ? 5f : .35f, shake=hit==HitType.Heavy ? .09f : .045f,point=enemy.Center,meleeFinisher=hit==HitType.Launch,
                chargePower=charged?2f:1f,chargeAccent=charged,chargeBurst=ChargeBurst.Plain}},enemy);
            if(arrow && result.damage>0) arrowMark=enemy;
        }

        void Area(Vector2 center,float width,float depth,int damage,HitType hit=HitType.Light,Element element=Element.None,StatusDef status=null,
            [System.Runtime.CompilerServices.CallerMemberName] string by=null)
        {
            foreach(var e in Enemy.AttackTargets.ToArray())
                if(Valid(e) && Mathf.Abs(e.X-center.x)<width+e.halfWidth && Mathf.Abs(e.Depth-center.y)<depth) Deal(e,damage,hit,element,status,by:by);
        }

        void Pulse(Vector3 pos,Color col,float width,float life=.23f)
        {
            if(FxBurst.Flash(pos,1700,width,col,share:true)) return;
            if(!FxClip.Play("spell-flash",pos,1700,width:width,tint:col,seconds:life*1.6f,share:true))
                Fx.Spawn(SpriteFactory.Kind.Ring,pos,col,life,.12f,growTo:width,order:1700);
        }
        void Sound(GameAudio.Cue cue) => GameAudio.Action(cue,p.X);
        void AscendArrow()
        {
            Loosed(Fx.Spawn(SpriteFactory.Kind.Bullet,p.Center,Color.white,.29f,.72f,Vector2.up*14f,angle:88f,order:1700,art:"shot-arrow"),.29f,null);
            Sound(GameAudio.Cue.Shot);
        }
        /// An arrow that only flies (up out of sight, or down in the rain): shared, with its particles as long as it is seen.
        void Loosed(FxParticle arrow,float seconds,AmmoRound round)
        {
            if(!arrow) return;
            LanVisual.Track(arrow);
            ShotTrail.Follow(arrow.GetComponent<SpriteRenderer>(),round?.Color,seconds:seconds);
        }

        SpriteRenderer Shape(string name,Vector3 origin,Vector2 size,Color col,SpriteFactory.Kind shape=SpriteFactory.Kind.Square)
            => WorldUtil.Rect(effects,name,origin,size,col,1600,shape);
    }
}

