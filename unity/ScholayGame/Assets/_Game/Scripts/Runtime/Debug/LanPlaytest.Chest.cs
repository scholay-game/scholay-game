#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario chest` (第 7 阶段房间线 7e 宝箱机关、补给房): in the first maze room every machine lays the same
    // mechanism (DevChest, the seed's dice), and the guests press E at it from their own machines, the host judging.
    // 拉杆: seat 1 pulls a wrong lever (every guest sees the spark and the levers back), then the guests pull the order
    // in turn (every guest sees the circuit close and the lock light). 天平: guests carry the answer's weights to the
    // right pan (every guest draws the weight over the carrier's head, then on the pan; the beam level, the lock lit).
    // Each solved mechanism drops one crate for every seat (its own dice and flag), once.
    // 补给房: seat 1 at half health drinks the middling bottle (the host heals it 40%; seat 1 sees its own health rise
    // and its bottle drunk; the others see theirs still full). Then the door votes take the party, room by room, into the
    // chapter's dealt 补给房 (「补」, 第一百三十五段): every machine has its three bottles there by itself, as the host's
    // dice; seat 1 drinks the middling one again and the host's voyage keeps who drank what.
    public sealed partial class LanPlaytest
    {
        int chestStage, chestStep;
        float chestAt;
        string chestMade;                       // guest: the mechanism it laid for the host's ask
        int chestPressSeat = -1;                // host: the seat it holds at a spot while its E comes in
        Vector2 chestPressSpot;
        Func<bool> chestDone;                   // host: what the press must bring about
        string chestWhat;
        float chestPressFrom, chestPressUntil;  // guest: E held down from, until
        bool chestPressing;
        int chestHpWant;                        // host: seat 1's health after the middling bottle
        string chestSupplyCell, chestWalkFrom;  // host: the dealt 补给房, the room the last door vote left
        readonly List<string> chestWalked = new();

        void HandleChest(int sender, string kind, string payload)
        {
            HandleRooms(sender, kind, payload);   // qa/rooms and qa/rooms-ok, as the 挑战房 scenario
            if (kind == "qa/chest-press" && sender == 0 && int.TryParse(payload, out int seat) && seat == LanSession.LocalSeat)
            {   // the host can judge a press, ask about it and send the next one inside the half second E stays down: let go
                // first then, or the two run together into one long press and the host sees one E (on the ticks' clock)
                chestPressFrom = Time.realtimeSinceStartup + (chestPressing ? .2f : 0f);
                chestPressUntil = chestPressFrom + .5f;
            }
        }

        void ChestTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (ordinal == 0) ChestHost(now, level, LanProgress.Campaign);
            else ChestGuest(now, level);
        }

        // ---------------------------------------------------------------- the host
        /// A hero still on the ladder into this room: moved, it goes back to the ladder's foot; its E does nothing yet.
        static bool OnLadder() => LanSession.Slots.Any(x => x != null && x.online && SkyLift.Holding(LanWorld.ForSeat(x.seat)));

        /// Seat `seat` to `spot` and its E from its own machine; `done` must follow within 12 s.
        void Press(int seat, Vector2 spot, string what, Func<bool> done)
        {
            var p = LanWorld.ForSeat(seat);
            if (!p) { Fail($"{scenario}: no hero for seat {seat}"); return; }
            p.Teleport(spot.x, spot.y, 1f);
            chestPressSeat = seat; chestPressSpot = spot; chestDone = done; chestWhat = what; chestAt = Time.realtimeSinceStartup;
            LanSession.Broadcast("qa/chest-press", seat.ToString());
            Debug.Log($"[LanTest] {scenario}: seat {seat} presses E at {spot.x:0.0},{spot.y:0.0}: {what}");
        }

        /// A press still coming in (holds the hero at its spot; fails after 12 s).
        bool Pressing(float now)
        {
            if (chestPressSeat < 0) return false;
            if (chestDone()) { chestPressSeat = -1; return false; }
            var p = LanWorld.ForSeat(chestPressSeat);
            if (p) { p.Body.x = chestPressSpot.x; p.Body.depth = chestPressSpot.y; }
            if (now - chestAt > 12f)
            {
                RoomProp.At(chestPressSpot, p, out string hint);
                var l = ChestRoom.Current ? ChestRoom.Current.Levers : null;
                Fail($"{scenario}: seat {chestPressSeat} pressed E for '{chestWhat}', but the host did not see it happen " +
                     $"(the hero at {(p ? $"{p.X:0.00},{p.Depth:0.00} {p.State} alive {p.IsAlive}" : "none")}, away {LanWorld.Away(chestPressSeat)}, " +
                     $"the prompt there 「{hint}」, levers on {(l != null ? l.done : -1)} wrong {(l != null ? l.wrong : -1)})");
            }
            return true;
        }

        int Turn(int i) => 1 + i % Mathf.Max(1, count - 1);   // guest seats take turns

        /// Host, a mechanism just solved: its one release went to every seat, each with a crate of its own on the floor.
        bool CrateEach(LevelDirector level, string what)
        {
            var want = LanSession.Slots.Where(x => x.online).Select(x => x.seat).OrderBy(x => x).ToList();
            var field = level.GearFloor;
            string got = string.Join(",", level.ReleasedTo), mine = string.Join(", ", want.Select(x => $"{x}: {(field ? field.CratesOf(x) : 0)}"));
            if (!level.ReleasedTo.SequenceEqual(want) || want.Any(x => !field || field.CratesOf(x) < 1))
            { Fail($"{scenario}: {what}: the crate went to seats {got} (want {string.Join(",", want)}), crates on the floor {mine}"); return false; }
            Debug.Log($"[LanTest] {scenario}: {what}: one crate for every seat ({got}), crates on the floor {mine}");
            return true;
        }

        void ChestHost(float now, LevelDirector level, CampaignState s)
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
            if (Waiting(now) || Pressing(now)) return;
            if (!level.Cleared) { KillAll(); return; }
            var chest = level.Chest;
            switch (chestStage)
            {
                case 0:
                {   // 拉杆 on every machine
                    var made = level.DevChest(ChestStyle.Levers);
                    if (!made) { Fail($"chest: no levers in {s.MazeCell}"); return; }
                    Debug.Log($"[LanTest] chest: levers in {s.MazeCell}, the order {string.Join("", made.Levers.order)}");
                    Ask("make", "levers|" + string.Join("", made.Levers.order));
                    chestStage = 1;
                    return;
                }
                case 1:
                {   // a wrong one first, from seat 1's machine
                    var l = chest.Levers;
                    Press(1, l.Spot(l.order[1]), "a wrong lever", () => l.wrong >= 1);
                    chestStage = 2;
                    return;
                }
                case 2:
                    if (chest.Levers.done != 0) { Fail($"chest: the wrong lever left {chest.Levers.done} on"); return; }
                    Ask("levers", "wrong");
                    chestStage = 3; chestStep = 0;
                    return;
                case 3:
                {   // the order, the guests in turn
                    var l = chest.Levers;
                    if (chestStep < ChestLevers.Count)
                    {
                        int i = chestStep++;
                        Press(Turn(i), l.Spot(l.order[i]), $"lever {i + 1} of the order", () => l.done >= i + 1 || chest.Solved);
                        return;
                    }
                    if (!chest.Solved || chest.Released != 1) { Fail($"chest: levers in order, solved {chest.Solved}, released {chest.Released}"); return; }
                    if (!CrateEach(level, "levers solved")) return;
                    Ask("levers", "solved");
                    chestStage = 4;
                    return;
                }
                case 4:
                {   // 天平 on every machine
                    var made = level.DevChest(ChestStyle.Balance);
                    if (!made) { Fail("chest: no balance"); return; }
                    Debug.Log($"[LanTest] chest: a balance of {made.Balance.target} dots, the answer {string.Join("", made.Balance.Answer())}");
                    Ask("make", "balance|" + made.Balance.target);
                    chestStage = 5; chestStep = 0;
                    return;
                }
                case 5:
                {   // the answer's weights to the right pan: picked up (every guest draws it carried), then put on
                    var b = chest.Balance;
                    var answer = b.Answer();
                    int w = chestStep / 3 < answer.Length ? answer[chestStep / 3] : -1;
                    int seat = Turn(chestStep / 3);
                    if (w < 0)
                    {
                        if (!chest.Solved || chest.Released != 1) { Fail($"chest: the answer on the pan, solved {chest.Solved}, released {chest.Released}"); return; }
                        if (!CrateEach(level, "balance solved")) return;
                        Ask("balance", "solved|" + string.Join("", answer));
                        chestStage = 6;
                        return;
                    }
                    switch (chestStep++ % 3)
                    {
                        case 0: Press(seat, b.FloorSpot(w), $"pick up the {ChestBalance.Dots(w)}-dot weight", () => b.where[w] == 2 && b.carrier[w] == seat); return;
                        case 1: Ask("carry", $"{w}|{seat}"); return;
                        default: Press(seat, b.PanSpot, $"the {ChestBalance.Dots(w)}-dot weight onto the pan", () => b.where[w] == 1); return;
                    }
                }
                case 6:
                {   // 补给房 on every machine
                    var r = level.DevSupply();
                    if (!r) { Fail("chest: no supply room"); return; }
                    Ask("make", "supply|" + string.Join("", r.placed));
                    chestStage = 7;
                    return;
                }
                case 7:
                {   // seat 1 at half health drinks the middling one
                    var r = level.Supply;
                    var p = LanWorld.ForSeat(1);
                    if (!r || !p) { Fail("chest: no supply room or no seat 1"); return; }
                    p.SetFormHealth(p.maxHp / 2);
                    chestHpWant = Mathf.Min(p.maxHp, p.maxHp / 2 + Mathf.CeilToInt(p.maxHp * SupplyRoom.HealMid));
                    Press(1, r.Spot(1), "drink the middling bottle", () => r.Drank(1, 1));
                    chestStage = 8;
                    return;
                }
                case 8:
                {
                    var p = LanWorld.ForSeat(1);
                    if (p.Hp != chestHpWant) { Fail($"chest: seat 1 drank the middling bottle at half health: {p.Hp}, want {chestHpWant}"); return; }
                    Ask("supply", $"1|{p.Hp}");
                    chestStage = 9;
                    return;
                }
                case 9:
                {   // the door votes, room by room, into the dealt 补给房 (every hero in the door: the shortest reading)
                    if (OnLadder()) return;   // a hero moved to the door while the ladder still holds it is put back at its foot
                    chestSupplyCell ??= s.Dealt.types.FirstOrDefault(kv => kv.Value == "补").Key;
                    if (chestSupplyCell == null) { Fail($"chest: chapter {s.chapter} dealt no 补给房"); return; }
                    if (chestWalked.Count == 0) chestWalked.Add(s.MazeCell);
                    if (s.MazeCell == chestSupplyCell) { chestStage = 11; return; }
                    var side = StepToward(s, chestSupplyCell);
                    if (side == null) { Fail($"chest: no way from {s.MazeCell} to the 补给房 {chestSupplyCell} through rooms not cleared yet"); return; }
                    chestWalkFrom = s.MazeCell; chestAt = now;
                    HoldInDoor(side.Value);
                    chestStage = 10;
                    return;
                }
                case 10:
                    if (s.MazeCell == chestWalkFrom)
                    {
                        if (now - chestAt > 25f) { Fail($"chest: the door vote did not take the party out of {chestWalkFrom}"); return; }
                        return;
                    }
                    chestWalked.Add(s.MazeCell);
                    chestStage = 9;
                    return;
                case 11:
                {   // in it: the room's own bottles, on every machine (once the ladder has let everyone go: on it, E does nothing)
                    if (OnLadder()) return;
                    var r = level.Supply;
                    if (level.Node.kind != NodeKind.Supply || !r || r.Cell != s.MazeCell)
                    { Fail($"chest: the dealt 补给房 {s.MazeCell} is a {level.Node.kind}, bottles {(r ? r.Cell : "none")}"); return; }
                    Debug.Log($"[LanTest] chest: the door votes took the party {string.Join(" → ", chestWalked)} into the dealt 补给房, bottles {string.Join("", r.placed)}");
                    Ask("make", "dealt|" + string.Join("", r.placed));
                    chestStage = 12;
                    return;
                }
                case 12:
                {
                    var r = level.Supply;
                    var p = LanWorld.ForSeat(1);
                    if (!r || !p) { Fail("chest: no dealt supply room or no seat 1"); return; }
                    p.SetFormHealth(p.maxHp / 2);
                    chestHpWant = Mathf.Min(p.maxHp, p.maxHp / 2 + Mathf.CeilToInt(p.maxHp * SupplyRoom.HealMid));
                    Press(1, r.Spot(1), "drink the dealt room's middling bottle", () => r.Drank(1, 1));
                    chestStage = 13;
                    return;
                }
                case 13:
                {   // the voyage keeps it (walking out and back in: no fresh bottle; a crash and a resume: the same)
                    var p = LanWorld.ForSeat(1);
                    var kept = s.BottlesDrank(s.MazeCell);
                    string snap = LanProgress.MakeSnapshot();
                    if (p.Hp != chestHpWant) { Fail($"chest: seat 1 drank the dealt room's middling bottle at half health: {p.Hp}, want {chestHpWant}"); return; }
                    if (kept == null || (kept[1] & 2) == 0 || kept[0] != 0 || kept[2] != 0 || !snap.Contains("{\"cell\":\"" + s.MazeCell + "\",\"drank\":[0,2,0]}"))
                    { Fail($"chest: the voyage keeps {(kept == null ? "nothing" : string.Join(",", kept))} for {s.MazeCell} (want 0,2,0, in the snapshot)"); return; }
                    Debug.Log($"[LanTest] chest: seat 1 drank the dealt room's middling bottle, HP {p.Hp}; the voyage keeps {string.Join(",", kept)}");
                    Ask("supply", $"1|{p.Hp}");
                    chestStage = 14;
                    return;
                }
                case 14:
                    Ask("done", "");
                    chestStage = 15;
                    return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        /// Host: every online hero into the door on `side`, so the vote reads as fast as it can.
        static void HoldInDoor(CampaignState.MazeSide side)
        {
            var spot = LevelDirector.MazeDoorSpot(side);
            foreach (var slot in LanSession.Slots)
            {
                var actor = LanWorld.ForSeat(slot.seat);
                if (slot.online && actor && actor.IsAlive) actor.Teleport(spot.x, spot.y, 1f);
            }
        }

        /// Host: the door of the party's room on the cheapest way to `target` through rooms not cleared yet (each step a
        /// door vote; a cleared room is walked into alone). No boss room; fights rather than 剧情房, 宝箱房 or 挑战房.
        static CampaignState.MazeSide? StepToward(CampaignState s, string target)
        {
            string from = s.MazeCell;
            var cost = new Dictionary<string, int> { [from] = 0 };
            var first = new Dictionary<string, CampaignState.MazeSide>();
            var open = new List<string> { from };
            while (open.Count > 0)
            {
                open.Sort((a, b) => cost[a].CompareTo(cost[b]));
                string x = open[0]; open.RemoveAt(0);
                if (x == target) return first[x];
                foreach (var (side, to) in s.MazeDoors(x))
                {
                    if (string.IsNullOrEmpty(to)) continue;
                    string code = s.MazeCode(to);
                    if (to != target && (code == "王" || code == "" || s.MazeIsCleared(to) || to == from)) continue;
                    int c = cost[x] + (code == "剧" ? 6 : code == "宝" || code == "挑" ? 3 : 1);
                    if (cost.TryGetValue(to, out int old) && old <= c) continue;
                    cost[to] = c;
                    first[to] = x == from ? side : first[x];
                    if (!open.Contains(to)) open.Add(to);
                }
            }
            return null;
        }

        // ---------------------------------------------------------------- a guest
        static SpriteRenderer Drawn(string name) =>
            FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).FirstOrDefault(r => r && r.enabled && r.name == name);

        /// A guest: the E the host asked this seat for (qa/chest-press), held for half a second.
        void ChestPressTick(float now)
        {
            if (chestPressUntil <= 0f) return;
            // the first frame sends the press
            bool down = now >= chestPressFrom && now < chestPressUntil;
            if (down && !chestPressing)
            {
                LanWorld.TryShownSeat(LanSession.LocalSeat, out var at);
                RoomProp.At(at, null, out string words);
                Debug.Log($"[LanTest] {scenario}: E down here at {at.x:0.00},{at.y:0.00} (away {LanWorld.Away(LanSession.LocalSeat)}), the prompt 「{words}」");
            }
            chestPressing = down;
            LanWorld.TestInput(Vector2.zero, help: down);
            if (now >= chestPressUntil) chestPressUntil = 0f;
        }

        void ChestGuest(float now, LevelDirector level)
        {
            ChestPressTick(now);
            if (roomsAsk == null || roomsAnswered) return;
            string[] a = roomsAskArgs.Split('|');
            int me = LanSession.LocalSeat;
            var c = ChestRoom.Current;
            string line = c ? c.StatusLine(out _) ?? "" : "";
            string seen = null, wrong;
            switch (roomsAsk)
            {
                case "make":
                {
                    string key = roomsAsk + "|" + roomsAskArgs;
                    if (chestMade != key)
                    {
                        chestMade = key;
                        if (a[0] == "supply") level.DevSupply();
                        else if (a[0] != "dealt") level.DevChest(a[0] == "levers" ? ChestStyle.Levers : ChestStyle.Balance);   // dealt: the room's own
                    }
                    if (a[0] == "levers")
                    {
                        string order = c && c.Levers != null ? string.Join("", c.Levers.order) : "none";
                        wrong = $"levers {order}";
                        if (c && c.Style == ChestStyle.Levers && order == a[1]) seen = $"three levers, the order {order} as the host's dice";
                    }
                    else if (a[0] == "balance")
                    {
                        int target = c && c.Balance != null ? c.Balance.target : -1;
                        wrong = $"balance of {target}";
                        if (c && c.Style == ChestStyle.Balance && target.ToString() == a[1] && Drawn("Balance stand")) seen = $"a balance, {target} dots on the left";
                    }
                    else
                    {
                        var r = SupplyRoom.Current;
                        string placed = r ? string.Join("", r.placed) : "none";
                        bool dealt = a[0] == "dealt";
                        wrong = $"bottles {placed}" + (dealt ? $", the room {level.Node.cell} a {level.Node.kind}, the bottles in {(r ? r.Cell : "none")}" : "");
                        if (r && placed == a[1] && (!dealt || (level.Node.kind == NodeKind.Supply && r.Cell == level.Node.cell)))
                            seen = dealt ? $"the dealt 补给房 {r.Cell} has its three bottles {placed} by itself, as the host's dice" : $"three bottles {placed} as the host's dice";
                    }
                    break;
                }
                case "levers":
                {
                    var l = c ? c.Levers : null;
                    if (a[0] == "wrong")
                    {
                        string notice = c ? c.NoticeLine : null;
                        wrong = $"wrong {(l != null ? l.wrong : -1)}, on {(l != null ? l.done : -1)}, notice 「{notice}」";
                        if (l != null && l.wrong >= 1 && l.done == 0 && notice != null && notice.Contains("顺序不对")) seen = $"the spark, the levers back: 「{notice}」";
                    }
                    else
                    {
                        int on = FindObjectsByType<ChestLever>(FindObjectsSortMode.None)
                            .Count(o => o.isActiveAndEnabled && o.art && o.art.sprite && o.art.sprite.name == "room-floor-lever-right");
                        var lockArt = Drawn("Chest lock");
                        wrong = $"solved {(c && c.Solved)}, {on} levers on, lock {(lockArt && lockArt.sprite ? lockArt.sprite.name : "none")}, 「{line}」";
                        if (c && c.Solved && on == ChestLevers.Count && lockArt && lockArt.sprite && lockArt.sprite.name == RoomArt.Lock(true) && line.Contains("电路接通"))
                            seen = $"the circuit closed: three levers on, the lock lit, 「{line}」";
                    }
                    break;
                }
                case "carry":
                {
                    int w = int.Parse(a[0]), seat = int.Parse(a[1]);
                    var b = c ? c.Balance : null;
                    bool shown = LanWorld.TryShownSeat(seat, out var carrier);   // the carrier as this guest draws it
                    var art = Drawn("Balance weight " + ChestBalance.Dots(w));
                    float over = art && shown ? art.transform.position.y - DepthBody.ScreenY(carrier.y) : -1f;
                    wrong = $"weight {w}: where {(b != null ? b.where[w] : -1)}, carrier {(b != null ? b.carrier[w] : -1)}, drawn {over:0.00} over seat {seat}" +
                            $"{(shown ? "" : " (no copy of that hero here)")}{(art ? "" : " (the weight not drawn)")}";
                    if (b != null && b.where[w] == 2 && b.carrier[w] == seat && shown && art && over > 1.5f * DepthBody.Scale(carrier.y) &&
                        Mathf.Abs(art.transform.position.x - carrier.x) < .3f)
                        seen = $"the {ChestBalance.Dots(w)}-dot weight over seat {seat}'s head";
                    break;
                }
                case "balance":
                {
                    var b = c ? c.Balance : null;
                    var pivot = GameObject.Find("Balance pivot");
                    float tilt = pivot ? Mathf.DeltaAngle(0f, pivot.transform.eulerAngles.z) : 99f;
                    string pan = b != null ? string.Join("", b.pan.OrderBy(i => i)) : "none";
                    var lockArt = Drawn("Balance lock");
                    wrong = $"solved {(c && c.Solved)}, pan {pan}, tilt {tilt:0.0}, lock {(lockArt && lockArt.sprite ? lockArt.sprite.name : "none")}, 「{line}」";
                    if (c && c.Solved && pan == a[1] && Mathf.Abs(tilt) < 1f && lockArt && lockArt.sprite && lockArt.sprite.name == RoomArt.Lock(true))
                        seen = $"level, the pan {pan}, the lock lit, 「{line}」";
                    break;
                }
                case "supply":
                {
                    int seat = int.Parse(a[0]), hp = int.Parse(a[1]);
                    var r = SupplyRoom.Current;
                    // its own health as its HUD has it (the host's snapshots: a guest holds no PlayerController)
                    int myHp = LanWorld.TrySeatState(me, out _, out int hpNow, out _) ? hpNow : -1;
                    var bottle = FindObjectsByType<SupplyBottle>(FindObjectsSortMode.None).FirstOrDefault(o => r && r.placed[o.place] == 1);
                    float alpha = bottle && bottle.art ? bottle.art.color.a : -1f;
                    wrong = $"drank {(r ? r.Drank(1, seat) : false)}, my hp {myHp}, the middling bottle alpha {alpha:0.00}";
                    if (r && r.Drank(1, seat))
                    {
                        if (me == seat && myHp == hp && alpha < .5f) seen = $"its own health {hp} after the middling bottle, the bottle drunk for it";
                        else if (me != seat && !r.Drank(1, me) && alpha > .9f) seen = $"seat {seat} drank the middling bottle; its own still full";
                    }
                    break;
                }
                case "done":
                    wrong = "";
                    seen = "the end";
                    break;
                default:
                    wrong = "an ask it does not know";
                    break;
            }
            if (seen == null)
            {
                if (now - roomsAskAt > 15f) Fail($"chest: {roomsAsk} {roomsAskArgs} not as on the host: {wrong}");
                return;
            }
            roomsAnswered = true;
            Debug.Log($"[LanTest] chest: {roomsAsk}: {seen}");
            LanSession.SendHost("qa/rooms-ok", roomsAsk + "|" + seen);
            if (roomsAsk == "done" && !sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }
    }
}
#endif
