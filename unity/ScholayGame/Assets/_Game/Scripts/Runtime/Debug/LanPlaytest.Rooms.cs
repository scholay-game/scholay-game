#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario rooms` (第 7 阶段房间线 7e 挑战房): the party leaves camp into chapter 1's maze and the door votes take it
    // toward the nearest 挑战房 (DriveMazeDoor). In the room beside it every guest must have the sign of that room's rule by
    // the door. In the 挑战房 every guest must watch the host's rule with as many waves. Then, enemies held still, the
    // host tries what a guest must see: 无伤 with seat 1 hit (only seat 1 missed it, with its own notice; nobody else),
    // 撑过三波 (three waves on every machine), 守住仪器 (the instrument from the host's picture, then broken: the broken
    // picture, the party missed it), and 无伤 once more, fresh, seat 1 hit again (the rule to the end). The host clears the
    // room: every seat gets its own crate, seat 1's one colour lower and nobody else's (each by its own result); seat 1
    // ends on 「挑战没做到 · 箱子降一档」, every other guest on 「挑战完成 · 箱子照常」.
    public sealed partial class LanPlaytest
    {
        int roomsStage;
        float roomsAt;
        string roomsTarget, roomsSignRoom;
        string roomsAsk, roomsAskArgs;          // host: what every guest is asked to see now; guest: the last ask
        float roomsAskAt;
        readonly HashSet<int> roomsAcks = new();
        bool roomsAnswered;                     // guest: the last ask is answered

        void HandleRooms(int sender, string kind, string payload)
        {
            if (kind == "qa/rooms" && sender == 0 && !LanSession.IsHost)
            {
                int bar = payload.IndexOf('|');
                roomsAsk = bar < 0 ? payload : payload.Substring(0, bar);
                roomsAskArgs = bar < 0 ? "" : payload.Substring(bar + 1);
                roomsAskAt = Time.realtimeSinceStartup; roomsAnswered = false;   // the ticks' clock
            }
            else if (kind == "qa/rooms-ok" && LanSession.IsHost)
            {
                int bar = payload.IndexOf('|');
                if (bar > 0 && payload.Substring(0, bar) == roomsAsk) roomsAcks.Add(sender);
                Debug.Log($"[LanTest] seat {sender}: rooms {payload}");
            }
        }

        void RoomsTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            var s = LanProgress.Campaign;
            if (ordinal == 0) RoomsHost(now, level, s);
            else RoomsGuest(now, level);
        }

        // ---------------------------------------------------------------- the host
        void Ask(string step, string args)
        {
            roomsAsk = step; roomsAskArgs = args; roomsAskAt = Time.realtimeSinceStartup;
            roomsAcks.Clear();
            LanSession.Broadcast("qa/rooms", step + "|" + args);
            Debug.Log($"[LanTest] rooms: every guest to see {step} {args}");
        }

        /// The guests' answers to the last ask still to come (fails after 20 s).
        bool Waiting(float now)
        {
            if (roomsAsk == null) return false;
            if (roomsAcks.Count >= count - 1) { roomsAsk = null; return false; }
            if (now - roomsAskAt > 20f)
            {
                var missing = LanSession.Slots.Where(x => x.seat != 0 && x.online && !roomsAcks.Contains(x.seat)).Select(x => x.seat);
                Fail($"rooms: no answer to '{roomsAsk} {roomsAskArgs}' from seat {string.Join(", ", missing)}");
            }
            return true;
        }

        static void KillAll()
        {
            foreach (var enemy in Enemy.All.ToArray())
                if (enemy && enemy.Alive)
                    DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                        min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
        }

        void RoomsHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f) return;   // the ladder still holds the heroes
            if (!s.UsesMaze)
            {   // camp: everyone walks out to the right
                if (!level.Cleared || !LanProgress.CanAdvance) return;
                foreach (var slot in LanSession.Slots)
                {
                    var actor = LanWorld.ForSeat(slot.seat);
                    if (slot.online && actor && actor.IsAlive) LevelDirector.StandAtExit(actor);
                }
                return;
            }
            if (Waiting(now)) return;
            var c = level.Challenge;
            if (roomsStage == 0)
            {   // on the way to the 挑战房
                if (c) { roomsTarget = s.MazeCell; roomsStage = 1; roomsAt = now; return; }
                if (!level.Cleared) { KillAll(); return; }
                if (!LanProgress.CanAdvance) return;
                var beside = s.MazeOpenDoors().Find(d => s.MazeCode(d.to) == "挑" && !s.MazeIsCleared(d.to));
                if (beside.to != null && roomsSignRoom != s.MazeCell)
                {   // the room beside it: the sign by its door, here and on every guest
                    roomsSignRoom = s.MazeCell;
                    var rule = ChallengeRules.Of(s.mazeSeed, s.chapter, beside.to);
                    var sign = ChallengeSigns.SignAt(beside.side);
                    if (!sign || sign.rule != rule || sign.to != beside.to)
                    { Fail($"rooms: the host has no sign of {ChallengeRules.Short(rule)} by the {beside.side} door of {s.MazeCell} (to {beside.to})"); return; }
                    Debug.Log($"[LanTest] rooms: in {s.MazeCell} the {beside.side} door leads to the 挑战房 {beside.to}, sign {ChallengeRules.Short(rule)}");
                    Ask("sign", $"{(int)beside.side}|{(int)rule}|{beside.to}");
                    return;
                }
                DriveMazeDoor();
                return;
            }
            if (!c) { Fail("rooms: the 挑战房 lost its challenge"); return; }
            switch (roomsStage)
            {
                case 1:
                {   // the first wave in, enemies held still: every guest watches the host's rule
                    if (level.Wave == 0) { if (now - roomsAt > 12f) Fail("rooms: no wave in the 挑战房"); return; }
                    Enemy.AiPaused = true;
                    var rule = ChallengeRules.Of(s.mazeSeed, s.chapter, roomsTarget);
                    if (c.Rule != rule) { Fail($"rooms: the host watches {c.Rule}, the seed says {rule}"); return; }
                    Debug.Log($"[LanTest] rooms: the 挑战房 {roomsTarget} watches {ChallengeRules.Short(rule)} over {level.TotalWaves} waves");
                    Ask("rule", $"{(int)rule}|{roomsTarget}|{level.TotalWaves}");
                    roomsStage = 2;
                    return;
                }
                case 2:
                case 6:
                {   // 无伤: seat 1 takes a hit (the second time a fresh 无伤, nothing missed yet, kept to the end of the room)
                    c = level.DevChallenge(ChallengeRule.NoHit);
                    var hit = LanWorld.ForSeat(1);
                    var e = Enemy.All.FirstOrDefault(o => o && o.Alive);
                    if (!hit || !e) { Fail("rooms: no seat 1 hero or no enemy for 无伤"); return; }
                    CombatEvents.RaiseHurt(hit, e, 5);
                    if (!c.Failed(1) || c.Failed(0) || c.PartyFailed) { Fail($"rooms: 无伤 on the host: seat 1 {c.Failed(1)}, host {c.Failed(0)}, party {c.PartyFailed}"); return; }
                    Ask(roomsStage == 2 ? "nohit" : "again", "1");
                    roomsStage++;
                    return;
                }
                case 3:
                    level.DevChallenge(ChallengeRule.ThreeWaves);
                    if (level.TotalWaves != 3) { Fail($"rooms: 撑过三波 on the host: {level.TotalWaves} waves"); return; }
                    Ask("waves", "3");
                    roomsStage = 4;
                    return;
                case 4:
                    level.DevChallenge(ChallengeRule.Guard);
                    Ask("device", "whole");
                    roomsStage = 5;
                    return;
                case 5:
                    c.DevDevice(0f);
                    if (!c.PartyFailed) { Fail("rooms: the broken instrument did not miss it for the party"); return; }
                    Ask("device", "broken");
                    roomsStage = 6;
                    return;
                case 7:
                {   // cleared: each seat's own crate, only seat 1's one colour lower
                    Enemy.AiPaused = false;
                    if (!level.Cleared) { KillAll(); return; }
                    if (!c.Done) return;
                    var field = level.GearFloor;
                    var crates = new List<string>();
                    foreach (var slot in LanSession.Slots)
                    {
                        if (!slot.online) continue;
                        int want = slot.seat == 1 ? 1 : 0, got = level.ChallengeCrateDown[slot.seat], n = field ? field.CratesOf(slot.seat) : 0;
                        if (n != 1 || got != want)
                        { Fail($"rooms: seat {slot.seat}'s crate: {n} crates, taken down {got} (want 1 crate, down {want})"); return; }
                        crates.Add($"seat {slot.seat} down {got}");
                    }
                    Debug.Log($"[LanTest] rooms: the 挑战房 cleared, {c.StatusLine(out _)}; one crate each: {string.Join(", ", crates)}");
                    Ask("done", "1");
                    roomsStage = 8;
                    return;
                }
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        // ---------------------------------------------------------------- a guest
        void RoomsGuest(float now, LevelDirector level)
        {
            if (roomsAsk == null || roomsAnswered) return;
            string[] a = roomsAskArgs.Split('|');
            int seat = LanSession.LocalSeat;
            var c = ChallengeRoom.Current;
            string line = c ? c.StatusLine(out _) ?? "" : "";
            string seen = null, wrong;
            switch (roomsAsk)
            {
                case "sign":
                {
                    var side = (CampaignState.MazeSide)int.Parse(a[0]);
                    var rule = (ChallengeRule)int.Parse(a[1]);
                    var sign = ChallengeSigns.SignAt(side);
                    var art = sign ? sign.GetComponentInChildren<SpriteRenderer>() : null;
                    string drawn = art && art.enabled && art.sprite ? art.sprite.name : "nothing";
                    RoomProp.At(LevelDirector.MazeDoorSpot(side), null, out string words);
                    wrong = $"sign {(sign ? ChallengeRules.Short(sign.rule) + " to " + sign.to : "none")}, drawn {drawn}, on the mat 「{words}」";
                    if (sign && sign.rule == rule && sign.to == a[2] && drawn == ChallengeRules.SignSprite(rule) && words == ChallengeRules.SignWords(rule))
                        seen = $"the sign of {ChallengeRules.Short(rule)} by the {side} door, 「{words}」 on the mat";
                    break;
                }
                case "rule":
                {
                    var rule = (ChallengeRule)int.Parse(a[0]);
                    wrong = $"{(c ? c.Cell + " " + c.Rule : "no challenge")}, {level.TotalWaves} waves, 「{line}」";
                    if (c && c.Rule == rule && c.Cell == a[1] && level.TotalWaves == int.Parse(a[2]) && line.Contains(ChallengeRules.Short(rule)))
                        seen = $"{ChallengeRules.Short(rule)} in {c.Cell}, {level.TotalWaves} waves, 「{line}」";
                    break;
                }
                case "nohit":
                {
                    int hit = int.Parse(a[0]);
                    string notice = c ? c.NoticeLine : null;
                    wrong = $"{(c ? c.Rule.ToString() : "no challenge")}, missed {(c && c.Failed(seat))}, 「{line}」, notice 「{notice}」";
                    if (c && c.Rule == ChallengeRule.NoHit && !c.PartyFailed)
                    {
                        if (seat == hit && c.Failed(seat) && line.Contains("没做到") && notice != null && notice.Contains("你的箱子降一档"))
                            seen = $"its own miss: 「{line}」, 「{notice}」";
                        else if (seat != hit && c.Failed(hit) && !c.Failed(seat) && !line.Contains("没做到"))
                            seen = $"seat {hit}'s miss, not its own: 「{line}」";
                    }
                    break;
                }
                case "again":
                {   // a fresh 无伤 after the party missed 守住仪器: seat 1's miss again, nobody else's, the party's gone
                    int hit = int.Parse(a[0]);
                    wrong = $"{(c ? c.Rule.ToString() : "no challenge")}, seat {hit} missed {(c && c.Failed(hit))}, this one {(c && c.Failed(seat))}, party {(c && c.PartyFailed)}, 「{line}」";
                    if (c && c.Rule == ChallengeRule.NoHit && !c.PartyFailed && c.Failed(hit) && c.Failed(seat) == (seat == hit) && line.Contains("没做到") == (seat == hit))
                        seen = seat == hit ? $"its own miss again: 「{line}」" : $"seat {hit}'s miss, not its own: 「{line}」";
                    break;
                }
                case "waves":
                    wrong = $"{(c ? c.Rule.ToString() : "no challenge")}, {level.TotalWaves} waves, 「{line}」";
                    if (c && c.Rule == ChallengeRule.ThreeWaves && level.TotalWaves == 3 && line.Contains("撑过三波"))
                        seen = $"three waves, 「{line}」";
                    break;
                case "device":
                {
                    bool broken = a[0] == "broken";
                    string want = broken ? "room-challenge-device-broken" : "room-challenge-device";
                    bool drawn = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Any(r => r && r.enabled && r.sprite && r.sprite.name == want);
                    wrong = $"{(c ? c.Rule.ToString() : "no challenge")}, {want} drawn {drawn}, party missed {(c && c.PartyFailed)}, 「{line}」";
                    if (c && c.Rule == ChallengeRule.Guard && drawn && c.PartyFailed == broken && line.Contains("守住仪器") && line.Contains("没做到") == broken)
                        seen = $"the {(broken ? "broken " : "")}instrument from the host's picture, 「{line}」";
                    break;
                }
                case "done":
                {   // the one who missed: its crate one colour lower; everyone else's as usual
                    string want = seat == int.Parse(a[0]) ? "挑战没做到 · 箱子降一档" : "挑战完成 · 箱子照常";
                    wrong = $"done {(c && c.Done)}, 「{line}」 (want 「{want}」)";
                    if (c && c.Done && line == want) seen = $"「{line}」";
                    break;
                }
                default:
                    wrong = "an ask it does not know";
                    break;
            }
            if (seen == null)
            {
                if (now - roomsAskAt > 15f) Fail($"rooms: {roomsAsk} {roomsAskArgs} not as on the host: {wrong}");
                return;
            }
            roomsAnswered = true;
            Debug.Log($"[LanTest] rooms: {roomsAsk}: {seen}");
            LanSession.SendHost("qa/rooms-ok", roomsAsk + "|" + seen);
            if (roomsAsk == "done" && !sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }
    }
}
#endif
