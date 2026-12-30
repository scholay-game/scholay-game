using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The dungeon redesign's first phase (planning/地牢关卡与装备-2026-12-17.md §九 「1 迷宫骨架」): in single-player each
    /// chapter is a maze from planning/design/maze.json (exported to Resources/Design/design.json). A run draws one seed;
    /// each chapter's rooms and boss come from it (MazeDeal, the same deal the design desk shows for that seed). The party
    /// drops into the entry room in the middle, and every cleared room opens its doors (up, right, down, left) to its
    /// neighbours; rooms already cleared can be walked back into. Only rooms next to a cleared one show (minesweeper-style).
    /// The boss room leads on to the chapter's interlude, then the next chapter's maze. Falling sends the run back to
    /// chapter 1 with a new seed; the playthrough stays. Co-op (phase 2, 「联机进迷宫」) walks the same maze: the seed is part
    /// of the voyage the host sends, so every machine deals the same rooms; the party moves together by a door vote.
    public partial class CampaignState
    {
        public uint mazeSeed;                                   // this run's seed; 0 = not drawn yet
        public string mazeCell = "";                            // the room the party is in
        public List<string> mazeCleared = new List<string>();   // rooms of this chapter already cleared
        public int mazeEnteredBy = -1;                          // the side of mazeCell the party came in by (MazeSide), -1 = dropped in
        public bool mazeInterlude;                              // the boss is down: the chapter's interlude room
        public MazeLayout mazeLayout = new MazeLayout();        // 迷宫变换: this chapter's doors and types as changed (MazeLayout)
        public List<MazeBottles> mazeBottles = new List<MazeBottles>();   // 补给房: who drank which bottle, by room (this chapter)
        public List<MazeFloorGear> mazeFloorGear = new List<MazeFloorGear>();   // gear left on a room's floor (this chapter; LevelDirector.KeepFloorGear)

        [NonSerialized] MazeDealt dealt;
        [NonSerialized] int dealtChapter = -1;
        [NonSerialized] uint dealtSeed;
        [NonSerialized] MazeLayout dealtLayout;
        [NonSerialized] int dealtShifts = -1;

        /// 补给房: the bottles drunk in `cell` so far this chapter (pale, middling, dark: a bit per seat); null: none yet.
        /// The room keeps them when the party walks out and back in (no fresh bottles, none lost).
        internal int[] BottlesDrank(string cell)
        {
            if (mazeBottles != null)
                foreach (var b in mazeBottles)
                    if (b != null && b.cell == cell && b.drank != null && b.drank.Length == 3) return b.drank;
            return null;
        }

        /// Leaving `cell`: what lies on its floor now (replaces what was kept for it before).
        internal void KeepFloorGear(string cell, List<MazeFloorGear> lying)
        {
            mazeFloorGear ??= new List<MazeFloorGear>();
            mazeFloorGear.RemoveAll(g => g == null || g.cell == cell);
            foreach (var g in lying) { g.cell = cell; mazeFloorGear.Add(g); }
        }

        /// What is kept for `cell` (the room lays it again when it starts; the list stays current while the party is in it,
        /// so a save quit in the room and continued later finds the same floor, no more and no less).
        internal List<MazeFloorGear> FloorGearOf(string cell)
        {
            var got = new List<MazeFloorGear>();
            if (mazeFloorGear == null) return got;
            foreach (var g in mazeFloorGear) if (g != null && g.cell == cell && (g.piece != null || g.crate > 0)) got.Add(g);
            return got;
        }

        internal void NoteBottles(string cell, int[] drank)
        {
            mazeBottles ??= new List<MazeBottles>();
            var b = mazeBottles.Find(x => x != null && x.cell == cell);
            if (b == null) mazeBottles.Add(b = new MazeBottles { cell = cell });
            b.drank = (int[])drank.Clone();
        }

        /// The chapter's layout as changed so far (an old save without one: as maze.json and the deal have it).
        internal MazeLayout Layout { get { mazeLayout ??= new MazeLayout(); mazeLayout.Fix(); return mazeLayout; } }

        /// A change passed the guard (MazeShifts): it is the chapter's layout now.
        internal void SetLayout(MazeLayout layout) { mazeLayout = layout; dealt = null; }

        /// Up, right, down, left: the four doors of a room, as the room line art draws them (U back wall, R and L the
        /// room's ends, D the foreground).
        public enum MazeSide { Up, Right, Down, Left }
        public static readonly string[] SideName = { "上", "右", "下", "左" };
        public static MazeSide Opposite(MazeSide s) => (MazeSide)(((int)s + 2) % 4);

        /// This save walks a maze: in a chapter, with the chapter's maze in the design data (not the camp trial).
        public bool UsesMaze => this != LanMenu.CampPractice && chapter >= 1 &&
            chapter <= Campaign.Chapters.Length && MazeDesign != null;

        internal MazeChapter MazeDesign => DesignData.Current.Chapter(chapter);

        internal MazeDealt Dealt
        {
            get
            {
                if (mazeSeed == 0) mazeSeed = MazeRng.RandomSeed() | 1u;
                var layout = Layout;
                if (dealt == null || dealtChapter != chapter || dealtSeed != mazeSeed || dealtLayout != layout || dealtShifts != layout.shifts)
                {
                    dealt = MazeDeal.Deal(MazeDesign, MazeRng.ChapterSeed(mazeSeed, chapter));
                    dealtChapter = chapter; dealtSeed = mazeSeed; dealtLayout = layout; dealtShifts = layout.shifts;
                    // the changes so far: 换类型, and the reserve cells grown into rooms (刷出)
                    foreach (var t in layout.types)
                    {
                        int i = t.IndexOf('=');
                        if (i > 0) dealt.types[t.Substring(0, i)] = t.Substring(i + 1);
                    }
                }
                return dealt;
            }
        }

        /// The chapter's entry room; "0,0" where the chapter has no maze design (the hub, or a co-op guest whose campaign
        /// has not come from the host yet: LanWorld.ReceiveCells can run before it).
        public string MazeEntry
        {
            get
            {
                var design = MazeDesign;
                if (design?.grid == null) return "0,0";
                var e = MazeDeal.Cells(design.grid, "E"); return e.Count > 0 ? e[0] : "0,0";
            }
        }

        /// The current room's cell; a save that reached a chapter before the maze existed starts at its entry. Without a
        /// maze design the fallback is not kept, so the real entry is taken once the chapter (or the host's campaign) is in.
        public string MazeCell
        {
            get
            {
                if (!string.IsNullOrEmpty(mazeCell)) return mazeCell;
                if (MazeDesign?.grid == null) return MazeEntry;
                return mazeCell = MazeEntry;
            }
        }

        /// The desk's one-letter room code of a cell: 入 固 王 挑 趣 商 宝 剧 战, or "" for no room.
        public string MazeCode(string cell) => Dealt.types.TryGetValue(cell, out var t) ? t : "";

        /// The doors of a cell: each corridor of maze.json that touches it and has not been shut, then each one a change
        /// opened, as (side, neighbour).
        public List<(MazeSide side, string to)> MazeDoors(string cell) => MazeDoorsIn(Layout, cell);

        /// The doors of a cell under `layout` (the guard tries a change on a copy). `throughSeals`: as if no room were sealed.
        internal List<(MazeSide side, string to)> MazeDoorsIn(MazeLayout layout, string cell, bool throughSeals = false)
        {
            var out_ = new List<(MazeSide, string)>();
            int cleared = mazeCleared.Count;
            if (!throughSeals && layout.Sealed(cell, cleared)) return out_;
            var (r, c) = MazeDeal.Parse(cell);
            void Add(int r2, int c2)
            {
                int dr = r2 - r, dc = c2 - c;
                MazeSide side = dr < 0 ? MazeSide.Up : dr > 0 ? MazeSide.Down : dc > 0 ? MazeSide.Right : MazeSide.Left;
                var to = MazeDeal.Key(r2, c2);
                if (!throughSeals && layout.Sealed(to, cleared)) return;
                if (!out_.Exists(d => d.Item1 == side)) out_.Add((side, to));
            }
            foreach (var e in MazeDesign.edges)
            {
                MazeCell other;
                if (e.a.r == r && e.a.c == c) other = e.b;
                else if (e.b.r == r && e.b.c == c) other = e.a;
                else continue;
                if (layout.shut.Contains(MazeLayout.Pair(cell, MazeDeal.Key(other.r, other.c)))) continue;
                Add(other.r, other.c);
            }
            foreach (var k in layout.opened)
            {
                int i = k.IndexOf('~');
                string a = k.Substring(0, i), b = k.Substring(i + 1);
                string other = a == cell ? b : b == cell ? a : null;
                if (other == null) continue;
                var (r2, c2) = MazeDeal.Parse(other);
                Add(r2, c2);
            }
            return out_;
        }

        [NonSerialized] HashSet<string> designPairs;
        [NonSerialized] int designPairsChapter = -1;

        /// maze.json has a corridor between the two cells (before any change).
        internal bool MazeDesignCorridor(string a, string b)
        {
            if (designPairs == null || designPairsChapter != chapter)
            {
                designPairs = new HashSet<string>();
                foreach (var e in MazeDesign.edges) designPairs.Add(MazeLayout.Pair(MazeDeal.Key(e.a.r, e.a.c), MazeDeal.Key(e.b.r, e.b.c)));
                designPairsChapter = chapter;
            }
            return designPairs.Contains(MazeLayout.Pair(a, b));
        }

        /// The corridor between two neighbouring cells is open under `layout` (seals aside).
        internal bool MazeCorridorOpen(MazeLayout layout, string a, string b)
        {
            string key = MazeLayout.Pair(a, b);
            return layout.opened.Contains(key) || (MazeDesignCorridor(a, b) && !layout.shut.Contains(key));
        }

        /// Every room of the chapter under `layout` (the deal's, and reserve cells grown into rooms).
        internal HashSet<string> MazeRoomCells(MazeLayout layout = null)
        {
            var set = new HashSet<string>(Dealt.types.Keys);
            foreach (var t in (layout ?? Layout).types) { int i = t.IndexOf('='); if (i > 0) set.Add(t.Substring(0, i)); }
            return set;
        }

        /// A cell's room code under `layout` (a change tried on a copy may have retyped it).
        internal string MazeCodeIn(MazeLayout layout, string cell) => layout.TypeOf(cell) ?? MazeCode(cell);

        /// Room to room over the doors of `layout` (seals counted), for paths: the guard's, the campaign bot's.
        internal Dictionary<string, List<string>> MazeAdjacency(MazeLayout layout = null)
        {
            layout ??= Layout;
            var adj = new Dictionary<string, List<string>>();
            foreach (var cell in MazeRoomCells(layout))
            {
                var l = new List<string>();
                foreach (var d in MazeDoorsIn(layout, cell)) l.Add(d.to);
                adj[cell] = l;
            }
            return adj;
        }

        /// 刷出: the doors a reserve cell grows with, settled by the chapter's seed when the run starts (「门位开局就算好」):
        /// each neighbouring room with a chance, at least one.
        internal List<string> MazeSockets(string cell, HashSet<string> rooms)
        {
            var (r, c) = MazeDeal.Parse(cell);
            uint h = 2166136261u;
            foreach (char ch in cell) h = unchecked((h ^ ch) * 16777619u);
            var rng = new MazeRng(unchecked(MazeRng.ChapterSeed(mazeSeed, chapter) ^ h));
            var all = new List<string>();
            foreach (var (dr, dc) in new[] { (-1, 0), (0, 1), (1, 0), (0, -1) })
            {
                var k = MazeDeal.Key(r + dr, c + dc);
                if (rooms.Contains(k)) all.Add(k);
            }
            var keep = all.FindAll(_ => rng.Next() < .6);
            if (keep.Count == 0 && all.Count > 0) keep.Add(all[(int)(rng.Next() * all.Count) % all.Count]);
            return keep;
        }

        public bool MazeIsCleared(string cell) => mazeCleared.Contains(cell);

        /// 分头行动 (主创 第七段): out of a fight one player may walk alone into a room that is already open — the party's
        /// own room or one cleared before. Any other room is entered only by the whole party, by a door vote.
        public bool MazeCanWalkInto(string cell) => !string.IsNullOrEmpty(cell) && (cell == MazeCell || MazeIsCleared(cell));

        /// The node of another cell of this chapter's maze, for a player who walked there alone (its room's look).
        internal Node MazeNodeAt(string cell) => MazeNode(Campaign.Chapter(chapter), cell);

        /// The rooms the party may stand in out of a fight: its own (cleared, when there is a vote), then the ones cleared
        /// before, in the order they were cleared.
        List<string> MazeOpenRooms()
        {
            var open = new List<string> { MazeCell };
            foreach (var c in mazeCleared) if (!open.Contains(c)) open.Add(c);
            return open;
        }

        /// 示波器投票 (co-op, 主创 「不在这间房的人用示波器投」): the rooms a vote can be cast for from the scope, every
        /// room behind a door of an open room that is not open itself (MazeVoteDoor finds that door).
        public List<string> MazeVoteTargets()
        {
            var targets = new List<string>();
            foreach (var from in MazeOpenRooms())
                foreach (var d in MazeDoors(from))
                    if (!MazeCanWalkInto(d.to) && !targets.Contains(d.to)) targets.Add(d.to);
            return targets;
        }

        /// The door a vote from the scope takes the party through to `target`: one of the voter's own room
        /// (`voterCell`, where the voter stands) if it has one, else one of the party's room, else one of the room cleared
        /// first that has one. `through` is null for the party's room (MazeMove's default), as a door voter's `from` is.
        /// False when the room is open itself or no open room has a door to it.
        public bool MazeVoteDoor(string target, string voterCell, out MazeSide side, out string through)
        {
            side = default; through = null;
            return !string.IsNullOrEmpty(target) && !MazeCanWalkInto(target) && MazeDoorInto(target, voterCell, false, out side, out through);
        }

        /// A door of an open room into `target` (MazeVoteDoor's order); `walked`: only by a corridor the party has walked.
        bool MazeDoorInto(string target, string voterCell, bool walked, out MazeSide side, out string through)
        {
            side = default; through = null;
            var order = MazeOpenRooms();
            if (!string.IsNullOrEmpty(voterCell) && order.Remove(voterCell)) order.Insert(0, voterCell);
            foreach (var from in order)
                foreach (var d in MazeDoors(from))
                    if (d.to == target && (!walked || Layout.walked.Contains(MazeLayout.Pair(from, target))))
                    { side = d.side; through = from == MazeCell ? null : from; return true; }
            return false;
        }

        /// 单人示波器传送 (主创 12-22 「单人也可用示波器传送」): the rooms a solo hero goes back to from the scope, every one
        /// cleared before that a door still leads into, and since 12-27 (issue 434) the unexplored ones it has seen: those behind a
        /// door of a cleared room. Never the boss room, nor the one it stands in.
        internal List<string> MazeTravelTargets()
        {
            var rooms = new List<string>(mazeCleared);
            foreach (var c in MazeVoteTargets()) if (!rooms.Contains(c)) rooms.Add(c);
            return rooms.FindAll(c => MazeTravelDoor(c, out _, out _));
        }

        bool MazeTravelDoor(string target, out MazeSide side, out string through)
        {
            side = default; through = null;
            if (target == MazeCell || MazeCode(target) == "王") return false;
            // by the corridor the party knows, so that none is drawn walked (MazeLayout.walked) that was not
            return MazeDoorInto(target, null, true, out side, out through) || MazeDoorInto(target, null, false, out side, out through);
        }

        /// Go to `target` as if through a door of the open room beside it (MazeMove: saved, or nothing changed).
        internal bool MazeTravel(string target) => MazeTravelDoor(target, out var side, out var through) && MazeMove(side, through);

        /// The rooms the raised scope lets this player pick: solo, those it goes to at once; co-op, those it votes for.
        internal List<string> MazeScopeTargets() => LanSession.Active ? MazeVoteTargets() : MazeTravelTargets();

        /// What the party can see: the rooms it has cleared, the one it stands in, and every room a cleared room has a door to.
        /// `hereCleared`: the current room is cleared too (its doors are open), though the party has not left it yet.
        internal HashSet<string> MazeSeen(bool hereCleared = false)
        {
            var seen = new HashSet<string> { MazeCell };
            foreach (var c in mazeCleared)
            {
                seen.Add(c);
                foreach (var d in MazeDoorsIn(Layout, c, throughSeals: true)) seen.Add(d.to);   // a sealed room still shows
            }
            if (hereCleared) foreach (var d in MazeDoors(MazeCell)) seen.Add(d.to);
            return seen;
        }

        /// The doors of the current room that can be walked through now: all of them once the room is cleared.
        internal List<(MazeSide side, string to)> MazeOpenDoors() => MazeDoors(MazeCell);

        Node MazeNode(ChapterDef c, string at = null)
        {
            bool hidden = InHiddenArea(c);
            if (mazeInterlude && at == null) return new Node { kind = NodeKind.Interlude, chapter = c, room = c.roomInterlude, cell = MazeCell };
            var cell = at ?? MazeCell;
            var n = new Node { chapter = c, cell = cell, revisit = MazeIsCleared(cell) };
            string normal = hidden ? c.hiddenNormal : c.roomNormal;
            switch (MazeCode(cell))
            {
                case "挑": n.kind = NodeKind.Elite; n.room = hidden ? c.hiddenElite : c.roomElite; break;
                case "王":
                    n.kind = NodeKind.Boss;
                    n.boss = PickBoss(c.bosses);
                    n.room = hidden ? c.hiddenArena : n.boss.arena;
                    break;
                case "趣":   // the physics lab (a fight) only in the cell the deal gave it (FunRooms); the other 趣味房 are quiet rooms
                    if (!string.IsNullOrEmpty(c.roomFun) && !hidden && FunRooms.Of(this, c.number, cell) == FunKind.Lab) { n.kind = NodeKind.Fun; n.room = c.roomFun; }
                    else { n.kind = NodeKind.Curio; n.room = FunRooms.PlayedIn(this, c, cell) is { } play ? FunRooms.RoomOf(play, c.number) ?? normal : !hidden && c.number == MazeTuring.Chapter && cell == MazeTuring.Cell(this) ? MazeTuring.Room : normal; }
                    break;
                case "商": n.kind = NodeKind.Shop; n.room = normal; break;
                case "宝": n.kind = NodeKind.Chest; n.room = normal; break;
                case "剧": n.kind = NodeKind.Story; n.room = normal; break;
                case "补": n.kind = NodeKind.Supply; n.room = normal; break;   // 补给房: no fight, three bottles (SupplyRoom)
                case "固": n.kind = NodeKind.Fixed; n.room = string.IsNullOrEmpty(c.roomPractice) ? normal : c.roomPractice; break;
                default: n.kind = NodeKind.Normal; n.room = normal; break;   // 入 (the entry is the first fight) and 战
            }
            return n;
        }

        /// Receipts for elite and boss rewards (LanProgress.AwardSoloRoom) keep the linear path's steps: one elite and
        /// one boss reward a chapter, whichever challenge room is cleared first.
        int MazeRewardStep => mazeInterlude ? 3 : MazeCode(MazeCell) switch { "挑" => 1, "王" => 2, _ => 0 };

        /// Start a chapter's maze at its entry room (drawing the run's seed if there is none).
        internal void StartMaze(int number)
        {
            chapter = number; step = 0; bossPick = "";
            branchingSchool = false; schoolPath = SchoolPath.Undecided;
            mazeCell = ""; mazeCleared.Clear(); mazeEnteredBy = -1; mazeInterlude = false;
            mazeLayout = new MazeLayout(); chapterRun = new ChapterRun();
            mazeBottles ??= new List<MazeBottles>(); mazeBottles.Clear();
            mazeFloorGear ??= new List<MazeFloorGear>(); mazeFloorGear.Clear();   // 主创 12-21: the chapter's end takes what lies on its floors
            mazePupils ??= new List<MazePupil>(); mazePupils.Clear();
            if (mazeSeed == 0) mazeSeed = MazeRng.RandomSeed() | 1u;
            dealt = null;
            mazeCell = MazeEntry;
            if (number == 1) ClearRunGear();   // a run starts at chapter 1: 装备一局一清
        }

        internal void ResetMaze(bool newRun)
        {
            if (newRun) mazeSeed = 0;
            mazeCell = ""; mazeCleared ??= new List<string>(); mazeCleared.Clear(); mazeEnteredBy = -1; mazeInterlude = false;
            mazeLayout = new MazeLayout(); chapterRun = new ChapterRun();
            mazeBottles ??= new List<MazeBottles>(); mazeBottles.Clear();
            mazeFloorGear ??= new List<MazeFloorGear>(); mazeFloorGear.Clear();   // 主创 12-21: the chapter's end takes what lies on its floors
            mazePupils ??= new List<MazePupil>(); mazePupils.Clear();
            dealt = null;
        }

        /// Walk through a door of the cleared current room into the neighbour on that side. In co-op the door may be one
        /// of another cleared room (`through`) where the voter stood when the party split up: the party room is left
        /// cleared all the same, and the party comes in by that door's side.
        internal bool MazeMove(MazeSide side, string through = null)
        {
            if (!UsesMaze) return false;
            var door = MazeDoors(string.IsNullOrEmpty(through) ? MazeCell : through).Find(d => d.side == side);
            if (door.to == null) return false;
            string from = MazeCell;
            bool wasCleared = mazeCleared.Contains(from);
            string start = roomStart; bool won = roomWon;
            ForgetRoomStart();
            if (!wasCleared) mazeCleared.Add(from);
            int enteredBefore = mazeEnteredBy;
            var layout = Layout;
            string trail = MazeLayout.Pair(string.IsNullOrEmpty(through) ? from : through, door.to);
            bool newTrail = !layout.walked.Contains(trail);
            if (newTrail) layout.walked.Add(trail);
            mazeCell = door.to;
            mazeEnteredBy = (int)Opposite(side);
            layout.roomsEntered++;
            if (LanSession.Active || TrySave()) return true;   // the host commits the whole voyage (LanProgress.MazeMove)
            mazeCell = from; mazeEnteredBy = enteredBefore;
            roomStart = start; roomWon = won;
            layout.roomsEntered--;
            if (newTrail) layout.walked.Remove(trail);
            if (!wasCleared) mazeCleared.Remove(from);
            return false;
        }

        /// The exit of a room that leads on rather than sideways: the camp's way out into chapter 1, the boss room
        /// into the interlude, the interlude into the next chapter. False when this is not a maze step.
        bool MazeAdvance()
        {
            if (this == LanMenu.CampPractice) return false;
            if (chapter == 0)
            {
                int next = nextChapter <= Campaign.Chapters.Length ? nextChapter : 7;
                if (next > Campaign.Chapters.Length || DesignData.Current.Chapter(next) == null) return false;
                StartMaze(next);
                Save();
                return true;
            }
            if (!UsesMaze) return false;
            var c = Campaign.Chapter(chapter);
            if (!mazeInterlude)
            {
                if (!mazeCleared.Contains(MazeCell)) mazeCleared.Add(MazeCell);
                if (MazeCode(MazeCell) != "王") { Save(); return true; }   // a story exit out of an ordinary room: stay
                if (!string.IsNullOrEmpty(c.roomInterlude)) { mazeInterlude = true; Save(); return true; }
            }
            // boss and interlude behind us: the next chapter's maze, or the final after the sixth
            nextChapter = chapter + 1;
            if (nextChapter <= Campaign.Chapters.Length && DesignData.Current.Chapter(nextChapter) != null) StartMaze(nextChapter);
            else { chapter = nextChapter <= Campaign.Chapters.Length ? nextChapter : 7; step = 0; bossPick = ""; ResetMaze(newRun: false); }
            Save();
            return true;
        }

        /// A fall (主创 第五段/第七段; in co-op the whole party down, 第六十四段): back to the camp, and the next departure starts chapter 1 again with a new
        /// seed. The playthrough, the recruits and the story already seen stay.
        internal void Fall()
        {
            if (this == Current) PlayRecorder.Ended("fell");
            chapter = 0; step = 0; nextChapter = 1; bossPick = "";
            restingAtCamp = false; branchingSchool = false; schoolPath = SchoolPath.Undecided;
            ForgetRoomStart();
            ResetMaze(newRun: true);
            ClearRunGear();
        }
    }

    /// Gear left lying in a room (CampaignState.mazeFloorGear): where, whose (seat -1: anyone's), its 2 选 1 group and
    /// how many of the group may still be taken (0: not a 2 选 1), and the piece.
    [Serializable]
    public sealed class MazeFloorGear
    {
        public string cell = "";
        public float x, depth;
        public int seat = -1, group, picks;
        public GearPiece piece;
        /// A crate still closed instead (主创 12-22): its colour + 1 (0: a piece), its 经费, whose flag it flies, what is in it.
        public int crate;
        public bool boss;   // a 首领宝箱
        public double funds;
        public string hero = "";
        public List<GearPiece> inside = new List<GearPiece>();
    }

    /// 补给房 (CampaignState.mazeBottles): one room's bottles, pale, middling, dark, each a bit per seat that drank it.
    [Serializable]
    public sealed class MazeBottles
    {
        public string cell = "";
        public int[] drank = new int[3];
    }
}
