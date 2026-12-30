using System.Collections.Generic;
using UnityEngine;
using Side = ScholayGame.CampaignState.MazeSide;

namespace ScholayGame
{
    /// The maze's four doors in a room (planning/地牢关卡与装备-2026-12-17.md §九 「1 迷宫骨架」; door layout from the room
    /// line art, outputs/2026-12-17-room-lineart/ch1/ch1-modules.md): left and right at the room's ends, up in the back
    /// wall, down in the foreground. Only the sides with a corridor in maze.json have a door. They open when the room is
    /// cleared; walking into one moves the party to that neighbour. Placeholder glows until the room art draws the doors.
    public partial class LevelDirector
    {
        internal static float MidX => (RoomMinX + RoomMaxX) / 2f;
        internal const float SideDoorReach = .9f;
        /// The side doors are painted in the back wall near the room's ends (DoorPaint cuts 0-540 and 4250-4800 of the
        /// painting): the middle of each in the painting shown (DoorPaint.SideDoorMiddle, measured room by room), and how
        /// far either side of it a hero against the wall stands in it (主创 12-21: 「触发的范围，改为贴到场景中的门上再触发」).
        internal static float LeftDoorX => RoomMinX + DoorPaint.SideDoorMiddle(SideDoorRoom, false);
        internal static float RightDoorX => RoomMinX + DoorPaint.SideDoorMiddle(SideDoorRoom, true);
        /// The painting whose side doors those are: the room loaded, or the one a co-op hero walked into alone (BuildMazeDoors).
        internal static string SideDoorRoom { get; private set; }
        const float SideDoorHalf = 1.0f, SideDoorDeep = .7f;
        /// Solo heroes walk through the side doors (DoorWalk); co-op still takes the ladder until the walk is shared.
        bool WalksSideDoors => !lan;
        const float BackDoorHalf = 1.4f;

        /// This room leaves by its maze doors (single-player maze rooms; the boss room and the interlude lead on as before).
        internal bool MazeDoorsActive => CampaignMode && LanMenu.CampPractice == null && CampaignState.Current.UsesMaze &&
            Node.cell != null && Node.kind != NodeKind.Boss && Node.kind != NodeKind.Interlude;

        readonly Dictionary<Side, SpriteRenderer> mazeDoorGlows = new();
        readonly Dictionary<Side, DoorMarker> mazeDoorMarkers = new();
        Transform sideWays;   // the lead's sample D (SideWay)
        Transform mazeNoDoor;   // the right end without its door (DoorPaint)
        readonly List<Transform> mazeShutDoors = new();   // doors shut by a change, standing shut (DoorShift.LayShut)

        /// Where a hero stands in a door of the room, as (x, depth): in MazeDoorAt's reach.
        internal static Vector2 MazeDoorSpot(Side side) => side switch
        {
            Side.Right when SideWay.Replaces(side) => new Vector2(RoomMaxX - SideWay.Leave + .3f, DepthBody.MaxDepth - .2f),   // sealed or no door: the room's end itself
            Side.Left => new Vector2(LeftDoorX, DepthBody.MaxDepth - .2f),
            Side.Right => new Vector2(RightDoorX, DepthBody.MaxDepth - .2f),
            Side.Up => new Vector2(MidX, DepthBody.MaxDepth - .2f),
            _ => new Vector2(MidX, DepthBody.MinDepth + .2f),
        };

        /// Where the party stands when it comes in through a door (a step inside it, out of its reach).
        static Vector2 MazeArrival(Side side) => side switch
        {
            Side.Left => new Vector2(LeftDoorX + 1.7f, DepthBody.MaxDepth - .9f),   // walked out of the door into the room
            Side.Right => new Vector2(RightDoorX - 1.7f, DepthBody.MaxDepth - .9f),
            Side.Up => new Vector2(MidX, DepthBody.MaxDepth - 1.1f),
            _ => new Vector2(MidX, DepthBody.MinDepth + .9f),
        };

        /// The room this machine shows: the party's, or the cell its own player walked to alone (co-op 分头行动).
        internal string ViewCell => !CampaignState.Current.UsesMaze ? null : lan ? lan.LocalCell : CampaignState.Current.MazeCell;

        internal static Vector2 MazeArrivalSpot(Side cameIn) => MazeArrival(cameIn);

        /// The side door a hero has pushed into the room's end long enough to be drawn in by (DoorWalk.EdgePushSeconds), if
        /// that side of the room (of `cell`, for a hero who walked into another room alone) has a door.
        internal Side? EdgeDoor(PlayerController hero, string cell = null)
        {
            if (!hero || hero.EdgePushFor < DoorWalk.EdgePushSeconds) return null;
            var side = hero.EdgeSide < 0 ? Side.Left : Side.Right;
            var s = CampaignState.Current;
            return (cell == null ? s.MazeOpenDoors() : s.MazeDoors(cell)).Exists(d => d.side == side) ? side : null;
        }

