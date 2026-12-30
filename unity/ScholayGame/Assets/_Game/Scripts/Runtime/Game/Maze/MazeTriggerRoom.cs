using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 第 2–6 章的由头 (方案第十、十一节; 主创 12-22 15:50: 「后五章只开不关」, since their maps are trees and no door can shut
    /// without cutting rooms off): a room with a trigger decides, as the party walks in, which door it will open, and that
    /// door stands shut in the wall from then (MazeShifts.Forecast, openOnly). The trigger done opens it the moment the
    /// room is clear; failed, nothing changes. A room with no door to open has no trigger: it goes to the next room
    /// that has one. 第 1 章火警 keeps its own pair (one shuts, one opens). The host (or the single player) decides; guests get the pair and the change with the voyage.
    internal static class MazeTriggerRoom
    {
        /// In MazeLayout.used: this room's trigger has ended.
        const string Done = "t@";

        static bool Host => !LanSession.Active || LanSession.IsHost;

        internal static bool Ended(CampaignState s, string cell) => s.Layout.used.Contains(Done + cell);

        /// The party's room has its pair standing and its trigger has not ended.
        internal static bool Armed(CampaignState s) => s != null && s.UsesMaze && MazeShifts.PlannedOpen(s) && !Ended(s, s.MazeCell);

        /// The party walked into a room that may hold a trigger: decide its pair. False: none here (no pair, or ended).
        internal static bool Arm(LevelDirector level)
        {
            var s = CampaignState.Current;
            if (!Host || s == null || !s.UsesMaze || s.mazeInterlude || Ended(s, s.MazeCell)) return false;
            bool changed = MazeShifts.Forecast(s, noDown: false, openOnly: true, MazeOnezi.DoorRooms(s));
            if (changed)
            {
                if (LanSession.Active) LanProgress.MazeChanged(); else s.Save();
                if (level) level.RelayMazeDoors();
            }
            bool armed = MazeShifts.PlannedOpen(s);
            Debug.Log(armed ? $"[Maze] trigger room {s.MazeCell}: done opens a door to {s.Layout.planOpen}"
                : $"[Maze] no trigger in {s.MazeCell}: no door to open");
            return armed;
        }

        /// The room's trigger ended. Done: its door opens as soon as the room is clear (at once in a clear one); `by`:
        /// what the guests play for it. Failed: nothing changes, and the door stays standing shut in the wall.
        /// False: nothing was armed here, or (done) another change waits.
        internal static bool Resolve(CampaignState s, bool done, string by = null)
        {
            if (!Host || !Armed(s)) return false;
            var l = s.Layout;
            if (done) { if (!s.MazeDecide(MazeShifts.Open + (by != null ? ":by=" + by : ""))) return false; }
            else
            {
                l.idle.Add(s.MazeCell + "|" + l.planOpen + "|open");
                l.planCell = ""; l.planOpen = ""; l.planShut = ""; l.planKind = "";
            }
            l.used.Add(Done + s.MazeCell);
            Results++;
            if (LanSession.Active) LanProgress.MazeChanged(); else s.Save();
            return true;
        }

        /// The host played something for a trigger: the guests play it too (LanProgress.NoticeMazeShift reads it).
        internal static void Played(CampaignState s, string what)
        {
            s.Layout.shown = what; s.Layout.shows++;
            if (LanSession.Active) LanProgress.MazeChanged(); else s.Save();
        }

        /// Something else changed the doors of an armed room (空白支票): its pair is decided again; without one the
        /// trigger is off.
        internal static void AfterShift(CampaignState s, LevelDirector level, bool wasArmed)
        {
            if (!wasArmed || Ended(s, s.MazeCell)) return;
            Arm(level);
        }

        /// The checks: this room's trigger may run once more.
        internal static void Rearm(CampaignState s) => s.Layout.used.Remove(Done + s.MazeCell);

        /// How many triggers ended on this machine since it started (the checks).
        internal static int Results { get; private set; }

        // ---------------------------------------------------------------- the chapters that play by themselves (第 2、6 章)
        // every other fight room the party enters for the first time, at most Most a chapter; a room without a pair
        // is passed over and the next one is tried.
        internal const int Most = 3;

        static int Count(MazeLayout l, string mark) { int n = 0; foreach (var u in l.used) if (u.StartsWith(mark, System.StringComparison.Ordinal)) n++; return n; }

        /// The pair of the party's room on data alone (the checks; the game: Arm).
        internal static bool ArmData(CampaignState s)
        {
            if (Ended(s, s.MazeCell)) return false;
            MazeShifts.Forecast(s, noDown: false, openOnly: true, MazeOnezi.DoorRooms(s));
            return MazeShifts.PlannedOpen(s);
        }

        /// Chapter 2 or 6's turn rule on data alone: true when this first-time fight room has the turn and its pair.
        internal static bool TurnRoom(CampaignState s, string mark)
        {
            var l = s.Layout;
            string here = s.MazeCell, rest = "rest@";
            if (l.used.Contains(mark + here)) return !Ended(s, here) && ArmData(s);
            if (l.used.Contains(rest + here) || Count(l, mark) >= Most) return false;
            string last = null;
            foreach (var u in l.used) if (u.StartsWith(mark, System.StringComparison.Ordinal) || u.StartsWith(rest, System.StringComparison.Ordinal)) last = u;
            if (last != null && last.StartsWith(mark, System.StringComparison.Ordinal)) { l.used.Add(rest + here); return false; }
            if (!ArmData(s)) return false;
            l.used.Add(mark + here);
            return true;
        }

        /// A first-time fight room of chapter 2 or 6 was walked into: is it this chapter's turn? `mark`: "bout@" / "sun@".
        internal static void EnterTurnRoom(LevelDirector level, string mark)
        {
            var s = CampaignState.Current;
            string before = JsonUtility.ToJson(s.Layout);
            bool armed = TurnRoom(s, mark);
            if (JsonUtility.ToJson(s.Layout) != before)
            {
                if (LanSession.Active) LanProgress.MazeChanged(); else s.Save();
                if (level) level.RelayMazeDoors();
            }
            Debug.Log(armed ? $"[Maze] {mark}{s.MazeCell}: done opens a door to {s.Layout.planOpen}"
                : $"[Maze] {mark}: not in {s.MazeCell}");
        }

        /// The room was won (LevelDirector.OpenExit): the chapters whose trigger ends with the fight.
        internal static void RoomCleared(LevelDirector level)
        {
            if (!Host || !level || !level.CampaignMode) return;
            var s = CampaignState.Current;
            if (s == null || !s.UsesMaze || !Armed(s)) return;
            if (s.chapter == MazeBout.Chapter) MazeBout.RoomWon(level, s);
            else if (MazeMind.IsChurch(s)) MazeMind.RoomWon(level, s);
        }

        /// The room was built on the host (or alone).
        internal static void RoomBuilt(LevelDirector level)
        {
            if (!Host || !level || !level.CampaignMode || LanMenu.CampPractice != null) return;
            var s = CampaignState.Current;
            if (s == null || !s.UsesMaze || s.mazeInterlude) return;
            if (s.chapter == MazeBout.Chapter && (level.MazeShiftRoom || s.Layout.used.Contains("bout@" + s.MazeCell))) EnterTurnRoom(level, "bout@");
            else if (s.chapter == MazeOnezi.Chapter) MazeOnezi.RoomBuilt(level);
            else if (MazeMind.IsChurch(s) && (level.MazeShiftRoom || s.Layout.used.Contains("sun@" + s.MazeCell))) EnterTurnRoom(level, "sun@");
        }
    }
}
