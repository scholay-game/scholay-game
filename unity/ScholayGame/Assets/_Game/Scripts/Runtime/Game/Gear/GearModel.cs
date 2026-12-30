using System;
using System.Collections.Generic;

namespace ScholayGame
{
    /// The three main attributes (planning/地牢关卡与装备-2026-12-17.md 「属性模板」): 智力 int, 技艺 tech, 体能 phys.
    /// Only gear gives them; they are summed over what is worn.
    [Serializable]
    public struct GearAttrs
    {
        public static readonly string[] Ids = { "int", "tech", "phys" };
        public static readonly string[] Names = { "智力", "技艺", "体能" };
        public double i, t, p;

        public static int Index(string attr) => attr == "int" ? 0 : attr == "tech" ? 1 : attr == "phys" ? 2 : -1;

        public double this[int k]
        {
            get => k == 0 ? i : k == 1 ? t : p;
            set { if (k == 0) i = value; else if (k == 1) t = value; else p = value; }
        }

        public double this[string attr]
        {
            get { int k = Index(attr); return k < 0 ? 0 : this[k]; }
            set { int k = Index(attr); if (k >= 0) this[k] = value; }
        }

        public double Sum => i + t + p;
        public override string ToString() => $"智{i:0} 技{t:0} 体{p:0}";
    }

    /// One piece the player has: the design item, its quality now (a 传奇 can be raised to holy / fallen), the attribute it
    /// gives, and where it came from. A class on purpose: the backpack and the loadout tell pieces apart by reference, as
    /// gear-sim.ts does with its objects.
    public sealed class GearOwned
    {
        public GearItem item;
        public string q, attr, from;
        /// A 词条件's level: 1 when found, +1 for each copy found after it (GearBag.Add), up to the item's maxLv.
        public int lv = 1;

        public GearOwned(GearItem item, string from, string q = null)
        {
            this.item = item;
            this.q = q ?? item.tier;
            attr = string.IsNullOrEmpty(item.attr) ? "phys" : item.attr;
            this.from = from;
        }

        public GearOwned Raised(string quality) => new GearOwned(item, from, quality) { attr = attr, lv = lv };
    }

    /// What is worn: head, body, belt, legs, feet (帽衣带裤鞋, 主创 12-22: the active one of the two outfits), up to four
    /// trinkets and three to six mods, one or two of each mod type (gear-sim.ts Loadout).
    public sealed class GearLoadout
    {
        public static readonly string[] Wear = { "head", "body", "belt", "legs", "feet" };
        public GearOwned head, body, belt, legs, feet;
        public List<GearOwned> trinket = new List<GearOwned>(), mod = new List<GearOwned>();
        /// Chapters finished in this run: what opens the second slot of each mod type (GearMath.ModCap).
        public int done;

        public GearLoadout Clone() => new GearLoadout
        {
            done = done,
            head = head, body = body, belt = belt, legs = legs, feet = feet,
            trinket = new List<GearOwned>(trinket), mod = new List<GearOwned>(mod),
        };

        public GearOwned Get(string slot) => slot switch { "head" => head, "body" => body, "belt" => belt, "legs" => legs, "feet" => feet, _ => null };

        public void Set(string slot, GearOwned o)
        {
            switch (slot) { case "head": head = o; break; case "body": body = o; break; case "belt": belt = o; break; case "legs": legs = o; break; case "feet": feet = o; break; }
        }

        public List<GearOwned> List(string slot) => slot == "trinket" ? trinket : slot == "mod" ? mod : null;

        /// gear-sim.ts worn(): head, body, belt, legs, feet, trinkets, mods, empty ones left out.
        public List<GearOwned> Worn()
        {
            var out_ = new List<GearOwned>(10);
            if (head != null) out_.Add(head);
            if (body != null) out_.Add(body);
            if (belt != null) out_.Add(belt);
            if (legs != null) out_.Add(legs);
            if (feet != null) out_.Add(feet);
            out_.AddRange(trinket);
            out_.AddRange(mod);
            return out_;
        }

        public bool Wears(GearOwned o) { foreach (var x in Worn()) if (ReferenceEquals(x, o)) return true; return false; }

