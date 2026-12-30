using System;
using System.Collections.Generic;
using System.Linq;

namespace ScholayGame
{
    /// A line-by-line port of runOnce / batch in tools/design-desk/src/lib/gear-sim.ts: one run through six chapters with
    /// the rooms of each chapter's bag (maze.json), the air-drop crates, the shop, the slot machine, the fun rooms, the
    /// elites, the story rooms, the bosses and 食梦貘's gifts, and a greedy player who wears whatever raises the 当量. Every
    /// random draw happens at the same point as in the desk, so one seed gives the same run in both (GearSimCheck compares
    /// tools/design-desk/fixtures/gear-runs.json). The drops themselves are the game's (GearDropper): what the desk shows
    /// is what the crates do. Change both together.
    public sealed class GearSim
    {
        public sealed class Snapshot
        {
            public GearAttrs attrs;
            public double score;
            public List<int> rules, everRules;
            public List<string> worn;
            public bool formed;
            public int skills, levels, lost, lostLv, coins;
        }

        public sealed class Run
        {
            public List<Snapshot> chapters = new List<Snapshot>();
            public Dictionary<string, int[]> boxes;
            public int coins, firstKill;
            public double spent;
            public List<string> known;
        }

        readonly GearDesign g;
        readonly string hero;
        GearDropper d;
        GearRng r;
        GearLearner learner;
        GearLoadout l;
        int trinketCap;
        readonly List<GearOwned> pack = new List<GearOwned>();
        readonly HashSet<int> everRules = new HashSet<int>();
        bool holyUsed, holyOwed;
        int refusals;

        GearSim(GearDesign g, string hero) { this.g = g; this.hero = hero; }

        double Num(string k, double def) => g.Sim(k, def);

        public static Run RunOnce(GearDesign g, MazeDesign maze, uint seed, string hero = null, Dictionary<string, double> over = null, bool coop = false)
        {
            var asked = GearItem.CoopDrops;
            GearItem.CoopDrops = coop;
            try { return new GearSim(g, string.IsNullOrEmpty(hero) ? (string.IsNullOrEmpty(g.simHero) ? "giraffe" : g.simHero) : hero).Go(maze, seed); }
            finally { GearItem.CoopDrops = asked; }
        }

        List<T> Shuffle<T>(IList<T> xs)
        {
            var a = new List<T>(xs);
            for (int i = a.Count - 1; i > 0; i--) { int j = (int)Math.Floor(r.Next() * (i + 1)); (a[i], a[j]) = (a[j], a[i]); }
            return a;
        }

        double Penalty(GearLoadout t) => learner.learned.Count > 0 ? learner.LossAt(GearMath.AttrsOf(g, t)) * Num("keepSkill", 6) : 0;
        GearLoadout Equip(GearOwned o) => GearMath.TryEquip(g, l, o, hero, trinketCap, Penalty);

        void Take(List<GearOwned> got)
        {
            foreach (var o in got)
            {
                var before = l.Worn();
                var n = GearMath.TryPair(g, l, o, pack, hero, trinketCap, Penalty);
                if (n != null)
                {
                    l = n;
                    var now = l.Worn();
                    foreach (var x in now) { int i = pack.IndexOf(x); if (i >= 0) pack.RemoveAt(i); }
                    foreach (var x in before) if (!now.Contains(x)) pack.Add(x);
                }
                else if (!pack.Any(x => x.item.id == o.item.id)) pack.Add(o);
            }
            foreach (var c in GearMath.ActiveRules(l)) everRules.Add(c);
            learner.Relearn(GearMath.AttrsOf(g, l), Num("learnWide", 0));
        }

        /// raise the best 传奇 worn to 圣堂 or 堕落
        void Ascend(string to)
        {
            var cands = l.Worn().Where(o => o.q == "legend" && o.item.ascend != null && o.item.ascend.Contains(to)).ToList();
            if (cands.Count == 0) return;
            GearLoadout best = null; double bestS = double.NegativeInfinity;
            foreach (var o in cands)
            {
                var t = l.Clone();
                t.Replace(o, o.Raised(to));
                double sc = GearMath.ScoreOf(g, t, hero).total;
                if (sc > bestS) { bestS = sc; best = t; }
            }
            if (best != null && bestS > GearMath.ScoreOf(g, l, hero).total) { l = best; if (to == "holy") holyUsed = true; }
        }

