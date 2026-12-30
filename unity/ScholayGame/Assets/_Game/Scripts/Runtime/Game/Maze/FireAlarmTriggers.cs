using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 第 1 章的火警 (planning 第一百五十五段, 主创 12-22 「按这版做」; 第九十七段: 火警让有的通道开、有的通道关). The chapter's one
    /// trigger: a fire alarm button on the wall of at most three rooms of the maze, by the run's seed. A hero stands at it
    /// and presses E (a gamepad's LT): the handle comes down, the bell rings, and this room's doors change in front of the
    /// party: a fire door comes down over one and a fire exit opens (MazeShifts.Both; only one of the two when only one
    /// can). In a fight that comes the moment the room is won. Each button works once and stays pulled for the chapter.
    /// A button that would change nothing now is dark and cannot be pulled: the room has no door to shut or open, another
    /// change waits here, or in co-op somebody stands in another room.
    /// Placed by the host (or the single player); guests see the picture through LanVisual.
    public sealed class FireAlarmTriggers : MonoBehaviour
    {
        internal const int Chapter = 1, PerChapter = 3;
        /// What a pulled alarm asks of the maze.
        internal const string Alarm = MazeShifts.Both;

        const float AlarmReach = .9f, AlarmDepth = .55f;
        const float AlarmWidth = .9f;   // at the front edge: a little taller than a hero's shoulder
        static readonly Color Dark = new(.42f, .42f, .48f, 1f);

        LevelDirector level;
        string cell;
        float x, depth, width;
        bool used;
        SpriteRenderer art;
        int canFor = -1;
        bool can;
        static FireAlarmTriggers current;

        /// The LAN check (`--scenario firealarm`): a button in every room it walks into.
        internal static bool TestEveryRoom;

        static uint Hash(uint seed, string cell)
        {
            uint h = 2166136261u;
            foreach (char c in seed + ":" + cell) h = unchecked((h ^ c) * 16777619u);
            return h;
        }

        /// The rooms of chapter 1's maze with a button, by the run's seed (the same on every machine): at most
        /// PerChapter of its fight rooms (the entry, plain fights, challenges, the physics lab), first those beside a
        /// room they have no corridor to, where a fire exit can open.
        internal static List<string> Cells(CampaignState s)
        {
            if (s == null || !s.UsesMaze || s.chapter != Chapter) return new List<string>();
            var dealt = s.Dealt;
            if (!ReferenceEquals(dealt, cellsOf)) { cells = Pick(s); cellsOf = dealt; }   // the scope asks every frame
            return new List<string>(cells);
        }
        static object cellsOf;
        static List<string> cells;

        static List<string> Pick(CampaignState s)
        {
            var list = new List<string>();
            var rooms = s.MazeRoomCells();
            foreach (var c in rooms)
            {
                string code = s.MazeCode(c);
                if (code is "入" or "战" or "挑" || (code == "趣" && FunRooms.Of(s, s.chapter, c) == FunKind.Lab)) list.Add(c);
            }
            bool Wall(string c)
            {
                var (r, c0) = MazeDeal.Parse(c);
                foreach (var (dr, dc) in new[] { (-1, 0), (0, 1), (1, 0), (0, -1) })
                {
                    var b = MazeDeal.Key(r + dr, c0 + dc);
                    if (rooms.Contains(b) && !s.MazeDesignCorridor(c, b)) return true;
                }
                return false;
            }
            // first the rooms that, as the chapter is dealt, have a door to shut and a wall to open one in, neither at the
            // front of the room (the alarm shuts one and opens one; a room that cannot when the party walks in has no button)
            // (tried on a copy of the run with the party standing there and nothing else changed yet)
            var fits = new Dictionary<string, bool>();
            bool Fits(string c)
            {
                if (fits.TryGetValue(c, out var known)) return known;
                var t = JsonUtility.FromJson<CampaignState>(JsonUtility.ToJson(s));
                t.mazeCell = c;
                t.mazeLayout = new MazeLayout();
                if (!t.mazeCleared.Contains(c)) t.mazeCleared.Add(c);
                MazeShifts.Forecast(t, NoDown);
                return fits[c] = MazeShifts.Planned(t);
            }
            uint seed = s.mazeSeed;
            list.Sort((a, b) =>
            {
                int byFit = Fits(b).CompareTo(Fits(a));
                if (byFit != 0) return byFit;
                int byWall = Wall(b).CompareTo(Wall(a));
                if (byWall != 0) return byWall;
                int byHash = Hash(seed, a).CompareTo(Hash(seed, b));
                return byHash != 0 ? byHash : string.CompareOrdinal(a, b);
            });
            if (list.Count > PerChapter) list.RemoveRange(PerChapter, list.Count - PerChapter);
            return list;
        }

        /// The rooms whose button has not been pulled yet (the scope's level 3 marks them).
        internal static List<string> Unused(CampaignState s) => Cells(s).FindAll(c => !s.Layout.used.Contains(c) && !s.Layout.used.Contains(c + Dud));

        /// In `used`: a room the seed gave an alarm, found on walking in to have no door to shut and one to open; it has none.
        /// The door at the front of the room (stairs down) is picked once its flaps are drawn.
        internal static bool NoDown => !(DoorShift.HasArt(Chapter, CampaignState.MazeSide.Down, true) && DoorShift.HasArt(Chapter, CampaignState.MazeSide.Down, false));

        const string Dud = "!";

        /// A room of chapter 1's maze is built: its button, if the seed gave it one (pulled already when it was used).
        internal static void Place(LevelDirector level)
        {
            if (LanSession.Active && !LanSession.IsHost) return;
            var s = CampaignState.Current;
            var n = level.Node;
            if (!level.CampaignMode || LanMenu.CampPractice != null || !s.UsesMaze || s.chapter != Chapter || n.cell == null || !level.MazeDoorsActive) return;
            if (!TestEveryRoom && !Cells(s).Contains(n.cell)) return;
            var layout = s.Layout;
            if (layout.used.Contains(n.cell + Dud)) return;
            if (!layout.used.Contains(n.cell) && layout.pending == "")
            {   // which door it shuts and which it opens is decided now, and the doors show it (第一百五十五段, 总台 12-22)
                bool changed = MazeShifts.Forecast(s, NoDown);
                if (!MazeShifts.Planned(s)) { layout.used.Add(n.cell + Dud); changed = true; }
                if (changed) { if (LanSession.Active) LanProgress.MazeChanged(); else s.Save(); level.RelayMazeDoors(); }
                if (!MazeShifts.Planned(s)) { Debug.Log($"[Maze] no fire alarm in {n.cell}: no door to shut and one to open"); return; }
                Debug.Log($"[Maze] fire alarm in {n.cell}: will shut the door to {layout.planShut} and open one to {layout.planOpen}");
            }
            var t = new GameObject("Fire alarm triggers").AddComponent<FireAlarmTriggers>();
            t.level = level; t.cell = n.cell;
            current = t;
            uint h = Hash(s.mazeSeed, n.cell);
            t.Build(LevelDirector.MidX - 7f + (h >> 3) % 5, DepthBody.MaxDepth - .25f, s.Layout.used.Contains(n.cell));
        }

        void Build(float atX, float atDepth, bool pulled)
        {
            x = atX; depth = atDepth; used = pulled;
            var root = new GameObject("Fire alarm").transform;
            root.SetParent(transform);
            root.position = new Vector3(x, DepthBody.ScreenY(depth), 0);
            art = WorldUtil.Rect(root, "art", Vector3.zero, new Vector2(.6f, 1f), Color.white, 0);
            width = AlarmWidth * DepthBody.Scale(depth);
            GameSprites.Use(art, used ? "c1-fire-alarm-pulled" : "c1-fire-alarm", width);
            art.transform.localPosition = Vector3.zero;   // the art stands on its bottom edge
            art.sortingOrder = DepthBody.Order(depth);
            LanVisual.Track(art);
        }

        void OnDestroy() { if (current == this) current = null; }

        /// This room's doors changed by something else (空白支票) before its alarm was pulled: decide again.
        internal static bool AfterShift(CampaignState s)
        {
            if (!current || current.used || s.Layout.used.Contains(current.cell) || current.cell != s.MazeCell) return false;
            bool changed = MazeShifts.Forecast(s, NoDown);
            if (changed && current.level) current.level.RelayMazeDoors();
            return changed;
        }

        /// The button would change this room's doors if it were pulled now.
        bool Lit
        {
            get
            {
                if (used || !level || !level.MazeTriggerOpen) return false;
                var s = CampaignState.Current;
                if (canFor != s.Layout.shifts) { canFor = s.Layout.shifts; can = MazeShifts.Planned(s) && MazeShifts.Can(s, Alarm); }
                return can;
            }
        }

        void Update()
        {
            if (!art || (LanSession.Active && !LanSession.IsHost)) return;
            art.color = used || Lit ? Color.white : Dark;
        }

        /// A hero at `at` (x, depth) can reach the alarm at `spot`.
        internal static bool Near(Vector2 spot, Vector2 at) =>
            Mathf.Abs(at.x - spot.x) <= AlarmReach && Mathf.Abs(at.y - spot.y) <= AlarmDepth;

        /// A hero pressed E (alone, or a co-op hero on the host): the fire alarm it stands at, if it is lit. True when it pulled it.
        internal static bool Interact(PlayerController p)
        {
            if (!current || !p || !current.Lit || !Near(new Vector2(current.x, current.depth), new Vector2(p.Body.x, p.Body.depth))) return false;
            current.Use(p);
            return true;
        }

        /// The alarm that can be pulled now, for the key hint and the checks: where it stands, or null.
        internal static Vector2? AlarmSpot() => current && current.Lit ? new Vector2(current.x, current.depth) : null;

        /// Where this room's button stands whether or not it can be pulled (the checks), and whether it has been.
        internal static Vector2? ButtonSpot() => current ? new Vector2(current.x, current.depth) : null;
        internal static bool Pulled => current && current.used;

        /// What the room shows, for the checks.
        internal static string Describe()
        {
            if (!current) return "none";
            var a = current.art;
            return $"alarm:{(a && a.sprite ? a.sprite.name : "-")}@{(a ? a.bounds.center.ToString() : "-")} size {(a ? a.bounds.size.ToString() : "-")} order {(a ? a.sortingOrder : 0)} used {current.used} lit {current.Lit}";
        }

        void Use(PlayerController by)
        {
            used = true;
            GameSprites.Use(art, "c1-fire-alarm-pulled", width);
            art.color = Color.white;
            if (by) by.InteractPose();
            GameAudio.Play(GameAudio.Cue.FireBell);
            var s = CampaignState.Current;
            if (!s.Layout.used.Contains(cell)) s.Layout.used.Add(cell);
            bool asked = s.MazeDecide(Alarm);   // saved with the button's use; the doors change as soon as the room is clear
            Debug.Log($"[Maze] fire alarm pulled in {cell} at {x:0.0} ({(asked ? "asked" : "ignored")})");
        }
    }
}
