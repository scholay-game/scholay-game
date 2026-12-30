using System.Collections.Generic;

namespace ScholayGame
{
    internal static class SkillCommandCatalog
    {
        static readonly string[] Routes = { "fumbo.transform", "fumbo.summon", "ustadi.rapid", "ustadi.charge", "tajriba.technique", "tajriba.combo" };
        static readonly string[] Stages = { "core", "a", "b", "ult" };
        // Each row follows the four default slots in its branch, regardless of HUD rearrangement.
        static readonly string[,] Motions = {
            { "BBK", "BUDK", "BDUK", "DBK" },
            { "BBJ", "BUDJ", "BDUJ", "DBJ" },
            { "FFJ", "FBDJ", "FUFJ", "DFJ" },
            { "",    "DUDJ", "DFUJ", "UUJ" },
            { "FFK", "BUFK", "DFUK", "DDK" },
            { "FDK", "DUFK", "FBUK", "UUK" }
        };

        static readonly Dictionary<string, List<(string id, string directions, char button)>> Heroes = new();
        static readonly Dictionary<string, string> Labels = new();
        static readonly Dictionary<string, (string directions, char button)> Rules = new();

        /// The 搓招 a player may give a middle move or an ultimate on the 技能板 (the lead, 2026-12-11: 没有 1-9 数字键了，
        /// 所有的大招都是搓招，在 P 面板上可以设置). Two or three presses: no 前前 / 后后 (walking and the cores' 搓招 make
        /// those by accident). The defaults of the table above are all among them.
        internal static readonly string[] Choices = { "DF", "DB", "UU", "DD", "UD", "BUD", "BDU", "FBD", "FUF", "DUD", "DFU", "BUF", "DUF", "FBU", "UDU", "BFB" };

        static SkillCommandCatalog()
        {
            foreach (string hero in new[] { "rhino", "gorilla", "giraffe", "zebra" })
            {
                var rules = new List<(string id, string directions, char button)>();
                Heroes.Add(hero, rules);
                for (int branch = 0; branch < Routes.Length; branch++)
                {
                    string route = branch == 0 && (hero == "gorilla" || hero == "rhino") ? "fumbo.ride" : Routes[branch];
                    for (int stage = 0; stage < Stages.Length; stage++)
                    {
                        string motion = Motions[branch, stage];
                        if (motion.Length == 0) continue;
                        string id = hero + "." + route + "." + Stages[stage];
                        string directions = motion.Substring(0, motion.Length - 1);
                        char button = motion[motion.Length - 1];
                        rules.Add((id, directions, button));
                        Rules[id] = (directions, button);
                        string label = Format(directions, button, "、");
                        if (id == "gorilla.tajriba.technique.core") label += "（或冲刺中按 K）";
                        Labels.Add(id, label);
                    }
                }
            }
        }

        static string Direction(char direction) => direction switch { 'B' => "后", 'F' => "前", 'D' => "下", 'U' => "上", _ => "" };

        internal static string Format(string directions, char button, string separator)
        {
            var names = new string[directions.Length];
            for (int i = 0; i < names.Length; i++) names[i] = Direction(directions[i]);
            return string.Join(separator, names) + " + " + button;
        }

        internal static IReadOnlyList<(string id, string directions, char button)> ForHero(string hero) =>
            hero != null && Heroes.TryGetValue(hero, out var rules) ? rules : null;

        internal static string Label(string id) => id != null && Labels.TryGetValue(id, out var label) ? label : "";

        /// A move's 搓招 with the player's choice for it (`chosen`, empty: the default), as words: "后、上、下 + K".
        internal static string Label(string id, string chosen) =>
            string.IsNullOrEmpty(chosen) || !Rules.TryGetValue(id ?? "", out var rule) ? Label(id) : Format(chosen, rule.button, "、");

        // ---- 搓招跟着槽走 (第 5 阶段 5e, 第四张清单第 14–16 条, the lead 12-18 「都按建议」)
        // A move on quick slot n answers to slot n's 搓招, whichever move it is; a move off the row (第 9 招起) keeps its own
        // default, and when that default is one the slots use, it takes a fixed stand-in (Spare) so no two answer alike.

        /// The eight slots' default 搓招, directions and button: picked from the moves' own defaults, each a legal
        /// recording (Legal), no two alike, none the tail of another (the longer would swallow it).
        internal static readonly string[] SlotDefaults = { "DFJ", "DBJ", "DBK", "BUDJ", "FBDJ", "DFUK", "BUFK", "FBUK" };

