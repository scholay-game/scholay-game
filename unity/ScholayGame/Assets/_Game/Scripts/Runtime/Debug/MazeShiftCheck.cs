#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    /// 迷宫变化 on data only (planning 第一百五十五段: 迷宫只会关门和开门，就在这间房): for 100 seeds a chapter the party
    /// walks the maze room by room, and in each room a change is tried, opening, shutting and both in turn. Checks:
    /// 1. the same seed and the same walk give the same layout, change for change;
    /// 2. a change only touches the room the party stands in: one door more (open), one fewer (shut), or one of each
    ///    (both; one of the two when only one can), and no other room's doors but the one at the corridor's other end;
    /// 3. every change kept passes the guard: the boss can be reached, the room keeps a door, doors come in pairs;
    /// 4. no room that could be walked to before is cut off;
    /// 5. a change that cannot be made leaves the layout exactly as it was, and says why;
    /// 6. a door shut stays shut and a door opened stays open until another change of that room;
    /// 7. every kind changes something somewhere; the old kinds' words still ask for one of the three;
    /// 8. chapter 1's fire alarms: at most three rooms a run, the same on a second look, each a fight room of the maze;
    ///    one that is used is no longer among the waiting ones.
    /// Run: tools/unity exec ScholayGame.MazeShiftCheck.Run   (prints STATUS OK / STATUS FAILED)
    public static class MazeShiftCheck
    {
        public static string Report { get; private set; } = "";
        static int alarmRooms, alarmPlanned;
        static readonly Dictionary<string, int> Why = new();

        public static void Run()
        {
            var sb = new StringBuilder();
            int fails = 0;
            alarmRooms = alarmPlanned = 0;
            void Fail(string s) { if (fails++ < 40) sb.AppendLine("FAIL " + s); }
            var kindsDone = new Dictionary<string, int>();
            var kindsTried = new Dictionary<string, int>();
            foreach (var k in MazeShifts.Kinds) { kindsDone[k] = 0; kindsTried[k] = 0; }
            DesignData.Reload();   // design.json may have been exported since the editor loaded it
            var design = DesignData.Current;
            foreach (var ch in design.maze.chapters)
            {
                int done = 0, tried = 0, rooms = 0;
                for (uint i = 1; i <= 100; i++)
                {
                    uint seed = i * 2654435761u | 1u;
                    string a = Walk(ch.chapter, seed, true, Fail, kindsDone, kindsTried, ref done, ref tried, ref rooms);
                    string b = Walk(ch.chapter, seed, false, null, null, null, ref done, ref tried, ref rooms);
                    if (a != b) Fail($"ch{ch.chapter} seed {seed}: the same walk gave another layout the second time");
                    if (ch.chapter == FireAlarmTriggers.Chapter) Alarms(seed, Fail);
                }
                sb.AppendLine($"ch{ch.chapter}: {done}/{tried} changes kept over 100 runs, {rooms} rooms walked");
            }
            // 方案第十一节第 3 条: 每章的由头要真能发生. Two walks a seed: straight to the boss, and through every room first.
            sb.AppendLine("  triggers that happen, per run (100 runs a chapter): straight to the boss / every room first");
            sb.AppendLine("  (第 1 章: one door shuts and one opens; 第 2–6 章: chances for a door to open, 主创 12-22 只开不关)");
            foreach (var ch in design.maze.chapters)
            {
                var line = new StringBuilder($"  ch{ch.chapter}:");
                foreach (bool all in new[] { false, true })
                {
                    int sum = 0, none = 0;
                    for (uint i = 1; i <= 100; i++)
                    {
                        int n = Triggers(ch.chapter, i * 2654435761u | 1u, all, Fail);
                        sum += n; if (n == 0) none++;
                    }
                    line.Append($" {(all ? "every room" : "straight")} {sum / 100f:0.00} a run, {none} runs with none;");
                    // 总台 12-22: 走遍全图每局不低于 1 次、落空不超过一成; straight to the boss is reported, not required
                    if (all && (none > 10 || sum < 100)) Fail($"ch{ch.chapter} (every room first): {sum / 100f:0.00} a run, {none} of 100 runs have no trigger");
                }
                // as dealt: rooms the party can walk to where a door could open, by kind (how many runs have none)
                int noFight = 0, noFun = 0, noHard = 0, fightSum = 0;
                for (uint i = 1; i <= 100; i++)
                {
                    var d = new CampaignState { chapter = ch.chapter, mazeSeed = i * 2654435761u | 1u };
                    d.mazeCell = d.MazeEntry;
                    int f = 0, u = 0, h = 0;
                    foreach (var c in d.MazeRoomCells())
                    {
                        if (c == d.Dealt.boss || !MazeShifts.OpenableAsDealt(d, c)) continue;
                        string code = d.MazeCode(c);
                        if (code is "入" or "战" or "挑") f++;
                        if (code == "趣") u++;
                        if (code == "挑") h++;
                    }
                    fightSum += f; if (f == 0) noFight++; if (u == 0) noFun++; if (h == 0) noHard++;
                }
                line.Append($" as dealt: {fightSum / 100f:0.0} fight rooms a run where a door could open; runs with no such fight room {noFight}, challenge room {noHard}, fun room {noFun}");
                sb.AppendLine(line.ToString());
            }
            // a side door that a fight room's trigger could open stands shut in the wall first: rooms whose painted end has no such picture
            var bare = new SortedDictionary<string, int>();
            foreach (var ch in design.maze.chapters)
                for (uint i = 1; i <= 100; i++)
                {
                    var d = new CampaignState { chapter = ch.chapter, mazeSeed = i * 2654435761u | 1u };
                    d.mazeCell = d.MazeEntry;
                    var rooms = d.MazeRoomCells();
                    foreach (var c in rooms)
                    {
                        if (c == d.Dealt.boss || !(d.MazeCode(c) is "入" or "战" or "挑")) continue;
                        var (r, col) = MazeDeal.Parse(c);
                        string art = d.MazeNodeAt(c).room;
                        foreach (var (side, dc) in new[] { (CampaignState.MazeSide.Left, -1), (CampaignState.MazeSide.Right, 1) })
                        {
                            string to = MazeDeal.Key(r, col + dc);
                            if (!rooms.Contains(to) || d.MazeDoors(c).Exists(x => x.to == to)) continue;
                            SideWay.For(art);
                            if (DoorPaint.HasShut(art, side)) continue;
                            string what = $"ch{ch.chapter} {art} {side}";
                            bare[what] = bare.TryGetValue(what, out int n) ? n + 1 : 1;
                        }
                    }
                }
            foreach (var (what, n) in bare) sb.AppendLine($"  no picture of the side door shut (the door comes out of the plain wall): {what}, {n} rooms in 100 runs");
            foreach (var (k, n) in Why) sb.AppendLine($"  why not: {k}: {n}");
            Why.Clear();
            sb.AppendLine($"  fire alarms: {alarmPlanned}/{alarmRooms} rooms have a door to shut and one to open when walked into first");
            if (alarmPlanned * 2 < alarmRooms) Fail("fewer than half the fire alarm rooms can change");
            foreach (var k in MazeShifts.Kinds)
            {
                sb.AppendLine($"  {MazeShifts.KindName[k]} ({k}): {kindsDone[k]}/{kindsTried[k]}");
                if (kindsDone[k] == 0) Fail($"{k} never changed anything");
            }
            // the words of the six old kinds (the chapters not redone yet, the dev action)
            var any = new CampaignState { chapter = 1, mazeSeed = 12345u };
            foreach (var (what, want) in new[] { ("open", "open"), ("open:open", "open"), ("open:close:vertical", "close"), ("seal:near", "close"),
                         ("spawn", "open"), ("retype", "close"), ("rotate:cw", "open"), ("rotate:ccw", "close"), ("close", "close"), ("both", "both"), ("open:at=0,1", "open") })
                if (MazeShifts.Kind(any, what) != want) Fail($"'{what}' asks for {MazeShifts.Kind(any, what) ?? "nothing"}, not {want}");
            foreach (var what in new[] { "rotate", "reshape" })
                if (System.Array.IndexOf(MazeShifts.Kinds, MazeShifts.Kind(any, what)) < 0) Fail($"'{what}' asks for nothing");
            if (MazeShifts.Kind(any, "nonsense") != null || MazeShifts.TryShift(any, "nonsense", out _)) Fail("a change that does not exist was taken");
            sb.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Report = sb.ToString();
            Debug.Log("[MazeShiftCheck]\n" + Report);
        }

        /// One run of a chapter; returns every layout it went through, as text. `check` false: only replay (no counting).
        static string Walk(int chapter, uint seed, bool check, System.Action<string> fail, Dictionary<string, int> kindsDone,
                           Dictionary<string, int> kindsTried, ref int done, ref int tried, ref int walked)
        {
            var s = new CampaignState { chapter = chapter, mazeSeed = seed };
            s.mazeCell = s.MazeEntry;
            var trace = new StringBuilder();
            var rng = new MazeRng(seed ^ 0xA5A5A5A5u);
            string boss = s.Dealt.boss;
            for (int step = 0; step < 14 && s.MazeCell != boss; step++)
            {
                string here = s.MazeCell;
                string what = MazeShifts.Kinds[(step + (int)(seed % 3)) % MazeShifts.Kinds.Length];
                if (!s.mazeCleared.Contains(here)) s.mazeCleared.Add(here);   // a change comes when the room is clear
                var doorsBefore = AllDoors(s);
                var reachBefore = MazeDeal.Distances(s.MazeAdjacency(), here);
                string layoutBefore = JsonUtility.ToJson(s.Layout);
                bool can = MazeShifts.Can(s, what);
                bool ok = MazeShifts.TryShift(s, what, out var why);
                trace.Append(step).Append(':').Append(ok).Append(JsonUtility.ToJson(s.Layout)).Append('\n');
                if (check)
                {
                    tried++; kindsTried[what]++;
                    if (ok) { done++; kindsDone[what]++; }
                    string tag = $"ch{chapter} seed {seed} step {step} {what} in {here}";
                    if (can != ok) fail($"{tag}: could change {can}, changed {ok}");
                    if (!ok)
                    {
                        if (JsonUtility.ToJson(s.Layout) != layoutBefore) fail($"{tag}: nothing changed ({why}), yet the layout is another");
                        if (string.IsNullOrEmpty(why)) fail($"{tag}: nothing changed and no reason given");
                    }
                    else
                    {
                        var L = s.Layout;
                        if (!MazeShifts.Guard(s, L, new[] { here }, out var g)) fail($"{tag}: kept a change the guard refuses: {g}");
                        int opened = L.lastOpened.Count, shut = L.lastShut.Count;
                        bool right = what == MazeShifts.Open ? opened == 1 && shut == 0 : what == MazeShifts.Close ? opened == 0 && shut == 1 : opened <= 1 && shut <= 1 && opened + shut >= 1;
                        if (!right) fail($"{tag}: opened {opened}, shut {shut}");
                        if (L.lastKind != (opened == 1 && shut == 1 ? MazeShifts.Both : opened == 1 ? MazeShifts.Open : MazeShifts.Close)) fail($"{tag}: says it was '{L.lastKind}'");
                        var doorsAfter = AllDoors(s);
                        var touched = new HashSet<string> { here };
                        foreach (var pair in L.lastOpened) { if (!pair.Contains(here)) fail($"{tag}: opened {pair}, not a door of this room"); touched.UnionWith(pair.Split('~')); }
                        foreach (var pair in L.lastShut) { if (!pair.Contains(here)) fail($"{tag}: shut {pair}, not a door of this room"); touched.UnionWith(pair.Split('~')); }
                        foreach (var (cell, doors) in doorsAfter)
                            if (!touched.Contains(cell) && doorsBefore[cell] != doors) fail($"{tag}: {cell}, another room, changed its doors ({doorsBefore[cell]} → {doors})");
                        int was = s.MazeDoorsIn(JsonUtility.FromJson<MazeLayout>(layoutBefore), here).Count, now = s.MazeDoors(here).Count;
                        if (now != was + opened - shut) fail($"{tag}: {was} doors before, {now} after");
                        foreach (var pair in L.lastOpened) if (!Open(s, pair)) fail($"{tag}: {pair} was opened and is not open");
                        foreach (var pair in L.lastShut) if (Open(s, pair)) fail($"{tag}: {pair} was shut and is open");
                        var reachAfter = MazeDeal.Distances(s.MazeAdjacency(), here);
                        foreach (var cell in reachBefore.Keys) if (!reachAfter.ContainsKey(cell)) fail($"{tag}: {cell} could be walked to before and is cut off now");
                        if (!string.IsNullOrEmpty(boss) && !reachAfter.ContainsKey(boss)) fail($"{tag}: the boss room cannot be reached");
                        if (L.pending != "" || L.pendingCell != "") fail($"{tag}: something still waits after the change");
                    }
                    foreach (var cell in s.MazeRoomCells())
                        foreach (var d in s.MazeDoors(cell))
                            if (!s.MazeDoors(d.to).Exists(x => x.to == cell)) fail($"{tag}: {cell} has a door to {d.to} but not back");
                    // what earlier changes did stands until this room changed it back
                    foreach (var pair in s.Layout.opened) if (!Open(s, pair)) fail($"{tag}: {pair} is listed opened and is not");
                    foreach (var pair in s.Layout.shut) if (Open(s, pair)) fail($"{tag}: {pair} is listed shut and is open");
                }
                // walk on: a door chosen by the run's own dice (the boss room ends it)
                var doors2 = s.MazeDoors(s.MazeCell);
                if (doors2.Count == 0) { if (check) fail($"ch{chapter} seed {seed} step {step}: the party's room has no door"); break; }
                var pick = doors2[(int)(rng.Next() * doors2.Count) % doors2.Count];
                s.mazeCell = pick.to;
                s.Layout.roomsEntered++;
                if (check) walked++;
            }
            return trace.ToString();
        }

        /// How many of the chapter's triggers move a door in one run: the party walks `all` ? every room it can reach,
        /// nearest first, then the boss : the shortest way to the boss. Each room is walked into (its pair is decided as
        /// the game does), won, and its trigger ends by the run's seed.
        static int Triggers(int chapter, uint seed, bool all, System.Action<string> fail)
        {
            var s = new CampaignState { chapter = chapter, mazeSeed = seed };
            s.mazeCell = s.MazeEntry;
            string boss = s.Dealt.boss;
            var rng = new MazeRng(seed ^ 0x51ED270Bu);
            int happened = 0, fights = 0;
            var alarms = chapter == FireAlarmTriggers.Chapter ? FireAlarmTriggers.Cells(s) : null;
            string turing = chapter == MazeTuring.Chapter ? MazeTuring.Cell(s) : null;
            for (int step = 0; step < 60; step++)
            {
                string here = s.MazeCell;
                bool first = !s.mazeCleared.Contains(here);
                string code = s.MazeCode(here);
                bool fight = first && code is "入" or "战" or "挑";
                if (fight) fights++;
                string tag = $"triggers ch{chapter} seed {seed} in {here}";
                if (first && here != boss)
                {
                    bool armed = false, both = false;
                    if (alarms != null) { if (alarms.Contains(here)) { MazeShifts.Forecast(s, FireAlarmTriggers.NoDown); armed = both = MazeShifts.Planned(s); } }
                    else if (chapter == MazeBout.Chapter || chapter == MazeMind.Church) { if (fight) armed = MazeTriggerRoom.TurnRoom(s, chapter == MazeBout.Chapter ? "bout@" : "sun@"); }
                    else if (chapter == MazeFlood.Chapter) { if (code == "挑") armed = MazeTriggerRoom.ArmData(s); }
                    else if (chapter == MazeTuring.Chapter) { if (here == turing) armed = MazeTriggerRoom.ArmData(s); }
                    else if (chapter == MazeOnezi.Chapter) { if (fight) armed = MazeOnezi.TakeRoom(s); }
                    if (!armed && !both && fight)
                    {
                        string k = $"ch{chapter} fight room without a trigger, a door could open there: {(MazeShifts.Plan(s, MazeShifts.Open, out _, out _, false) ? "yes" : "no")}";
                        Why[k] = Why.TryGetValue(k, out var n0) ? n0 + 1 : 1;
                    }
                    s.mazeCleared.Add(here);
                    if (armed && both)
                    {
                        string open = s.Layout.planOpen, shut = s.Layout.planShut;
                        if (!MazeShifts.TryShift(s, MazeShifts.Both, out var why)) fail($"{tag}: its pair stood ready ({shut} / {open}) but nothing happened: {why}");
                        else
                        {
                            happened++;
                            var L = s.Layout;
                            if (L.lastOpened.Count != 1 || L.lastOpened[0] != MazeLayout.Pair(here, open)) fail($"{tag}: should open {open}, opened {string.Join(" ", L.lastOpened)}");
                            if (L.lastShut.Count != 1 || L.lastShut[0] != MazeLayout.Pair(here, shut)) fail($"{tag}: should shut {shut}, shut {string.Join(" ", L.lastShut)}");
                        }
                    }
                    else if (armed)
                    {   // a chance: done (half the time here) its door opens, failed nothing changes and the door stays standing
                        happened++;
                        string open = s.Layout.planOpen;
                        if (s.Layout.planShut != "") fail($"{tag}: a door to shut ({s.Layout.planShut}) was decided in a chapter that only opens");
                        int doors = s.MazeDoors(here).Count;
                        if (rng.Next() < .5)
                        {
                            if (!MazeShifts.TryShift(s, MazeShifts.Open, out var why)) fail($"{tag}: the door to {open} stood ready but did not open: {why}");
                            else if (s.Layout.lastOpened.Count != 1 || s.Layout.lastOpened[0] != MazeLayout.Pair(here, open) || s.Layout.lastShut.Count != 0)
                                fail($"{tag}: should open {open} alone; opened {string.Join(" ", s.Layout.lastOpened)}, shut {string.Join(" ", s.Layout.lastShut)}");
                        }
                        else
                        {
                            s.Layout.idle.Add(here + "|" + open + "|open");
                            s.Layout.planCell = ""; s.Layout.planOpen = ""; s.Layout.planShut = ""; s.Layout.planKind = "";
                            if (s.MazeDoors(here).Count != doors) fail($"{tag}: the trigger failed and the room's doors changed");
                        }
                        s.Layout.used.Add("t@" + here);
                    }
                }
                else if (first) s.mazeCleared.Add(here);
                if (here == boss) break;
                // on: the nearest room not walked yet (every room first; never through the boss's room, which ends the
                // chapter), else toward the boss
                var adj = s.MazeAdjacency();
                var round = new Dictionary<string, List<string>>();
                foreach (var (cell, list) in adj) if (cell != boss) round[cell] = list.FindAll(x => x != boss);
                string to = null; int best = int.MaxValue;
                if (all)
                    foreach (var (cell, d) in MazeDeal.Distances(round, here))
                        if (!s.mazeCleared.Contains(cell) && (d < best || (d == best && string.CompareOrdinal(cell, to) < 0))) { best = d; to = cell; }
                var way = to != null ? round : adj;
                to ??= boss;
                var back = MazeDeal.Distances(way, to);
                if (string.IsNullOrEmpty(to) || !back.ContainsKey(here)) { fail($"{tag}: nowhere to walk on"); break; }
                // one step along the shortest way there
                string next = null;
                foreach (var n in way[here]) if (back.TryGetValue(n, out var dn) && dn == back[here] - 1 && (next == null || string.CompareOrdinal(n, next) < 0)) next = n;
                if (next == null) { fail($"{tag}: no step toward {to}"); break; }
                s.mazeCell = next;
                s.Layout.roomsEntered++;
            }
            return happened;
        }

        /// Chapter 1's fire alarms for a seed.
        static void Alarms(uint seed, System.Action<string> fail)
        {
            var s = new CampaignState { chapter = FireAlarmTriggers.Chapter, mazeSeed = seed };
            s.mazeCell = s.MazeEntry;
            var cells = FireAlarmTriggers.Cells(s);
            string tag = $"fire alarms, seed {seed}";
            if (cells.Count == 0 || cells.Count > FireAlarmTriggers.PerChapter) fail($"{tag}: {cells.Count} rooms have one");
            if (string.Join(" ", FireAlarmTriggers.Cells(s)) != string.Join(" ", cells)) fail($"{tag}: another set of rooms on a second look");
            if (new HashSet<string>(cells).Count != cells.Count) fail($"{tag}: a room has two");
            foreach (var c in cells)
                if (!(s.MazeCode(c) is "入" or "战" or "挑" or "趣")) fail($"{tag}: {c} is a 「{s.MazeCode(c)}」 room");
            if (string.Join(" ", MazeTriggers.Rooms(s)) != string.Join(" ", cells)) fail($"{tag}: the scope marks other rooms than the alarms'");
            for (int i = 0; i < cells.Count; i++)
            {
                s.Layout.used.Add(cells[i]);
                var left = FireAlarmTriggers.Unused(s);
                if (left.Count != cells.Count - i - 1 || left.Contains(cells[i])) fail($"{tag}: after {i + 1} pulled, {left.Count} still wait");
            }
            // walking into one decides which door it shuts and which it opens (neither at the front of the room); pulled,
            // exactly those two change
            int planned = 0;
            foreach (var c in cells)
            {
                var t = new CampaignState { chapter = FireAlarmTriggers.Chapter, mazeSeed = seed };
                t.mazeCell = c;
                t.mazeCleared.Add(c);
                MazeShifts.Forecast(t, FireAlarmTriggers.NoDown);
                if (!MazeShifts.Planned(t)) { if (t.Layout.planCell != "" || t.Layout.planOpen != "" || t.Layout.planShut != "") fail($"{tag}: {c} keeps half a plan"); continue; }
                planned++;
                string open = t.Layout.planOpen, shut = t.Layout.planShut;
                int row = MazeDeal.Parse(c).Item1;
                if (FireAlarmTriggers.NoDown && (MazeDeal.Parse(open).Item1 > row || MazeDeal.Parse(shut).Item1 > row) ) fail($"{tag}: {c} plans the door at the front of the room ({shut} shut, {open} opened)");
                if (!MazeShifts.Can(t, FireAlarmTriggers.Alarm)) { fail($"{tag}: {c} planned {shut} / {open} but cannot change"); continue; }
                MazeShifts.TryShift(t, FireAlarmTriggers.Alarm, out _);
                if (t.Layout.lastOpened.Count != 1 || t.Layout.lastShut.Count != 1 || t.Layout.lastOpened[0] != MazeLayout.Pair(c, open) || t.Layout.lastShut[0] != MazeLayout.Pair(c, shut))
                    fail($"{tag}: {c} planned shut {shut} open {open}, changed shut {string.Join(" ", t.Layout.lastShut)} open {string.Join(" ", t.Layout.lastOpened)}");
                if (t.Layout.planCell != "") fail($"{tag}: {c} keeps its plan after the change");
            }
            alarmRooms += cells.Count; alarmPlanned += planned;
            // the maze changing does not move them
            s.Layout.used.Clear();
            s.mazeCleared.Add(s.MazeCell);
            for (int i = 0; i < 3; i++) MazeShifts.TryShift(s, MazeShifts.Both, out _);
            if (string.Join(" ", FireAlarmTriggers.Cells(s)) != string.Join(" ", cells)) fail($"{tag}: the alarms moved when the maze changed");
        }

        static bool Open(CampaignState s, string pair)
        {
            int i = pair.IndexOf('~');
            return s.MazeCorridorOpen(s.Layout, pair.Substring(0, i), pair.Substring(i + 1));
        }

        static Dictionary<string, string> AllDoors(CampaignState s)
        {
            var all = new Dictionary<string, string>();
            foreach (var cell in s.MazeRoomCells())
            {
                var list = new List<string>();
                foreach (var d in s.MazeDoors(cell)) list.Add(d.side + ">" + d.to);
                list.Sort();
                all[cell] = string.Join(",", list);
            }
            return all;
        }
    }
}
#endif
