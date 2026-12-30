using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 表现 (the lead, 12-29): how this chapter has gone so far, kept with the save: the party's time from dropping into the
    /// chapter until its boss falls, and for every seat (solo: seat 0) the blows it took, how often it went down, whom it helped
    /// up and the damage it dealt. It decides the colour of each hero's 首领宝箱 and whether crates of rooms nobody fought are
    /// brought along (LevelDirector.Performance). Nothing of it is ever shown.
    [Serializable]
    public sealed class ChapterRun
    {
        internal const int Seats = 4;
        /// Whose it is: another chapter, seed or playthrough starts a new one.
        public int chapter, playthrough;
        public uint seed;

        public float seconds;      // on the clock (LevelDirector.ClockRuns)
        public int rooms;          // from the entry to the boss's door by the shortest way, as the chapter was dealt
        public int[] blows = new int[Seats], downs = new int[Seats], helps = new int[Seats];
        public float[] dealt = new float[Seats];

        public bool seen;          // the boss has been in the room: bossX, bossDepth is where it stood last, where it fell
        public bool fell;
        public float bossX, bossDepth;

        public bool judged, fast;  // as the room was won, for good
        public int[] colour = new int[Seats];   // of the 首领宝箱: 2 purple, 3 orange
        public int chests, crates; // a bit a seat: its 首领宝箱 has come down; its crates have (or there were none)
        public int[] brought = new int[Seats];  // how many that were

        internal bool Whole => blows?.Length == Seats && downs?.Length == Seats && helps?.Length == Seats && dealt?.Length == Seats &&
            colour?.Length == Seats && brought?.Length == Seats;
        internal static int Seat(int seat) => Mathf.Clamp(seat, 0, Seats - 1);
        /// How often it went down, less whom it helped up.
        internal int NetDowns(int seat) => downs[seat] - helps[seat];
    }

    public partial class CampaignState
    {
        public ChapterRun chapterRun = new ChapterRun();

        internal ChapterRun Performance
        {
            get
            {
                var r = chapterRun;
                if (r != null && r.Whole && r.chapter == chapter && r.seed == mazeSeed && r.playthrough == playthrough) return r;
                r = chapterRun = new ChapterRun { chapter = chapter, seed = mazeSeed, playthrough = playthrough, rooms = WayToBoss() };
                // a save from before the clock, in the middle of a chapter: the rooms behind it count as fought at the allowed pace
                r.seconds = (mazeCleared?.Count ?? 0) * (float)DesignData.Current.economy.Perf("perf.roomSeconds", 60);
                return r;
            }
        }

        int WayToBoss()
        {
            if (!UsesMaze) return 0;
            var adj = new Dictionary<string, List<string>>();
            string boss = null;
            foreach (var cell in MazeRoomCells())
            {
                adj[cell] = MazeDoorsIn(Layout, cell, throughSeals: true).ConvertAll(d => d.to);
                if (MazeCode(cell) == "王") boss = cell;
            }
            return boss != null && adj.ContainsKey(MazeEntry) && MazeDeal.Distances(adj, MazeEntry).TryGetValue(boss, out int n) ? n : 4;
        }

        /// Come back to a room: its fight starts over, the clock and what was counted do not. What has come down after a won
        /// room is as the state come back to has it, together with the floor.
        void KeepPerformance(ChapterRun live)
        {
            var mine = chapterRun;
            if (live == null || !live.Whole || live.judged || mine != null && mine.judged || live.chapter != chapter || live.seed != mazeSeed || live.playthrough != playthrough) return;
            chapterRun = JsonUtility.FromJson<ChapterRun>(JsonUtility.ToJson(live));
            chapterRun.seen = chapterRun.fell = false;
        }
    }
}
