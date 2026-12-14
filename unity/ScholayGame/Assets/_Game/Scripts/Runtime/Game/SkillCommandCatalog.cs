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

        internal static bool TryRule(string id, out string directions, out char button)
        {
            bool found = Rules.TryGetValue(id ?? "", out var rule);
            directions = rule.directions; button = rule.button;
            return found;
        }
    }
}