        int SetCount(int ch) => l.Worn().Count(o => o.item.type == "set" && o.item.chapter == ch);

        List<GearOwned> Better(List<GearOwned> xs, int n) =>
            xs.OrderByDescending(x => { var e = Equip(x); return e != null ? GearMath.ScoreOf(g, e, hero).total : 0; }).Take(n).ToList();

        double Price(GearOwned o) => o.q == "legend" ? Num("priceLegend", 50) : Num(o.q == "epic" ? "priceEpic" : o.q == "elite" ? "priceElite" : "priceCommon", 20);

        static int SlotsOf(MazeChapter c)
        {
            int rooms = 0, boss = 0;
            foreach (var row in c.grid) foreach (var x in row) { if (".|+bB".IndexOf(x) >= 0) rooms++; if (x == 'b' || x == 'B') boss++; }
            return Math.Max(0, rooms - (boss > 0 ? 1 : 0));
        }

        static int Bag(MazeChapter c, int ch, string key)
        {
            if (c != null) foreach (var kv in c.bag) if (kv.key == key) return kv.count;
            bool six = ch >= 6;
            return key switch { "challenge" => six ? 3 : 2, "fun" => six ? 3 : 2, "shop" => 1, "chest" => 2, "story" => 1, "supply" => 1, _ => 0 };
        }

