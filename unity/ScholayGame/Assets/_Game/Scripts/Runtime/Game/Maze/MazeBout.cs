using UnityEngine;

namespace ScholayGame
{
    /// 第 2 章 黑拳台 (stage 7 plan 7b; 主创 第一百零五段: 「红蓝两台机甲对打，谁赢决定旋转舞台往哪边转」, 玩家不可控;
    /// 第一百二十七段: 「在示波器广播小窗里播，输赢按种子定」). In chapter 2, halfway through a fight in which the maze does not
    /// change, the scope's corner shows a bout between a red and a blue mech; the run's seed and the rooms entered so far say
    /// who wins. Red turns the stages clockwise, blue back; the turn comes in the next fight, like every decision.
    /// So the maze turns every other fight. The host (or the single player) draws it; guests see the bout when the
    /// snapshot brings its decision (LanProgress.NoticeMazeShift).
    internal static class MazeBout
    {
        // 12-22 (第一百五十五段): red opens a door of the room the fight is in, blue shuts one, the moment the room is won. The
        // bout itself still plays as the second wave comes in, until the chapter's own redo moves it.
        internal const string Red = MazeShifts.Open + ":by=red";   // blue wins: nothing changes (主创 12-22: 后五章只开不关)
        internal const int Chapter = 2;

        /// Who wins the bout of this point of the run: true red.
        /// The checks and the films: 1 red wins, -1 blue, 0 the run's seed.
        internal static int Fixed;
        internal static bool RedWins(CampaignState s) => Fixed != 0 ? Fixed > 0 :
            new MazeRng(unchecked(MazeRng.ChapterSeed(s.mazeSeed, s.chapter) ^ ((uint)(s.Layout.roomsEntered + 1) * 0x9E3779B1u))).Next() < .5;

        /// How long the bout plays on the scope before the door moves.
        internal const float Seconds = 2.2f;

        /// The bout room was won (MazeTriggerRoom: every other fight room, at most 3 a chapter, its two doors standing
        /// since the party walked in): the bout plays on the scope, then red opens the one door, blue shuts the other.
        internal static void RoomWon(LevelDirector level, CampaignState s) => Play(s, RedWins(s), level);

        /// The bout, and its winner's door; false when the room has no bout armed or another change waits.
        internal static bool Play(CampaignState s, bool red, LevelDirector level = null)
        {
            if (!MazeTriggerRoom.Resolve(s, red, "red")) return false;
            if (!level) level = LanWorld.Level ? LanWorld.Level : Object.FindFirstObjectByType<LevelDirector>();
            s.Layout.used.Add((red ? WonRed : WonBlue) + s.MazeCell);
            if (level && red) level.HoldMazeShift(Glass ? GlassWindow.EndingSeconds + .5f : Seconds);
            MazeTriggerRoom.Played(s, red ? "bout:red" : "bout:blue");
            Show(red);
            return true;
        }

        /// In MazeLayout.used: who won this room's bout (the party comes back, a guest joins: the winner stands there).
        const string WonRed = "boutred@", WonBlue = "boutblue@";

        /// This room has the ring behind its viewing glass (主创 12-22 15:30: 「行，照这样做」; c2a so far): the bout
        /// plays there. A room without one plays it on the scope.
        static bool Glass => GlassWindow.Here && GlassWindow.Here.Ring;

        /// The bout plays on this machine (host and guests alike, each its own): behind the glass, the camera sliding
        /// over when the glass is out of sight; else on the scope.
        internal static void Show(bool red)
        {
            if (Glass)
            {
                var level = LanWorld.Level ? LanWorld.Level : Object.FindFirstObjectByType<LevelDirector>();
                if (level) level.GlanceAt(GlassWindow.Here.CentreX, GlassWindow.EndingSeconds);
                GlassWindow.Here.Win(red);
            }
            else MazeMiniMap.Bout(red);
            Debug.Log($"[Maze] boxing ring ({(Glass ? "behind the glass" : "on the scope")}): {(red ? "red" : "blue")} wins");
        }

        /// Every machine, once a room's painting stands: a bout decided here before stays decided behind the glass.
        internal static void RoomShown()
        {
            var s = CampaignState.Current;
            if (s == null || !s.UsesMaze || s.chapter != Chapter || !Glass) return;
            if (s.Layout.used.Contains(WonRed + s.MazeCell)) GlassWindow.Here.Hold(true);
            else if (s.Layout.used.Contains(WonBlue + s.MazeCell)) GlassWindow.Here.Hold(false);
        }
    }
}