        internal static float SideDoorX(Side side) => side == Side.Left ? LeftDoorX : RightDoorX;

        /// The door the hero at (x, depth) is standing in, if any: of the party's room, or of `cell` for a hero who walked
        /// into another room alone.
        internal Side? MazeDoorAt(float x, float depth, string cell = null)
        {
            var s = CampaignState.Current;
            foreach (var d in cell == null ? s.MazeOpenDoors() : s.MazeDoors(cell))
            {
                bool inside = d.side switch
                {
                    Side.Left when SideWay.Replaces(d.side) => x <= RoomMinX + SideWay.Leave,
                    Side.Right when SideWay.Replaces(d.side) => x >= RoomMaxX - SideWay.Leave,
                    Side.Left when SideWay.Painted(SideDoorRoom, d.side) => SideWay.AtDoorway(x, depth),
                    Side.Left when DoorWalk.Sideways && !float.IsNaN(DoorWalk.SideWallX) => x <= DoorWalk.SideWallX + 1.1f,   // the lead's sample A: the door in the side wall
                    Side.Left => Mathf.Abs(x - LeftDoorX) <= SideDoorHalf && depth >= DepthBody.MaxDepth - SideDoorDeep,
                    Side.Right => Mathf.Abs(x - RightDoorX) <= SideDoorHalf && depth >= DepthBody.MaxDepth - SideDoorDeep,
                    Side.Up => Mathf.Abs(x - MidX) <= BackDoorHalf && depth >= DepthBody.MaxDepth - .6f,
                    _ => Mathf.Abs(x - MidX) <= BackDoorHalf && depth <= DepthBody.MinDepth + .5f,
                };
                if (inside) return d.side;
            }
            return null;
        }

        /// A hero arrives by the door the party came through (the entry room: dropped in at the usual spot). Co-op heroes
        /// stand side by side: `index` 0, 1, 2, 3 go middle, one way, the other way, further.
        internal void PlaceAtMazeArrival(PlayerController hero, int index = 0)
        {
            if (!MazeDoorsActive && !(CampaignMode && Node.cell != null)) return;
            int by = CampaignState.Current.mazeEnteredBy;
            if (by < 0 || by > 3 || !hero) return;
            var side = (Side)by;
            var at = MazeArrival(side);
            float spread = (index % 2 == 1 ? 1f : -1f) * ((index + 1) / 2);
            if (side == Side.Left || side == Side.Right) { at.x += (side == Side.Left ? 1f : -1f) * index * .7f; at.y -= index * .45f; }
            else at.x += spread * 1.3f;
            hero.Body.x = at.x; hero.Body.depth = at.y;
        }

        /// 迦翌学妹 lets the ladder down: the party (the computer teammates too) climbs into the maze room (第六十六段).
        /// Co-op guests draw the host's ladder from its message (LanWorld.ShareLift).
        void DropInByLadder()
        {
            int by = CampaignState.Current.mazeEnteredBy;
            if (WalksSideDoors && (by == (int)Side.Left || by == (int)Side.Right))
            {   // came through a side door: out of the matching one here, towards the camera (no ladder between side rooms)
                float doorX = by == (int)Side.Left ? LeftDoorX : RightDoorX;
                foreach (var h in Heroes) if (h && h.gameObject.activeInHierarchy && h.IsAlive)
                {
                    if (SideWay.Painted(CurrentRoom, (Side)by) && by == (int)Side.Left) DoorWalk.OutOfSide(world, h);
                    else if (SideWay.Sideways(CurrentRoom, (Side)by)) DoorWalk.WalkOn(world, h, by == (int)Side.Right);
                    else DoorWalk.Leave(world, h, doorX);
                }
                return;
            }
            if (lan && !LanSession.IsHost) return;
            var party = Heroes.FindAll(h => h && h.gameObject.activeInHierarchy && h.IsAlive);
            if (lan) party.Sort((a, b) => a.LanSeat.CompareTo(b.LanSeat));
            if (party.Count == 0) return;
            SkyLift.Ladder(world, party);
            if (lan) lan.ShareLift(false);
        }

        /// The chapter's last fight is won: the party leaves by the ladder that falls into the room (主创 12-20,
        /// WayUp), not on foot through the next door, which stays shut.
        internal bool LeavesByLadder => CampaignMode && LanMenu.CampPractice == null && !Camp.Here && !MazeDoorsActive &&
            (Node.kind is NodeKind.Interlude or NodeKind.Final || Node.kind == NodeKind.Boss && Node.chapter?.number != 6);   // 特莫拉教堂 leads on through its door

