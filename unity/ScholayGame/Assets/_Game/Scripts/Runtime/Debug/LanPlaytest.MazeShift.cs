#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario mazeshift` (迷宫变化, 第一百五十五段): the party leaves camp into chapter 1's entry room and the host wins it.
    // Then, in the clear room with everyone in it, the host changes its doors three times: opens one, shuts one, and both
    // at once (the fire alarm's), and sends what its layout now is. Every guest waits until its own copy of the campaign
    // (from the voyage snapshot) shows the same layout, checks that the room it draws has the same doors as the maze
    // says, that its scope played the broadcast for it, and says so. A change asked for while a guest is told to wait
    // (MazeDecide in a clear room) must happen by itself. Then the host ends.
    public sealed partial class LanPlaytest
    {
        int shiftStage, shiftKept;
        List<string> shiftNoted = new List<string>();
        float shiftAt;
        string shiftWant;
        int shiftCasts, shiftSeen;
        readonly System.Collections.Generic.HashSet<int> shiftAcks = new();

        void HandleMazeShift(int sender, string kind, string payload)
        {
            if (kind == "qa/shift" && sender == 0 && !LanSession.IsHost) { shiftWant = payload; shiftAt = Time.unscaledTime; }
            else if (kind == "qa/shift-ok" && LanSession.IsHost) { shiftAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
        }

        void MazeShiftTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            var s = LanProgress.Campaign;
            if (ordinal == 0) MazeShiftHost(now, level, s);
            else MazeShiftGuest(now, s);
        }

        void MazeShiftHost(float now, LevelDirector level, CampaignState s)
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
                shiftAt = now;
                return;
            }
            if (shiftStage == 0 && now - shiftAt < 1.5f) return;   // the clear room settles
            if (shiftStage < MazeShifts.Kinds.Length)
            {
                if (shiftStage > 0 && shiftAcks.Count < count - 1) { if (now - shiftAt > 15f) Fail($"not every guest saw change {shiftStage}"); return; }
                if (shiftStage > 0 && now - shiftAt < 3.5f) return;   // the last one's broadcast plays out
                string kind = MazeShifts.Kinds[shiftStage];
                bool ok = level.RunMazeShift(kind, out var why);
                if (ok) shiftKept++;
                Debug.Log($"[LanTest] mazeshift: {kind} {(ok ? "changed" : "no change")}: {why}; the room draws doors {ShiftDoors(level)}");
                if (ok && ShiftDoors(level) != ShiftWant(s)) { Fail($"the host draws doors {ShiftDoors(level)}, the maze says {ShiftWant(s)}"); return; }
                shiftAcks.Clear();
                shiftAt = now;
                shiftStage++;
                LanSession.Broadcast("qa/shift", shiftStage + "|" + (ok ? 1 : 0) + "|" + JsonUtility.ToJson(s.Layout));
                if (!ok) shiftAcks.UnionWith(Enumerable.Range(1, count - 1));   // nothing to see: on to the next kind
                return;
            }
            // asked for as a trigger does, in the clear room with everyone in it: it happens by itself, at once
            if (shiftStage == MazeShifts.Kinds.Length)
            {
                if (shiftAcks.Count < count - 1) { if (now - shiftAt > 15f) Fail("not every guest saw the last change"); return; }
                if (now - shiftAt < 3.5f) return;
                shiftNoted = new List<string> { s.Layout.shifts.ToString() };
                if (!MazeShifts.Can(s, MazeShifts.Both)) { Debug.Log("[LanTest] mazeshift: nothing left to change here; the asked change is skipped"); shiftStage += 2; shiftAt = now; return; }
                if (!s.MazeDecide(MazeShifts.Both)) { Fail($"the change was not taken ('{s.Layout.pending}' waits)"); return; }
                shiftAt = now; shiftStage++;
                return;
            }
            if (shiftStage == MazeShifts.Kinds.Length + 1)
            {
                if (s.Layout.shifts.ToString() == shiftNoted[0] || s.Layout.pending != "")
                {
                    if (now - shiftAt > 5f) Fail($"a change asked for in the clear room did not happen ('{s.Layout.pending}' still waits)");
                    return;
                }
                Debug.Log($"[LanTest] mazeshift: asked for in the clear room, it happened by itself: {s.Layout.lastKind} {string.Join(" ", s.Layout.last)}");
                shiftAcks.Clear(); shiftAt = now; shiftStage++;
                LanSession.Broadcast("qa/shift", shiftStage + "|1|" + JsonUtility.ToJson(s.Layout));
                return;
            }
            if (shiftAcks.Count < count - 1) { if (now - shiftAt > 15f) Fail("not every guest saw the last change"); return; }
            if (shiftKept < 2) { Fail($"only {shiftKept} of three kinds changed the entry room"); return; }
            if (!shiftEnded) { shiftEnded = true; LanSession.Broadcast("qa/shift", "99|0|" + JsonUtility.ToJson(s.Layout)); }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        bool shiftEnded;

        /// The sides the room draws a door on, and the sides the maze says the party's room has, as text.
        static string ShiftDoors(LevelDirector level) { var l = level.MazeDoorSidesShown.ConvertAll(d => d.ToString()); l.Sort(); return string.Join(",", l); }
        static string ShiftWant(CampaignState s) { var l = s.MazeDoors(s.MazeCell).ConvertAll(d => d.side.ToString()); l.Sort(); return string.Join(",", l); }

        void MazeShiftGuest(float now, CampaignState s)
        {
            if (shiftWant == null || !s.UsesMaze) return;
            var parts = shiftWant.Split(new[] { '|' }, 3);
            int stage = int.Parse(parts[0]);
            bool changed = parts[1] == "1";
            if (stage <= shiftSeen) return;
            if (stage == 99) { shiftSeen = stage; if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); } return; }
            if (MazeMiniMap.Broadcasts > shiftCasts) { shiftCasts = MazeMiniMap.Broadcasts; shiftCastStage = stage; }
            var level = FindFirstObjectByType<LevelDirector>();
            string mine = JsonUtility.ToJson(s.Layout), doors = level ? ShiftDoors(level) : "?";
            if (mine != parts[2] || (changed && (shiftCastStage != stage || doors != ShiftWant(s))))
            {
                if (now - shiftAt > 10f) Fail($"change {stage}: this guest's maze is {mine}, the host's {parts[2]} (broadcast played: {shiftCastStage == stage}; draws doors {doors}, the maze says {ShiftWant(s)})");
                return;
            }
            shiftSeen = stage;
            LanSession.SendHost("qa/shift-ok", $"change {stage}: same layout, doors {doors}, broadcast played ({s.Layout.lastKind}: {string.Join(" ", s.Layout.last)})");
        }
        int shiftCastStage;
    }
}
#endif
