#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario seatvotes` (投票画在示波器的消息屏上, 主创 12-22), twice:
    //   1. in chapter 1's entry room, seat 1 votes at a door; with four, seat 3 at another; then the host at seat 1's
    //      door; the rest never vote. The party goes.
    //   2. in the next room seat 1 walks back into the entry alone and votes there at a door still shut: the others see
    //      its cell lit there too (-lanTestArrows, sample B: the arrow only on seat 1's own machine). The party goes.
    // In round 1 the host raises its scope once in between. Every machine notes what each cell showed and that its scope's lamps kept the rule (amber: its own vote, blue: a
    // teammate's); the host holds that against what was voted. With --shots every machine films both (seat<N>-<round>/).
    public sealed partial class LanPlaytest
    {
        int faceRaise, faceStage, faceRound, faceFilmed;
        float faceAt;
        string faceCell, faceEntry;
        bool faceAmber, faceBlue;
        int faceLit;   // ScopeDevice.LocalTimes before this machine's own vote
        readonly List<string>[] faceSaw = { new(), new(), new(), new() };
        readonly int[] faceWant = { -1, -1, -1, -1 };
        readonly Dictionary<int, string> faceExpected = new();   // round * 10 + seat
        readonly List<(int seat, int round, string saw)> faceReports = new();
        RenderTexture faceScreen;

        void HandleSeatVotes(int sender, string kind, string payload)
        {
            if (kind == "qa/faces" && LanSession.IsHost) TakeFaces(sender, payload);
            else if (kind == "qa/faces-film" && sender == 0 && !LanSession.IsHost) FaceFilm(int.Parse(payload));
        }

        void TakeFaces(int seat, string payload)
        {
            Debug.Log($"[LanTest] seatvotes: seat {seat} round {payload}");
            int cut = payload.IndexOf('|');
            faceReports.Add((seat, int.Parse(payload.Substring(0, cut)), payload.Substring(cut + 1)));
        }

        void FaceFilm(int round)
        {
            if (shots == null || faceFilmed >= round) return;
            faceFilmed = round;
            WindupFilm.Begin(System.IO.Path.Combine(shots, $"seat{ordinal}-{round}"), 1920, 1080);
        }

        /// Without a window the screen has another shape: the camera draws at 1920 x 1080, and the HUD lays itself out to it.
        void FaceScreen()
        {
            if (shots == null || !Application.isBatchMode || !(Camera.main is { } cam)) return;
            if (!faceScreen) faceScreen = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            if (cam.targetTexture != faceScreen) cam.targetTexture = faceScreen;
        }

        /// What the faces of this machine show, and its lamps; told to the host once the party has gone.
        void WatchFaces(LevelDirector level, CampaignState s)
        {
            if (!s.UsesMaze) return;
            if (faceCell == null) { faceCell = s.MazeCell; faceRound = 1; }
            if (s.MazeCell != faceCell)
            {
                string saw = $"{faceRound}|{string.Join(" ; ", faceSaw.Select(l => string.Join(">", l)))} amber {faceAmber} blue {faceBlue}";
                if (ordinal == 0) TakeFaces(0, saw); else LanSession.SendHost("qa/faces", saw);
                foreach (var l in faceSaw) l.Clear();
                faceAmber = faceBlue = false;
                faceCell = s.MazeCell; faceRound++;
                if (faceRound == 3 && ordinal != 0) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
            }
            var board = ScopeBoard.Shown;
            if (level.ShownVote is not { } now || !now.Votes(LanSession.LocalSeat)) faceLit = ScopeDevice.LocalTimes;
            if (!board || faceRound > 2 || level.ShownVote is not { Any: true } vote) return;
            for (int seat = 0; seat < 4; seat++)
            {
                string shows = board.Vote.Shows(seat);
                if (!string.IsNullOrEmpty(shows) && (faceSaw[seat].Count == 0 || faceSaw[seat][^1] != shows)) faceSaw[seat].Add(shows);
                if (!vote.Votes(seat)) continue;
                if (seat != LanSession.LocalSeat) { faceBlue |= ScopeDevice.OutsideLit; continue; }
                if (!faceAmber && ScopeDevice.LocalTimes > faceLit) Debug.Log($"[LanTest] own vote: amber lit, still lit when looked at: {ScopeDevice.LocalLit}, last frame {Time.unscaledDeltaTime * 1000:0} ms");
                faceAmber |= ScopeDevice.LocalTimes > faceLit;
            }
        }

        /// What every machine should have told of this round: `away`, the seat voting from another room, or -1.
        void ExpectFaces(int round, int away)
        {
            for (int machine = 0; machine < count; machine++)
            {
                var faces = Enumerable.Range(0, 4).Select(seat => seat >= count ? "" : faceWant[seat] < 0 ? "going"
                    : (ScopeVoteLine.Arrows && (away < 0 || machine == away) ? "arrow " + faceWant[seat] : "lit") + ">going");
                faceExpected[round * 10 + machine] = $"{string.Join(" ; ", faces)} amber {faceWant[machine] >= 0} blue {faceWant.Where((side, seat) => side >= 0 && seat != machine).Any()}";
            }
        }

        void SeatVotesTick(float now)
        {
            LanWorld.TestInput(Vector2.zero);
            FaceScreen();
            ScopeVoteLine.Arrows = System.Array.IndexOf(LaunchArgs.Get(), "-lanTestArrows") >= 0;
            ScopeVoteLine.Coarse = System.Array.IndexOf(LaunchArgs.Get(), "-lanTestCoarse") >= 0;
            if (System.Array.IndexOf(LaunchArgs.Get(), "-lanTestApart") >= 0) ScopeBoard.SideGap = 8;
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            var s = LanProgress.Campaign;
            WatchFaces(level, s);
            if (ordinal != 0 || now - roomAt < 2.5f) return;
            if (!s.UsesMaze)
            {
                if (!level.Cleared || !LanProgress.CanAdvance) return;
                foreach (var slot in LanSession.Slots)
                    if (slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } actor) LevelDirector.StandAtExit(actor);
                return;
            }
            if (faceRound <= 2 && !level.Cleared) { DevMode.KillAll(); faceAt = now; return; }
            float t = now - faceAt;
            switch (faceStage)
            {
                case 0:
                    Gather();
                    if (t < 4f || OnLift()) return;   // the clear room settles
                    faceEntry = s.MazeCell;
                    FaceFilm(1); LanSession.Broadcast("qa/faces-film", "1");
                    NextFace(now); return;
                case 1:
                    if (t > 5f) { VoteAt(1, Shut(s)[0]); NextFace(now); }
                    return;
                case 2:
                    if (t < .8f) return;
                    if (count > 3) VoteAt(3, Shut(s)[1]);
                    NextFace(now); return;
                case 3:
                    if (faceRaise == 0 && t > .3f) { faceRaise = 1; MazeMiniMap.DevKey = "m"; }
                    if (faceRaise == 1 && t > 1.9f) { faceRaise = 2; MazeMiniMap.DevKey = "m"; }
                    if (t < 2.5f) return;
                    VoteAt(0, Shut(s)[0]);
                    ExpectFaces(1, -1);
                    NextFace(now); return;
                case 4:
                    if (faceRound == 1) { if (t > 20f) Fail("the votes did not take the party away"); return; }
                    if (t < 6f || OnLift()) { if (t < 6f) Gather(); return; }
                    {   // seat 1 walks back into the entry
                        var back = s.MazeDoors(s.MazeCell).Find(d => d.to == faceEntry);
                        if (back.to == null) { Fail("no door back to the entry"); return; }
                        var spot = LevelDirector.MazeDoorSpot(back.side);
                        LanWorld.ForSeat(1).Teleport(spot.x, spot.y, 1f);
                    }
                    NextFace(now); return;
                case 5:
                    if (!LanWorld.Away(1)) { if (t > 6f) Fail("seat 1 did not walk back alone"); return; }
                    if (t < 4f) return;
                    LanWorld.ForSeat(1).Teleport(LevelDirector.MidX, 1.2f, 1f);
                    FaceFilm(2); LanSession.Broadcast("qa/faces-film", "2");
                    NextFace(now); return;
                case 6:
                    if (t < 2f) return;
                    for (int seat = 0; seat < 4; seat++) faceWant[seat] = -1;
                    VoteAt(1, Shut(s, faceEntry)[0]);
                    ExpectFaces(2, 1);
                    NextFace(now); return;
                case 7:
                    if (faceRound < 3 || faceReports.Count < 2 * count) { if (t > 25f) Fail($"{faceReports.Count} of {2 * count} reports came"); return; }
                    foreach (var (seat, round, saw) in faceReports)
                        if (saw != faceExpected[round * 10 + seat]) { Fail($"seat {seat} round {round}: {saw}; expected {faceExpected[round * 10 + seat]}"); return; }
                    faceStage = 8; return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        void NextFace(float now) { faceStage++; faceAt = now; }

        static List<(CampaignState.MazeSide side, string to)> Shut(CampaignState s, string cell = null) =>
            s.MazeDoors(cell ?? s.MazeCell).Where(d => d.to != null && s.MazeCode(d.to) != "王" && !s.MazeCanWalkInto(d.to)).Select(d => (d.side, d.to)).ToList();

        void VoteAt(int seat, (CampaignState.MazeSide side, string to) door)
        {
            var spot = LevelDirector.MazeDoorSpot(door.side);
            LanWorld.ForSeat(seat).Teleport(spot.x, spot.y, 1f);
            faceWant[seat] = (int)door.side;
            Debug.Log($"[LanTest] seatvotes: seat {seat} stands in the {door.side} door for {door.to}");
        }
    }
}
#endif
