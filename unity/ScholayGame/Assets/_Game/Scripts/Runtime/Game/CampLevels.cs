using System;
using UnityEngine;

namespace ScholayGame
{
    /// 营地等级 (planning/design/camp.json levels): 1 to 6, bought one after the other from the old meerkat chief with 肖莱币
    /// and kept for good on this machine (camp.json). Camp gives no attributes: each level opens a part of the camp and
    /// gives the run one thing to set out with. Co-op: every machine has its own level.
    internal static class CampLevels
    {
        internal const int Max = 6;
        /// What a level gives the run, by the level it comes with: 2 a sixth shelf at the maze merchant's stall, 3 the colour
        /// of the rooms' air-drop crates on the scope, 4 a green crate at the start of chapter 1 (solo), 5 one reward room
        /// marked on the scope each chapter, 6 that start crate in purple. The scope's own three levels are sold apart.
        internal const int Shelf = 2, Crates = 3, Crate = 4, Mark = 5, PurpleCrate = 6;

        /// This machine's level. A camp.json from before the levels reads as 1.
        internal static int Level
        {
            get => Mathf.Clamp(CampSave.Current.campLevel, 1, Max);
            set { CampSave.Current.campLevel = Mathf.Clamp(value, 1, Max); CampSave.Save(); }
        }

        static readonly int[] Prices = { 0, 0, 100, 200, 300, 400, 500 };

        /// What the chief asks for a level, in 肖莱币 (camp.json on the design desk).
        internal static int PriceOf(int level)
        {
            var rows = DesignData.Current?.camp?.levels;
            if (rows != null) foreach (var r in rows) if (r.level == level) return r.price;
            return level >= 1 && level <= Max ? Prices[level] : 0;
        }

        /// The part of the camp with this letter is open (camp.json areas). What the table does not name is open from the start.
        internal static bool Open(string letter)
        {
            var areas = DesignData.Current?.camp?.areas;
            if (areas != null) foreach (var a in areas) if (a.letter == letter) return Level >= a.level;
            return true;
        }

        /// The chief's plate draws what the next level gives as a picture.
        internal static string Icon(int level) => level switch
        {
            2 => "shop-merchant-stall", 3 => "outing-airdrop-crate-white", 4 => "outing-airdrop-crate-green", 5 => "ui-scope-lv2",
            6 => "outing-airdrop-crate-purple", _ => PromptArt.CoinSprite,
        };

        /// Trinket slots a run starts with (主创 12-22): two, a third from level 3 and a fourth from level 5 (gear.json outfits).
        internal static int Trinkets(int level) => 2 + (level >= 3 ? 1 : 0) + (level >= 5 ? 1 : 0);

        /// The colour of the crate chapter 1 starts with in a solo run (GearField.Colours), -1: none.
        internal static int StartCrate(int level) => level >= PurpleCrate ? 2 : level >= Crate ? 1 : -1;

        /// Co-op: everybody gets one, whatever the camp's level, its colour plain chance, all four alike (主创 12-20). Later
        /// this is to read how well the player did: the one place to change.
        internal static int LanStartCrate(uint mazeSeed, int seat) =>
            (int)(new GearRng(mazeSeed * 2246822519u + 0xCA3Bu + (uint)seat * 0x9E3779B9u).Next() * GearField.Colours.Length);

        /// The colour of the crate a room of this run holds, or -1 when its kind (the maze's letter) holds none. It is settled by
        /// the run's seed, the room and the seat, with the desk's odds for the kind, so the scope can show it ahead (3 级).
        /// A 挑战房 missed takes one colour off it. The boss's chest goes by how the chapter was played (LevelDirector.Performance).
        internal static int RoomCrate(CampaignState s, string cell, int seat) =>
            RoomCrate(s, cell, s.MazeCode(cell) switch { "入" or "战" => "battle", "挑" => "challenge", "宝" => "chest", _ => null }, seat);

        internal static int RoomCrate(CampaignState s, string cell, string room, int seat)
        {
            var g = DesignData.Current?.gear;
            if (g == null || room == null || string.IsNullOrEmpty(cell)) return -1;
            var (row, col) = MazeDeal.Parse(cell);
            uint seed = MazeRng.ChapterSeed(s.mazeSeed, s.chapter) * 2654435761u + (uint)(row * 31 + col + 1) * 40503u + (uint)Mathf.Max(0, seat) * 0x9E3779B9u;
            return new GearDropper(g, new GearRng(seed), "", s.playthrough, null, null).RollColour(s.chapter, room);
        }
    }

    public partial class CampaignState
    {
        [NonSerialized] string marked;
        [NonSerialized] uint markedSeed;

        /// 5 级 「每章开局在示波器上标出一个奖励房」: the room of this chapter that is marked, the same one on every machine of a
        /// party (it comes from the run's seed): a 宝箱房, else a 补给房, else a 挑战房. "": none.
        internal string MazeMarked
        {
            get
            {
                uint seed = MazeRng.ChapterSeed(mazeSeed, chapter);
                if (marked != null && markedSeed == seed) return marked;
                marked = ""; markedSeed = seed;
                var types = MazeDeal.Deal(MazeDesign, seed).types;   // as dealt: a later change of the maze does not move the mark
                foreach (string code in new[] { "宝", "补", "挑" })
                {
                    var cells = new System.Collections.Generic.List<string>();
                    foreach (var t in types) if (t.Value == code) cells.Add(t.Key);
                    if (cells.Count == 0) continue;
                    cells.Sort(string.CompareOrdinal);
                    marked = cells[(int)(new MazeRng(seed ^ 0xC4A3Du).Next() * cells.Count)];
                    break;
                }
                return marked;
            }
        }
    }
}
