#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    // `--scenario camplevels` (营地等级 2–6 in co-op, every machine with its own level): the host is at 1, seat 1 at 6, seat 2
    // at 4, seat 3 at 1. Each machine first runs CampLevelsCheck. In camp seat 1 stands at the merchant's counter, the archive
    // tent and the hexagram in turn and presses E on its own machine: the page opens there and nowhere else; seat 2 finds
    // the tent shut. In chapter 1's first room every seat has one crate, its colour by chance whatever the camp's level,
    // and every machine works out the same marked room (shown from level 5 only) and its own crate in the first room,
    // which is the colour that falls there. Then the whole party falls in the second room: it wakes in the camp at full
    // health, without gear, the same playthrough, and the next departure starts chapter 1 with a new maze.
    public sealed partial class LanPlaytest
    {
        static readonly int[] ClLevel = { 1, 6, 4, 1 };
        static readonly (string name, float x, float y, LanMenu.CampPage page)[] ClSpots =
        {
            ("counter", 1965, 1570, LanMenu.CampPage.Market), ("tent", 2080, 900, LanMenu.CampPage.Archive), ("hexagram", 5085, 2160, LanMenu.CampPage.Compass),
        };
        int clStage, clSpot = -1, clRooms, clCycle;
        uint clSeed;
        int[] clCrate;
        float clAt;
        bool clSet;
        string clEntry;
        readonly HashSet<int> clAcks = new();

        void HandleCampLevels(int sender, string kind, string payload)
        {
            if (kind == "qa/cl-press" && sender == 0 && !LanSession.IsHost && int.TryParse(payload, out int spot)) StartCoroutine(ClPress(spot));
            else if (kind == "qa/cl-mark" && sender == 0 && !LanSession.IsHost) LanSession.SendHost("qa/cl-ok", ClMark(payload));
            else if (kind == "qa/cl-ok" && LanSession.IsHost)
            {
                Debug.Log($"[LanTest] camplevels: seat {sender}: {payload}");
                if (!payload.StartsWith("ok", System.StringComparison.Ordinal)) Fail($"camplevels on seat {sender}: {payload}");
                else clAcks.Add(sender);
            }
        }

        static string ClMark(string hosts)
        {
            var s = LanProgress.Campaign;
            bool shown = CampLevels.Level >= CampLevels.Mark;
            return (s.MazeMarked == hosts ? "ok: " : "wrong: ") + $"level {CampLevels.Level}, the marked room is {s.MazeMarked} (host {hosts}), {(shown ? "shown" : "not shown")} on this scope";
        }

        void CampLevelsTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (!clSet)
            {
                clSet = true;
                string r = CampLevelsCheck.Run();
                if (r != "PASS") { Fail("CampLevelsCheck: " + r); return; }
                CampLevels.Level = ClLevel[LanSession.LocalSeat];
                if (ordinal != 0) { LanSession.SendHost("qa/cl-ok", $"ok: level {CampLevels.Level} on this machine"); sentProof = true; LanSession.SendHost("qa/proof", ""); }
            }
            if (ordinal == 0) CampLevelsHost(now, level);
        }

        void CampLevelsHost(float now, LevelDirector level)
        {
            if (now - roomAt < 2.5f) return;
            var s = LanProgress.Campaign;
            var field = level.GearFloor;
            switch (clStage)
            {
                case 0:
                    if (clAcks.Count < count - 1) return;
                    clAcks.Clear(); clStage = 1; clSpot = 0; clAt = 0f;
                    return;
                case 1:
                {   // seat 1 at each place, then seat 2 at the tent
                    int seat = clSpot < ClSpots.Length ? 1 : 2;
                    var at = ClSpots[Mathf.Min(clSpot, seat == 2 ? 1 : ClSpots.Length - 1)];
                    var where = RoomSpace.Walk.Nearest(Camp.At(at.x, at.y));
                    var hero = LanWorld.ForSeat(seat);
                    if (!hero) { Fail("no hero at seat " + seat); return; }
                    if (clAt == 0f) { hero.Teleport(where.x, where.y, 1f); clAt = now; LanSession.Broadcast("qa/cl-press", (seat * 10 + (seat == 2 ? 1 : clSpot)).ToString()); return; }
                    hero.Body.x = where.x; hero.Body.depth = where.y;
                    if (LanMenu.CampPageOpen != null) { Fail("a guest's E opened a page on the host"); return; }
                    if (!clAcks.Contains(seat)) { if (now - clAt > 20f) Fail($"seat {seat} never reported from the {at.name}"); return; }
                    clAcks.Clear(); clAt = 0f;
                    if (++clSpot > ClSpots.Length || (clSpot == ClSpots.Length && count < 3)) clStage = 2;
                    return;
                }
                case 2:
                    if (s.UsesMaze) { clStage = 3; return; }
                    if (!level.Cleared || !LanProgress.CanAdvance) return;
                    foreach (int seat in OnlineSeats()) { var a = LanWorld.ForSeat(seat); if (a.IsAlive) LevelDirector.StandAtExit(a); }
                    return;
                case 3:
                {
                    string got = "";
                    foreach (int seat in OnlineSeats())
                    {
                        int colour = field ? field.CrateColourOf(seat) : -1, want = CampLevels.LanStartCrate(s.mazeSeed, seat);
                        got += $"{seat}:{colour} ";
                        if (colour != want || (field && field.CratesOf(seat) != 1)) { Fail($"start crates: seat {seat} (level {ClLevel[seat]}) has colour {colour}, want {want}"); return; }
                    }
                    Debug.Log($"[LanTest] camplevels: start crates by seat: {got}(0 white, 1 green, 2 purple, 3 orange)");
                    clEntry = s.MazeCell;
                    LanSession.Broadcast("qa/cl-mark", s.MazeMarked);
                    clStage = 4; clAt = now;
                    return;
                }
                case 4:   // everyone takes what its crate holds; the room's own crates are the colours the scopes show; on to the second room
                {
                    if (clAcks.Count < count - 1) { if (now - clAt > 15f) Fail("a guest never said its marked room"); return; }
                    if (s.MazeCell != clEntry) { clStage++; clAt = now; return; }
                    if (clCrate == null && !level.Cleared)
                    {
                        if (Enemy.All.Count == 0) return;
                        foreach (int seat in OnlineSeats())
                            if (field.NextOf(seat) is { } own) { if (now - clAt > 45f) Fail("the start crates were not emptied"); LanWorld.ForSeat(seat).Teleport(own.x, own.y, 1f); return; }
                        ClKill(level);
                        return;
                    }
                    if (!level.Cleared) return;
                    if (clCrate == null)
                    {
                        foreach (int seat in OnlineSeats()) if (field.CratesOf(seat) != 1) return;
                        clCrate = new[] { -1, -1, -1, -1 };
                        foreach (int seat in OnlineSeats())
                        {
                            clCrate[seat] = field.CrateColourOf(seat);
                            int shown = CampLevels.RoomCrate(s, s.MazeCell, seat);
                            if (clCrate[seat] != shown) { Fail($"seat {seat}'s crate is colour {clCrate[seat]}, its scope said {shown}"); return; }
                        }
                        Debug.Log($"[LanTest] camplevels: the first room's crates are what each scope shows: {string.Join(",", clCrate)}");
                    }
                    if (!LanProgress.CanAdvance) return;
                    var door = s.MazeDoors(s.MazeCell).Find(d => s.MazeCode(d.to) != "王" && !s.MazeIsCleared(d.to));
                    if (door.to == null) { Fail("no door to walk on through"); return; }
                    var spot = LevelDirector.MazeDoorSpot(door.side);
                    foreach (int seat in OnlineSeats()) { var a = LanWorld.ForSeat(seat); if (a.IsAlive) a.Teleport(spot.x, spot.y, 1f); }
                    return;
                }
                case 5:
                    if (now - roomAt < 3f) return;
                    clRooms = rooms; clCycle = s.playthrough; clSeed = s.mazeSeed;
                    Debug.Log($"[LanTest] camplevels: the whole party falls in {s.MazeCell}, gear given {LanProgress.GearForSeat(1)?.given.Count}");
                    foreach (int seat in OnlineSeats()) LanWorld.ForSeat(seat).ApplyDamage(100000, new HitInfo { tick = true }, null);
                    clStage++; clAt = now;
                    return;
                case 6:
                {
                    if (rooms == clRooms) { if (now - clAt > 25f) Fail("nothing came after the party fell"); return; }
                    if (s.UsesMaze || !Camp.Here) { Fail("the fall did not end in the camp"); return; }
                    string hp = "";
                    foreach (int seat in OnlineSeats())
                    {
                        var h = LanWorld.ForSeat(seat);
                        hp += $"{seat}:{h.Hp}/{h.maxHp} ";
                        if (h.Hp != h.maxHp) { Fail($"seat {seat} wakes in the camp with {h.Hp}/{h.maxHp}"); return; }
                    }
                    if (s.playthrough != clCycle || s.nextChapter != 1) { Fail($"after the fall: playthrough {s.playthrough} (was {clCycle}), next chapter {s.nextChapter}"); return; }
                    Debug.Log($"[LanTest] camplevels: back in the camp, playthrough {s.playthrough}, {hp}");
                    clStage = 7; clAt = now;
                    return;
                }
                case 7:
                    if (s.UsesMaze)
                    {
                        if (s.chapter != 1 || s.MazeCell != s.MazeEntry || s.mazeSeed == clSeed || s.mazeCleared.Count > 0) { Fail($"the new run: chapter {s.chapter}, {s.MazeCell}, seed {s.mazeSeed} (was {clSeed}), {s.mazeCleared.Count} cleared"); return; }
                        foreach (int seat in OnlineSeats())
                        {
                            var bag = LanProgress.GearForSeat(seat);
                            if (bag.worn.Count + bag.pack.Count > 0 || !bag.given.Contains("camp:start")) { Fail($"seat {seat}'s bag in the new run: {bag.worn.Count} worn, {bag.pack.Count} carried, start crate {bag.given.Contains("camp:start")}"); return; }
                        }
                        Debug.Log("[LanTest] camplevels: the next departure starts chapter 1 with a new maze, empty bags and a new start crate each");
                        clStage = 8;
                        return;
                    }
                    if (!level.Cleared || !LanProgress.CanAdvance) return;
                    foreach (int seat in OnlineSeats()) { var a = LanWorld.ForSeat(seat); if (a.IsAlive) LevelDirector.StandAtExit(a); }
                    return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        static void ClKill(LevelDirector level)
        {
            if (level.Cleared) return;
            foreach (var enemy in Enemy.All.ToArray())
                if (enemy && enemy.Alive)
                    DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                        min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
        }

        IEnumerator ClPress(int what)
        {
            int seat = what / 10;
            if (LanSession.LocalSeat != seat) yield break;
            var spot = ClSpots[what % 10];
            var want = RoomSpace.Walk.Nearest(Camp.At(spot.x, spot.y));
            float until = Time.unscaledTime + 8f;
            string hint = null;
            bool there = false;
            while (Time.unscaledTime < until && !there)
            {
                if (LanWorld.TrySeatState(seat, out var p, out _, out _))
                {
                    var at = new Vector2(p.x, p.y);
                    there = (at - want).magnitude < .4f;
                    RoomProp.At(at, null, out hint);
                }
                yield return null;
            }
            yield return new WaitForSecondsRealtime(.4f);
            bool open = CampLevels.Level >= 6;
            using (var devices = new TestDevices("camp places"))
            {
                yield return PressE(devices);
                yield return new WaitForSecondsRealtime(.5f);
                var got = LanMenu.CampPageOpen;
                bool right = there && (open ? hint == "E " && got == spot.page : hint == null && got == null);
                if (got != null)
                {
                    InputSystem.QueueStateEvent(devices.kb, new KeyboardState(UnityEngine.InputSystem.Key.Escape));
                    yield return null; yield return null;
                    InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
                    yield return null; yield return null;
                }
                right &= LanMenu.CampPageOpen == null;
                LanSession.SendHost("qa/cl-ok", (right ? "ok: " : "wrong: ") + $"level {CampLevels.Level} at the {spot.name}: prompt 「{hint}」, E opened {got?.ToString() ?? "nothing"}, then closed ({there})");
            }
        }
    }
}
#endif