        Run Go(MazeDesign maze, uint seed)
        {
            r = new GearRng(seed);
            int cycle = (int)Num("cycle", 1);
            learner = new GearLearner(hero, null, Num("learnWide", 0) > 0);
            l = new GearLoadout();
            trinketCap = 2;
            d = new GearDropper(g, r, hero, cycle, learner, () => l);
            var run = new Run { boxes = d.boxes };
            double spent = 0;
            int bosses = 0;
            double coins = 0;
            GearOwned Own(GearItem it, string from) => new GearOwned(it, from);

            for (int ch = 1; ch <= 6; ch++)
            {
                coins += Num("coinPerChapter", 10) * ch;
                d.funds += Num("funds", 60);
                int chapter = ch;
                var mine = g.items.Where(it => it.chapter == chapter && d.Ok(it)).ToList();
                List<GearItem> Sig(string kind, string room = null) => mine.Where(it => it.source == kind && (room == null || it.room == room)).ToList();
                var mc = maze?.chapters.FirstOrDefault(c => c.chapter == chapter);
                int challenge = Bag(mc, ch, "challenge"), fun = Bag(mc, ch, "fun"), shop = Bag(mc, ch, "shop"), chest = Bag(mc, ch, "chest"), story = Bag(mc, ch, "story");
                int supply = Bag(mc, ch, "supply");   // a 补给房: a room of the bag too (no fight, no box)
                int slots = mc != null ? SlotsOf(mc) : (int)Num("battle", 6) + challenge + fun + shop + chest + story + supply;
                int battles = Math.Max(0, slots - (challenge + fun + shop + chest + story + supply));
                // 第 6 章的电车难题必出 (第一百三十五段): it goes first, the rest stay shuffled behind it (OrderBy is stable)
                var funs = Shuffle(g.funRooms.Where(x => x.chapter == chapter).ToList()).OrderBy(x => x.kind == "trolley" ? 0 : 1).ToList();
                var rooms = new List<(string kind, int i)>();
                for (int i = 0; i < battles; i++) rooms.Add(("battle", i));
                for (int i = 0; i < challenge; i++) rooms.Add(("challenge", i));
                for (int i = 0; i < fun; i++) rooms.Add(("fun", i));
                for (int i = 0; i < shop; i++) rooms.Add(("shop", i));
                for (int i = 0; i < chest; i++) rooms.Add(("chest", i));
                for (int i = 0; i < story; i++) rooms.Add(("story", i));
                rooms = Shuffle(rooms);
                var visit = new Dictionary<string, double>
                {
                    { "battle", Num("battleVisit", 0.7) }, { "challenge", Num("challengeVisit", 0.7) }, { "fun", Num("funVisit", 0.6) },
                    { "shop", Num("shopVisit", 0.8) }, { "chest", Num("chestVisit", 0.8) }, { "story", Num("storyVisit", 0.7) },
                };
                bool storySeen = false;
                foreach (var room in rooms)
                {
                    if (!r.Chance(visit[room.kind])) continue;
                    if (room.kind == "battle")
                    {
                        var b = d.OpenBox(ch, "battle", "战斗房", x => x.SetLike && x.source == "battle");
                        Take(b.got);
                    }
                    else if (room.kind == "chest") Take(d.OpenBox(ch, "chest", "宝箱房").got);
                    else if (room.kind == "challenge")
                    {
                        var b = d.OpenBox(ch, "challenge", "挑战房");
                        Take(Better(b.got, b.picks));
                    }
                    else if (room.kind == "story")
                    {
                        if (!storySeen) { storySeen = true; Take(Sig("story").Select(it => Own(it, "剧情房")).ToList()); }
                    }
                    else if (room.kind == "shop")
                    {
                        int refreshes = 0;
                        for (;;)
                        {
                            int n = (int)Num("shelf", 5);
                            var shelf = new List<GearOwned>();
                            for (int i = 0; i < n; i++) { var o = d.General(ch, true, "商店", i < n / 2.0 ? "gap" : "plain"); if (o != null) shelf.Add(o); }
                            var buy = shelf.Where(o => Price(o) <= d.funds && Equip(o) != null)
                                .OrderByDescending(o => GearMath.ScoreOf(g, Equip(o), hero).total).FirstOrDefault();
                            if (buy != null) { d.funds -= Price(buy); spent += Price(buy); Take(new List<GearOwned> { buy }); break; }
                            double cost = Num("refresh", 10) + refreshes * 5;
                            if (refreshes >= 2 || d.funds < cost + 20) break;
                            d.funds -= cost; spent += cost; refreshes++;
                        }
                        for (int i = 0; i < Num("slotPulls", 2); i++)
                        {
                            double cost = Num("slotCost", 10);
                            if (d.funds < cost) break;
                            d.funds -= cost; spent += cost;
                            if (r.Chance(Num("slotHit", 0.33))) { var o = d.General(ch, true, "老虎机", "plain"); if (o != null) Take(new List<GearOwned> { o }); }
                        }
                    }
                    else
                    {
                        var fr = room.i < funs.Count ? funs[room.i] : null;
                        var got = new List<GearOwned>();
                        if (fr == null)
                        {
                            if (r.Chance(0.5)) { var o = d.General(ch, true, "小游戏"); if (o != null) got.Add(o); }
                            Take(got);
                            continue;
                        }
                        if (fr.kind == "gamble" || fr.kind == "table" || fr.kind == "skinner")
                        {
                            // 三门牌桌 (the old gamble) wins half the time; 斯金纳箱 pays its jackpot or junk (junk is no gear)
                            if (r.Chance(0.5)) { got.AddRange(Sig("fun", fr.id).Select(it => Own(it, fr.name))); var o = d.General(ch, true, fr.name); if (o != null) got.Add(o); }
                        }
                        else if (fr.kind == "db" || fr.kind == "devil")
                        {
                            // D.B. 柜台: paying up to the 5th tier is the old devil deal; stopping earlier takes the tier's piece
                            // (第 5 章第 4 档的红头文件) or one of this chapter's. The price is max HP only: no trinket slot locks.
                            if (r.Chance(Num("devilAccept", 0.5)))
                            {
                                got.AddRange(mine.Where(it => it.devil && it.room == fr.id).Select(it => Own(it, fr.name)));
                                if (r.Chance(Num("fallenChance", 0.5))) { Take(got); Ascend("fallen"); continue; }
                            }
                            else
                            {
                                var early = Sig("fun", fr.id);
                                if (early.Count > 0) got.AddRange(early.Select(it => Own(it, fr.name)));
                                else { var o = d.General(ch, true, fr.name); if (o != null) got.Add(o); }
                                refusals++; if (refusals == Num("refuseHoly", 2) && !holyUsed) holyOwed = true;
                            }
                        }
                        else if (fr.kind == "trolley")
                        {
                            // 电车难题 (7f-b): straight, the 誓约戒指 is yours; pulled onto the branch, the piece is crushed and that
                            // blesses the best 传奇 worn (祝圣, once a run)
                            if (r.Chance(0.5)) got.AddRange(Sig("fun", fr.id).Select(it => Own(it, fr.name)));
                            else { Take(got); if (!holyUsed) Ascend("holy"); continue; }
                        }
                        else if (fr.kind == "mendel")
                        {
                            // 孟德尔锻台 crosses two pack pieces into one: no new piece comes in
                        }
                        else
                        {
                            got.AddRange(Sig("fun", fr.id).Select(it => Own(it, fr.name)));
                            if (fr.kind == "fish" && r.Chance(0.5)) { var o = d.General(ch, false, fr.name); if (o != null) got.Add(o); }
                        }
                        // the old 告解室 (gear files from before 第一百三十五段)
                        if (fr.id == "c6.confess" && !holyUsed && r.Chance(Num("holyChance", 0.5))) { Take(got); Ascend("holy"); continue; }
                        Take(got);
                        if (holyOwed && !holyUsed) { Ascend("holy"); if (holyUsed) holyOwed = false; }
                    }
                }
                if (r.Chance(Num("bossUnlocked", 1)))
                {
                    var bs = mine.Where(it => it.source == "boss").ToList();
                    int pick = (int)Math.Floor(r.Next() * bs.Count);
                    var b = pick < bs.Count ? bs[pick] : null;
                    bosses++;
                    coins += Num("coinBoss", 20);
                    var box = d.OpenBox(ch, "boss", "领主");
                    var got = new List<GearOwned>();
                    if (b != null) got.Add(Own(b, "领主"));
                    got.AddRange(box.got);
                    Take(got);
                }
                l.done = ch;
                if (g.modTypes.Any(t => t.open == chapter))
                {   // a mod slot opened: what waits in the backpack goes in
                    var waiting = pack.Where(o => o.item.slot == "mod").ToList();
                    pack.RemoveAll(o => o.item.slot == "mod");
                    Take(waiting);
                }
                if (ch < 6 && r.Chance(Num("giftAccept", 1))) Take(Sig("transition").Select(it => Own(it, "食梦貘")).ToList());
                var k = learner.Known();
                run.chapters.Add(new Snapshot
                {
                    attrs = GearMath.AttrsOf(g, l), score = GearMath.ScoreOf(g, l, hero).total, rules = GearMath.ActiveRules(l),
                    everRules = everRules.OrderBy(x => x).ToList(), worn = l.Worn().Select(o => o.item.id).ToList(), formed = learner.Formed(k),
                    skills = 1 + learner.learned.Count(s => !s.level), levels = learner.learned.Count(s => s.level),
                    lost = learner.lostN, lostLv = learner.lostLv, coins = (int)coins,
                });
            }
            var c6 = GearMath.CoinsOf(g, 6, bosses);
            run.coins = c6.coins; run.firstKill = c6.firstKill; run.spent = spent;
            run.known = learner.Known().ToList();
            return run;
        }