        /// Everyone standing climbs away, each from where it stands; the seconds until the last of them is out of sight.
        /// `hung`: the first of them takes the ladder that hangs there (WayUp).
        internal float ClimbAway(Vector2? hung = null)
        {
            var party = Heroes.FindAll(h => h && h.gameObject.activeInHierarchy && h.IsAlive && !SkyLift.Holding(h));
            if (lan) party.Sort((a, b) => a.LanSeat.CompareTo(b.LanSeat));
            else if (party.Remove(Player)) party.Insert(0, Player);
            if (party.Count > 0) SkyLift.Up(world, party, hung);
            return SkyLift.UpTime(party.Count);
        }

        /// Leaving in the middle of a run (the pause page's way out): in a room of the run, up and able to climb.
        internal bool CanClimbOut => CampaignMode && LanMenu.CampPractice == null && !Camp.Here && !Completed &&
            !(Story && Story.Showing);

        /// Off from the landing pad: this machine's party boards the ornithopter (CampFlight).
        internal List<CampFlight.Place> BoardFlight()
        {
            var there = new List<CampFlight.Place>();
            var party = Heroes.FindAll(h => h && h.gameObject.activeInHierarchy && h.IsAlive);
            // whoever stands nearest to the ladders goes first, so that nobody crosses the whole pad in a blink
            party.Sort((a, b) => Mathf.Abs(a.X - CampFlight.LadderX).CompareTo(Mathf.Abs(b.X - CampFlight.LadderX)));
            foreach (var h in party) there.Add(new CampFlight.Place { hero = h.CharIndex, x = h.X, depth = h.Depth });
            CampFlight.Begin(this, there);
            return there;
        }

        /// After a fall the claw brings the party back to the camp and throws it on the landing pad.
        void ThrownOnThePad()
        {
            if (!SkyLift.CarriedOff || (lan && !LanSession.IsHost)) return;
            SkyLift.CarriedOff = false;
            if (Camp.GateOpen) return;   // a new save comes in on foot
            var party = Heroes.FindAll(h => h && h.gameObject.activeInHierarchy && h.IsAlive);
            if (lan) party.Sort((a, b) => a.LanSeat.CompareTo(b.LanSeat));
            if (party.Count == 0) return;
            for (int i = 0; i < party.Count; i++)
            {
                var at = CampPad.Landing(i);
                party[i].Teleport(at.x, at.y, 1f);
            }
            SkyLift.Throw(world, party);
            if (lan) lan.ShareLift(true);   // in the camp a claw throws (LanWorld.ReceiveLift)
        }

        readonly Dictionary<Side, string> mazeDoorTargets = new();
        // the voters at each door as dots of gold paint on its floor, one a hero (list 5: no vote banner, 清点 迷10)
        readonly Dictionary<Side, SpriteRenderer[]> mazeDoorDots = new();
        static readonly Color VoteDot = new(1f, .84f, .4f, 1f);
        const float DotHalf = .3f, DotStep = .7f;

