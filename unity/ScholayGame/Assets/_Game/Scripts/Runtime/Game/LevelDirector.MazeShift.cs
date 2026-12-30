using System.Collections.Generic;
using UnityEngine;
using Side = ScholayGame.CampaignState.MazeSide;

namespace ScholayGame
{
    /// 迷宫变化 (planning 第一百五十五段; 主创 12-22: 「对玩家来说， 操作和理解难度太大了 怎么办。」 → 「按这版做」): the maze
    /// only shuts a door or opens a door, in front of the party. A trigger asks for it (CampaignState.MazeDecide) in the
    /// room the party stands in; it happens there as soon as the room is clear and the whole party stands in it: at once in
    /// a room already clear, else the moment the fight is won. Nothing waits for another room or another fight. The host
    /// (or the single player) works the change out and saves it; guests get it with the voyage. Every machine then
    /// plays it: the door shuts or opens where it stands, the camera looks over when it is out of sight, and the scope
    /// rises to the middle of the screen and draws the new way (MazeMiniMap.Broadcast). No words.
    public partial class LevelDirector
    {
        /// A fight room of the maze the party entered for the first time (the chapters' mid-fight triggers).
        internal bool MazeShiftRoom => CampaignMode && LanMenu.CampPractice == null && CampaignState.Current.UsesMaze &&
            Node.cell != null && !Node.revisit && (Node.kind == NodeKind.Normal || Node.kind == NodeKind.Elite);

        /// The room can change its doors now: it is clear, nobody is leaving, and everyone stands in it.
        internal bool MazeShiftReady => MazeDoorsActive && Cleared && !Completed && EnemiesAlive == 0 && (!lan || lan.PartyTogether);

        /// A trigger of this room could be used now (it is lit): nothing else waits here, and in co-op nobody is in another room.
        internal bool MazeTriggerOpen => MazeDoorsActive && !Completed && CampaignState.Current.Layout.pending == "" && (!lan || lan.PartyTogether);

        /// A change that waits here holds a moment longer: what decided it plays on the scope first (第 2 章黑拳台, 第 6 章日影).
        internal void HoldMazeShift(float seconds) => mazeShiftHold = Mathf.Max(mazeShiftHold, Time.unscaledTime + seconds);
        float mazeShiftHold;

        /// Every frame on the host (or alone): a change asked for in this room happens once the room is ready.
        void TickMazeShift()
        {
            if (!CampaignMode || LanMenu.CampPractice != null || (lan && !LanSession.IsHost)) return;
            var s = CampaignState.Current;
            if (!s.UsesMaze) return;
            var layout = s.Layout;
            if (layout.pending == "") return;
            if (layout.pendingCell != s.MazeCell || !MazeDoorsActive)
            {   // never carried into another room (a save of an older build, the dev panel)
                layout.pending = ""; layout.pendingCell = "";
                return;
            }
            if (MazeShiftReady && Time.unscaledTime >= mazeShiftHold) RunMazeShift(layout.pending, out _);
        }

        /// Change this room's doors now by `what` (MazeShifts.Kinds, or the old kinds' words): what waits here is used up
        /// either way; a change that cannot be made is dropped (「宁可不变也不翻车」).
        internal bool RunMazeShift(string what, out string why)
        {
            var s = CampaignState.Current;
            bool wasArmed = MazeTriggerRoom.Armed(s);
            bool ok = MazeShifts.TryShift(s, what, out why);
            s.Layout.pending = ""; s.Layout.pendingCell = "";
            Debug.Log($"[Maze] {(ok ? "changed" : "no change")} ({what}) in {s.MazeCell}: {why}");
            if (ok) FireAlarmTriggers.AfterShift(s);
            if (ok) MazeTriggerRoom.AfterShift(s, this, wasArmed);
            if (lan) LanProgress.MazeChanged();
            else s.Save();
            if (ok) ShowMazeShift();
            return ok;
        }

        /// The maze just changed (this machine's host, or the snapshot that brought it): this room's doors shut, then open,
        /// one after the other where they stand, each once it is on this machine's screen (the camera slides to one out of
        /// sight first; 总台 12-22: 先关后开，各自在镜头里发生); when all have moved the scope rises and draws it. In the maze
        /// they changed together: only the picture and the sound are in turn, on each machine by itself.
        internal void ShowMazeShift()
        {
            var s = CampaignState.Current;
            var layout = s.Layout;
            float wait = 0f;
            if (MazeDoorsActive && ViewCell == s.MazeCell && !Completed)
            {
                var shut = SidesOf(s.MazeCell, layout.lastShut);
                var opened = SidesOf(s.MazeCell, layout.lastOpened);
                int chapter = s.chapter;
                bool away = false;
                playAt.Clear();
                void One(Side side, bool isShut)
                {
                    float length = DoorShift.Length(chapter, side, isShut);
                    float slide = Glance(side, wait, length, away);
                    away |= slide > 0f;
                    playAt[(side, isShut)] = wait + slide;
                    var cue = isShut ? DoorShift.ShutCue(chapter) : DoorShift.OpenCue(chapter);
                    DoorShift.After(world, wait + slide, () => GameAudio.Play(cue));
                    wait += slide + length;
                }
                foreach (var side in shut) One(side, true);
                foreach (var side in opened) One(side, false);
                ChangeMazeDoors(opened, shut);
                playAt.Clear();
            }
            MazeMiniMap.Broadcast(s, wait > 0f ? wait + .15f : DoorShift.Seconds * .6f);
        }

