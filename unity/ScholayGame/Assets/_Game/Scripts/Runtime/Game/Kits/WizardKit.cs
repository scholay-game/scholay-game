using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 热烈 with the peach-wood sword (SYSTEMS.md 六; the rainbow staff until 12-18): every thrust sends a paper talisman
    /// (unlimited, no reload).
    /// Starting skills:
    ///   1 追踪法弹: five orbs that home in on enemies across depth lines.
    ///   2 范围挥击: a close-range sweep of the staff that launches enemies in front (and a little behind).
    ///   3 魔法护盾: absorbs damage for a few seconds.
    /// (The fourth, 元素倾泻, was deleted 12-21: its fan of five bolts lives on in 元素狂涌, WizardPractice.Rapid.cs.)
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
        internal override GameObject LastFollower => Practice ? Practice.LastFollower : null;
        internal override void DropFollower(GameObject follower) { if (Practice) Practice.DropFollower(follower); }
        internal override void LeaveRoom() { if (Practice) Practice.SendSummonsAway(); }
        internal override void ClearFollowers() { if (Practice) Practice.ClearFollowers(); }
        internal override (LayeredClip clip, int frame)? CatchPose(float held) => Practice && Practice.SealGuard is { } guard && guard ? (guard, guard.FrameAt(held)) : null;
        internal override bool Concealed => Practice && Practice.Concealed;
        internal override SpriteRenderer FormBody => Practice ? Practice.FormBody : null;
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
                new Skill { id = "zebra-sweep", name = "范围挥击", desc = "木剑横扫身前，挑飞近处的敌人", cooldown = 4f, castTime = 0.3f, run = Sweep },
                new Skill { id = "zebra-shield", name = "魔法护盾", desc = $"获得 {ShieldHp:0} 点护盾，持续 {ShieldSeconds:0} 秒", cooldown = 12f, castTime = 0.35f,
                            run = () => P.GiveShield(ShieldHp, ShieldSeconds, new Color32(200, 160, 255, 255)) },
            };
        }

        static readonly Color ChargedOrb = new Color32(147, 250, 230, 255);
        /// What the charge's level adds to the shot being fired (1 = a plain tap; 主创 12-22: it grows like 雅美's).
        internal float ChargeRank { get; private set; } = 1f;
        const string ChargeSkill = "zebra.ustadi.charge.core";

        public override void OnFire(ref BulletMod b)
        {
            b.color = Color.white;   // the talisman keeps its own yellow paper and red spiral
            shot++;
            ChargeRank = 1f;
            if (P.LastRangedPower <= 1f) return;
            // Practice grants the whole book on entry. An unlocked solo skill also works without a hotbar slot.
            if (P.RunSkillLevel(ChargeSkill) <= 0) return;
            if (P.PracticeBook == null && !KnowsGuide(ChargeSkill) && !(GuideChoice < 0 && P.keyboardEnabled && !LanSession.Active && LanProgress.HasUnlockedSkill(ChargeSkill))) return;
            b.color = ChargedOrb;
            ChargeRank = RunSkillTuning.Power(P, ChargeSkill);
            b.extraPierce = int.MaxValue - P.Def.pierce;
            if (Practice && Practice.ThrowsItself) return;   // a stone or a glob of lava, no staff light
            var muzzle = P.View.MuzzleWorld() ?? P.Center;
            FxClip.Play("magic-cast", muzzle, P.Body.SortingOrder + 12, width: 1.05f, tint: ChargedOrb, seconds: .3f, share: true);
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
