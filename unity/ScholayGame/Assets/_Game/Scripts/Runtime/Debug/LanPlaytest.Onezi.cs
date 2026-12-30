#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario onezi` (7c: 第 5 章奥内齐), in chapter 1's entry room (he runs in any fight when called directly). 1) Onezi
    // pops up and nobody touches him: after his 8 seconds he must run off and be gone, the maze notes seal:near, and every
    // guest must have drawn him running and then lost him. The host spends that decision. 2) He pops up again and is struck
    // down at once: the maze notes open:open. Then the room is cleared and the run ends.
    public sealed partial class LanPlaytest
    {
        int oneziStage;
        float oneziAt;
        int oneziShifts;
        string oneziDoor = "";
        Enemy oneziNow;
        readonly System.Collections.Generic.HashSet<int> oneziAcks = new(), oneziKeyAcks = new();
        bool oneziSentKey;
        static int EnemiesWithout(Enemy one) { int n = 0; foreach (var e in Enemy.All) if (e && e.Living && e != one) n++; return n; }
        bool oneziSeenRun, oneziSeenGone;

        void HandleOnezi(int sender, string kind, string payload)
        {
            if (kind == "qa/onezi-ok" && LanSession.IsHost) { oneziAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
            if (kind == "qa/onezi-key" && LanSession.IsHost) { oneziKeyAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
        }

        void OneziTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            var s = LanProgress.Campaign;
            if (ordinal == 0) OneziHost(now, level, s);
            else OneziGuest(now);
        }

        void OneziHost(float now, LevelDirector level, CampaignState s)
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
            switch (oneziStage)
            {
                case 0:
                    if (!MazeTriggerRoom.Armed(s) && !MazeTriggerRoom.Arm(level)) { Fail("the entry room has no door that could open for Onezi"); return; }
                    oneziShifts = s.Layout.shifts; oneziDoor = s.Layout.planOpen;
                    oneziNow = MazeOnezi.Spawn(level);
                    if (!oneziNow) { Fail("Onezi did not pop up"); return; }
                    if (EnemiesWithout(oneziNow) != level.EnemiesAlive) { Fail("Onezi waiting before his door counts as an enemy of the fight"); return; }
                    MazeOnezi.DevRun(oneziNow, 0f);   // as when a hero comes near
                    oneziAt = now; oneziStage = 1;
                    return;
                case 1:
                    if (oneziNow)
                    {
                        if (now - oneziAt > MazeOnezi.Seconds + 8f) Fail("Onezi did not run off after his time");
                        return;
                    }
                    if (s.Layout.pending != "" || s.Layout.shifts != oneziShifts) { Fail($"Onezi got away and nothing should change, but the maze notes '{s.Layout.pending}' ({s.Layout.shifts - oneziShifts} changes)"); return; }
                    if (!s.Layout.idle.Contains(s.MazeCell + "|" + oneziDoor + "|open")) { Fail($"Onezi got away: the door to {oneziDoor} should stay standing shut ({string.Join(" ", s.Layout.idle)})"); return; }
                    if (MazeOnezi.ShownAway != 1) { Fail($"Onezi got away: his door should open a crack once, it did {MazeOnezi.ShownAway} times"); return; }
                    Debug.Log($"[LanTest] onezi: he ran for {now - oneziAt:0.0} s and slipped in by his door, which stays shut; nothing changed");
                    oneziAt = now; oneziStage = 2;
                    return;
                case 2:
                    if (oneziAcks.Count < count - 1) { if (now - oneziAt > 15f) Fail("not every guest drew Onezi running and then lost him"); return; }
                    MazeTriggerRoom.Rearm(s);
                    s.Layout.idle.Clear();
                    if (!MazeTriggerRoom.Arm(level)) { Fail("the room has no door that could open the second time"); return; }
                    oneziNow = MazeOnezi.Spawn(level);
                    oneziAt = now; oneziStage = 3;
                    return;
                case 3:
                    if (oneziNow && oneziNow.Living)
                    {
                        DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                            min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, oneziNow);
                        if (now - oneziAt > 5f) Fail("Onezi could not be struck down");
                        return;
                    }
                    if (s.Layout.pending != MazeOnezi.Killed) { Fail($"Onezi was struck down, but the maze notes '{s.Layout.pending}'"); return; }
                    Debug.Log($"[LanTest] onezi: struck down at once; the maze notes {s.Layout.pending}");
                    oneziAt = now; oneziStage = 4;
                    return;
                case 4:
                    if (MazeOnezi.ShownKey != 1) { Fail($"Onezi was struck down: his key should fall once, it did {MazeOnezi.ShownKey} times"); return; }
                    if (oneziKeyAcks.Count < count - 1) { if (now - oneziAt > 10f) Fail("not every guest saw Onezi's key fall"); return; }
                    Debug.Log("[LanTest] onezi: every guest saw the door open its crack and the key fall");
                    oneziStage = 5;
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

        void OneziGuest(float now)
        {
            if (!oneziSentKey && MazeOnezi.ShownKey > 0) { oneziSentKey = true; LanSession.SendHost("qa/onezi-key", "saw Onezi's key fall"); }
            if (oneziSeenGone) return;
            bool running = false;
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                if (sr && sr.enabled && sr.sprite && sr.sprite.name.StartsWith("onezi-", System.StringComparison.Ordinal)) { running = true; break; }
            if (running) { oneziSeenRun = true; return; }
            if (!oneziSeenRun || MazeOnezi.ShownAway == 0) return;
            oneziSeenGone = true;
            LanSession.SendHost("qa/onezi-ok", "drew Onezi running, saw his door open a crack, then lost him");
            if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }
    }
}
#endif