        /// The doors of the room this machine shows (`cell`, null = the party's room), as glows on the floor.
        void BuildMazeDoors(string cell = null)
        {
            foreach (var g in mazeDoorGlows.Values) if (g) Destroy(g.gameObject);
            foreach (var mk in mazeDoorMarkers.Values) if (mk) Destroy(mk.gameObject);
            foreach (var dots in mazeDoorDots.Values) foreach (var dot in dots) if (dot) Destroy(dot.gameObject);
            mazeDoorGlows.Clear(); mazeDoorTargets.Clear(); mazeDoorMarkers.Clear(); mazeDoorDots.Clear();
            if (mazeNoDoor) Destroy(mazeNoDoor.gameObject);
            mazeNoDoor = null;
            foreach (var t in mazeShutDoors) if (t) Destroy(t.gameObject);
            mazeShutDoors.Clear(); mazeStanding.Clear();
            if (sideWays) Destroy(sideWays.gameObject);
            if (door) door.enabled = true;
            if (!MazeDoorsActive) return;
            var s = CampaignState.Current;
            string painting = cell == null ? CurrentRoom : s.MazeNodeAt(cell).room;
            SideDoorRoom = painting;
            SideWay.For(painting);
            var here = cell ?? s.MazeCell;
            var layout = s.Layout;
            // a side door a change opened is the chapter's own door alone (第 1 章: the fire door), once it is drawn: the
            // room's painted door, its lamp and its frame are not laid there
            var own = new HashSet<Side>();
            // the door this room's trigger will open, standing shut in the wall from the start (第 1 章火警)
            // (第 2–6 章: only a door to open, no planShut)
            bool planned = layout.planCell == here && layout.planOpen != "";
            Side? planOpen = planned ? SidesOf(here, new List<string> { MazeLayout.Pair(here, layout.planOpen) })[0] : null;
            Side? planShut = planned && layout.planShut != "" ? SidesOf(here, new List<string> { MazeLayout.Pair(here, layout.planShut) })[0] : null;
            MazeMind.RoomSun(world, layout.planKind == MazeShifts.Open ? planOpen : null);   // 第 6 章: the sun rests on the wall
            // the door of a pair that did not move stays as it stood (第 2–6 章)
            var idleOpen = new HashSet<Side>(); var idleShut = new HashSet<Side>();
            foreach (var e in layout.idle)
            {
                var p = e.Split('|');
                if (p.Length != 3 || p[0] != here) continue;
                var at = SidesOf(here, new List<string> { MazeLayout.Pair(here, p[1]) });
                if (at.Count > 0) (p[2] == "open" ? idleOpen : idleShut).Add(at[0]);
            }
            sideWays = new GameObject("Side ways").transform;
            sideWays.SetParent(world, false);
            if (SideWay.Now == SideWay.Way.Mixed) foreach (var extra in SideWay.Extra) SideWay.Lay(sideWays, painting, s.chapter, extra, false);
            var shown = cell == null ? s.MazeOpenDoors() : s.MazeDoors(cell);
            if (SideWay.Now == SideWay.Way.Painted) foreach (var more in SideWay.Extra) if (!shown.Exists(d => d.side == more)) shown.Add((more, here));   // a picture of a room with all its doors; it leads nowhere
            // a painted side door that stands shut: one this room's trigger will open, or one shut for the chapter
            var closed = new HashSet<Side>();
            foreach (var side in new[] { Side.Left, Side.Right })
            {
                if (shown.Exists(d => d.side == side) || !DoorPaint.HasShut(painting, side)) continue;
                var (cr, cc) = MazeDeal.Parse(here);
                if (planOpen == side || idleOpen.Contains(side) || layout.shut.Contains(MazeLayout.Pair(here, MazeDeal.Key(cr, cc + (side == Side.Right ? 1 : -1))))) closed.Add(side);
            }
            foreach (var side in closed) if (side == Side.Left || SideWay.Barred) SideWay.Lay(sideWays, painting, s.chapter, side, true);
            PerspectiveFloor.BareLeft(world, SideWay.Painted(painting, Side.Left) && (closed.Contains(Side.Left) || shown.Exists(d => d.side == Side.Left)));
            foreach (var d in shown)
            {
                mazeDoorTargets[d.side] = d.to;
                SideWay.Lay(sideWays, painting, s.chapter, d.side, true);
                if (SideWay.Replaces(d.side) && SideWay.Now != SideWay.Way.Painted) own.Add(d.side);
                if (d.side is Side.Left or Side.Right && layout.opened.Contains(MazeLayout.Pair(here, d.to)) && DoorShift.HasArt(s.chapter, d.side, false)) own.Add(d.side);
                // the door's reach as barrier walls standing on its inner edges (the lead, list 5 no. 6): a veil with no thickness,
                // its foot on the floor and fading upward and at every end; TickMazeDoors only tints them
                float lo = DepthBody.MinDepth, hi = DepthBody.MaxDepth;
                float mouth = d.side == Side.Right ? RoomMaxX - 1.9f : RoomMinX + 1.9f;
                SpriteRenderer glow = d.side switch
                {
                    Side.Left when SideWay.Painted(painting, d.side) => BarrierWall.Box(world, "MazeDoor-" + d.side, RoomMinX - 30f, RoomMinX - 29f, hi - 1f, hi, true, false, false, false, Color.clear),   // its light is painted on the floor
                    Side.Left or Side.Right when SideWay.Replaces(d.side) => BarrierWall.Box(world, "MazeDoor-" + d.side, mouth - .8f, mouth + .8f, hi - 1.5f, hi - .9f, true, false, true, true, Color.clear),
                    Side.Left => BarrierWall.Box(world, "MazeDoor-" + d.side, LeftDoorX - SideDoorHalf, LeftDoorX + SideDoorHalf, hi - SideDoorDeep, hi, true, false, true, true, Color.clear),
                    Side.Right => BarrierWall.Box(world, "MazeDoor-" + d.side, RightDoorX - SideDoorHalf, RightDoorX + SideDoorHalf, hi - SideDoorDeep, hi, true, false, true, true, Color.clear),
                    Side.Up => BarrierWall.Box(world, "MazeDoor-" + d.side, MidX - BackDoorHalf, MidX + BackDoorHalf, hi - .6f, hi, true, false, true, true, Color.clear),
                    _ => BarrierWall.Box(world, "MazeDoor-" + d.side, MidX - BackDoorHalf, MidX + BackDoorHalf, lo, lo + .5f, false, true, true, true, Color.clear),
                };
                mazeDoorGlows[d.side] = glow;
                // the door's own marker in this chapter's material (frame or pillars, list 5 no. 7); its light says the state
                var marker = own.Contains(d.side) ? null : DoorMarker.Build(world, d.side, s.chapter, door ? door.transform.position.x : ExitX - 1.1f, painting);
                if (marker) mazeDoorMarkers[d.side] = marker;
                if (door && d.side == Side.Right && SideWay.Painted(painting, Side.Right)) door.enabled = false;   // the board tells instead of the exit lamp
                mazeDoorDots[d.side] = VoteDots(d.side, lo, hi);
            }
            // the room's own doorway goes under the chapter's door where none is laid as a door: an up or down door that
            // will open, and one shut for the chapter (a down door's flaps lie over the stairs' mouth; what is painted
            // in the wall's middle would show over a shut up door)
            var underSides = new List<Side>();
            foreach (var side in new[] { Side.Up, Side.Down })
            {
                if (mazeDoorTargets.ContainsKey(side)) continue;
                var (ur, uc) = MazeDeal.Parse(here);
                string pairTo = MazeLayout.Pair(here, MazeDeal.Key(ur + (side == Side.Up ? -1 : 1), uc));
                if (((planOpen == side || idleOpen.Contains(side)) && DoorShift.HasArt(s.chapter, side, false)) || (layout.shut.Contains(pairTo) && DoorShift.HasArt(s.chapter, side, true))) underSides.Add(side);
            }
            DoorPaint.ClearFor(world, painting, side => (mazeDoorTargets.ContainsKey(side) && !own.Contains(side)) || underSides.Contains(side) || closed.Contains(side));
            // every room is painted with a door at its right end: without one here, the plain wall and no lamp
            if (closed.Contains(Side.Right)) { if (door) door.enabled = false; }
            else if ((!mazeDoorTargets.ContainsKey(Side.Right) || own.Contains(Side.Right)) && (mazeNoDoor = DoorPaint.LayNoDoor(world, painting)) && door) door.enabled = false;
            foreach (var side in underSides)
            {   // unlit: its lamps come on when it is a door
                var under = new GameObject("MazeDoorPlan-" + side).transform;
                under.SetParent(world, false);
                if (DoorPaint.Lay(under, painting, side))
                {
                    foreach (var sr in under.GetComponentsInChildren<SpriteRenderer>()) if (sr.name == "light") sr.enabled = false;
                    mazeShutDoors.Add(under);
                }
                else Destroy(under.gameObject);
            }
            // the chapter's own doors standing (once they are drawn): shut for the chapter, opened for the chapter, and
            // the two this room's trigger will move; the ones changing this moment play (ChangeMazeDoors)
            var (hr, hc) = MazeDeal.Parse(here);
            for (int i = 0; i < 4; i++)
            {
                var side = (Side)i;
                var to = MazeDeal.Key(hr + (side == Side.Up ? -1 : side == Side.Down ? 1 : 0), hc + (side == Side.Right ? 1 : side == Side.Left ? -1 : 0));
                string pair = MazeLayout.Pair(here, to);
                bool has = mazeDoorTargets.ContainsKey(side);
                Transform stands = null;
                if (closed.Contains(side) || (playOpen.Contains(side) && DoorPaint.HasShut(painting, side)))
                {   // the room's own shut door over the open one: it comes when that shuts and goes when it opens
                    stands = DoorPaint.LayShut(world, painting, side);
                    if (playShut.Contains(side)) DoorShift.Fade(stands.gameObject, 0f, 1f, thenGone: false, PlayAt(side, true));
                    else if (playOpen.Contains(side)) DoorShift.Fade(stands.gameObject, 1f, 0f, thenGone: true, PlayAt(side, false));
                }
                else if (!has && layout.shut.Contains(pair))
                    stands = playShut.Contains(side) ? DoorShift.Play(world, s.chapter, side, true, PlayAt(side, true)) : DoorShift.Lay(world, s.chapter, side, true, last: true);
                else if (has && layout.opened.Contains(pair))
                    stands = playOpen.Contains(side) ? DoorShift.Play(world, s.chapter, side, false, PlayAt(side, false)) : DoorShift.Lay(world, s.chapter, side, false, last: true);
                else if (has && (planShut == side || idleShut.Contains(side))) stands = DoorShift.Lay(world, s.chapter, side, true, last: false);
                else if (!has && (planOpen == side || idleOpen.Contains(side))) stands = DoorShift.Lay(world, s.chapter, side, false, last: false);
                if (stands)
                {
                    if (stands.TryGetComponent<SpriteRenderer>(out var doorArt)) doorArt.color = DoorShift.Tint(painting, s.chapter, assets && assets.Room(painting) ? assets.Room(painting).floorColor : Color.clear);
                    mazeShutDoors.Add(stands);
                    mazeStanding[side] = stands;
                }
            }
        }
        // the chapter's own doors standing in this room, by side (CrackMazeDoor)
        readonly Dictionary<Side, Transform> mazeStanding = new();

