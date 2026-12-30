#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    /// 首领宝箱 (the lead, 12-29), solo, in a chapter's boss room that is still to be fought; co-op is LanPlaytest's bosschest scenario.
    /// - do bosschestcheck: the clock and the counting, the order things come down in, what a hero gets, and a run left and
    ///   continued three times: nothing comes twice, nothing opened or taken is there again; a scene told there (2-6, 3-4) comes before all of it, read through, or with k=skip skipped. Lines start [BossChest], then STATUS.
    /// - do bosschestfilm k=<dir>: 1080p: the boss falls, the orange chest, the crates brought along, the ladder; the player opens them. The bot fights the boss's last twelfth.
    internal sealed class BossChestCheck : MonoBehaviour
    {
        static BossChestCheck running;
        int pass, fail;
        bool skip;
        readonly StringBuilder fails = new();

        internal static bool Start(LevelDirector level, string film, bool skip = false)
        {
            if (running || !level || !level.CampaignMode || LanSession.Active || !level.Player || level.Cleared || level.Node.kind != NodeKind.Boss || level.Node.chapter == null) return false;
            var go = new GameObject("boss chest check");
            DontDestroyOnLoad(go);
            running = go.AddComponent<BossChestCheck>();
            running.skip = skip;
            running.StartCoroutine(film == null ? running.Play() : running.Film(level, film));
            return true;
        }

        void OnDestroy() { LevelDirector.BringForChecks = -1; LevelDirector.ColoursForChecks = null; }

        void Check(bool ok, string what)
        {
            if (ok) pass++; else { fail++; fails.Append(" · ").Append(what); }
            Debug.Log($"[BossChest] {(ok ? "PASS" : "FAIL")} {what}");
        }

        static LevelDirector Level => FindFirstObjectByType<LevelDirector>();
        /// The way out is there: the ladder, or (chapter 6) the door, open once everything is down.
        static bool WayOut(LevelDirector d) => d.LeavesByLadder ? d.WayUpHanging : d.Cleared && !d.SpoilsComing;
        static CampaignState S => CampaignState.Current;

        static IEnumerator WaitFor(System.Func<bool> ready, float seconds)
        {
            for (float t = 0f; !ready() && t < seconds; t += Time.unscaledDeltaTime) yield return null;
        }

        static IEnumerator Press(TestDevices devices, Key key)
        {
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState(key)); yield return null; yield return null;
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState()); yield return null; yield return null;
        }

        IEnumerator Win()
        {
            for (float t = 0f; Level && !Level.Cleared && t < 40f; t += .3f) { DevMode.KillAll(); yield return new WaitForSeconds(.3f); }
        }

        /// 继续游戏 after leaving here.
        IEnumerator LeaveAndContinue()
        {
            CampaignState.ContinueSolo();
            var before = Level;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            yield return WaitFor(() => Level && Level != before && Level.Player && Level.Node.kind == NodeKind.Boss, 20f);
            yield return new WaitForSeconds(2f);
        }

        static string Floor(LevelDirector d) => d.GearFloor ? $"{d.GearFloor.CratesLeft} shut, {d.GearFloor.PiecesLeft} lying" : "0 shut, 0 lying";

        IEnumerator Play()
        {
            Dev.SetGod(true);
            var d = Level;
            using var devices = new TestDevices("boss chest check");
            var r = S.Performance;
            Check(r.rooms is >= 2 and <= 12 && LevelDirector.FastSeconds(r) > 200f, $"chapter {r.chapter}: {r.rooms} rooms to the boss, fast within {LevelDirector.FastSeconds(r):0} s, {LevelDirector.BlowsAllowed(r):0} blows forgiven");
            yield return new WaitForSeconds(2.5f);
            float before = r.seconds; yield return new WaitForSeconds(1f);
            Check(r.seconds - before is > .8f and < 1.3f, $"the clock runs in the fight ({r.seconds - before:0.00} s in one)");
            int blows = r.blows[0];
            CombatEvents.RaiseHurt(d.Player, null, 5, false); CombatEvents.RaiseHurt(d.Player, null, 5, true);
            Check(r.blows[0] == blows + 1, "a blow counts, a status tick does not");
            float at = r.seconds;
            S.Save();
            yield return LeaveAndContinue();
            d = Level; r = S.Performance;
            Check(!d.Cleared && r.seconds >= at && r.blows[0] == blows + 1, $"left in the fight and continued: {at:0.0} s then, {r.seconds:0.0} s now, blows kept");

            LevelDirector.ColoursForChecks = new[] { 3, 3, 3, 3 }; LevelDirector.BringForChecks = 1;
            var most = LevelDirector.Unfought(S, -1);
            Check(most.Count > 0 && most.All(x => S.MazeCode(x.cell) is "战" or "宝") && most.Zip(most.Skip(1), (a, b) => a.colour >= b.colour).All(x => x), $"{most.Count} rooms nobody fought, best first: {string.Join(" ", most.Select(x => x.cell + x.room + x.colour))}");
            Vector2 fell = default;
            var boss = d.CampaignBoss;
            yield return new WaitForSeconds(1f);
            if (boss) fell = new Vector2(boss.X, boss.Depth);
            yield return Win();
            float won = Time.time, chest = -1f, bossDown = -1f, crates = -1f, ladder = -1f;
            bool early = false; Vector2 landed = default;
            float told = won;   // the scene over: from there on it must not take long
            while (Time.time < told + 40f && Time.time < won + 300f && ladder < 0f)
            {
                var f = d.GearFloor;
                if (d.Story && d.Story.Showing) { told = Time.time; if (skip && d.Story.Skippable) d.Story.SkipScene(); else yield return Press(devices, Key.Enter); }
                if (chest < 0f && f && f.BossChestOf(-1, out _, out landed)) { chest = Time.time; if (d.Story && d.Story.Showing) early = true; }
                if (bossDown < 0f && f && f.CrateDown) bossDown = Time.time;
                if (crates < 0f && f && f.CratesLeft > 1) crates = Time.time;
                if (WayOut(d)) { ladder = Time.time; if (f && f.CrateFalling) early = true; }
                yield return null;
            }
            int want = 1 + Mathf.Min(3, most.Count);
            Check(chest > 0 && bossDown > chest && crates > bossDown && ladder > crates && !early,
                $"in order: won, scene over {told - won:0.0} s, chest {chest - won:0.0} s, down {bossDown - won:0.0}, crates {crates - won:0.0}, ladder {ladder - won:0.0}");
            Check(Vector2.Distance(landed, fell) < 3.6f, $"the chest stands where the boss fell: {fell} / {landed}");
            var field = d.GearFloor;
            Check(field.TestCratesOver() == null, "each stands clear" + field.TestCratesOver());
            Check(field.CratesLeft == want && field.BossChestOf(-1, out int colour, out _) && colour == 3, $"{field.CratesLeft} crates of {want}, the chest orange");

            yield return LeaveAndContinue();
            d = Level;
            Check(d.Cleared && d.GearFloor && d.GearFloor.CratesLeft == want, "left with all of them shut and continued: " + Floor(d));
            yield return WaitFor(() => WayOut(d), 8f);
            Check(WayOut(d) && d.GearFloor.CratesLeft == want, "the ladder hangs again, nothing more came down: " + Floor(d));

            d.GearFloor.BossChestOf(-1, out _, out var spot);
            var p = d.Player; int funds = p.Gear.given.Count(x => x.StartsWith("boss:"));
            p.Teleport(spot.x - 1.5f, spot.y, 1f); yield return null; yield return null;
            yield return Press(devices, Key.F);
            yield return new WaitForSeconds(2.2f);
            int lying = d.GearFloor.PiecesLeft;
            Check(d.GearFloor.CratesLeft == want - 1 && lying >= 2, $"F opens it: {Floor(d)}; the boss's own piece given {funds} time(s)");
            yield return LeaveAndContinue();
            d = Level;
            Check(d.GearFloor && d.GearFloor.CratesLeft == want - 1 && d.GearFloor.PiecesLeft == lying, "left with it open and continued: " + Floor(d));
            p = d.Player;
            int had = p.Gear.worn.Count + p.Gear.pack.Count;
            if (d.GearFloor.Spots.Any())
            {
                var one = d.GearFloor.Spots.First().at;
                p.Teleport(one.x, one.y, 1f); yield return null; yield return null;
                yield return Press(devices, Key.E);
                yield return new WaitForSeconds(.5f);
            }
            int have = p.Gear.worn.Count + p.Gear.pack.Count;
            Check(have == had + 1 && d.GearFloor.PiecesLeft == lying - 1, $"E takes a piece: {had} then {have}, {Floor(d)}");
            yield return LeaveAndContinue();
            d = Level;
            Check(d.Player.Gear.worn.Count + d.Player.Gear.pack.Count == have && d.GearFloor.PiecesLeft == lying - 1 && d.GearFloor.CratesLeft == want - 1, "left and continued with it: " + Floor(d));
            yield return WaitFor(() => WayOut(d), 8f);
            float a0 = S.Performance.seconds; yield return new WaitForSeconds(.6f);
            Check(WayOut(d) && S.Performance.seconds == a0, "the clock stands once the boss is down");
            Debug.Log($"[BossChest] STATUS {(fail == 0 ? "OK" : "FAILED")} {pass} passed, {fail} failed{fails}");
            Destroy(gameObject);
        }

        IEnumerator Film(LevelDirector level, string dir)
        {
            Dev.SetGod(false);
            var film = WindupFilm.Begin(dir, 1920, 1080);
            var hero = level.Player;
            using var devices = new TestDevices("boss chest film");
            // the last part of the fight, the statistics bot playing; nothing is set: a fast chapter with few blows earns what comes
            var boss = level.CampaignBoss;
            bool keys = hero.keyboardEnabled; hero.keyboardEnabled = false;
            var bot = new CampaignBot(hero);
            if (boss) boss.hp = Mathf.Max(1, boss.maxHp / 12);
            for (float t = 0f; boss && boss.Alive && t < 60f; t += Time.deltaTime) { bot.Tick(); if (hero.Hp < hero.maxHp * .6f) hero.Heal(); yield return null; }
            bot.Release(); hero.keyboardEnabled = keys;
            yield return Win();
            float won = Time.time;
            IEnumerator Walk(System.Func<Vector2> to, float reach)
            {
                for (float t = 0f; t < 8f; t += Time.deltaTime)
                {
                    var at = to(); var keys = new KeyboardState();
                    float dx = at.x - hero.X, dd = at.y - hero.Depth;
                    if (Mathf.Abs(dx) <= reach && Mathf.Abs(dd) <= .35f) break;
                    if (Mathf.Abs(dx) > reach) keys.Set(dx > 0 ? Key.D : Key.A, true);
                    if (Mathf.Abs(dd) > .3f) keys.Set(dd > 0 ? Key.W : Key.S, true);
                    InputSystem.QueueStateEvent(devices.kb, keys);
                    yield return null;
                }
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState()); yield return null; yield return null;
            }
            while (!WayOut(level) && Time.time < won + 40f) { if (level.Story && level.Story.Showing) yield return Press(devices, Key.Enter); yield return null; }
            yield return new WaitForSeconds(.4f);
            var field = level.GearFloor;
            for (int k = 0; k < 4 && field && field.Next() is { } next && field.CratesLeft > 0; k++)
            {
                yield return Walk(() => next, 1.2f);
                yield return Press(devices, Key.F);
                yield return new WaitForSeconds(k == 0 ? 2.4f : 1.3f);
            }
            if (level.LeavesByLadder) yield return Walk(() => level.WayUpAt.Value, .5f);
            yield return Press(devices, Key.E);
            yield return new WaitForSeconds(1.6f);
            film.End();
            Debug.Log("[BossChest] film done");
            Destroy(gameObject);
        }
    }
}
#endif
