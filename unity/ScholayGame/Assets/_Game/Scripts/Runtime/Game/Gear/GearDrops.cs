using System;
using System.Collections.Generic;
using System.Linq;

namespace ScholayGame
{
    /// mulberry32 with its state in the open, so a run can save where its drop dice stand (the same numbers as rooms.ts
    /// seeded() / gear-sim.ts rng() and MazeRng).
    [Serializable]
    public sealed class GearRng
    {
        public uint a;
        public GearRng(uint seed) { a = seed; }

        public double Next()
        {
            unchecked
            {
                a += 0x6D2B79F5u;
                uint t = a;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }

        public bool Chance(double p) => Next() < p;
    }

    /// One learnable move in the desk's model of a sensible learner (gear-sim.ts Skill).
    public sealed class GearSkill
    {
        public string id, label;
        public GearAttrs take;
        public string needAttr;   // null: no threshold
        public double needN;
        public string[] needs = Array.Empty<string>();
        public string[] anyOf;
        public bool level;
    }

    /// The desk's learner (gear-sim.ts plan / relearn / gap / lossAt, economy.json learn): which moves a hero learns as
    /// the gear's attributes allow, and what the next one still lacks. The drops are weighted by that lack (智能掉落).
    /// Phase 3 keeps it as the model the drops read; phase 4 (学招改占用) replaces it with the moves the player learns.
    public sealed class GearLearner
    {
        public static readonly string[] Attrs = GearAttrs.Ids;
        public static string Next(string a) => a == "int" ? "tech" : a == "tech" ? "phys" : "int";
        /// each hero's open main route's discipline and which of its two routes is the main one (gear-sim.ts MAJOR, MAIN_ROUTE)
        public static string Major(string hero) => hero switch { "rhino" => "phys", "gorilla" => "phys", "giraffe" => "tech", "zebra" => "int", _ => "tech" };
        public static int MainRoute(string hero) => hero switch { "rhino" => 2, "gorilla" => 1, "giraffe" => 1, "zebra" => 2, _ => 1 };

        struct Cost { public double take, need; }
        readonly Cost general, middle, ultimate, lv23, lv45;
        public readonly string major, mainR;
        readonly int mainN;
        readonly bool wide;
        public string minor;     // null until chosen
        public readonly List<GearSkill> learned = new List<GearSkill>();
        List<GearSkill> skills;
        public int lostN, lostLv;

        public GearLearner(string hero, string majorOverride = null, bool wide = false)
        {
            var e = DesignData.Current.economy;
            Cost Get(string id, double take, double need) { var r = Array.Find(e.learn, x => x.id == id); return new Cost { take = r?.take ?? take, need = r?.need ?? need }; }
            general = Get("learn.general", 1, 0); middle = Get("learn.middle", 6, 8); ultimate = Get("learn.ultimate", 12, 18);
            lv23 = Get("learn.lv2to3", 4, 0); lv45 = Get("learn.lv4to5", 6, 25);
            major = string.IsNullOrEmpty(majorOverride) ? Major(hero) : majorOverride;
            mainN = MainRoute(hero);
            mainR = major + "." + mainN;
            this.wide = wide;
            skills = Plan(Next(major)).Take(3).ToList();
        }

        static GearAttrs Own(string a, double n) { var x = new GearAttrs(); x[a] = n; return x; }
        static string Name(string r) => GearAttrs.Names[GearAttrs.Index(r.Split('.')[0])] + (r.EndsWith("1") ? " I" : " II");

        GearSkill Mid(string r, string a, int which)
        {
            string side = which == 1 ? Next(a) : Next(Next(a));
            double o = Math.Floor(middle.take * 2 / 3 + 0.5);   // JS Math.round
            var take = Own(a, o);
            take[side] = middle.take - o;
            return new GearSkill { id = $"{r}.M{which}", label = $"{Name(r)} · 中级 {which}", take = take, needAttr = a, needN = middle.need, needs = new[] { r + ".G" } };
        }