        /// The side of this room the door its trigger will open stands on (shut, from the moment the party came in).
        internal Side? MazePlanSide
        {
            get
            {
                var s = CampaignState.Current;
                if (s == null || !s.UsesMaze || !MazeShifts.PlannedOpen(s)) return null;
                var at = SidesOf(s.MazeCell, new List<string> { MazeLayout.Pair(s.MazeCell, s.Layout.planOpen) });
                return at.Count > 0 ? at[0] : null;
            }
        }

        /// The door standing shut on `side` opens a crack, stays so for `hold` seconds and falls shut again (第 5 章:
        /// 奥内齐 slips in with the key; 主创 12-22: 「门为他开一条缝，他钻进去，门在身后关死」). Each machine plays its own.
        internal void CrackMazeDoor(Side side, float hold)
        {
            if (!mazeStanding.TryGetValue(side, out var t) || !t || !t.TryGetComponent<DoorFrames>(out var f)) return;
            float open = f.Crack(side == Side.Down ? .18f : .4f, side == Side.Down ? .27f : .5f, hold);
            int chapter = CampaignState.Current.chapter;
            float x = MazeDoorSpot(side).x;
            GameAudio.At(DoorShift.OpenCue(chapter), x, 1.3f, 0f, .7f);
            GameAudio.At(DoorShift.ShutCue(chapter), x, .85f, open + hold + .08f, 1.25f);
            DoorShift.After(world, open + hold + .1f, () => GameFeel.Shake(.12f, .18f));
        }
        readonly List<Side> playShut = new(), playOpen = new();
        // when each changing door starts to move, seconds from the change (one after the other, each on screen: ShowMazeShift)
        readonly Dictionary<(Side side, bool shut), float> playAt = new();
        float PlayAt(Side side, bool shut) => playAt.TryGetValue((side, shut), out float at) ? at : 0f;

