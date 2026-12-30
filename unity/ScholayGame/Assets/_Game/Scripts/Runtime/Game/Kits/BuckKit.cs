using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 巴克 (SYSTEMS.md 六). Hitting and getting hit build rage (shown on the bar; nothing spends it since the 金刚
    /// transformation was dropped, 主创 12-18). Starting skills of the old kit, used only without a route:
    ///   跳跃砸: leap forward and slam down, knocking enemies down around the landing point.
    ///   护盾: absorbs damage for a few seconds.
    public class BuckKit : CharacterKit
    {
        public static float GainPerHit = 2.5f, GainPerDamage = 1.2f;
        public static float ShieldHp = 45f, ShieldSeconds = 6f;
        /// The body under 猿之重械's art (BuckFumboCombat): the big ape's clips (gorilla-vajra-idle, -punch-1, ...) time
        /// its fists; actions without their own clip keep the normal one.
        public const string RigSkin = "gorilla-vajra";

        public readonly Gauge Rage = new Gauge("rage", 100f) { name = "怒气", decayPerSecond = 4f, decayDelay = 3f };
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
        internal override GameObject LastFollower => Combat ? Combat.LastFollower : null;
        internal override void DropFollower(GameObject follower) { if (Combat) Combat.DropFollower(follower); }
        internal override (LayeredClip clip, int frame)? CatchPose(float held) => Combat ? Combat.ShoulderGuard(held) : null;
        internal override void LeaveRoom()
        {
            if (Combat) Combat.SendTroopAway();
            foreach (var id in new[] { "recorder", "leaf-flute", "golden-hair" }) Made(id)?.Refund();
        }
        internal override void ClearFollowers() { if (Combat) Combat.ClearFollowers(); }

        internal float DoubleBarrelCritMultiplier(float power)
        {
            if (power <= 1f || !Combat) return 1f;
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

        internal static float BaseCooldown(int route, int stage) => route == 0 && stage > 0 ? ArmorCooldowns[stage]
            : route == 2 && stage > 0 ? GunCooldowns[stage]
            : SkillRules.Cooldown(route, stage, SkillCooldowns[route, stage]);
        // 猿骑重铠, 大圣重铠, 猿之重械 (主创 12-23): long, from the moment the armour is broken
        static readonly float[] ArmorCooldowns = { 0f, 60f, 60f, 90f };
        // 乌斯塔 I's three guns have their own (主创 12-22 尺子): Origin-12, TS-12, 双乌兹
        static readonly float[] GunCooldowns = { 0f, 10f, 6.4f, 15f };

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
                cooldown = BaseCooldown(route, stage), castAnim = false,
                allowAir = entry.id is "ts-12" or "origin-12" or "twin-uzi",   // 喷火器 is a standing Ub move since 12-21
                cooldownOnEnd = entry.id is "ts-12" or "origin-12" or "twin-uzi",   // supplies: the cooldown starts when they run out
                passive = entry.id is "double-barrel" or "browning" };
            if (!skill.passive) skill.activate = () => Combat && Combat.Cast(route, entry.id);
            // 主创 12-23: no guns in 猿骑重铠 and 大圣重铠; J and J+L are the armour's own there (BuckArmorCombat)
            if (route is 2 or 3) skill.blocked = () => Combat && Combat.WornArmor ? "重铠" : null;
            // 主创 12-21: a lasting effect starts its cooldown when it ends; no second cast while it is on (that would keep
            // it up for ever). Ta's moves start theirs on cast; Tb's stances when they close (ComboStance); the supply guns
        // start theirs themselves (BeginCooldownOf).
            System.Func<bool> on = entry.id switch {
                "mech-wings" => () => Combat && Combat.WingsOut,
                "ape-knight" or "cudgel-king" or "ape-rig" => () => Combat && Combat.FumboArmor == entry.id,
                "leaf-flute" or "golden-hair" => () => Combat && Combat.Summoned(entry.id),
                "flamethrower" => () => Combat && Combat.RangedSkillId == "flamethrower",
                _ => null };
            if (on != null)
            {
                skill.Lasting(on);
                if (route == 0) skill.turnBack = () => Combat && Combat.TakeArmorOff(entry.id);
                skill.activate = () => !skill.WaitingForEnd && Combat && Combat.FumboArmor != entry.id && Combat.Cast(route, entry.id);
            }
            if (entry.id is "thomas-flare" or "giant-circle" or "inch-punch")
            {   // Tb (主创 12-21): the skill opens a stance of N segments for 15 s; each tap of K plays the next one (a whiff
                // spends it too); the cooldown starts when they or the time run out. 寸拳's last segment is the finisher (gold).
                skill.cooldownOnEnd = true;
                int segments = entry.id switch {
                    "thomas-flare" => BuckSkillCombat.FlareSegments, "giant-circle" => BuckSkillCombat.CircleSegments,
                    _ => BuckSkillCombat.InchSegments };
                int gold = entry.id == "inch-punch" ? 1 << (segments - 1) : 0;
                skill.activate = () =>
                {
                    if (!Combat) return false;
                    float power = Combat.ComboPower(entry.id);   // the skill level's power, taken when the stance opens
                    int next = 0;
                    return ComboStance.Begin(P, skill, "gorilla.tajriba.combo", segments, 15f, () =>
                    {
                        if (!Combat.CanCastSkill || !Combat.TryStartMelee(entry.id, next, power)) return false;
                        next++;
                        return true;
                    }, () => Combat.MeleeActive, gold);
                };
            }
            catalog.Add(entry.id, skill);
            return skill;
        }
        bool slamPending;

        /// The skill `id` if it has been made, else null.
        internal Skill Made(string id) => catalog.TryGetValue(id, out var skill) ? skill : null;

        /// A supply gun ran dry, timed out or was replaced: its cooldown starts now.
        internal void BeginCooldownOf(string id)
        {
            if (catalog.TryGetValue(id, out var skill)) skill.BeginCooldown();
        }

        public BuckKit(PlayerController p) : base(p)
        {
            skills = new List<Skill>
            {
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
        }

        public override void Exit()
        {
            Combat?.Unbind();
            CombatEvents.Hit -= OnHit;
            CombatEvents.Hurt -= OnHurt;
            P.Landed -= OnLanded;
            P.RemoveGauge(Rage.id);
            slamPending = false;
        }

        void OnHit(HitEvent e)
        {
            // a pellet counts for part of a hit (9 pellets of a full blast ≈ 5 hits of rage)
            if (ReferenceEquals(e.owner, P) && e.procCoef > 0) Rage.Add(GainPerHit * Mathf.Clamp(e.procCoef * 2.2f, 0.3f, 1f));
        }

        void OnHurt(HurtEvent e)
        {
            if (ReferenceEquals(e.victim, P)) Rage.Add(e.damage * GainPerDamage);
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
            LastSlamHits = Floor.HitArea(P, P.X, P.Depth, 2.0f, 0.7f, 34, 44, HitType.Down, 7f, 0.5f);
        }

        /// Dev panel: fill the bar now.
        public void DevFillRage() { Rage.Set(Rage.max); }

        public override void Tick(float dt)
        {
            if (Dev.RageLock || LanMenu.CampPractice != null) Rage.Add(Rage.max);
        }

        public override string Title => P.UsesRunSkills ? PracticeSkillBook.Codes[4]
            : Specialization >= 0 ? $"巴克 · 六线专精    怒气 {Rage.Value:0}/{Rage.max:0}" : $"怒气 {Rage.Value:0}/{Rage.max:0}";

        public override float GaugeFraction => Rage.Fraction;
        public override Color GaugeColor => new Color32(230, 120, 90, 255);
    }
}
