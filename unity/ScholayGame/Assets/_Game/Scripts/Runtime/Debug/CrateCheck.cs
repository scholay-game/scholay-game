#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    /// 空投箱的开法 (主创 12-22), in a solo maze run; co-op is LanPlaytest's gear scenario.
    /// - do cratecheck: walking up opens nothing; F, a K swing and a bullet open the hero's own; nothing opens another seat's;
    ///   an enemy's blow and a status tick open none; a crate left closed is there, closed, on the next visit with the same
    ///   things in it. Lines start [CrateCheck], then STATUS.
    /// - do cratefilm k=<dir>: ten seconds at 1920×1080: beside its own crate (closed), F, at another's (F and K: closed), K at its own.
    internal sealed class CrateCheck : MonoBehaviour
    {
        static CrateCheck running;
        int pass, fail;
        readonly StringBuilder fails = new();

        static bool Can(LevelDirector level) => !running && level && level.CampaignMode && !LanSession.Active && CampaignState.Current.UsesMaze && level.Player && level.Player.Gear != null;

        static CrateCheck Make()
        {
            var go = new GameObject("crate check");
            DontDestroyOnLoad(go);
            return running = go.AddComponent<CrateCheck>();
        }

        internal static bool Start(LevelDirector level)
        {
            if (!Can(level)) return false;
            var c = Make();
            c.StartCoroutine(c.Play());
            return true;
        }

        internal static bool Film(LevelDirector level, string dir)
        {
            if (!Can(level) || string.IsNullOrEmpty(dir)) return false;
            var c = Make();
            c.StartCoroutine(c.Roll(level, dir));
            return true;
        }

        void Check(bool ok, string what)
        {
            if (ok) pass++; else { fail++; fails.Append(" · ").Append(what); }
            Debug.Log($"[CrateCheck] {(ok ? "PASS" : "FAIL")} {what}");
        }

        static LevelDirector Level => FindFirstObjectByType<LevelDirector>();
        static GearOwned Piece(string hero, string q) =>
            new(DesignData.Current.gear.items.First(i => i.tier == q && i.type != "affix" && GameSprites.Get(i.icon) && GearBag.Fits(i, hero)), "检查");

        static IEnumerator WaitFor(System.Func<bool> ready, float seconds)
        {
            for (float t = 0f; !ready() && t < seconds; t += Time.unscaledDeltaTime) yield return null;
        }

        static IEnumerator Press(TestDevices devices, Key key, float hold = 0f)
        {
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState(key));
            yield return null; yield return null;
            for (float t = 0f; t < hold; t += Time.deltaTime) { InputSystem.QueueStateEvent(devices.kb, new KeyboardState(key)); yield return null; }
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            yield return null; yield return null;
        }

        static IEnumerator Clear()
        {
            for (float t = 0f; Level && !Level.Cleared && t < 40f; t += .3f)
            {
                foreach (var e in Enemy.All.ToArray())
                    if (e && e.Alive)
                        DamageSystem.Deal(new DamagePacket { attacker = Level.Player, owner = Level.Player, min = 99999, max = 99999, noCrit = true,
                            reaction = new HitInfo { tick = true } }, e);
                yield return new WaitForSecondsRealtime(.3f);
            }
        }

        IEnumerator Reload()
        {
            var s = CampaignState.Current;
            string cell = s.mazeCell;
            Level.KeepFloorGear(s);   // as when he walks out (LevelDirector.TickMazeExit)
            if (!s.mazeCleared.Contains(cell)) s.mazeCleared.Add(cell);
            s.mazeEnteredBy = -1;
            s.Save();
            var before = Level;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            yield return WaitFor(() => Level && Level != before && Level.Player && Level.Node.cell == cell, 20f);
            yield return new WaitForSecondsRealtime(3.5f);
        }

        static Enemy Target(float x) => Enemy.AttackTargets.Find(e => e && e.LetsPast && Mathf.Abs(e.X - x) < .1f);

        IEnumerator Play()
        {
            bool god = Dev.God, pack = GearField.WalkOverTakes;
            Dev.SetGod(true);
            GearField.WalkOverTakes = false;
            using var devices = new TestDevices("crate check");
            var level = Level; var p = level.Player;
            yield return Clear();
            Check(level.Cleared, "the room is clear");
            yield return new WaitForSeconds(PlanePass.Lead + 3f);
            if (level.GearFloor) Destroy(level.GearFloor.gameObject);
            yield return null; yield return null;
            var field = level.GearFloorNow();
            const float D = 2f;
            float X(int i) => LevelDirector.MidX - 5f + i * 5f;
            string id = p.Def.id;
            void Drop(int i, string q, int seat = -1) => field.DropCrate(1, new List<GearOwned> { Piece(id, q) }, 1, 0, X(i), D, id, seat, exact: true);
            p.Teleport(X(0) - 4f, D, 1f);

            // walking up
            Drop(0, "elite"); Drop(1, "epic", seat: 1);
            yield return new WaitForSeconds(PlanePass.Lead + 2f);
            p.Teleport(X(0) - .9f, D, 1f);
            yield return new WaitForSeconds(1.5f);
            Check(field.CratesLeft == 2 && field.CanOpen(p), $"beside its own crate for 1.5 s: closed, F offered ({field.CratesLeft} closed)");
            Check(level.ScopeTravels, "a closed crate does not hold the way out");
            var own = Target(X(0));
            Check(own && !Enemy.All.Contains(own), "the crate can be hit and is no enemy of the room");
            if (!own) { Done(god, pack); yield break; }
            var foeBlow = new HitInfo { damage = 500, type = HitType.Heavy, dirX = 1f, point = own.Center };
            DamageSystem.Deal(new DamagePacket { min = 500, max = 500, noCrit = true, reaction = foeBlow }, own);
            var tick = foeBlow; tick.tick = true;
            DamageSystem.Deal(new DamagePacket { attacker = p, owner = p, min = 500, max = 500, noCrit = true, reaction = tick }, own);
            yield return null; yield return null;
            Check(field.CratesLeft == 2, "nobody's blow and a status tick open nothing");
            yield return Press(devices, Key.F);
            Check(field.CratesLeft == 1 && field.PiecesLeft == 1, $"F opens it ({field.CratesLeft} closed, {field.PiecesLeft} on the floor)");
            yield return null;
            Check(!Target(X(0)), "nothing left to hit there");

            // another seat's
            p.Teleport(X(1) - .9f, D, 1f);
            yield return new WaitForSeconds(.4f);
            Check(!field.CanOpen(p), "at another's crate: no F");
            yield return Press(devices, Key.F);
            for (int i = 0; i < 3; i++) { yield return Press(devices, Key.K); yield return new WaitForSeconds(.45f); }
            yield return Press(devices, Key.J, .4f);
            yield return new WaitForSeconds(.5f);
            Check(field.CratesLeft == 1, "another's crate: F, three K and J leave it closed");

            // a swing, a bullet
            Drop(2, "elite");
            yield return new WaitForSeconds(PlanePass.Lead + 2f);
            p.Teleport(X(2) - 1.1f, D, 1f);
            yield return new WaitForSeconds(.4f);
            yield return Press(devices, Key.K);
            yield return WaitFor(() => field.CratesLeft == 1, 1.5f);
            Check(field.CratesLeft == 1, "a K swing opens its own");
            yield return new WaitForSeconds(1f);
            field.DropCrate(1, new List<GearOwned> { Piece(id, "epic") }, 1, 25, X(3), D, id, exact: true);
            yield return new WaitForSeconds(PlanePass.Lead + 2f);
            float from = 0f;
            foreach (float far in new[] { 3.4f, 2.4f, 1.5f })
            {
                if (field.CratesLeft == 1) break;
                p.Teleport(X(3) - far, D, 1f);
                from = far;
                yield return new WaitForSeconds(.6f);
                yield return Press(devices, Key.J, .1f);
                yield return WaitFor(() => field.CratesLeft == 1, 1.6f);
            }
            Check(field.CratesLeft == 1, $"{id}'s J opens its own, from {from:0.0} away");

            // left closed
            yield return new WaitForSeconds(4f);
            Drop(0, "elite");
            yield return new WaitForSeconds(PlanePass.Lead + 2f);
            var was = field.Lying.Select(o => o.item.id).OrderBy(x => x).ToList();
            int closed = field.CratesLeft;
            yield return Reload();
            level = Level; p = level.Player; field = level.GearFloor;
            Check(field && field.CratesLeft == closed && field.Lying.Select(o => o.item.id).OrderBy(x => x).SequenceEqual(was),
                $"back in the room: {(field ? field.CratesLeft : 0)} closed crates of {closed}, {(field ? field.PiecesLeft : 0)} pieces of {was.Count}");
            if (field)
            {
                p.Teleport(X(0) - .9f, D, 1f);
                yield return new WaitForSeconds(.6f);
                Check(field.CratesLeft == closed, "still closed beside it");
                yield return Press(devices, Key.F);
                Check(field.CratesLeft == closed - 1 && field.PiecesLeft == was.Count + 1, $"F opens the kept one, its piece is in it ({field.PiecesLeft} pieces)");
                yield return Reload();
                field = Level.GearFloor;
                Check(field && field.CratesLeft == closed - 1 && field.PiecesLeft == was.Count + 1, "the next visit has neither more nor fewer");
            }
            Done(god, pack);
        }

        void Done(bool god, bool walk)
        {
            Dev.SetGod(god);
            GearField.WalkOverTakes = walk;
            Debug.Log($"[CrateCheck] STATUS {(fail == 0 && pass > 0 ? "OK" : "FAILED")}: {pass} passed, {fail} failed{fails}");
            Destroy(gameObject);
        }

        // ---------------------------------------------------------------- the film
        bool filming;
        void Update()
        {   // the room's own waves stay out of the picture
            if (!filming) return;
            foreach (var e in Enemy.All)
            {
                if (!e) continue;
                foreach (var r in e.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true;
                if (e.Body.shadow) e.Body.shadow.GetComponent<Renderer>().forceRenderingOff = true;
            }
        }

        IEnumerator Roll(LevelDirector level, string dir)
        {
            Dev.SetGod(true);
            Enemy.AiPaused = true;
            filming = true;
            GearField.WalkOverTakes = false;
            level.DevShowRoomArt("c3a");
            var hero = level.Player;
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != hero) { if (other.Body.shadow) other.Body.shadow.gameObject.SetActive(false); other.gameObject.SetActive(false); }
            hero.Gear.Clear();
            if (level.GearFloor) Destroy(level.GearFloor.gameObject);
            yield return null; yield return null;
            var field = level.GearFloorNow();
            string id = hero.Def.id, mate = id == "gorilla" ? "giraffe" : "gorilla";
            hero.Teleport(12f, 2.4f, 1f);
            level.SnapCamera();
            yield return new WaitForSeconds(3f);
            field.DropCrate(1, new List<GearOwned> { Piece(id, "elite") }, 1, 0, 15f, 2.4f, id, exact: true);
            field.DropCrate(2, new List<GearOwned> { Piece(mate, "epic") }, 1, 0, 18.4f, 1.1f, mate, seat: 1, exact: true);
            field.DropCrate(3, new List<GearOwned> { Piece(id, "legend") }, 1, 0, 21.8f, 1.1f, id, exact: true);
            yield return new WaitForSeconds(PlanePass.Lead + 2f);
            var film = WindupFilm.Begin(dir, 1920, 1080);
            using (var devices = new TestDevices("crate film"))
            {
                IEnumerator Walk(float to, params Key[] keys)
                {
                    for (float t = 0f; t < 4f && hero.X < to; t += Time.deltaTime)
                    {
                        InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));
                        yield return null;
                    }
                    InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
                    yield return null;
                }
                yield return new WaitForSeconds(.3f);
                yield return Walk(14f, Key.D);
                yield return new WaitForSeconds(1.5f);
                yield return Press(devices, Key.F);
                yield return new WaitForSeconds(1.3f);
                while (hero.Depth > 1.15f)
                {
                    InputSystem.QueueStateEvent(devices.kb, new KeyboardState(Key.S));
                    yield return null;
                }
                yield return Walk(17.4f, Key.D);
                yield return new WaitForSeconds(.4f);
                yield return Press(devices, Key.F);
                yield return new WaitForSeconds(.4f);
                yield return Press(devices, Key.K);
                yield return new WaitForSeconds(.5f);
                yield return Press(devices, Key.K);
                yield return new WaitForSeconds(.7f);
                yield return Walk(20.6f, Key.D);
                yield return new WaitForSeconds(.3f);
                yield return Press(devices, Key.K);
                yield return new WaitForSeconds(1.5f);
            }
            film.End();
            Debug.Log($"[CrateFilm] done: {field.CratesLeft} closed (the other's), {field.PiecesLeft} pieces");
            Enemy.AiPaused = false;
            Destroy(gameObject);
        }
    }
}
#endif
