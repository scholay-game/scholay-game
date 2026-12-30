#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario oracle` (7d: 第 6 章日影神谕 and the riddle after a change in the AI chapters), in chapter 1's entry room with
    // every machine treating it as chapter 6 (MazeMind.TestChapter). The host's oracle decides; every guest must play the
    // sun on its scope from the snapshot. The host then runs the change; every guest must show the same riddle as the host.
    public sealed partial class LanPlaytest
    {
        int oracleStage;
        float oracleAt;
        string oracleRiddle;
        readonly System.Collections.Generic.HashSet<int> sunAcks = new(), riddleAcks = new();
        bool sunSeen, riddleSent;

        void HandleOracle(int sender, string kind, string payload)
        {
            if (kind == "qa/sun-ok" && LanSession.IsHost) { sunAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
            else if (kind == "qa/riddle" && LanSession.IsHost)
            {
                riddleAcks.Add(sender);
                Debug.Log($"[LanTest] seat {sender}: shows the riddle 「{payload}」");
                if (oracleRiddle != null && payload != oracleRiddle) Fail($"seat {sender} shows 「{payload}」, the host 「{oracleRiddle}」");
            }
        }

        void OracleTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            var s = LanProgress.Campaign;
            if (ordinal == 0) OracleHost(now, level, s);
            else OracleGuest(now, s);
        }

        void OracleHost(float now, LevelDirector level, CampaignState s)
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
            switch (oracleStage)
            {
                case 0:
                    if (!MazeTriggerRoom.Armed(s) && !MazeTriggerRoom.Arm(level)) { Fail("the entry room has no door that could open for the oracle"); return; }
                    if (!MazeMind.Decide(s, true, level)) { Fail($"the oracle was refused: '{s.Layout.pending}' waits"); return; }
                    Debug.Log($"[LanTest] oracle: the sun moved on the host; the maze notes {s.Layout.pending}");
                    oracleAt = now; oracleStage = 1;
                    return;
                case 1:
                {
                    if (sunAcks.Count < count - 1) { if (now - oracleAt > 15f) Fail("not every guest played the sun on its scope"); return; }
                    // what the oracle asked for may not be possible in this room (no door to shut): then a door opens
                    if (!level.RunMazeShift(s.Layout.pending, out var why) && !level.RunMazeShift(MazeShifts.Open, out why)) { Fail("the oracle changed nothing: " + why); return; }
                    oracleRiddle = s.Layout.lastKind + " " + string.Join(" ", s.Layout.last);   // no riddle any more (12-22): what changed
                    Debug.Log($"[LanTest] oracle: the maze changed ({why})");
                    oracleAt = now; oracleStage = 2;
                    return;
                }
                case 2:
                    if (riddleAcks.Count < count - 1) { if (now - oracleAt > 15f) Fail("not every guest showed the riddle"); return; }
                    oracleStage = 3;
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
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        void OracleGuest(float now, CampaignState s)
        {
            if (!sunSeen && MazeMind.SunsShown > 0)
            {
                sunSeen = true;
                LanSession.SendHost("qa/sun-ok", $"played the sun on its scope (notes {s?.Layout.pending})");
            }
            if (riddleSent || s == null || s.Layout.shifts == 0 || MazeMiniMap.Broadcasts == 0) return;
            riddleSent = true;
            LanSession.SendHost("qa/riddle", s.Layout.lastKind + " " + string.Join(" ", s.Layout.last));
            if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }
    }
}
#endif
