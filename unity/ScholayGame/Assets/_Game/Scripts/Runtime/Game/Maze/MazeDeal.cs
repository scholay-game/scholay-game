using System;
using System.Collections.Generic;

namespace ScholayGame
{
    /// mulberry32, the design desk's seeded generator (tools/design-desk/src/lib/rooms.ts seeded()): the same seed gives
    /// the same numbers here and in the desk, so the game deals the same maze the desk shows for that seed.
    public sealed class MazeRng
    {
        uint a;
        public MazeRng(uint seed) { a = seed; }

        public double Next()
        {
            a += 0x6D2B79F5u;
            uint t = a;
            t = (t ^ (t >> 15)) * (t | 1u);
            t ^= t + (t ^ (t >> 7)) * (t | 61u);
            return (t ^ (t >> 14)) / 4294967296.0;
        }

        /// rooms.ts chapterSeed: a run's seed → one chapter's seed.
        public static uint ChapterSeed(uint run, int chapter) => unchecked(run + (uint)chapter * 0x9E3779B9u);

        /// Bot statistics (-campaign-seed): every run is dealt from this one, so two versions meet the same rooms and drops. 0: at random.
        internal static uint FixedSeed;

        public static uint RandomSeed() => FixedSeed != 0 ? FixedSeed : unchecked((uint)UnityEngine.Random.Range(int.MinValue, int.MaxValue) ^ (uint)Environment.TickCount);
    }

    /// One chapter's rooms dealt from its shuffled bag. Cells are "row,col" keys, as in maze.json.
    /// Type codes are the desk's: 入 entry, 固 fixed, 王 boss, 挑 challenge, 趣 fun, 商 shop, 宝 chest, 剧 story, 补 supply,
    /// 战 battle.
    public sealed class MazeDealt
    {
        public readonly Dictionary<string, string> types = new();
        public string boss = "";
        public readonly List<string> dropped = new();
        /// A challenge room that found no reachable dead end and went to the farthest reachable cell (the desk's notes).
        public readonly List<string> notes = new();
    }

    /// A line-by-line port of dealRooms in tools/design-desk/src/lib/rooms.ts. Every list keeps the desk's order and every
    /// random draw happens at the same point, so one seed deals the same rooms in both. Change both together; the
    /// maze-deal check (tools/unity check mazedeal) compares them on 100 seeds a chapter.
    public static class MazeDeal
    {
        const string Rooms = ".|+bB";
        static readonly string[] BagKeys = { "challenge", "fun", "shop", "chest", "story", "supply" };
        static readonly Dictionary<string, string> BagCode = new() { ["challenge"] = "挑", ["fun"] = "趣", ["shop"] = "商", ["chest"] = "宝", ["story"] = "剧", ["supply"] = "补" };
        static readonly Dictionary<string, string> BagLabel = new() { ["challenge"] = "挑战", ["fun"] = "趣味", ["shop"] = "商人", ["chest"] = "宝箱", ["story"] = "剧情", ["supply"] = "补给" };

        public static string Key(int r, int c) => r + "," + c;
        public static (int r, int c) Parse(string k) { int i = k.IndexOf(','); return (int.Parse(k.Substring(0, i)), int.Parse(k.Substring(i + 1))); }

        public static List<string> Cells(string[] grid, string chars)
        {
            var out_ = new List<string>();
            for (int r = 0; r < grid.Length; r++)
                for (int c = 0; c < grid[r].Length; c++)
                    if (chars.IndexOf(grid[r][c]) >= 0) out_.Add(Key(r, c));
            return out_;
        }

        public static Dictionary<string, List<string>> Adjacency(MazeEdge[] edges)
        {
            var adj = new Dictionary<string, List<string>>();
            foreach (var e in edges)
            {
                string a = Key(e.a.r, e.a.c), b = Key(e.b.r, e.b.c);
                if (!adj.TryGetValue(a, out var la)) adj[a] = la = new List<string>();
                la.Add(b);
                if (!adj.TryGetValue(b, out var lb)) adj[b] = lb = new List<string>();
                lb.Add(a);
            }
            return adj;
        }

        public static Dictionary<string, int> Distances(Dictionary<string, List<string>> adj, string from)
        {
            var d = new Dictionary<string, int> { [from] = 0 };
            var q = new Queue<string>(); q.Enqueue(from);
            while (q.Count > 0)
            {
                var x = q.Dequeue();
                if (!adj.TryGetValue(x, out var ys)) continue;
                foreach (var y in ys) if (!d.ContainsKey(y)) { d[y] = d[x] + 1; q.Enqueue(y); }
            }
            return d;
        }

        public static int BagCount(MazeChapter ch, string key)
        {
            foreach (var k in ch.bag) if (k.key == key) return k.count;
            return 0;
        }

        public static MazeDealt Deal(MazeChapter ch, uint seed) => Deal(ch, new MazeRng(seed).Next);

