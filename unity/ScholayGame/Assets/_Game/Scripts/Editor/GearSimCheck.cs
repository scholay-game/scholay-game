using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    /// Phase 3 acceptance for the gear (planning/地牢关卡与装备-2026-12-17.md §十 「3 属性和装备」):
    /// 1. seed for seed, the game's gear engine (GearDropper, GearLearner, GearMath, driven by GearSim) gives the same run as
    ///    the design desk's gear-sim.ts: per chapter what is worn, the rules lit, the moves learned and lost, the 肖莱币, the
    ///    crates by room and colour (100 seeds × four heroes, tools/design-desk/fixtures/gear-runs.json, made by export.js);
    /// 2. 1000 runs a hero: the main-route completion rate, each chapter's set-rule rate and the crate colours by room are
    ///    within 5 points of the desk's 1000 runs.
    /// Run: tools/unity exec ScholayGame.EditorTools.GearSimCheck.Run   (prints STATUS OK / STATUS FAILED)
    public static class GearSimCheck
    {
        [System.Serializable] sealed class Fixture { public FxHero[] heroes, coop; }
        [System.Serializable] sealed class FxHero { public string hero; public FxRun[] runs; public FxBatch batch; }
        [System.Serializable] sealed class FxRun { public uint seed; public int[] boxes; public int coins; public FxChapter[] chapters; }
        [System.Serializable] sealed class FxChapter { public string[] worn; public int[] rules, everRules; public bool formed; public int skills, levels, lost, lostLv, coins; public double[] attrs; }
        [System.Serializable] sealed class FxBatch { public int n; public double formed; public double[] ruleOwn, ruleEver, boxes; }

        static readonly string[] Rooms = { "battle", "challenge", "chest", "boss" };
        public static string Report { get; private set; } = "";

        public static void Run() => Run(1000);

        public static void Run(int n)
        {
            var sb = new StringBuilder();
            int fails = 0;
            void Fail(string s) { fails++; if (fails <= 30) sb.AppendLine("FAIL " + s); }
            var design = DesignData.Current;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../tools/design-desk/fixtures/gear-runs.json"));
            if (!File.Exists(path)) Fail("no fixture at " + path + " (node tools/design-desk/export.js)");
            else
            {
                var fx = JsonUtility.FromJson<Fixture>(File.ReadAllText(path));
                if (fx.coop == null || fx.coop.Length != fx.heroes.Length) Fail("no co-op runs in the fixture");
                foreach (var (h, coop) in fx.heroes.Select(x => (x, false)).Concat((fx.coop ?? new FxHero[0]).Select(x => (x, true))))
                {
                    int same = 0;
                    foreach (var want in h.runs)
                    {
                        var got = GearSim.RunOnce(design.gear, design.maze, want.seed, h.hero, coop: coop);
                        string diff = Compare(got, want);
                        if (diff == null) same++;
                        else Fail($"{h.hero} seed {want.seed}: {diff}");
                    }
                    sb.AppendLine($"{h.hero}{(coop ? " co-op" : "")}: {same}/{h.runs.Length} runs the same as the desk");

                    var b = GearSim.RunBatch(design.gear, design.maze, n, 1, h.hero, coop);
                    var d = h.batch;
                    void Near(string what, double game, double desk, double tol = .05)
                    {
                        if (System.Math.Abs(game - desk) > tol) Fail($"{h.hero} {what}: game {game:0.000} vs desk {desk:0.000}");
                    }
                    Near("main route formed", b.formed, d.formed);
                    sb.AppendLine($"  main route formed: game {b.formed:P1}, desk {d.formed:P1}");
                    var own = new StringBuilder("  set rule lit in its own chapter, ch1–6: game");
                    for (int c = 1; c <= 6; c++) { own.Append($" {b.ruleOwn[c]:P0}"); Near($"ch{c} rule", b.ruleOwn[c], d.ruleOwn[c - 1]); Near($"ch{c} rule ever", b.ruleEver[c], d.ruleEver[c - 1]); }
                    own.Append(" · desk");
                    for (int c = 1; c <= 6; c++) own.Append($" {d.ruleOwn[c - 1]:P0}");
                    sb.AppendLine(own.ToString());
                    // crate colours: each room's share of white, green, purple, orange
                    var share = new StringBuilder("  crate colours (白绿紫橙 share by room): ");
                    for (int k = 0; k < 4; k++)
                    {
                        double gt = b.boxes[Rooms[k]].Sum(), dt = 0;
                        for (int q = 0; q < 4; q++) dt += d.boxes[k * 4 + q];
                        share.Append(Rooms[k]).Append(' ');
                        for (int q = 0; q < 4; q++)
                        {
                            double gs = gt > 0 ? b.boxes[Rooms[k]][q] / gt : 0, ds = dt > 0 ? d.boxes[k * 4 + q] / dt : 0;
                            share.Append($"{gs:P0}/{ds:P0} ");
                            Near($"{Rooms[k]} crate colour {q}", gs, ds);
                        }
                    }
                    sb.AppendLine(share.ToString());
                }
            }
            var clearFails = GearRunClearCheck.Run(out string clearLine);
            foreach (var f in clearFails) Fail(f);
            sb.AppendLine(clearLine);
            var affixFails = GearRunClearCheck.Affixes(out string affixLine);
            foreach (var f in affixFails) Fail(f);
            sb.AppendLine(affixLine);
            var modFails = GearRunClearCheck.Mods(out string modLine);
            foreach (var f in modFails) Fail(f);
            sb.AppendLine(modLine);
            sb.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Report = sb.ToString();
            Debug.Log("[GearSimCheck]\n" + Report);
        }

        static string Compare(GearSim.Run got, FxRun want)
        {
            for (int k = 0; k < 4; k++)
                for (int q = 0; q < 4; q++)
                    if (got.boxes[Rooms[k]][q] != want.boxes[k * 4 + q]) return $"{Rooms[k]} crates colour {q}: {got.boxes[Rooms[k]][q]} ≠ desk {want.boxes[k * 4 + q]}";
            if (got.coins != want.coins) return $"肖莱币 {got.coins} ≠ desk {want.coins}";
            for (int c = 0; c < want.chapters.Length; c++)
            {
                var g = got.chapters[c];
                var w = want.chapters[c];
                string ch = $"ch{c + 1}";
                if (string.Join(",", g.worn) != string.Join(",", w.worn)) return $"{ch} worn {string.Join(",", g.worn)} ≠ desk {string.Join(",", w.worn)}";
                if (string.Join(",", g.rules) != string.Join(",", w.rules ?? new int[0])) return $"{ch} rules differ";
                if (string.Join(",", g.everRules) != string.Join(",", w.everRules ?? new int[0])) return $"{ch} rules ever lit differ";
                if (g.formed != w.formed || g.skills != w.skills || g.levels != w.levels || g.lost != w.lost || g.lostLv != w.lostLv)
                    return $"{ch} learning: {g.skills} moves {g.levels} levels lost {g.lost}/{g.lostLv} formed {g.formed} ≠ desk {w.skills} {w.levels} {w.lost}/{w.lostLv} {w.formed}";
                if (g.coins != w.coins) return $"{ch} 肖莱币 {g.coins} ≠ desk {w.coins}";
                for (int a = 0; a < 3; a++) if (System.Math.Abs(g.attrs[a] - w.attrs[a]) > 1e-9) return $"{ch} attributes {g.attrs} ≠ desk {string.Join(",", w.attrs)}";
            }
            return null;
        }
    }
}
