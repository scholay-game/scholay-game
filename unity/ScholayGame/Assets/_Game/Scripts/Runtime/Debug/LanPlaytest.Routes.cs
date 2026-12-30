#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario routes` (六条路线都能学, 第 4 阶段): every seat learns another route's move from its own machine and puts it
    // on the skill row. The party leaves camp into chapter 1 and the host clears the first maze room; the host lends every
    // seat attributes (授权's room boost, LanProgress.GearChanged) and says go. Each machine, host included, studies the
    // next route's core and then its middle A through the host (GrowthAction.Study), then presses 上技能栏 once
    // (GrowthAction.Place: the move goes to the next number key) and waits for its own copy of its growth to show it there
    // and its hero to carry the move on that slot. It reports its keys; once every seat has, the host sends the whole
    // party's keys and every machine checks its copy of every seat's growth says the same. 第 5 阶段: then each machine
    // presses the number key its new move sits on (a guest sends it as a slot, LanWorld) and the host checks that move went.
    // 5b: then each guest plugs in a test gamepad, holds the left stick in, pushes it toward that quick slot and lets go,
    // through the same capture a real pad goes through; the host checks the move went a second time.
    // 5d: then each guest opens the 游戏菜单, drags key 1 onto key 3 on the top strip with a test mouse and back again; the
    // host's copy of that seat's keys must show the swap, then the keys as they were.
    // 第九十二段: last, each guest studies on (the host lends plenty) until all eight keys hold learned moves and the next
    // one stays off the row, then 搓 it from its own machine (directions, then J or K); the host's copy of that seat's
    // hero must cast it (CharacterKit.OffRowSkill).
    // 自录搓招 (12-26): before that each guest has recorded two of its own, four directions on key 1 and the 9th move's default
    // on key 2 (so the 9th answers to a stand-in); the host must take both, and cast key 1's move from the four directions.
    public sealed partial class LanPlaytest
    {
        int routesStep;
        float routesAt;
        bool routesGo, routesChecked;
        int routesKey = -1;
        float routesPressAt = -1f, routesStickAt = -1f;
        int routesStickFrame = -1;
        TestDevices routesPad;
        readonly Dictionary<int, int> routesUsesSeen = new Dictionary<int, int>(), routesStickFrom = new Dictionary<int, int>();
        readonly Dictionary<int, Skill> routesPlaced = new Dictionary<int, Skill>();
        string routesExpected;
        readonly Dictionary<int, string> routesKeys = new Dictionary<int, string>();
        readonly HashSet<int> routesAcks = new HashSet<int>();
        readonly HashSet<int> routesDragAsked = new HashSet<int>(), routesDragged = new HashSet<int>();
        bool routesDragging, routesOffing;
        readonly Dictionary<int, Skill> routesOff = new Dictionary<int, Skill>();
        readonly Dictionary<int, int> routesOffFrom = new Dictionary<int, int>();
        readonly HashSet<int> routesOffDone = new HashSet<int>();
        bool routesOffOk, routesRecOk;
        readonly Dictionary<int, Skill> routesRec = new Dictionary<int, Skill>();
        readonly Dictionary<int, int> routesRecFrom = new Dictionary<int, int>();
        readonly HashSet<int> routesRecDone = new HashSet<int>();
        const string RoutesRecorded = "UBDFK";

        void HandleRoutes(int sender, string kind, string payload)
        {
            if (kind == "qa/routes-go" && sender == 0 && !LanSession.IsHost) routesGo = true;
            else if (kind == "qa/routes-stick" && sender == 0 && payload == LanSession.LocalSeat.ToString() && routesStickAt < 0f)
                routesStickAt = Time.unscaledTime;
            else if (kind == "qa/routes-all" && sender == 0 && !LanSession.IsHost) routesExpected = payload;
            else if (kind == "qa/routes-drag" && sender == 0 && payload == LanSession.LocalSeat.ToString() && !routesDragging)
            { routesDragging = true; StartCoroutine(RoutesDrag()); }
            else if ((kind == "qa/routes-drag1" || kind == "qa/routes-drag2") && LanSession.IsHost) RoutesDragSeen(sender, kind, payload);
            else if (kind == "qa/routes-off" && sender == 0 && payload == LanSession.LocalSeat.ToString() && !routesOffing)
            { routesOffing = true; StartCoroutine(RoutesOffRow()); }
            else if (kind == "qa/routes-offid" && LanSession.IsHost) RoutesOffSeen(sender, payload);
            else if (kind == "qa/routes-rec" && LanSession.IsHost && !routesRec.ContainsKey(sender))
            {
                string here = string.Join(",", LanProgress.GrowthForSeat(sender).SlotCommandsNow());
                var skill = LanWorld.ForSeat(sender)?.Skills[SkillLoadout.Cores];
                if (here != payload || skill == null) { Fail($"routes: seat {sender} recorded {payload}, the host has {here} (key 1: {skill?.name ?? "nothing"})"); return; }
                skill.ReadyAt = 0f;
                routesRec[sender] = skill; routesRecFrom[sender] = skill.Uses;
                Debug.Log($"[LanTest] routes: seat {sender} recorded its own 搓招, the host has them: {here}");
            }
            else if (kind == "qa/routes-rec-ok" && sender == 0 && payload == LanSession.LocalSeat.ToString()) routesRecOk = true;
            else if (kind == "qa/routes-off-ok" && sender == 0 && payload == LanSession.LocalSeat.ToString()) routesOffOk = true;
            else if (kind == "qa/routes-keys" && LanSession.IsHost) routesKeys[sender] = payload;
            else if (kind == "qa/routes-ok" && LanSession.IsHost) { routesAcks.Add(sender); Debug.Log($"[LanTest] routes: seat {sender} {payload}"); }
        }

        static string KeysOf(RunSkillGrowth growth) =>
            growth == null ? "-" : string.Join(",", Enumerable.Range(0, RunSkillGrowth.Keys).Select(growth.KeyNode));

        void RoutesTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            var s = LanProgress.Campaign;
            if (ordinal == 0 && !RoutesHost(now, level, s)) return;
            if (ordinal != 0 && !routesGo) return;
            RoutesLearn(now);
            RoutesCompare();
        }

        // false until every seat has its attributes and the go was sent
        bool RoutesHost(float now, LevelDirector level, CampaignState s)
        {
            if (routesGo)
            {
                var seats = OnlineSeats().ToList();
                if (routesExpected == null && seats.All(x => x == 0 ? routesKey >= 0 && routesStep >= 4 : routesKeys.ContainsKey(x)))
                {
                    routesKeys[0] = KeysOf(LanProgress.GrowthForSeat(0));
                    routesExpected = string.Join(";", seats.Select(x => x + ":" + routesKeys[x]));
                    foreach (int seat in seats)
                    {   // the host's hero for that seat carries the placed move on its number key
                        var actor = LanWorld.ForSeat(seat);
                        var g = LanProgress.GrowthForSeat(seat);
                        int k = -1;
                        for (int key = 0; key < RunSkillGrowth.Keys && actor && actor.Def != null; key++)
                        {
                            int node = g.KeyNode(key);
                            if (node >= 0 && node / RunSkillGrowth.Stages != SkillLoadout.OpenRoute(actor.Def.id) && g.levels[node] > 0) k = key;
                        }
                        var placed = k < 0 ? null : actor.Skills[SkillLoadout.Cores + k];
                        if (placed == null) { Fail($"seat {seat}'s hero on the host carries no other route's move on a number key (keys {KeysOf(g)})"); return false; }
                        routesPlaced[seat] = placed;
                        Debug.Log($"[LanTest] routes: on the host, seat {seat}'s hero has {placed.name} on slot {SkillLoadout.Cores + k + 1}");
                    }
                    foreach (int seat in seats)
                        if (KeysOf(LanProgress.GrowthForSeat(seat)) != routesKeys[seat])
                        { Fail($"seat {seat} has keys {routesKeys[seat]} on its machine, {KeysOf(LanProgress.GrowthForSeat(seat))} on the host"); return false; }
                    Debug.Log("[LanTest] routes: every seat's keys " + routesExpected);
                    LanSession.Broadcast("qa/routes-all", routesExpected);
                }
                foreach (var off in routesOff)
                    if (!routesOffDone.Contains(off.Key) && off.Value.Uses > routesOffFrom[off.Key])
                    {
                        routesOffDone.Add(off.Key);
                        Debug.Log($"[LanTest] routes: seat {off.Key}'s 9th move {off.Value.name}, off the row, was 搓 out on the host (×{off.Value.Uses})");
                        LanSession.Broadcast("qa/routes-off-ok", off.Key.ToString());
                    }
                foreach (var rec in routesRec)
                    if (!routesRecDone.Contains(rec.Key) && rec.Value.Uses > routesRecFrom[rec.Key])
                    {
                        routesRecDone.Add(rec.Key);
                        Debug.Log($"[LanTest] routes: seat {rec.Key}'s recorded {RoutesRecorded} cast {rec.Value.name} on the host");
                        LanSession.Broadcast("qa/routes-rec-ok", rec.Key.ToString());
                    }
                foreach (var placed in routesPlaced)
                {   // each cast seen: ready again at once, so the guest's stick cast is not held back by the key's cooldown
                    routesUsesSeen.TryGetValue(placed.Key, out int seen);
                    if (placed.Value.Uses > seen) { routesUsesSeen[placed.Key] = placed.Value.Uses; placed.Value.ReadyAt = 0f;
                        Debug.Log($"[LanTest] routes: seat {placed.Key} cast {placed.Value.name} ×{placed.Value.Uses}"); }
                    if (placed.Key != 0 && routesStickFrom.TryGetValue(placed.Key, out int stickFrom) && placed.Value.Uses > stickFrom &&
                        routesDragAsked.Add(placed.Key))
                        LanSession.Broadcast("qa/routes-drag", placed.Key.ToString());   // the stick went: now the drag (5d)
                    if (placed.Key != 0 && placed.Value.Uses > 0 && !routesStickFrom.ContainsKey(placed.Key))
                    {   // the number key went: now the stick (5b), counted from here
                        routesStickFrom[placed.Key] = placed.Value.Uses;
                        LanSession.Broadcast("qa/routes-stick", placed.Key.ToString());
                    }
                }
                if (routesChecked && seats.Where(x => x != 0).All(routesAcks.Contains) && routesPlaced.Count == seats.Count &&
                    routesPlaced.All(x => x.Key == 0 ? x.Value.Uses > 0 : routesStickFrom.TryGetValue(x.Key, out int from) && x.Value.Uses > from) &&
                    seats.Where(x => x != 0).All(routesDragged.Contains) && seats.Where(x => x != 0).All(routesOffDone.Contains) && seats.Where(x => x != 0).All(routesRecDone.Contains))
                {   // the usual ending: the host says end until every guest answers
                    if (now >= nextAdvance)
                    {
                        nextAdvance = now + .4f;
                        LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                    }
                    if (finishAcks.Count == seats.Count - 1) Pass();
                    return true;
                }
                if (now - routesAt > 80f) Fail($"routes: step {routesStep}, keys from {string.Join(",", routesKeys.Keys)}, acks {string.Join(",", routesAcks)}, " +
                    "number keys and sticks cast: " + string.Join(",", routesPlaced.Select(x => $"seat {x.Key} {x.Value.name} ×{x.Value.Uses}" +
                    (routesStickFrom.TryGetValue(x.Key, out int from) ? $" (stick from ×{from})" : ""))));
                return true;
            }
            if (now - roomAt < 2.5f) return false;
            if (!s.UsesMaze)
            {
                if (!level.Cleared || !LanProgress.CanAdvance) return false;
                foreach (int seat in OnlineSeats()) { var a = LanWorld.ForSeat(seat); if (a.IsAlive) LevelDirector.StandAtExit(a); }
                return false;
            }
            if (!level.Cleared)
            {
                foreach (var enemy in Enemy.All.ToArray())
                    if (enemy && enemy.Alive)
                        DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                            min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                return false;
            }
            var plenty = new GearAttrs();
            for (int a = 0; a < 3; a++) plenty[a] = 40;
            foreach (int seat in OnlineSeats()) LanProgress.GearForSeat(seat).RoomBoost = plenty;
            LanProgress.GearChanged();
            routesGo = true; routesAt = now;
            LanSession.Broadcast("qa/routes-go", "");
            Debug.Log($"[LanTest] routes: {s.MazeCell} cleared; every seat lent 智技体 40");
            return true;
        }

        // the next route's core, then its middle A, then 上技能栏 once; each step waits for its own copy of the growth
        void RoutesLearn(float now)
        {
            var growth = LanProgress.LocalGrowth;
            var member = LanProgress.LocalMember;
            if (routesStep == 4 && routesChecked && routesPressAt < 0f) routesPressAt = now + .5f;
            if (routesStep == 4 && routesPressAt > 0f && now >= routesPressAt && routesStickAt < 0f)
            {   // keys 1-8 cast the quick slots: press the key the new move sits on, a few times while the host has not seen it
                LanWorld.TestInput(Vector2.zero, slot: SkillLoadout.Cores + routesKey);
                routesPressAt = now + 1.5f;
            }
            if (routesStep == 4 && ordinal != 0 && routesStickAt > 0f && now >= routesStickAt && !routesDragging) RoutesStick(now);   // until the drag
            if (routesStep >= 4) return;
            if (routesAt == 0f) routesAt = now;
            if (growth == null || member == null || !LanSession.ValidCharacter(member.character))
            {
                if (now - routesAt > 10f) Fail($"routes: seat {LanSession.LocalSeat} has no growth or hero here");
                return;
            }
            string hero = CharacterDef.Roster[member.character].id;
            int main = SkillLoadout.OpenRoute(hero), other = (main + 1) % RunSkillGrowth.Routes;
            int node = RunSkillGrowth.Node(other, 1);
            if (routesAt == 0f) routesAt = now;
            if (now - routesAt > 45f) { Fail($"routes: seat {LanSession.LocalSeat} stuck at step {routesStep} (keys {KeysOf(growth)}, {growth.StudyBlock(hero, other, routesStep)})"); return; }
            switch (routesStep)
            {
                case 0:
                {   // 主创 12-21: every core first (a middle move waits for all six), one a frame as the host answers
                    int missing = Enumerable.Range(0, RunSkillGrowth.Routes)
                        .Where(r => SkillLoadout.Learnable(hero, r, 0) && growth.Level(r, 0) <= 0).DefaultIfEmpty(-1).First();
                    if (missing < 0) { routesStep = 1; return; }
                    if (now - routesAt > .5f) LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Study, 0, missing);
                    return;
                }
                case 1:
                    if (growth.Level(other, 0) <= 0) return;
                    if (LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Study, 1, other)) routesStep = 2;
                    return;
                case 2:
                    if (growth.Level(other, 1) <= 0 || growth.KeyOf(node) < 0) return;
                    routesKey = (growth.KeyOf(node) + 1) % RunSkillGrowth.Keys;
                    if (LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Place, routesKey, other: node)) routesStep = 3;
                    return;
                case 3:
                    if (growth.KeyOf(node) != routesKey) return;
                    routesStep = 4;
                    string line = $"{hero} learned {PracticeSkillBook.GuideId(hero, other, 1)} and put it on key {routesKey + 1}; keys {KeysOf(growth)}";
                    Debug.Log("[LanTest] routes: " + line);
                    if (ordinal != 0) LanSession.SendHost("qa/routes-keys", KeysOf(growth));
                    return;
            }
        }

        // 5b on a guest: a test gamepad, the left stick held in and pushed toward the new move's quick slot, then let go;
        // again every 2.5 s until the host has seen it (the host makes the move ready after each cast it sees)
        void RoutesStick(float now)
        {
            if (routesPad == null)
            {
                routesPad = new TestDevices("routes");
                LanWorld.TestDevicesOnly();
                routesStickFrame = 0;
            }
            float angle = routesKey * 45f * Mathf.Deg2Rad;   // clockwise from straight up: key 1 up … key 8 up-left
            var toward = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            var state = new UnityEngine.InputSystem.LowLevel.GamepadState();
            int f = routesStickFrame++;
            if (f == 0) state = state.WithButton(UnityEngine.InputSystem.LowLevel.GamepadButton.LeftStick);
            else if (f < 6) { state.leftStick = toward; state = state.WithButton(UnityEngine.InputSystem.LowLevel.GamepadButton.LeftStick); }
            else if (f == 6) state.leftStick = toward;
            else if (f == 7) Debug.Log($"[LanTest] routes: seat {LanSession.LocalSeat} held the left stick in, pushed it toward key {routesKey + 1} and let go");
            else { routesStickFrame = 0; routesStickAt = now + 2.5f; }
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(routesPad.pad, state);
        }

        static string Swapped(string keys, int a, int b)
        {
            var k = keys.Split(',');
            if (a >= k.Length || b >= k.Length) return keys;
            (k[a], k[b]) = (k[b], k[a]);
            return string.Join(",", k);
        }

        // the host: a guest says what its keys are after the drag; the host's copy of that seat must say the same, and be
        // the reported keys with 1 and 3 traded (drag1) or as they were (drag2)
        void RoutesDragSeen(int seat, string kind, string keys)
        {
            string host = KeysOf(LanProgress.GrowthForSeat(seat));
            routesKeys.TryGetValue(seat, out var before);
            string want = kind == "qa/routes-drag1" ? Swapped(before ?? "", 0, 2) : before;
            if (keys != host || keys != want) { Fail($"routes: seat {seat} after {kind} has keys {keys}, the host {host}, expected {want}"); return; }
            Debug.Log($"[LanTest] routes: seat {seat} dragged on its top strip, {(kind == "qa/routes-drag1" ? "key 1 onto key 3" : "and back")}: the host has {host}");
            if (kind == "qa/routes-drag2" && routesDragged.Add(seat))
            {   // the drag is done: now the 9th move (plenty to study with)
                var lots = new GearAttrs();
                for (int a = 0; a < 3; a++) lots[a] = 400;
                LanProgress.GearForSeat(seat).RoomBoost = lots;
                LanProgress.GearChanged();
                LanSession.Broadcast("qa/routes-off", seat.ToString());
            }
        }

        // a guest: the 游戏菜单 open, a test mouse drags key 1 onto key 3 on the top strip, waits for its copy of its growth
        // to come back from the host traded, then drags it back
        System.Collections.IEnumerator RoutesDrag()
        {
            var focus = new TestDevices("routes drag");   // input read with the window unfocused, as for the stick
            var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>("routes mouse");
            mouse.MakeCurrent();
            LanMenu.ShowPauseForChecks(true);
            try
            {
                for (int i = 0; i < 4; i++) yield return null;
                var hud = FindAnyObjectByType<LevelHud>();
                Vector2? a = hud ? hud.SlotScreenPoint(SkillLoadout.Cores) : null, b = hud ? hud.SlotScreenPoint(SkillLoadout.Cores + 2) : null;
                if (a == null || b == null) { Fail($"routes: seat {LanSession.LocalSeat}'s top strip has no key 1 or key 3 while paused"); yield break; }
                System.Collections.IEnumerator Drag(Vector2 from, Vector2 to)
                {   // a new state each time: WithButton changes the state it is called on
                    UnityEngine.InputSystem.LowLevel.MouseState At(Vector2 at, bool held) =>
                        held ? new UnityEngine.InputSystem.LowLevel.MouseState { position = at }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left)
                             : new UnityEngine.InputSystem.LowLevel.MouseState { position = at };
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, At(from, false)); yield return null;
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, At(from, true)); yield return null;
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, At(to, true)); yield return null;
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, At(to, false)); yield return null;
                    yield return null;
                }
                string before = KeysOf(LanProgress.LocalGrowth);
                string[] kinds = { "qa/routes-drag1", "qa/routes-drag2" };
                for (int step = 0; step < 2; step++)
                {
                    string now = KeysOf(LanProgress.LocalGrowth);
                    yield return step == 0 ? Drag(a.Value, b.Value) : Drag(b.Value, a.Value);
                    float until = Time.unscaledTime + 5f;
                    while (KeysOf(LanProgress.LocalGrowth) == now && Time.unscaledTime < until) yield return null;
                    string after = KeysOf(LanProgress.LocalGrowth);
                    Debug.Log($"[LanTest] routes: seat {LanSession.LocalSeat} dragged {(step == 0 ? "key 1 onto key 3" : "it back")}: keys {now} → {after}");
                    LanSession.SendHost(kinds[step], after);
                }
                if (KeysOf(LanProgress.LocalGrowth) != before) Fail($"routes: seat {LanSession.LocalSeat}'s keys did not come back ({before} → {KeysOf(LanProgress.LocalGrowth)})");
            }
            finally
            {
                LanMenu.ShowPauseForChecks(false);
                UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
                focus.Dispose();
            }
        }

        // the host: the guest names its move off the row; its hero here must have it off the row, then cast it
        void RoutesOffSeen(int seat, string id)
        {
            var actor = LanWorld.ForSeat(seat);
            var skill = actor && actor.Kit != null ? actor.Kit.OffRowSkill(id) : null;
            if (skill == null) { Fail($"routes: seat {seat} learned {id} off the row, but its hero on the host has no such move off the row"); return; }
            if (routesOff.ContainsKey(seat)) return;
            routesOff[seat] = skill; routesOffFrom[seat] = skill.Uses;
            Debug.Log($"[LanTest] routes: seat {seat} learned {id} ({skill.name}) with all eight keys full; it has no key on the host either");
        }

        // a guest: study until all eight keys hold learned moves and one more stays off the row, then 搓 it until the host
        // says it went
        System.Collections.IEnumerator RoutesOffRow()
        {
            var member = LanProgress.LocalMember;
            string hero = member != null && LanSession.ValidCharacter(member.character) ? CharacterDef.Roster[member.character].id : null;
            if (hero == null) { Fail("routes: no hero for the 9th move"); yield break; }
            int offNode = -1;
            for (int pass = 0; pass < 2 && offNode < 0; pass++)
                for (int node = 0; node < RunSkillGrowth.Nodes && offNode < 0; node++)
                {
                    int r = node / RunSkillGrowth.Stages, st = node % RunSkillGrowth.Stages;
                    var growth = LanProgress.LocalGrowth;
                    if (growth == null || !SkillLoadout.Learnable(hero, r, st) || growth.Level(r, st) > 0) continue;
                    if (st > 0 && growth.Level(r, 0) <= 0) continue;   // its core first (the outer loop comes back)
                    if (st == 3 && growth.Level(r, 1) <= 0 && growth.Level(r, 2) <= 0) continue;
                    if (!LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Study, st, r)) continue;
                    float until = Time.unscaledTime + 5f;
                    while (LanProgress.LocalGrowth.Level(r, st) <= 0 && Time.unscaledTime < until) yield return null;
                    growth = LanProgress.LocalGrowth;
                    if (growth.Level(r, st) <= 0) continue;
                    if (st > 0 && growth.KeyOf(node) < 0) offNode = node;
                    else if (st == 0) node = -1;   // a new core opens moves already passed
                }
            var g = LanProgress.LocalGrowth;
            bool full = Enumerable.Range(0, RunSkillGrowth.Keys).All(k => g.KeyNode(k) >= 0 && g.levels[g.KeyNode(k)] > 0);
            if (offNode < 0 || !full) { Fail($"routes: seat {LanSession.LocalSeat} could not fill the eight keys and learn a 9th (keys {KeysOf(g)})"); yield break; }
            int route = offNode / RunSkillGrowth.Stages, stage = offNode % RunSkillGrowth.Stages;
            string id = PracticeSkillBook.GuideId(hero, route, stage);
            var own = SlotCommands.All(hero);
            SlotCommands.Put(own, 0, RoutesRecorded);
            if (SkillCommandCatalog.Legal(SkillCommandCatalog.Own(id))) SlotCommands.Put(own, 1, SkillCommandCatalog.Own(id));
            SlotCommands.Save(hero, own);   // as 录搓招 does; LanMenu.FollowCommands asks the host
            float asked = Time.unscaledTime + 8f;
            while (!LanProgress.LocalGrowth.SlotCommandsNow().SequenceEqual(own) && Time.unscaledTime < asked) yield return null;
            g = LanProgress.LocalGrowth;
            if (!g.SlotCommandsNow().SequenceEqual(own)) { Fail($"routes: seat {LanSession.LocalSeat}'s recorded 搓招 did not reach the host ({string.Join(",", own)}, here {string.Join(",", g.SlotCommandsNow())})"); yield break; }
            LanSession.SendHost("qa/routes-rec", string.Join(",", own));
            string offMotion = g.Motion(route, stage);   // 5e: its own 搓招 off the row, or the stand-in when a slot uses it
            if (offMotion.Length < 2) { Fail($"routes: {id} has no 搓招"); yield break; }
            string motion = offMotion.Substring(0, offMotion.Length - 1); char press = offMotion[offMotion.Length - 1];
            Debug.Log($"[LanTest] routes: seat {LanSession.LocalSeat} learned {id} as the 9th move (keys {KeysOf(g)}); 搓 {SkillCommandCatalog.Format(motion, press, " ")}");
            LanSession.SendHost("qa/routes-offid", id);
            // held for a time, not frames: a batch player runs at hundreds of frames a second, and the guest sends its input
            // at its own pace, so a few frames' press may never leave the machine
            System.Collections.IEnumerator Hold(Vector2 move, float seconds, bool fire = false, bool melee = false)
            {
                float end = Time.unscaledTime + seconds;
                bool first = true;
                while (Time.unscaledTime < end) { LanWorld.TestInput(move, fire: fire, melee: melee && first); first = false; yield return null; }
            }
            System.Collections.IEnumerator Rub(string motion, char press, System.Func<bool> done)
            {
            for (int attempt = 0; attempt < 6 && !done(); attempt++)
            {
                yield return Hold(Vector2.right, .2f);   // face right: 前 is right
                yield return Hold(Vector2.zero, .4f);
                foreach (char step in motion)
                {
                    var dir = step switch { 'F' => Vector2.right, 'B' => Vector2.left, 'U' => Vector2.up, _ => Vector2.down };
                    yield return Hold(dir, .12f);
                    yield return Hold(Vector2.zero, .08f);
                }
                yield return press == 'K' ? Hold(Vector2.zero, .12f, melee: true) : Hold(Vector2.zero, .12f, fire: true);
                LanWorld.TestInput(Vector2.zero);
                float until = Time.unscaledTime + 3f;
                while (!done() && Time.unscaledTime < until) yield return null;
            }
            }
            yield return Rub(motion, press, () => routesOffOk);
            yield return Rub(RoutesRecorded.Substring(0, 4), RoutesRecorded[4], () => routesRecOk);
            if (!routesRecOk) Fail($"routes: seat {LanSession.LocalSeat} 搓 its recorded {RoutesRecorded} six times, the host never saw key 1's move cast");
            if (!routesOffOk) Fail($"routes: seat {LanSession.LocalSeat} 搓 its 9th move {id} six times, the host never saw it cast");
            else Debug.Log($"[LanTest] routes: seat {LanSession.LocalSeat} 搓 its 9th move {id} from its own machine and the host cast it");
        }

        // every machine's copy of every seat's growth carries the keys that seat reported
        void RoutesCompare()
        {
            if (routesChecked || routesExpected == null) return;
            var off = new List<string>();
            foreach (var part in routesExpected.Split(';'))
            {
                var bits = part.Split(':');
                int seat = int.Parse(bits[0]);
                string here = KeysOf(LanProgress.GrowthForSeat(seat));
                if (here != bits[1]) off.Add($"seat {seat} {here} (host {bits[1]})");
            }
            if (off.Count > 0) return;   // the next snapshot may still be on its way; the host's minute ends it
            routesChecked = true;
            if (ordinal != 0) { sentProof = true; LanSession.SendHost("qa/routes-ok", "sees every seat's keys as the host: " + routesExpected); }
        }
    }
}
#endif