        /// Replace one worn piece by another, wherever it sits.
        public void Replace(GearOwned was, GearOwned now)
        {
            foreach (var s in Wear) if (ReferenceEquals(Get(s), was)) Set(s, now);
            for (int k = 0; k < trinket.Count; k++) if (ReferenceEquals(trinket[k], was)) trinket[k] = now;
            for (int k = 0; k < mod.Count; k++) if (ReferenceEquals(mod[k], was)) mod[k] = now;
        }
    }

    /// The pure part of the desk's gear engine (tools/design-desk/src/lib/gear-sim.ts), line by line: points, worth,
    /// attributes, mod slots, chapter rules, the loadout's 当量 and the greedy ways to put a piece on. The desk's numbers are
    /// the reference answer (§9.1): change both together. GearSimCheck compares them seed by seed.
    public static class GearMath
    {
        public static GearDesign Design => DesignData.Current.gear;

        public static double PointsOf(GearDesign g, GearOwned o) => o.item.points >= 0 ? o.item.points : g.Points(o.q);

        static double Ascend(GearDesign g, string q, double fallback)
        {
            foreach (var a in g.ascend) if (a.quality == q) return a.worth;
            return fallback;
        }

        /// What a piece's use is worth; 圣堂 raises it and drops the cost, 堕落 raises it more and doubles the cost.
        public static double WorthOf(GearDesign g, GearItem it, string hero, string q = null)
        {
            q ??= it.tier;
            if (it.worth >= 0) return it.worth;
            double cost = it.devil ? g.Sim("devilCost", 6) : 0;
            double b = 0;
            if (it.type == "set") b = g.Sim("setUse", 3);
            else if (it.type == "solo") b = g.Sim("soloWorth", 18);
            else if (it.type == "affix") b = g.Sim("affixWorth", 8);
            if (q == "holy") return b * Ascend(g, "holy", 1.5);
            if (q == "fallen") return b * Ascend(g, "fallen", 2) - 2 * Math.Max(cost, g.Sim("devilCost", 6));
            return b - cost;
        }

        public static GearAttrs AttrsOf(GearDesign g, GearLoadout l)
        {
            var a = new GearAttrs();
            foreach (var o in l.Worn()) if (!string.IsNullOrEmpty(o.attr)) a[o.attr] += PointsOf(g, o);
            return a;
        }

        /// 改装格分三类 (主创 12-23, outputs/2026-12-22-装备重做/方案.md 十二): 弹药, 弹头 and 机件 have one slot each, and a
        /// second once the chapter gear.json modTypes names is finished (弹头 3, 机件 4, 弹药 5). No attribute opens any.
        public static int ModCap(GearDesign g, string type, int done)
        {
            if (g?.modTypes != null) foreach (var t in g.modTypes) if (t.id == type) return done >= t.open ? 2 : 1;
            return 0;
        }

        static int ModCount(GearLoadout l, string type) { int n = 0; foreach (var o in l.mod) if (o.item.mod == type) n++; return n; }

        /// A chapter's set is one outfit of five (帽衣带裤鞋, 主创 12-22) with three tiers: 1, 3 and 5 pieces (gear.json setTiers).
        public static int[] Tiers(GearDesign g) => g?.setTiers != null && g.setTiers.Length == 3 ? g.setTiers : new[] { 1, 3, 5 };

        /// Set pieces worn, by chapter.
        public static SortedDictionary<int, int> SetCounts(GearLoadout l)
        {
            var n = new SortedDictionary<int, int>();
            foreach (var o in l.Worn()) if (o.item.type == "set") n[o.item.chapter] = (n.TryGetValue(o.item.chapter, out var v) ? v : 0) + 1;
            return n;
        }

        /// The tier `pieces` set pieces reach: 0 none, else 1, 2 or 3 (the first, second, third of setTiers).
        public static int TierOf(GearDesign g, int pieces)
        {
            var t = Tiers(g);
            return pieces >= t[2] ? 3 : pieces >= t[1] ? 2 : pieces >= t[0] ? 1 : 0;
        }

        /// Chapters whose rule is on: the second tier (3 pieces of that chapter's outfit; the rule as it was with 2 before 12-22).
        public static List<int> ActiveRules(GearLoadout l)
        {
            var out_ = new List<int>();
            foreach (var kv in SetCounts(l)) if (TierOf(Design, kv.Value) >= 2) out_.Add(kv.Key);
            return out_;
        }

