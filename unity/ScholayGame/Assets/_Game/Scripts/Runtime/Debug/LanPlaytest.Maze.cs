#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario maze` (地牢计划第 2 阶段 「联机进迷宫」): the co-op maze over the real LAN session. The party leaves camp
    // into chapter 1's entry room; the host clears it and stands in a door, and the door vote takes everyone into the
    // room behind it (room B). There the host clears again and sends seat 1 alone back through the door into the entry
    // (分头行动). Seat 1 then votes from the scope (示波器投票, 主创 「不在这间房的人用示波器投」) for a room behind one
    // of the open rooms' doors, and the whole party goes there (room C): it raises the scope, which must let it pick a
    // room, and votes as the J key would. With --shots, seat 1 and the host save a picture of that vote counting.
    // Every guest checks what it was sent arrived where it shows: the ladder down into each maze room (maze.lift), the
    // vote's reading (maze.vote), who stands in which room (maze.cells: seat 1 sees the entry, the others see seat 1's
    // dot there), the scope on its HUD, and the co-op talk on the scope's strip; then that it came down into the room
    // the host's vote chose. The doors too: on every machine the lamps of the door voted for grow brighter than the others'
    // (DoorMarker), and seat 1, alone in the entry, is shown the entry's own doors and no others. Last the whole party
    // falls: every guest sees 飞爪 take it and throw it on the camp's landing pad (SkyLift).
    public sealed partial class LanPlaytest
    {
        int mazeStage;
        float mazeStageAt;
        string mazeEntry, mazeB, mazeExpect, mazeScopeSent;
        float mazeRaisedAt = -1f, mazeShotAt = -1f;
        int mazeDieShot;
        bool mazeSawLadder, mazeSawVote, mazeSawSplit, mazeSawScope, mazeSawTalk;
        float mazeVotedLamps, mazeSplitAt = -1f;
        bool mazeDoorShot, mazeSplitShot;
        string mazeSplitDoors;   // seat 1 alone in another room: the doors it is shown, or what is wrong with them
        bool mazeReported;       // this guest has told the host what it saw of the maze; next the party falls
        readonly HashSet<int> mazeReports = new();
        readonly HashSet<string> clawPoses = new();
        readonly HashSet<string> clawOthers = new();
        int clawHidden;
        readonly float[] clawSum = new float[2];   // taking, throwing
        readonly int[] clawFrames = new int[2];
        float clawOffTake = -1f, clawOffThrow = -1f;
        int mazeVoteMsgs, mazeLiftMsgs, mazeCellsMsgs;

        void HandleMaze(int sender, string kind, string payload)
        {
            if (kind == "maze.vote") mazeVoteMsgs++;
            else if (kind == "maze.lift") mazeLiftMsgs++;
            else if (kind == "maze.cells") mazeCellsMsgs++;
            else if (kind == "qa/maze-expect" && sender == 0 && !LanSession.IsHost) mazeExpect = payload;
            else if (kind == "qa/maze" && LanSession.IsHost) { mazeReports.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
            else if (kind == "qa/claw" && LanSession.IsHost) Debug.Log($"[LanTest] seat {sender}: {payload}");
        }

        void MazeTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            var s = LanProgress.Campaign;
            if (s.UsesMaze)
            {
                if (FindFirstObjectByType<SkyLift>()) mazeSawLadder |= now - roomAt < 4f;
                if (level.ShownVote != null && level.ShownVote.Any) mazeSawVote = true;
                if (FindFirstObjectByType<MazeMiniMap>()) mazeSawScope = true;
                foreach (var item in ScopeNews.Items) mazeSawTalk |= item.kind == ScopeNews.Kind.Talk && item.text.Contains("去了别的房间");
            }
            if (s.UsesMaze) WatchDoors(now, level, s);
            if (shots != null && mazeShotAt >= 0f && now >= mazeShotAt)
            {
                // 主创 12-22: the die on the target room counts the seconds down, a picture a second while it reads
                SaveScreen(mazeDieShot == 0 ? $"maze-scope-vote-seat{ordinal}.png" : $"maze-scope-vote-seat{ordinal}-{mazeDieShot}s.png");
                mazeShotAt = ++mazeDieShot < 6 ? now + 1f : -1f;
            }
            if (ordinal != 0) WatchClaw(now);
            if (ordinal == 0) MazeHost(now, level, s);
            else MazeGuest(now, level, s);
        }

        /// What this machine draws of the doors: the lamps of a door voted for, and the doors of the room it is in.
        void WatchDoors(float now, LevelDirector level, CampaignState s)
        {
            bool voting = level.ShownVote != null && level.ShownVote.Any;
            var markers = FindObjectsByType<DoorMarker>(FindObjectsSortMode.None);
            if (voting && mazeStage < 2)
                foreach (var m in markers) mazeVotedLamps = Mathf.Max(mazeVotedLamps, m.Lit);
            if (shots != null && !mazeDoorShot && voting && mazeVotedLamps > .3f)
            {
                mazeDoorShot = true;
                SaveScreen($"maze-door-vote-seat{ordinal}.png");
            }
            if (LanSession.LocalSeat != 1 || mazeSplitDoors != null || !LanWorld.Away(1) || LanWorld.Current.LocalCell == s.MazeCell) { mazeSplitAt = -1f; return; }
            if (mazeSplitAt < 0f) mazeSplitAt = now;
            if (now - mazeSplitAt < .6f) return;   // the swap is done and the lamps have come up
            string cell = LanWorld.Current.LocalCell;
            var want = s.MazeDoors(cell).Select(d => d.side.ToString()).OrderBy(x => x);
            var drawn = markers.Select(m => m.name.Replace("MazeDoorMarker-", "")).OrderBy(x => x);
            mazeSplitDoors = want.SequenceEqual(drawn) && markers.All(m => m.Lit > .3f)
                ? "" : $"{cell} has doors {string.Join(" ", want)}, drawn {string.Join(" ", markers.Select(m => $"{m.name} {m.Lit:0.00}"))}";
            if (shots != null && !mazeSplitShot) { mazeSplitShot = true; SaveScreen("maze-split-seat1.png"); }
        }

        void MazeHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f) return;
            if (mazeStage >= 7) { FallHost(now); return; }
            if (OnLift()) return;   // they come down once the loading screen is gone
            if (!s.UsesMaze)
            {   // camp: everyone walks out to the right (as the other scenarios leave it)
                if (!level.Cleared || !LanProgress.CanAdvance) return;
                foreach (var slot in LanSession.Slots)
                {
                    var actor = LanWorld.ForSeat(slot.seat);
                    if (slot.online && actor && actor.IsAlive) LevelDirector.StandAtExit(actor);
                }
                return;
            }
            if (!level.Cleared)
            {
                foreach (var enemy in Enemy.All.ToArray())
                    if (enemy && enemy.Alive)
                        DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                            min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                return;
            }
            if (!LanProgress.CanAdvance) return;
            if (mazeStage == 0)
            {   // the entry room: the host stands in a door into an ordinary room, the others in the middle
                if (!FindFirstObjectByType<MazeMiniMap>()) { Fail("no scope on the host's HUD in a co-op maze room"); return; }
                mazeEntry = s.MazeCell;
                var door = s.MazeDoors(mazeEntry).Find(d => s.MazeCode(d.to) != "王" && s.MazeCode(d.to) != "挑");
                if (door.to == null) door = s.MazeDoors(mazeEntry).Find(d => s.MazeCode(d.to) != "王");
                if (door.to == null) { Fail("the entry " + mazeEntry + " has no door to vote through"); return; }
                mazeB = door.to;
                Gather();
                var spot = LevelDirector.MazeDoorSpot(door.side);
                LanWorld.ForSeat(0).Teleport(spot.x, spot.y, 1f);
                Debug.Log($"[LanTest] maze: the host stands in the {door.side} door of {mazeEntry} for {mazeB}");
                LanSession.Broadcast("qa/maze-expect", mazeB);
                mazeStage = 1; mazeStageAt = now;
            }
            else if (mazeStage == 1)
            {
                if (s.MazeCell != mazeB) { if (now - mazeStageAt > 15f) Fail("the door vote did not move the party to " + mazeB); return; }
                Debug.Log("[LanTest] maze: the door vote took the party to " + mazeB);
                mazeStage = 2; mazeStageAt = now;
            }
            else if (mazeStage == 2)
            {   // room B: seat 1 walks alone back through the door into the entry
                if (s.mazeEnteredBy < 0) { Fail("room B has no door the party came in by"); return; }
                Gather();
                var back = LevelDirector.MazeDoorSpot((CampaignState.MazeSide)s.mazeEnteredBy);
                var walker = LanWorld.ForSeat(1);
                if (!walker) { Fail("no hero at seat 1"); return; }
                walker.Teleport(back.x, back.y, 1f);
                mazeStage = 3; mazeStageAt = now;
            }
            else if (mazeStage == 3)
            {
                if (!LanWorld.Away(1)) { if (now - mazeStageAt > 6f) Fail("seat 1 did not walk alone into the entry"); return; }
                if (!LanWorld.MateCells().Contains(mazeEntry)) { Fail("the host's scope has no dot for seat 1 in the entry"); return; }
                Debug.Log("[LanTest] maze: seat 1 walked alone back into the entry " + mazeEntry);
                mazeStage = 4; mazeStageAt = now;
            }
            else if (mazeStage == 4)
            {   // seat 1's vote from the scope shows in the host's tally
                var v = level.ShownVote;
                int slot = -1;
                for (int i = 0; v != null && i < MazeVote.Slots; i++) if (v.Voters[i] > 0 && v.Target[i] != null) slot = i;
                if (slot < 0) { if (now - mazeStageAt > 20f) Fail("no vote from seat 1's scope reached the host"); return; }
                mazeExpect = v.Target[slot];
                mazeShotAt = now + 1f;
                Debug.Log($"[LanTest] maze: a vote for {mazeExpect} by the {(CampaignState.MazeSide)v.Side[slot]} door of {v.From[slot] ?? "the party room"}");
                LanSession.Broadcast("qa/maze-expect", mazeExpect);
                mazeStage = 5; mazeStageAt = now;
            }
            else if (mazeStage == 5)
            {
                if (s.MazeCell != mazeExpect) { if (now - mazeStageAt > 15f) Fail("the scope vote did not move the party to " + mazeExpect); return; }
                if (mazeVotedLamps > .5f) { Fail($"the lamps of the door voted for brightened on the host ({mazeVotedLamps:0.00}): that step is gone"); return; }
                if (!mazeSawTalk) { Fail("no co-op talk on the host's scope strip when seat 1 walked off"); return; }
                Debug.Log($"[LanTest] maze: the scope vote took the party to {mazeExpect}; host heard maze.* {mazeVoteMsgs}/{mazeLiftMsgs}/{mazeCellsMsgs} (its own)");
                mazeStage = 6;
            }
            else if (mazeStage == 6 && mazeReports.Count == count - 1)
            {   // everyone has seen the maze: now the whole party falls
                Dev.SetGod(false);
                foreach (var slot in LanSession.Slots)
                    if (slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } hero)
                        hero.ApplyDamage(hero.Hp, new HitInfo { damage = hero.Hp, tick = true }, null);
                Debug.Log("[LanTest] maze: the whole party is down");
                mazeStage = 7; mazeStageAt = now;
            }
        }

        /// The claw takes the fallen party, and in the camp throws it on the landing pad, where everyone may move again.
        void FallHost(float now)
        {
            if (mazeStage == 7)
            {
                bool thrown = Camp.Here && now - roomAt > 2.5f;
                for (int seat = 0; thrown && seat < count; seat++)
                    thrown = LanWorld.ForSeat(seat) is { IsAlive: true } p && !SkyLift.Holding(p) && Mathf.Abs(p.X - CampPad.Landing(seat).x) < .3f && p.Body.height < .05f;
                if (!thrown) { if (now - mazeStageAt > 25f) Fail("the claw did not bring the fallen party to the camp's landing pad"); return; }
                Debug.Log("[LanTest] maze: the claw threw the party on the landing pad");
                mazeStage = 8;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        /// (The save already says camp while the claw still works in the maze room: Camp.Here goes by the room itself.)
        /// A guest's picture of the fall: the claw over the fallen in the maze room and over the pad in the camp, seat 0
        /// (牛犀犀) in the poses the host gives it, and the claw drawn where that hero hangs.
        void WatchClaw(float now)
        {
            if (!mazeReported || sentProof) return;
            var lift = FindFirstObjectByType<SkyLift>();
            string clip = LanWorld.TestSeatClip(0) ?? "";
            if (clip.Contains("-claw-")) clawPoses.Add((!Camp.Here ? "take " : "throw ") + clip.Substring(clip.IndexOf("-claw-") + 1));
            for (int seat = 1; seat < count; seat++)
            {   // the others in their own pictures
                string other = LanWorld.TestSeatClip(seat) ?? "";
                if (other.EndsWith("-claw-hang") || other.EndsWith("-claw-thrown")) clawOthers.Add($"{seat} {(Camp.Here ? "throw" : "take")} {other}");
            }
            if (lift && clip.EndsWith("-claw-hang") && LanWorld.TryShownPlace(0, out var shown))
            {
                float off = float.MaxValue;
                foreach (var r in lift.GetComponentsInChildren<SpriteRenderer>()) if (r.name == "爪头") off = Mathf.Min(off, Vector2.Distance(r.transform.position, new Vector2(shown.x, DepthBody.ScreenY(shown.y) + shown.z + 2.5f * DepthBody.Scale(shown.y))));
                if (off == float.MaxValue) { clawHidden++; return; }   // the frame before the claw has its first place
                if (!Camp.Here) { clawOffTake = Mathf.Max(clawOffTake, off); clawSum[0] += off; clawFrames[0]++; }
                else { clawOffThrow = Mathf.Max(clawOffThrow, off); clawSum[1] += off; clawFrames[1]++; }
            }
            if (!Camp.Here || now - roomAt < 5f) return;
            float take = clawSum[0] / Mathf.Max(1, clawFrames[0]), thrown = clawSum[1] / Mathf.Max(1, clawFrames[1]);
            string seen = $"claw poses [{string.Join(", ", clawPoses.OrderBy(x => x))}], the claw {take:0.00} off the hero taking (at most {clawOffTake:0.00}), {thrown:0.00} throwing (at most {clawOffThrow:0.00}), not drawn for {clawHidden} frames";
            foreach (var need in new[] { "take claw-grab", "take claw-hang", "throw claw-hang", "throw claw-thrown" })
                if (!clawPoses.Contains(need)) { Fail($"this guest did not see seat 0 in {need}: {seen}"); return; }
            for (int seat = 1; seat < count; seat++)
                if (!clawOthers.Any(x => x.StartsWith(seat + " take ") && x.EndsWith("-claw-hang")) || !clawOthers.Any(x => x.StartsWith(seat + " throw ") && x.EndsWith("-claw-thrown")))
                { Fail($"this guest did not see seat {seat} in the claw and thrown: {string.Join(", ", clawOthers)}"); return; }
            if (clawOffTake < 0f || clawOffThrow < 0f || take > .3f || thrown > .3f || clawOffTake > 1f || clawOffThrow > 1f || clawHidden > 8) { Fail("the claw is not where the hero hangs: " + seen); return; }
            Debug.Log("[LanTest] maze: " + seen);
            LanSession.SendHost("qa/claw", seen);
            sentProof = true;
            LanSession.SendHost("qa/proof", "");
        }

        /// Everyone online to the middle of the room, away from every door.
        static void Gather()
        {
            foreach (var slot in LanSession.Slots)
            {
                var actor = LanWorld.ForSeat(slot.seat);
                if (slot.online && actor && actor.IsAlive) actor.Teleport(LevelDirector.MidX + slot.seat * .8f - 1.2f, 1.2f, 1f);
            }
        }

        void MazeGuest(float now, LevelDirector level, CampaignState s)
        {
            if (!s.UsesMaze || mazeReported || sentProof) return;
            int seat = LanSession.LocalSeat;
            if (LanWorld.Away(1))
            {
                if (seat == 1) mazeSawSplit |= LanWorld.Current.LocalCell != s.MazeCell && LanWorld.MateCells().Contains(s.MazeCell);
                else mazeSawSplit |= LanWorld.MateCells().Contains(LanWorld.Current.CellOfSeat(1));
            }
            // seat 1, alone in another room: raise the scope and vote from it for a room behind one of the open rooms' doors
            if (seat == 1 && mazeScopeSent == null && LanWorld.Away(1) && LanWorld.CanScopeVote)   // (it could from the party room too, once cleared)
            {
                var map = MazeMiniMap.Shown;
                if (!map) { Fail("no scope on seat 1's HUD"); return; }
                if (mazeRaisedAt < 0f) { map.Toggle(); mazeRaisedAt = now; return; }
                if (!MazeMiniMap.Steering)
                {
                    if (now - mazeRaisedAt > 3f) Fail($"the raised scope does not let seat 1 pick a room (raised: {map.Full})");
                    return;
                }
                var targets = s.MazeVoteTargets();
                string here = LanWorld.Current.LocalCell, pick = null;
                foreach (var t in targets)
                    if (s.MazeCode(t) != "王" && s.MazeVoteDoor(t, here, out _, out var through) && through == here) { pick = t; break; }
                if (pick == null) pick = targets.Find(t => s.MazeCode(t) != "王");
                if (pick == null) { Fail("the scope offers no room to vote for from " + here); return; }
                map.PickAndVote(pick);
                if (LanWorld.ScopeVote != pick) { Fail("the scope did not take the vote for " + pick); return; }
                mazeScopeSent = pick;
                mazeShotAt = now + .8f;
                Debug.Log($"[LanTest] maze: seat 1 in {here} votes from the scope for {pick} (offered: {string.Join(" ", targets)})");
            }
            // the party came down into the room the host's vote chose (the second vote: past room B)
            if (mazeB == null && mazeExpect != null && s.MazeCell == mazeExpect) { mazeB = mazeExpect; mazeExpect = null; }
            if (mazeB == null || mazeExpect == null || s.MazeCell != mazeExpect || now - roomAt < 3.5f) return;
            if (mazeVotedLamps > .5f) { Fail($"the lamps of the door voted for brightened on this guest ({mazeVotedLamps:0.00}): that step is gone"); return; }
            if (seat == 1 && mazeSplitDoors != "") { Fail("seat 1 alone in another room: " + (mazeSplitDoors ?? "its doors were never looked at")); return; }
            string seen = $"door lamps {mazeVotedLamps:0.00}, ladder {mazeSawLadder}, vote {mazeSawVote}, split {mazeSawSplit}, scope {mazeSawScope}, talk {mazeSawTalk}, " +
                          $"maze.vote {mazeVoteMsgs}, maze.lift {mazeLiftMsgs}, maze.cells {mazeCellsMsgs}";
            if (!mazeSawLadder || !mazeSawVote || !mazeSawSplit || !mazeSawScope || (seat != 1 && !mazeSawTalk))
            { Fail("this guest did not see the co-op maze as the host ran it: " + seen); return; }
            Debug.Log("[LanTest] maze: this guest saw it all: " + seen);
            LanSession.SendHost("qa/maze", seen);
            mazeReported = true;
        }
    }
}
#endif
