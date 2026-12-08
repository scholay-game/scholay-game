using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 巴克 (SYSTEMS.md 六). Hitting and getting hit build rage. Starting skills:
    ///   1 变身 (full rage): shock wave, then 金刚 for VajraSeconds: a bigger look, bare fists instead of the gun
    ///     (PlayerController brawler mode), super armor, damage reduction, slower, no dodge; then back to normal.
    ///   2 跳跃砸: leap forward and slam down, knocking enemies down around the landing point.
    ///   3 护盾: absorbs damage for a few seconds.
    public class BuckKit : CharacterKit
    {
        public enum Phase { Normal, Vajra }

        public static float GainPerHit = 2.5f, GainPerDamage = 1.2f, VajraSeconds = 10f;
        public static float ShieldHp = 45f, ShieldSeconds = 6f;
        /// Clip prefix of the 金刚 look (gorilla-vajra-idle, ...); actions without their own clip keep the normal one.
        public const string VajraSkin = "gorilla-vajra";

        public static readonly FormDef Vajra = new FormDef
        {
            id = "buck-vajra", name = "金刚", aura = new Color32(255, 214, 90, 255), switchCooldown = 0f, switchStagger = 0f,
            flags = ActorFlag.SuperArmor | ActorFlag.NoDodge,
            mods = new[] { StatMod.Pct(Stat.DamageTaken, -0.45f), StatMod.Pct(Stat.MoveSpeed, -0.3f), StatMod.Pct(Stat.Damage, 0.2f) },
        };

        public readonly Gauge Rage = new Gauge("rage", 100f) { name = "怒气", decayPerSecond = 4f, decayDelay = 3f };
        public Phase State { get; private set; }
        public float PhaseTime { get; private set; }
        public int HumanHp { get; private set; }
        public const float ExtraSecondsPerStrike = .6f;
        public int Slams { get; private set; }
        public int LastSlamHits { get; private set; }
        readonly List<Skill> skills;
        readonly Skill[] equipped = new Skill[RhinoSpecialization.SlotCount];
        readonly Dictionary<string, Skill> catalog = new();
        internal BuckSkillCombat Combat { get; private set; }
        internal int Specialization { get; private set; } = -1;
        public override IReadOnlyList<Skill> Skills => RunSkills ?? (Specialization >= 0 ? equipped : skills);
        internal override Skill PracticeSkill(string id) =>
            PracticeSkillBook.TryFind("gorilla", id, out int route, out int stage) ? Resolve(route, stage) : null;
        internal override bool AddFollower(Enemy victim) => Combat && Combat.AddFollower(victim);
        internal override int Followers => Combat ? Combat.Followers : 0;
        internal override void ClearFollowers() { if (Combat) Combat.ClearFollowers(); }

        internal float DoubleBarrelCritMultiplier(float power)
        {
            if (power <= 1f || State != Phase.Normal || !Combat) return 1f;
            // 双管齐下 modifies a charged shot only when its route core is available.
            if (!KnowsGuide("gorilla.ustadi.charge.core")) return 1f;
            return Mathf.Lerp(1.5f, 2f, Mathf.InverseLerp(1.35f, 2f, power));
        }

        internal override void Equip(int choice)
        {
            if (!ChangeChoice(choice)) return;
            Combat?.ClearActions();
            RhinoSpecialization.Fill(equipped, choice, "gorilla", Resolve);
            Specialization = choice;
        }

        internal static float BaseCooldown(int route, int stage) => SkillCooldowns[route, stage];

        // Core, middle A, middle B, ultimate. Passive slots have no cooldown. 0.2.0 M3: 机械翅膀 about 8 s
        // (planning/0.2.0版本计划.md), 勃朗宁小猴 passive with 竖笛 under it keeping its 5 s, 撼地锤 6 s, 破城拳 5 s.
        static readonly float[,] SkillCooldowns = {
            { 8f, 9f, 10f, 18f }, { 0f, 5f, 9f, 20f },
            { 3f, 8f, 12f, 14f }, { 0f, 7f, 9f, 18f },
            { 2f, 6f, 5f, 16f }, { 2f, 5f, 6f, 11f }
        };

        Skill Resolve(int route, int stage)
        {
            var entry = BuckSpecialization.Get(route, stage);
            if (catalog.TryGetValue(entry.id, out var found)) return found;
            var skill = new Skill { id = "buck." + entry.id, name = entry.name, desc = BuckSpecialization.Instructions(entry),
                cooldown = SkillCooldowns[route, stage], castAnim = false,
                allowAir = entry.id is "ts-12" or "origin-12" or "twin-uzi" or "flamethrower",
                cooldownOnEnd = entry.id is "ts-12" or "origin-12" or "twin-uzi",   // supplies: the cooldown starts when they run out
                passive = entry.id is "double-barrel" or "browning" };
            if (!skill.passive) skill.activate = () => Combat && Combat.Cast(route, entry.id);
            if (entry.id is "thomas-flare" or "giant-circle")
            {   // spin stances: the skill enters the stance, K held or mashed keeps the spin going round after round
                skill.cooldownOnEnd = true;
                skill.activate = () => Combat && ComboStance.Begin(P, skill, "gorilla.tajriba.combo", 4, 15f,
                    () => Combat.CanCastSkill && Combat.TryStartMelee(entry.id), () => Combat.MeleeActive);
            }
            catalog.Add(entry.id, skill);
            return skill;
        }
        bool slamPending;

        /// A supply gun ran dry, timed out or was replaced: its cooldown starts now.
        internal void BeginCooldownOf(string id)
        {
            if (catalog.TryGetValue(id, out var skill)) skill.BeginCooldown();
        }

        public BuckKit(PlayerController p) : base(p)
        {
            skills = new List<Skill>
            {
                new Skill { id = "buck-transform", name = "变身", desc = "怒气满时：震开身边的敌人，变身金刚：体型变大、霸体、减伤，收起枪改用拳头（J 连拳，空中 J 俯冲砸地）", cooldown = 1f, castAnim = false,
                            blocked = () => State != Phase.Normal ? "已经在变身中" : Rage.Value < Rage.max ? $"怒气不足（{Rage.Value:0}/{Rage.max:0}）" : null,
                            run = Transform },
                new Skill { id = "buck-slam", name = "跳跃砸", desc = "向前跃起砸地，击倒落点周围的敌人", cooldown = 6f, castAnim = false,
                            run = () => { if (P.Leap(6.5f, 9.5f)) slamPending = true; } },
                new Skill { id = "buck-shield", name = "护盾", desc = $"获得 {ShieldHp:0} 点护盾，持续 {ShieldSeconds:0} 秒", cooldown = 12f, castTime = 0.35f,
                            run = () => P.GiveShield(ShieldHp, ShieldSeconds, new Color32(255, 214, 90, 255)) },
            };
        }

        public override void Enter()
        {
            Combat = P.GetComponent<BuckSkillCombat>() ?? P.gameObject.AddComponent<BuckSkillCombat>();
            Combat.Bind(P);
            P.AddGauge(Rage);
            CombatEvents.Hit += OnHit;
            CombatEvents.Hurt += OnHurt;
            P.Landed += OnLanded;
            if (State == Phase.Vajra) P.Forms.TryEnter(Vajra, true);
            P.SetSkin(State == Phase.Vajra ? VajraSkin : null);
            P.SetBrawler(State == Phase.Vajra);
        }

        public override void Exit()
        {
            Combat?.Unbind();
            CombatEvents.Hit -= OnHit;
            CombatEvents.Hurt -= OnHurt;
            P.Landed -= OnLanded;
            P.RemoveGauge(Rage.id);
            if (State == Phase.Vajra) EndVajra();
            else
            {
                P.Forms.Exit();
                P.SetSkin(null);
                P.SetBrawler(false);
            }
            slamPending = false;
        }

        void OnHit(HitEvent e)
        {
            // a pellet counts for part of a hit (9 pellets of a full blast ≈ 5 hits of rage)
            if (ReferenceEquals(e.owner, P) && e.procCoef > 0 && State != Phase.Vajra) Rage.Add(GainPerHit * Mathf.Clamp(e.procCoef * 2.2f, 0.3f, 1f));
        }

        void OnHurt(HurtEvent e)
        {
            if (ReferenceEquals(e.victim, P) && State != Phase.Vajra) Rage.Add(e.damage * GainPerDamage);
        }

        void OnLanded()
        {
            if (!slamPending) return;
            slamPending = false;
            Slams++;
            GameAudio.Action(GameAudio.Cue.GroundSlam, P.X);
            var g = P.Body.GroundPoint;
            FxClip.Play("ground-slam", g, P.Body.SortingOrder + 9, width: 3.6f, share: true);
            GameFeel.Blur(0.1f);
            GameFeel.Shake(0.28f, 0.22f);
            LastSlamHits = Floor.HitArea(P, P.X, P.Depth, 2.0f, 0.7f, 34, 44, HitType.Down, 7f, 0.5f,
                onDamage: ExtendFromStrike);
        }

        /// 变身 goes straight into 金刚 (bare fists); the bar drains over VajraSeconds as its timer.
        void Transform()
        {
            Rage.Set(Rage.max);
            Rage.decayPerSecond = 0f;
            Enter(Phase.Vajra);
            var c = P.Center;
            FxClip.Play("power-burst", c, P.Body.SortingOrder + 10, width: 2.4f, seconds: .7f, fade: .15f, share: true);
            GameFeel.Blur(0.2f);
            GameFeel.Shake(0.3f, 0.25f);
            Floor.HitArea(P, P.X, P.Depth, 2.6f, 0.8f, 18, 24, HitType.Down, 8f, 0.5f);
        }

        void Enter(Phase ph)
        {
            if (ph == Phase.Vajra)
            {
                HumanHp = P.Hp;
                P.SetFormHealth(P.maxHp);
            }
            else
            {
                P.SetFormHealth(HumanHp);
                HumanHp = 0;
            }
            State = ph;
            PhaseTime = 0f;
            P.Forms.TryEnter(ph == Phase.Vajra ? Vajra : null, true);
            P.SetSkin(ph == Phase.Vajra ? VajraSkin : null);
            P.SetBrawler(ph == Phase.Vajra);   // 金刚 fights with bare fists: J punches, no gun, no reload
        }

        internal void EndVajra()
        {
            if (State != Phase.Vajra) return;
            waitingForPracticeAction = false;
            Rage.Set(0f);
            Rage.decayPerSecond = 4f;
            Enter(Phase.Normal);
        }

        internal void ExtendFromStrike()
        {
            if (State != Phase.Vajra) return;
            PhaseTime = Mathf.Max(0f, PhaseTime - ExtraSecondsPerStrike);
            UpdateClock();
        }

        bool waitingForPracticeAction;

        internal void PrepareVajraPractice()
        {
            DevVajra();
            waitingForPracticeAction = State == Phase.Vajra;
        }

        void UpdateClock() => Rage.Set(Rage.max * Mathf.Clamp01(1f - PhaseTime / Mathf.Max(.001f, VajraSeconds)));

        /// Dev panel: fill the bar now.
        public void DevFillRage() { Rage.Set(Rage.max); }

        /// Dev panel: skip frenzy and go straight into 金刚.
        public void DevVajra()
        {
            if (State == Phase.Vajra || !P.IsAlive || P.Hp <= 0) return;
            Rage.Set(Rage.max);
            Rage.decayPerSecond = 0f;
            Enter(Phase.Vajra);
        }

        public override void Tick(float dt)
        {
            if (State == Phase.Normal && (Dev.RageLock || LanMenu.CampPractice != null)) Rage.Add(Rage.max);
            if (State == Phase.Normal) return;
            if (waitingForPracticeAction && P.State == PlayerState.Free && !P.IsChargingRanged) return;
            waitingForPracticeAction = false;
            PhaseTime += dt;
            UpdateClock();
            if (PhaseTime >= VajraSeconds) EndVajra();
        }

        public override string Title => State switch
        {
            Phase.Vajra => $"金刚 {VajraSeconds - PhaseTime:0.0} 秒 · K 三连，空中 K 横拳 · 空中 J 砸地",
            _ when P.UsesRunSkills => "近战技",
            _ when Specialization >= 0 => $"巴克 · 六线专精    怒气 {Rage.Value:0}/{Rage.max:0}",
            _ => Rage.Value >= Rage.max ? "怒气满了！技能 1「变身」金刚" : $"怒气 {Rage.Value:0}/{Rage.max:0}（满了用技能 1 变身金刚）",
        };

        public override float GaugeFraction => Rage.Fraction;
        public override Color GaugeColor => State == Phase.Vajra ? Vajra.aura : new Color32(230, 120, 90, 255);
    }
}
