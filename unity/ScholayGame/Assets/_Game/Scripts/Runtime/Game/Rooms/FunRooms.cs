using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The kinds of 趣味房 (第 7 阶段 7f): the physics lab of chapter 1 (a fight, NodeKind.Fun), 钓鱼 (one play, a skin a
    /// chapter), 斯金纳箱, 三门牌桌, 孟德尔锻台, D.B. 柜台, 电车难题.
    public enum FunKind { Lab, Fish, Skinner, Table, Mendel, Counter, Trolley }

    /// Which 趣味房 each 「趣」 cell of the maze holds (待定清单 1 第 4 条, 主创 第一百三十五段: 每章 2 间，第 6 章 3 间，同一章
    /// 不重样，第 6 章电车难题必出). Each chapter has a pool of four; the run's seed orders the pool, and the chapter's 「趣」
    /// cells as dealt (in cell order) take it in turn, so no chapter shows one twice. Chapter 6's trolley is moved into
    /// the dealt ones when the order left it out. A cell a maze change made 「趣」 takes the next in the order. Chapter 4's
    /// Turing test takes one 「趣」 cell (MazeTuring.Cell): that cell shows the test, not its room. Every co-op machine
    /// works it out the same.
    public static class FunRooms
    {
        static readonly FunKind[][] Pools =
        {
            new[] { FunKind.Lab, FunKind.Fish, FunKind.Skinner, FunKind.Counter },      // 1 学校: 物理实验室、校园喷泉
            new[] { FunKind.Skinner, FunKind.Table, FunKind.Fish, FunKind.Counter },    // 2 娱乐城: 夜市捞金鱼
            new[] { FunKind.Mendel, FunKind.Fish, FunKind.Table, FunKind.Counter },     // 3 水族所: 能源池钓鱼
            new[] { FunKind.Fish, FunKind.Mendel, FunKind.Skinner, FunKind.Counter },   // 4 算力中心: 冷却水槽
            new[] { FunKind.Table, FunKind.Mendel, FunKind.Fish, FunKind.Counter },     // 5 会堂: 押注表决的牌桌、会堂喷泉
            new[] { FunKind.Trolley, FunKind.Fish, FunKind.Mendel, FunKind.Counter },   // 6 教堂: 许愿池
        };

        /// Every kind is built (7f-b); a cell is a quiet room only when its play is missing.
        internal static bool Built(FunKind k) => k >= FunKind.Lab && k <= FunKind.Trolley;

        /// Checks (RoomsCheck, LanPlaytest fun): every 「趣」 cell holds this one while set.
        internal static FunKind? DevForce;

        internal static FunKind[] Pool(int chapter) => Pools[Mathf.Clamp(chapter, 1, Pools.Length) - 1];

        /// The chapter's pool in the run's order: the first `dealt` go to the 「趣」 cells the deal made.
        internal static List<FunKind> Order(uint seed, int chapter, int dealt)
        {
            var order = new List<FunKind>(Pool(chapter));
            uint h = Mix(seed + ":" + chapter + ":fun");
            for (int i = order.Count - 1; i > 0; i--)
            {
                int j = (int)(h % (uint)(i + 1));
                h = Fmix(h + 0x9E3779B9u);
                (order[i], order[j]) = (order[j], order[i]);
            }
            int must = order.IndexOf(FunKind.Trolley);
            if (must >= dealt && dealt > 0)
            {
                int to = (int)(h % (uint)dealt);
                (order[must], order[to]) = (order[to], order[must]);
            }
            return order;
        }

        /// A hash of `key` mixed through every bit: FNV (ChallengeRules.Hash) alone barely moves the low bits for the
        /// last characters, so "…:depth0" and "…:depth1" came out the same.
        internal static uint Mix(string key) => Fmix(ChallengeRules.Hash(key));

        internal static uint Fmix(uint h)
        {
            unchecked
            {
                h ^= h >> 16; h *= 0x85EBCA6Bu; h ^= h >> 13; h *= 0xC2B2AE35u; h ^= h >> 16;
                return h;
            }
        }

        /// The room the 「趣」 cell `cell` of chapter `chapter` holds in the run dealt from `seed`. `now`: the chapter's 「趣」
        /// cells as they stand (a maze change may have made more), or null for the deal's.
        internal static FunKind Of(uint seed, int chapter, string cell, IEnumerable<string> now = null)
        {
            if (DevForce.HasValue) return DevForce.Value;
            var dealt = ChallengeRules.DealtCells(seed, "趣").TryGetValue(chapter, out var list) ? list : new List<string>();
            var order = Order(seed, chapter, dealt.Count);
            int i = dealt.IndexOf(cell);
            if (i < 0)
            {
                var grown = new List<string>();
                if (now != null) foreach (var c in now) if (!dealt.Contains(c) && !grown.Contains(c)) grown.Add(c);
                grown.Sort(ChallengeRules.CellOrder);
                i = dealt.Count + Mathf.Max(0, grown.IndexOf(cell));
            }
            return order[i % order.Count];
        }

        /// The room a 「趣」 cell of the maze `s` stands in (chapter `chapter`, the current one) holds, with the cells the
        /// changes made.
        internal static FunKind Of(CampaignState s, int chapter, string cell)
        {
            var now = new List<string>();
            foreach (var c in s.MazeRoomCells()) if (s.MazeCode(c) == "趣") now.Add(c);
            return Of(s.mazeSeed, chapter, cell, now);
        }

        /// What the quiet 「趣」 cell `cell` of the current chapter `c` plays, or null: the third playthrough's hidden area
        /// and the cell of chapter 4's Turing test (MazeTuring) hold no play.
        internal static FunKind? PlayedIn(CampaignState s, ChapterDef c, string cell) =>
            s.InHiddenArea(c) || c.number == MazeTuring.Chapter && cell == MazeTuring.Cell(s) ? null : Of(s, c.number, cell);

        /// The room painted whole for a play, the same in every chapter (the lead, 12-20); fishing is in one of the
        /// chapter's own rooms, its pool painted in (FunFishing). Null: the physics lab, the chapter's `roomFun`.
        internal static string RoomOf(FunKind k, int chapter) => k switch
        {
            FunKind.Mendel => "fmd",
            FunKind.Skinner => "fsk",
            FunKind.Table => "ftb",
            FunKind.Trolley => "ftr",
            FunKind.Counter => "fdb",
            FunKind.Fish => FunFishing.PoolOf(chapter).room,
            _ => null,
        };

        internal static string Name(FunKind k, int chapter) => k switch
        {
            FunKind.Lab => "物理实验室",
            FunKind.Fish => chapter switch { 1 => "校园喷泉", 2 => "夜市捞金鱼", 3 => "能源池钓鱼", 4 => "冷却水槽", 5 => "会堂喷泉", _ => "许愿池" },
            FunKind.Skinner => "斯金纳箱",
            FunKind.Table => "三门牌桌",
            FunKind.Mendel => "孟德尔锻台",
            FunKind.Counter => "D.B. 柜台",
            _ => "电车难题",
        };

        static readonly string[] KindKey = { "lab", "fish", "skinner", "table", "mendel", "db", "trolley" };

        /// The room's line in gear.json funRooms (what it gives: GearFun): `c<chapter>.<kind>` (待定清单第 11 条), or null
        /// when the data has none.
        internal static string GearId(int chapter, FunKind k)
        {
            string id = $"c{chapter}.{KindKey[(int)k]}";
            return GearFun.Room(id) != null ? id : null;
        }

        /// Developer panel and checks: a kind by its key (fish, skinner, table …), or null.
        internal static FunKind? Parse(string key)
        {
            for (int i = 0; i < KindKey.Length; i++) if (KindKey[i] == key) return (FunKind)i;
            return null;
        }

        internal static string Key(FunKind k) => KindKey[(int)k];
    }
}