        /// What a chapter's set is worth at a tier: t1's worth, the rule's, t5's (each the whole at that tier).
        public static double TierWorth(GearDesign g, int chapter, int tier)
        {
            if (tier <= 0) return 0;
            double rule = g.Sim("ruleWorth", 16);
            foreach (var r in g.rules)
                if (r.chapter == chapter)
                    return tier == 1 ? (r.t1 != null && r.t1.worth > 0 ? r.t1.worth : rule / 4)
                         : tier == 2 ? (r.worth > 0 ? r.worth : rule)
                         : (r.t5 != null && r.t5.worth > 0 ? r.t5.worth : rule * 2);
            return tier == 1 ? rule / 4 : tier == 2 ? rule : rule * 2;
        }

        public struct Score { public double total, attr, use, rule; }

        public static Score ScoreOf(GearDesign g, GearLoadout l, string hero)
        {
            var a = AttrsOf(g, l);
            double attr = a.i + a.t + a.p;
            double use = 0;
            foreach (var o in l.Worn()) use += WorthOf(g, o.item, hero, o.q);
            double rule = 0;
            foreach (var kv in SetCounts(l)) rule += TierWorth(g, kv.Key, TierOf(g, kv.Value));
            double[] th = { g.Sim("thresholdA", 10), g.Sim("thresholdB", 25), g.Sim("thresholdC", 40) };
            int crossed = 0;
            for (int k = 0; k < 3; k++) foreach (var t in th) if (a[k] >= t) crossed++;
            double bonus = crossed * g.Sim("thresholdBonus", 3);
            return new Score { total = attr + use + rule + bonus, attr = attr, use = use, rule = rule };
        }

        static void FitMods(GearDesign g, GearLoadout l, string hero)
        {
            for (;;)
            {
                // of a type over its slots, drop the mod whose removal hurts least
                int best = -1; double bestS = double.NegativeInfinity;
                for (int k = 0; k < l.mod.Count; k++)
                {
                    if (ModCount(l, l.mod[k].item.mod) <= ModCap(g, l.mod[k].item.mod, l.done)) continue;
                    var t = l.Clone();
                    t.mod.RemoveAt(k);
                    double s = ScoreOf(g, t, hero).total;
                    if (s > bestS) { bestS = s; best = k; }
                }
                if (best < 0) return;
                l.mod.RemoveAt(best);
            }
        }

        public static bool IsWear(string slot) => Array.IndexOf(GearLoadout.Wear, slot) >= 0;

        /// Every way to put o on (each slot it could take, each piece it could replace), mods trimmed to the slots left.
        public static List<GearLoadout> Placements(GearDesign g, GearLoadout l, GearOwned o, string hero, int trinketCap = 2)
        {
            var options = new List<GearLoadout>();
            string s = o.item.slot;
            foreach (var x in l.Worn()) if (x.item.id == o.item.id) return options;
            if (IsWear(s))
            {
                var t = l.Clone();
                t.Set(s, o);
                options.Add(t);
            }
            else if (s == "trinket" || s == "mod")
            {
                var list = l.List(s);
                bool mod = s == "mod";   // a mod goes only into its own type's slots
                if (mod ? ModCount(l, o.item.mod) < ModCap(g, o.item.mod, l.done) : list.Count < trinketCap) { var t = l.Clone(); t.List(s).Add(o); options.Add(t); }
                for (int k = 0; k < list.Count; k++) if (!mod || list[k].item.mod == o.item.mod) { var t = l.Clone(); t.List(s)[k] = o; options.Add(t); }
            }
            foreach (var t in options) FitMods(g, t, hero);
            return options;
        }

        /// Put o on where it raises the score most; null when it is not worth wearing.
        public static GearLoadout TryEquip(GearDesign g, GearLoadout l, GearOwned o, string hero, int trinketCap, Func<GearLoadout, double> penalty)
        {
            GearLoadout best = null;
            double bestS = ScoreOf(g, l, hero).total - penalty(l) + 0.01;
            foreach (var t in Placements(g, l, o, hero, trinketCap))
            {
                double sc = ScoreOf(g, t, hero).total - penalty(t);
                if (sc > bestS) { bestS = sc; best = t; }
            }
            return best;
        }

