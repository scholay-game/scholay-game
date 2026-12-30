using UnityEngine;

namespace ScholayGame
{
    /// What the disciplines give, counted from resources spent (not held). The same for every hero.
    internal static class GrowthBonuses
    {
        internal static readonly float[] CooldownCut = { 0f, .08f, .15f };          // 符巫姆 · 文献
        internal static readonly float[] DamageUp = { 0f, .08f, .15f };             // 乌斯塔 · 数据
        internal static readonly float[] CritUp = { 0f, .04f, .08f };
        internal static readonly float[] HealthUp = { 0f, .10f, .20f };             // 塔吉巴 · 样本
        internal static readonly float[] RescueSpeed = { 1f, 1.25f, 1.5f };
        internal const float CrossingChance = .2f;

        internal static string Describe(int resource, int tier) => resource switch
        {
            StudyResource.Texts => $"技能冷却 −{CooldownCut[tier] * 100:0}%",
            StudyResource.Data => $"伤害 +{DamageUp[tier] * 100:0}% · 暴击 +{CritUp[tier] * 100:0}%",
            _ => $"生命上限 +{HealthUp[tier] * 100:0}% · 扶人快 {(RescueSpeed[tier] - 1) * 100:0}%",
        };

        internal static string CrossingEffect(StatusDef status) => $"命中 {CrossingChance * 100:0}% {status.name}";

        internal static float CooldownScale(RunSkillGrowth g) => g == null ? 1f : 1f - CooldownCut[g.Tier(StudyResource.Texts)];
        internal static float RescueScale(RunSkillGrowth g) => g == null ? 1f : RescueSpeed[g.Tier(StudyResource.Samples)];
    }

    public partial class PlayerController
    {
        const int BaseMaxHp = 100;
        readonly object growthToken = new object();
        TriggerSet growthTriggers;
        string growthApplied;

        internal float GrowthCooldownScale => GrowthBonuses.CooldownScale(RunGrowth) * GearCooldownScale;

        // Re-applied whenever the build changes. Crossed disciplines reuse the 器械 status triggers (灼烧 / 冰寒 / 感电).
        void ApplyGrowthBonuses()
        {
            var g = RunGrowth;
            ApplyGearStats();
            if (g != null) g.bag = LearnBag;
            TrimLearned(g);
            string key = (g == null ? "" : $"{g.Tier(0)}{g.Tier(1)}{g.Tier(2)}{g.Crossed(0, 1)}{g.Crossed(1, 2)}{g.Crossed(0, 2)}") + "|" + GearHealthScale;
            if (key == growthApplied) return;
            growthApplied = key;
            Stats.RemoveSource(growthToken);
            growthTriggers?.RemoveSource(growthToken);
            int health = Mathf.RoundToInt(BaseMaxHp * GearHealthScale);
            if (g != null)
            {
                int data = g.Tier(StudyResource.Data);
                if (data > 0)
                    Stats.Add(new[] { StatMod.Pct(Stat.Damage, GrowthBonuses.DamageUp[data]), StatMod.Flat(Stat.CritChance, GrowthBonuses.CritUp[data]) }, growthToken);
                health = Mathf.RoundToInt(BaseMaxHp * (1f + GrowthBonuses.HealthUp[g.Tier(StudyResource.Samples)]) * GearHealthScale);
                foreach (var c in StudyResource.Crossings)
                {
                    if (!g.Crossed(c.a, c.b)) continue;
                    growthTriggers ??= new TriggerSet(this);
                    growthTriggers.Add(new TriggerDef { on = TriggerOn.Hit, chance = GrowthBonuses.CrossingChance,
                        effects = new IEffect[] { new ApplyStatusEffect(c.status) } }, growthToken);
                }
            }
            if (health != maxHp)
            {
                bool full = Hp >= maxHp;
                maxHp = health;
                Hp = full ? maxHp : Mathf.Min(Hp, maxHp);
            }
        }

        /// The gear whose attributes this hero's learning takes: the solo run's (the leader's, which companions share);
        /// in co-op, on the host, its seat's (LanProgress.Occupies; guests learn through the host); null in the camp trial.
        internal GearBag LearnBag => LanSession.Active ? (LanProgress.Occupies ? Gear : null)
            : LanMenu.CampPractice != null || !Level || !Level.SoloCampaign || DeveloperSkillAccess.Enabled ? null : CampaignState.Current.RunGear;

        /// 学招改占用: the gear changed and took back attributes; the last learned levels come off until the rest fit.
        void TrimLearned(RunSkillGrowth g)
        {
            if (g == null || !g.Occupies || Def == null) return;
            var lost = g.Trim();
            if (lost.Count == 0) return;
            Kit?.RefreshRunSkills();
            var names = new System.Collections.Generic.List<string>();
            var said = new System.Collections.Generic.HashSet<(int, int)>();
            for (int i = lost.Count - 1; i >= 0; i--)
            {   // one line a move, at the level it ends on
                var (route, stage, level) = lost[i];
                if (!said.Add((route, stage))) continue;
                var slots = PracticeSkillBook.RouteEntry(Def.id, route)?.slotNames;
                string name = slots != null && stage < slots.Length && !string.IsNullOrEmpty(slots[stage]) ? slots[stage] :
                    PracticeSkillBook.Name(PracticeSkillBook.GuideId(Def.id, route, stage));
                names.Insert(0, level > 0 ? $"{name} Lv{level}" : name);
            }
            // kept, short (an attribute line, the lead 12-18): the row greys the slots that went
            if (Level && Level.Player == this || LanSession.Active) Say("属性不够：" + string.Join("、", names) + "收回");
            if (LanSession.Active) LanProgress.GrowthTrimmed();
            else CampaignState.Current?.Save();
        }

        /// A move whose effect is still on (an armour worn, a spirit, a summon out) cannot be forgotten under it.
        internal bool MoveStillOn(int route, int stage)
        {
            string id = PracticeSkillBook.GuideId(Def.id, route, stage);
            if (Skills != null) foreach (var s in Skills) if (s != null && s.WaitingForEnd && SkillCastTimings.GuideId(Def.id, s) == id) return true;
            return false;
        }

        void DisposeGrowthTriggers() { growthTriggers?.Dispose(); growthTriggers = null; }

        /// Dragging on the skill row: the moves on two number-key slots (7-9) trade places. Kept in the run's growth in
        /// play, per hero in the camp trial. The universal inputs never move.
        internal bool SwapNumberKeys(int slotA, int slotB)
        {
            int a = slotA - SkillLoadout.Cores, b = slotB - SkillLoadout.Cores;
            if (a == b || a < 0 || b < 0 || a >= NumberKeys || b >= NumberKeys || Def == null) return false;
            if (UsesRunSkills) return Level && Level.Player == this && Level.ArrangeSoloKeys(a, b);
            var bar = CampSkillBar;
            return bar != null && !bar.Limited && SkillLoadout.SwapPracticeKeys(Def.id, a, b);
        }
    }
}
