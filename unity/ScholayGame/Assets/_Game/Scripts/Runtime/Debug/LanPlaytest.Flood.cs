#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario chapters23` (7b: 第 2 章黑拳台, 第 3 章水位警报), in chapter 1's entry room (both triggers run in any chapter
    // when called directly). 1) The host plays the boxing ring (red wins): it notes rotate:cw, and every guest must see the
    // bout on its own scope from the snapshot. The host then spends that decision. 2) The host opens the flood vote; every
    // guest must see the scope rise by itself and votes for the same room from its own machine; the host does not vote, so
    // the vote runs its full time and must end on the guests' room (open:open:at=r,c). Then the room is cleared and the run ends.
    public sealed partial class LanPlaytest
    {
        int floodStage, floodShifts;
        float floodAt;
        string floodTarget;
        readonly System.Collections.Generic.HashSet<int> boutAcks = new(), floodAcks = new();
        bool boutSeen, floodCast, floodSeen;

        void HandleChapters23(int sender, string kind, string payload)
        {
            if (kind == "qa/bout-ok" && LanSession.IsHost) { boutAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
            else if (kind == "qa/flood-ok" && LanSession.IsHost) { floodAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
        }

        void Chapters23Tick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            var s = LanProgress.Campaign;
            if (ordinal == 0) Chapters23Host(now, level, s);
            else Chapters23Guest(now, s);
        }

        void Chapters23Host(float now, LevelDirector level, CampaignState s)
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
            switch (floodStage)
            {
                case 0:
                    if (!MazeTriggerRoom.Armed(s) && !MazeTriggerRoom.Arm(level)) { Fail("the entry room has no door that could open for the boxing ring"); return; }
                    if (!MazeBout.Play(s, true, level)) { Fail($"the boxing ring was refused: '{s.Layout.pending}' waits"); return; }
                    if (s.Layout.pending != MazeBout.Red) { Fail($"red won the bout, but the maze notes '{s.Layout.pending}'"); return; }
                    Debug.Log($"[LanTest] chapters23: the boxing ring played on the host; the maze notes {s.Layout.pending}");
                    floodAt = now; floodStage = 1;
                    return;
                case 1:
                {
                    if (boutAcks.Count < count - 1) { if (now - floodAt > 15f) Fail("not every guest played the boxing ring on its scope"); return; }
                    level.RunMazeShift(s.Layout.pending, out var why);   // spend it, as winning the room would
                    Debug.Log($"[LanTest] chapters23: a door opened ({why})");
                    MazeTriggerRoom.Rearm(s);
                    // the entry room has one wall a door can open in: the bout's door is walled up again for the flood
                    s.Layout.opened.Clear(); s.Layout.lastOpened.Clear();
                    LanProgress.MazeChanged();
                    level.RelayMazeDoors();
                    if (!MazeFlood.DevStart(level, 60f, out var doors)) { Fail("the room did not flood: " + doors); return; }
                    Debug.Log($"[LanTest] chapters23: the room floods ({doors})");
                    floodShifts = s.Layout.shifts;
                    floodAt = now; floodStage = 2;
                    return;
                }
                case 2:   // the water creeps for a while on every machine, then the host wins the room in time
                    if (now - floodAt < 3f) return;
                    if (MazeFlood.Progress <= 0f || MazeFlood.Progress >= .5f) { Fail($"after 3 s of 60 the water stands at {MazeFlood.Progress:0.00}"); return; }
                    floodStage = 3;
                    return;
            }
            if (floodStage == 3 && level.Cleared)
            {
                if (MazeFlood.Now != MazeFlood.Phase.Drained) { Fail($"the room was won in time, but the water is {MazeFlood.Describe()}"); return; }
                if (s.Layout.shifts == floodShifts) { if (now - floodAt > 30f) Fail("the gate did not open after the room was won in time"); return; }
                if (s.Layout.lastOpened.Count != 1 || s.Layout.lastShut.Count != 0) { Fail($"in time should open one door: opened {s.Layout.lastOpened.Count}, shut {s.Layout.lastShut.Count}"); return; }
                if (floodAcks.Count < count - 1) { if (now - floodAt > 45f) Fail("not every guest saw the water rise and run out"); return; }
                floodStage = 4;
            }
            if (floodStage < 3) return;
            if (!level.Cleared)
            {
                foreach (var enemy in Enemy.All.ToArray())
                    if (enemy && enemy.Alive)
                        DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                            min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        void Chapters23Guest(float now, CampaignState s)
        {
            if (!boutSeen && FindObjectsByType<ScopeBout>(FindObjectsSortMode.None).Length > 0)
            {
                boutSeen = true;
                LanSession.SendHost("qa/bout-ok", $"plays the boxing ring on its scope (notes {s?.Layout.pending})");
            }
            if (floodSeen) return;
            if (MazeFlood.Now == MazeFlood.Phase.Rising && MazeFlood.Progress > 0f) floodCast = true;   // saw it rise
            if (!floodCast || MazeFlood.Now != MazeFlood.Phase.Drained || s == null || s.Layout.lastOpened.Count != 1) return;
            floodSeen = true;
            LanSession.SendHost("qa/flood-ok", $"saw the water rise ({MazeFlood.Describe()}) and run out by the gate to {MazeFlood.DoorTo}");
            if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }
    }
}
#endif