        /// Put on o together with one set piece of the same chapter from the backpack, when the pair beats o alone.
        public static GearLoadout TryPair(GearDesign g, GearLoadout l, GearOwned o, List<GearOwned> pack, string hero, int trinketCap, Func<GearLoadout, double> penalty)
        {
            var single = TryEquip(g, l, o, hero, trinketCap, penalty);
            var best = single;
            double bestS = (single != null ? ScoreOf(g, single, hero).total - penalty(single) : ScoreOf(g, l, hero).total - penalty(l)) + 0.01;
            if (o.item.type != "set") return best;
            foreach (var p in pack)
            {
                if (p.item.type != "set" || p.item.chapter != o.item.chapter || p.item.id == o.item.id) continue;
                foreach (var t1 in Placements(g, l, o, hero, trinketCap))
                    foreach (var t2 in Placements(g, t1, p, hero, trinketCap))
                    {
                        if (!t2.Wears(o)) continue;
                        double sc = ScoreOf(g, t2, hero).total - penalty(t2);
                        if (sc > bestS) { bestS = sc; best = t2; }
                    }
            }
            // 五件套 (主创 12-22): every piece of the chapter's outfit at hand put on at once, each in its own wear slot
            // (gear-sim.ts tryPair); two at a time never sees the third and fifth pieces' tiers
            var all = l.Clone();
            all.Set(o.item.slot, o);
            foreach (var p in pack)
                if (p.item.type == "set" && p.item.chapter == o.item.chapter && p.item.id != o.item.id && IsWear(p.item.slot)) all.Set(p.item.slot, p);
            FitMods(g, all, hero);
            if (all.Wears(o)) { double sc = ScoreOf(g, all, hero).total - penalty(all); if (sc > bestS) { bestS = sc; best = all; } }
            return best;
        }

        /// rooms.ts boxOdds: the row for a chapter; each chapter after the first moves `shift` points one step up,
        /// from the worst colour that still has some.
        public static double[] BoxOdds(int[] row, int ch, double shift = 3)
        {
            var out_ = new double[4];
            for (int k = 0; k < 4; k++) out_[k] = row != null && k < row.Length ? row[k] : 0;
            double s = shift * (ch - 1);
            for (int k = 0; k < 3 && s > 0; k++) { double m = Math.Min(s, out_[k]); out_[k] -= m; out_[k + 1] += m; s -= m; }
            return out_;
        }

        /// rooms.ts DEFAULT_BOXES, for a gear.json without a row.
        public static int[] DefaultBox(string room) => room switch
        {
            "battle" => new[] { 55, 35, 9, 1 },
            "challenge" => new[] { 10, 50, 32, 8 },
            "chest" => new[] { 0, 40, 45, 15 },
            _ => new[] { 0, 0, 60, 40 },
        };

        /// rooms.ts coinsOf: 肖莱币 for reaching `reached` chapters and beating `bosses` bosses; and what first kills add.
        public static (int coins, int firstKill) CoinsOf(GearDesign g, int reached, int bosses)
        {
            double per = g.Sim("coinPerChapter", 10), boss = g.Sim("coinBoss", 20), first = g.Sim("coinFirstKill", 50);
            double coins = 0;
            for (int c = 1; c <= reached; c++) coins += per * c;
            return ((int)(coins + boss * bosses), (int)(first * bosses));
        }

        // ------------------------------------------------------------ derived stats (gear.json derived, half, steps)

        /// A continuous derived stat: max × points ÷ (points + half), in the stat's unit (percent).
        public static double Derived(GearDesign g, string id, GearAttrs a)
        {
            foreach (var d in g.derived)
                if (d.id == id)
                {
                    double pts = a[d.attr];
                    double half = g.half > 0 ? g.half : 30;
                    return pts <= 0 ? 0 : d.max * pts / (pts + half);
                }
            return 0;
        }

        /// A step reached: the attribute's total is at least the threshold of the n-th step of that attribute in gear.json.
        public static bool Step(GearDesign g, string attr, int at, GearAttrs a)
        {
            foreach (var s in g.steps) if (s.attr == attr && s.at == at) return a[attr] >= at;
            return false;
        }
    }
}
