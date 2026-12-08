using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 热烈 with the rainbow staff (SYSTEMS.md 六): every swing of the staff launches a magic orb (unlimited, no reload).
    /// Starting skills:
    ///   1 追踪法弹: five orbs that home in on enemies across depth lines.
    ///   2 范围挥击: a close-range sweep of the staff that launches enemies in front (and a little behind).
    ///   3 魔法护盾: absorbs damage for a few seconds.
    ///   4 元素倾泻: five straight orbs from the Ustadi rapid-fire core.
    public class WizardKit : CharacterKit
    {
        public static float ShieldHp = 55f, ShieldSeconds = 6f;
        static readonly Color[] Rainbow =
        {
            new Color32(255, 120, 120, 255), new Color32(255, 190, 110, 255), new Color32(255, 240, 120, 255),
            new Color32(140, 235, 150, 255), new Color32(130, 200, 255, 255), new Color32(200, 150, 255, 255),
        };
        int shot;
        public int SweepHits { get; private set; }
        readonly List<Skill> skills;
        public override IReadOnlyList<Skill> Skills => RunSkills ?? (GuideSkills ?? skills);
        protected override IReadOnlyList<Skill> StarterSkills => skills;
        internal WizardPractice Practice { get; private set; }
        internal override bool AddFollower(Enemy victim) => Practice && Practice.AddFollower(victim);
        internal override int Followers => Practice ? Practice.Followers : 0;
        internal override void ClearFollowers() { if (Practice) Practice.ClearFollowers(); }
        internal override bool Concealed => Practice && Practice.Concealed;
        internal override bool OccupiesControls => Practice && Practice.OccupiesControls;

        internal override Skill PracticeSkill(string id)
        {
            if (!WizardPractice.TrySpell(id, out var spell)) return null;
            if (!Practice) Practice = P.gameObject.AddComponent<WizardPractice>();
            return Practice.MakeSkill(spell, id);
        }

        public override void Exit() { if (Practice) Practice.ResetPractice(); }

        public WizardKit(PlayerController p) : base(p)
        {
            skills = new List<Skill>
            {
                new Skill { id = "zebra-homing", name = "追踪法弹", desc = "放出 5 颗会追人的法弹（不受深度线限制）", cooldown = 6f, castTime = 0.5f, run = Homing },
                new Skill { id = "zebra-sweep", name = "范围挥击", desc = "法杖横扫身前，挑飞近处的敌人", cooldown = 4f, castTime = 0.3f, run = Sweep },
                new Skill { id = "zebra-shield", name = "魔法护盾", desc = $"获得 {ShieldHp:0} 点护盾，持续 {ShieldSeconds:0} 秒", cooldown = 12f, castTime = 0.35f,
                            run = () => P.GiveShield(ShieldHp, ShieldSeconds, new Color32(200, 160, 255, 255)) },
                new Skill { id = "re-ustadi-rapid-core", name = "元素倾泻", desc = "装填 8 组法弹，15 秒内每点一下 J，朝面向的方向沿同一条水平线发射 5 颗",
                            cooldown = 4f, castAnim = false, cooldownOnEnd = true },
            };
            var barrage = skills[3];
            barrage.activate = () => FireSupply.Begin(P, barrage, "zebra.ustadi.rapid", 8, "组", 15f, .55f,
                _ => P.StartCoroutine(ElementalBarrage()));
        }

        static readonly Color ChargedOrb = new Color32(147, 250, 230, 255);
        const string ChargeSkill = "zebra.ustadi.charge.core";

        public override void OnFire(ref BulletMod b)
        {
            b.color = Rainbow[shot++ % Rainbow.Length];
            if (P.LastRangedPower <= 1f) return;
            // Practice grants the whole book on entry. An unlocked solo skill also works without a hotbar slot.
            if (P.RunSkillLevel(ChargeSkill) <= 0) return;
            if (P.PracticeBook == null && !KnowsGuide(ChargeSkill) && !(GuideChoice < 0 && P.keyboardEnabled && !LanSession.Active && LanProgress.HasUnlockedSkill(ChargeSkill))) return;
            b.color = ChargedOrb;
            b.extraPierce = int.MaxValue - P.Def.pierce;
            var muzzle = P.View.MuzzleWorld() ?? P.Center;
            FxClip.Play("magic-cast", muzzle, P.Body.SortingOrder + 12, width: 1.05f, tint: ChargedOrb, seconds: .3f, share: true);
        }

        IEnumerator ElementalBarrage()
        {
            var facing = P.Facing;
            var muzzle = P.View.MuzzleWorld() ?? (P.Body.GroundPoint + new Vector3(facing * .8f, .8f));
            float depth = P.Depth;
            float height = muzzle.y - P.Body.GroundPoint.y;
            var interval = new WaitForSeconds(.1f);
            for (int i = 0; i < 5 && P.IsAlive && P.Kit == this; i++)
            {
                var color = Rainbow[i];
                Shot.Spawn(P.Def, muzzle.x, depth, height, facing, 0f, false, PlayerController.DepthTolerance,
                    owner: P, source: DamageSource.Skill, tint: color);
                FxClip.Play("magic-cast", muzzle, P.Body.SortingOrder + 8, width: .7f, tint: color, seconds: .25f, share: true);
                GameAudio.Action(GameAudio.Cue.Magic, muzzle.x, .92f + .05f * i);
                if (i < 4) yield return interval;
            }
        }

        void Homing()
        {
            var m = P.View.MuzzleWorld() ?? (P.Body.GroundPoint + new Vector3(P.Facing * 0.8f, 0.8f, 0));
            float h = m.y - P.Body.GroundPoint.y;
            var taken = new List<Enemy>();
            for (int i = 0; i < 5; i++)
            {
                var t = Floor.Nearest(P.X, P.Depth, 14f, 3f, taken);
                if (t) taken.Add(t);
                float spread = (i - 2) * 0.9f;
                var kick = new Vector3(P.Facing * 4f, spread, 2.5f + Mathf.Abs(spread));
                HomingOrb.Spawn(P, t, m.x, P.Depth, h, kick, Rainbow[i % Rainbow.Length]);
            }
            FxClip.Play("magic-cast", m, P.Body.SortingOrder + 8, width: .95f, tint: Rainbow[5], seconds: .3f, share: true);
        }

        void Sweep()
        {
            GameAudio.Swing(P, 2);
            float cx = P.X + P.Facing * 0.7f;
            var c = P.View.clip && P.View.clip.HasBakedWeapon ? P.View.MuzzleWorld().Value : P.Body.GroundPoint + new Vector3(P.Facing * 0.7f, 0.7f, 0);
            FxClip.Play("arcane-burst", c, P.Body.SortingOrder + 9, width: 3.2f, seconds: .5f, share: true);
            GameFeel.Shake(0.16f, 0.14f);
            SweepHits += Floor.HitArea(P, cx, P.Depth, 1.5f, 0.6f, 38, 50, HitType.Launch, 6f, 0.5f);
        }

        public override string Title => P.ShieldHp > 0 ? $"魔法护盾 {P.ShieldHp:0}" : null;
        public override float GaugeFraction => P.ShieldHp > 0 ? P.ShieldHp / ShieldHp : -1f;
        public override Color GaugeColor => new Color32(200, 160, 255, 255);
    }
}
