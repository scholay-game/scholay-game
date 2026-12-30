#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario lift` (云梯和飞爪, 主创 12-20): leaving by the ladder over the real LAN session. The party is put in chapter
    // 1's boss room and wins; a ladder falls into the room (WayUp) at the same place on every machine, also for player 1, whose
    // process the script kills and starts again; the far door lets nobody out. Player 1 presses E at the ladder on its own
    // keyboard, the others take it one after the other; each climbs for itself, and the
    // room must not change before the last of them is out of sight. Two rooms on, in chapter 2, the last seat leaves in the
    // middle of the fight from its own pause page: its hero climbs away for everyone to see, then the seat is empty and
    // nobody holds its hero. Last the host closes the room: whoever is left climbs, then the session ends.
    // Every machine watches every seat: the mount and climb poses, how high it was drawn, and the rope beside it.
    public sealed partial class LanPlaytest
    {
        int liftStage, liftNext, liftSeat;   // liftSeat: this machine's own, kept for after the session (seats go by who joined first)
        float liftAt, liftRoomAt, liftLastUp, liftBackAt;
        readonly HashSet<int> liftReports = new();
        readonly HashSet<int> liftMounted = new(), liftClimbed = new();
        readonly float[] liftTop = new float[4], liftOff = new float[4];
        readonly int[] liftFrames = new int[4], liftAlone = new int[4];   // climbing in the picture; of them with no ladder beside
        bool liftReported, liftLeaving, liftEnding;
        int liftWatchFrom = int.MaxValue;   // a guest: the boss room's epoch; it reports in the room after it
        Vector2? liftHangs;   // a guest: where the host says the ladder hangs, until it hangs there here too
        float liftHangsBy;
        readonly HashSet<int> liftSaw = new();

        void HandleLift(int sender, string kind, string payload)
        {
            if (kind == "qa/lift" && LanSession.IsHost) { liftReports.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
            else if (kind == "qa/lift-watch" && sender == 0 && !LanSession.IsHost) { LiftForget(); liftReported = false; liftWatchFrom = LanSession.RoomEpoch; }
            else if (kind == "qa/lift-saw" && LanSession.IsHost) { liftSaw.Add(sender); Debug.Log($"[LanTest] seat {sender}: lift: {payload}"); }
            else if (kind == "qa/lift-hangs" && sender == 0 && !LanSession.IsHost) { liftHangs = JsonUtility.FromJson<Vector2>(payload); liftHangsBy = Time.realtimeSinceStartup + 6f; }
            else if (kind == "qa/lift-press" && sender == 0 && payload == LanSession.LocalSeat.ToString()) StartCoroutine(LiftPress());
            else if (kind == "qa/lift-leave" && sender == 0 && payload == LanSession.LocalSeat.ToString())
            {
                LiftForget();
                liftLeaving = true; liftSeat = LanSession.LocalSeat; liftAt = Time.realtimeSinceStartup;
                LanMenu.ClimbOutForChecks();
            }
            else if (kind == "qa/lift-end" && sender == 0 && !LanSession.IsHost) { LiftForget(); liftEnding = true; liftAt = Time.realtimeSinceStartup; }
        }

        void LiftForget()
        {
            liftMounted.Clear(); liftClimbed.Clear();
            for (int i = 0; i < 4; i++) { liftTop[i] = liftOff[i] = 0f; liftFrames[i] = liftAlone[i] = 0; }
        }

        /// A guest: the ladder hangs in its picture where the host's does, and the far door's lamp has not turned teal.
        void LiftSeeHanging(LevelDirector level)
        {
            if (liftHangs is not { } want) return;
            var ropes = FindObjectsByType<LiftRope>(FindObjectsSortMode.None).Where(r => r.GetComponent<MeshRenderer>().enabled).ToArray();
            float off = ropes.Length == 0 ? 99f : ropes.Min(r => Mathf.Abs(RopeX(r) - want.x));
            var lamp = GameObject.Find("DoorLamp");
            var tint = lamp ? lamp.GetComponent<SpriteRenderer>().color : Color.red;
            if (level.WayUpHanging && level.WayUpAt is { } at && (at - want).sqrMagnitude < .001f && ropes.Length == 1 && off < .5f)
            {
                if (tint.g > tint.r) { Fail("lift: the far door's lamp is teal"); return; }
                liftHangs = null;
                LanSession.SendHost("qa/lift-saw", $"the ladder hangs at {at.x:0.0}, {at.y:0.0}, drawn {off:0.00} off");
            }
            else if (Time.realtimeSinceStartup > liftHangsBy) Fail($"lift: the ladder hangs at {want} on the host, here at {level.WayUpAt} with {ropes.Length} ropes, {off:0.0} off");
        }

        /// A guest at the ladder: the key stands over its hero, and E on its keyboard takes it up.
        System.Collections.IEnumerator LiftPress()
        {
            var level = FindFirstObjectByType<LevelDirector>();
            float until = Time.realtimeSinceStartup + 4f;
            string said = null;
            while (Time.realtimeSinceStartup < until && said != "E ")
            {
                if (LanWorld.TryShownPlace(LanSession.LocalSeat, out var at)) RoomProp.At(at, null, out said);
                yield return null;
            }
            if (said != "E ") { Fail("lift: no key over this hero at the ladder"); yield break; }
            using (var devices = new TestDevices("lift")) { yield return PressE(devices); yield return new WaitForSecondsRealtime(.3f); }
        }

        void LiftTell(LevelDirector level)
        {
            liftSaw.Clear();
            LanSession.Broadcast("qa/lift-hangs", JsonUtility.ToJson(level.WayUpAt.Value));
        }

        void LiftWatch()
        {
            var ropes = FindObjectsByType<LiftRope>(FindObjectsSortMode.None);
            for (int seat = 0; seat < count; seat++)
            {
                string clip = LanWorld.TestSeatClip(seat) ?? "";
                if (clip.EndsWith("-ladder-mount")) liftMounted.Add(seat);
                Vector3 at;
                if (LanSession.IsHost) { var p = LanWorld.ForSeat(seat); if (!p || !p.gameObject.activeSelf) continue; at = new Vector3(p.X, p.Depth, p.Body.height); }
                else if (!LanWorld.TryShownPlace(seat, out at)) continue;
                if (!clip.EndsWith("-ladder-climb")) continue;
                liftClimbed.Add(seat);
                liftTop[seat] = Mathf.Max(liftTop[seat], at.z);
                if (at.z < 1f || at.z > 6f) continue;
                float near = ropes.Where(r => r.GetComponent<MeshRenderer>().enabled).Select(r => Mathf.Abs(RopeX(r) - at.x)).DefaultIfEmpty(99f).Min();
                liftFrames[seat]++;
                if (near <= .9f) liftOff[seat] = Mathf.Max(liftOff[seat], near);
                else if (++liftAlone[seat] <= 2) Debug.Log($"[LanTest] lift: seat {seat} at {at.x:0.0}, {at.z:0.0} up in room {LanWorld.RoomId} {Time.realtimeSinceStartup - roomAt:0.00} s: ropes at {string.Join(" ", ropes.Select(r => RopeX(r).ToString("0.0") + (r.GetComponent<MeshRenderer>().enabled ? "" : "-")))}");
            }
        }
        static float RopeX(LiftRope r) => r.GetComponent<MeshRenderer>().bounds.center.x;

        string LiftSeen() => $"mounted [{string.Join(" ", liftMounted.OrderBy(x => x))}], climbed [{string.Join(" ", liftClimbed.OrderBy(x => x))}], " +
            $"up to {string.Join(" ", liftTop.Take(count).Select(v => v.ToString("0.0")))}, ladder beside at most {string.Join(" ", liftOff.Take(count).Select(v => v.ToString("0.00")))}, frames without one {string.Join(" ", liftAlone.Take(count).Select((v, i) => v + "/" + liftFrames[i]))}";

        /// Null when these seats were all seen climbing out of the picture on their ladders.
        string LiftWrong(IEnumerable<int> seats)
        {
            foreach (int seat in seats)
                if (!liftMounted.Contains(seat) || !liftClimbed.Contains(seat) || liftTop[seat] < 7f || liftFrames[seat] < 5 || liftAlone[seat] > 2)
                    return $"seat {seat} was not seen climbing away: {LiftSeen()}";
            return null;
        }

        /// The session has ended on this machine: expected of the guest told to leave, of the host that closed the room and
        /// of the guests it left. True = handled here.
        bool LiftEnded()
        {
            if (!liftLeaving && !liftEnding) return false;
            float took = Time.realtimeSinceStartup - liftAt;
            string wrong = LiftWrong(liftLeaving && ordinal != 0 ? new[] { liftSeat } : Enumerable.Range(0, count - 1));
            if (wrong != null) { Fail("lift: " + wrong); return true; }
            if (took < SkyLift.UpSeconds) { Fail($"lift: gone after {took:0.0} s, before the ladder was up"); return true; }
            Debug.Log($"[LanTest] lift: out {took:0.0} s after the way out was pressed; {LiftSeen()}");
            Pass();
            return true;
        }

        void LiftTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            LiftWatch();
            if (ordinal != 0) LiftSeeHanging(level);
            if (ordinal == 0) LiftHost(now, level, LanProgress.Campaign);
            else if (!liftReported && !liftLeaving && !liftEnding && LanSession.RoomEpoch > liftWatchFrom && now - roomAt > 1f && liftClimbed.Count > 0)
            {   // the room after the boss
                string wrong = LiftWrong(Enumerable.Range(0, count));
                if (wrong != null) { Fail("lift: " + wrong); return; }
                liftReported = true;
                LanSession.SendHost("qa/lift", "lift: " + LiftSeen());
            }
        }

        void LiftHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f || (liftStage is 0 or 1 or 4 && OnLift())) return;
            switch (liftStage)
            {
                case 0:   // the maze's entry (or the camp first)
                    if (!level.Cleared) { LiftClear(level); return; }
                    if (!level.Cleared || !LanProgress.CanAdvance) return;
                    if (s.UsesMaze && !Camp.Here)
                    {
                        string boss = s.Dealt.types.First(t => t.Value == "王").Key;
                        if (!LanWorld.Current.TestEnterCell(boss)) { Fail("lift: could not put the party in the boss room " + boss); return; }
                        liftStage = 1; return;
                    }
                    foreach (var slot in LanSession.Slots)
                        if (slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } a) LevelDirector.StandAtExit(a);
                    return;
                case 1:   // the boss room
                    if (level.Node.kind != NodeKind.Boss) { if (now - roomAt > 20f) Fail("lift: not in the boss room but " + level.Node.kind); else LiftClear(level); return; }
                    if (!level.Cleared) { LiftClear(level); return; }
                    if (!level.LeavesByLadder) { Fail("lift: the won boss room is not left by the ladder"); return; }
                    if (!level.WayUpHanging) { if (now - roomAt > 40f) Fail("lift: no ladder fell into the won boss room"); return; }
                    LiftTell(level);
                    foreach (var slot in LanSession.Slots)
                        if (slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } a) a.Teleport(LevelDirector.ExitX, 1.2f, 1f);
                    liftAt = now + 2f; liftRoomAt = roomAt; liftStage = 10;
                    return;
                case 10:   // the far door leads nowhere, and every guest has the ladder where it is
                    if (roomAt != liftRoomAt || OnLift()) { Fail("lift: the far door let someone out"); return; }
                    if (now < liftAt || liftSaw.Count < count - 1) return;
                    Debug.Log("[LanTest] lift: drop player 1 now");
                    liftAt = now; liftStage = 11;
                    return;
                case 11:
                    if (QuitOnline(1)) { if (now - liftAt > 30f) Fail("lift: player 1 did not drop"); return; }
                    Debug.Log("[LanTest] lift: bring player 1 back");
                    liftAt = now; liftBackAt = 0f; liftStage = 12;
                    return;
                case 12:   // back in the room it finds the ladder too
                    if (!QuitOnline(1) || !LanWorld.Available(LanWorld.ForSeat(QuitSeat(1)))) { if (now - liftAt > 60f) Fail("lift: player 1 did not come back"); return; }
                    if (liftBackAt == 0f) { liftBackAt = now; return; }
                    if (now - liftBackAt < 3f) return;
                    LiftTell(level);
                    liftAt = now; liftStage = 13;
                    return;
                case 13:
                    if (liftSaw.Count < count - 1) { if (now - liftAt > 10f) Fail("lift: player 1 does not say where the ladder is"); return; }
                    Gather();
                    LiftForget(); LanSession.Broadcast("qa/lift-watch", "");
                    liftAt = now + .6f; liftStage = 14;
                    return;
                case 14:   // player 1 takes it with its own key
                    if (now < liftAt) return;
                    LanWorld.ForSeat(QuitSeat(1)).Teleport(level.WayUpAt.Value.x - .6f, level.WayUpAt.Value.y, 1f);
                    LanSession.Broadcast("qa/lift-press", QuitSeat(1).ToString());
                    liftAt = now; liftStage = 15;
                    return;
                case 15:
                    if (!SkyLift.Holding(LanWorld.ForSeat(QuitSeat(1)))) { if (now - liftAt > 8f) Fail("lift: player 1 pressed E at the ladder and stays down"); return; }
                    Debug.Log("[LanTest] lift: player 1 took the ladder with its E");
                    liftNext = 0; liftAt = now + .9f; liftStage = 2;
                    return;
                case 2:   // the others one after the other; whoever is left still stand in the room
                    if (roomAt != liftRoomAt) { Fail($"lift: the room changed after {liftNext} of {count} had gone up"); return; }
                    if (now < liftAt) return;
                    if (liftNext > 0 && !SkyLift.Holding(LanWorld.ForSeat(liftNext - 1))) { Fail($"lift: seat {liftNext - 1} at the way out is not on a ladder"); return; }
                    while (liftNext < count && SkyLift.Holding(LanWorld.ForSeat(liftNext))) liftNext++;   // player 1 is up already
                    if (liftNext == count) { liftLastUp = now - .9f; liftStage = 3; return; }
                    LevelDirector.StandAtExit(LanWorld.ForSeat(liftNext++));
                    liftAt = now + .9f;
                    return;
                case 3:   // the next room, and what every guest saw
                    if (roomAt == liftRoomAt) { if (now - liftLastUp > 12f) Fail("lift: the party is up but the room does not change"); return; }
                    string wrong = LiftWrong(Enumerable.Range(0, count));
                    if (wrong != null) { Fail("lift: on the host " + wrong); return; }
                    if (roomAt - liftLastUp < SkyLift.UpSeconds) { Fail($"lift: the next room came {roomAt - liftLastUp:0.0} s after the last hero took the ladder"); return; }
                    if (liftReports.Count < count - 1) { if (now - roomAt > 20f) Fail("lift: guests missing in the reports"); return; }
                    Debug.Log($"[LanTest] lift: next room {roomAt - liftLastUp:0.0} s after the last hero took the ladder; {LiftSeen()}");
                    liftStage = 4;
                    return;
                case 4:   // on foot out of the interlude, into chapter 2's fight
                    if (level.Node.kind == NodeKind.Interlude)
                    {
                        if (!level.Cleared || !LanProgress.CanAdvance) return;
                        foreach (var slot in LanSession.Slots) if (slot.online) LevelDirector.StandAtExit(LanWorld.ForSeat(slot.seat));
                        return;
                    }
                    if (Camp.Here || level.Cleared) { Fail($"lift: expected a fight in chapter 2, not {level.Node.kind}, cleared {level.Cleared}"); return; }
                    LiftForget();
                    LanSession.Broadcast("qa/lift-leave", (count - 1).ToString());
                    liftAt = now; liftStage = 5;
                    return;
                case 5:   // the last seat leaves in the middle of it
                    int gone = count - 1;
                    if (LanSession.Slots.Any(x => x.seat == gone && x.online)) { if (now - liftAt > 8f) Fail("lift: the seat that left is still here"); return; }
                    wrong = LiftWrong(new[] { gone });
                    if (wrong != null) { Fail("lift: on the host " + wrong); return; }
                    var left = LanWorld.ForSeat(gone);
                    if (left.gameObject.activeSelf || SkyLift.Holding(left) || left.Body.height > .05f) { if (now - liftAt > 5f) Fail($"lift: the hero of the empty seat is still there (active {left.gameObject.activeSelf}), held ({SkyLift.Holding(left)}) or up in the air ({left.Body.height:0.00})"); return; }
                    for (int i = 0; i < gone; i++) if (SkyLift.Holding(LanWorld.ForSeat(i))) { Fail($"lift: seat {i} stayed but is held"); return; }
                    Debug.Log($"[LanTest] lift: seat {gone} left {now - liftAt:0.0} s after it pressed, the others fight on; {LiftSeen()}");
                    liftAt = now + 1f; liftStage = 6;
                    return;
                case 6:   // and the host closes the room
                    if (now < liftAt) return;
                    LiftForget(); LanSession.Broadcast("qa/lift-end", "");
                    liftEnding = true; liftAt = now; liftStage = 7;
                    LanMenu.ClimbOutForChecks();
                    return;
            }
        }

        static void LiftClear(LevelDirector level)
        {
            foreach (var enemy in Enemy.All.ToArray())
                if (enemy && enemy.Alive)
                    DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                        min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
        }
    }
}
#endif