        GearSkill Ult(string r, string a)
        {
            double each = ultimate.take / 3;
            return new GearSkill { id = r + ".F", label = $"{Name(r)} · 终极", take = new GearAttrs { i = each, t = each, p = each }, needAttr = a, needN = ultimate.need, anyOf = new[] { r + ".M1", r + ".M2" } };
        }

        GearSkill Lv(string r, string a, string s, int n)
        {
            var c = n >= 4 ? lv45 : lv23;
            var needs = new List<string> { mainR + ".F", $"{r}.{s}" };
            if (n > 2) needs.Add($"{r}.{s}.L{n - 1}");
            return new GearSkill { id = $"{r}.{s}.L{n}", label = $"{Name(r)} Lv{n}", take = Own(a, c.take), needAttr = c.need != 0 ? a : null, needN = c.need, needs = needs.ToArray(), level = true };
        }

        /// gear-sim.ts plan(): the main route's two middles and ultimate first; the other Generals and the minor route's
        /// middles whenever they fit; levels once the main route is complete; then the minor ultimate and Lv4–5.
        List<GearSkill> Plan(string minorAttr)
        {
            string main = mainR, minorR = minorAttr + ".1";
            var out_ = new List<GearSkill> { Mid(main, major, 1), Mid(main, major, 2), Ult(main, major) };
            var routes = new List<string>();
            foreach (var a in Attrs) for (int n = 1; n <= 2; n++) routes.Add($"{a}.{n}");
            var generals = routes.Where(r => r != main)
                .OrderBy(r => r.StartsWith(major) ? 0 : 1).ThenBy(r => r == minorR ? 0 : 1).ToList();   // stable, as JS sort
            foreach (var r in generals) out_.Add(new GearSkill { id = r + ".G", label = $"{Name(r)} · 通用", take = Own(r.Split('.')[0], general.take) });
            out_.Add(Mid(minorR, minorAttr, 1)); out_.Add(Mid(minorR, minorAttr, 2));
            var others = routes.Where(r => r != main && r != minorR).ToList();
            if (wide)
            {
                foreach (var r in others) { var a = r.Split('.')[0]; out_.Add(Mid(r, a, 1)); out_.Add(Mid(r, a, 2)); }
                out_.Add(Ult(minorR, minorAttr));
                foreach (var r in others) out_.Add(Ult(r, r.Split('.')[0]));
            }
            foreach (int n in new[] { 2, 3 }) foreach (var s in new[] { "G", "M1", "M2", "F" }) out_.Add(Lv(main, major, s, n));
            if (!wide) out_.Add(Ult(minorR, minorAttr));
            foreach (int n in new[] { 4, 5 }) foreach (var s in new[] { "G", "F" }) out_.Add(Lv(main, major, s, n));
            return out_;
        }

        public HashSet<string> Known()
        {
            var k = new HashSet<string> { mainR + ".G" };
            foreach (var s in learned) k.Add(s.id);
            return k;
        }

        static GearAttrs UsedOf(IEnumerable<GearSkill> list) { var u = new GearAttrs(); foreach (var s in list) for (int x = 0; x < 3; x++) u[x] += s.take[x]; return u; }
        static bool Fits(GearSkill s, GearAttrs a, GearAttrs used)
        {
            if (s.needAttr != null && a[s.needAttr] < s.needN) return false;
            for (int x = 0; x < 3; x++) if (used[x] + s.take[x] > a[x]) return false;
            return true;
        }
        static bool Ready(GearSkill s, HashSet<string> k) => !k.Contains(s.id) && s.needs.All(k.Contains) && (s.anyOf == null || s.anyOf.Any(k.Contains));

        static bool Bad(List<GearSkill> list, GearAttrs a)
        {
            var u = UsedOf(list);
            for (int x = 0; x < 3; x++) if (u[x] > a[x]) return true;
            foreach (var s in list) if (s.needAttr != null && a[s.needAttr] < s.needN) return true;
            return false;
        }

        /// How many learned moves a set of attributes would cost: drop the last learned until everything fits.
        public int LossAt(GearAttrs a)
        {
            var list = new List<GearSkill>(learned);
            int n = 0;
            while (list.Count > 0 && Bad(list, a)) { list.RemoveAt(list.Count - 1); n++; }
            return n;
        }

