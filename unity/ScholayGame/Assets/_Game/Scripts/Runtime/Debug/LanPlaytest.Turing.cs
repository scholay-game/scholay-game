#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario turing` (7d: 第 4 章图灵测试房), in chapter 1's entry room with every machine building the test there
    // (MazeTuring.TestHere). The host clears the room and sets seat 1's hero by the booths: the talk starts. Once the first
    // round is said, seat 1 stands at the machine's booth and presses E on its own machine; the host must take the guess,
    // pay every hero the reward and note an open corridor. Every guest must have shown the talk and then the verdict.
    public sealed partial class LanPlaytest
    {
        int turingStage;
        float turingAt, turingPressAt;
        int[] fundsBefore;
        readonly System.Collections.Generic.HashSet<int> turingAcks = new();
        bool turingPress, turingSeen;
        int turingMaxLine = -1;

        void HandleTuring(int sender, string kind, string payload)
        {
            if (kind == "qa/turing-press" && sender == 0 && !LanSession.IsHost) { turingPress = true; turingAt = Time.unscaledTime; }
            else if (kind == "qa/turing-ok" && LanSession.IsHost) { turingAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
        }

        void TuringTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            var s = LanProgress.Campaign;
            if (ordinal == 0) TuringHost(now, level, s);
            else TuringGuest(now);
        }

        void TuringHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f) return;
            if (!s.UsesMaze)
            {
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
            var t = MazeTuring.Current;
            switch (turingStage)
            {
                case 0:
                {   // seat 1 by the booths: the talk starts
                    var guest = LanWorld.ForSeat(1);
                    if (!t || !guest) { Fail($"no Turing test in the entry room ({MazeTuring.Describe()})"); return; }
                    var spot = MazeTuring.Spot(1).Value;
                    guest.Teleport(spot.x - 2f, spot.y - 1f, 1f);
                    fundsBefore = LanProgress.Roster.Select(m => m.run?.Currency ?? 0).ToArray();
                    turingAt = now; turingStage = 1;
                    return;
                }
                case 1:
                    if (t.Line < 3) { if (now - turingAt > 15f) Fail($"the talk did not start ({MazeTuring.Describe()})"); return; }
                    Debug.Log($"[LanTest] turing: the first round is said on the host; seat 1 names the {(MazeTuring.MachineLeft ? "left" : "right")} booth");
                    turingAt = now; turingPressAt = now + 1f; turingStage = 2;
                    return;
                case 2:
                {
                    int machine = MazeTuring.MachineLeft ? 0 : 1;
                    var guest = LanWorld.ForSeat(1);
                    if (t.Guess < 0)
                    {   // seat 1 stands at the machine's booth first; then it presses E (again every 3 s, as a player would)
                        var spot = MazeTuring.Spot(machine).Value;
                        if (guest) { guest.Body.x = spot.x; guest.Body.depth = spot.y; }
                        if (now >= turingPressAt) { LanSession.Broadcast("qa/turing-press", ""); turingPressAt = now + 3f; }
                        if (now - turingAt > 12f) Fail("seat 1 pressed E at a booth, but the host took no guess");
                        return;
                    }
                    if (t.Guess != machine) { Fail($"the host took the {(t.Guess == 0 ? "left" : "right")} booth, seat 1 stood at the other"); return; }
                    // the right booth opens a door of this room, at once (the room is a quiet one) or when its doors can change
                    if (s.Layout.pending != MazeTuring.Right && s.Layout.lastKind != MazeShifts.Open) { Fail($"the right guess asked for '{s.Layout.pending}' and changed '{s.Layout.lastKind}'"); return; }
                    var roster = LanProgress.Roster;
                    for (int i = 0; i < roster.Length; i++)
                    {
                        int got = (roster[i].run?.Currency ?? 0) - (i < fundsBefore.Length ? fundsBefore[i] : 0);
                        if (roster[i].run != null && got != MazeTuring.Reward) { Fail($"seat {roster[i].seat} got {got} 经费 for the right answer, not {MazeTuring.Reward}"); return; }
                    }
                    Debug.Log($"[LanTest] turing: seat 1 named the machine from its own machine; every hero got {MazeTuring.Reward} 经费; the maze notes {s.Layout.pending}");
                    turingAt = now; turingStage = 3;
                    return;
                }
                case 3:
                    if (turingAcks.Count < count - 1) { if (now - turingAt > 15f) Fail("not every guest showed the talk and the verdict"); return; }
                    turingStage = 4;
                    return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        void TuringGuest(float now)
        {
            if (turingPress && LanSession.LocalSeat == 1)   // the machine holding seat 1 (not always process 1)
            {   // E held for half a second: the first frame sends the press
                bool down = now - turingAt < .5f;
                LanWorld.TestInput(Vector2.zero, help: down);
                if (!down) turingPress = false;
            }
            var t = MazeTuring.Current;
            if (!t) return;
            turingMaxLine = Mathf.Max(turingMaxLine, t.Line);
            if (turingSeen || t.Guess < 0) return;
            bool verdict = MazeTuring.LightOn(MazeTuring.MachineLeft ? 0 : 1) == "green" && MazeTuring.LightOn(MazeTuring.MachineLeft ? 1 : 0) == "red";
            if (!verdict) return;
            turingSeen = true;
            if (turingMaxLine < 3) { Fail($"this guest showed the verdict but only up to line {turingMaxLine} of the talk"); return; }
            LanSession.SendHost("qa/turing-ok", $"showed the talk (to line {turingMaxLine}) and the verdict: the {(t.Guess == 0 ? "left" : "right")} booth named");
            if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }
    }
}
#endif
