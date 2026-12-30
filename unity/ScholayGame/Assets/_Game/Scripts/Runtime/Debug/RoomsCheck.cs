#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    /// Checks of the room line (第 7 阶段 7e / 7f). Two parts:
    /// - Run (tools/unity exec ScholayGame.RoomsCheck.Run, no play mode): which 挑战房 gets which rule over 200 seeds (the
    ///   five in turn, no two alike in a chapter, every rule in a run, 只准近战 and 只准远程 both), the same on a second
    ///   look; a missed challenge's crate is one colour lower than the same dice give otherwise. Which 宝箱房 gets which
    ///   style (the three in turn, no two alike in a chapter of up to three, levers and balance both in a run). Each
    ///   chapter's 机关房, the lock's end; 激光走廊 over many rooms: never lit at first, always a way to light it.
    /// - Play (DevApi ?a=roomscheck, a solo maze run): the room next to a 挑战房 has the sign of its rule by the door, with
    ///   the rule in words; walking in, the room watches that rule; each of the six rules is missed by what misses it and
    ///   not by what does not; the crate of a missed room lands one colour lower. Then a 宝箱房 with levers (its crate held
    ///   until the right order; a wrong pull throws them back; one crate, of the 宝箱房's colour), one with a balance
    ///   (carry, set down, too heavy, take off, level: one crate) and the 补给房's three bottles (how much each heals or
    ///   takes, once each, never the last point, kept at full health). Then the four 机关房 (the first in a real 宝箱房,
    ///   its crate held): what hurts and what does not (电鳗池: live water off the mats, not calm water, a mat, a jump or
    ///   the companion; 散热风道: the fans carry a hero over the grate, the grate burns; 旋转台: carried round and out,
    ///   the gap is safe, the fence zaps; 激光走廊: the light burns, E turns a mirror, the answer lights the receiver,
    ///   the laser goes out), never the last point, and the lock: one crate. Lines start [RoomsCheck], then STATUS.
    public sealed class RoomsCheck : MonoBehaviour
    {
        // ================================================================ data
        public static void Run()
        {
            var sb = new StringBuilder();
            int fails = 0;
            void Check(bool ok, string what) { if (!ok) { fails++; if (fails <= 30) sb.AppendLine("FAIL " + what); } }
            var count = new Dictionary<ChallengeRule, int>();
            int rooms = 0;
            for (uint i = 0; i < 200; i++)
            {
                uint seed = 0x2468ACE1u + i * 7919u;
                var cells = ChallengeRules.DealtCells(seed);
                var inRun = new HashSet<int>();
                foreach (var (ch, list) in cells)
                {
                    var kinds = new HashSet<int>();
                    foreach (var cell in list)
                    {
                        var r = ChallengeRules.Of(seed, ch, cell);
                        int kind = r == ChallengeRule.RangedOnly ? (int)ChallengeRule.MeleeOnly : (int)r;
                        Check(kinds.Add(kind), $"seed {seed} chapter {ch}: two 挑战房 with {ChallengeRules.Short(r)}");
                        Check(ChallengeRules.Of(seed, ch, cell) == r, $"seed {seed} {ch}:{cell}: a second look gives another rule");
                        inRun.Add(kind);
                        count[r] = count.TryGetValue(r, out int n) ? n + 1 : 1;
                        rooms++;
                    }
                }
                int total = cells.Values.Sum(l => l.Count);
                Check(total < 5 || inRun.Count == 5, $"seed {seed}: {total} 挑战房 but only {inRun.Count} of the five rules");
            }
            // a room a change made a 挑战房 later: by the seed and the cell, the same every time
            var late = ChallengeRules.Of(12345u, 2, "9,9");
            Check(ChallengeRules.Of(12345u, 2, "9,9") == late, "a 挑战房 a change made gives another rule on a second look");
            sb.AppendLine($"rules over 200 runs ({rooms} 挑战房): " + string.Join(", ",
                System.Enum.GetValues(typeof(ChallengeRule)).Cast<ChallengeRule>().Select(r => $"{ChallengeRules.Short(r)} {(count.TryGetValue(r, out int c) ? c : 0)}")));
            foreach (ChallengeRule r in System.Enum.GetValues(typeof(ChallengeRule)))
            {
                int c = count.TryGetValue(r, out int k) ? k : 0;
                float share = rooms > 0 ? c / (float)rooms : 0f;
                bool face = r == ChallengeRule.MeleeOnly || r == ChallengeRule.RangedOnly;
                Check(face ? share > .05f && share < .15f : share > .14f && share < .26f, $"{ChallengeRules.Short(r)}: {share:P0} of the rooms");
            }

            // 宝箱房: the three styles in turn, two mechanisms by turns
            var styles = new Dictionary<ChestStyle, int>();
            int chests = 0;
            for (uint i = 0; i < 200; i++)
            {
                uint seed = 0x2468ACE1u + i * 7919u;
                var cells = ChallengeRules.DealtCells(seed, "宝");
                var mechanisms = new HashSet<ChestStyle>();
                foreach (var (ch, list) in cells)
                {
                    var kinds = new HashSet<int>();
                    foreach (var cell in list)
                    {
                        var st = ChestStyles.Dealt(seed, ch, cell);
                        Check(ChestStyles.Dealt(seed, ch, cell) == st, $"seed {seed} {ch}:{cell}: a second look gives another 宝箱房 style");
                        Check(ChestStyles.Of(seed, ch, cell) == st, $"seed {seed} {ch}:{cell}: played as {ChestStyles.Name(ChestStyles.Of(seed, ch, cell))}, dealt {ChestStyles.Name(st)}");
                        int kind = st == ChestStyle.Balance ? (int)ChestStyle.Levers : (int)st;
                        Check(list.Count > 3 || kinds.Add(kind), $"seed {seed} chapter {ch}: two 宝箱房 alike ({ChestStyles.Name(st)})");
                        if (st == ChestStyle.Levers || st == ChestStyle.Balance) mechanisms.Add(st);
                        styles[st] = styles.TryGetValue(st, out int n) ? n + 1 : 1;
                        chests++;
                    }
                }
                Check(mechanisms.Count == 2 || cells.Values.Sum(l => l.Count) < 6, $"seed {seed}: the run's mechanisms are only {string.Join("/", mechanisms)}");
            }
            sb.AppendLine($"宝箱房 over 200 runs ({chests}): " + string.Join(", ",
                System.Enum.GetValues(typeof(ChestStyle)).Cast<ChestStyle>().Select(st => $"{ChestStyles.Name(st)} {(styles.TryGetValue(st, out int c) ? c : 0)}")));
            foreach (ChestStyle st in System.Enum.GetValues(typeof(ChestStyle)))
            {
                float share = chests > 0 ? (styles.TryGetValue(st, out int c) ? c : 0) / (float)chests : 0f;
                bool half = st == ChestStyle.Levers || st == ChestStyle.Balance;
                Check(half ? share > .11f && share < .23f : share > .26f && share < .41f, $"{ChestStyles.Name(st)}: {share:P0} of the 宝箱房");
            }

            // 失败只让箱子降一档: the same dice, one colour lower, never below white
            var g = DesignData.Current.gear;
            int lower = 0, same = 0;
            for (uint i = 0; i < 300; i++)
            {
                uint seed = 0x13579BDu + i * 104729u;
                int ch = 1 + (int)(i % 6);
                var a = new GearBag().Dropper("rhino", 1, seed);
                var b = new GearBag().Dropper("rhino", 1, seed);
                var kept = a.OpenBox(ch, "challenge", "挑战房");
                var missed = b.OpenBox(ch, "challenge", "挑战房", null, 1);
                Check(missed.q == Mathf.Max(0, kept.q - 1), $"seed {seed} chapter {ch}: crate {kept.q} missed gives {missed.q}");
                if (missed.q < kept.q) lower++; else same++;
            }
            Check(lower > 200, $"only {lower} of 300 missed crates came out lower");
            sb.AppendLine($"missed challenge crates: {lower} one colour lower, {same} already white (300 seeds)");

            // 机关房: one kind a chapter, the lock opposite the side door the party came in by
            var trapOf = new[] { TrapKind.Lasers, TrapKind.Turntable, TrapKind.Eels, TrapKind.Wind, TrapKind.Lasers, TrapKind.Turntable };
            for (int ch = 1; ch <= 6; ch++) Check(ChestTraps.For(ch) == trapOf[ch - 1], $"chapter {ch}: the 机关房 is {ChestTraps.Name(ChestTraps.For(ch))}");
            for (uint i = 0; i < 64; i++)
            {
                uint seed = ChallengeRules.Hash("dir:" + i);
                Check(ChestTrap.DirFor((int)CampaignState.MazeSide.Left, seed) == 1 && ChestTrap.DirFor((int)CampaignState.MazeSide.Right, seed) == -1 && ChestTrap.DirFor(-1, seed) == 1,
                    $"seed {seed}: the 机关房's lock not opposite where the party comes in (a side door, or dropped in at the left end)");
            }
            int upRight = Enumerable.Range(0, 64).Count(i => ChestTrap.DirFor((int)CampaignState.MazeSide.Up, ChallengeRules.Hash("dir:" + i)) == 1);
            Check(upRight > 16 && upRight < 48, $"through the door above, the lock at the right end {upRight} times in 64");
            // 激光走廊: never lit at first, always a way to light the receiver
            var presses = new SortedDictionary<int, int>();
            var turns = new int[TrapLasers.Mirrors];
            for (int i = 0; i < 160; i++)
            {
                uint seed = ChallengeRules.Hash("lasers:" + i);
                TrapLasers.Deal(seed, out int from, out int to, turns);
                Check(from != to, $"激光走廊 {seed}: the laser and the receiver on one lane");
                Check(!TrapLasers.Trace(from, to, turns, null), $"激光走廊 {seed}: lit from the start");
                var answer = TrapLasers.Answer(from, to, turns, out int n);
                Check(answer != null, $"激光走廊 {seed}: no way to light it");
                if (answer != null) presses[n] = presses.TryGetValue(n, out int c) ? c + 1 : 1;
            }
            sb.AppendLine("激光走廊 over 160 rooms, the fewest presses to light it: " + string.Join(", ", presses.Select(kv => $"{kv.Key} × {kv.Value}")));
            sb.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Debug.Log("[RoomsCheck]\n" + sb);
        }

        // ================================================================ play
        public static bool Running { get; private set; }
        int pass, fail;
        readonly StringBuilder fails = new();

        internal static bool Start(LevelDirector level)
        {
            if (Running || !level || !level.CampaignMode || LanSession.Active || !CampaignState.Current.UsesMaze) return false;
            var go = new GameObject("RoomsCheck");
            DontDestroyOnLoad(go);
            go.AddComponent<RoomsCheck>().StartCoroutine(go.GetComponent<RoomsCheck>().Play());
            return true;
        }

        void Check(bool ok, string what)
        {
            if (ok) pass++; else { fail++; fails.Append(" · ").Append(what); }
            Debug.Log($"[RoomsCheck] {(ok ? "PASS" : "FAIL")} {what}");
        }

        static LevelDirector Level => FindFirstObjectByType<LevelDirector>();

        static IEnumerator WaitFor(System.Func<bool> ready, float seconds)
        {
            float t = 0f;
            while (!ready() && t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
        }

        IEnumerator Reload(string cell)
        {
            var s = CampaignState.Current;
            s.mazeCell = cell;
            s.mazeEnteredBy = -1;
            s.Save();
            var before = Level;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            yield return WaitFor(() => Level && Level != before && Level.Player && Level.Node.cell == cell, 20f);
            yield return new WaitForSecondsRealtime(3.5f);   // the ladder lets the party down
        }

        IEnumerator Play()
        {
            Running = true;
            bool god = Dev.God, frozen = Enemy.AiPaused;
            Dev.SetGod(true);
            try
            {
                var s = CampaignState.Current;
                // a 挑战房 not cleared yet, and the room beside it the party comes from
                string target = null, from = null;
                CampaignState.MazeSide toward = default;
                foreach (var (cell, code) in s.Dealt.types)
                {
                    if (code != "挑" || s.MazeIsCleared(cell)) continue;
                    foreach (var d in s.MazeDoors(cell))
                    {
                        string c = s.MazeCode(d.to);
                        if (c == "挑" || c == "王" || c == "") continue;
                        target = cell; from = d.to; toward = CampaignState.Opposite(d.side);
                        break;
                    }
                    if (target != null) break;
                }
                Check(target != null, $"chapter {s.chapter} has a 挑战房 with a room beside it ({target} from {from})");
                if (target == null) yield break;
                var rule = ChallengeRules.Of(s.mazeSeed, s.chapter, target);

                // the room beside it: the sign by the door
                if (!s.mazeCleared.Contains(from)) s.mazeCleared.Add(from);
                yield return Reload(from);
                var level = Level;
                Check(level && level.Node.cell == from, $"in the room beside it ({(level ? level.Node.cell : "none")})");
                yield return new WaitForSecondsRealtime(.6f);   // the signs look twice a second
                var sign = ChallengeSigns.SignAt(toward);
                Check(sign && sign.rule == rule, $"a sign by the {CampaignState.SideName[(int)toward]} door, rule {(sign ? ChallengeRules.Short(sign.rule) : "none")} (want {ChallengeRules.Short(rule)})");
                var art = sign ? sign.GetComponentInChildren<SpriteRenderer>() : null;
                Check(art && art.sprite && art.sprite.name == ChallengeRules.SignSprite(rule), $"the sign shows {(art && art.sprite ? art.sprite.name : "nothing")}");
                var door = LevelDirector.MazeDoorSpot(toward);
                var at = RoomProp.At(new Vector2(sign ? sign.x : door.x, sign ? sign.depth : door.y), level.Player, out string words);
                Check(at == sign && words == ChallengeRules.SignWords(rule), $"standing at it says 「{words}」");
                RoomProp.At(door, level.Player, out string onMat);
                Check(onMat == ChallengeRules.SignWords(rule), $"on the door's mat it says 「{onMat}」");
                Check(!RoomProp.Interact(level.Player), "E at the sign does nothing");

                // walk in (as DevApi mazego does)
                level.ClearEnemies(); level.OpenExit();
                level.Player.Teleport(door.x, door.y, 1f);
                yield return WaitFor(() => Level && Level != level && Level.Player && Level.Node.cell == target, 20f);
                level = Level;
                Check(level && level.Node.cell == target, $"walked into the 挑战房 {target} ({(level ? level.Node.cell : "none")})");
                if (!level || level.Node.cell != target) yield break;
                yield return new WaitForSecondsRealtime(3.5f);
                Enemy.AiPaused = true;
                var room = level.Challenge;
                Check(room && room.Rule == rule, $"the room watches {ChallengeRules.Short(rule)} ({(room ? ChallengeRules.Short(room.Rule) : "nothing")})");
                Check(level.TotalWaves == (rule == ChallengeRule.ThreeWaves ? 3 : 2), $"{level.TotalWaves} waves");
                Check(room && room.StatusLine(out _) != null && room.StatusLine(out _).Contains(ChallengeRules.Short(rule)), $"the line at the top: 「{(room ? room.StatusLine(out _) : "")}」");
                Check(ChallengeSigns.SignAt(CampaignState.Opposite(toward)) == null, "no sign inside the 挑战房 itself");

                yield return Rules(level);
                yield return Crate(level);
                yield return Chests();
                yield return Supply();
                yield return Traps();
            }
            finally
            {
                ChestStyles.DevForce = null;
                ChestTraps.DevKind = null;
                Dev.SetGod(god);
                Enemy.AiPaused = frozen;
                Debug.Log($"[RoomsCheck] {pass} passed, {fail} failed{fails}");
                Debug.Log(fail == 0 ? "[RoomsCheck] STATUS OK" : $"[RoomsCheck] STATUS FAILED ({fail})");
                Running = false;
                Destroy(gameObject);
            }
        }

        Enemy AnyEnemy() => Enemy.All.FirstOrDefault(e => e && e.Alive);

        void Hit(PlayerController p, DamageSource source)
        {
            var e = AnyEnemy();
            CombatEvents.RaiseHit(new HitEvent { attacker = p, owner = p, target = e, source = source, damage = 1, procCoef = 1f, point = e ? e.Center : Vector3.zero });
        }

        // each rule: missed by what misses it, not by what does not
        IEnumerator Rules(LevelDirector level)
        {
            var p = level.Player;
            Check(AnyEnemy(), "the room has enemies to try the rules on");

            var c = level.DevChallenge(ChallengeRule.Timed);
            yield return null;
            Check(!c.Failed(-1), "限时: not missed at the start");
            c.DevTimeUp();
            yield return null;
            Check(c.PartyFailed && c.StatusLine(out _).Contains("没做到"), $"限时: missed when the time is up (「{c.StatusLine(out _)}」)");

            c = level.DevChallenge(ChallengeRule.NoHit);
            yield return null;
            var mate = level.Heroes.FirstOrDefault(h => h && h != p && h.gameObject.activeInHierarchy);
            if (mate) { CombatEvents.RaiseHurt(mate, AnyEnemy(), 5); Check(!c.Failed(-1), "无伤: a computer teammate's hit does not count"); }
            CombatEvents.RaiseHurt(p, AnyEnemy(), 0);
            Check(!c.Failed(-1), "无伤: a hit of 0 does not count");
            CombatEvents.RaiseHurt(p, AnyEnemy(), 5);
            Check(c.Failed(-1) && !c.PartyFailed, "无伤: the hero's own hit misses it (the hero's, not the party's)");

            c = level.DevChallenge(ChallengeRule.MeleeOnly);
            yield return null;
            Hit(p, DamageSource.Melee); Hit(p, DamageSource.Skill); Hit(p, DamageSource.Summon);
            Check(!c.Failed(-1), "只准近战: melee, skills and summons are fine");
            Hit(p, DamageSource.Weapon);
            Check(c.Failed(-1), "只准近战: a shot that lands misses it");

            c = level.DevChallenge(ChallengeRule.RangedOnly);
            yield return null;
            Hit(p, DamageSource.Weapon); Hit(p, DamageSource.AirShot); Hit(p, DamageSource.Skill);
            Check(!c.Failed(-1), "只准远程: shots and skills are fine");
            Hit(p, DamageSource.Melee);
            Check(c.Failed(-1), "只准远程: a melee hit misses it");

            c = level.DevChallenge(ChallengeRule.Guard);
            yield return null;
            var device = c.GetComponentInChildren<SpriteRenderer>();
            Check(device && device.sprite && device.sprite.name == "room-challenge-device", $"守仪器: the instrument stands in the room ({(device && device.sprite ? device.sprite.name : "none")})");
            var e = AnyEnemy();
            if (e)
            {
                float x = e.Body.x, d = e.Body.depth;
                e.Body.x = c.DeviceSpot.x + .5f; e.Body.depth = c.DeviceSpot.y;
                yield return new WaitForSecondsRealtime(.6f);
                Check(c.Device < 1f && !c.PartyFailed, $"守仪器: an enemy beside it breaks it bit by bit ({c.Device:P0} left)");
                e.Body.x = x; e.Body.depth = d;
            }
            c.DevDevice(0f);
            yield return null;
            Check(c.PartyFailed && device && device.sprite && device.sprite.name == "room-challenge-device-broken", "守仪器: broken, missed, the broken picture");

            c = level.DevChallenge(ChallengeRule.ThreeWaves);
            yield return null;
            Check(level.TotalWaves == 3, $"撑过三波: {level.TotalWaves} waves");
            if (mate)
            {   // the enemies stand still: only the teammate is open to the hit
                Dev.SetGod(false);
                mate.SetFormHealth(1);
                mate.TakeHit(999, mate.X - 1f, true, AnyEnemy());
                Dev.SetGod(true);
                yield return new WaitForSecondsRealtime(.3f);
                Check(!mate.IsAlive && c.PartyFailed, $"撑过三波: a teammate down misses it ({(mate.IsAlive ? "the teammate did not go down" : "down")}, missed {c.PartyFailed})");
                if (!mate.IsAlive) mate.Revive();
            }
            else Check(true, "撑过三波: no computer teammate in this run to take down (skipped)");
        }

        // the crate of a missed room: one colour lower than the one the scope shows for it (营地 3 级, CampLevels.RoomCrate)
        IEnumerator Crate(LevelDirector level)
        {
            var p = level.Player;
            var bag = p.Gear;
            if (bag == null) { Check(false, "the hero has a gear bag"); yield break; }
            var s = CampaignState.Current;
            var c = level.DevChallenge(ChallengeRule.NoHit);
            yield return null;
            CombatEvents.RaiseHurt(p, AnyEnemy(), 5);
            Check(c.Failed(-1), "the room is missed before it is cleared");
            int shown = CampLevels.RoomCrate(s, level.Node.cell, "challenge", -1);
            level.ClearEnemies(); level.OpenExit();
            yield return new WaitForSecondsRealtime(.3f);
            string want = "Air-drop crate " + GearField.ColourNames[Mathf.Max(0, shown - 1)];
            var crates = FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name.StartsWith("Air-drop crate ")).Select(t => t.name).ToList();
            Check(crates.Count == 1 && crates[0] == want, $"the crate: {string.Join(", ", crates)} (the scope shows {GearField.ColourNames[shown]}, want {want})");
            yield return new WaitForSecondsRealtime(.5f);
            Check(c.Done && c.StatusLine(out _) == "挑战没做到 · 箱子降一档", $"the line after the fight: 「{c.StatusLine(out _)}」");
        }

        // ================================================================ 宝箱房 and 补给房
        static List<string> Crates() => FindObjectsByType<Transform>(FindObjectsSortMode.None)
            .Where(t => t.name.StartsWith("Air-drop crate ")).Select(t => t.name).ToList();

        /// The hero at (x, depth), then E as a player presses it; what the prompt said there.
        static bool PressAt(PlayerController p, Vector2 at, out string said)
        {
            p.Teleport(at.x, at.y, p.Facing);
            RoomProp.At(new Vector2(p.X, p.Depth), p, out said);
            return RoomProp.Interact(p);
        }

        string FreeChestRoom(string not = null)
        {
            var s = CampaignState.Current;
            foreach (var (cell, _) in s.Dealt.types)
                if (cell != not && s.MazeCode(cell) == "宝" && !s.MazeIsCleared(cell)) return cell;
            return null;
        }

        IEnumerator Chests()
        {
            var s = CampaignState.Current;
            string cell = FreeChestRoom();
            if (cell == null) { Check(true, "宝箱房: none left in this chapter (skipped)"); yield break; }
            // ---- 拉杆顺序, in a real 宝箱房: the crate waits for the levers
            ChestStyles.DevForce = ChestStyle.Levers;
            yield return Reload(cell);
            var level = Level;
            var p = level ? level.Player : null;
            var room = level ? level.Chest : null;
            Check(room && room.Style == ChestStyle.Levers && room.HoldsCrate, $"宝箱房 {cell}: levers, the crate held ({(room ? ChestStyles.Name(room.Style) : "no mechanism")})");
            if (!room || !p) yield break;
            Check(Crates().Count == 0, $"拉杆: no crate before the levers ({string.Join(", ", Crates())})");
            var levers = room.Levers;
            // the demonstration lights them in the order
            var shown = new List<int>();
            float t = 0f;
            while (shown.Count < ChestLevers.Count && t < 9f)
            {
                if (levers.showing >= 0 && (shown.Count == 0 || shown[shown.Count - 1] != levers.showing)) shown.Add(levers.showing);
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            Check(shown.SequenceEqual(levers.order), $"拉杆: the lamps light {string.Join("", shown)} (the order {string.Join("", levers.order)})");
            Check(room.StatusLine(out _).Contains("拉杆"), $"拉杆: the line 「{room.StatusLine(out _)}」");
            // a wrong one first: all back, a spark, no harm
            int hp = p.Hp;
            bool pressed = PressAt(p, levers.Spot(levers.order[1]), out string said);
            Check(said == "E 扳拉杆" && pressed, $"拉杆: at a lever it says 「{said}」 and E pulls it");
            Check(levers.done == 0 && levers.wrong == 1 && room.NoticeLine != null, $"拉杆: the wrong one throws them back (done {levers.done}, wrong {levers.wrong}, 「{room.NoticeLine}」)");
            Check(p.Hp == hp && Crates().Count == 0, "拉杆: a wrong pull costs nothing and drops nothing");
            yield return new WaitForSecondsRealtime(.2f);
            // the order: the crate falls, once
            int colour = CampLevels.RoomCrate(s, cell, -1);   // as the scope shows it (营地 3 级)
            for (int i = 0; i < ChestLevers.Count; i++)
            {
                PressAt(p, levers.Spot(levers.order[i]), out said);
                yield return null;
                if (i < ChestLevers.Count - 1) Check(!room.Solved && levers.done == i + 1, $"拉杆: lever {i + 1} of the order stays on ({levers.done})");
            }
            yield return new WaitForSecondsRealtime(.4f);
            var crates = Crates();
            Check(room.Solved && room.Released == 1 && crates.Count == 1, $"拉杆: the circuit closes, one crate ({string.Join(", ", crates)}, released {room.Released})");
            Check(crates.Count == 1 && crates[0] == "Air-drop crate " + GearField.ColourNames[colour], $"拉杆: a 宝箱房's crate ({(crates.Count > 0 ? crates[0] : "none")}, the scope shows {GearField.ColourNames[colour]})");
            var lockArt = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).FirstOrDefault(r => r.name == "Chest lock");
            Check(lockArt && lockArt.sprite && lockArt.sprite.name == RoomArt.Lock(true), "拉杆: the lock's lamp lights");
            Check(!PressAt(p, levers.Spot(levers.order[0]), out _), "拉杆: nothing more to pull");
            yield return new WaitForSecondsRealtime(.3f);
            Check(Crates().Count == 1, "拉杆: still one crate (一间房只落一次)");

            // ---- 天平配重: a second 宝箱房 if there is one (the crate held), else here
            string next = FreeChestRoom(cell);
            ChestStyles.DevForce = ChestStyle.Balance;
            if (next != null)
            {
                yield return Reload(next);
                level = Level; p = level ? level.Player : null; room = level ? level.Chest : null;
            }
            else room = level.DevChest(ChestStyle.Balance);
            if (!room || !p || room.Style != ChestStyle.Balance) { Check(false, "天平: a 宝箱房 with a balance"); yield break; }
            int before = Crates().Count;
            Check(next == null || (room.HoldsCrate && before == 0), $"天平: {(next ?? "here")}, the crate held ({before} crates)");
            var b = room.Balance;
            Check(b.target >= 3 && b.target <= 5, $"天平: the left pan carries {b.target} dots");
            PressAt(p, b.FloorSpot(0), out said);
            Check(said == "E 拿起配重" && b.Carried(0) == 0, $"天平: at the one-dot weight it says 「{said}」, E picks it up");
            yield return null;
            var held = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).FirstOrDefault(r => r.name == "Balance weight 1");
            Check(held && held.transform.position.y > DepthBody.ScreenY(p.Depth) + 1.5f * DepthBody.Scale(p.Depth), "天平: carried over the hero's head");
            var away = new Vector2(LevelDirector.MidX - 5.5f, 2.2f);
            PressAt(p, away, out said);
            Check(said == "E 放下配重" && b.where[0] == 0 && Mathf.Abs(b.wx[0] - away.x) < 1f, $"天平: 「{said}」 sets it down where the hero stands ({b.wx[0]:0.0})");
            PressAt(p, b.FloorSpot(0), out _);
            PressAt(p, b.PanSpot, out said);
            Check(said == "E 把配重放上右边的秤盘" && b.where[0] == 1 && b.pan.Count == 1, $"天平: at the right pan 「{said}」, on it");
            yield return new WaitForSecondsRealtime(.9f);
            var pivot = GameObject.Find("Balance pivot");
            float tilt = pivot ? Mathf.DeltaAngle(0f, pivot.transform.eulerAngles.z) : 0f;
            Check(!room.Solved && tilt > 1f, $"天平: one dot against {b.target}: the left end down ({tilt:0.0}°)");
            // too heavy: the three-dot weight on top
            PressAt(p, b.FloorSpot(2), out _);
            PressAt(p, b.PanSpot, out _);
            if (b.target < 4) Check(!room.Solved && room.StatusLine(out _).Contains("右边太重"), $"天平: four dots against three: 「{room.StatusLine(out _)}」");
            // take everything off, then the answer
            while (b.pan.Count > 0 && !room.Solved)
            {
                PressAt(p, b.PanSpot, out said);
                int carried = Mathf.Max(0, b.Carried(0));   // each down at its own spot, clear of the others
                PressAt(p, new Vector2(LevelDirector.MidX + 2.5f + carried * 1.9f, .3f), out _);
            }
            Check(room.Solved || (b.pan.Count == 0 && b.Carried(0) < 0 && b.Carried(1) < 0 && b.Carried(2) < 0), "天平: E at the pan takes them off one by one");
            if (!room.Solved)
                foreach (int w in b.Answer())
                {
                    PressAt(p, b.FloorSpot(w), out _);
                    PressAt(p, b.PanSpot, out _);
                }
            yield return new WaitForSecondsRealtime(.4f);
            Check(room.Solved && room.Released == 1 && Crates().Count == before + 1, $"天平: level, one crate ({Crates().Count - before} new, released {room.Released})");
            yield return new WaitForSecondsRealtime(1.2f);
            tilt = pivot ? Mathf.DeltaAngle(0f, pivot.transform.eulerAngles.z) : 99f;
            Check(Mathf.Abs(tilt) < .5f, $"天平: the beam level ({tilt:0.0}°)");
            ChestStyles.DevForce = null;
        }

        /// The dealt 补给房 (第一百三十五段): the chapter's 「补」 room has its bottles by itself, opens its doors with no
        /// fight and drops no crate; what was drunk stays drunk when the party walks out and back in (the save keeps it).
        IEnumerator SupplyDealt()
        {
            var s = CampaignState.Current;
            string cell = null;
            int dealt = 0;
            foreach (var (c, code) in s.Dealt.types) if (code == "补") { cell ??= c; dealt++; }
            Check(dealt == 1, $"补给房: chapter {s.chapter} deals one (「补」 {cell}, {dealt} of them)");
            if (cell == null) yield break;
            s.mazeBottles.Clear();
            s.mazeCleared.Remove(cell);   // it may be the room this check set out from, which Play counted as cleared
            yield return Reload(cell);
            var level = Level;
            var r = level ? level.Supply : null;
            var p = level ? level.Player : null;
            Check(level && level.Node.cell == cell && level.Node.kind == NodeKind.Supply && !level.Node.revisit,
                $"补给房: in {cell}, a {(level ? level.Node.kind.ToString() : "none")} room");
            Check(r && r.Cell == cell && r.placed.OrderBy(i => i).SequenceEqual(new[] { 0, 1, 2 }), "补给房: its three bottles stand there by themselves");
            Check(level && level.TotalWaves == 0 && level.Cleared && level.Peaceful, "补给房: no fight, its doors open");
            var field = level ? level.GearFloor : null;
            Check(!field || field.CratesOf(-1) + field.CratesOf(0) == 0, "补给房: no crate");
            if (!r || !p) yield break;
            int max = p.maxHp, half = max / 2;
            p.SetFormHealth(half);
            PressAt(p, r.Spot(1), out string said);
            int mid = Mathf.Min(max, half + Mathf.CeilToInt(max * SupplyRoom.HealMid));
            Check(said == "E 喝这瓶" && p.Hp == mid, $"补给房 {cell}: 「{said}」, the middling one heals to {p.Hp} (want {mid})");
            var kept = s.BottlesDrank(cell);
            Check(kept != null && kept[1] == 1 && kept[0] == 0 && kept[2] == 0, $"补给房: the save keeps it ({(kept == null ? "nothing" : string.Join(",", kept))})");

            // out and back in: no fresh middling bottle, the other two still full
            if (!s.mazeCleared.Contains(cell)) s.mazeCleared.Add(cell);
            yield return Reload(cell);
            level = Level;
            r = level ? level.Supply : null;
            p = level ? level.Player : null;
            Check(level && level.Node.revisit && r && r.Cell == cell, "补给房: back in it, its bottles are there");
            if (!r || !p) yield break;
            Check(r.Drank(1, 0) && !r.Drank(0, 0) && !r.Drank(2, 0), $"补给房: back in it, the middling one drunk, the others full ({string.Join(",", r.drank)})");
            p.SetFormHealth(half);
            bool again = PressAt(p, r.Spot(1), out said);
            Check(!again && said == "这瓶你喝过了" && p.Hp == half, $"补给房: back in it, no second middling one (「{said}」, HP {p.Hp})");
            PressAt(p, r.Spot(0), out said);
            int pale = Mathf.Min(max, half + Mathf.CeilToInt(max * SupplyRoom.HealPale));
            Check(p.Hp == pale && r.Drank(0, 0), $"补给房: back in it, the pale one still heals ({p.Hp}, want {pale})");
        }

        IEnumerator Supply()
        {
            var level = Level;
            var p = level ? level.Player : null;
            var r = level ? level.DevSupply() : null;
            if (!r || !p) { Check(false, "补给房: the bottles"); yield break; }
            yield return null;
            Check(r.placed.OrderBy(i => i).SequenceEqual(new[] { 0, 1, 2 }), $"补给房: three bottles {string.Join("", r.placed)}");
            int max = p.maxHp, half = max / 2;
            p.SetFormHealth(half);
            PressAt(p, r.Spot(0), out string said);
            int pale = Mathf.Min(max, half + Mathf.CeilToInt(max * SupplyRoom.HealPale));
            Check(said == "E 喝这瓶" && p.Hp == pale, $"补给房: 「{said}」, the pale one heals to {p.Hp} (want {pale})");
            bool again = PressAt(p, r.Spot(0), out said);
            Check(!again && said == "这瓶你喝过了" && p.Hp == pale, $"补给房: once only (「{said}」)");
            PressAt(p, r.Spot(1), out _);
            int mid = Mathf.Min(max, pale + Mathf.CeilToInt(max * SupplyRoom.HealMid));
            Check(p.Hp == mid, $"补给房: the middling one heals to {p.Hp} (want {mid})");
            PressAt(p, r.Spot(2), out _);
            int dark = Mathf.Max(1, mid - Mathf.CeilToInt(max * SupplyRoom.HurtDark));
            Check(p.Hp == dark, $"补给房: the dark one takes it to {p.Hp} (want {dark})");
            // never the last point; full health keeps a bottle
            r = level.DevSupply();
            yield return null;
            p.SetFormHealth(1);
            PressAt(p, r.Spot(2), out _);
            Check(p.Hp == 1 && p.IsAlive, $"补给房: at 1 HP the dark one leaves 1 ({p.Hp})");
            p.SetFormHealth(max);
            PressAt(p, r.Spot(1), out _);
            Check(!r.Drank(1, 0) && p.Hp == max, "补给房: at full health the middling one stays for later");
            yield return SupplyDealt();   // and the one the chapter deals
        }

        // ================================================================ 机关房
        static readonly string[] TrapArt = { "room-trap-water", "room-trap-mat-big", "room-trap-mat-small", "room-trap-eel",
            "room-trap-eel-charged", "room-trap-grate", "room-trap-turntable", "room-trap-turntable-top", "room-trap-fence-post", "room-trap-bulb" };

        /// The hero put at (x, depth), for the trap to see there over `frames` frames.
        static IEnumerator Stand(PlayerController p, float x, float depth, int frames = 2)
        {
            p.Teleport(x, depth, p.Facing);
            for (int i = 0; i < frames; i++) yield return null;
        }

        static IEnumerator Landed(PlayerController p) => WaitFor(() => p.State == PlayerState.Free && p.Body.height <= .001f, 3f);

        static int HitOf(PlayerController p, float share) => Mathf.Max(1, Mathf.CeilToInt(p.maxHp * share));
        /// Out of every trap and off every door: the room's middle (the doors above and below it stand at the wall and the
        /// front edge), between two lanes of the laser.
        const float Safe = 2.25f;

        IEnumerator Traps()
        {
            foreach (var id in TrapArt) Check(GameSprites.Get(id), $"机关房: the picture {id}");
            string cell = FreeChestRoom();
            var kinds = new[] { TrapKind.Eels, TrapKind.Wind, TrapKind.Turntable, TrapKind.Lasers };
            for (int k = 0; k < kinds.Length; k++)
            {
                var kind = kinds[k];
                string name = ChestTraps.Name(kind);
                ChestTraps.DevKind = kind;
                ChestRoom room;
                if (k == 0 && cell != null)
                {   // the first in a real 宝箱房: its crate waits for the lock
                    ChestStyles.DevForce = ChestStyle.Trap;
                    yield return Reload(cell);
                    room = Level ? Level.Chest : null;
                    Check(room && room.Style == ChestStyle.Trap && room.HoldsCrate && Crates().Count == 0, $"{name} in the 宝箱房 {cell}: the crate held ({Crates().Count} crates)");
                }
                else room = Level ? Level.DevChest(ChestStyle.Trap) : null;
                ChestTraps.DevKind = null;
                ChestStyles.DevForce = null;
                var level = Level;
                var p = level ? level.Player : null;
                var trap = room ? room.Trap : null;
                Check(trap != null && trap.Kind == kind && p, $"{name}: laid ({(trap != null ? ChestTraps.Name(trap.Kind) : "nothing")})");
                if (trap == null || !p) continue;
                yield return null;
                Check(room.StatusLine(out _) == trap.Line && room.NoticeLine == trap.Science, $"{name}: the lines 「{room.StatusLine(out _)}」「{room.NoticeLine}」");
                Check(trap.Dir == ChestTrap.DirFor(CampaignState.Current.mazeEnteredBy, room.Seed) && Mathf.Abs(trap.U(trap.LockSpot.x) - ChestTrap.LockU) < .01f,
                    $"{name}: the lock at the {(trap.Dir > 0 ? "right" : "left")} end ({trap.LockSpot.x:0.0})");
                p.Heal();
                int crates = Crates().Count;
                switch (trap)
                {
                    case TrapEels eels: yield return EelsCheck(level, eels, p); break;
                    case TrapWind wind: yield return WindCheck(wind, p); break;
                    case TrapTurntable table: yield return TurntableCheck(table, p); break;
                    case TrapLasers lasers: yield return LasersCheck(room, lasers, p); break;
                }
                // the lock: a hero who gets there (the laser: the light on the receiver, LasersCheck)
                if (!(trap is TrapLasers))
                {
                    Check(!room.Solved && room.HoldsCrate && Crates().Count == crates, $"{name}: the lock shut until a hero gets there ({Crates().Count - crates} new crates)");
                    yield return Stand(p, trap.X(ChestTrap.GoalU + .3f), 3f);
                    yield return new WaitForSecondsRealtime(.4f);
                }
                var lockArt = room.GetComponentsInChildren<SpriteRenderer>().FirstOrDefault(r => r.name == "Chest lock");
                Check(room.Solved && room.Released == 1 && Crates().Count == crates + 1, $"{name}: the lock opens, one crate ({Crates().Count - crates} new, released {room.Released})");
                Check(lockArt && lockArt.sprite && lockArt.sprite.name == RoomArt.Lock(true) && room.StatusLine(out _) == trap.SolvedLine,
                    $"{name}: the lock lit ({(lockArt && lockArt.sprite ? lockArt.sprite.name : "none")}), 「{room.StatusLine(out _)}」");
                // the way back from the dead end (待定清单 2 第 9 条): the trap stopped (the laser: LasersCheck)
                if (!(trap is TrapLasers)) yield return StoppedCheck(room, trap, p);
                yield return Stand(p, trap.X(0f), Safe);
                yield return Stand(p, trap.X(ChestTrap.GoalU + .3f), 4.6f, 10);   // (well behind the crates: a hero at one opens it)
                Check(Crates().Count == crates + 1 && room.Released == 1, $"{name}: still one crate (一间房只落一次)");
                yield return Stand(p, trap.X(0f), Safe);
                p.Heal();
            }
        }

        IEnumerator EelsCheck(LevelDirector level, TrapEels eels, PlayerController p)
        {
            const string name = "电鳗池";
            var pool = eels.pools[0];
            eels.TryWetSpot(0, out var wet);
            Check(wet != Vector2.zero, $"{name}: water off the mats ({wet.x:0.0}, {wet.y:0.0})");
            if (wet == Vector2.zero) yield break;
            int hit = HitOf(p, ChestTraps.Hit);
            float live = TrapEels.Calm + TrapEels.Warn + .01f;
            var mate = level.Heroes.FirstOrDefault(h => h && h != p && h.Companion != null && h.IsAlive);
            // calm water does nothing
            eels.clock = 0f;
            yield return Stand(p, wet.x, wet.y);
            yield return new WaitForSecondsRealtime(.3f);
            Check(eels.Stage(0) == 0 && p.Hp == p.maxHp, $"{name}: calm water does nothing ({p.Hp}/{p.maxHp})");
            // live: one hit and a jolt; a companion standing in it is left alone
            if (mate) { mate.Heal(); mate.Teleport(wet.x, wet.y, 1f); }
            eels.clock = live;
            yield return null; yield return null;
            Check(eels.Stage(0) == 2 && p.Hp == p.maxHp - hit && p.State == PlayerState.Air, $"{name}: live water: -{p.maxHp - p.Hp} (want -{hit}) and a jolt ({p.State})");
            if (mate) Check(mate.Hp == mate.maxHp, $"{name}: the companion in the water is left alone ({mate.Hp}/{mate.maxHp})");
            // spared for a second after a hit
            yield return Stand(p, wet.x, wet.y);
            Check(eels.Stage(0) == 2 && p.Hp == p.maxHp - hit, $"{name}: one hit a second ({p.maxHp - p.Hp} lost)");
            // a rubber mat is safe
            eels.clock = 0f;
            yield return new WaitForSecondsRealtime(ChestTraps.Grace + .1f);
            var m = pool.mats[0];
            yield return Stand(p, eels.X(m.x), m.y, 1);
            eels.clock = live;
            yield return null; yield return null;
            Check(eels.OnMat(pool, p.X, p.Depth) && p.Hp == p.maxHp - hit, $"{name}: on a rubber mat in live water: nothing ({p.maxHp - p.Hp} lost)");
            // in the air over live water: nothing
            eels.clock = 0f;
            yield return Stand(p, wet.x, wet.y, 1);
            p.Leap(0f, PlayerController.JumpSpeed);
            yield return WaitFor(() => p.Body.height > .6f, 1f);
            eels.clock = live;
            yield return null; yield return null;
            Check(p.Body.height > .25f && p.Hp == p.maxHp - hit, $"{name}: jumping over live water: nothing ({p.Body.height:0.00} up, {p.maxHp - p.Hp} lost)");
            eels.clock = 0f;
            yield return Landed(p);
            // never the last point
            yield return new WaitForSecondsRealtime(ChestTraps.Grace + .1f);
            p.SetFormHealth(3);
            yield return Stand(p, wet.x, wet.y, 1);
            eels.clock = live;
            yield return null; yield return null;
            Check(p.Hp == 1 && p.IsAlive, $"{name}: at 3 HP a hit leaves 1 ({p.Hp})");
            eels.clock = 0f;
            yield return Landed(p);
            if (mate) mate.Teleport(eels.X(-1.5f), Safe, 1f);
            p.Heal();
        }

        IEnumerator WindCheck(TrapWind wind, PlayerController p)
        {
            const string name = "散热风道";
            var g = wind.grates[0];
            for (int k = 0; k < 2; k++)
            {
                var f = g.fans[k];
                var mouth = wind.Mouth(0, k);
                p.Heal();
                yield return Stand(p, mouth.x, mouth.y);
                bool lifted = p.State == PlayerState.Air;
                yield return Landed(p);
                float want = (f.blow > 0 ? g.u1 : g.u0) + f.blow * TrapWind.Beyond, got = wind.U(p.X);
                Check(lifted && Mathf.Abs(got - want) < .8f && p.Hp == p.maxHp && !wind.OnGrate(g, p.X),
                    $"{name}: the fan {(f.blow > 0 ? "toward the lock" : "back")} carries the hero over the grate (lifted {lifted}, down at u {got:0.0}, want {want:0.0}; {p.Hp}/{p.maxHp})");
            }
            // on the grate (off the fans' lanes): a burn, and another every BurnEvery seconds
            int burn = HitOf(p, ChestTraps.Burn);
            p.Heal();
            yield return Stand(p, wind.X((g.u0 + g.u1) / 2f), 3f);
            Check(p.Hp == p.maxHp - burn, $"{name}: a step on the grate: -{p.maxHp - p.Hp} (want -{burn})");
            yield return new WaitForSecondsRealtime(ChestTraps.BurnEvery + .1f);
            Check(p.Hp == p.maxHp - 2 * burn, $"{name}: standing on it {ChestTraps.BurnEvery + .1f:0.0} s: -{p.maxHp - p.Hp} (want -{2 * burn})");
            yield return Stand(p, wind.X(0f), Safe);
            p.Heal();
        }

        IEnumerator TurntableCheck(TrapTurntable table, PlayerController p)
        {
            const string name = "旋转台";
            var d = table.disks[0];
            int hit = HitOf(p, ChestTraps.Hit);
            // carried round with it, and outward
            var start = TrapTurntable.Spot(d, 1.2f, 0f);
            yield return Stand(p, start.x, start.y, 1);
            yield return new WaitForSecondsRealtime(.5f);
            var off = new Vector2(p.X - d.cx, p.Depth - d.cd);
            float turned = Vector2.SignedAngle(Vector2.right, off);
            Check(off.magnitude > 1.3f && Mathf.Abs(turned) > 5f && Mathf.Sign(turned) == Mathf.Sign(d.spin) && p.Hp == p.maxHp,
                $"{name}: a hero on it turns with it ({turned:0}°) and drifts out ({off.magnitude:0.00} from the middle)");
            // in through the gap: no harm
            yield return Stand(p, d.cx - TrapTurntable.Radius - .4f, d.cd);
            yield return Stand(p, d.cx - TrapTurntable.Radius + .4f, d.cd);
            Check(p.Hp == p.maxHp && TrapTurntable.On(d, p.X, p.Depth), $"{name}: in through the gap: no harm ({p.Hp}/{p.maxHp})");
            yield return Stand(p, table.X(0f), Safe);
            // through the fence: a zap, thrown back out
            float a = 72f * Mathf.Deg2Rad;
            var outside = TrapTurntable.Spot(d, TrapTurntable.Radius + .35f, a);
            var inside = TrapTurntable.Spot(d, TrapTurntable.Radius - .45f, a);
            yield return Stand(p, outside.x, Mathf.Min(outside.y, DepthBody.MaxDepth));
            yield return Stand(p, inside.x, inside.y);
            Check(p.Hp == p.maxHp - hit && !TrapTurntable.On(d, p.X, p.Depth), $"{name}: through the fence: -{p.maxHp - p.Hp} (want -{hit}), thrown back");
            yield return Landed(p);
            Check(!TrapTurntable.On(d, p.X, p.Depth), $"{name}: lands outside the fence");
            yield return Stand(p, table.X(0f), Safe);
            p.Heal();
        }

        /// The lock open: the trap stands still and does nothing to a hero where it hurt, lifted or threw one before.
        IEnumerator StoppedCheck(ChestRoom room, ChestTrap trap, PlayerController p)
        {
            string name = ChestTraps.Name(trap.Kind);
            p.Heal();
            switch (trap)
            {
                case TrapEels eels:
                {
                    eels.TryWetSpot(0, out var wet);
                    float clock = eels.clock;
                    yield return Stand(p, wet.x, wet.y);
                    bool stirred = false;
                    for (float from = Time.realtimeSinceStartup; Time.realtimeSinceStartup - from < TrapEels.Cycle + .2f;)
                    {
                        yield return null;
                        stirred |= eels.Stage(0) != 0 || eels.Stage(1) != 0 || Drawing(room, "room-trap-eel-charged") ||
                                   eels.pools.Any(x => x.water && x.water.color != Color.white);
                    }
                    Check(!stirred && eels.clock == clock && p.Hp == p.maxHp,
                        $"{name}: the lock open, a whole cycle ({TrapEels.Cycle:0.0} s) in the water: the eels stay calm (stirred {stirred}, " +
                        $"the clock {clock:0.00} → {eels.clock:0.00}), no shock ({p.Hp}/{p.maxHp})");
                    break;
                }
                case TrapWind wind:
                {
                    var g = wind.grates[0];
                    var mouth = wind.Mouth(0, 0);
                    yield return Stand(p, mouth.x, mouth.y, 3);
                    bool lifted = p.State == PlayerState.Air || p.Body.height > .01f;
                    yield return Stand(p, wind.X((g.u0 + g.u1) / 2f), 3f);
                    bool stirred = false;
                    for (float from = Time.realtimeSinceStartup; Time.realtimeSinceStartup - from < 2f * ChestTraps.BurnEvery + .1f;)
                    {
                        yield return null;
                        stirred |= wind.grates.Any(x => x.art && x.art.color != Color.white ||
                                                        x.fans.Any(f => f.art && f.art.sprite && f.art.sprite.name != "room-c4-wind-duct"));
                    }
                    Check(!lifted && !stirred && p.Hp == p.maxHp && wind.OnGrate(g, p.X),
                        $"{name}: the lock open: the fan lifts no one (lifted {lifted}), the fans and the grate stand still (stirred {stirred}), " +
                        $"the grate cool underfoot for {2f * ChestTraps.BurnEvery + .1f:0.0} s ({p.Hp}/{p.maxHp})");
                    break;
                }
                case TrapTurntable table:
                {
                    var d = table.disks[0];
                    float clock = table.clock, angle = d.top ? d.top.localEulerAngles.z : 0f;
                    var start = TrapTurntable.Spot(d, 1.2f, 0f);
                    yield return Stand(p, start.x, start.y, 1);
                    yield return new WaitForSecondsRealtime(.5f);
                    float moved = new Vector2(p.X - start.x, p.Depth - start.y).magnitude;
                    float turned = d.top ? Mathf.DeltaAngle(angle, d.top.localEulerAngles.z) : 99f;
                    Check(table.clock == clock && Mathf.Abs(turned) < .01f && moved < .01f,
                        $"{name}: the lock open: the platform stopped (turned {turned:0.00}° in .5 s), a hero on it stays put (moved {moved:0.000})");
                    // the fence dead: in through it anywhere
                    float a = 72f * Mathf.Deg2Rad;
                    var outside = TrapTurntable.Spot(d, TrapTurntable.Radius + .35f, a);
                    var inside = TrapTurntable.Spot(d, TrapTurntable.Radius - .45f, a);
                    yield return Stand(p, outside.x, Mathf.Min(outside.y, DepthBody.MaxDepth));
                    yield return Stand(p, inside.x, inside.y);
                    yield return new WaitForSecondsRealtime(.3f);
                    bool dead = d.bulbs.All(b => !b || b.color == TrapTurntable.BulbOff) && d.posts.Count > 0 && d.posts.All(x => !x || x.color == TrapTurntable.PostOff);
                    Check(dead && p.Hp == p.maxHp && TrapTurntable.On(d, p.X, p.Depth),
                        $"{name}: the fence dead (posts and bulbs dimmed: {dead}): in through it, no zap ({p.Hp}/{p.maxHp}), on the platform {TrapTurntable.On(d, p.X, p.Depth)}");
                    break;
                }
            }
            yield return Stand(p, trap.X(0f), Safe);
            p.Heal();
        }

        static bool Drawing(Component under, string sprite) =>
            under.GetComponentsInChildren<SpriteRenderer>().Any(r => r && r.enabled && r.sprite && r.sprite.name == sprite);

        IEnumerator LasersCheck(ChestRoom room, TrapLasers lasers, PlayerController p)
        {
            const string name = "激光走廊";
            Check(!lasers.Lit && !room.Solved && lasers.beam.Count > 0, $"{name}: the light misses the receiver at first");
            int hit = HitOf(p, ChestTraps.Hit);
            // standing in the light: a burn, thrown out of it
            var first = lasers.beam[0];
            yield return Stand(p, lasers.X((first.a.x + first.b.x) / 2f), first.a.y);
            Check(p.Hp == p.maxHp - hit && p.State == PlayerState.Air, $"{name}: standing in the light: -{p.maxHp - p.Hp} (want -{hit}), thrown out ({p.State})");
            yield return Landed(p);
            Check(!lasers.InBeam(p.X, p.Depth, out _), $"{name}: lands out of the light (depth {p.Depth:0.00}, the lane {first.a.y})");
            p.Heal();
            // E by a mirror turns it; the fewest turns light the receiver
            var answer = TrapLasers.Answer(lasers.from, lasers.to, lasers.turns, out int presses);
            Check(answer != null && presses >= 1, $"{name}: a way to light it ({presses} presses)");
            if (answer == null) yield break;
            bool firstTurn = true;
            for (int i = 0; i < TrapLasers.Mirrors && !room.Solved; i++)
                while (lasers.turns[i] != answer[i] && !room.Solved)
                {
                    var m = TrapLasers.MirrorAt(i);
                    int was = lasers.turns[i];
                    bool turned = PressAt(p, new Vector2(lasers.X(m.x) + .8f, m.y + .55f), out string said);
                    if (firstTurn) Check(said == "E 转镜子" && turned && lasers.turns[i] == ((was + 1) & 3), $"{name}: by a mirror it says 「{said}」, E turns it ({was} → {lasers.turns[i]})");
                    firstTurn = false;
                    if (!turned) break;
                    yield return null;
                }
            yield return new WaitForSecondsRealtime(.4f);
            Check(lasers.Lit && p.Hp == p.maxHp, $"{name}: the light reaches the receiver (beside the mirrors, out of the light: {p.Hp}/{p.maxHp})");
            Check(!RoomProp.At(new Vector2(lasers.X(TrapLasers.ColA) + .8f, TrapLasers.Lanes[0] + .55f), p, out _), $"{name}: no mirror to turn once the lock is open");
            // the laser goes out a moment later: the light harms no one
            yield return new WaitForSecondsRealtime(TrapLasers.OffAfter + .2f);
            var last = lasers.beam[lasers.beam.Count - 1];
            yield return Stand(p, lasers.X(last.a.x + (last.b.x - last.a.x) * .5f), last.a.y + (last.b.y - last.a.y) * .5f, 3);
            Check(!lasers.On && p.Hp == p.maxHp, $"{name}: the laser out {TrapLasers.OffAfter} s after; its old path harms no one ({p.Hp}/{p.maxHp})");
        }
    }
}
#endif