        public static MazeDealt Deal(MazeChapter ch, Func<double> rand)
        {
            // pick draws even from an empty list, as the desk's does (it reads xs[0] = undefined)
            string Pick(List<string> xs) { int i = (int)Math.Floor(rand() * xs.Count); return i < xs.Count ? xs[i] : null; }
            var dealt = new MazeDealt();
            var types = dealt.types;
            foreach (var x in Cells(ch.grid, "E")) types[x] = "入";
            foreach (var x in Cells(ch.grid, "F")) types[x] = "固";
            var boss = Pick(Cells(ch.grid, "bB")) ?? "";
            if (boss != "") types[boss] = "王";
            dealt.boss = boss;
            var entries = Cells(ch.grid, "E");
            var entry = entries.Count > 0 ? entries[0] : "";
            var adj = Adjacency(ch.edges);
            var d = Distances(adj, entry);
            int Far(string x) => d.TryGetValue(x, out var v) ? v : 99;
            int Deg(string x) => adj.TryGetValue(x, out var l) ? l.Count : 0;
            var free = Cells(ch.grid, Rooms).FindAll(x => x != boss);
            var left = new Dictionary<string, int>();
            foreach (var k in BagKeys) left[k] = BagCount(ch, k);
            void Put(string x, string t) { types[x] = BagCode[t]; free.Remove(x); left[t]--; }

            // 1. a reward room within two steps of the entry
            var near = free.FindAll(x => Far(x) <= 2);
            string first = null;
            foreach (var t in new[] { "chest", "shop", "challenge" }) if (left[t] > 0) { first = t; break; }
            if (first != null && near.Count > 0) Put(Pick(near), first);
            // 2. challenge rooms at the ends of side branches
            // only on cells the entry reaches over the base corridors: a cell with none (mostly a transform's zone, opened
            // in phase 7) gets other rooms; short of reachable dead ends, the farthest reachable cell, noted, never dropped
            while (left["challenge"] > 0 && free.Count > 0)
            {
                var reach = free.FindAll(x => d.ContainsKey(x));
                var ends = reach.FindAll(x => Deg(x) <= 1);
                if (ends.Count > 0)
                {
                    int topEnd = int.MinValue; foreach (var x in ends) topEnd = Math.Max(topEnd, Far(x));
                    Put(Pick(ends.FindAll(x => Far(x) >= topEnd - 1)), "challenge");
                    continue;
                }
                var from = reach.Count > 0 ? reach : free;
                int top = int.MinValue; foreach (var x in from) top = Math.Max(top, Far(x));
                var cell = Pick(from.FindAll(y => Far(y) == top));
                dealt.notes.Add(reach.Count > 0 ? $"挑战 {cell}：走得到的死胡同不够，放在最远的格子" : $"挑战 {cell}：没有走得到的格子");
                UnityEngine.Debug.Log("[MazeDeal] ch" + ch.chapter + " " + dealt.notes[dealt.notes.Count - 1]);
                Put(cell, "challenge");
            }
            // 3. the merchant halfway along
            if (left["shop"] > 0 && free.Count > 0)
            {
                var known = free.FindAll(x => d.ContainsKey(x));
                int maxD = int.MinValue; foreach (var v in d.Values) maxD = Math.Max(maxD, v);
                double mid = maxD / 2.0;
                var from = known.Count > 0 ? known : free;
                double best = double.PositiveInfinity; foreach (var x in from) best = Math.Min(best, Math.Abs(Far(x) - mid));
                Put(Pick(from.FindAll(x => Math.Abs(Far(x) - mid) <= best + 0.5)), "shop");
            }
            // 3b. the 补给房 in the half of the way away from the entry: at least halfway to the farthest reachable room;
            // short of one there, the farthest reachable free cell (no reachable cell at all: any free cell); no free cell
            // left: dropped
            while (left["supply"] > 0 && free.Count > 0)
            {
                var known = free.FindAll(x => d.ContainsKey(x));
                int maxD = int.MinValue; foreach (var v in d.Values) maxD = Math.Max(maxD, v);
                var from = known.Count > 0 ? known : free;
                var half = from.FindAll(x => Far(x) * 2 >= maxD);
                int top = int.MinValue; foreach (var x in from) top = Math.Max(top, Far(x));
                Put(Pick(half.Count > 0 ? half : from.FindAll(x => Far(x) == top)), "supply");
            }
            for (int i = 0; i < left["supply"]; i++) dealt.dropped.Add(BagLabel["supply"]);
            // 4. the rest of the bag, shuffled, anywhere
            var rest = new List<string>();
            foreach (var t in new[] { "fun", "chest", "story", "shop" }) for (int i = 0; i < Math.Max(0, left[t]); i++) rest.Add(t);
            for (int i = rest.Count - 1; i > 0; i--) { int j = (int)Math.Floor(rand() * (i + 1)); (rest[i], rest[j]) = (rest[j], rest[i]); }
            foreach (var t in rest)
            {
                if (free.Count == 0) { dealt.dropped.Add(BagLabel[t]); continue; }
                Put(Pick(free), t);
            }
            foreach (var x in free) types[x] = "战";
            // 5. 第 4 章 (图灵测试; 主创 12-22: 后五章只开不关): a fun room must stand on a cell the party can walk to
            // where a door could still open (a neighbouring room, no corridor between). None does: the first fun cell
            // by name swaps with the first such fight cell. No dice.
            if (ch.chapter == 4)
            {
                var rooms = new HashSet<string>(Cells(ch.grid, Rooms));
                bool Good(string x)
                {
                    if (!d.ContainsKey(x)) return false;
                    var (r, c) = Parse(x);
                    foreach (var (dr, dc) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                    {
                        string n = Key(r + dr, c + dc);
                        if (rooms.Contains(n) && !(adj.TryGetValue(x, out var l) && l.Contains(n))) return true;
                    }
                    return false;
                }
                var funs = new List<string>(); var fights = new List<string>();
                foreach (var (x, t) in types) { if (t == "趣") funs.Add(x); else if (t == "战" && Good(x)) fights.Add(x); }
                funs.Sort(string.CompareOrdinal); fights.Sort(string.CompareOrdinal);
                if (funs.Count > 0 && fights.Count > 0 && !funs.Exists(Good)) { types[funs[0]] = "战"; types[fights[0]] = "趣"; }
            }
            return dealt;
        }
    }
}
