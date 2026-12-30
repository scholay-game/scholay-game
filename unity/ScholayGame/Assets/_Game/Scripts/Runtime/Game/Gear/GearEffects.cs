using System;
using System.Collections.Generic;

namespace ScholayGame
{
    /// Which pieces' 词条 already work in the game. Every piece gives its attribute points; the 词条 (gear.json use) of a
    /// piece listed here also acts (GearFx.cs, GearFx.Ammo.cs, GearMaze.cs, PlayerController.GearFx.cs,
    /// Enemy.Gear.cs); most pieces only give their points and 挂钩 (主创 12-22: 先做数值和挂钩). The five sets' rules are in
    /// GearSets.cs. Held back from every drop and shelf by gear.json `hold` (take it off and export to let a piece go).
    public static class GearEffects
    {
        static readonly HashSet<string> live = new HashSet<string> { GearMaze.Cheque };   // the scope (GearMaze.cs)

        static readonly Dictionary<string, Func<GearFx>> make = new Dictionary<string, Func<GearFx>>
        {
            ["devil.1"] = () => new EnergyDrinkFx(),
            ["devil.2"] = () => new GoldWatchFx(),
            ["devil.6"] = () => new IndulgenceFx(),
            ["boss.2.庄家马甲"] = () => new DealerVestFx(),
            ["boss.6.石像护腕"] = () => new StoneGuardFx(),
            ["gift.2"] = () => new LabCoatFx(),
            ["boss.1.咒茧斗篷"] = () => new CocoonFx(),
            ["boss.2.遮光墨镜"] = () => new ShadesFx(),
            ["gift.1"] = () => new StethoscopeFx(),
            ["gift.5"] = () => new TranquilizerFx(),
            ["boss.5.议长法袍"] = () => new SpeakerRobeFx(),
            ["boss.3.鳗皮电容"] = () => new EelScaleFx(),
            ["boss.1.复眼护目镜"] = () => new CompoundEyesFx(),
            ["boss.1.纸王冠"] = () => new PaperCrownFx(),
            ["c2.fuse"] = () => new FuseFx(),
            ["c4.ram"] = () => new RamFx(),
            ["boss.4.讲解员胸牌"] = () => new GuideFlagFx(),
            ["gift.6"] = () => new NumbersFx(),
            ["gift.7"] = () => new NumbersFx(),
            ["devil.3"] = () => new NumbersFx(),
            ["devil.4"] = () => new NumbersFx(),
            ["c5.catch"] = () => new NumbersFx(),
            ["c6.rapid"] = () => new NumbersFx(),
        };

        /// The sets' rules by the set's number (gear.json rules, GearSets.cs).
        static readonly Dictionary<int, Func<GearFx>> rules = new Dictionary<int, Func<GearFx>>
        {
            [1] = () => new FlywheelRuleFx(),
            [2] = () => new MixRuleFx(),
            [3] = () => new FollowerRuleFx(),
            [4] = () => new FrameRuleFx(),
            [5] = () => new BraceRuleFx(),
        };

        public static bool Live(string id) => live.Contains(id) || make.ContainsKey(id);
        public static bool RuleLive(int chapter) => rules.ContainsKey(chapter);

        /// A lit chapter rule at work on `hero` at `tier` (1, 2, 3: one, three, five pieces of the chapter's outfit; null:
        /// that rule does nothing yet). It reads its numbers through a stand-in item with the rule's id and that tier's fx:
        /// t1's at the first, the rule's at the second, the rule's with t5's laid over them at the third.
        internal static GearFx MakeRule(int chapter, PlayerController hero, int tier = 2)
        {
            if (!rules.TryGetValue(chapter, out var f)) return null;
            SetRule rule = null;
            foreach (var r in DesignData.Current.gear.rules) if (r.chapter == chapter) { rule = r; break; }
            var fx = f();
            fx.item = new GearItem { id = "rule." + chapter, name = rule?.name ?? "", fx = TierFx(rule, tier) };
            fx.tier = tier;
            fx.quality = "t" + tier;
            fx.hero = hero;
            return fx;
        }

        static KeyNum[] TierFx(SetRule rule, int tier)
        {
            if (rule == null) return Array.Empty<KeyNum>();
            if (tier <= 1) return rule.t1?.fx ?? Array.Empty<KeyNum>();
            var list = new List<KeyNum>(rule.fx ?? Array.Empty<KeyNum>());
            if (tier >= 3 && rule.t5?.fx != null)
                foreach (var k in rule.t5.fx) { list.RemoveAll(x => x.key == k.key); list.Add(k); }
            return list.ToArray();
        }
        /// 技艺 25's 「暴击时，下一次触发提前 1 枪」, kept with the worn pieces' effects.
        internal const string CritStep = "step.tech.25";
        internal static GearFx MakeCritStep(PlayerController hero) => new CritStepFx { item = new GearItem { id = CritStep }, hero = hero };
        internal static void MarkLive(string id) => live.Add(id);
        internal static IEnumerable<string> Working => make.Keys;

        /// The 词条 of a worn piece, at work on `hero` (null: it has none that acts yet).
        internal static GearFx Make(GearItem item, PlayerController hero, string quality = null)
        {
            if (item == null || !make.TryGetValue(item.id, out var f)) return null;
            var fx = f();
            fx.item = item;
            fx.quality = quality ?? item.tier;
            fx.hero = hero;
            return fx;
        }
    }
}
