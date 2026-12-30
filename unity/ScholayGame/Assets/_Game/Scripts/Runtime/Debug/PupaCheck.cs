#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 咒之蛹's own moves (Enemy.Pupa.cs), one by one in the room the solo hero stands in: do pupacheck → [Pupa] lines, the
    /// last one "[Pupa] STATUS …". do pupamoves k=<dir> films each move in turn, do pupanet k=<dir> only its 天罗地网, do pupafilm k=<dir> a whole fight with the
    /// statistics bot playing the hero (WindupFilm's pictures and sound).
    internal sealed class PupaCheck : MonoBehaviour
    {
        static PupaCheck running;
        LevelDirector level;
        PlayerController p;
        Enemy boss;
        int passed, failed;

        internal static bool Start(LevelDirector level, string film, bool moves = false, bool net = false)
        {
            if (running || !level || !level.Player || LanSession.Active) return false;
            running = new GameObject("pupa check").AddComponent<PupaCheck>();
            running.level = level; running.p = level.Player;
            running.StartCoroutine(film == null ? running.Checks() : moves ? running.Moves(film, net) : running.Fight(film));
            return true;
        }

        void Check(bool ok, string what)
        {
            if (ok) passed++; else failed++;
            Debug.Log($"[Pupa] {(ok ? "ok  " : "FAIL")} {what}");
        }

        static IEnumerator Until(Func<bool> done, float seconds)
        {
            for (float t = 0f; t < seconds && !done(); t += Time.deltaTime) yield return null;
        }

        BossMove Move(BossMoveKind kind) => Array.Find(boss.bossDef.moves, m => m.kind == kind);
        static int Left(string name) => FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Count(r => r.name == name);
        static int Pieces => Left("Pupa's line") + Left("Pupa's ribbon") + Left("Pupa's wrap") + Left("Pupa's look") + Left("Pupa's beam");

        /// The boss in the middle of the room, the hero `dx` from it.
        IEnumerator Fresh(float dx, float depth)
        {
            level.ClearEnemies();
            yield return null;
            float centre = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f;
            p.Teleport(centre + dx, depth, 1f); p.Heal();
            boss = level.SpawnBoss(centre, Enemy.LaneCentre(1), "cursepupa");
            boss.maxHp = boss.hp = 1000000;
            Enemy.AiPaused = true;
            yield return new WaitForSeconds(.4f);
        }

        void Alone()
        {
            p.ClearFollowers();
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != p) other.gameObject.SetActive(false);
        }

        int ShutLane() { for (int i = 0; i < 3; i++) if (boss.LaneShut(i)) return i; return -1; }

        IEnumerator Checks()
        {
            bool paused = Enemy.AiPaused, god = Dev.God, keys = p.keyboardEnabled;
            int maxHp = p.maxHp;
            Dev.SetGod(false);
            p.keyboardEnabled = false; p.maxHp = 1000000; p.Heal(); Alone();
            float mid = Enemy.LaneCentre(1), low = Enemy.LaneCentre(0), high = Enemy.LaneCentre(2);

            // ---- 飘带封线: one line, wraps up whoever touches it, not whoever jumps it; six seconds, then nothing is left
            yield return Fresh(-4f, mid);
            boss.BeginBossMove(Move(BossMoveKind.Ribbon));
            yield return null;
            Check(boss.SealsShut == 0 && Left("Pupa's line") == 1 && ShutLane() >= 0, "飘带封线: one line lights up first, no ribbon yet");
            yield return Until(() => boss.SealsShut > 0, 3f);
            float shutAt = Time.time; int lane = ShutLane(); float line = Enemy.LaneCentre(lane), beside = Enemy.LaneCentre(lane == 1 ? 0 : 1);
            p.Teleport(p.X, beside, 1f);
            yield return new WaitForSeconds(.5f);
            Check(boss.SealsShut == 1 && Left("Pupa's line") == 0 && !boss.Tangled(p), $"then a ribbon on line {lane}, and the next line is free to stand on");
            int hits = p.HitsTaken; float x = p.X;
            p.Teleport(p.X, line, 1f);
            yield return null; yield return null;
            bool wrapped = boss.Tangled(p) && Left("Pupa's wrap") == 1; float speed = p.Stats.Get(Stat.MoveSpeed), from = Time.time;
            p.autoMove = Vector2.right;
            yield return Until(() => !boss.Tangled(p), 2f);
            float held = Time.time - from;
            Check(wrapped && speed < .01f && Mathf.Abs(held - Enemy.TangleSeconds) < .1f && Mathf.Abs(p.X - x) < .2f && p.HitsTaken == hits,
                $"touching it wraps the hero up ({wrapped}) for {held:0.00} s: speed {speed:0.0}, moved {Mathf.Abs(p.X - x):0.0}, {p.HitsTaken - hits} hits");
            yield return new WaitForSeconds(.5f);
            Check(!boss.Tangled(p) && Left("Pupa's wrap") == 0 && p.Stats.Get(Stat.MoveSpeed) > .5f && Mathf.Abs(p.X - x) > .5f, $"then it can walk out ({Mathf.Abs(p.X - x):0.0} in half a second)");
            p.autoMove = Vector2.zero;
            p.Teleport(p.X, beside, 1f);
            yield return new WaitForSeconds(1.5f);   // the moment it is safe for is over
            p.autoJumpPress = true;
            yield return Until(() => p.Body.height > 1f, 1f);
            p.Body.depth = line;
            bool high1 = p.Body.height >= AttackFootprint.ClearHeight; yield return null; yield return null;
            Check(high1 && !boss.Tangled(p), $"a hero in the air goes over it ({p.Body.height:0.0} up)");
            p.Teleport(p.X, beside, 1f);
            yield return Until(() => boss.SealsShut == 0, 8f);
            Check(Mathf.Abs(Time.time - shutAt - Enemy.SealSeconds) < .15f && Pieces == 0, $"it stays {Time.time - shutAt:0.0} s and leaves {Pieces} pieces");
            boss.hp = Mathf.RoundToInt(boss.maxHp * (Enemy.HastyPupaAt - .01f));
            from = Time.time;
            boss.BeginBossMove(Move(BossMoveKind.Ribbon));
            yield return Until(() => boss.SealsShut > 0, 3f);
            float wound = Time.time - from; from = Time.time;
            yield return Until(() => boss.SealsShut == 0, 8f);
            Check(wound < .8f && Mathf.Abs(Time.time - from - Enemy.SealHasty) < .15f, $"low on health: comes after {wound:0.00} s, stays {Time.time - from:0.0} s");
            yield return new WaitForSeconds(.4f);

            // ---- which line: the hero's own is the likeliest, not the only one
            yield return Fresh(-4f, low);
            var picked = new int[3];
            for (int i = 0; i < 60; i++) { boss.BeginBossMove(Move(BossMoveKind.Ribbon)); picked[ShutLane()]++; boss.DropMove(); }
            yield return null;
            Check(picked[0] > 22 && picked[1] > 2 && picked[2] > 2 && Pieces == 0, $"sixty times, the hero on line 0: {picked[0]}, {picked[1]}, {picked[2]}, {Pieces} pieces left");

            // ---- 公式落雨: only on the open lines; and it is what follows a ribbon
            yield return Fresh(-3f, mid);
            Enemy.AiPaused = false;
            boss.BeginBossMove(Move(BossMoveKind.Ribbon));
            yield return Until(() => boss.LastBossMove == "Rain", 5f);
            Check(boss.LastBossMove == "Rain" && boss.SealsShut == 1, $"after 飘带封线 comes {boss.LastBossMove}");
            Enemy.AiPaused = true;
            lane = ShutLane(); int drops = 0, wrong = 0; var seen = new HashSet<Hazard>();
            for (float t = 0f; t < 2.2f; t += Time.deltaTime)
            {
                foreach (var h in Hazard.All) if (h && seen.Add(h)) { drops++; if (Enemy.LaneOf(h.Depth) == lane) wrong++; }
                yield return null;
            }
            Check(drops == Move(BossMoveKind.Rain).count && wrong == 0, $"公式落雨: {drops} circles, {wrong} on the shut line");

            // ---- 眼睛凝视: hurts and slows ahead of it, not behind it, not in the air; the feint does nothing
            foreach (string way in new[] { "ahead", "behind", "jumps", "feint" })
            {
                yield return Fresh(-6f, mid);
                boss.BeginBossMove(Move(BossMoveKind.Gaze)); boss.GazeIsFeint = way == "feint";
                hits = p.HitsTaken; bool lit = false; float slowest = 9f;
                yield return new WaitForSeconds(.3f);
                if (way == "behind") p.Teleport(boss.X + 3f, mid, -1f);
                for (float t = 0f; t < 4.2f && boss.State is EnemyState.Windup or EnemyState.Strike; t += Time.deltaTime)
                {
                    lit |= Left("Pupa's look") > 0;
                    var spot = GameObject.Find("Pupa's look");
                    if (way == "jumps" && spot && boss.State == EnemyState.Strike && Mathf.Abs(spot.transform.position.x - p.X) < 1.3f && p.Body.height < .01f) p.autoJumpPress = true;
                    slowest = Mathf.Min(slowest, p.Stats.Get(Stat.MoveSpeed));
                    yield return null;
                }
                int got = p.HitsTaken - hits;
                Check(way == "ahead" ? got == 1 && slowest < .7f : got == 0 && slowest > .9f && lit == (way != "feint"), $"眼睛凝视, {way}: {got} hits, slowed to {slowest:0.00}, its light seen ({lit})");
                yield return new WaitForSeconds(.3f);
                Check(Pieces == 0, $"  {Pieces} pieces left");
            }
            yield return new WaitForSeconds(Enemy.GazeSlowSeconds);
            Check(p.Stats.Get(Stat.MoveSpeed) > .95f, "and the slowing wears off");

            // ---- 天罗地网: at half its health, once; out of reach; the gap is safe and moves on, the rest is not
            foreach (bool follows in new[] { true, false })
            {
                yield return Fresh(-4f, mid);
                Enemy.AiPaused = false;
                boss.hp = Mathf.RoundToInt(boss.maxHp * (Enemy.NetAt - .01f));
                yield return Until(() => boss.Aloft, 4f);
                int hp = boss.hp;
                boss.TakeHit(new HitInfo { damage = 5000, type = HitType.Heavy, dirX = 1f, point = boss.Center });
                Check(boss.Aloft && boss.hp == hp && boss.SealsShut == 0, $"天罗地网 at {100f * boss.hp / boss.maxHp:0}%: up in the air nothing reaches it");
                int beats = 0, was = -1, cells = 99, holes = 0; hits = p.HitsTaken; float top = 0f;
                float w = (boss.maxX - boss.minX) / boss.NetColumns;
                for (float t = 0f; t < 12f && !boss.Molting; t += Time.deltaTime)
                {
                    top = Mathf.Max(top, boss.Height);
                    int k = boss.NetBeatNow;
                    if (k != was && k < Enemy.NetBeats && k >= 0)
                    {
                        was = k; beats++;
                        cells = Mathf.Min(cells, Hazard.All.Count(h => h && h.Pending));
                        holes += Hazard.All.Count(h => h && h.Pending && boss.NetGap((int)((h.X - boss.minX) / w), Enemy.LaneOf(h.Depth), k));
                        if (follows || k == 0)
                        {   // the gap nearest to it
                            int bc = 0, br = 0; float near = 99f;
                            for (int c = 0; c < boss.NetColumns; c++) for (int r = 0; r < 3; r++)
                                if (boss.NetGap(c, r, k) == follows) { float away = Mathf.Abs(boss.minX + (c + .5f) * w - p.X) + Mathf.Abs(Enemy.LaneCentre(r) - p.Depth); if (away < near) { near = away; bc = c; br = r; } }
                            p.Teleport(Mathf.Clamp(boss.minX + (bc + .5f) * w, LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX), Enemy.LaneCentre(br), 1f);
                        }
                    }
                    yield return null;
                }
                int took = p.HitsTaken - hits;
                Check(beats == Enemy.NetBeats && top > 1.3f && cells >= 10 && holes == 0 && (follows ? took == 0 : took > 0),
                    $"  {beats} beats, at least {cells} cells, {holes} of them where the gap should be, the hero {(follows ? "in the gap each time" : "standing still")}: {took} hits");

                // ---- on the floor: open, then it breaks out and throws whoever is close
                float down = Time.time; var view = boss.GetComponent<LayeredCharacterView>();
                if (!follows) p.Teleport(boss.X - 1.6f, boss.Depth, 1f); else p.Teleport(boss.X - 7f, boss.Depth, 1f);
                yield return new WaitForSeconds(1f);
                float open = boss.Stats.Get(Stat.DamageTaken); hp = boss.hp;
                boss.TakeHit(new HitInfo { damage = 100, type = HitType.Light, dirX = 1f, point = boss.Center });
                Check(boss.Molting && view.clip.id == "cursepupa-molt" && boss.Height < .01f && hp > boss.hp && Mathf.Abs(open - Enemy.OpeningTaken) < .01f,
                    $"蜕皮: {view.clip.id}, a hit of 100 takes {hp - boss.hp}, takes ×{open:0.00}");
                yield return Until(() => !boss.Molting, 6f);
                float lay = Time.time - down; hits = p.HitsTaken; float peak = 0f;
                for (float t = 0f; t < 1.4f; t += Time.deltaTime) { peak = Mathf.Max(peak, p.Body.height); yield return null; }
                Check(lay is > 3.2f and < 3.8f && boss.Molted && (peak > 1f) == !follows && Mathf.Abs(boss.Stats.Get(Stat.DamageTaken) - 1f) < .01f,
                    $"破壳 after {lay:0.0} s, the hero {(follows ? "well away" : "beside it")}: {p.HitsTaken - hits} hits, thrown {peak:0.0} high, takes ×{boss.Stats.Get(Stat.DamageTaken):0.00} again");
                Enemy.AiPaused = true;
            }
            yield return Until(() => boss.State == EnemyState.Chase, 4f);
            boss.BeginBossMove(Move(BossMoveKind.Ribbon));
            yield return Until(() => boss.SealsShut > 0, 3f);
            Check(boss.SealsShut == 2, $"after it two lines at a time ({boss.SealsShut})");
            Enemy.AiPaused = false;
            yield return new WaitForSeconds(1f);
            Check(!boss.Aloft && !boss.Molting, "and 天罗地网 does not come again");

            // ---- forty seconds bring it on as well
            yield return Fresh(-5f, mid);
            Enemy.AiPaused = false; boss.PupaClock = Enemy.NetAfter - .5f;
            yield return Until(() => boss.Aloft, 8f);
            Check(boss.Aloft && boss.hp > boss.maxHp * .95f, "天罗地网: forty seconds into the fight at full health");

            // ---- beaten with everything out: nothing stays, the hero is free
            yield return Fresh(-4f, mid);
            boss.Molted = true; boss.NetDone = true;
            boss.BeginBossMove(Move(BossMoveKind.Ribbon));
            yield return Until(() => boss.SealsShut > 0, 3f);
            yield return new WaitForSeconds(.4f);
            p.Teleport(p.X, Enemy.LaneCentre(ShutLane()), 1f);
            yield return null; yield return null;
            wrapped = boss.Tangled(p);
            boss.hp = 1;
            boss.TakeHit(new HitInfo { damage = 9999, type = HitType.Light, dirX = 1f, point = boss.Center });
            yield return new WaitForSeconds(.3f);
            Check(wrapped && !boss.Alive && Pieces == 0 && Hazard.All.Count == 0 && p.Stats.Get(Stat.MoveSpeed) > .95f, $"beaten while the hero is wrapped up ({wrapped}): {Pieces} pieces left, speed {p.Stats.Get(Stat.MoveSpeed):0.0}");
            yield return new WaitForSeconds(3f);

            p.maxHp = maxHp; p.Heal(); p.keyboardEnabled = keys;
            Enemy.AiPaused = paused; Dev.SetGod(god);
            Debug.Log($"[Pupa] STATUS {(failed == 0 ? "OK" : "FAILED")} {passed} passed, {failed} failed");
            Destroy(gameObject);
        }

        /// Its moves one after another, the hero dodging some of them, for a film.
        IEnumerator Moves(string dir, bool netOnly)
        {
            bool paused = Enemy.AiPaused, god = Dev.God, keys = p.keyboardEnabled; int maxHp = p.maxHp;
            Dev.SetGod(false); p.keyboardEnabled = false; p.maxHp = 1000000; p.Heal(); Alone();
            float mid = Enemy.LaneCentre(1);
            yield return Fresh(-5f, mid);
            boss.NetDone = true;
            level.SnapCamera();
            yield return new WaitForSeconds(.6f);
            var film = WindupFilm.Begin(dir, 1920, 1080);
            if (!film) { Destroy(gameObject); yield break; }
            float start = Time.time;
            void Say(string name) { Alone(); Debug.Log($"[Pupa] film {Time.time - start:0.00} s {name}"); }
            IEnumerator Over(float seconds = 8f) { yield return null; yield return Until(() => boss.State is EnemyState.Chase, seconds); }

            if (!netOnly)
            {
            Say("飘带封线，走进去被缠住，再走出来");
            boss.BeginBossMove(Move(BossMoveKind.Ribbon));
            yield return Until(() => boss.SealsShut > 0, 3f);
            yield return new WaitForSeconds(.5f);
            float line = Enemy.LaneCentre(ShutLane());
            if (Mathf.Abs(p.Depth - line) < .4f) yield return Until(() => !boss.Tangled(p), 2f);
            else { p.autoMove = new Vector2(.3f, Mathf.Sign(line - p.Depth)); yield return Until(() => boss.Tangled(p), 2.5f); yield return Until(() => !boss.Tangled(p), 2f); }
            p.autoMove = new Vector2(0f, line > 3f ? -1f : 1f);
            yield return new WaitForSeconds(.55f); p.autoMove = Vector2.zero;
            Say("公式落雨，只落在没封的线上");
            boss.BeginBossMove(Move(BossMoveKind.Rain));
            yield return new WaitForSeconds(.5f); p.autoMove = Vector2.left; yield return new WaitForSeconds(.7f); p.autoMove = Vector2.zero;
            yield return Over(); yield return Until(() => boss.SealsShut == 0, 6f);

            Say("眼睛凝视，跳过去");
            p.Teleport(boss.X - 5f, mid, 1f);
            boss.BeginBossMove(Move(BossMoveKind.Gaze)); boss.GazeIsFeint = false;
            for (float t = 0f; t < 5f && (t < .1f || boss.State != EnemyState.Chase); t += Time.deltaTime)
            {
                var spot = GameObject.Find("Pupa's look");
                if (boss.State == EnemyState.Strike && spot && Mathf.Abs(spot.transform.position.x - p.X) < 1.3f && p.Body.height < .01f) p.autoJumpPress = true;
                yield return null;
            }
            Say("眼睛凝视，被照到");
            boss.BeginBossMove(Move(BossMoveKind.Gaze)); boss.GazeIsFeint = false;
            yield return new WaitForSeconds(2.2f); p.autoMove = Vector2.right;
            yield return Over(); p.autoMove = Vector2.zero;
            Say("只看一眼（假动作）");
            p.Teleport(boss.X - 5f, mid, 1f);
            boss.BeginBossMove(Move(BossMoveKind.Gaze)); boss.GazeIsFeint = true;
            yield return Over();
            Say("旋咒");
            p.Teleport(boss.X - 2f, mid, 1f);
            boss.BeginBossMove(Move(BossMoveKind.Spin));
            yield return Over();
            yield return new WaitForSeconds(.5f);

            }
            Say("天罗地网，摔下来，蜕皮，破壳");
            p.Teleport(boss.X - 4f, mid, 1f); p.Heal();
            boss.BeginBossMove(Move(BossMoveKind.Net));
            float w = (boss.maxX - boss.minX) / boss.NetColumns; int was = -1; Vector2 to = new(p.X, p.Depth);
            for (float t = 0f; t < 14f && !boss.Molting; t += Time.deltaTime)
            {
                int k = boss.NetBeatNow;
                if (boss.State == EnemyState.Strike && k != was && k >= 0 && k < Enemy.NetBeats)
                {
                    was = k; float near = 99f;
                    for (int c = 0; c < boss.NetColumns; c++) for (int r = 0; r < 3; r++)
                    {
                        if (!boss.NetGap(c, r, k)) continue;
                        float gx = boss.minX + (c + .5f) * w, gd = Enemy.LaneCentre(r), away = Mathf.Abs(gx - p.X) + 2f * Mathf.Abs(gd - p.Depth) + .6f * Mathf.Abs(gx - boss.X + 3f);
                        if (away < near) { near = away; to = new(gx, gd); }
                    }
                }
                var way = new Vector2(to.x - p.X, to.y - p.Depth);
                p.autoMove = new Vector2(Mathf.Abs(way.x) < .15f ? 0f : Mathf.Sign(way.x), Mathf.Abs(way.y) < .1f ? 0f : Mathf.Sign(way.y));
                yield return null;
            }
            // up to it while it lies there
            for (float t = 0f; t < 2.8f; t += Time.deltaTime)
            {
                float dx = boss.X - 2.5f - p.X, dd = boss.Depth - .3f - p.Depth;
                p.autoMove = new Vector2(Mathf.Abs(dx) < .15f ? 0f : Mathf.Sign(dx), Mathf.Abs(dd) < .1f ? 0f : Mathf.Sign(dd));
                yield return null;
            }
            p.autoMove = Vector2.zero;
            yield return Over(4f);
            yield return new WaitForSeconds(1.2f);
            if (!netOnly)
            {
                Say("二阶段，一次封两条");
                boss.BeginBossMove(Move(BossMoveKind.Ribbon));
                yield return Over(); yield return new WaitForSeconds(2f);
            }
            film.End();
            level.ClearEnemies();
            p.maxHp = maxHp; p.Heal(); p.keyboardEnabled = keys; Enemy.AiPaused = paused; Dev.SetGod(god);
            Debug.Log("[Pupa] film over");
            Destroy(gameObject);
        }

        /// A whole fight at its chapter's strength, the statistics bot playing. The hero is healed when it runs low.
        IEnumerator Fight(string dir)
        {
            level.ClearEnemies();
            yield return new WaitForSeconds(.5f);
            float centre = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f;
            p.Teleport(centre - 4f, Enemy.LaneCentre(1), 1f); p.Heal(); Alone();
            level.SnapCamera();
            var film = WindupFilm.Begin(dir);
            if (!film) { Destroy(gameObject); yield break; }
            Enemy.AiPaused = false;
            boss = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "cursepupa"), centre + 4f, Enemy.LaneCentre(1));
            bool keys = p.keyboardEnabled; p.keyboardEnabled = false;
            var bot = new CampaignBot(p);
            int healed = 0, hits = p.HitsTaken, tangles = 0; float from = Time.time; bool was = false;
            string last = "";
            while (boss && boss.Alive && Time.time - from < 240f)
            {
                bot.Tick();
                p.Body.x = Mathf.Clamp(p.Body.x, LevelDirector.PlayerMinX + 3f, LevelDirector.PlayerMaxX - 3f);   // the room is cleared: its doors are open
                if (Time.frameCount % 60 == 0) Alone();
                if (p.Hp < p.maxHp * .3f) { p.Heal(); healed++; }
                bool t = boss.Tangled(p); if (t && !was) tangles++; was = t;
                string now = boss.Molting ? "Molt" : boss.State == EnemyState.Windup ? boss.LastBossMove : last;
                if (now != last) { Debug.Log($"[Pupa] {Time.time - from:0.0} s {now}, {100f * boss.hp / boss.maxHp:0}% left, hits {p.HitsTaken - hits}, wrapped {tangles}"); last = now; }
                yield return null;
            }
            bot.Release();
            yield return new WaitForSeconds(2f);
            film.End();
            p.keyboardEnabled = keys;
            Debug.Log($"[Pupa] film over: {Time.time - from:0} s, {(boss && boss.Alive ? $"{100f * boss.hp / boss.maxHp:0}% left" : "beaten")}, hero hit {p.HitsTaken - hits} times, wrapped {tangles}, healed {healed}");
            Destroy(gameObject);
        }
    }
}
#endif
