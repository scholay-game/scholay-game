using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    // The guide and the practice loadout share these six routes and their live skills.
    internal sealed partial class YamiPracticeCombat : MonoBehaviour, ISkillSupply, ITimedForm
    {
        // The card forms that last (deer, yak, white giraffe) show their seconds on the shared bar; the archerfish dive is a dodge.
        public bool FormActive => form > 0;
        public float FormSecondsLeft => Mathf.Max(0f, formTime);
        public float FormSeconds => form == 3 ? 15f : 10f;
        public string FormName => form >= 0 ? FormNames[form] : "";
        static readonly Color Water = new Color32(74,203,243,255), Ember = new Color32(252,117,47,255),
            Frost = new Color32(181,235,255,255), Gold = new Color32(255,212,109,255),
            Leaf = new Color32(138,212,118,255), Violet = new Color32(197,108,255,255);
        static readonly string[] FormNames = { "射水鱼", "梅花鹿", "牦牛", "白色精灵长颈鹿" };
        readonly Dictionary<string, Skill> cards = new();
        PlayerController p;
        Transform effects;
        int aimRoute = -1, aimSlot, form = -1;
        float aimTime, aimLimit, idleAim, formTime, jumpSpeed, fieldBeat;
        Vector2 aim, start;
        SpriteRenderer cursor;
        SpriteRenderer formVisual;
        readonly List<SpriteRenderer> hidden = new();
        PlayerController rider;
        float fistUntil, legUntil, handUntil;
        bool performing;
        public string Readout => aimRoute >= 0 ? (aimRoute == 3 ? $"蓄力 {aimTime:0.0}/{aimLimit:0.0}秒" : "方向键瞄准　J / K 确认") :
            form >= 0 ? $"卡牌变身 · {FormNames[form]}　{FormSecondsLeft:0.0}秒" :
            Time.time < legUntil ? $"无影腿　{legUntil-Time.time:0}秒" : Time.time < handUntil ? $"黑手　{handUntil-Time.time:0}秒" :
            Time.time < fistUntil ? $"形意拳　{fistUntil-Time.time:0}秒" : "雅美 · 卡牌、弓术与体术";
        internal float Progress => aimRoute >= 0 ? Mathf.Clamp01(aimTime / Mathf.Max(.1f, aimLimit)) : -1f;
        internal bool OccupiesControls => form >= 0 || aimRoute >= 0 || performing;
        internal bool Submerged => form == 0 && formTime <= .58f && formTime >= .2f;
        internal bool MeleeBuffActive => Time.time < legUntil || Time.time < handUntil || Time.time < fistUntil;
        // The body-art buffs count down on the meter like the other supplies (in seconds).
        float BuffUntil => Time.time < handUntil ? handUntil : Time.time < legUntil ? legUntil : fistUntil;
        float BuffTotal => Time.time < handUntil ? 10f : Time.time < legUntil ? 30f : 60f;
        public bool SupplyActive => MeleeBuffActive && form < 0 && aimRoute < 0;
        public int SupplyRemaining => Mathf.CeilToInt(Mathf.Max(0f, BuffUntil - Time.time));
        public int SupplyCapacity => Mathf.RoundToInt(BuffTotal);
        public bool SupplyExpiring => SupplyActive && BuffUntil - Time.time <= 3f;
        public string SupplyLabel => $"剩 {SupplyRemaining} 秒";
        internal float ReachBonus => Time.time < legUntil ? 2.1f : Time.time < fistUntil ? 1.6f : 0f;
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
            EndAim(); EndForm();
            if (effects) Destroy(effects.gameObject);
            if (performing && p) p.Body.height = 0f;   // a move cut off mid-hop (居合, 侧身挑弓, 后撩踢) lands
            pets.Clear(); arrowMark = null; performing = false;
            fistUntil = legUntil = handUntil = 0f;
            p = null;
        }

        void OnDestroy() => Unbind();

        // 浮空追踪箭 (a supply) starts its timer when it runs out; 古式居合 (the J+L 居合) is instant
        internal static float BaseCooldown(int route, int stage) => route == 2 && stage == 1 ? 8f : route == 2 && stage == 0 ? 3f : .35f;

        internal Skill Resolve(string id)
        {
            if (!PracticeSkillBook.TryFind("giraffe", id, out int route, out int slot)) return null;
            if (!cards.TryGetValue(id, out var skill))
            {
                skill = new Skill { id=id, name=PracticeSkillBook.Name(id), desc=PracticeSkillBook.Detail(id),
                    cooldown=BaseCooldown(route, slot), castAnim=false, activate=()=>Cast(route,slot) };
                if (route==2 && slot==1)
                {   // tracking arrows are a J supply (see FireSupply)
                    var supply=skill;
                    supply.cooldownOnEnd=true;
                    supply.activate=()=>RapidSupply(supply);
                }
                cards.Add(id,skill);
            }
            return skill;
        }

        bool Cast(int route, int slot)
        {
            if (!p || !p.IsAlive || performing) return false;
            if (aimRoute >= 0)
            {
                if (aimRoute != route || aimSlot != slot) return false;
                if (aimRoute != 3 || aimTime >= aimLimit) ReleaseAim();
                return true;
            }
            if (form >= 0)
            {
                if (route != 0) { p.Say("再按变身技能可恢复原身"); return false; }
                bool same = form == slot;
                EndForm();
                if (same) return true;
            }
            switch (route)
            {
                case 0:
                    if (slot==0) BeginForm(0); else BeginAim(route,slot);
                    break;
                case 1: SummonPet(slot); break;
                case 2:
                    if (slot==2) BeginAim(route,slot);
                    else if (slot==3) return SealStrongest(false);
                    else if (slot==0) return AncientIai();
                    else StartCoroutine(TrackingVolley());
                    break;
                case 3:
                    if (slot==0) return false;
                    if (slot==3) return SealStrongest(true);
                    BeginAim(route,slot); break;
                case 4: return Technique(slot);
                case 5: return BodyArt(slot);
                default: return false;
            }
            return true;
        }

        void BeginAim(int route,int slot)
        {
            aimRoute=route; aimSlot=slot; aimTime=idleAim=0f;
            aimLimit=route==3 ? 3f : 1.2f;
            var nearest = route==3 && slot<2 ? null : Nearest(At + new Vector2(p.Facing*1.8f,0), 6f);
            aim = nearest ? new Vector2(nearest.X, nearest.Depth) : At + new Vector2(p.Facing*3.5f,0);
            aim=Clamp(aim);
            cursor=WorldUtil.Rect(effects,"落点",Floor.Point(aim.x,aim.y,.05f),new Vector2(1.15f,.36f),
                route==3 ? Ember : Gold, Floor.Order(aim.y)+4,SpriteFactory.Kind.Ring);
            FloorDecal.Target(cursor,aim.x,aim.y,.575f,cursor.color);
            LanVisual.Track(cursor);   // in co-op she aims on her own screen, and her team sees where it will land
            p.CancelRangedInput();
            p.Say(route==3 ? "方向键调落点，蓄满发射" : "方向键调落点，J / K 确认");
            GameAudio.Action(route==3?GameAudio.Cue.ChargeReady:GameAudio.Cue.Magic,p.X);
        }

        void EndAim()
        {
            aimRoute=-1;
            if(cursor) { LanVisual.End(cursor); Destroy(cursor.gameObject); }
            cursor=null;
        }

        void ReleaseAim()
        {
            int route=aimRoute,slot=aimSlot;
            EndAim(); p.CancelRangedInput();
            if(route==0) StartCoroutine(CardTravel(slot,aim));
            else if(route==2) { AscendArrow(); StartCoroutine(HolyRain(aim)); }
            else ReleaseCharged(slot,aim);
        }

        internal bool Controls(float dt,Vector2 move,bool jump,bool melee)
        {
            if (!p || !p.IsAlive) return false;
            if(aimRoute>=0)
            {
                if(p.State is PlayerState.Hurt or PlayerState.Down)
                {   // A hit breaks the aim, so the hurt and down timers run as usual.
                    string name=PracticeSkillBook.Name(PracticeSkillBook.GuideId("giraffe",aimRoute,aimSlot));
                    p.Say((name==""?"瞄准":name)+" 被打断");
                    EndAim(); p.CancelRangedInput();
                    return false;
                }
                aimTime+=dt;
                aim=Clamp(aim+new Vector2(move.x*6f,move.y*3.4f)*dt);
                p.YamiAimPose(aimTime, aim.x - p.X);
                idleAim=move.sqrMagnitude<.04f? idleAim+dt : 0f;
                FloorDecal.Target(cursor,aim.x,aim.y,.575f,cursor.color);cursor.sortingOrder=Floor.Order(aim.y)+4;
                bool confirm=melee || (p.keyboardEnabled && (Keyboard.current?.jKey.wasPressedThisFrame==true ||
                    Gamepad.current?.buttonWest.wasPressedThisFrame==true));
                if(aimRoute==3 ? aimTime>=aimLimit : confirm || idleAim>=aimLimit) ReleaseAim();
                return true;
            }
            if(form>=0) { FormControls(dt,move,jump,melee); return true; }
            return performing;
        }

        internal void Tick(float dt)
        {
            if (!p.IsAlive)
            {
                if (form>=0) EndForm();
                if (aimRoute>=0) EndAim();
                return;
            }
            // A skill's wind-up skips Controls (PlayerController.TickSkillWindup): no keys reach the form, as for any hero
            // winding up, but it goes on as if she had let go of them instead of holding one picture until the cast lands.
            if (form>=0 && p.CastingSkill!=null) FormControls(dt,Vector2.zero,false,false);
            TickPets(dt);
        }

        Vector2 Clamp(Vector2 pos) => new(Mathf.Clamp(pos.x,p.minX,p.maxX), Mathf.Clamp(pos.y,DepthBody.MinDepth,DepthBody.MaxDepth));
        static bool Valid(Enemy e) => e && e.Alive && e.isActiveAndEnabled;
        static Enemy Nearest(Vector2 pos,float range)
        {
            Enemy best=null; float distance=range*range;
            foreach(var enemy in Enemy.AttackTargets)
            {
                if(!Valid(enemy)) continue;
                float d=(pos-new Vector2(enemy.X,enemy.Depth)).sqrMagnitude;
                if(d<distance) { distance=d; best=enemy; }
            }
            return best;
        }

        void Deal(Enemy enemy,int damage,HitType hit=HitType.Light, Element element=Element.None,
            StatusDef status=null, DamageSource source=DamageSource.Skill,bool arrow=false,bool charged=false,float knock=-1f)
        {
            if(!p || !p.IsAlive || !Valid(enemy)) return;
            var result=DamageSystem.Deal(new DamagePacket {attacker=p,owner=p,source=source,element=element,
                min=damage,max=damage,procCoef=source==DamageSource.Summon ? CombatEvents.SummonProcCoef : .65f,
                status=status,statusStacks=1,reaction=new HitInfo{type=hit,dirX=Mathf.Sign(enemy.X-p.X),
                knock=knock>=0f ? knock : hit==HitType.Launch ? 5f : .35f, shake=hit==HitType.Heavy ? .09f : .045f,point=enemy.Center,meleeFinisher=hit==HitType.Launch,
                chargePower=charged?2f:1f,chargeAccent=charged}},enemy);
            if(arrow && result.damage>0) arrowMark=enemy;
        }

        void Area(Vector2 center,float width,float depth,int damage,HitType hit=HitType.Light,Element element=Element.None,StatusDef status=null)
        {
            foreach(var e in Enemy.AttackTargets.ToArray())
                if(Valid(e) && Mathf.Abs(e.X-center.x)<width+e.halfWidth && Mathf.Abs(e.Depth-center.y)<depth) Deal(e,damage,hit,element,status);
        }

        void Pulse(Vector3 pos,Color col,float width,float life=.23f)
        {
            if(!FxClip.Play("spell-flash",pos,1700,width:width,tint:col,seconds:life*1.6f,share:true))
                Fx.Spawn(SpriteFactory.Kind.Ring,pos,col,life,.12f,growTo:width,order:1700);
        }
        void Sound(GameAudio.Cue cue) => GameAudio.Action(cue,p.X);
        void AscendArrow()
        {
            LanVisual.Track(Fx.Spawn(SpriteFactory.Kind.Bullet,p.Center,Color.white,.29f,.72f,Vector2.up*14f,angle:88f,order:1700,art:"shot-arrow"));
            Sound(GameAudio.Cue.Shot);
        }

        SpriteRenderer Shape(string name,Vector3 origin,Vector2 size,Color col,SpriteFactory.Kind shape=SpriteFactory.Kind.Square)
            => WorldUtil.Rect(effects,name,origin,size,col,1600,shape);
    }
}

