using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    using Side = CampaignState.MazeSide;

    /// The two chapters an AI decides (第 4 章算力中心、第 6 章特莫拉教堂; planning 7.9, 第一百二十七段): the first version calls
    /// no model. The host (or the single player) draws by the run's seed from lines written here; the rules still try every
    /// change and drop one that fails (「AI 只出主意、规则把关」). Swap Mind for a model later: it only proposes.
    internal static class MazeMind
    {
        internal const int Computing = 4, Church = 6;
        /// The LAN check runs in chapter 1: it makes this machine treat the chapter as this one (0: the real chapter).
        internal static int TestChapter;
        static int ChapterOf(CampaignState s) => TestChapter > 0 ? TestChapter : s.chapter;
        internal static bool IsChurch(CampaignState s) => ChapterOf(s) == Church;
        /// Suns this machine has played (the LAN check). The riddles of chapters 4 and 6 are gone (12-22: 谜面删).
        internal static int SunsShown;

        /// What decides: proposes a change ("kind" or "kind:flavour") for the oracle. Seeded by default.
        internal static Func<CampaignState, string> Oracle = SeededOracle;

        static uint Seed(CampaignState s, uint salt) =>
            unchecked(MazeRng.ChapterSeed(s.mazeSeed, s.chapter) ^ ((uint)(s.Layout.shifts + 1) * 0x27D4EB2Fu) ^ salt);

        // ---------------------------------------------------------------- 第 6 章日影神谕
        /// 主创 第一百零五段: 神决, 刷出、换类型、旋转 (光照到的墙后开出暗门, 阴影里的房间改作他用, 祭坛转向).
        /// 12-22: 光照到的门开，落进阴影就什么都不变, half and half by the run's seed.
        internal static string SeededOracle(CampaignState s) => new MazeRng(Seed(s, 0x5u)).Next() < .5 ? MazeShifts.Open : MazeShifts.Close;

        /// How long the sun moves over the scope before the door moves.
        internal const float Seconds = 2.4f;
        internal const string Light = MazeShifts.Open + ":by=light";   // shade: nothing changes (主创 12-22: 后五章只开不关)

        /// The oracle's room was won (MazeTriggerRoom: every other fight room, at most 3 a chapter, its two doors
        /// standing since the party walked in): the sun moves over the scope, then the lit door opens or the shaded one shuts.
        internal static void RoomWon(LevelDirector level, CampaignState s) => Decide(s, Oracle(s) == MazeShifts.Open, level);

        /// The oracle's word and its door; false when the room has no oracle armed or another change waits.
        internal static bool Decide(CampaignState s, bool light, LevelDirector level = null)
        {
            if (!MazeTriggerRoom.Resolve(s, light, "light")) return false;
            if (!level) level = LanWorld.Level ? LanWorld.Level : UnityEngine.Object.FindFirstObjectByType<LevelDirector>();
            if (level && light) level.HoldMazeShift(sun ? SlideSeconds + .15f : Seconds);
            MazeTriggerRoom.Played(s, light ? "sun:light" : "sun:shade");
            ShowSun(s);
            return true;
        }

        // ---------------------------------------------------------------- the sun in the room (总台 12-22)
        // A room whose turn it is has the pair (a warm window-shaped patch of light and the bell tower's shadow) resting
        // on the back wall from the moment the party walks in, off the door that may open; it does not move in the fight.
        // The room won in the light: the patch slides onto that door (about a second), then the door opens. In the shade:
        // nothing moves. The light leads and the tower trails, so the tower never sweeps over the door.
        internal const float SlideSeconds = 1f;
        static SunPatch sun;
        static float sunDoorX;
        static string sunCell = "";
        static bool sunLit, sunUp;
        /// The up door's opening in the wall (art: in the painting x 2293, bottom row 715, 214 wide, 245 high; 100 px a unit).
        static Rect UpDoorway => new Rect(LevelDirector.RoomMinX + 22.93f, PaintedRoom.RoomTop - 7.15f, 2.14f, 2.45f);

        /// As the door opens only a fifth of the light shows in its opening, so the depth keeps its dark.
        static System.Collections.IEnumerator DarkDoorway(SunPatch patch)
        {
            yield return new WaitForSeconds(SlideSeconds + .15f);
            if (patch) patch.Doorway(UpDoorway, true, DoorShift.Seconds);
        }

        /// Every machine, as the room's doors are laid: `door` the side that may open here (null: no oracle here).
        internal static void RoomSun(Transform world, Side? door)
        {
            var s = CampaignState.Current;
            // the light that slid onto a door stays on it while the party is in the room
            if (sun && sunLit && door == null && s != null && sunCell == s.MazeCell) return;
            if (sun) { UnityEngine.Object.Destroy(sun.gameObject); sun = null; }
            sunLit = false;
            if (door == null || s == null || !IsChurch(s) || !world) return;
            var spot = LevelDirector.MazeDoorSpot(door.Value);
            bool floor = door == Side.Down, fromRight = door == Side.Left;
            sun = SunPatch.Build(world, floor, mirrored: !fromRight);
            sunDoorX = spot.x; sunCell = s.MazeCell;
            float rest = Mathf.Clamp(spot.x + (fromRight ? 6f : -6f), LevelDirector.RoomMinX + 5f, LevelDirector.RoomMaxX - 5f);
            sun.Put(SunPatch.Aim.Light, new Vector2(rest, PaintedRoom.RoomTop - (floor ? 12.1f : 6.9f)));
            sunUp = door == Side.Up;
            if (sunUp) sun.Doorway(UpDoorway, false);
        }

        /// On this machine: in the light the patch slides onto the door (no patch in this room: the scope plays it).
        internal static void ShowSun(CampaignState s)
        {
            SunsShown++;
            bool light = s.Layout.shown != "sun:shade";
            if (!sun) MazeMiniMap.Sun(SunPath(s));
            else if (light)
            {
                var level = LanWorld.Level ? LanWorld.Level : UnityEngine.Object.FindFirstObjectByType<LevelDirector>();
                if (level) level.GlanceAt(sunDoorX, SlideSeconds);
                sun.Slide(SunPatch.Aim.Light, sunDoorX, SlideSeconds);
                sunLit = true;
                if (sunUp && level) level.StartCoroutine(DarkDoorway(sun));
            }
            Debug.Log($"[Maze] the sun oracle decided: {(light ? "light" : "shade")} ({(sun ? "in the room" : "on the scope")})");
        }

        /// Where the spot passes over the scope: five rooms round the party, by the seed (the same on every machine).
        internal static List<string> SunPath(CampaignState s)
        {
            // rooms the small scope shows: the party's and the eight round it
            var (r0, c0) = MazeDeal.Parse(s.MazeCell);
            var rooms = new List<string>();
            foreach (var c in s.MazeRoomCells())
            {
                var (r, cc) = MazeDeal.Parse(c);
                if (Math.Abs(r - r0) <= 1 && Math.Abs(cc - c0) <= 1) rooms.Add(c);
            }
            rooms.Sort(string.CompareOrdinal);
            var rng = new MazeRng(Seed(s, 0x50u));
            var path = new List<string>();
            for (int i = 0; i < 5 && rooms.Count > 0; i++) path.Add(rooms[(int)(rng.Next() * rooms.Count) % rooms.Count]);
            return path;
        }
    }
}
