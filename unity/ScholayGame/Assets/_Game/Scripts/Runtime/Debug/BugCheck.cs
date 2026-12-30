#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 虫之蛹's own moves (Enemy.BugPupa.cs), one by one in the room the solo hero stands in: do bugcheck → [Bug] lines, the
    /// last one "[Bug] STATUS …". do bugmoves k=<dir> films each move in turn, do bugfilm k=<dir> a whole fight, the
    /// statistics bot playing and going round the boss when it can (WindupFilm's pictures and sound).
    internal sealed class BugCheck : MonoBehaviour
    {
        static BugCheck running;
        LevelDirector level;
        PlayerController p;
        Enemy boss;
        int passed, failed;

        internal static bool Start(LevelDirector level, string film, bool moves = false)
        {
            if (running || !level || !level.Player || LanSession.Active) return false;
            running = new GameObject("bug check").AddComponent<BugCheck>();
            running.level = level; running.p = level.Player;
            running.StartCoroutine(film == null ? running.Checks() : moves ? running.Moves(film) : running.Fight(film));
            return true;
        }

        void Check(bool ok, string what)
        {
            if (ok) passed++; else failed++;
            Debug.Log($"[Bug] {(ok ? "ok  " : "FAIL")} {what}");
        }

        static IEnumerator Until(Func<bool> done, float seconds)
        {
            for (float t = 0f; t < seconds && !done(); t += Time.deltaTime) yield return null;
        }

        BossMove Move(BossMoveKind kind) => Array.Find(boss.bossDef.moves, m => m.kind == kind);
        static int Left(string name) => FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Count(r => r.name == name);
        static int Lobs => FindObjectsByType<EnemyLob>(FindObjectsSortMode.None).Length;
        static float Mid => Enemy.LaneCentre(1);

        IEnumerator Fresh(float dx, float depth, float at = float.NaN)
        {
            level.ClearEnemies();
            yield return null;
            float x = float.IsNaN(at) ? (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f : at;
            p.Teleport(Mathf.Clamp(x + dx, LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX), depth, -Mathf.Sign(dx)); p.Heal();
            boss = level.SpawnBoss(x, Mid, "bugpupa");
            boss.maxHp = boss.hp = 1000000;
            Enemy.AiPaused = true;
            yield return null; yield return null;
            boss.FaceForCheck(Mathf.Sign(dx));
            yield return new WaitForSeconds(.3f);
        }

        void Alone()
        {
            p.ClearFollowers();
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != p) other.gameObject.SetActive(false);
        }

        /// A blow of so much, from in front of it or from behind. Returns what the body lost.
        int Blow(int damage, bool behind, bool heavy = false)
        {
            int was = boss.hp;
            boss.TakeHit(new HitInfo { damage = damage, type = heavy ? HitType.Heavy : HitType.Light, dirX = behind ? boss.Facing : -boss.Facing, point = boss.Center });
            return was - boss.hp;
        }
        int SacHp => Mathf.CeilToInt(boss.maxHp * Enemy.SacShare);

        IEnumerator Checks()
        {
            bool paused = Enemy.AiPaused, god = Dev.God, keys = p.keyboardEnabled;
            int maxHp = p.maxHp;
            Dev.SetGod(false);
            p.keyboardEnabled = false; p.maxHp = 1000000; p.Heal(); Alone();
            var view = (LayeredCharacterView)null;

            // ---- the sacs: from the front only the body, from behind a sac and half the body; never turned round by a hit
            yield return Fresh(-4f, Mid);
            view = boss.GetComponent<LayeredCharacterView>();
            float faced = boss.Facing;
            int front = Blow(1000, false); bool untouched = boss.SacLeft(2) > .999f;
            int back = Blow(1000, true); float left = boss.SacLeft(2);
            Check(front == 1000 && untouched && back == 500 && left < .999f && boss.Facing == faced && Left("Bug's sac") == 3,
                $"three sacs ({Left("Bug's sac")}); a blow of 1000 from the front: body {front}, from behind: body {back}, the sac {left:0.000}; still faces the same way");

            // ---- it turns to a hero behind it a moment late, not in the middle of a move
            Enemy.AiPaused = false; boss.HoldAttacks(9f);
            p.Teleport(boss.X + 3f, Mid, -1f);
            float from = Time.time; yield return Until(() => boss.Facing > 0f, 2f);
            float late = Time.time - from;
            boss.BeginBossMove(Move(BossMoveKind.Acid)); yield return null;
            p.Teleport(boss.X - 3f, Mid, 1f);
            yield return new WaitForSeconds(.7f);
            bool held = boss.Facing > 0f;
            Check(Mathf.Abs(late - Enemy.TurnDelay) < .1f && held, $"turns to a hero behind it after {late:0.00} s; in the middle of 酸液 it does not ({held})");
            Enemy.AiPaused = true;

            // ---- 酸液: two to five circles, a glob for each, who stands still is hit, who walks out is not
            foreach (bool stays in new[] { true, false })
            {
                yield return Fresh(-5f, Mid);
                int hits = p.HitsTaken, most = 0, lobs = 0;
                boss.BeginBossMove(Move(BossMoveKind.Acid));
                yield return null;
                most = Hazard.All.Count(h => h && h.Owner == boss);
                if (!stays) { p.autoMove = Vector2.left; }
                for (float t = 0f; t < 2.6f; t += Time.deltaTime) { lobs = Mathf.Max(lobs, Lobs); yield return null; }
                p.autoMove = Vector2.zero;
                int got = p.HitsTaken - hits;
                Check(most is >= 2 and <= 5 && lobs > 0 && (stays ? got > 0 : got == 0) && Lobs == 0 && Hazard.All.Count == 0,
                    $"酸液, the hero {(stays ? "stands still" : "walks off")}: {most} circles, globs in the air ({lobs}), {got} hits, nothing left");
            }

            // ---- 孵化: two grubs; hit the sac first and nothing comes
            foreach (bool stopped in new[] { false, true })
            {
                yield return Fresh(-5f, Mid);
                boss.BeginBossMove(Move(BossMoveKind.Hatch));
                yield return new WaitForSeconds(.6f);
                int which = boss.Hatching;
                if (stopped) Blow(Mathf.CeilToInt(SacHp * (Enemy.HatchBreak + .02f)), true);
                yield return new WaitForSeconds(1.6f);
                Check(which >= 0 && boss.Brood == (stopped ? 0 : 2) && boss.Hatching < 0, $"孵化 from sac {which}{(stopped ? ", hit first" : "")}: {boss.Brood} grubs");
                if (stopped) continue;
                var grub = Enemy.All.First(e => e.clipPrefix == "grub");
                Enemy.AiPaused = false; boss.HoldAttacks(20f);
                p.Teleport(grub.X - 1.5f, grub.Depth, 1f);
                int hits = p.HitsTaken; yield return Until(() => p.HitsTaken > hits, 6f);
                Check(p.HitsTaken > hits && grub.maxHp < boss.maxHp && grub.bounty == 0, $"a grub bites ({grub.maxHp} health, {grub.attackDamage} a bite)");
                Enemy.AiPaused = true;
            }

            // ---- 背对挡板: turns to the hero, the front is halved, the back is not guarded
            yield return Fresh(-4f, Mid);
            boss.FaceForCheck(1f);
            boss.BeginBossMove(Move(BossMoveKind.Guard));
            yield return Until(() => boss.Guarding, 2f);
            yield return new WaitForSeconds(.3f);
            front = Blow(1000, false); left = boss.SacLeft(2); Blow(1000, true);
            bool open = boss.SacLeft(2) < left; from = Time.time;
            Check(boss.Facing < 0f && front == 500 && open && view.clip, $"背对挡板: turned to the hero ({boss.Facing:0}), a blow of 1000 from the front takes {front}, from behind the sac is open ({open})");
            yield return Until(() => !boss.Guarding, 3f);
            Check(Blow(1000, false) == 1000, $"  and drops its guard after {Time.time - from + .3f:0.0} s");

            // ---- 翻滚: over whoever is on its line; off the line, or as a feint, nothing
            foreach (string way in new[] { "on its line", "off its line", "feint" })
            {
                yield return Fresh(-4f, Mid);
                int hits = p.HitsTaken; float x = boss.X;
                boss.BeginBossMove(Move(BossMoveKind.Roll)); boss.RollIsFeint = way == "feint";
                yield return new WaitForSeconds(.5f);
                if (way == "off its line") p.Teleport(p.X, Enemy.LaneCentre(0), 1f);
                yield return Until(() => boss.State == EnemyState.Chase, 4f);
                float gone = x - boss.X; int got = p.HitsTaken - hits;
                Check(way == "feint" ? got == 0 && gone < .6f : gone > 7f && (way == "on its line" ? got == 1 : got == 0), $"翻滚, {way}: rolls {gone:0.0}, {got} hits");
            }

            // ---- 爬墙酸雨: up the wall at the end of the room, one whole line
            yield return Fresh(-6f, Mid, LevelDirector.PlayerMaxX - 5f);
            {
                int hits = p.HitsTaken; float top = 0f; var lines = new HashSet<int>(); int circles = 0; var seen = new HashSet<Hazard>();
                boss.BeginBossMove(Move(BossMoveKind.Climb));
                yield return null;
                for (float t = 0f; t < 6f && boss.State != EnemyState.Chase; t += Time.deltaTime)
                {
                    top = Mathf.Max(top, boss.Height);
                    foreach (var h in Hazard.All) if (h && seen.Add(h)) { circles++; lines.Add(Enemy.LaneOf(h.Depth)); }
                    yield return null;
                }
                Check(top > .7f && circles >= 6 && lines.Count == 1 && lines.Contains(1) && p.HitsTaken > hits && boss.Height < .01f,
                    $"爬墙酸雨: {top:0.0} up the wall, {circles} circles on {lines.Count} line (the hero's), {p.HitsTaken - hits} hits on one who stays, down again");
            }

            // ---- 虫潮: the first broken sac brings it on, once; nothing hurts it; the grubs come from both sides, over a jump
            yield return Fresh(-4f, Mid);
            Enemy.AiPaused = false; boss.HoldAttacks(30f);
            Blow(SacHp + 1, true);
            yield return Until(() => boss.InShell, 2f);
            {
                int hp = boss.hp, most = 0, sides = 0, hits = p.HitsTaken; Blow(5000, true); Blow(5000, false);
                bool safe = boss.hp == hp; from = Time.time;
                p.Teleport(p.X, Enemy.LaneCentre(0), 1f);
                for (float t = 0f; t < 7f && boss.InShell; t += Time.deltaTime)
                {
                    most = Mathf.Max(most, boss.RunnersNow);
                    foreach (var g in GameObject.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)) if (g.name == "Bug's grub") sides |= g.transform.localScale.x > 0f ? 1 : 2;
                    yield return null;
                }
                Check(boss.SacsWhole == 2 && safe && most >= 3 && sides == 3 && Time.time - from is > 4f and < 5.2f && p.HitsTaken > hits,
                    $"虫潮 after the first sac: {Time.time - from:0.0} s in its shell, unhurt ({safe}), up to {most} grubs at once, from both sides ({sides == 3}), {p.HitsTaken - hits} hits on one who stands still");
                yield return new WaitForSeconds(4.5f);
                Check(!boss.InShell && boss.SwarmsDone == 1 && boss.RunnersNow == 0 && Left("Bug's grub") == 0, "  only once, and the grubs are gone");
            }

            // ---- the second brings another, the third turns it over: open for three seconds, then the kicks and the ring
            boss.HoldAttacks(30f);
            Blow(SacHp + 1, true);
            yield return Until(() => boss.InShell, 2f); bool again = boss.InShell;
            yield return Until(() => !boss.InShell, 7f);
            yield return Until(() => boss.State == EnemyState.Chase, 2f);
            boss.HoldAttacks(30f);   // the swarm's end set a new wait
            yield return new WaitForSeconds(4.5f);
            boss.HoldAttacks(30f);
            float bite = boss.Stats.Get(Stat.DamageTaken);
            p.Teleport(boss.X - 1.2f, boss.Depth, 1f);
            for (int i = 0; i < 40 && boss.SacsWhole > 0; i++) Blow(SacHp / 10, true);
            from = Time.time; int hitsAtFlip = p.HitsTaken;
            yield return new WaitForSeconds(1f);
            float taken = boss.Stats.Get(Stat.DamageTaken); int hitsBefore = p.HitsTaken; string clip = view.clip ? view.clip.id : "none";
            view = boss.GetComponent<LayeredCharacterView>(); clip = view.clip.id;
            Check(again && boss.Flipped && boss.SwarmsDone == 2 && bite < 1.01f && Mathf.Abs(taken - Enemy.OpeningTaken) < .01f && clip == "bugpupa-flip" && Blow(1000, true) == 1000,
                $"虫潮 again after the second ({again}); the third sac turns it over ({clip}), takes ×{taken:0.00}, no third swarm");
            int ring = 0, had = p.HitsTaken; var when = new List<float>();
            for (float t = 0f; t < 5f && boss.Flipped; t += Time.deltaTime)
            {
                if (p.HitsTaken > had) { had = p.HitsTaken; when.Add(Time.time - from); }
                ring = Mathf.Max(ring, Hazard.All.Count(h => h && h.Owner == boss));
                yield return null;
            }
            Check(hitsBefore == hitsAtFlip && when.Count > 0 && when[0] > Enemy.KickFrom - .05f && ring == 6 && Time.time - from is > 4f and < 5f,
                $"  one who stays beside it is hit only by the last kicks (at {string.Join(", ", when.Select(w => w.ToString("0.00")))} s), {ring} splashes round it, up again after {Time.time - from:0.0} s");
            yield return new WaitForSeconds(.4f);
            Check(Mathf.Abs(boss.Stats.Get(Stat.DamageTaken) - 1f) < .01f && Blow(1000, true) == 1000 && boss.SacsWhole == 0, "  and takes what is dealt again, from behind too");
            Enemy.AiPaused = false; boss.HoldAttacks(0f);
            var after = new HashSet<string>(); for (float t = 0f; t < 14f; t += Time.deltaTime) { if (boss.State == EnemyState.Windup) after.Add(boss.LastBossMove); yield return null; }
            Check(after.Count >= 2 && !after.Contains("Hatch") && !after.Contains("Guard") && !after.Contains("Swarm"), $"  afterwards: {string.Join(", ", after)}");

            // ---- beaten with everything out
            yield return Fresh(-5f, Mid);
            boss.BeginBossMove(Move(BossMoveKind.Hatch));
            yield return new WaitForSeconds(2f);
            boss.BeginBossMove(Move(BossMoveKind.Swarm));
            yield return new WaitForSeconds(2.2f);
            int out1 = boss.RunnersNow, brood = Enemy.All.Count(e => e.clipPrefix == "grub");
            yield return Until(() => !boss.InShell, 6f);
            boss.hp = 1; Blow(9999, false);
            yield return new WaitForSeconds(2f);
            Check(out1 > 0 && brood == 2 && Left("Bug's sac") + Left("Bug's grub") == 0 && Hazard.All.Count == 0 && !Enemy.All.Any(e => e && e.Living),
                $"beaten: {Left("Bug's sac")} sacs, {Left("Bug's grub")} runners, {Hazard.All.Count} circles left, its {brood} grubs died with it");

            level.ClearEnemies();
            p.maxHp = maxHp; p.Heal(); p.keyboardEnabled = keys;
            Enemy.AiPaused = paused; Dev.SetGod(god);
            Debug.Log($"[Bug] STATUS {(failed == 0 ? "OK" : "FAILED")} {passed} passed, {failed} failed");
            Destroy(gameObject);
        }

        void Walk(float x, float depth)
        {
            float dx = x - p.X, dd = depth - p.Depth;
            p.autoMove = new Vector2(Mathf.Abs(dx) < .15f ? 0f : Mathf.Sign(dx), Mathf.Abs(dd) < .1f ? 0f : Mathf.Sign(dd));
        }

        /// Its moves one after another, the hero dodging some of them, for a film.
        IEnumerator Moves(string dir)
        {
            bool paused = Enemy.AiPaused, god = Dev.God, keys = p.keyboardEnabled; int maxHp = p.maxHp;
            Dev.SetGod(false); p.keyboardEnabled = false; p.maxHp = 1000000; p.Heal(); Alone();
            yield return Fresh(-5f, Mid);
            level.SnapCamera();
            yield return new WaitForSeconds(.6f);
            var film = WindupFilm.Begin(dir, 1920, 1080);
            if (!film) { Destroy(gameObject); yield break; }
            float start = Time.time;
            void Say(string name) { Alone(); Debug.Log($"[Bug] film {Time.time - start:0.00} s {name}"); }
            IEnumerator Over(float seconds = 8f) { yield return null; yield return Until(() => boss.State is EnemyState.Chase, seconds); p.autoMove = Vector2.zero; }
            // the hero hits it from where it stands, a blow every so often
            IEnumerator Beat(float seconds, bool behind, int damage, Func<bool> stop = null)
            {
                float next = 0f;
                for (float t = 0f; t < seconds && (stop == null || !stop()); t += Time.deltaTime)
                {
                    if (t >= next) { next += .34f; p.autoFirePress = true; Blow(damage, behind); }
                    yield return null;
                }
            }

            Say("酸液，走出圈");
            boss.BeginBossMove(Move(BossMoveKind.Acid));
            yield return new WaitForSeconds(.45f); p.autoMove = Vector2.left;
            yield return new WaitForSeconds(.8f); p.autoMove = Vector2.zero;
            yield return Over(); yield return new WaitForSeconds(.8f);
            Say("翻滚，换线躲开");
            p.Teleport(boss.X - 5f, Mid, 1f);
            boss.BeginBossMove(Move(BossMoveKind.Roll)); boss.RollIsFeint = false;
            yield return new WaitForSeconds(.45f); p.autoMove = Vector2.down;
            yield return new WaitForSeconds(.55f); p.autoMove = Vector2.zero;
            yield return Over(); yield return new WaitForSeconds(.5f);
            Say("翻滚，只歪不滚（假动作）");
            boss.BeginBossMove(Move(BossMoveKind.Roll)); boss.RollIsFeint = true;
            yield return Over(); yield return new WaitForSeconds(.5f);
            Say("背对挡板，正面减半，绕到背后打囊");
            p.Teleport(boss.X - 3f, boss.Depth, 1f);
            boss.BeginBossMove(Move(BossMoveKind.Guard));
            yield return new WaitForSeconds(.75f);
            yield return Beat(.5f, false, 9000);
            for (float t = 0f; t < 1.2f && p.X < boss.X + 2.6f; t += Time.deltaTime) { p.autoMove = Vector2.right; yield return null; }
            p.autoMove = Vector2.left; yield return new WaitForSeconds(.08f); p.autoMove = Vector2.zero;
            yield return Beat(1.2f, true, 9000);
            yield return Over(); yield return new WaitForSeconds(.4f);
            Say("孵化，掉两只小虫");
            float side = Mathf.Sign(boss.X - (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f); if (side == 0f) side = 1f;
            p.Teleport(boss.X - side * 4.5f, Mid, side); boss.FaceForCheck(-side);
            boss.BeginBossMove(Move(BossMoveKind.Hatch));
            yield return Over(); yield return new WaitForSeconds(.8f);
            foreach (var g in Enemy.All.ToArray()) if (!g.isBoss) g.TakeHit(new HitInfo { damage = 99999, type = HitType.Light, dirX = side, point = g.Center });
            yield return new WaitForSeconds(1.2f);
            Say("孵化，先打那个囊，合上了");
            boss.BeginBossMove(Move(BossMoveKind.Hatch));
            p.Teleport(boss.X + side * 3f, boss.Depth, -side);
            yield return new WaitForSeconds(.5f);
            yield return Beat(1.2f, true, 16000, () => boss.Hatching < 0);
            yield return Over(); yield return new WaitForSeconds(.5f);
            Say("爬墙酸雨，换线");
            float wall = side > 0f ? LevelDirector.PlayerMaxX : LevelDirector.PlayerMinX;
            boss.Teleport(wall - side * 4.5f, Mid); p.Teleport(wall - side * 10f, Mid, side); level.SnapCamera();
            yield return new WaitForSeconds(.4f);
            boss.BeginBossMove(Move(BossMoveKind.Climb));
            yield return new WaitForSeconds(1.15f); p.autoMove = Vector2.down;
            yield return new WaitForSeconds(.75f); p.autoMove = Vector2.zero;
            yield return Over(); yield return new WaitForSeconds(.5f);

            Say("打破第一个囊，虫潮，跳过小虫");
            float centre = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f;
            boss.Teleport(centre, Mid); p.Teleport(centre + 3f, Mid, -1f); boss.FaceForCheck(-1f); level.SnapCamera();
            yield return new WaitForSeconds(.3f);
            Enemy.AiPaused = false; boss.HoldAttacks(60f); boss.FaceForCheck(-1f);
            yield return Beat(4f, true, SacHp / 3 + 1, () => boss.SacsWhole < 3);
            yield return Until(() => boss.InShell, 2f);
            for (float t = 0f; t < 8f && (boss.InShell || boss.RunnersNow > 0); t += Time.deltaTime)
            {
                p.autoMove = t < .8f ? Vector2.down : t is > 1f and < 1.75f ? Vector2.up : Vector2.zero;   // off the line the acid shuts
                foreach (var g in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                    if (g.name == "Bug's grub" && Mathf.Abs(g.transform.position.x - p.X) < 1.7f && (p.X - g.transform.position.x) * g.transform.localScale.x > 0f &&
                        Mathf.Abs(g.transform.position.y - DepthBody.ScreenY(p.Depth)) < .6f && p.Body.height < .01f) p.autoJumpPress = true;
                yield return null;
            }
            yield return Until(() => boss.State == EnemyState.Chase, 2f);
            Say("第二个囊，跳过虫潮；第三个囊，翻倒，乱踢，翻回来喷一圈");
            boss.SkipSwarm(); boss.HoldAttacks(60f);
            p.Teleport(boss.X - boss.Facing * 3f, boss.Depth, boss.Facing);
            boss.HoldTurn(9f);
            yield return Beat(6f, true, SacHp / 3 + 1, () => boss.Flipped);
            yield return new WaitForSeconds(.4f);
            yield return Beat(2.1f, true, 12000);
            p.autoMove = new Vector2(-boss.Facing, 0f);
            yield return new WaitForSeconds(1.4f); p.autoMove = Vector2.zero;
            yield return Until(() => !boss.Flipped, 3f);
            yield return new WaitForSeconds(1.2f);
            film.End();
            level.ClearEnemies();
            p.maxHp = maxHp; p.Heal(); p.keyboardEnabled = keys; Enemy.AiPaused = paused; Dev.SetGod(god);
            Debug.Log("[Bug] film over");
            Destroy(gameObject);
        }

        /// A whole fight at its chapter's strength, the statistics bot playing; while the boss is busy the hero goes round
        /// behind it. The hero is healed when it runs low.
        IEnumerator Fight(string dir)
        {
            level.ClearEnemies();
            yield return new WaitForSeconds(.5f);
            float centre = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f;
            p.Teleport(centre - 4f, Mid, 1f); p.Heal(); Alone();
            level.SnapCamera();
            var film = WindupFilm.Begin(dir);
            if (!film) { Destroy(gameObject); yield break; }
            Enemy.AiPaused = false;
            boss = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "bugpupa"), centre + 4f, Mid);
            bool keys = p.keyboardEnabled; p.keyboardEnabled = false;
            var bot = new CampaignBot(p);
            int healed = 0, hits = p.HitsTaken; float from = Time.time; string last = "";
            while (boss && boss.Alive && Time.time - from < 240f)
            {
                bot.Tick();
                bool front = Mathf.Sign(p.X - boss.X) == Mathf.Sign(boss.Facing);
                if (boss.SacsWhole > 0 && !boss.InShell && front && bot.Doing != "evade" && boss.State is EnemyState.Windup or EnemyState.Strike or EnemyState.Recover && Mathf.Abs(p.X - boss.X) < 7f)
                    Walk(boss.X - boss.Facing * 4.6f, p.Depth);
                p.Body.x = Mathf.Clamp(p.Body.x, LevelDirector.PlayerMinX + 1f, LevelDirector.PlayerMaxX - 1f);
                if (Time.frameCount % 60 == 0) Alone();
                if (p.Hp < p.maxHp * .3f) { p.Heal(); healed++; }
                string now = boss.Flipped ? "Flip" : boss.State == EnemyState.Windup ? boss.LastBossMove : last;
                if (now != last) { Debug.Log($"[Bug] {Time.time - from:0.0} s {now}, {100f * boss.hp / boss.maxHp:0}% left, sacs {boss.SacsWhole}, grubs {boss.Brood}, hits {p.HitsTaken - hits}"); last = now; }
                yield return null;
            }
            bot.Release();
            yield return new WaitForSeconds(2f);
            film.End();
            p.keyboardEnabled = keys;
            Debug.Log($"[Bug] film over: {Time.time - from:0} s, {(boss && boss.Alive ? $"{100f * boss.hp / boss.maxHp:0}% left" : "beaten")}, hero hit {p.HitsTaken - hits} times, healed {healed}");
            Destroy(gameObject);
        }
    }
}
#endif