        /// The doors standing in this room are laid again from the maze as it is (a guest: the host decided which doors
        /// this room's alarm will move).
        internal void DevRelayDoors() { if (MazeDoorsActive) BuildMazeDoors(); }
        internal void RelayMazeDoors() { if (MazeDoorsActive && !Completed) BuildMazeDoors(); }

        /// A change shut and opened doors of the room this machine shows (ShowMazeShift): the doors are built again from the
        /// maze as it is now, and the ones that changed go or come where they stand instead of at once.
        void ChangeMazeDoors(List<Side> opened, List<Side> shut)
        {
            int chapter = CampaignState.Current.chapter;
            foreach (var side in shut)
                if (mazeDoorMarkers.TryGetValue(side, out var mk) && mk)
                {   // its painted doorway fades where it stands; BuildMazeDoors no longer knows it
                    mazeDoorMarkers.Remove(side);
                    mk.Light(0f);
                    DoorShift.Fade(mk.gameObject, 1f, DoorPaint.HasShut(SideDoorRoom, side) ? 1f : 0f, thenGone: true, PlayAt(side, true));   // or lies there until its shut door covers it
                }
            bool ownRight = opened.Contains(Side.Right) && DoorShift.HasArt(chapter, Side.Right, false);
            if (opened.Contains(Side.Right) && mazeNoDoor && !ownRight) { DoorShift.Fade(mazeNoDoor.gameObject, 1f, 0f, thenGone: true, PlayAt(Side.Right, false)); mazeNoDoor = null; }
            playShut.Clear(); playOpen.Clear();
            playShut.AddRange(shut); playOpen.AddRange(opened);
            BuildMazeDoors();   // the chapter's own doors of the sides that changed play from their first frame
            playShut.Clear(); playOpen.Clear();
            foreach (var side in opened)
                if (!DoorShift.HasArt(chapter, side, false) && !DoorPaint.HasShut(SideDoorRoom, side) && mazeDoorMarkers.TryGetValue(side, out var mk) && mk) DoorShift.Fade(mk.gameObject, 0f, 1f, thenGone: false, PlayAt(side, false));
            if (shut.Contains(Side.Right) && mazeNoDoor) DoorShift.Fade(mazeNoDoor.gameObject, 0f, 1f, thenGone: false, PlayAt(Side.Right, true));
            // without the chapter's own doors: the stand-in
            foreach (var side in shut) if (!DoorShift.HasArt(chapter, side, true)) DoorShift.Play(world, chapter, side, shut: true, PlayAt(side, true));
            foreach (var side in opened) if (!DoorShift.HasArt(chapter, side, false)) DoorShift.Play(world, chapter, side, shut: false, PlayAt(side, false));
        }

