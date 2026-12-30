using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Co-op in the maze (planning/地牢关卡与装备-2026-12-17.md §九 阶段 2 「联机进迷宫」). The maze itself needs no
    /// message: its seed is part of the voyage every guest gets, so each machine deals the same rooms (MazeDeal).
    ///
    /// 分头行动 (主创 第七段, 霓虹深渊-style): once the party's room is cleared, each player may walk alone through its
    /// doors into rooms that are already open (MazeCanWalkInto) and climbs down the ladder there. The scene keeps running
    /// the party's room; a player elsewhere only walks and jumps (no fighting, picking up, trading or vehicles), and each
    /// machine shows the room its own player is in: that room's painted look and doors (LevelDirector.ShowMazeRoom), the
    /// heroes standing there, and nothing of the party room's things. A door into a room not yet open is a vote for it,
    /// from whichever room the voter stands in (MazeVote); when one has read to the end, the whole party goes there
    /// together (LanProgress.MazeMove) and comes down the ladder — so fights, and the maze's transforms, always find the
    /// party in one room. A player standing in another room than the party's may instead vote from the raised scope
    /// (主创 「不在这间房的人用示波器投」, MazeMiniMap): a room behind any open room's door, counted like a door vote.
    public sealed partial class LanWorld
    {
        [Serializable] sealed class VoteData
        {
            public int epoch;
            public string[] target = new string[MazeVote.Slots];
            public int[] side = new int[MazeVote.Slots], voters = new int[MazeVote.Slots], bySeat, seatSide;
            public string[] seatFrom;
            public float[] progress = new float[MazeVote.Slots];
        }
        [Serializable] sealed class LiftData { public int epoch; public bool claw, up, hung; public int seat = -1; public float x, depth; }
        [Serializable] sealed class CellsData { public int epoch; public string[] cells = new string[4]; }
        [Serializable] sealed class ScopeData { public int epoch; public string cell = ""; }

        readonly MazeVote vote = new();
        float nextVoteSend;
        bool voteSent;

        /// Where each seat stands when the party has split up: null = the party's room (the scene's own).
        readonly string[] seatCell = new string[4];

        string CellOf(int seat) => Valid(seat) && seatCell[seat] != null ? seatCell[seat] : LanProgress.Campaign.MazeCell;
        /// The room this machine shows: its own player's.
        internal string LocalCell => CellOf(LanSession.LocalSeat);
        /// The side of the door this seat votes at, if that door is in the room this machine shows; else -1.
        internal static int VoteSideHere(MazeVote v, int seat) =>
            Current && v != null && v.Votes(seat) && (v.SeatFrom[seat] ?? LanProgress.Campaign.MazeCell) == Current.LocalCell ? v.SeatSide[seat] : -1;
        /// The room a seat stands in, as this machine knows it.
        internal string CellOfSeat(int seat) => CellOf(seat);
        /// This seat walked into another room alone and is not in the party's room.
        internal static bool Away(int seat) => Current && Valid(seat) && Current.seatCell[seat] != null;
        /// Every online player stands in the party's room (迷宫变换 waits for that).
        internal bool PartyTogether
        {
            get { for (int seat = 0; seat < 4; seat++) if (Online(seat) && seatCell[seat] != null) return false; return true; }
        }

        /// The rooms every online player stands in (a maze change leaves them as they are).
        internal static List<string> AllCells()
        {
            var list = new List<string>();
            if (!Current || !LanSession.Active || !LanProgress.Campaign.UsesMaze) return list;
            for (int seat = 0; seat < 4; seat++) if (Online(seat)) list.Add(Current.CellOf(seat));
            return list;
        }

        /// The room a teammate stands in; null for this player and for a seat not online.
        internal static string MateCell(int seat) =>
            Current && LanSession.Active && LanProgress.Campaign.UsesMaze && seat != LanSession.LocalSeat && Online(seat) ? Current.CellOf(seat) : null;
        /// The rooms the other online players stand in (the scope's teammate dots).
        internal static List<string> MateCells()
        {
            var list = new List<string>();
            if (!Current || !LanSession.Active || !LanProgress.Campaign.UsesMaze) return list;
            for (int seat = 0; seat < 4; seat++)
                if (seat != LanSession.LocalSeat && Online(seat)) list.Add(Current.CellOf(seat));
            return list;
        }

        /// The host's doors, each frame of a cleared maze room: a door into an open room takes its player there alone; a
        /// door into any other room is a vote for it. True once the party is leaving.
        bool TickMazeVote()
        {
            bool open = level.Cleared && !(level.Story && level.Story.Showing) && AllOnline(loaded) && LanProgress.CanAdvance;
            var ballots = new List<MazeVote.Ballot>();
            var s = LanProgress.Campaign;
            if (open)
                for (int seat = 0; seat < 4; seat++)
                {
                    var p = players[seat];
                    if (!Available(p) || SkyLift.Holding(p)) continue;
                    string here = seatCell[seat];
                    if (ScopeBallot(seat, here, s, out var fromScope)) { ballots.Add(fromScope); continue; }
                    var side = level.MazeDoorAt(p.X, p.Depth, here);
                    if (side == null && level.EdgeDoor(p, here) is { } pushed)
                    {   // pushed into the room's end: drawn up to stand in that door (主创 12-21), the vote follows
                        DoorWalk.Approach(level.transform, p, LevelDirector.MazeDoorSpot(pushed).x);
                        continue;
                    }
                    if (side == null) continue;
                    var door = s.MazeDoors(here ?? s.MazeCell).Find(d => d.side == side.Value);
                    if (door.to == null) continue;
                    if (s.MazeCanWalkInto(door.to)) WalkAlone(seat, side.Value, door.to);
                    else ballots.Add(new MazeVote.Ballot(door.to, (int)side.Value, here, seat));
                }
            int won = vote.Tick(ballots, Time.unscaledDeltaTime);
            level.ShowMazeVote(vote);
            level.TickMazeDoors();
            if (won >= 0 && LanProgress.MazeMove((CampaignState.MazeSide)vote.Side[won], vote.From[won]))
            {
                vote.Clear();
                SendVote(true);
                Reload();
                return true;
            }
            SendVote(false);
            return sceneLeaving;
        }

        /// The camp's landing pad, each frame: who is aboard counts down to the party's departure like a door vote.
        bool TickPad()
        {
            if (CampFlight.Running) return TickFlight();
            bool open = level.Cleared && !(level.Story && level.Story.Showing) && AllOnline(loaded) && LanProgress.CanAdvance;
            var ballots = new List<MazeVote.Ballot>();
            foreach (var p in players)
                if (open && Available(p) && CampPad.Aboard(p)) ballots.Add(new MazeVote.Ballot(CampPad.Target, 0, null));
            int won = vote.Tick(ballots, Time.unscaledDeltaTime);
            level.ShowMazeVote(vote);
            if (won >= 0)
            {
                vote.Clear();
                SendVote(true);
                TakeOff();
                return sceneLeaving;
            }
            SendVote(false);
            return sceneLeaving;
        }

        [Serializable] sealed class FlightData { public int epoch; public bool off; public int[] hero; public float[] x, depth; }
        [Serializable] sealed class PlaneData { public int epoch; public float x, depth; }
        readonly bool[] flightSkips = new bool[4];

        /// The vote has read through: every machine plays the boarding (CampFlight) from where the host's heroes stand, and
        /// the party leaves at its end, or as soon as everyone online has pressed to skip it (as with a story page).
        void TakeOff()
        {
            Array.Clear(flightSkips, 0, 4);
            var there = level.BoardFlight();
            LanSession.Broadcast("world.flight", JsonUtility.ToJson(new FlightData { epoch = LanSession.RoomEpoch,
                hero = there.ConvertAll(p => p.hero).ToArray(), x = there.ConvertAll(p => p.x).ToArray(), depth = there.ConvertAll(p => p.depth).ToArray() }));
        }

        bool TickFlight()
        {
            if (!CampFlight.Over && !AllOnline(flightSkips)) return sceneLeaving;
            if (LanProgress.Advance()) { Reload(); return true; }
            CampFlight.Cancel();   // not saved: they stand on the pad again
            LanSession.Broadcast("world.flight", JsonUtility.ToJson(new FlightData { epoch = LanSession.RoomEpoch, off = true }));
            return sceneLeaving;
        }

        void ReceiveFlight(string json)
        {
            var data = JsonUtility.FromJson<FlightData>(json);
            if (data == null || data.epoch != LanSession.RoomEpoch) return;
            if (data.off) { CampFlight.Cancel(); return; }
            if (data.hero == null || data.x?.Length != data.hero.Length || data.depth?.Length != data.hero.Length) return;
            var there = new List<CampFlight.Place>();
            for (int i = 0; i < data.hero.Length; i++) there.Add(new CampFlight.Place { hero = data.hero[i], x = data.x[i], depth = data.depth[i] });
            CampFlight.Begin(level, there);
        }

        /// This machine's player wants to skip the take-off.
        internal static void AskSkipFlight()
        {
            if (!Current) return;
            if (LanSession.IsHost) Current.flightSkips[0] = true;
            else LanSession.SendHost("world.flightskip", JsonUtility.ToJson(new Stamp { epoch = LanSession.RoomEpoch }));
        }

        /// The keys are this machine's: its window is in front (or a check's devices drive it).
        internal static bool Listening
        {
            get
            {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                if (TestDevicesDrive) return true;
#endif
                return Application.isFocused;
            }
        }

        /// This machine shows the room the party is in (alone, always).
        internal static bool PartyRoomShown => !LanSession.Active || !Current || !Away(LanSession.LocalSeat);

        /// The host's crates are on their way: the guests in that room see the plane too.
        internal static void SharePlane(float x, float depth)
        {
            if (LanSession.IsHost && LanSession.InGame)
                LanSession.Broadcast("world.plane", JsonUtility.ToJson(new PlaneData { epoch = LanSession.RoomEpoch, x = x, depth = depth }));
        }

        void ReceivePlane(string json)
        {
            var data = JsonUtility.FromJson<PlaneData>(json);
            if (data != null && data.epoch == LanSession.RoomEpoch && PartyRoomShown) PlanePass.Begin(level.WorldRoot, data.x, data.depth);
        }

        /// One player goes through a door alone into an open room, and climbs down the ladder there.
        void WalkAlone(int seat, CampaignState.MazeSide side, string to)
        {
            var p = players[seat];
            var before = (string[])seatCell.Clone();
            seatCell[seat] = to == LanProgress.Campaign.MazeCell ? null : to;
            if (seatCell[seat] == null) scopeBallot[seat] = null;   // walked back to the party: whatever it voted from afar goes
            NoteMoves(before);
            p.LeaveRoom();
            var at = LevelDirector.MazeArrivalSpot(CampaignState.Opposite(side));
            p.Teleport(at.x, at.y, side == CampaignState.MazeSide.Left ? -1f : 1f);
            SkyLift.Ladder(level.transform, new[] { p });
            SendCells();
            LanSession.Broadcast("maze.lift", JsonUtility.ToJson(new LiftData { epoch = LanSession.RoomEpoch, seat = seat }));
            if (seat == LanSession.LocalSeat) level.ShowMazeRoom(LocalCell);
        }

        void SendCells(int toSeat = -1)
        {
            var data = new CellsData { epoch = LanSession.RoomEpoch };
            for (int i = 0; i < 4; i++) data.cells[i] = seatCell[i] ?? "";
            string json = JsonUtility.ToJson(data);
            if (toSeat >= 0) LanSession.SendSeat(toSeat, "maze.cells", json);
            else LanSession.Broadcast("maze.cells", json);
        }

        void ReceiveCells(string json)
        {
            var data = JsonUtility.FromJson<CellsData>(json);
            if (data == null || data.epoch != LanSession.RoomEpoch || data.cells?.Length != 4) return;
            var before = (string[])seatCell.Clone();
            for (int i = 0; i < 4; i++) seatCell[i] = string.IsNullOrEmpty(data.cells[i]) ? null : data.cells[i];
            NoteMoves(before);
            level.ShowMazeRoom(LocalCell);
        }

        /// Ten times a second while anyone stands in a door, and once more when the last one steps out.
        void SendVote(bool now)
        {
            bool any = vote.Any;
            if (!now && (any ? Time.unscaledTime < nextVoteSend : !voteSent)) return;
            nextVoteSend = Time.unscaledTime + .1f;
            voteSent = any;
            var data = new VoteData { epoch = LanSession.RoomEpoch, bySeat = (int[])vote.BySeat.Clone(), seatSide = (int[])vote.SeatSide.Clone(),
                seatFrom = Array.ConvertAll(vote.SeatFrom, from => from ?? "") };
            for (int i = 0; i < MazeVote.Slots; i++)
            {
                data.target[i] = vote.Target[i] ?? ""; data.side[i] = vote.Side[i];
                data.voters[i] = vote.Voters[i]; data.progress[i] = vote.Progress[i];
            }
            LanSession.Broadcast("maze.vote", JsonUtility.ToJson(data), false);
        }

        void ReceiveVote(string json)
        {
            var data = JsonUtility.FromJson<VoteData>(json);
            int n = MazeVote.Slots;
            if (data == null || data.epoch != LanSession.RoomEpoch || data.target?.Length != n || data.side?.Length != n ||
                data.voters?.Length != n || data.progress?.Length != n) return;
            for (int i = 0; i < n; i++)
            {
                vote.Target[i] = string.IsNullOrEmpty(data.target[i]) ? null : data.target[i];
                vote.Side[i] = data.side[i]; vote.Voters[i] = data.voters[i]; vote.Progress[i] = data.progress[i];
            }
            for (int seat = 0; seat < 4; seat++)   // a host without them sends none
            {
                bool told = data.bySeat?.Length == 4 && data.seatSide?.Length == 4 && data.seatFrom?.Length == 4;
                vote.BySeat[seat] = told && data.bySeat[seat] >= 0 && data.bySeat[seat] < n ? data.bySeat[seat] : -1;
                vote.SeatSide[seat] = told ? data.seatSide[seat] : 0;
                vote.SeatFrom[seat] = told && data.seatFrom[seat] != "" ? data.seatFrom[seat] : null;
            }
            level.ShowMazeVote(vote);
        }

        /// The host's ladder (a new maze room; or one player walking alone, `seat`) or claw (the whole party down) also
        /// shows on the guests who see that room.
        internal void ShareLift(bool claw) =>
            LanSession.Broadcast("maze.lift", JsonUtility.ToJson(new LiftData { epoch = LanSession.RoomEpoch, claw = claw }));

        void ReceiveLift(string json)
        {
            var data = JsonUtility.FromJson<LiftData>(json);
            if (data == null || data.epoch != LanSession.RoomEpoch) return;
            var seats = new List<(string, Func<Vector3?>)>();
            for (int seat = 0; seat < 4; seat++)
            {
                if (!Online(seat) || (data.seat >= 0 && seat != data.seat) || CellOf(seat) != LocalCell) continue;
                int s = seat;
                int hero = seatFrames[s]?.character ?? -1;
                seats.Add((hero >= 0 && hero < CharacterDef.Roster.Count ? CharacterDef.Roster[hero].id : null,
                    () => CellOf(s) == LocalCell && (TryShownPlace(s, out var at) || TrySeatState(s, out at, out _, out _)) ? at : null));
            }
            if (data.hung) level.WayUpTaken();
            if (seats.Count > 0) SkyLift.View(level.transform, data.up ? SkyLift.Kind.LadderUp :
                !data.claw ? SkyLift.Kind.LadderDown : Camp.Here ? SkyLift.Kind.ClawThrow : SkyLift.Kind.ClawTake, seats, data.hung ? new Vector2(data.x, data.depth) : null);
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        internal bool TestEnterInterlude(int chapter) { if (!LanProgress.TestEnter("", chapter)) return false; Reload(); return true; }
        internal bool TestEnterCell(string cell) { if (!LanProgress.TestEnter(cell)) return false; Reload(); return true; }
#endif
        readonly float[] climbedAt = new float[4];   // when each seat took the ladder out of a won boss room; 0 = not yet
        bool hostLeaving;

        /// `hung`: up the ladder that hangs there (WayUp); null: one of its own falls beside it.
        void ClimbUp(int seat, Vector2? hung = null)
        {
            SkyLift.Up(level.transform, new[] { players[seat] }, hung);
            var at = hung ?? default;
            LanSession.Broadcast("maze.lift", JsonUtility.ToJson(new LiftData { epoch = LanSession.RoomEpoch, up = true, seat = seat, hung = hung != null, x = at.x, depth = at.y }));
        }

        /// The host: a seat pressed E at the ladder of a won boss room (WayUp).
        internal bool TakeLadder(PlayerController p, WayUp ladder)
        {
            int seat = p.LanSeat;
            if (!Valid(seat) || !Available(p) || !Playing || sceneLeaving || wipe || hostLeaving || !CanExit || climbedAt[seat] != 0f || SkyLift.Holding(p)) return false;
            climbedAt[seat] = Time.time;
            ClimbUp(seat, ladder.Take());
            return true;
        }

        /// Somebody still stands in the room: the ladder falls again (each machine, by what it shows).
        internal static bool AnyoneOnFloor()
        {
            for (int seat = 0; seat < 4; seat++)
                if (Online(seat) && TrySeatState(seat, out var at, out int hp, out _) && hp > 0 && at.z < .5f) return true;
            return false;
        }

        /// A won boss room: each player climbs for itself (TakeLadder); the room changes once the whole party is up and out
        /// of sight.
        bool TickLadderExit()
        {
            if (hostLeaving) return sceneLeaving;
            bool all = true; float last = 0f;
            for (int seat = 0; seat < 4; seat++)
            {
                var p = players[seat];
                if (!Available(p)) continue;
                if (climbedAt[seat] == 0f) all = false;
                last = Mathf.Max(last, climbedAt[seat]);
            }
            if (!all || !CanExit || Time.time - last < SkyLift.UpTime(1)) return sceneLeaving;
            if (LanProgress.Advance()) { Reload(); return true; }
            for (int seat = 0; seat < 4; seat++) { SkyLift.Release(players[seat]); climbedAt[seat] = 0f; }   // not saved: they stand there again
            return sceneLeaving;
        }

        /// Leaving in the middle of a run: the host takes the whole party up with it, a guest asks for its own ladder.
        /// The seconds to wait before this machine goes; 0 = go at once (the camp, down, a story, between rooms).
        internal static float ClimbOut()
        {
            int seat = LanSession.LocalSeat;
            if (!Ready || !Valid(seat) || DeveloperStudyRoom || StoryVisible || !Current.Playing || Current.sceneLeaving || Current.wipe ||
                !Current.level.CanClimbOut || !TrySeatState(seat, out _, out int hp, out _) || hp <= 0) return 0f;
            if (!LanSession.IsHost) { LanSession.SendHost("world.leaving", "{}"); return SkyLift.UpTime(1) + .25f; }
            if (SkyLift.Holding(Current.players[seat])) return 0f;
            Current.hostLeaving = true;
            float wait = Current.level.ClimbAway();
            LanSession.Broadcast("maze.lift", JsonUtility.ToJson(new LiftData { epoch = LanSession.RoomEpoch, up = true }));
            return wait + .1f;
        }

        void SeatClimbsOut(int seat)
        {
            var p = players[seat];
            if (!Playing || wipe || hostLeaving || !Available(p) || SkyLift.Holding(p) || !level.CanClimbOut) return;
            ClimbUp(seat);
        }

        /// The whole party is down: the claw lifts everyone out, then the room reloads into camp.
        void ClawEveryoneAway()
        {
            var party = new List<PlayerController>();
            foreach (var p in players) if (p && p.gameObject.activeInHierarchy) party.Add(p);
            if (party.Count > 0) SkyLift.Claw(level.transform, party);
            ShareLift(true);
        }

        /// A player in another room only walks, jumps and dodges: nothing there to fight, pick up, ride or talk to.
        static void KeepToWalking(InputData d)
        {
            d.fire = d.firePress = d.fireRelease = d.melee = d.meleeHeld = false;
            d.help = d.interact = d.ride = false;
            d.slot = d.page = d.chord = -1;
            d.holds = 0; d.cursor = false;
        }

        /// The co-op talk on the scope's strip (ScopeNews): a teammate walked off alone, or came back to the party.
        void NoteMoves(string[] before)
        {
            for (int seat = 0; seat < 4; seat++)
            {
                if (seat == LanSession.LocalSeat || before[seat] == seatCell[seat]) continue;
                string name = SeatName(seat);
                ScopeNews.Post(ScopeNews.Kind.Talk, seatCell[seat] == null ? $"{name} 回到了大家这里" : $"{name} 去了别的房间");
            }
        }

        static string SeatName(int seat)
        {
            foreach (var slot in LanSession.Slots) if (slot != null && slot.seat == seat) return slot.name;
            return "队友";
        }

        // ---- 示波器投票 (主创 「不在这间房的人用示波器投」; 第六十三段 「五」)

        /// Each seat's vote from the scope, on the host: a room behind a door of an open room (CampaignState.MazeVoteTargets).
        readonly string[] scopeBallot = new string[4];
        /// The room this machine's own player votes for from the scope, as it asked; null = none.
        string scopeWant;

        /// This machine's player may vote from the raised scope: in co-op, standing in another room than the party's, or in
        /// the party's room once it is cleared (主创 12-21: 清完当前房间就能传送，不用先走进下一间).
        internal static bool CanScopeVote => Ready && !StoryVisible && Current.level.MazeDoorsActive &&
            (Away(LanSession.LocalSeat) || Current.level.Cleared);
        /// The room this machine's player votes for from the scope, or null.
        internal static string ScopeVote => Current ? Current.scopeWant : null;

        /// Vote from the scope for `cell`, or take the vote back (null). The host counts it each frame the party could
        /// leave (TickMazeVote); a guest asks the host.
        internal static void SetScopeVote(string cell)
        {
            // a vote for the room already wanted is sent again: the host may have dropped it (ScopeBallot)
            if (!Current || !LanSession.Active || (cell == null && Current.scopeWant == null) || (cell != null && !CanScopeVote)) return;
            Current.scopeWant = cell;
            if (LanSession.IsHost) Current.scopeBallot[LanSession.LocalSeat] = cell;
            else LanSession.SendHost("maze.scope", JsonUtility.ToJson(new ScopeData { epoch = LanSession.RoomEpoch, cell = cell ?? "" }));
        }

        void ReceiveScopeVote(int seat, string json)
        {
            var data = JsonUtility.FromJson<ScopeData>(json);
            if (data == null || data.epoch != LanSession.RoomEpoch) return;
            scopeBallot[seat] = string.IsNullOrEmpty(data.cell) ? null : data.cell;
        }

        /// A seat's vote from the scope as a ballot by the door it takes (CampaignState.MazeVoteDoor; `here` null: the
        /// party's room). Dropped when the room cannot be voted for.
        bool ScopeBallot(int seat, string here, CampaignState s, out MazeVote.Ballot ballot)
        {
            ballot = default;
            string want = scopeBallot[seat];
            if (want == null) return false;
            if (!s.MazeVoteDoor(want, here, out var side, out var through)) { scopeBallot[seat] = null; return false; }
            ballot = new MazeVote.Ballot(want, (int)side, through, seat);
            return true;
        }

        // ---- what this machine shows while the party is split up
        readonly Dictionary<GameObject, List<Renderer>> hiddenBy = new();
        readonly HashSet<GameObject> hideNow = new();
        readonly HashSet<Renderer> hiddenHere = new();
        /// Drawn, or only hidden on this machine because its player is in another room: a host out of the party's room still
        /// sends the players in it what happens there (until 12-24 they saw no summons, effects or drops while it was away).
        bool Drawn(Renderer r) => r.enabled || hiddenHere.Contains(r);

        /// Hide what is not in the room this machine shows: heroes in other rooms; and, while it shows another room than the
        /// party's, the party room's things (drops, residents, enemies, effects). Renderers only: the scene keeps running.
        void LateUpdate()
        {
            if (!started || sceneLeaving || !LanSession.Active) return;
            bool split = false;
            for (int i = 0; i < 4; i++) split |= seatCell[i] != null;
            if (!split && hiddenBy.Count == 0) return;
            hideNow.Clear();
            string view = LocalCell;
            bool home = seatCell[Mathf.Clamp(LanSession.LocalSeat, 0, 3)] == null;
            var heroes = new HashSet<GameObject>();
            if (LanSession.IsHost)
            {
                for (int seat = 0; seat < 4; seat++)
                {
                    var p = players[seat];
                    if (!p) continue;
                    heroes.Add(p.gameObject);
                    if (CellOf(seat) != view) hideNow.Add(p.gameObject);
                }
            }
            else foreach (var r in replicas.Values)
            {
                if (!r.go) continue;
                if (r.actor != null && r.actor.seat >= 0)
                {
                    heroes.Add(r.go);
                    if (CellOf(r.actor.seat) != view) hideNow.Add(r.go);
                }
                else if (!home) hideNow.Add(r.go);
            }
            if (!home)
            {
                foreach (Transform t in level.ActorsRoot) if (!heroes.Contains(t.gameObject)) hideNow.Add(t.gameObject);
                foreach (Transform t in level.WorldRoot)
                    if (t != level.Backdrop && !level.IsMazeDoorGlow(t)) hideNow.Add(t.gameObject);
                // 热烈's pets and doors and 牛犀犀's machines stand under neither: everything the host sends as a picture (LanVisual)
                foreach (var mark in LanVisual.Active)
                    if (mark && !mark.GetComponentInParent<PlayerController>()) hideNow.Add(mark.gameObject);
            }
            // a hero's shadows are its siblings under ActorsRoot, not its children: they go and come back with it
            // (主创 12-21: 别的房间的队友在我这间房里投下了影子)
            foreach (Transform t in level.ActorsRoot)
            {
                if (!t.TryGetComponent<ContactShadow>(out var shadow) || !heroes.Contains(shadow.Caster)) continue;
                bool hidden = hideNow.Contains(shadow.Caster);
                foreach (var go in new[] { t.gameObject, shadow.Projection })
                    if (go) { if (hidden) hideNow.Add(go); else hideNow.Remove(go); }
            }
            foreach (var go in hideNow) Hide(go);
            var shown = new List<GameObject>();
            foreach (var go in hiddenBy.Keys) if (!go || !hideNow.Contains(go)) shown.Add(go);
            foreach (var go in shown) Show(go);
        }

        void Hide(GameObject go)
        {
            if (!hiddenBy.TryGetValue(go, out var list)) hiddenBy[go] = list = new List<Renderer>();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                if (r.enabled && !r.GetComponentInParent<SkyLift>()) { r.enabled = false; if (hiddenHere.Add(r)) list.Add(r); }
        }

        void Show(GameObject go)
        {
            if (hiddenBy.TryGetValue(go, out var list)) foreach (var r in list) { hiddenHere.Remove(r); if (r) r.enabled = true; }
            hiddenBy.Remove(go);
        }
    }
}
