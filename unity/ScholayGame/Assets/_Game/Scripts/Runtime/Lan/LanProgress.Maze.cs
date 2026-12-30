namespace ScholayGame
{
    public static partial class LanProgress
    {
        /// 迷宫变化: the host changed the maze, or a trigger asked for a change of the room; one checkpoint, and every guest
        /// gets the new doors with the snapshot (and plays the change: NoticeMazeShift).
        internal static bool MazeChanged() => LanSession.IsHost && Commit();

        /// The host pays every online hero `funds` 经费 (the Turing test's right answer).
        internal static void PayEveryone(int funds)
        {
            if (!LanSession.IsHost || active == null) return;
            foreach (var m in Roster) if (Online(m) && m.run != null) m.run.AddCurrency(funds);
            dirty = true;
        }

        /// A guest's snapshot brought a change the host made: play its broadcast on this machine's scope.
        static void NoticeMazeShift(int shiftsBefore, int chapterBefore)
        {
            var s = Campaign;
            if (s == null || !s.UsesMaze || s.chapter != chapterBefore) { seenUsed = s?.mazeLayout?.used?.Count ?? 0; return; }
            if (s.Layout.shifts > shiftsBefore)
            {   // the doors of the room this machine shows shut and open where they stand, then its scope rises
                var level = LanWorld.Level;
                if (level) level.ShowMazeShift(); else MazeMiniMap.Broadcast(s);
            }
            // 第 1 章: the host decided which doors this room's alarm will move: they stand ready here too
            string plan = s.Layout.planCell + "|" + s.Layout.planOpen + "|" + s.Layout.planShut + "|" + string.Join(";", s.Layout.idle);
            if (plan != seenPlan && s.Layout.shifts == shiftsBefore && LanWorld.Level) LanWorld.Level.RelayMazeDoors();
            seenPlan = plan;
            // 第 1 章: a fire alarm was pulled on the host: its bell rings here too
            if (s.chapter == FireAlarmTriggers.Chapter && s.Layout.used.Count > seenUsed) GameAudio.Play(GameAudio.Cue.FireBell);
            seenUsed = s.Layout.used.Count;
            // 黑拳台: what the bout asks for plays the bout here too (in chapter 2 only the bout asks mid-fight)
            string pending = s.Layout.pending;
            if (s.Layout.shows != seenShows)
            {   // what the host played for a trigger (a door may or may not move for it)
                if (s.Layout.shown.StartsWith("bout:", System.StringComparison.Ordinal)) MazeBout.Show(s.Layout.shown == "bout:red");
                else if (s.Layout.shown.StartsWith("sun:", System.StringComparison.Ordinal)) MazeMind.ShowSun(s);
                else if (s.Layout.shown.StartsWith("onezi:", System.StringComparison.Ordinal)) MazeOnezi.Show(LanWorld.Level, s.Layout.shown);
            }
            seenShows = s.Layout.shows;
            seenPending = pending;
        }

        static string seenPending = "", seenPlan = "";
        static int seenUsed, seenShows;
    }
}