        /// After the gear changed: lose the last learned moves that no longer fit, choose the minor route once, learn
        /// what fits now. Returns the labels learned and lost.
        public (List<string> got, List<string> lost) Relearn(GearAttrs a, double learnWide = 0)
        {
            var lost = new List<string>();
            while (learned.Count > 0 && Bad(learned, a))
            {
                var s = learned[learned.Count - 1];
                learned.RemoveAt(learned.Count - 1);
                lost.Add(s.label);
                if (s.level) lostLv++; else lostN++;
            }
            if (minor == null)
            {
                if (learned.Any(s => s.id == mainR + ".M1") || a[Next(major)] + a[Next(Next(major))] >= 16)
                {
                    minor = a[Next(major)] >= a[Next(Next(major))] ? Next(major) : Next(Next(major));
                    skills = Plan(minor);
                }
                else skills = Plan(Next(major)).Take(3).ToList();
            }
            var got = new List<string>();
            for (bool again = true; again;)
            {
                again = false;
                var k = Known();
                var used = UsedOf(learned);
                foreach (var s in skills)
                    if (Ready(s, k) && Fits(s, a, used)) { learned.Add(s); got.Add(s.label); again = true; break; }
            }
            return (got, lost);
        }

        /// 缺口: what the next move (in learning order, prerequisites met, not learnable yet) still lacks of each attribute.
        public GearAttrs Gap(GearAttrs a)
        {
            var k = Known();
            var used = UsedOf(learned);
            var out_ = new GearAttrs();
            var s = skills.Find(x => Ready(x, k) && !Fits(x, a, used));
            if (s == null) return out_;
            for (int x = 0; x < 3; x++)
                out_[x] = Math.Max(0, Math.Max(used[x] + s.take[x] - a[x], s.needAttr == Attrs[x] ? s.needN - a[x] : 0));
            return out_;
        }

        public bool Formed(HashSet<string> k) => k.Contains(mainR + ".M1") && k.Contains(mainR + ".M2") && k.Contains(mainR + ".F");

        /// Saved form: the minor route and the learned ids in order.
        public List<string> LearnedIds() => learned.Select(s => s.id).ToList();

        public void Restore(string minorAttr, IEnumerable<string> ids)
        {
            minor = string.IsNullOrEmpty(minorAttr) ? null : minorAttr;
            var all = Plan(minor ?? Next(major));
            learned.Clear();
            foreach (var id in ids) { var s = all.Find(x => x.id == id); if (s != null) learned.Add(s); }
            skills = minor != null ? all : all.Take(3).ToList();
        }
    }

    /// The drop engine (gear-sim.ts draw / openBox / general), shared by the game's air-drop crates and the simulation
    /// that checks it against the desk. 智能掉落: smartShare (60%) of the draws weighted by the gap to the next move, up to
    /// ×smartMax (3); the rest plain random. 伪随机保底 (PRD): until one set
    /// is worn whole, each draw first rolls prdC × N (N draws since the last hit, at most prdMax) for a missing piece of the set
    /// the pity completes (PitySet).
    public sealed class GearDropper
    {
        public readonly GearDesign g;
        public readonly GearRng r;
        public readonly string hero;
        public readonly int cycle;
        public readonly GearLearner learner;
        /// What is worn now (the sim's loadout, or the player's bag).
        public Func<GearLoadout> Loadout;
        public int prdN;
        public double funds;
        /// boxes opened by room (battle, challenge, chest, boss) and colour
        public readonly Dictionary<string, int[]> boxes = new Dictionary<string, int[]>
        { { "battle", new int[4] }, { "challenge", new int[4] }, { "chest", new int[4] }, { "boss", new int[4] } };

        public GearDropper(GearDesign g, GearRng r, string hero, int cycle, GearLearner learner, Func<GearLoadout> loadout)
        {
            this.g = g; this.r = r; this.hero = hero; this.cycle = cycle; this.learner = learner; Loadout = loadout;
        }

