using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    /// Phase 1 acceptance for the maze deal (planning/地牢关卡与装备-2026-12-17.md §十):
    /// 1. the game's MazeDeal gives exactly the rooms the design desk's dealRooms gives for the same seed
    ///    (100 seeds a chapter, tools/design-desk/fixtures/maze-deals.json, made by export.js);
    /// 2. 1000 deals a chapter: a reward room within two steps of the entry, challenge rooms in dead ends,
    ///    every bag quota placed, the boss reachable from the entry; the first 500: every challenge room of the bag
    ///    reachable from the entry over the base corridors; every 补给房 of the bag reachable and at least halfway to
    ///    the farthest reachable room (第一百三十五段: 放在离入口远的那一半).
    /// Run: tools/unity exec ScholayGame.EditorTools.MazeDealCheck.Run   (prints STATUS OK / STATUS FAILED)
    public static class MazeDealCheck
    {
        [System.Serializable] sealed class Fixture { public FixtureChapter[] chapters; }
        [System.Serializable] sealed class FixtureChapter { public int chapter; public FixtureDeal[] deals; }
        [System.Serializable] sealed class FixtureDeal { public uint seed; public string boss; public string[] dropped, notes; public string[] cells; public string[] codes; }

        const string Reward = "挑宝商";

        public static string Report { get; private set; } = "";

        public static void Run()
        {
            var sb = new StringBuilder();
            int fails = 0;
            void Fail(string s) { fails++; sb.AppendLine("FAIL " + s); }
            var design = DesignData.Current;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../tools/design-desk/fixtures/maze-deals.json"));
            if (!File.Exists(path)) Fail("no fixture at " + path + " (node tools/design-desk/export.js)");
            else
            {
                var fx = JsonUtility.FromJson<Fixture>(File.ReadAllText(path));
                foreach (var fc in fx.chapters)
                {
                    var ch = design.Chapter(fc.chapter);
                    if (ch == null) { Fail($"chapter {fc.chapter} missing in design.json"); continue; }
                    int same = 0;
                    foreach (var want in fc.deals)
                    {
                        var got = MazeDeal.Deal(ch, want.seed);
                        string diff = Compare(got, want);
                        if (diff == null) same++;
                        else if (fails < 20) Fail($"ch{fc.chapter} seed {want.seed}: {diff}");
                        else fails++;
                    }
                    sb.AppendLine($"ch{fc.chapter} same as the desk: {same}/{fc.deals.Length}");
                }
            }

            sb.AppendLine("chapter  near-reward  challenge-in-dead-end  quotas-ok  boss-reachable  dropped   (1000 deals)");
            foreach (var ch in design.maze.chapters)
            {
                var adj = MazeDeal.Adjacency(ch.edges);
                var entry = MazeDeal.Cells(ch.grid, "E");
                var dist = MazeDeal.Distances(adj, entry.Count > 0 ? entry[0] : "");
                int near = 0, chal = 0, chalEnd = 0, quotas = 0, reach = 0, dropped = 0, chalShort = 0, sup = 0, supFar = 0;
                int maxD = 0; foreach (var v in dist.Values) maxD = Mathf.Max(maxD, v);
                const int N = 1000;
                for (int i = 0; i < N; i++)
                {
                    var d = MazeDeal.Deal(ch, MazeRng.ChapterSeed((uint)(i * 104729 + 17), ch.chapter));
                    bool hasNear = false;
                    var count = new Dictionary<string, int>();
                    foreach (var kv in d.types)
                    {
                        count[kv.Value] = (count.TryGetValue(kv.Value, out var n) ? n : 0) + 1;
                        if (Reward.Contains(kv.Value) && dist.TryGetValue(kv.Key, out var dd) && dd <= 2) hasNear = true;
                        if (kv.Value == "挑") { chal++; if (!adj.TryGetValue(kv.Key, out var l) || l.Count <= 1) chalEnd++; }
                        if (kv.Value == "补") { sup++; if (dist.TryGetValue(kv.Key, out var ds) && ds * 2 >= maxD) supFar++; }
                    }
                    if (hasNear) near++;
                    if (d.dropped.Count > 0) dropped++;
                    else
                    {
                        bool ok = true;
                        foreach (var (key, code) in new[] { ("challenge", "挑"), ("fun", "趣"), ("shop", "商"), ("chest", "宝"), ("story", "剧"), ("supply", "补") })
                            if ((count.TryGetValue(code, out var n) ? n : 0) != MazeDeal.BagCount(ch, key)) ok = false;
                        if (ok) quotas++;
                    }
                    if (d.boss != "" && dist.ContainsKey(d.boss)) reach++;
                    int reachable = 0;
                    foreach (var kv in d.types) if (kv.Value == "挑" && dist.ContainsKey(kv.Key)) reachable++;
                    if (i < 500 && reachable < MazeDeal.BagCount(ch, "challenge")) chalShort++;
                }
                if (chalShort > 0) Fail($"ch{ch.chapter}: in {chalShort} of 500 deals fewer than {MazeDeal.BagCount(ch, "challenge")} challenge rooms can be reached from the entry");
                sb.AppendLine($"ch{ch.chapter,-6}  {Pct(near, N),10}  {Pct(chalEnd, chal),20}  {Pct(quotas, N - dropped),9}  {Pct(reach, N),14}  {dropped,7}");
                if (quotas != N - dropped) Fail($"ch{ch.chapter}: a bag quota was not placed in {N - dropped - quotas} deals");
                if (reach != N) Fail($"ch{ch.chapter}: the boss cannot be reached from the entry in {N - reach} deals");
                sb.AppendLine($"  ch{ch.chapter} 补给房: {sup} in {N} deals (bag {MazeDeal.BagCount(ch, "supply")} a chapter), reachable and at least halfway out {Pct(supFar, sup)}");
                if (supFar != sup) Fail($"ch{ch.chapter}: {sup - supFar} of {sup} 补给房 not reachable or nearer than halfway to the farthest room");
                if (near != N) sb.AppendLine($"  note ch{ch.chapter}: no reward room within two steps in {N - near} deals");
                if (chalEnd != chal) sb.AppendLine($"  note ch{ch.chapter}: {chal - chalEnd} of {chal} challenge rooms are not in a dead end (too few dead ends)");
            }
            // a co-op guest hears the host's maze cells (LanWorld.ReceiveCells) before the host's campaign: its own is still
            // the fresh one, no chapter and no maze design. Reading the cell must not throw, and must not stick the
            // fallback, so the chapter's real entry shows once the campaign arrives.
            try
            {
                var fresh = new CampaignState();
                string early = fresh.MazeCell;
                fresh.chapter = 1;
                string entry = fresh.MazeEntry, later = fresh.MazeCell;
                if (later != entry) Fail($"a fresh campaign read its cell as 「{early}」 before chapter 1, and kept it: 「{later}」, the entry is 「{entry}」");
                else sb.AppendLine($"fresh campaign: cell 「{early}」 with no chapter, then chapter 1's entry 「{later}」");
            }
            catch (System.Exception e) { Fail("a fresh campaign with no chapter threw reading its maze cell: " + e.GetType().Name + " " + e.Message); }
            sb.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Report = sb.ToString();
            Debug.Log("[MazeDealCheck]\n" + Report);
        }

        static string Pct(int a, int b) => b == 0 ? "—" : $"{100.0 * a / b:0.0}%";

        static string Compare(MazeDealt got, FixtureDeal want)
        {
            if (got.boss != want.boss) return $"boss {got.boss} ≠ desk {want.boss}";
            if (string.Join(",", got.dropped) != string.Join(",", want.dropped ?? new string[0])) return "dropped differs";
            if (string.Join(",", got.notes) != string.Join(",", want.notes ?? new string[0])) return "notes differ";
            if (got.types.Count != want.cells.Length) return $"{got.types.Count} typed cells ≠ desk {want.cells.Length}";
            for (int i = 0; i < want.cells.Length; i++)
                if (!got.types.TryGetValue(want.cells[i], out var code) || code != want.codes[i])
                    return $"{want.cells[i]} is {code ?? "nothing"} ≠ desk {want.codes[i]}";
            return null;
        }
    }
}
