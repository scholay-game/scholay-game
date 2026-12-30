#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario traps` (第 7 阶段房间线 7e 机关房): in the first maze room every machine lays the four 机关房 in turn
    // (DevChest with ChestTraps.DevKind), the host judging. Every guest checks it laid the host's kind, with the lock at
    // the host's end and the host's clock (the eels' pulse, the turntables' turn). Each kind hurts a guest seat (the
    // eels' shock, the grate's burn, the fence's zap, the light): every guest draws the spark and has that seat's health
    // as the host has it. The fan carries a guest seat over the grate: every guest sees it high up, then down past the
    // grate. The guests turn the mirrors by E from their own machines until the light reaches the receiver; in the other
    // three a guest seat walks to the lock. Every guest sees the lock lit and the line say so. Each open lock drops one
    // crate for every seat, past the traps. Then the way back (待定清单 2 第 9 条): guest seats stand where the trap hurt,
    // lifted or threw them (a whole cycle in the eels' water, at the fan's mouth and on the grate, in through the fence,
    // in the laser's old path once it is out) and nothing touches them; every guest sees the trap stand still (no
    // charged eel, the fans and the grate still, the platforms not turning and the fence dimmed, the laser out), no
    // spark, and each seat's health as the host has it.
    public sealed partial class LanPlaytest
    {
        static readonly TrapKind[] TrapOrder = { TrapKind.Eels, TrapKind.Wind, TrapKind.Turntable, TrapKind.Lasers };
        static readonly CultureInfo Num = CultureInfo.InvariantCulture;

        // the host
        int trapsKind;
        bool trapsDone;
        readonly Queue<Action> trapsSteps = new();
        Func<bool> trapsUntil;
        string trapsUntilWhat;
        float trapsUntilAt, trapsUntilLimit;
        int trapsSeat, trapsHits0;
        Vector2 trapsStay;
        // a guest
        string trapsMade;                            // the ask it laid a trap for
        int trapsSparks;                             // the trap's sparks it had drawn at its last answer
        readonly float[] trapsPeak = new float[4];   // each seat's highest point drawn since the trap was laid
        float trapsStillFrom = -1f;                  // when it first saw this trap's lock open
        bool trapsStillSet;                          // the grace after that is over: watching
        float trapsAngle;                            // the first platform's angle then
        string trapsStirred;                         // what of the trap moved or worked since (null: nothing)

        void HandleTraps(int sender, string kind, string payload) => HandleChest(sender, kind, payload);

        void TrapsTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (ordinal == 0) TrapsHost(now, level, LanProgress.Campaign);
            else TrapsGuest(now, level);
        }

        // ---------------------------------------------------------------- the host
        void TrapsHost(float now, LevelDirector level, CampaignState s)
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
            if (Waiting(now) || Pressing(now) || Holding(now)) return;
            if (!level.Cleared) { KillAll(); return; }
            if (trapsSteps.Count > 0) { trapsSteps.Dequeue()(); return; }
            if (trapsKind < TrapOrder.Length) { LayTrap(level, s, TrapOrder[trapsKind++]); return; }
            if (!trapsDone) { trapsDone = true; Ask("done", ""); return; }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        /// Holds the steps until `done` (fails after `seconds`).
        void Until(Func<bool> done, float seconds, string what)
        {
            trapsUntil = done; trapsUntilWhat = what; trapsUntilLimit = seconds; trapsUntilAt = Time.realtimeSinceStartup;
        }

        bool Holding(float now)
        {
            if (trapsUntil == null) return false;
            if (trapsUntil()) { trapsUntil = null; return false; }
            if (now - trapsUntilAt > trapsUntilLimit)
            {
                var p = LanWorld.ForSeat(trapsSeat);
                Fail($"traps: {trapsUntilWhat}: not within {trapsUntilLimit:0.#} s (seat {trapsSeat} " +
                     $"{(p ? $"at {p.X:0.00},{p.Depth:0.00}, {p.Body.height:0.00} up, {p.State}, health {p.Hp}/{p.maxHp}" : "has no hero")})");
            }
            return true;
        }

        static PlayerController Seat(int seat) => LanWorld.ForSeat(seat);
        static bool Down(PlayerController p) => p && p.State == PlayerState.Free && p.Body.height <= .001f;
        static int TrapHit(PlayerController p, float share) => Mathf.Max(1, Mathf.CeilToInt(p.maxHp * share));

        /// A hero out of every trap's way: behind the near end, between the lanes of the laser.
        static void Park(ChestTrap t, int seat)
        {
            var p = Seat(seat);
            if (p && p.IsAlive) p.Teleport(t.X(-19.4f - .8f * (seat % 2)), 2.25f, t.Dir);
        }

        void LayTrap(LevelDirector level, CampaignState s, TrapKind kind)
        {
            string name = ChestTraps.Name(kind);
            ChestTraps.DevKind = kind;
            var room = level.DevChest(ChestStyle.Trap);
            ChestTraps.DevKind = null;
            var t = room ? room.Trap : null;
            if (t == null || t.Kind != kind) { Fail($"traps: no {name} in {s.MazeCell}"); return; }
            foreach (var slot in LanSession.Slots) Park(t, slot.seat);
            int a = Turn(0), b = Turn(1), c = Turn(2);
            string clock = t is TrapEels e0 ? e0.clock.ToString("0.000", Num) : t is TrapTurntable t0 ? t0.clock.ToString("0.000", Num) : "";
            string lasers = t is TrapLasers l0 ? $"{string.Join("", l0.turns)}|{l0.from}{l0.to}" : "|";
            Debug.Log($"[LanTest] traps: {name} in {s.MazeCell}, the lock at the {(t.Dir > 0 ? "right" : "left")} end");
            Ask("make", $"{(int)kind}|{t.Dir}|{clock}|{lasers}");
            switch (t)
            {
                case TrapEels eels:
                    if (!eels.TryWetSpot(0, out var wet)) { Fail("traps: no water off the mats"); return; }
                    Then(() => HurtAt(t, a, wet, 6f, "the eels' shock"));
                    Then(() => Until(() => Down(Seat(a)), 3f, "down after the eels' jolt"));
                    Then(() => AskHit(t, a, ChestTraps.Hit));
                    break;
                case TrapWind wind:
                {
                    var g = wind.grates[0];
                    var f = g.fans[0];
                    float land = (f.blow > 0 ? g.u1 : g.u0) + f.blow * TrapWind.Beyond;
                    Then(() =>
                    {
                        var p = Seat(b);
                        if (!p) { Fail($"traps: no hero for seat {b}"); return; }
                        p.Heal();
                        trapsSeat = b;
                        var mouth = wind.Mouth(0, 0);
                        p.Teleport(mouth.x, mouth.y, t.Dir);
                        Until(() => Seat(b).State == PlayerState.Air, 1.5f, "the fan lifts it");
                    });
                    Then(() => Until(() => Down(Seat(b)), 4f, "down past the grate"));
                    Then(() =>
                    {
                        var p = Seat(b);
                        float u = wind.U(p.X);
                        if (Mathf.Abs(u - land) > .8f || p.Hp != p.maxHp || wind.OnGrate(g, p.X))
                        { Fail($"traps: the fan put seat {b} down at u {u:0.00} (want {land:0.00}), health {p.Hp}/{p.maxHp}"); return; }
                        Debug.Log($"[LanTest] traps: the fan carried seat {b} over the grate, down at u {u:0.00}");
                        Ask("flown", $"{b}|{p.X.ToString("0.000", Num)}");
                    });
                    Then(() => HurtAt(t, c, new Vector2(wind.X((g.u0 + g.u1) / 2f), 3f), 1.5f, "the grate's burn"));
                    Then(() => AskHit(t, c, ChestTraps.Burn));
                    break;
                }
                case TrapTurntable table:
                {
                    var d = table.disks[0];
                    float angle = 72f * Mathf.Deg2Rad;
                    var outside = TrapTurntable.Spot(d, TrapTurntable.Radius + .35f, angle);
                    var inside = TrapTurntable.Spot(d, TrapTurntable.Radius - .45f, angle);
                    Then(() =>
                    {
                        var p = Seat(c);
                        if (!p) { Fail($"traps: no hero for seat {c}"); return; }
                        p.Heal();
                        trapsSeat = c; trapsHits0 = t.hits[c];
                        p.Teleport(outside.x, Mathf.Min(outside.y, DepthBody.MaxDepth), t.Dir);
                        float from = Time.realtimeSinceStartup;
                        Until(() => Time.realtimeSinceStartup - from > .3f, 1f, "outside the fence");
                    });
                    Then(() =>
                    {   // a step in through the fence
                        Seat(c).Teleport(inside.x, inside.y, t.Dir);
                        Until(() => t.hits[c] > trapsHits0, 1.5f, "the fence's zap");
                    });
                    Then(() => Until(() => Down(Seat(c)), 3f, "down after the fence's zap"));
                    Then(() =>
                    {
                        var p = Seat(c);
                        if (TrapTurntable.On(d, p.X, p.Depth)) { Fail($"traps: the fence left seat {c} on the turntable ({p.X:0.00},{p.Depth:0.00})"); return; }
                        AskHit(t, c, ChestTraps.Hit);
                    });
                    break;
                }
                case TrapLasers light:
                {
                    var seg = light.beam[0];
                    var spot = new Vector2(light.X((seg.a.x + seg.b.x) / 2f), seg.a.y);
                    Then(() =>
                    {
                        if (light.Lit || room.Solved) { Fail("traps: the light on the receiver from the start"); return; }
                        HurtAt(t, a, spot, 1.5f, "the light's burn");
                    });
                    Then(() => Until(() => Down(Seat(a)), 3f, "down after the light"));
                    Then(() => AskHit(t, a, ChestTraps.Hit));
                    var answer = TrapLasers.Answer(light.from, light.to, light.turns, out int presses);
                    if (answer == null) { Fail("traps: no way to light the receiver"); return; }
                    Debug.Log($"[LanTest] traps: the mirrors {string.Join("", light.turns)} → {string.Join("", answer)} ({presses} presses)");
                    int press = 0;
                    for (int i = 0; i < TrapLasers.Mirrors; i++)
                        for (int k = 0, n = (answer[i] - light.turns[i] + 4) & 3; k < n; k++)
                        {
                            int mirror = i, seat = Turn(press++);
                            Then(() =>
                            {
                                var m = TrapLasers.MirrorAt(mirror);
                                float mx = light.X(m.x);
                                // beside it, out of the light, on the side away from chapter 1's fire alarm (MidX-7…-3 at the wall)
                                var at = new Vector2(mx + (mx < LevelDirector.MidX ? -.8f : .8f), m.y + .55f);
                                int was = light.turns[mirror];
                                Press(seat, at, $"turn mirror {mirror} ({was} → {(was + 1) & 3})", () => light.turns[mirror] != was || room.Solved);
                            });
                        }
                    Then(() => Until(() => room.Solved && light.Lit, 1.5f, "the light on the receiver"));
                    Then(() =>
                    {
                        if (room.Released != 1) { Fail($"traps: the light on the receiver, released {room.Released}"); return; }
                        if (!CrateEach(level, "the light on the receiver")) return;
                        Ask("lit", string.Join("", light.turns));
                    });
                    Still(t, a, b, c);
                    return;
                }
            }
            // the others: a guest seat gets to the lock
            int walker = t is TrapEels ? b : a;
            Then(() =>
            {
                var p = Seat(walker);
                if (room.Solved) { Fail($"traps: the {name}'s lock open before anyone got there"); return; }
                trapsSeat = walker;
                p.Teleport(t.X(ChestTrap.GoalU + .3f), 4.6f, t.Dir);
                Until(() => room.Solved, 2f, "the lock opens");
            });
            Then(() =>
            {
                if (room.Released != 1) { Fail($"traps: the {name}'s lock open, released {room.Released}"); return; }
                if (!CrateEach(level, $"the {name}'s lock open")) return;
                var spots = level.ReleasedTo.Select((x, k) => t.CrateSpotOf(k, level.ReleasedTo.Count)).ToList();
                if (spots.Any(v => t.U(v.x) <= ChestTrap.FarU))
                { Fail($"traps: the {name}'s crates fell among the traps: u {string.Join(", ", spots.Select(v => t.U(v.x).ToString("0.0")))}"); return; }
                Ask("solved", ((int)kind).ToString());
            });
            Still(t, a, b, c);
        }

        void Then(Action step) => trapsSteps.Enqueue(step);

        /// The lock open, the way back (待定清单 2 第 9 条): guest seats where the trap hurt, lifted or threw them before;
        /// nothing touches them, and every guest sees the trap stand still.
        void Still(ChestTrap t, int a, int b, int c)
        {
            var seats = new List<int>();
            switch (t)
            {
                case TrapEels eels:
                    eels.TryWetSpot(0, out var wet);
                    Stay(t, a, () => wet, TrapEels.Cycle + .3f, "a whole cycle in the eels' water");
                    seats.Add(a);
                    break;
                case TrapWind wind:
                {
                    var g = wind.grates[0];
                    Stay(t, b, () => wind.Mouth(0, 0), .8f, "at the fan's mouth");
                    Stay(t, c, () => new Vector2(wind.X((g.u0 + g.u1) / 2f), 3f), 2f * ChestTraps.BurnEvery + .2f, "on the grate");
                    seats.Add(b); seats.Add(c);
                    break;
                }
                case TrapTurntable table:
                {
                    var d = table.disks[0];
                    float angle = 72f * Mathf.Deg2Rad;
                    var outside = TrapTurntable.Spot(d, TrapTurntable.Radius + .35f, angle);
                    var inside = TrapTurntable.Spot(d, TrapTurntable.Radius - .45f, angle);
                    Stay(t, c, () => new Vector2(outside.x, Mathf.Min(outside.y, DepthBody.MaxDepth)), .3f, "outside the fence");
                    Stay(t, c, () => inside, .8f, "in through the fence, on the platform");
                    seats.Add(c);
                    break;
                }
                case TrapLasers light:
                    Then(() =>
                    {
                        float from = Time.realtimeSinceStartup;
                        Until(() => !light.On && Time.realtimeSinceStartup - from > TrapLasers.OffAfter + .2f, TrapLasers.OffAfter + 1.5f, "the laser goes out");
                    });
                    Stay(t, a, () =>
                    {   // where the light ran last, to the receiver
                        var last = light.beam[light.beam.Count - 1];
                        return new Vector2(light.X(last.a.x + (last.b.x - last.a.x) * .5f), last.a.y + (last.b.y - last.a.y) * .5f);
                    }, .8f, "in the laser's old path");
                    seats.Add(a);
                    break;
            }
            Then(() =>
            {
                var hp = seats.Distinct().Select(x => $"{x}:{Seat(x).Hp}");
                Debug.Log($"[LanTest] traps: the {ChestTraps.Name(t.Kind)}'s lock open: it stood still and touched no one");
                Ask("still", $"{(int)t.Kind}|{string.Join(",", hp)}");
            });
        }

        /// Seat `seat` at full health to `at()` for `seconds`: the trap (its lock open) must not hurt, lift or move it.
        void Stay(ChestTrap t, int seat, Func<Vector2> at, float seconds, string what)
        {
            string name = ChestTraps.Name(t.Kind);
            Then(() =>
            {
                var p = Seat(seat);
                if (!p) { Fail($"traps: no hero for seat {seat}"); return; }
                p.Heal();
                trapsSeat = seat; trapsHits0 = t.hits[seat];
                trapsStay = at();
                p.Teleport(trapsStay.x, trapsStay.y, t.Dir);
                float from = Time.realtimeSinceStartup;
                Until(() => Time.realtimeSinceStartup - from > seconds || t.hits[seat] > trapsHits0 || Seat(seat).State == PlayerState.Air,
                      seconds + 1f, what);
            });
            Then(() =>
            {
                var p = Seat(seat);
                float moved = Vector2.Distance(new Vector2(p.X, p.Depth), trapsStay);
                if (t.hits[seat] != trapsHits0 || p.Hp != p.maxHp || p.State != PlayerState.Free || p.Body.height > .001f || moved > .1f)
                {
                    Fail($"traps: the {name}'s lock open, seat {seat} {what}: hit {t.hits[seat] - trapsHits0} times, health {p.Hp}/{p.maxHp}, " +
                         $"{p.State}, {p.Body.height:0.00} up, moved {moved:0.00}");
                    return;
                }
                Debug.Log($"[LanTest] traps: the {name}'s lock open: seat {seat} {what}, left alone");
            });
        }

        /// Seat `seat` at full health to `spot`; the trap must hurt it once within `seconds`.
        void HurtAt(ChestTrap t, int seat, Vector2 spot, float seconds, string what)
        {
            var p = Seat(seat);
            if (!p) { Fail($"traps: no hero for seat {seat}"); return; }
            p.Heal();
            trapsSeat = seat; trapsHits0 = t.hits[seat];
            p.Teleport(spot.x, spot.y, t.Dir);
            Until(() => t.hits[seat] > trapsHits0, seconds, what);
        }

        /// The host's word on the hit: what it took, the seat's health; the seat out of the way.
        void AskHit(ChestTrap t, int seat, float share)
        {
            var p = Seat(seat);
            int want = TrapHit(p, share);
            if (t.hits[seat] != trapsHits0 + 1 || t.lost[seat] != want || p.Hp != p.maxHp - want)
            {
                Fail($"traps: {ChestTraps.Name(t.Kind)} hit seat {seat} {t.hits[seat] - trapsHits0} times, -{t.lost[seat]} (want once, -{want}), health {p.Hp}/{p.maxHp}");
                return;
            }
            Park(t, seat);
            Debug.Log($"[LanTest] traps: {ChestTraps.Name(t.Kind)} hurt seat {seat}: -{want}, health {p.Hp}/{p.maxHp}");
            Ask("hit", $"{seat}|{t.hits[seat]}|{t.lost[seat]}|{p.Hp}");
        }

        // ---------------------------------------------------------------- a guest
        static bool Showing(string sprite) =>
            FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Any(r => r && r.enabled && r.sprite && r.sprite.name == sprite);

        static string TrapPicture(TrapKind kind) => kind switch
        {
            TrapKind.Eels => "room-trap-water",
            TrapKind.Wind => "room-trap-grate",
            TrapKind.Turntable => "room-trap-turntable-top",
            _ => "room-c1-laser-on",
        };

        /// A guest, the lock open: what of the trap still moves or works (null: nothing).
        string Stirring(ChestTrap t)
        {
            switch (t)
            {
                case TrapEels e:
                    if (e.Stage(0) != 0 || e.Stage(1) != 0) return $"the eels at stage {e.Stage(0)},{e.Stage(1)}";
                    if (Showing("room-trap-eel-charged")) return "a charged eel";
                    return e.pools.Any(x => x.water && x.water.color != Color.white) ? "the water live" : null;
                case TrapWind w:
                    foreach (var g in w.grates)
                    {
                        if (g.art && g.art.color != Color.white) return "the grate hot";
                        if (g.fans.Any(f => f.art && f.art.sprite && f.art.sprite.name != "room-c4-wind-duct")) return "a fan turning";
                    }
                    return null;
                case TrapTurntable tt:
                {
                    float turned = Mathf.Abs(Mathf.DeltaAngle(trapsAngle, TopAngle(tt)));
                    if (turned > .05f) return $"the platform turned {turned:0.0}°";
                    return tt.disks.Any(d => d.bulbs.Any(x => x && x.color != TrapTurntable.BulbOff) || d.posts.Any(x => x && x.color != TrapTurntable.PostOff))
                        ? "the fence lit" : null;
                }
                case TrapLasers l:
                    return l.On || Showing("room-c1-laser-on") ? "the laser on" : null;
            }
            return null;
        }

        static float TopAngle(TrapTurntable tt) => tt.disks.Count > 0 && tt.disks[0].top ? tt.disks[0].top.localEulerAngles.z : 0f;

        void TrapsGuest(float now, LevelDirector level)
        {
            ChestPressTick(now);
            for (int s = 0; s < trapsPeak.Length; s++)
                if (LanWorld.TrySeatState(s, out var xyz, out _, out _)) trapsPeak[s] = Mathf.Max(trapsPeak[s], xyz.z);
            {   // the lock open: watch the trap stand still (after a moment: the host's clock, the laser's OffAfter)
                var room = ChestRoom.Current;
                var trap = room ? room.Trap : null;
                if (trap == null || !room.Solved) { trapsStillFrom = -1f; trapsStillSet = false; trapsStirred = null; }
                else
                {
                    if (trapsStillFrom < 0f) trapsStillFrom = now;
                    float grace = trap is TrapLasers ? TrapLasers.OffAfter + .3f : .3f;
                    if (!trapsStillSet && now - trapsStillFrom > grace)
                    {
                        trapsStillSet = true;
                        if (trap is TrapTurntable tt) trapsAngle = TopAngle(tt);
                    }
                    if (trapsStillSet && trapsStirred == null) trapsStirred = Stirring(trap);
                }
            }
            if (roomsAsk == null || roomsAnswered) return;
            string[] a = roomsAskArgs.Split('|');
            var c = ChestRoom.Current;
            var t = c ? c.Trap : null;
            string line = c ? c.StatusLine(out _) ?? "" : "";
            var lockArt = Drawn("Chest lock");
            string lockSprite = lockArt && lockArt.sprite ? lockArt.sprite.name : "none";
            string seen = null, wrong;
            switch (roomsAsk)
            {
                case "make":
                {
                    var kind = (TrapKind)int.Parse(a[0]);
                    int dir = int.Parse(a[1]);
                    string key = roomsAsk + "|" + roomsAskArgs;
                    if (trapsMade != key)
                    {
                        trapsMade = key;
                        ChestTraps.DevKind = kind;
                        c = level.DevChest(ChestStyle.Trap);
                        ChestTraps.DevKind = null;
                        t = c ? c.Trap : null;
                        Array.Clear(trapsPeak, 0, trapsPeak.Length);
                        trapsSparks = 0;
                    }
                    float clock = t is TrapEels e ? e.clock : t is TrapTurntable tt ? tt.clock : -1f;
                    float hostClock = a[2] == "" ? -1f : float.Parse(a[2], Num) + (now - roomsAskAt);
                    bool clockOk = a[2] == "" || Mathf.Abs(clock - hostClock) < .35f;
                    string mirrors = t is TrapLasers l ? $"{string.Join("", l.turns)}|{l.from}{l.to}" : "|";
                    bool picture = Showing(TrapPicture(kind));
                    wrong = $"{(t != null ? $"{ChestTraps.Name(t.Kind)}, the lock at {t.Dir}, heard {t.Heard}" : "no trap")}, clock {clock:0.00} " +
                            $"(the host's {hostClock:0.00}), mirrors {mirrors}, picture {picture}, lock {lockSprite}, 「{line}」";
                    if (t != null && t.Kind == kind && t.Dir == dir && t.Heard && clockOk && mirrors == a[3] + "|" + a[4] && picture &&
                        lockSprite == RoomArt.Lock(false) && line == t.Line)
                        seen = $"{ChestTraps.Name(kind)}, the lock at the {(dir > 0 ? "right" : "left")} end" +
                               (a[2] != "" ? $", the clock {clock:0.00} as the host's {hostClock:0.00}" : "") +
                               (t is TrapLasers ? $", the mirrors {a[3]}" : "") + $", 「{line}」";
                    break;
                }
                case "hit":
                {
                    int seat = int.Parse(a[0]), hits = int.Parse(a[1]), lost = int.Parse(a[2]), hp = int.Parse(a[3]);
                    bool has = LanWorld.TrySeatState(seat, out _, out int hpNow, out _);
                    wrong = t == null ? "no trap" :
                        $"seat {seat}: {t.hits[seat]} hits, -{t.lost[seat]}, {t.SparksShown - trapsSparks} new sparks, health {(has ? hpNow : -1)}";
                    if (t != null && t.hits[seat] == hits && t.lost[seat] == lost && t.SparksShown > trapsSparks && has && hpNow == hp)
                        seen = $"{ChestTraps.Name(t.Kind)} hurt seat {seat}: the spark, -{lost}, its health {hp}";
                    break;
                }
                case "flown":
                {
                    int seat = int.Parse(a[0]);
                    float x = float.Parse(a[1], Num);
                    bool has = LanWorld.TrySeatState(seat, out var xyz, out _, out _);
                    wrong = $"seat {seat} {(has ? $"at {xyz.x:0.00}, {xyz.z:0.00} up" : "not here")}, the host's {x:0.00}; at most {trapsPeak[seat]:0.00} up";
                    if (has && Mathf.Abs(xyz.x - x) < .6f && xyz.z < .05f && trapsPeak[seat] > 1f)
                        seen = $"the fan carried seat {seat} up {trapsPeak[seat]:0.0} and down past the grate at {xyz.x:0.00}";
                    break;
                }
                case "solved":
                {
                    wrong = $"solved {(c && c.Solved)}, lock {lockSprite}, 「{line}」";
                    if (c && c.Solved && t != null && (int)t.Kind == int.Parse(a[0]) && lockSprite == RoomArt.Lock(true) && line == t.SolvedLine)
                        seen = $"{ChestTraps.Name(t.Kind)}: the lock lit, 「{line}」";
                    break;
                }
                case "lit":
                {
                    var l = t as TrapLasers;
                    string turns = l != null ? string.Join("", l.turns) : "none";
                    wrong = $"mirrors {turns} (the host's {a[0]}), lit {(l != null && l.Lit)}, solved {(c && c.Solved)}, lock {lockSprite}, 「{line}」";
                    if (l != null && turns == a[0] && l.Lit && c.Solved && lockSprite == RoomArt.Lock(true) && line == l.SolvedLine)
                        seen = $"the mirrors {turns} as the host's, the light on the receiver, the lock lit, 「{line}」";
                    break;
                }
                case "still":
                {
                    var hp = a[1].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':')).ToList();
                    var drawn = hp.Select(x => LanWorld.TrySeatState(int.Parse(x[0]), out _, out int h, out _) ? h : -1).ToList();
                    bool healthOk = hp.Select((x, k) => drawn[k] == int.Parse(x[1])).All(ok => ok);
                    int sparks = t != null ? t.SparksShown - trapsSparks : -1;
                    float watched = trapsStillSet ? now - trapsStillFrom : 0f;
                    wrong = $"solved {(c && c.Solved)}, {sparks} new sparks, health {string.Join(",", drawn)} (the host's {a[1]}), " +
                            $"watched {watched:0.0} s, {trapsStirred ?? "still"}";
                    if (c && c.Solved && t != null && (int)t.Kind == int.Parse(a[0]) && sparks == 0 && healthOk && trapsStillSet &&
                        trapsStirred == null && watched > 1f)
                        seen = $"{ChestTraps.Name(t.Kind)}: the lock open, it stood still for {watched:0.0} s, no spark, health {a[1]} as the host's";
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
                if (now - roomsAskAt > 15f) Fail($"traps: {roomsAsk} {roomsAskArgs} not as on the host: {wrong}");
                return;
            }
            roomsAnswered = true;
            if (t != null) trapsSparks = t.SparksShown;
            Debug.Log($"[LanTest] traps: {roomsAsk}: {seen}");
            LanSession.SendHost("qa/rooms-ok", roomsAsk + "|" + seen);
            if (roomsAsk == "done" && !sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }
    }
}
#endif
