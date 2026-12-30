using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 笼中小动物 (主创 12-20: 「场景中有用笼子扣住的穿校服的小动物，可以被主角打碎，打碎后小动物会躲避怪物，清场后可与解救者交谈，
    /// 可从它交谈后随机获取物品品质随机」): which fight rooms have a cage, what the animal gives, and what the save keeps.
    /// The run's seed settles the rooms, so every co-op machine works them out the same from the chapter's start; the play
    /// in the room is CagedPupilRoom's.
    public static class CagedPupils
    {
        // Tuning, group rooms
        internal static int RoomsMin = 1, RoomsMax = 2, PerRoom = 1, FromChapter = 1, ToChapter = 6, Hits = 3;
        internal static float RunSpeed = 4.4f, FleeRange = 5f;
        /// The piece's quality: white, green, purple, orange (shares, not percentages).
        internal static float Common = 50f, Elite = 36f, Epic = 12f, Legend = 2f;

        internal static readonly string[] Qualities = { "common", "elite", "epic", "legend" };
        internal const int MaxPerRoom = 2;
        internal const int Caged = 0, Loose = 1, Gone = 2;

        /// The LAN check (`--scenario pupils`): a cage in the entry room of every chapter.
        internal static bool TestEveryRoom;

        // ---------------------------------------------------------------- which rooms
        static (uint seed, int chapter, int min, int max, int from, int to) cachedFor;
        static HashSet<string> cached;

        /// The chapter's cells that start with a cage, as the seed deals them: RoomsMin to RoomsMax of its 战斗房.
        internal static HashSet<string> Dealt(uint seed, int chapter)
        {
            var key = (seed, chapter, RoomsMin, RoomsMax, FromChapter, ToChapter);
            if (cached != null && cachedFor == key) return cached;
            var picked = new HashSet<string>();
            if (seed != 0 && PerRoom > 0 && chapter >= FromChapter && chapter <= ToChapter &&
                ChallengeRules.DealtCells(seed, "战").TryGetValue(chapter, out var fights))
            {
                int max = Mathf.Max(0, RoomsMax), min = Mathf.Clamp(RoomsMin, 0, max);
                int want = min + (int)(FunRooms.Mix(seed + ":" + chapter + ":pupils") % (uint)(max - min + 1));
                var order = new List<string>(fights);
                order.Sort((a, b) =>
                {
                    uint x = FunRooms.Mix(seed + ":" + chapter + ":" + a + ":pupil"), y = FunRooms.Mix(seed + ":" + chapter + ":" + b + ":pupil");
                    return x != y ? x.CompareTo(y) : string.CompareOrdinal(a, b);
                });
                for (int i = 0; i < order.Count && i < want; i++) picked.Add(order[i]);
            }
            cachedFor = key;
            return cached = picked;
        }

        /// How many cages the room at `cell` of the current chapter has (0: none, or a change turned it into another room).
        internal static int CountIn(CampaignState s, string cell)
        {
            if (s == null || !s.UsesMaze || string.IsNullOrEmpty(cell)) return 0;
            if (TestEveryRoom) return Mathf.Clamp(PerRoom, 1, MaxPerRoom);
            return s.MazeCode(cell) == "战" && Dealt(s.mazeSeed, s.chapter).Contains(cell) ? Mathf.Clamp(PerRoom, 0, MaxPerRoom) : 0;
        }

        /// The current chapter's rooms with an animal not helped yet, caged or waiting for its talk (the developer panel and the
        /// checks; the scope does not mark them, 主创 12-22). Known from the chapter's start, the same on every machine.
        internal static HashSet<string> CellsLeft(CampaignState s)
        {
            var left = new HashSet<string>();
            if (s == null || !s.UsesMaze) return left;
            foreach (string cell in Dealt(s.mazeSeed, s.chapter))
            {
                int n = CountIn(s, cell);
                for (int i = 0; i < n; i++)
                    if (s.PupilAt(cell, i).state != Gone) { left.Add(cell); break; }
            }
            return left;
        }

        // ---------------------------------------------------------------- what it gives
        /// The piece animal `index` of `cell` gives this hero: a quality by the shares above, then any of the chapter's general
        /// pieces up to it, at that quality. Its own dice, so the crates' stay where they were; the same again after a reload.
        internal static GearOwned Draw(GearBag bag, string hero, uint seed, int chapter, int cycle, string cell, int index)
        {
            var g = DesignData.Current?.gear;
            if (g?.items == null || bag == null) return null;
            var d = new GearDropper(g, new GearRng(FunRooms.Mix(seed + ":" + cycle + ":" + chapter + ":" + cell + ":" + index + ":pupil piece")),
                hero, cycle, null, bag.Loadout);
            var shares = new double[] { Common, Elite, Epic, Legend };
            int q = d.Roll(new[] { 0, 1, 2, 3 }, i => shares[i], out bool found);
            if (!found) q = 0;
            bool UpToIt(GearItem it) => it.type != "affix" && Array.IndexOf(Qualities, it.tier) is >= 0 and var t && t <= q;
            // chapters 4 to 6 have no white pieces of their own: an earlier chapter's then
            var piece = d.General(chapter, false, "小动物", "none", UpToIt) ?? d.General(chapter, true, "小动物", "none", UpToIt);
            return piece == null ? null : new GearOwned(piece.item, piece.from, Qualities[q]);
        }

        // ---------------------------------------------------------------- the animals
        /// The animals' clips: <prefix>-idle, -run, -talk, -caged, -hide; a clip not drawn yet shows the idle one.
        internal static readonly string[] Animals = { "pupilgalago", "pupilotter", "pupilmole" };
        internal static string Animal(uint seed, int chapter, string cell, int index) =>
            Animals[(int)((FunRooms.Mix(seed + ":" + chapter + ":" + cell + ":animal") + (uint)index) % (uint)Animals.Length)];

        /// The two cages, 拱形 and 方形 (主创 12-20): Sprites/<cage> (the bars in front), -back (those behind the animal),
        /// -1 and -2 (the front, cracked), -break-1… (the whole cage coming apart; its last picture stays on the floor).
        internal static readonly string[] Cages = { "pupil-cage-arch", "pupil-cage-square" };
        internal static string DevCage;   // the developer panel: every cage this one
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ForgetDevCage() => DevCage = null;   // the editor keeps statics from one play to the next

        internal static string CageOf(uint seed, int chapter, string cell, int index) =>
            DevCage ?? Cages[(int)((FunRooms.Mix(seed + ":" + chapter + ":" + cell + ":" + index + ":cage look") >> 5) % (uint)Cages.Length)];

        /// What it says, two short lines a chapter (a draft for the lead): E for the first, E for the second and its gift.
        static readonly string[][] Lines =
        {
            new[] { "他们点名会数人，少一个就拉铃。", "这个我藏了好久，给你。" },
            new[] { "车夜里开，听见音乐才知道到了。", "从他们口袋里摸来的，归你。" },
            new[] { "他们量我的头，量了三遍。", "你拿着，我空着手跑得快。" },
            new[] { "这里没人叫名字，只叫学号。", "趁机器没看见，快收好。" },
            new[] { "他们让我举手，我没举。", "这是发给听话的人的，我不想要。" },
            new[] { "他们说，唱完歌就能回家。", "你先拿着，我们出去再说。" },
        };
        internal const int Talks = 2;
        internal static string Line(int chapter, int n) =>
            chapter >= 1 && chapter <= Lines.Length && n >= 0 && n < Talks ? Lines[chapter - 1][n] : null;
    }

    /// One animal as the save keeps it (CampaignState.mazePupils): still caged (no note), loose, or gone with its gift given.
    [Serializable]
    public sealed class MazePupil
    {
        public string cell = "";
        public int index, state, seat = -1;   // seat: who broke the cage (solo: 0)
    }

    public partial class CampaignState
    {
        public List<MazePupil> mazePupils = new List<MazePupil>();   // 笼中小动物: the cages broken so far (this chapter)

        static readonly MazePupil InItsCage = new MazePupil();
        internal MazePupil PupilAt(string cell, int index) =>
            mazePupils?.Find(p => p != null && p.cell == cell && p.index == index) ?? InItsCage;

        internal void NotePupil(string cell, int index, int state, int seat)
        {
            mazePupils ??= new List<MazePupil>();
            var p = mazePupils.Find(x => x != null && x.cell == cell && x.index == index);
            if (p == null) mazePupils.Add(p = new MazePupil { cell = cell, index = index });
            p.state = state; p.seat = seat;
        }
    }
}