        /// The slot defaults and the other legal defaults: what the off-row stand-ins (Spare) keep clear of.
        internal static readonly string[] SlotChoices = BuildSlotChoices();

        /// 录搓招的规矩 (提案, 第 14 条): 3–5 steps, directions 上下前后 then J or K last, no direction twice in a row.
        internal static bool Legal(string motion)
        {
            if (string.IsNullOrEmpty(motion) || motion.Length < 3 || motion.Length > 5) return false;
            char last = motion[motion.Length - 1];
            if (last != 'J' && last != 'K') return false;
            for (int i = 0; i < motion.Length - 1; i++)
                if ("UDFB".IndexOf(motion[i]) < 0 || i > 0 && motion[i] == motion[i - 1]) return false;
            return true;
        }

        internal const int MaxDirections = 4;

        /// A legal 搓招 as one number, for the co-op request, and back ("" when it is none).
        internal static int Code(string motion)
        {
            int code = 0;
            foreach (char c in motion ?? "") code = code * 7 + "UDFBJK".IndexOf(c) + 1;
            return code;
        }
        internal static string Decode(int code)
        {
            string motion = "";
            for (; code > 0 && motion.Length < 6; code /= 7) { if (code % 7 == 0) return ""; motion = "UDFBJK"[code % 7 - 1] + motion; }
            return Legal(motion) ? motion : "";
        }

        /// What a move off the row answers to beside the slots' eight: its own default, else its stand-in, else the first legal
        /// one nobody has (a player may have recorded the stand-in).
        internal static string OffRow(string own, string[] slots)
        {
            bool Free(string m) => System.Array.IndexOf(slots, m) < 0;
            if (string.IsNullOrEmpty(own) || Free(own)) return own;
            string spare = Spare(own);
            if (Free(spare)) return spare;
            foreach (var m in pool)
                if (m[m.Length - 1] == own[own.Length - 1] && Free(m) && !taken.Contains(m)) return m;
            return own;
        }

        static string[] BuildSlotChoices()
        {
            var list = new List<string>(SlotDefaults);
            for (int r = 0; r < Motions.GetLength(0); r++)
                for (int st = 1; st < Motions.GetLength(1); st++)
                    if (Legal(Motions[r, st]) && !list.Contains(Motions[r, st])) list.Add(Motions[r, st]);
            return list.ToArray();
        }

        static readonly Dictionary<string, string> spares = new();
        static readonly HashSet<string> taken = new();
        static readonly List<string> pool = new();

        /// The stand-in for a default `motion` that a slot uses: the first legal recording on the same button, shortest
        /// first, that is no move's default, no slot choice and no other stand-in. Fixed, so it never moves under the hand.
        internal static string Spare(string motion)
        {
            if (spares.Count == 0)
            {
                taken.UnionWith(SlotChoices);
                foreach (var m in Motions) if (m.Length > 0) taken.Add(m);
                void Grow(string dirs) { if (dirs.Length >= 2) { pool.Add(dirs + "J"); pool.Add(dirs + "K"); } if (dirs.Length < 4) foreach (char d in "DUFB") if (dirs.Length == 0 || dirs[dirs.Length - 1] != d) Grow(dirs + d); }
                Grow("");
                pool.Sort((x, y) => x.Length != y.Length ? x.Length - y.Length : string.CompareOrdinal(x, y));
                foreach (var choice in SlotChoices)
                    foreach (var cand in pool)
                        if (cand[cand.Length - 1] == choice[choice.Length - 1] && !taken.Contains(cand)) { spares[choice] = cand; taken.Add(cand); break; }
            }
            return motion != null && spares.TryGetValue(motion, out var spare) ? spare : motion;
        }

        /// The move's own default as one string (directions + button), "" for none.
        internal static string Own(string id) => Rules.TryGetValue(id ?? "", out var rule) ? rule.directions + rule.button : "";

        internal static string Words(string motion, string separator) =>
            string.IsNullOrEmpty(motion) ? "" : Format(motion.Substring(0, motion.Length - 1), motion[motion.Length - 1], separator);

        internal static bool TryRule(string id, out string directions, out char button)
        {
            bool found = Rules.TryGetValue(id ?? "", out var rule);
            directions = rule.directions; button = rule.button;
            return found;
        }
    }
}
