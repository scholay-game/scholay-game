using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 迷宫变化 (planning/地牢关卡与装备-2026-12-17.md 第一百五十五段, 主创 12-22 「按这版做」: the maze only shuts a door or
    /// opens a door, in the room the party stands in): what the maze of the chapter the party walks looks like now, on
    /// top of maze.json's corridors and the deal. The whole state is two lists: corridors opened that maze.json lacks and
    /// corridors of maze.json shut. It lives in the save (CampaignState.mazeLayout) and, in co-op, in the voyage the host
    /// sends, so every machine sees the same doors.
    [Serializable]
    public sealed class MazeLayout
    {
        /// Corridors as "a~b" with the two "row,col" keys in order (Pair).
        public List<string> opened = new List<string>(), shut = new List<string>();
        /// Before 12-22 (saves of older builds only; nothing makes them any more): rooms sealed for a while, and "cell=code"
        /// for a room whose type changed or a reserve cell grown into a room. Seals are dropped on loading (Fix).
        public List<MazeSeal> seals = new List<MazeSeal>();
        public List<string> types = new List<string>();
        /// The rooms the last change touched (the party's and the ones behind the doors that changed), how many changes
        /// this chapter has had, and the corridors the last one opened and shut (Pair): what every machine plays when
        /// the change comes in (the doors in the room, the scope's broadcast).
        public List<string> last = new List<string>();
        public int shifts;
        public List<string> lastOpened = new List<string>(), lastShut = new List<string>();
        /// The kind of the last change (MazeShifts.Kinds; "" none yet).
        public string lastKind = "";
        /// A change asked for in `pendingCell` that waits there until that room is clear and the whole party stands in it
        /// (CampaignState.MazeDecide): MazeShifts.Open, Close or Both, "" none. One at a time; while one waits, later ones are
        /// ignored. It never leaves its room.
        public string pending = "", pendingCell = "";
        /// 第 1 章火警: decided when the party walked into `planCell`, the rooms behind the door its alarm will open and the
        /// door it will shut (the doors show it from then on: a shutter box over one, a shut fire door in the wall).
        public string planCell = "", planOpen = "", planShut = "";
        /// How the plan is used: "both" (第 1 章火警: planShut shuts and planOpen opens) or "open" (第 2–6 章: the trigger
        /// done opens planOpen, failed nothing changes; planShut is empty).
        public string planKind = "";
        /// The door of a failed trigger stays as it stood ("cell|other|open": a shut door in the wall): doors do not come
        /// and go from nothing.
        public List<string> idle = new List<string>();
        /// What a trigger last played, for the guests to play too, whether or not a door moves for it ("bout:red",
        /// "bout:blue", "sun:light", "sun:shade"), and how many were played (a new one: the count goes up).
        public string shown = "";
        public int shows;
        public int roomsEntered;
        /// The rooms whose trigger has been used up this chapter (第 1 章: a fire alarm pulled).
        public List<string> used = new List<string>();
        /// The corridors the party walked through this chapter (Pair), drawn bright on the scope (主创 12-21: 走过的路线要看得见).
        public List<string> walked = new List<string>();

        public static string Pair(string a, string b) => string.CompareOrdinal(a, b) <= 0 ? a + "~" + b : b + "~" + a;

        internal MazeLayout Copy() => JsonUtility.FromJson<MazeLayout>(JsonUtility.ToJson(this));

        internal void Fix()
        {
            opened ??= new List<string>(); shut ??= new List<string>(); seals ??= new List<MazeSeal>();
            types ??= new List<string>(); last ??= new List<string>(); used ??= new List<string>();
            lastOpened ??= new List<string>(); lastShut ??= new List<string>(); walked ??= new List<string>();
            pending ??= ""; pendingCell ??= ""; lastKind ??= "";
            planCell ??= ""; planOpen ??= ""; planShut ??= ""; planKind ??= ""; idle ??= new List<string>(); shown ??= "";
            seals.Clear();   // 封锁 is gone (12-22): a save of an older build opens its sealed rooms
        }

        internal bool Sealed(string cell, int clearedCount)
        {
            foreach (var s in seals) if (s.cell == cell && clearedCount < s.until) return true;
            return false;
        }

        internal string TypeOf(string cell)
        {
            string pre = cell + "=";
            for (int i = types.Count - 1; i >= 0; i--) if (types[i].StartsWith(pre, StringComparison.Ordinal)) return types[i].Substring(pre.Length);
            return null;
        }

        internal void SetType(string cell, string code)
        {
            types.RemoveAll(t => t.StartsWith(cell + "=", StringComparison.Ordinal));
            types.Add(cell + "=" + code);
        }
    }

    /// Where the chapter's trigger waits, for the scope's level 3 (第一百五十五段). 第 1 章: the fire alarms not pulled yet.
    /// The other chapters' triggers come with their own redo.
    internal static class MazeTriggers
    {
        internal static List<string> Rooms(CampaignState s) =>
            s != null && s.UsesMaze && s.chapter == FireAlarmTriggers.Chapter ? FireAlarmTriggers.Unused(s) : new List<string>();
    }

    /// 封锁, before 12-22 (kept so that an older save still loads).
    [Serializable] public sealed class MazeSeal { public string cell; public int until; }

    /// The maze's one kind of change (主创 12-22, 「按这版做」: 迷宫只会关门和开门，而且就在你眼前发生): a door of the room
    /// the party stands in shuts, or the room opens one more; the corridor and the door at its other end go with it.
    /// The host (or the single player) works it out on a copy and keeps it only when the guard passes: the party's room
    /// still has a way to the boss and a door, and no room that could be walked to is cut off. Otherwise nothing
    /// changes (「宁可不变也不翻车」).
    public static class MazeShifts
    {
        public const string Open = "open", Close = "close", Both = "both";
        public static readonly string[] Kinds = { Open, Close, Both };
        public static readonly Dictionary<string, string> KindName = new()
        {
            [Open] = "开门", [Close] = "关门", [Both] = "一关一开",
        };
        static readonly (int dr, int dc)[] Step = { (-1, 0), (0, 1), (1, 0), (0, -1) };   // MazeSide order: up, right, down, left

        /// What a trigger asks for as one of Kinds (null: no such thing). The five chapters not redone yet (and the dev
        /// action) may still say it in the words of the six old kinds: those that opened a way open a door, those that
        /// shut one shut a door, the rest fall either way by the run's seed.
        internal static string Kind(CampaignState s, string what)
        {
            var parts = (what ?? "").Split(':');
            bool Has(string f) => Array.IndexOf(parts, f, 1) >= 0;
            switch (parts[0])
            {
                case Both: return Both;
                case Close: case "seal": case "retype": return Close;
                case "spawn": return Open;
                case Open: return Has("close") ? Close : Open;
                case "rotate": if (Has("cw")) return Open; if (Has("ccw")) return Close; break;
                case "reshape": break;
                default: return null;
            }
            return new MazeRng(unchecked(MazeRng.ChapterSeed(s.mazeSeed, s.chapter) ^ ((uint)(s.Layout.shifts + 1) * 0x7F4A7C15u))).Next() < .5 ? Open : Close;
        }

        /// "…:at=r,c": the room the door should open toward (空白支票: its wearer picks), or null.
        internal static string Toward(string what)
        {
            foreach (var f in (what ?? "").Split(':')) if (f.StartsWith("at=", StringComparison.Ordinal)) return f.Substring(3);
            return null;
        }

        /// "…:by=who": what asked for it, when the guests have something to play for it (黑拳台's winner), or null.
        internal static string By(string what)
        {
            foreach (var f in (what ?? "").Split(':')) if (f.StartsWith("by=", StringComparison.Ordinal)) return f.Substring(3);
            return null;
        }

        /// Change the party's room now: `what` opens a door, shuts one, or both (the fire alarm). True when something
        /// changed and is now the save's layout; false, and nothing changed, when the room has no door that can.
        public static bool TryShift(CampaignState s, string what, out string why)
        {
            if (!Plan(s, what, out var copy, out why)) return false;
            s.SetLayout(copy);
            return true;
        }

        /// `what` would change something in the party's room now (a trigger that cannot is not lit).
        internal static bool Can(CampaignState s, string what) => Plan(s, what, out _, out _);

        /// Decide now which door of the party's room a Both would open and which it would shut, and keep it for when it
        /// is asked for (第 1 章火警: 进房时就定好). `noDown`: not the door at the front of the room. Only a whole pair
        /// counts; without one nothing is kept. True when what is kept changed.
        /// `openOnly` (第 2–6 章, 主创 12-22 15:50: 后五章只开不关): the room's trigger done opens one door, failed
        /// nothing changes; only that door is decided (planShut stays empty).
        /// `toward`: only a door to one of these rooms, the first that can open (第 5 章奥内齐: his door is the back
        /// door, else the stairs).
        internal static bool Forecast(CampaignState s, bool noDown, bool openOnly = false, string[] toward = null)
        {
            var layout = s.Layout;
            string here = s.MazeCell;
            string was = layout.planCell + "|" + layout.planOpen + "|" + layout.planShut + "|" + layout.planKind;
            layout.planCell = ""; layout.planOpen = ""; layout.planShut = ""; layout.planKind = "";
            if (openOnly)
            {
                MazeLayout o = null;
                if (toward == null) Plan(s, Open, out o, out _, noDown);
                else foreach (var t in toward) if (Plan(s, Open + ":at=" + t, out o, out _, noDown)) break; else o = null;
                if (o != null)
                { layout.planCell = here; layout.planOpen = Other(o.lastOpened[0], here); layout.planKind = Open; }
            }
            else if (Plan(s, Both, out var copy, out _, noDown) && copy.lastOpened.Count == 1 && copy.lastShut.Count == 1)
            {
                layout.planCell = here; layout.planOpen = Other(copy.lastOpened[0], here); layout.planShut = Other(copy.lastShut[0], here); layout.planKind = Both;
            }
            return was != layout.planCell + "|" + layout.planOpen + "|" + layout.planShut + "|" + layout.planKind;
        }

        /// The party's room has one door decided that its trigger opens when done (第 2–6 章).
        internal static bool PlannedOpen(CampaignState s) => s.Layout.planCell == s.MazeCell && s.Layout.planOpen != "" && s.Layout.planKind == Open;

        /// The party's room has its Both decided (Forecast).
        internal static bool Planned(CampaignState s) => s.Layout.planCell == s.MazeCell && s.Layout.planOpen != "" && s.Layout.planShut != "";

        static string Other(string pair, string cell)
        {
            int i = pair.IndexOf('~');
            string a = pair.Substring(0, i), b = pair.Substring(i + 1);
            return a == cell ? b : a;
        }

        internal static bool Plan(CampaignState s, string what, out MazeLayout result, out string why, bool noDown = false)
        {
            why = ""; result = null;
            if (!s.UsesMaze || s.mazeInterlude) { why = "不在迷宫里"; return false; }
            string kind = Kind(s, what);
            if (kind == null) { why = "没有这种变化：" + what; return false; }
            var layout = s.Layout;
            string here = s.MazeCell;
            var rng = new MazeRng(unchecked(MazeRng.ChapterSeed(s.mazeSeed, s.chapter) ^ ((uint)(layout.shifts + 1) * 0x632BE5ABu)));
            var copy = layout.Copy();
            copy.Fix();
            copy.lastOpened = new List<string>(); copy.lastShut = new List<string>();
            string opened, shut;
            if (kind == Both && Planned(s))
            {   // decided when the party came in: exactly those two doors, or nothing
                opened = OpenHere(s, copy, here, layout.planOpen, rng, false);
                shut = opened != null ? CloseHere(s, copy, here, opened, rng, false, layout.planShut) : null;
                if (opened == null || shut == null) { why = "进房时定好的门变不了了"; return false; }
            }
            else if (PlannedOpen(s) && kind == Open && Toward(what) == null)
            {   // the room's trigger was done: the door that stood shut in the wall opens
                opened = OpenHere(s, copy, here, layout.planOpen, rng, false); shut = null;
                if (opened == null) { why = "进房时定好要开的门开不了了"; return false; }
            }
            else
            {
                opened = kind != Close ? OpenHere(s, copy, here, Toward(what), rng, noDown) : null;
                shut = kind != Open ? CloseHere(s, copy, here, opened, rng, noDown, null) : null;
            }
            copy.planCell = ""; copy.planOpen = ""; copy.planShut = ""; copy.planKind = "";   // this room's doors are others now
            if (opened == null && shut == null)
            {
                why = kind == Open ? "这间房没有能开的门" : kind == Close ? "这间房没有能关的门" : "这间房没有能开也没有能关的门";
                return false;
            }
            if (!Guard(s, copy, new[] { here }, out why)) return false;
            copy.shifts = layout.shifts + 1;
            copy.lastKind = opened != null && shut != null ? Both : opened != null ? Open : Close;
            copy.last = new List<string> { here };
            if (opened != null) { copy.last.Add(opened); copy.lastOpened.Add(MazeLayout.Pair(here, opened)); }
            if (shut != null) { copy.last.Add(shut); copy.lastShut.Add(MazeLayout.Pair(here, shut)); }
            copy.pending = ""; copy.pendingCell = "";
            result = copy;
            why = KindName[copy.lastKind] + "：" + (shut != null ? $"关 {here}~{shut}" : "") + (opened != null && shut != null ? "，" : "") + (opened != null ? $"开 {here}~{opened}" : "");
            return true;
        }

        /// On the map as dealt (no change counted, so every machine and every moment of the run agree): `cell` can be
        /// walked to from the entry and has a neighbouring room with no corridor between them — a door could open there.
        internal static bool OpenableAsDealt(CampaignState s, string cell)
        {
            var L = new MazeLayout(); L.Fix();
            if (!MazeDeal.Distances(s.MazeAdjacency(L), s.MazeEntry).ContainsKey(cell)) return false;
            var rooms = s.MazeRoomCells(L);
            var (r, c) = MazeDeal.Parse(cell);
            foreach (var (dr, dc) in Step)
            {
                var b = MazeDeal.Key(r + dr, c + dc);
                if (rooms.Contains(b) && !s.MazeCorridorOpen(L, cell, b)) return true;
            }
            return false;
        }

        /// One more door for `here`: toward a neighbouring room with no corridor between them. The one that shortens the
        /// way to the boss most; none does: one into a room the party has not been in; else any. Null: no such side.
        /// `toward`: only that room (the cheque's pick).
        static string OpenHere(CampaignState s, MazeLayout L, string here, string toward, MazeRng rng, bool noDown)
        {
            var rooms = s.MazeRoomCells(L);
            var (r, c) = MazeDeal.Parse(here);
            var cands = new List<string>();
            foreach (var (dr, dc) in Step)
            {
                var b = MazeDeal.Key(r + dr, c + dc);
                if (rooms.Contains(b) && !s.MazeCorridorOpen(L, here, b)) cands.Add(b);
            }
            if (toward != null) cands.RemoveAll(b => b != toward);
            if (noDown) cands.RemoveAll(b => MazeDeal.Parse(b).Item1 > r);
            if (cands.Count == 0) return null;
            string boss = s.Dealt.boss;
            var adj = s.MazeAdjacency(L);
            int now = !string.IsNullOrEmpty(boss) && MazeDeal.Distances(adj, here).TryGetValue(boss, out var d0) ? d0 : int.MaxValue;
            int best = now;
            var shorter = new List<string>();
            foreach (var b in cands)
            {
                if (string.IsNullOrEmpty(boss) || !MazeDeal.Distances(adj, b).TryGetValue(boss, out var d)) continue;
                if (d + 1 < best) { best = d + 1; shorter.Clear(); }
                if (d + 1 == best && best < now) shorter.Add(b);
            }
            var fresh = cands.FindAll(b => !s.mazeCleared.Contains(b));
            var from = shorter.Count > 0 ? shorter : fresh.Count > 0 ? fresh : cands;
            string to = from[Math.Min(from.Count - 1, (int)(rng.Next() * from.Count))];
            SetCorridor(s, L, here, to, true);
            return to;
        }

        /// One door of `here` shut (never the one just opened): first the one on the shortest way to the boss, so that
        /// the party has to go round; then the others. A door only shuts when the guard still passes and every room
        /// that could be walked to still can (a player who ignores all this only walks a few rooms more). Null: none can.
        static string CloseHere(CampaignState s, MazeLayout L, string here, string keep, MazeRng rng, bool noDown, string only)
        {
            var doors = new List<string>();
            int row = MazeDeal.Parse(here).Item1;
            foreach (var d in s.MazeDoorsIn(L, here))
                if (d.to != keep && (only == null || d.to == only) && !(noDown && MazeDeal.Parse(d.to).Item1 > row)) doors.Add(d.to);
            if (doors.Count == 0) return null;
            // the other doors in the seed's order, the one toward the boss in front
            for (int i = doors.Count - 1; i > 0; i--) { int j = (int)(rng.Next() * (i + 1)) % (i + 1); (doors[i], doors[j]) = (doors[j], doors[i]); }
            string toBoss = FirstStep(s.MazeAdjacency(L), here, s.Dealt.boss);
            if (toBoss != null && doors.Remove(toBoss)) doors.Insert(0, toBoss);
            var before = MazeDeal.Distances(s.MazeAdjacency(L), here);
            foreach (var to in doors)
            {
                SetCorridor(s, L, here, to, false);
                var after = MazeDeal.Distances(s.MazeAdjacency(L), here);
                if (after.Count == before.Count && Guard(s, L, new[] { here }, out _)) return to;
                SetCorridor(s, L, here, to, true);
            }
            return null;
        }

        /// The neighbour of `from` the shortest way to `to` goes through (null: no way, or already there).
        static string FirstStep(Dictionary<string, List<string>> adj, string from, string to)
        {
            if (string.IsNullOrEmpty(to) || from == to) return null;
            var back = MazeDeal.Distances(adj, to);   // doors come in pairs, so the distances read the same both ways
            if (!back.TryGetValue(from, out var d) || !adj.TryGetValue(from, out var next)) return null;
            foreach (var n in next) if (back.TryGetValue(n, out var dn) && dn == d - 1) return n;
            return null;
        }

        static void SetCorridor(CampaignState s, MazeLayout L, string a, string b, bool open)
        {
            string key = MazeLayout.Pair(a, b);
            bool inDesign = s.MazeDesignCorridor(a, b);
            L.opened.Remove(key); L.shut.Remove(key);
            if (open && !inDesign) L.opened.Add(key);
            if (!open && inDesign) L.shut.Add(key);
        }

        // ---------------------------------------------------------------- the guard

        /// The checks every change goes through (7.6 「每次变换都走同一套保护」): the party's room reaches the boss and has a
        /// door, the party can still walk to a room it has opened, and every door leads into the room on its side.
        public static bool Guard(CampaignState s, MazeLayout L, ICollection<string> occupied, out string why)
        {
            why = "";
            var rooms = s.MazeRoomCells(L);
            var reach = MazeDeal.Distances(s.MazeAdjacency(L), s.MazeCell);
            string boss = s.Dealt.boss;
            if (!string.IsNullOrEmpty(boss) && boss != s.MazeCell && !reach.ContainsKey(boss)) { why = "全队所在的房间到不了领主房"; return false; }
            if (s.MazeDoorsIn(L, s.MazeCell).Count == 0) { why = "全队所在的房间没有门了"; return false; }
            if (s.mazeCleared.Count > 0 && !s.mazeCleared.Exists(c => c != s.MazeCell && reach.ContainsKey(c)) && !s.mazeCleared.Contains(s.MazeCell))
            { why = "全队走不到任何一间已经打开的房间"; return false; }
            foreach (var cell in rooms)
                foreach (var d in s.MazeDoorsIn(L, cell, throughSeals: true))
                {
                    if (!rooms.Contains(d.to)) { why = $"{cell} 的{CampaignState.SideName[(int)d.side]}门外不是房间"; return false; }
                    var (r, c) = MazeDeal.Parse(cell); var (r2, c2) = MazeDeal.Parse(d.to);
                    if (Math.Abs(r - r2) + Math.Abs(c - c2) != 1) { why = $"{cell} 的门对不上 {d.to}"; return false; }
                }
            foreach (var g in MazeDeal.Cells(s.MazeDesign.grid, "?"))
            {
                if (L.TypeOf(g) == null) continue;
                var sockets = s.MazeSockets(g, rooms);
                foreach (var d in s.MazeDoorsIn(L, g, throughSeals: true))
                    if (!sockets.Contains(d.to)) { why = $"预留格 {g} 的门位对不上（{d.to}）"; return false; }
            }
            return true;
        }
    }
}
