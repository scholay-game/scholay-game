#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// The short lines (GearLine) and what a plaque is told about a piece (GearCard).
    public sealed partial class GearFxCheck
    {
        static string Line(string id, string hero = "rhino", string quality = null, int lv = 1)
        {
            var it = DesignData.Current.Item(id);
            return GearLine.Of(it, quality ?? it.tier, lv, hero);
        }

        void Lines()
        {
            var g = DesignData.Current.gear;
            var drop = g.items.Where(i => !i.hold).ToList();
            // at every quality it can have, every level and hero: no unfilled number, one line
            var bad = new System.Collections.Generic.List<string>();
            foreach (var it in drop)
                foreach (var hero in new[] { "rhino", "gorilla", "giraffe", "zebra" })
                    foreach (var q in new[] { it.tier }.Concat(it.ascend))
                        for (int lv = 1; lv <= Mathf.Max(1, it.maxLv); lv++)
                        {
                            string s = GearLine.Of(it, q, lv, hero);
                            if (s.Contains("{") || GearLine.Width(s) > GearLine.MaxWidth + (q == it.tier ? 0f : 1f)) bad.Add($"{it.name} {q} {lv} {hero}「{s}」{GearLine.Width(s)}");
                        }
            Check(bad.Count == 0, $"短句：每件都填得上数、一行放得下（{(bad.Count == 0 ? drop.Count + " 件" : string.Join("；", bad.Take(6)))}）");
            var said = drop.Where(i => i.hooks != null && i.hooks.Length > 0).ToList();
            var odd = said.Where(i => { string b = GearLine.Bonus(i); return b == "" || b.Contains("{") || GearLine.Width(b) > GearLine.MaxWidth; }).Select(i => $"{i.name}「{GearLine.Bonus(i)}」").ToList();
            Check(said.Count > 20 && odd.Count == 0 && GearLine.Bonus(DesignData.Current.Item("c4.gpu")) == "乌斯塔招式伤害 +8%" && GearLine.Bonus(drop.First(i => i.hooks == null || i.hooks.Length == 0)) == "",
                $"小加成：{said.Count} 件各有一行、放得下（{(odd.Count == 0 ? "都行" : string.Join("；", odd))}）");
            bool Works(GearItem i) => i.type == "affix" || GearEffects.Live(i.id);
            var mute = drop.Where(i => Works(i) && Line(i.id) == "").Select(i => i.name).ToList();
            var boast = drop.Where(i => !Works(i) && i.use != "").Select(i => i.name).ToList();
            Check(mute.Count == 0 && boast.Count == 0, $"短句：有效果的都有，没效果的都空着（漏写 {string.Join("、", mute)}；多写 {string.Join("、", boast)}）");
            var vest = DesignData.Current.Item("boss.2.庄家马甲");
            Check(Line("boss.2.庄家马甲") == "每房开打掷骰，攻速 +20% 到 +40%" && vest.attr == "tech", $"庄家马甲：{Line("boss.2.庄家马甲")}，属性 {vest.attr}");
            string drink = Line("devil.1"), blessed = Line("devil.1", quality: "holy"), fallen = Line("devil.1", quality: "fallen");
            Check(drink.EndsWith("生命上限 −20%") && blessed == "攻速 +30%，移速 +30%" && fallen.EndsWith("生命上限 −40%"), $"能量饮料：{drink} / 圣堂 {blessed} / 堕落 {fallen}");
            Check(Line("mod.ember", "giraffe", lv: 2) == Line("mod.ember", "gorilla", lv: 2) && Line("mod.ember", "gorilla", lv: 2).Contains("2 层"), "火种 2 级：雅美和巴克一样叠 2 层");

            // the plaque
            var bag = new GearBag();
            GearOwned Own(string id) => new GearOwned(DesignData.Current.Item(id), "检查");
            GearCard Card(string id, string hero = "rhino") => GearCard.Of(Own(id), bag, hero);
            var c = Card("set.2.body");
            Check(c.slotName == "身" && c.attrName != "" && c.points > 0 && c.line == Line("set.2.body") && c.setName == "混调" && c.setWorn == 0 && c.setAfter == 1 && c.room && c.against == null &&
                  c.diff[c.attr] == c.points && c.diff.Sum == c.points, $"牌子：空部位，{c.slotName} {c.attrName} +{c.points:0}，{c.setName} {c.setWorn}→{c.setAfter}，差 {c.diff}");
            bag.Add(DesignData.Current.Item("set.2.body"), "rhino", "检查");
            bag.Add(DesignData.Current.Item("c2.dice"), "rhino", "检查");
            c = Card("set.3.body");
            double lost = GearMath.PointsOf(g, Own("set.2.body"));
            Check(!c.room && c.against?.item.id == "set.2.body" && System.Math.Abs(c.diff.Sum - (c.points - lost)) < .01 && c.setWorn == 0 && c.setAfter == 1, $"牌子：顶掉双罐背架，差 {c.diff}");
            c = Card("c2.electrolyte");
            Check(c.room && c.setName == "" && c.sameSlot.Count == 1, $"牌子：饰品还有一格，电解液罐是独件不算套装（{c.setName}）");
            bag.Add(DesignData.Current.Item("stat.单词卡"), "rhino", "检查");
            c = Card("boss.3.鳗皮电容");
            Check(!c.room && c.sameSlot.Count == 2 && c.against != null && GearMath.PointsOf(g, c.against) <= c.sameSlot.Min(w => GearMath.PointsOf(g, w)), $"牌子：饰品满了，和点数少的那件比（{c.against?.item.name}），差 {c.diff}");
            Check(Card("c2.dice") is { wornAlready: true, room: false, against: null } same && same.diff.Sum == 0 && same.setName == "", "牌子：身上已有的同一件，不算差");
            Check(Card("c3.band") is { fits: true, line: "" } band && band.setName == "", "牌子：编号手环谁都能戴、没有短句，是独件");
            bag.Add(DesignData.Current.Item("mod.drill"), "giraffe", "检查");
            c = Card("mod.drill", "giraffe");
            Check(c.raises && c.level == 2 && c.maxLevel == 3 && c.line.Contains("2 个") && c.diff.Sum == 0 && c.setName == "", $"牌子：第二个钻头弹尖升到 {c.level} 级：{c.line}");
            var shared = drop.Where(i => !string.IsNullOrEmpty(i.icon)).GroupBy(i => i.icon).Where(x => x.Count() > 1).Select(x => x.Key).ToList();
            Check(shared.Count == 0 && GearCard.OfIcon(DesignData.Current.Item("c2.dice").icon, null, "rhino")?.item.id == "c2.dice", $"牌子：客机按图认得出是哪一件（共用图标：{string.Join("、", shared)}）");
            Debug.Log("[GearFx] lines\n" + string.Join("\n", drop.Where(i => i.use != "").Select(i => $"{i.name}：{Line(i.id)}")));
        }
    }
}
#endif
