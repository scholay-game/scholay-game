using System;
using System.Collections.Generic;

namespace ScholayGame
{
    /// 挑战房的五种条件 (策划稿 §房间清单: 「五种条件轮着出：限时清怪、无伤、守住一台仪器、只准近战或只准远程、撑过三波。失败不会死，
    /// 只是箱子降一档」). 只准近战 and 只准远程 are the two faces of the fourth.
    public enum ChallengeRule { Timed, NoHit, Guard, MeleeOnly, RangedOnly, ThreeWaves }

    /// Which room has which rule, what the sign and the status line say, and the numbers (Tuning, group rooms).
    public static class ChallengeRules
    {
        /// 限时清怪: seconds to clear the room's waves, counted from the first wave.
        internal static float TimeLimit = 75f;
        /// 守住仪器: how much of the instrument one enemy beside it breaks a second (whole = 1; an elite counts twice).
        internal static float GuardDrain = .04f;
        /// 守住仪器: how near counts as beside it, across and in depth.
        internal static float GuardReachX = 1.6f, GuardReachDepth = .8f;

        // ---------------------------------------------------------------- which room has which
        static uint cachedSeed;
        static readonly Dictionary<string, Dictionary<int, List<string>>> cachedCells = new();

        /// The rule of the 挑战房 at `cell` in chapter `chapter` of the run dealt from `seed`: the five in turn (「轮着出」).
        /// The run's 挑 cells as dealt (before any change), chapter after chapter, each chapter's in cell order (row, then
        /// column), take the five one after another from a start the seed picks; 只准近战 and 只准远程 take turns the same
        /// way. A room a change turned into a 挑战房 later (换类型, 刷出) takes one by the seed and its cell alone. Every
        /// co-op machine works it out the same.
        internal static ChallengeRule Of(uint seed, int chapter, string cell)
        {
            uint h = Hash(seed + ":challenge");
            int turn = -1, before = 0;
            var cells = DealtCells(seed);
            for (int c = 1; c < chapter; c++) if (cells.TryGetValue(c, out var earlier)) before += earlier.Count;
            if (cells.TryGetValue(chapter, out var mine)) { int i = mine.IndexOf(cell); if (i >= 0) turn = before + i; }
            int kind, face;
            if (turn >= 0) { kind = (int)((h % 5 + (uint)turn) % 5); face = (int)(((h >> 11) + (uint)turn / 5) & 1); }
            else { uint k = Hash(seed + ":" + chapter + ":" + cell); kind = (int)(k % 5); face = (int)((k >> 7) & 1); }
            return kind switch
            {
                0 => ChallengeRule.Timed,
                1 => ChallengeRule.NoHit,
                2 => ChallengeRule.Guard,
                3 => face == 0 ? ChallengeRule.MeleeOnly : ChallengeRule.RangedOnly,
                _ => ChallengeRule.ThreeWaves,
            };
        }

        /// Each chapter's cells of one room code (挑 for the 挑战房, 宝 for the 宝箱房) as the seed deals them, in cell order.
        internal static Dictionary<int, List<string>> DealtCells(uint seed, string code = "挑")
        {
            if (cachedSeed != seed) { cachedCells.Clear(); cachedSeed = seed; }
            if (cachedCells.TryGetValue(code, out var known)) return known;
            var all = new Dictionary<int, List<string>>();
            var maze = DesignData.Current?.maze;
            if (maze?.chapters != null)
                foreach (var ch in maze.chapters)
                {
                    var dealt = MazeDeal.Deal(ch, MazeRng.ChapterSeed(seed, ch.chapter));
                    var list = new List<string>();
                    foreach (var kv in dealt.types) if (kv.Value == code) list.Add(kv.Key);
                    list.Sort(CellOrder);
                    all[ch.chapter] = list;
                }
            cachedCells[code] = all;
            return all;
        }

        internal static int CellOrder(string a, string b)
        {
            Parse(a, out int ax, out int ay); Parse(b, out int bx, out int by);
            return ay != by ? ay.CompareTo(by) : ax.CompareTo(bx);
        }

        static void Parse(string cell, out int x, out int y)
        {
            x = y = 0;
            int i = cell.IndexOf(',');
            if (i < 0) return;
            int.TryParse(cell.Substring(0, i), out x);
            int.TryParse(cell.Substring(i + 1), out y);
        }

        internal static uint Hash(string s)
        {
            uint h = 2166136261u;
            foreach (char c in s) h = unchecked((h ^ c) * 16777619u);
            return h;
        }

        // ---------------------------------------------------------------- words and pictures
        /// The status line's name of the rule.
        internal static string Short(ChallengeRule r) => r switch
        {
            ChallengeRule.Timed => "限时清怪",
            ChallengeRule.NoHit => "无伤",
            ChallengeRule.Guard => "守住仪器",
            ChallengeRule.MeleeOnly => "只准近战",
            ChallengeRule.RangedOnly => "只准远程",
            _ => "撑过三波",
        };

        /// What the sign by the door says when a hero stands at it (the sign itself carries a symbol only).
        internal static string SignWords(ChallengeRule r) => r switch
        {
            ChallengeRule.Timed => $"挑战房 · 限时清怪：{TimeLimit:0} 秒内清完 · 没做到箱子降一档",
            ChallengeRule.NoHit => "挑战房 · 无伤：挨一下就算没做到 · 箱子降一档",
            ChallengeRule.Guard => "挑战房 · 守住仪器：怪贴着它会弄坏它 · 坏了箱子降一档",
            ChallengeRule.MeleeOnly => "挑战房 · 只准近战：射击打中就算没做到（招式不算）· 箱子降一档",
            ChallengeRule.RangedOnly => "挑战房 · 只准远程：近身打中就算没做到（招式不算）· 箱子降一档",
            _ => "挑战房 · 撑过三波：多一波怪，有人倒下就算没做到 · 箱子降一档",
        };

        /// The sign's picture (image2, room-challenge-sign-*): a symbol on the board, no words.
        internal static string SignSprite(ChallengeRule r) => "room-challenge-sign-" + r switch
        {
            ChallengeRule.Timed => "timed",
            ChallengeRule.NoHit => "nohit",
            ChallengeRule.Guard => "guard",
            ChallengeRule.MeleeOnly => "melee",
            ChallengeRule.RangedOnly => "ranged",
            _ => "waves",
        };
    }
}