        double Num(string k, double d) => g.Sim(k, d);

        /// The piece may drop for this hero in this playthrough.
        public bool Ok(GearItem it) => !it.Withheld && (string.IsNullOrEmpty(it.hero) || it.hero == hero) && (it.minCycle == 0 || it.minCycle <= cycle);

        public GearOwned Own(GearItem it, string from) => new GearOwned(it, from);

        public T Roll<T>(IList<T> xs, Func<T, double> w, out bool found)
        {
            double tot = 0;
            foreach (var x in xs) tot += w(x);
            found = false;
            if (tot <= 0) return default;
            found = true;
            double v = r.Next() * tot;
            foreach (var it in xs) { v -= w(it); if (v <= 0) return it; }
            return xs[xs.Count - 1];
        }

        HashSet<int> majorSets;
        /// 补偿 (gear-sim.ts pitySet, 主创 12-22 不绑章): the set the pity completes, until one is worn whole: a set of the
        /// hero's own discipline first (each has two), then the one with the most pieces on. 0: none.
        int PitySet(GearLoadout l)
        {
            majorSets ??= new HashSet<int>(g.items.Where(it => it.type == "set" && it.attr == learner.major).Select(it => it.chapter));
            var n = GearMath.SetCounts(l);
            int full = GearMath.Tiers(g)[2], best = 0, bestS = -1;
            foreach (var v in n.Values) if (v >= full) return 0;
            foreach (var rule in g.rules)
            {
                bool own = majorSets.Contains(rule.chapter);
                int have = n.TryGetValue(rule.chapter, out var h) ? h : 0;
                if (!own && have == 0) continue;
                int s = (own ? full : 0) + have;
                if (s > bestS) { bestS = s; best = rule.chapter; }
            }
            return best;
        }

        public GearOwned Draw(List<GearItem> pool, Func<GearItem, double> w, string smart, bool prd, string from)
        {
            var l = Loadout();
            var wornIds = new HashSet<string>(l.Worn().Select(o => o.item.id));
            int goal = prd ? PitySet(l) : 0;
            var want = goal != 0 ? pool.Where(it => it.type == "set" && it.chapter == goal && !wornIds.Contains(it.id) && w(it) > 0).ToList() : new List<GearItem>();
            if (want.Count > 0)
            {
                prdN++;
                if (r.Chance(Math.Min(Num("prdMax", 0.7), Num("prdC", 0.15) * prdN))) { prdN = 0; return Own(want[(int)Math.Floor(r.Next() * want.Count)], from); }
            }
            bool weigh = smart == "gap" || (smart == "mixed" && r.Chance(Num("smartShare", 0.6)));
            bool hasGap = weigh;
            var gp = weigh ? learner.Gap(GearMath.AttrsOf(g, l)) : default;
            double scale = Num("gapScale", 4), cap = Num("smartMax", 3);
            var it = Roll(pool, x => w(x) * (hasGap && !string.IsNullOrEmpty(x.attr) ? Math.Min(cap, 1 + gp[x.attr] / scale) : 1), out bool found);
            if (!found) return null;
            if (want.Contains(it)) prdN = 0;
            return Own(it, from);
        }

        /// The general pool: every set, and this chapter's other pieces (and earlier ones at a lower weight when wide).
        public List<GearItem> GeneralPool(int ch, bool wide) =>
            g.items.Where(it => Ok(it) && (it.general || it.type == "filler") && it.Pooled && (it.type == "set" || (wide ? it.chapter <= ch : it.chapter == ch))).ToList();

        public Func<GearItem, double> BaseW(int ch) => x => x.type == "set" ? Num("setWeight", 1) : (x.SetLike ? 1 : x.type == "filler" ? 2 : 0.3) * (x.chapter < ch ? Num("prevChapterWeight", 0.4) : 1);

        public GearOwned General(int ch, bool wide, string from, string smart = "mixed") => Draw(GeneralPool(ch, wide), BaseW(ch), smart, false, from);