        /// The sides this machine draws a door on now (the checks).
        internal List<Side> MazeDoorSidesShown => new List<Side>(mazeDoorTargets.Keys);

        /// Four paint dots on the door's floor, hidden until heroes vote for it: down the depth inside a side door's reach,
        /// across a back or front door. Each machine draws them from the vote it shows (ShownVote), no message of their own.
        SpriteRenderer[] VoteDots(Side side, float lo, float hi)
        {
            var dots = new SpriteRenderer[MazeVoteDots];
            float mid = (lo + hi) / 2f;
            for (int n = 0; n < dots.Length; n++)
            {
                float off = (n - (dots.Length - 1) / 2f) * DotStep;
                (float x, float depth) = side switch
                {
                    Side.Left => (LeftDoorX + off, hi - .3f),
                    Side.Right => (RightDoorX + off, hi - .3f),
                    Side.Up => (MidX + off, hi - .3f),
                    _ => (MidX + off, lo + .25f),
                };
                dots[n] = FloorDecal.NewItemMark(world, x, depth, DotHalf, VoteDot, -18);
                dots[n].name = $"MazeVote-{side}-{n}";
                dots[n].enabled = false;
            }
            return dots;
        }

        const int MazeVoteDots = 4;   // co-op is four at most

        void ShowVoteDots(Side side, int voters)
        {
            if (!mazeDoorDots.TryGetValue(side, out var dots)) return;
            for (int n = 0; n < dots.Length; n++) if (dots[n]) dots[n].enabled = n < voters;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// A pretend vote for the first open door with `voters` heroes at `progress` (DevApi mazevote; 0 clears it),
        /// to look at the door's light and dots alone. Returns the door's side, or null with no door.
        internal string DevMazeVote(int voters, float progress)
        {
            foreach (var (side, to) in mazeDoorTargets)
            {
                if (voters <= 0) { ShowMazeVote(null); return side.ToString(); }
                var vote = new MazeVote();
                vote.Target[0] = to; vote.Side[0] = (int)side; vote.Voters[0] = voters; vote.Progress[0] = progress;
                ShowMazeVote(vote);
                return side.ToString();
            }
            return null;
        }
#endif

        /// The co-op door vote as this machine last heard it (the host's own, or the host's message on a guest); null alone.
        internal MazeVote ShownVote { get; private set; }

        internal void TickMazeDoors()
        {
            if (mazeDoorGlows.Count == 0) return;
            // 主创 12-22: the flat colour laid on the floor before a door is gone at all four (「地灯要，但是青红色块不要」),
            // and a door voted for is no brighter. Every light a painted lamp throws (the patches' light layers, wall and
            // floor) stays: dark until the room is won, then lit, in the colour of what lies behind the door (DoorLight)
            foreach (var (side, g) in mazeDoorGlows)
            {
                if (!g) continue;
                mazeDoorTargets.TryGetValue(side, out var leads);
                if (mazeDoorMarkers.TryGetValue(side, out var lamps) && lamps && lamps.Tell(DoorLight.Of(side, leads)))
                {
#if DEVELOPMENT_BUILD
                    if (LanSession.Active) Debug.Log($"[DoorLight] {ViewCell} {side} to {leads}: {DoorLight.Of(side, leads)}");   // the machines' logs are compared (lan_playtest.py maze, campaign)
#endif
                }
                int i = ShownVote != null && mazeDoorTargets.TryGetValue(side, out var to) ? ShownVote.SlotOf(to) : -1;
                if (Cleared && i >= 0 && ShownVote.Voters[i] > 0)
                {   // a door being voted for shows its voters' dots only
                    BarrierWall.Tint(g, Color.clear);
                    if (mazeDoorMarkers.TryGetValue(side, out var voted) && voted) voted.Light(.42f);
                    ShowVoteDots(side, ShownVote.Voters[i]);
                }
                else
                {
                    BarrierWall.Tint(g, Color.clear);
                    if (mazeDoorMarkers.TryGetValue(side, out var mk) && mk) mk.Light(Cleared ? .42f : 0f);
                    ShowVoteDots(side, 0);
                }
            }
        }

        /// Show the door vote: the doors' glow and the scope (MazeMiniMap); no banner (第五张清单删字).
        internal void ShowMazeVote(MazeVote vote)
        {
            ShownVote = vote;
            NoteNewVotes(vote);
        }

        readonly HashSet<string> votedRooms = new(), stillVoted = new();
        /// A room newly voted for comes up on the scope's strip as co-op talk (ScopeNews; not again for a few seconds
        /// when the voter steps out and back in).
        void NoteNewVotes(MazeVote vote)
        {
            stillVoted.Clear();
            for (int i = 0; vote != null && i < MazeVote.Slots; i++)
            {
                if (vote.Voters[i] <= 0 || vote.Target[i] == null || vote.Target[i] == CampPad.Target) continue;
                stillVoted.Add(vote.Target[i]);
                // this machine's own vote is no news from outside: the amber lamp answers it (MazeMiniMap.TickMates)
                bool own = vote.Voters[i] == 1 && LanSession.Active && vote.BySeat[LanSession.LocalSeat] == i;
                if (!own && !votedRooms.Contains(vote.Target[i]))
                    ScopeNews.PostQuiet(ScopeNews.Kind.Talk, $"有人投票去 {vote.Target[i]}（往{CampaignState.SideName[vote.Side[i]]}）", 6f);
            }
            votedRooms.Clear(); votedRooms.UnionWith(stillVoted);
        }

        /// The solo hero may leave this maze room now, by a door or from the scope.
        /// A boss check or film is on in this cleared room (BossCheck): nobody walks out of its open doors.
        internal bool DoorsHeld;
        bool SoloMayLeave => !DoorsHeld && Cleared && !Completed && Player.IsAlive && !SkyLift.Holding(Player) && !(Story && Story.Showing);

        /// This machine's player picks a room to go to on the raised scope: solo out of a cleared room, as by its doors
        /// (主创 12-22); co-op by a vote (LanWorld.CanScopeVote).
        internal bool ScopeTravels => LanSession.Active ? LanWorld.CanScopeVote : MazeDoorsActive && SoloMayLeave;

        /// The solo hero goes to `cell`, picked on the scope: saved, and the room loads. False: it may not go there.
        internal bool ScopeTravel(string cell)
        {
            if (LanSession.Active || !ScopeTravels) return false;
            KeepFloorGear(CampaignState.Current);   // as when he walks out (TickMazeExit)
            if (!CampaignState.Current.MazeTravel(cell)) return false;
            advanceIn = MazeMiniMap.TravelSeconds;   // the scope's light sweeps the way, 迦翌 answers, then the room
            Completed = true;
            return true;
        }

        /// The solo hero walked into an open door of a cleared maze room: save the move and load the neighbour.
        void TickMazeExit()
        {
            if (!SoloMayLeave) return;
            var side = MazeDoorAt(Player.Body.x, Player.Body.depth) ?? EdgeDoor(Player);
            if (side == null) return;
            KeepFloorGear(CampaignState.Current);   // what lies here stays with the room (Gear/GearDropping.cs)
            if (!CampaignState.Current.MazeMove(side.Value)) return;
            advanceIn = .75f;   // the hero walks out through the door; no banner (第五张清单删字)
            if (side is Side.Left or Side.Right)
            {   // back to the camera, into the painted doorway (DoorWalk), then the next room
                advanceIn = DoorWalk.EnterSeconds(Player, SideDoorX(side.Value)) + .1f;
                if (SideWay.Painted(SideDoorRoom, side.Value) && side == Side.Left) { advanceIn = DoorWalk.SideSeconds(Player); DoorWalk.IntoSide(world, Player); }
                else if (SideWay.Sideways(SideDoorRoom, side.Value)) { advanceIn = DoorWalk.OffSeconds; DoorWalk.WalkOff(world, Player, side == Side.Right); }
                else DoorWalk.Enter(world, Player, SideDoorX(side.Value));
            }
            Completed = true;
        }

        string shownRoomCell;
        /// Co-op 分头行动: this machine's player walked alone into another cleared room (or back): show that room's painted
        /// look and its doors around the actors, without reloading the scene the party's room runs in. The party room's
        /// own things (drops, merchant, the other heroes) are hidden meanwhile by LanWorld.
        internal void ShowMazeRoom(string cell)
        {
            var s = CampaignState.Current;
            bool home = cell == null || cell == s.MazeCell;
            string key = home ? null : cell;
            if (key == shownRoomCell || !backdrop) return;
            shownRoomCell = key;
            string room = home ? CurrentRoom : s.MazeNodeAt(cell).room;
            var art = assets ? assets.Room(room) : null;
            if (art && art.HasArt)
            {
                Destroy(backdrop.gameObject);
                backdrop = new GameObject("背景").transform;
                backdrop.SetParent(world, false);
                var painted = PaintedRoom.Build(art, backdrop, ExitX);
                parallax = painted.parallax; door = painted.doorLamp;
                if (Cleared && door) door.color = new Color32(0x7F, 0xE0, 0xC8, 0xFF);
            }
            BuildMazeDoors(key);
        }

        /// A room cleared before, walked back into: doors open, no clear sound, no rewards again.
        void OpenQuietly()
        {
            Cleared = true;
            if (door) door.color = new Color32(0x7F, 0xE0, 0xC8, 0xFF);
            PlaceBystanders(Gathering.Exit);   // the rest of the four already wait here, as in any cleared room
        }
    }
}