        /// The sides of `cell` the corridors `pairs` leave by.
        static List<Side> SidesOf(string cell, List<string> pairs)
        {
            var sides = new List<Side>();
            var (r, c) = MazeDeal.Parse(cell);
            foreach (var pair in pairs)
            {
                int i = pair.IndexOf('~');
                string a = pair.Substring(0, i), b = pair.Substring(i + 1);
                string other = a == cell ? b : b == cell ? a : null;
                if (other == null) continue;
                var (r2, c2) = MazeDeal.Parse(other);
                sides.Add(r2 < r ? Side.Up : r2 > r ? Side.Down : c2 > c ? Side.Right : Side.Left);
            }
            return sides;
        }

        // ---------------------------------------------------------------- the camera's look at a door out of sight
        // (planning 第一百五十五段: 这扇门不在镜头里时，镜头滑过去看一眼再回来，约 1 秒，游戏不停；联机时各人滑各人的镜头)
        const float GlanceSlide = .4f, GlanceEdge = 1.6f;
        readonly List<(float from, float until, Vector2 at)> glances = new();

        /// Look at the door on `side`, `after` seconds from now, when it is not on this machine's screen (or the camera
        /// is `away` at another door already): the camera slides there and stays while the door moves (`hold` seconds).
        /// The seconds the slide takes before the door may start (0: the door is in sight).
        float Glance(Side side, float after, float hold, bool away)
        {
            var cam = Camera.main;
            if (!cam || !rig) return 0f;
            float half = Mathf.Min(9.6f, cam.orthographicSize * cam.aspect);
            var spot = MazeDoorSpot(side);
            // a door at the front of the room: as low as the room lets the camera go
            float low = PaintedRoom.RoomBottom + cam.orthographicSize;
            float y = side == Side.Down ? Mathf.Min(low, CameraY(DepthBody.MinDepth)) : CameraY(spot.y);
            bool inSight = Mathf.Abs(spot.x - rig.position.x) <= half - GlanceEdge && (side != Side.Down || Mathf.Abs(rig.position.y - y) < .6f);
            if (inSight && !away) return 0f;   // once the camera is away at another door, it goes on to this one too
            float now = Time.unscaledTime + after;
            glances.Add((now, now + GlanceSlide + hold, new Vector2(Mathf.Clamp(spot.x, RoomMinX + half, Mathf.Max(RoomMinX + half, RoomMaxX - half)), y)));
            return GlanceSlide;
        }

        /// Look at something on the back wall at `x` for `hold` seconds when it is not on this machine's screen (第 2 章:
        /// the bout behind the glass). The seconds the slide takes (0: in sight).
        internal float GlanceAt(float x, float hold)
        {
            var cam = Camera.main;
            if (!cam || !rig) return 0f;
            float half = Mathf.Min(9.6f, cam.orthographicSize * cam.aspect);
            if (Mathf.Abs(x - rig.position.x) <= half - GlanceEdge * 2f) return 0f;
            float now = Time.unscaledTime;
            glances.Add((now, now + GlanceSlide + hold, new Vector2(Mathf.Clamp(x, RoomMinX + half, Mathf.Max(RoomMinX + half, RoomMaxX - half)), CameraY(DepthBody.MaxDepth - .2f))));
            return GlanceSlide;
        }

        /// Where the camera looks instead of at the hero, while a look at a door is on.
        bool GlanceTarget(out Vector2 at)
        {
            at = default;
            float now = Time.unscaledTime;
            glances.RemoveAll(g => now >= g.until);
            foreach (var g in glances) if (now >= g.from) { at = g.at; return true; }
            return false;
        }

        /// The camera is away at a door (the checks).
        internal bool Glancing => GlanceTarget(out _);
    }

    public partial class CampaignState
    {
        /// A trigger asks for a change of the room the party stands in: `what` is MazeShifts.Open, Close or Both (or the
        /// old kinds' words, MazeShifts.Kind). It happens there once the room is clear and the whole party stands in it
        /// (LevelDirector.TickMazeShift): at once in a clear room. Only one waits at a time: a later one while it waits
        /// is ignored. The host (or the single player) only. False when ignored.
        internal bool MazeDecide(string what)
        {
            if (!UsesMaze || mazeInterlude || (LanSession.Active && !LanSession.IsHost)) return false;
            var layout = Layout;
            if (layout.pending != "") return false;
            string kind = MazeShifts.Kind(this, what);
            if (kind == null) return false;
            layout.pending = kind + (MazeShifts.Toward(what) is { } toward ? ":at=" + toward : "") + (MazeShifts.By(what) is { } by ? ":by=" + by : "");
            layout.pendingCell = MazeCell;
            Debug.Log($"[Maze] asked ({what} → {kind}) in {MazeCell}: its doors change as soon as the room is clear");
            if (LanSession.Active) LanProgress.MazeChanged();
            else Save();
            return true;
        }
    }
}