        /// General's draw from only the pieces `only` keeps, or null when none of the pool is left.
        public GearOwned General(int ch, bool wide, string from, string smart, Func<GearItem, bool> only)
        {
            var pool = GeneralPool(ch, wide).Where(only).ToList();
            return pool.Count == 0 ? null : Draw(pool, BaseW(ch), smart, false, from);
        }

        static readonly Dictionary<string, int> Rank = new Dictionary<string, int> { { "common", 0 }, { "elite", 1 }, { "epic", 2 }, { "legend", 3 } };

        public int[] Row(string room) => g.Box(room) ?? GearMath.DefaultBox(room);

        /// The crate's colour for a room kind in a chapter: 0 白 1 绿 2 紫 3 橙.
        public int RollColour(int ch, string room)
        {
            var odds = GearMath.BoxOdds(Row(room), ch, Num("boxShift", 3));
            int q = Roll(new[] { 0, 1, 2, 3 }, i => odds[i], out bool found);
            q = found ? q : 0;
            boxes[room][q]++;
            return q;
        }

        public struct Box { public List<GearOwned> got; public int q, picks; public double funds; }

        /// 空投箱 (gear-sim.ts openBox): roll the colour for the room, then what is inside. 白 = 经费 and maybe a 散件;
        /// 绿/紫/橙 = one draw from the chapter's pool (纯属性件 up to the box's colour; fewer 散件 in better boxes); 橙 one
        /// more; a challenge room's box holds two to choose one from. `extra`: the room's own set pieces, weighted ×2.
        /// `down`: colours taken off the rolled one (挑战房 missed: 1; 「失败只让箱子降一档」); the colour roll is the same. `colour`: no roll, this colour (营地's start crate).
        public Box OpenBox(int ch, string room, string from, Func<GearItem, bool> extra = null, int down = 0, int colour = -1)
        {
            extra ??= _ => false;
            int q = colour >= 0 ? colour : Math.Max(0, RollColour(ch, room) - Math.Max(0, down));
            if (q == 0)
            {
                double f = Num("whiteFunds", 10);
                funds += f;
                GearOwned o = null;
                if (r.Chance(Num("whiteItem", 0.5)))
                {
                    var plain = g.items.Where(it => Ok(it) && it.type == "filler" && it.chapter == ch).ToList();
                    o = Draw(plain, _ => 1, "mixed", false, from);
                }
                return new Box { got = o != null ? new List<GearOwned> { o } : new List<GearOwned>(), q = 0, picks = 0, funds = f };
            }
            // 词条件 (type affix): any chapter, only in challenge rooms' and chests' crates
            bool affix = room == "challenge" || room == "chest";
            // set pieces: every set in every chapter (主创 12-22 方案五, 不绑章), at setWeight
            double setW = Num("setWeight", 1);
            bool Here(GearItem it) => it.type == "set" || it.chapter == ch;
            var pool = g.items.Where(it => Ok(it) && (it.type == "affix" ? affix : it.later ? affix && it.chapter <= ch && Rank[it.tier] <= q : Here(it) && it.Pooled && (it.general || it.type == "filler" || extra(it)) &&
                (it.type != "stat" || (Rank.TryGetValue(it.tier, out var rk) ? rk : 9) <= q))).ToList();
            double fw = new[] { 2, 2, 0.6, 0.2 }[q], sw = new[] { 0.3, 0.3, 0.6, 1 }[q];
            double W(GearItem x) => x.type == "affix" || x.later ? Num("affixWeight", 0.5)
                : x.type == "set" ? setW
                : x.SetLike ? (extra(x) ? 2 : 1) : x.type == "filler" ? fw : sw;
            int n = room == "challenge" ? 2 : 1;
            var got = new List<GearOwned>();
            for (int k = 0; k < n + (q == 3 ? 1 : 0); k++) { var o = Draw(pool, W, "mixed", true, from); if (o != null) got.Add(o); }
            return new Box { got = got, q = q, picks = room == "challenge" ? 1 + (q == 3 ? 1 : 0) : got.Count };
        }
    }
}
