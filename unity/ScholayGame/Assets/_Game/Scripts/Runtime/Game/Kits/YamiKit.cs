using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 雅美: owl summons that inherit her items (SYSTEMS.md 六). A fallen owl costs Yami nothing; it comes back after a
    /// cool-down. Starting skills:
    ///   1 召唤物切换: cycles three styles of the same owl — a flock of small fast owls / one big heavy owl / owls with a
    ///     spore aura that spreads by contact.
    ///   2 天降箭矢: arrows rain on an area in front of her.
    ///   3 祝福法阵: a circle on the floor that blesses (damage, attack speed, slow healing) whoever stands in it.
    public partial class YamiKit : CharacterKit
    {
        public static float RespawnSeconds = 6f;

        public static readonly SummonStyle Big = new SummonStyle
        {
            id = "big", name = "蓄力召唤", hint = "1 只大猫头鹰，慢而重", count = 1, scale = 1.5f, tint = new Color(1f, 0.95f, 0.85f),
            hp = 160, dmgMin = 38, dmgMax = 52, attackInterval = 1.8f, hit = HitType.Heavy, knock = 7f,
        };
        public static readonly SummonStyle Flock = new SummonStyle
        {
            id = "flock", name = "召唤物群", hint = "3 只小猫头鹰，快而轻", count = 3, scale = 0.8f, tint = Color.white,
            hp = 45, dmgMin = 9, dmgMax = 13, attackInterval = 0.9f, hit = HitType.Light, knock = 2.5f,
        };
        public static readonly SummonStyle Spread = new SummonStyle
        {
            id = "spread", name = "状态扩散", hint = "2 只猫头鹰带孢子光环，接触扩散", count = 2, scale = 1f, tint = new Color(0.82f, 1f, 0.7f),
            hp = 70, dmgMin = 8, dmgMax = 11, attackInterval = 1.2f, hit = HitType.Light, knock = 2f,
            aura = StatusDef.Spore, auraRadius = 1.1f, auraEvery = 0.8f,
        };
        public static readonly SummonStyle[] Styles = { Flock, Big, Spread };

        public int Index { get; private set; }
        public SummonStyle Style => Styles[Index];
        readonly List<Summon> slots = new List<Summon>();
        readonly List<float> respawnAt = new List<float>();
        float spreadClock;
        readonly List<Skill> skills;
        readonly List<Skill> skillsWithCharge;
        public override IReadOnlyList<Skill> Skills => RunSkills ?? (GuideSkills ?? StarterSkills);
        protected override IReadOnlyList<Skill> StarterSkills => LearnedCharge ? skillsWithCharge : skills;
        bool active;
        internal YamiPracticeCombat Practice { get; private set; }
        float absentSince;
        internal override bool AddFollower(Enemy victim) => Practice && Practice.AddFollower(victim);
        internal override int Followers => Practice ? Practice.Followers : 0;
        internal override GameObject LastFollower => Practice ? Practice.LastFollower : null;
        internal override void DropFollower(GameObject follower) { if (Practice) Practice.DropFollower(follower); }
        internal override void LeaveRoom() { if (Practice) Practice.SendSummonsAway(); }
        internal override void ClearFollowers() { if (Practice) Practice.ClearFollowers(); }
        internal override bool Concealed => Practice && Practice.Concealed;
        internal override SpriteRenderer FormBody => Practice ? Practice.FormBody : null;
        internal override bool OccupiesControls => Practice && Practice.OccupiesControls;
        internal override bool Rooted => bowReticle;   // 长按 J: the arrows move the landing mark, not her

        // 侧身挑弓's guard: she turns side-on behind the level bow (frames 0-1) and holds frame 2
        internal override (LayeredClip clip, int frame)? CatchPose(float held)
        {
            var guard = P.assets.Clip("giraffe-bow-leaf-side-guard");
            return guard ? (guard, Mathf.Min(guard.FrameAt(held), guard.FrameCount - 1)) : null;
        }

        public YamiKit(PlayerController p) : base(p)
        {
            skills = new List<Skill>
            {
                new Skill { id = "yami-style", name = "召唤物切换", desc = "轮换随从流派：3 只小猫头鹰 → 1 只大猫头鹰 → 2 只带孢子光环的", cooldown = 1.5f, castAnim = false,
                            run = NextStyle },
                new Skill { id = "yami-rain", name = "天降箭矢", desc = "前方一片区域降下 14 支箭", cooldown = 9f, castTime = 0.6f,
                            run = () => ArrowRain.Spawn(P, P.X + P.Facing * 3.5f, P.Depth) },
                new Skill { id = "yami-bless", name = "祝福法阵", desc = "脚下展开 8 秒法阵：站在里面伤害 +25%、攻速 +20%，并缓慢回血", cooldown = 14f, castTime = 0.7f,
                            run = () => BlessingCircle.Spawn(P, P.X, P.Depth) },
            };
            skillsWithCharge = new List<Skill>(skills) { ChargeSkill };
        }
        public IReadOnlyList<Summon> Summons => slots;
        public int AliveCount { get { int n = 0; foreach (var s in slots) if (s && s.Alive) n++; return n; } }

        public override void Enter()
        {
            active = true;
            // Rejoining from the practice reserves enters this kit before the new leader receives control.
            bool practiceCamp = !LanSession.Active && LanMenu.CampPractice != null;
            if (practiceCamp || P.AllGuideSkills || GuideSkills != null) BindCombat();
            if (!practiceCamp && !P.AllGuideSkills && !P.UsesRunSkills &&
                !(LanSession.InGame && !LanWorld.DeveloperStudyRoom)) SpawnAll();
        }

        /// Automated tests: any of Yami's route skills, learned or not.
        internal Skill TestSkill(string id) { BindCombat(); return Practice.Resolve(id); }

        internal override Skill PracticeSkill(string id)
        {
            if (P.RunSkillLevel(id) <= 0) return null;
            if (id == ChargeId) return LearnedCharge ? ChargeSkill : null;
            if (!KnowsGuide(id) && !(GuideChoice < 0 && !LanSession.Active && P.Level &&
                P.Level.Player == P && P.Level.SoloCampaignCamp && LanProgress.HasUnlockedSkill(id))) return null;
            BindCombat();
            return Practice.Resolve(id);
        }

        void BindCombat()
        {
            if (Practice) return;
            Practice = P.GetComponent<YamiPracticeCombat>() ?? P.gameObject.AddComponent<YamiPracticeCombat>();
            Practice.Bind(P);
        }

        internal void SetLanPresence(bool online)
        {
            if (!online) absentSince = Time.time;
            for (int i = 0; i < slots.Count; i++)
            {
                if (online && respawnAt[i] >= 0f) respawnAt[i] += Time.time - absentSince;
                var owl = slots[i];
                if (owl) owl.SetLanPresence(online);
            }
        }

        public override void Exit()
        {
            active = false;
            ClearBowAim();
            if (Practice) Practice.Unbind();
            Practice = null;
            DespawnAll();
        }

        void SpawnAll()
        {
            DespawnAll();
            for (int i = 0; i < Style.count; i++) { slots.Add(Summon.Spawn(P, Style, i)); respawnAt.Add(-1f); }
        }

        void DespawnAll()
        {
            foreach (var s in slots) if (s) s.Despawn();
            slots.Clear();
            respawnAt.Clear();
        }

        void NextStyle()
        {
            Index = (Index + 1) % Styles.Length;
            SpawnAll();
            FxClip.Play("buff-burst", P.Center, P.Body.SortingOrder + 9, width: 2.2f, tint: Style.tint, seconds: .45f, fade: .1f, share: true);
        }

        public override void Tick(float dt)
        {
            if (!active) return;
            if (Practice)
            {
                Practice.Tick(dt);
                if (LanMenu.CampPractice != null) return;
            }
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                if (s && s.Alive) continue;
                if (respawnAt[i] < 0) respawnAt[i] = Time.time + RespawnSeconds;   // fallen: start the cool-down
                else if (Time.time >= respawnAt[i] && P.IsAlive) { slots[i] = Summon.Spawn(P, Style, i); respawnAt[i] = -1f; }
            }
            if (Style.aura != null && (spreadClock -= dt) <= 0)
            {   // spores jump to enemies touching an infected one
                spreadClock = 0.5f;
                var all = Enemy.All.ToArray();
                foreach (var a in all)
                {
                    if (!a.Alive || !a.Status.Has(Style.aura)) continue;
                    foreach (var b in all)
                        if (b != a && b.Alive && !b.Status.Has(Style.aura) && Mathf.Abs(a.X - b.X) < 1.0f && Mathf.Abs(a.Depth - b.Depth) < 0.4f)
                            b.Status.Apply(Style.aura, 1, P);
                }
            }
        }

        /// Test / dev helper: next respawn timer of a fallen slot (seconds), or -1.
        public float RespawnLeft(int i) => i < respawnAt.Count && respawnAt[i] >= 0 ? Mathf.Max(0, respawnAt[i] - Time.time) : -1f;

        public override string Title
        {
            get
            {
                if (Practice) return Practice.Readout;
                float next = -1f;
                for (int i = 0; i < respawnAt.Count; i++) if (respawnAt[i] >= 0) next = next < 0 ? RespawnLeft(i) : Mathf.Min(next, RespawnLeft(i));
                string revive = next >= 0 ? $"  复活 {next:0.0}" : "";
                return $"{Style.name}（{Style.hint}）{AliveCount}/{Style.count}{revive}";
            }
        }

        public override float GaugeFraction => Practice ? Practice.Progress : Style.count > 0 ? AliveCount / (float)Style.count : -1f;
        public override Color GaugeColor => new Color32(150, 215, 120, 255);
    }
}
