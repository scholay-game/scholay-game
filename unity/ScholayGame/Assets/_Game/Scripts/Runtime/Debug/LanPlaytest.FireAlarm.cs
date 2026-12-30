#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario firealarm` (第 1 章火警, 第一百五十五段): the party leaves camp into chapter 1's entry room, where the check
    // puts a fire alarm (FireAlarmTriggers.TestEveryRoom). In the fight the host sets seat 1's hero at the alarm; that
    // guest presses E (help) on its own machine, and the host must pull the alarm for it: the change waits in the room and
    // the alarm cannot be pulled again. Then the host wins the room, and at that moment its doors must change by
    // themselves (a fire door down, a fire exit open; one of the two when only one can). Every guest must draw the
    // pulled alarm from the host's pictures, have the same maze, draw the same doors and have played the broadcast.
    public sealed partial class LanPlaytest
    {
        int alarmStage;
        float alarmAt;
        readonly System.Collections.Generic.HashSet<int> alarmAcks = new();
        bool alarmPress, alarmSeen;

        void HandleFireAlarm(int sender, string kind, string payload)
        {
            if (kind == "qa/alarm-press" && sender == 0 && !LanSession.IsHost) { alarmPress = true; alarmAt = Time.unscaledTime; }
            else if (kind == "qa/alarm-look" && sender == 0 && !LanSession.IsHost) { alarmLook = payload; alarmAt = Time.unscaledTime; }
            else if (kind == "qa/alarm-plan" && sender == 0 && !LanSession.IsHost) { planWant = payload; alarmAt = Time.unscaledTime; }
            else if (kind == "qa/alarm-plan-ok" && LanSession.IsHost) { planAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
            else if (kind == "qa/alarm-ok" && LanSession.IsHost) { alarmAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
        }

        void FireAlarmTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            var s = LanProgress.Campaign;
            if (ordinal == 0) FireAlarmHost(now, level, s);
            else FireAlarmGuest(now);
        }

        void FireAlarmHost(float now, LevelDirector level, CampaignState s)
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
            switch (alarmStage)
            {
                case 0:
                {   // seat 1 to the alarm; it presses E from its own machine
                    var spot = FireAlarmTriggers.AlarmSpot();
                    var guest = LanWorld.ForSeat(1);
                    if (level.Cleared) { Fail("the room was won before the alarm was pulled"); return; }
                    // walked into: which door it will shut and which it will open is decided and stands in the room, on
                    // every machine (the shutter box over one door, the shut fire door in a wall)
                    if (!planSent)
                    {
                        string stands = StandingDoors();
                        if (!MazeShifts.Planned(s) || stands.Split(' ').Length < 2)
                        {
                            if (now - roomAt > 8f) Fail($"the alarm room has no door standing ready to shut and one to open: plan '{s.Layout.planShut}' / '{s.Layout.planOpen}', standing '{stands}' ({FireAlarmTriggers.Describe()})");
                            return;
                        }
                        Debug.Log($"[LanTest] firealarm: walked in, the host shows {stands} (will shut the door to {s.Layout.planShut}, open one to {s.Layout.planOpen})");
                        LanSession.Broadcast("qa/alarm-plan", stands + "|" + s.Layout.planShut + "|" + s.Layout.planOpen);
                        planSent = true; alarmAt = now;
                        return;
                    }
                    if (planAcks.Count < count - 1) { if (now - alarmAt > 12f) Fail("not every guest shows the doors standing ready as the host does"); return; }
                    if (spot == null || !guest) { Fail($"no fire alarm to pull in the entry room ({FireAlarmTriggers.Describe()})"); return; }
                    guest.Teleport(spot.Value.x + .2f, spot.Value.y, 1f);
                    LanSession.Broadcast("qa/alarm-press", "");
                    alarmAt = now; alarmStage = 1;
                    return;
                }
                case 1:
                {
                    var guest = LanWorld.ForSeat(1);
                    if (!FireAlarmTriggers.Pulled)
                    {   // keep it there while the press comes in
                        var spot = FireAlarmTriggers.ButtonSpot();
                        if (guest && spot != null) { guest.Body.x = spot.Value.x + .2f; guest.Body.depth = spot.Value.y; }
                        if (now - alarmAt > 12f) Fail("seat 1 pressed E at the fire alarm, but the host did not pull it");
                        return;
                    }
                    if (s.Layout.pending != FireAlarmTriggers.Alarm || s.Layout.pendingCell != s.MazeCell) { Fail($"the alarm was pulled, but '{s.Layout.pending}' waits in '{s.Layout.pendingCell}'"); return; }
                    if (s.Layout.shifts != 0) { Fail("the doors changed in the middle of the fight"); return; }
                    if (FireAlarmTriggers.AlarmSpot() != null || (guest && FireAlarmTriggers.Interact(guest))) { Fail("the pulled alarm can be pulled again"); return; }
                    if (!s.Layout.used.Contains(s.MazeCell)) { Fail("the pulled alarm is not kept as used"); return; }
                    Debug.Log($"[LanTest] firealarm: seat 1 pulled the alarm from its machine; '{s.Layout.pending}' waits for the room to be won");
                    alarmAt = now; alarmStage = 2;
                    return;
                }
                case 2:
                {   // the room is won: the doors change at that moment, by themselves
                    if (!level.Cleared)
                    {
                        foreach (var enemy in Enemy.All.ToArray())
                            if (enemy && enemy.Alive)
                                DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                                    min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                        alarmAt = now;
                        return;
                    }
                    if (s.Layout.shifts == 0)
                    {
                        if (now - alarmAt > 3f) Fail($"the room was won, but its doors did not change ('{s.Layout.pending}' waits)");
                        return;
                    }
                    if (ShiftDoors(level) != ShiftWant(s)) { Fail($"the host draws doors {ShiftDoors(level)}, the maze says {ShiftWant(s)}"); return; }
                    Debug.Log($"[LanTest] firealarm: the room was won and its doors changed {now - alarmAt:0.00} s later: {s.Layout.lastKind}, shut {string.Join(" ", s.Layout.lastShut)}, opened {string.Join(" ", s.Layout.lastOpened)}");
                    LanSession.Broadcast("qa/alarm-look", JsonUtility.ToJson(s.Layout));
                    alarmAcks.Clear(); alarmAt = now; alarmStage = 3;
                    return;
                }
                case 3:
                    if (alarmAcks.Count < count - 1) { if (now - alarmAt > 15f) Fail("not every guest drew the pulled alarm, the same doors and the broadcast"); return; }
                    alarmStage = 4;
                    return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        void FireAlarmGuest(float now)
        {
            if (alarmPress && LanSession.LocalSeat == 1)   // seat 1, whichever process got it
            {   // E held for half a second: the first frame sends the press
                bool down = now - alarmAt < .5f;
                LanWorld.TestInput(Vector2.zero, help: down);
                if (!down) alarmPress = false;
            }
            if (planWant != null && !planSeen)
            {
                var c = LanProgress.Campaign;
                string have = StandingDoors() + "|" + c.Layout.planShut + "|" + c.Layout.planOpen;
                if (have == planWant) { planSeen = true; LanSession.SendHost("qa/alarm-plan-ok", "shows the doors standing ready: " + have); }
                else if (now - alarmAt > 10f) Fail($"this guest shows '{have}' before the alarm, the host '{planWant}'");
            }
            if (alarmSeen || alarmLook == null) return;
            bool pulled = false;
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                if (sr && sr.enabled && sr.sprite) pulled |= sr.sprite.name == "c1-fire-alarm-pulled";
            var s = LanProgress.Campaign;
            var level = FindFirstObjectByType<LevelDirector>();
            string mine = JsonUtility.ToJson(s.Layout), doors = level ? ShiftDoors(level) : "?";
            if (!pulled || mine != alarmLook || doors != ShiftWant(s) || MazeMiniMap.Broadcasts == 0)
            {
                if (now - alarmAt > 20f) Fail($"this guest draws the alarm {(pulled ? "pulled" : "up")}, doors {doors} (the maze says {ShiftWant(s)}), played {MazeMiniMap.Broadcasts} broadcasts; its maze is {mine}, the host's {alarmLook}");
                return;
            }
            alarmSeen = true;
            LanSession.SendHost("qa/alarm-ok", $"draws the pulled alarm and doors {doors}, played the broadcast");
            if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }
        string alarmLook, planWant;
        bool planSent, planSeen;
        readonly System.Collections.Generic.HashSet<int> planAcks = new();

        /// The chapter's own doors standing in the room this machine shows (DoorShift's frames), by name.
        static string StandingDoors()
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (var f in FindObjectsByType<DoorFrames>(FindObjectsSortMode.None))
                if (f && f.TryGetComponent<SpriteRenderer>(out var sr) && sr.enabled && sr.sprite) names.Add(f.name.Replace("MazeDoorShift-", "") + ":" + sr.sprite.name);
            names.Sort(string.CompareOrdinal);
            return string.Join(" ", names);
        }
    }
}
#endif