        /// gear-sim.ts batch(): n runs with seeds seed × 100003 + i; the shares the acceptance compares (§十 第 3 阶段).
        public sealed class Batch
        {
            public int n;
            public double formed;
            public double[] ruleOwn = new double[7], ruleEver = new double[7];
            public Dictionary<string, double[]> boxes = new Dictionary<string, double[]>();
            public double[] formedBy = new double[6];
        }

        public static Batch RunBatch(GearDesign g, MazeDesign maze, int n, uint seed = 1, string hero = null, bool coop = false)
        {
            var b = new Batch { n = n };
            foreach (var k in new[] { "battle", "challenge", "chest", "boss" }) b.boxes[k] = new double[4];
            for (int i = 0; i < n; i++)
            {
                var run = RunOnce(g, maze, unchecked(seed * 100003u + (uint)i), hero, coop: coop);
                for (int c = 0; c < run.chapters.Count; c++)
                {
                    if (run.chapters[c].rules.Contains(c + 1)) b.ruleOwn[c + 1]++;
                    if (run.chapters[c].formed) b.formedBy[c]++;
                }
                var last = run.chapters[5];
                foreach (var c in last.everRules) b.ruleEver[c]++;
                if (last.formed) b.formed++;
                foreach (var kv in run.boxes) for (int q = 0; q < 4; q++) b.boxes[kv.Key][q] += kv.Value[q];
            }
            b.formed /= n;
            for (int c = 0; c < 7; c++) { b.ruleOwn[c] /= n; b.ruleEver[c] /= n; }
            for (int c = 0; c < 6; c++) b.formedBy[c] /= n;
            foreach (var kv in b.boxes) for (int q = 0; q < 4; q++) kv.Value[q] /= n;
            return b;
        }
    }
}
