#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 王子's own moves (Enemy.Prince.cs), one by one in the room the solo hero stands in: do princecheck → [Prince] lines,
    /// the last one "[Prince] STATUS …". do princefilm k=<dir> films a whole fight, the statistics bot playing the hero
    /// (WindupFilm's pictures and sound); do princemoves k=<dir> only 扑冲 with its three endings and 教鞭连刺.
    internal sealed class PrinceCheck : MonoBehaviour
    {
        static PrinceCheck running;
        LevelDirector level;
        PlayerController p;
        Enemy boss;
        int passed, failed;

        internal static bool Start(LevelDirector level, string film, bool moves = false)
        {
            if (running || !level || !level.Player || LanSession.Active) return false;
            running = new GameObject("prince check").AddComponent<PrinceCheck>();
            running.level = level; running.p = level.Player;
            running.StartCoroutine(film == null ? running.Checks() : moves ? running.Moves(film) : running.Fight(film));
            return true;
        }

        void Check(bool ok, string what)
        {
            if (ok) passed++; else failed++;
            Debug.Log($"[Prince] {(ok ? "ok  " : "FAIL")} {what}");
        }

        static IEnumerator Until(Func<bool> done, float seconds)
        {
            for (float t = 0f; t < seconds && !done(); t += Time.deltaTime) yield return null;
        }

        BossMove Move(BossMoveKind kind) => Array.Find(boss.bossDef.moves, m => m.kind == kind);

        IEnumerator Fresh(float x, float depth)
        {
            level.ClearEnemies();
            yield return null;
            p.Teleport(x, depth, 1f); p.Heal();
            boss = level.SpawnBoss(x + 5f, depth, "prince");
            boss.maxHp = boss.hp = 1000000;
            Enemy.AiPaused = true;
            yield return new WaitForSeconds(.4f);
        }

        static bool Halo => FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Any(r => r.enabled && r.sprite && r.sprite.name == GoldFlash.HaloName);

        static int Left(string name) => FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Count(r => r.name == name);

        IEnumerator Checks()
        {
            bool paused = Enemy.AiPaused, god = Dev.God, keys = p.keyboardEnabled;
            int maxHp = p.maxHp;
            Dev.SetGod(false);
            p.keyboardEnabled = false;
            p.maxHp = 1000000; p.Heal(); p.ClearFollowers();
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != p) other.gameObject.SetActive(false);
            float centre = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f;
            float mid = Enemy.LaneCentre(1), low = Enemy.LaneCentre(0), high = Enemy.LaneCentre(2);

            // ---- 点名: a ring at the feet, a jump or two changes of lane shake it off, else it lasts
            yield return Fresh(centre, mid);
            boss.BeginBossMove(Move(BossMoveKind.Mark));
            yield return Until(() => boss.MarksOn > 0, 3f);
            Check(boss.MarksOn == 1 && Left("Prince's ring") == 1, $"点名 marks the hero with one ring ({boss.MarksOn}, {Left("Prince's ring")})");
            yield return new WaitForSeconds(.3f);
            p.autoJumpPress = true;
            yield return Until(() => boss.MarksOn == 0, 1.5f);
            Check(boss.MarksOn == 0, "a jump shakes it off");
            yield return new WaitForSeconds(1f);
            boss.CallOut(); yield return null;
            p.Teleport(centre, low, 1f); yield return null; yield return null;
            bool one = boss.MarksOn == 1;
            p.Teleport(centre, mid, 1f); yield return null; yield return null;
            Check(one && boss.MarksOn == 0, $"one change of lane does not ({one}), the second does ({boss.MarksOn})");
            yield return new WaitForSeconds(.5f);
            boss.CallOut();
            float from = Time.time;
            yield return Until(() => boss.MarksOn == 0, 6f);
            Check(Mathf.Abs(Time.time - from - Enemy.MarkSeconds) < .15f, $"left alone it lasts {Time.time - from:0.0} s");
            yield return new WaitForSeconds(.4f);
            Check(Left("Prince's ring") == 0, "and its ring goes with it");

            // ---- 扑冲: a marked hero's line is followed until just before the run; an unmarked one's is not
            foreach (bool marked in new[] { true, false })
            {
                yield return Fresh(centre, mid);
                if (marked) boss.CallOut();
                Enemy.AiPaused = false;
                boss.BeginBossMove(Move(BossMoveKind.Charge));
                boss.CrouchEnds = Enemy.Crouch.Run;
                yield return new WaitForSeconds(.15f);
                p.Teleport(centre, low, 1f);
                yield return Until(() => boss.State == EnemyState.Strike, 2f);
                bool on = Mathf.Abs(boss.Depth - low) < .1f, stayed = Mathf.Abs(boss.Depth - mid) < .1f;
                int hits = p.HitsTaken;
                float line = boss.Depth, x = boss.X;
                yield return Until(() => boss.State != EnemyState.Strike, 2f);
                Check((marked ? on : stayed) && (p.HitsTaken > hits) == marked && Mathf.Abs(boss.X - x) > 3f,
                    $"扑冲 {(marked ? "follows the marked hero's line" : "keeps to its own line without a mark")} (line {line:0.0}, hero {low:0.0}), hits {p.HitsTaken - hits}, runs {Mathf.Abs(boss.X - x):0.0}");
                Enemy.AiPaused = true;
            }

            // ---- the crouch's two false endings
            yield return Fresh(centre, mid);
            boss.BeginBossMove(Move(BossMoveKind.Charge)); boss.CrouchEnds = Enemy.Crouch.Stop;
            yield return Until(() => boss.LastBossMove == "Stabs", 2f);
            yield return null;
            Check(boss.LastBossMove == "Stabs" && Left("Prince's line") == 0, $"急停: the crouch ends in 教鞭连刺 ({boss.LastBossMove}), its line gone");
            yield return Fresh(centre, mid);
            float stood = boss.X;
            boss.BeginBossMove(Move(BossMoveKind.Charge)); boss.CrouchEnds = Enemy.Crouch.Hop;
            float farthest = 0f, highest = 0f;
            for (float t = 0f; t < 2.5f && boss.State != EnemyState.Strike; t += Time.deltaTime)
            { farthest = Mathf.Max(farthest, boss.X - stood); highest = Mathf.Max(highest, boss.Height); yield return null; }
            Check(farthest > 2.5f && highest > .4f && boss.State == EnemyState.Strike && boss.LastBossMove == "Charge",
                $"后跳: back {farthest:0.0}, {highest:0.0} high, then the run ({boss.LastBossMove})");

            // ---- 教鞭连刺: hits up close, not two steps back
            foreach (float off in new[] { 1.4f, 5.5f })
            {
                yield return Fresh(centre, mid);
                boss.Teleport(centre + off, mid); int hits = p.HitsTaken;
                boss.BeginBossMove(Move(BossMoveKind.Stabs));
                yield return Until(() => boss.State == EnemyState.Recover, 4f);
                Check((p.HitsTaken > hits) == (off < 3f), $"教鞭连刺 from {off:0.0}: {p.HitsTaken - hits} hits");
            }

            // ---- both in their own pictures: crouched, in the air for all of the run, down again; three thrusts with the cane drawn back between
            yield return Fresh(centre, mid);
            {
                boss.Teleport(centre + 5f, mid);
                Enemy.AiPaused = false;
                var seen = boss.GetComponent<LayeredCharacterView>();
                boss.BeginBossMove(Move(BossMoveKind.Charge)); boss.CrouchEnds = Enemy.Crouch.Run; boss.RunsLeft = 0;
                var state = boss.State; string wrong = ""; int outs = 0, was = -1; var frames = new HashSet<int>();
                for (float t = 0f; t < 3f && boss.State is EnemyState.Windup or EnemyState.Strike or EnemyState.Recover; t += Time.deltaTime)
                {
                    int f = seen.frame; state = boss.State; frames.Add(f);
                    if (t > 0f && (seen.clip.id != "prince-pounce" || !(state == EnemyState.Windup ? f <= 3 : state == EnemyState.Strike ? f is >= 3 and <= 6 : f >= 6))) wrong += $" {state} {seen.clip.id} {f}";
                    yield return null;
                }
                Check(wrong == "" && frames.Count == 8, $"扑冲 in its own pictures: {frames.Count} of 8{wrong}");
                yield return Fresh(centre, mid);
                seen = boss.GetComponent<LayeredCharacterView>();
                boss.BeginBossMove(Move(BossMoveKind.Stabs)); wrong = "";
                for (float t = 0f; t < 4f && boss.State != EnemyState.Recover; t += Time.deltaTime)
                {
                    int f = seen.frame;
                    if (t > 0f && seen.clip.id != "prince-thrust") wrong = " " + seen.clip.id;
                    if (boss.State == EnemyState.Strike && f != was && f % 2 == 0) outs++;
                    was = f;
                    yield return null;
                }
                Check(wrong == "" && outs == 3, $"教鞭连刺 in its own pictures: out {outs} times{wrong}");
                Enemy.AiPaused = true;
            }

            // ---- 贴地一鞭: runs along the floor, a hero in the air is not touched
            foreach (bool jump in new[] { false, true })
            {
                yield return Fresh(centre, mid);
                yield return new WaitForSeconds(1.2f);
                int hits = p.HitsTaken, fired = EnemyShot.Fired;
                boss.BeginBossMove(Move(BossMoveKind.Lash));
                yield return Until(() => EnemyShot.Fired > fired, 3f);
                var arc = EnemyShot.All.FirstOrDefault();
                if (jump) { yield return Until(() => !arc || arc.X - p.X < 2.2f, 2f); p.autoJumpPress = true; }
                yield return Until(() => !arc || arc.X < p.X - 1.5f, 2f);
                Check(arc && (p.HitsTaken > hits) == !jump, $"贴地一鞭: {(jump ? "jumped" : "stood still")}, {p.HitsTaken - hits} hits, it goes on past ({(bool)arc})");
                yield return Until(() => !arc, 2f);
            }

            // ---- nothing on the floor tells a run (主创 12-19): the crouch, its sound and the flash do; a plain run leaves no mark
            foreach (float way in new[] { 1f, -1f })
            {
                yield return Fresh(centre, mid);
                boss.Teleport(centre - 5f * way, mid);
                Enemy.AiPaused = false;
                int flashes = boss.WindupFlashes, drawn = 0;
                boss.BeginBossMove(Move(BossMoveKind.Charge)); boss.CrouchEnds = Enemy.Crouch.Run; boss.RunsLeft = 0;
                var cue = boss.WindupCue;
                for (float t = 0f, ran = 0f; t < 2f && ran < .1f; t += Time.deltaTime)
                {
                    drawn = Mathf.Max(drawn, Left("Prince's line") + Left("Prince's ring line"));
                    if (boss.State == EnemyState.Strike) ran += Time.deltaTime;
                    yield return null;
                }
                Check(drawn == 0 && cue == GameAudio.Cue.WindupCharge && boss.WindupFlashes == flashes + 1 && Mathf.Sign(boss.Facing) == way,
                    $"扑冲 to the {(way > 0f ? "right" : "left")}: sound {cue}, {boss.WindupFlashes - flashes} flash, {drawn} lines on the floor");
                Enemy.AiPaused = true;
            }

            // ---- 罚站: at 60%, 10% of the damage, three to five rings; as one closes whoever is inside is hurt once, and nothing else hurts
            foreach (string way in new[] { "stays in", "steps out", "walks into the fire", "stands beside the corner at the wall", "stands in the front corner" })
            {
                yield return Fresh(centre, mid);
                Enemy.AiPaused = false;
                boss.hp = Mathf.RoundToInt(boss.maxHp * .59f);
                yield return Until(() => boss.Detaining, 3f);
                float taken = boss.Stats.Get(Stat.DamageTaken);
                var body = boss.GetComponentInChildren<LayeredCharacterView>();
                bool safe = way is "steps out" or "stands beside the corner at the wall", whole = true, bare = true, halo = false, drawing = false, fair = true, onFloor = true, back = false; int hits = p.HitsTaken, early = 0, told = 0, right = 0, rings = 0, cues = boss.RingCues, atStart = 0;
                AttackFootprint burning = default; float lit = 0f, longest = 0f, shortest = 9f, began = 0f; 
                for (float t = 0f; t < 20f && boss.Detaining; t += Time.deltaTime)
                {
                    halo |= Halo; lit = Mathf.Max(lit, body.flash);
                    bool now = boss.Drawing(out var area, out float done);
                    if (now && !drawing)
                    {   // the last ring's fire is not out yet: a hit from here on until this one closes would be the line's or his body's
                        if (boss.RingCues == cues + rings + 1 && lit > .8f * Enemy.ManeFlare && lit <= .42f) told++;
                        began = Time.time; atStart = p.HitsTaken; back = false;
                        onFloor &= area.X - area.HalfWidthAt(0f) >= boss.minX - .01f && area.X + area.HalfWidthAt(0f) <= boss.maxX + .01f && area.Depth - area.HalfDepth >= DepthBody.MinDepth - .01f && area.Depth + area.HalfDepth <= DepthBody.MaxDepth + .01f;
                        fair &= area.Contains(p.X, p.Depth);
                        whole &= Enemy.AllInView(boss.X, DepthBody.ScreenY(boss.Depth), p.Depth);
                    }
                    if (now)
                    {
                        lit = 0f; burning = area; bare = !p.Invulnerable;   // three hits knock him down, and a hero getting up cannot be hurt
                        early = Mathf.Max(early, p.HitsTaken - atStart);
                        // once the last fire is out: on one of its long lines as he runs along it, then out over that before it closes
                        float over = area.Depth - area.HalfDepth > .3f ? -1f : 1f;
                        if (done > .3f && way.StartsWith("stands"))
                            p.Teleport(area.X + (safe ? 4.3f : 4.7f) * area.HalfWidth / 4.4f, area.Depth + (safe ? 1.1f : -1.1f), 1f);
                        else if (done > .3f && way != "stays in") p.Teleport(area.X, area.Depth + over * (area.HalfDepth + (done < .9f ? 0f : .2f)), 1f);
                    }
                    if (!now && drawing)
                    {   // closed: this frame or the next it goes off
                        rings++; longest = Mathf.Max(longest, Time.time - began); shortest = Mathf.Min(shortest, Time.time - began);
                        int h0 = atStart;
                        yield return new WaitForSeconds(.1f);
                        int now1 = p.HitsTaken - h0;
                        if (way == "walks into the fire") { p.Teleport(burning.X, burning.Depth, 1f); yield return new WaitForSeconds(.08f); now1 = p.HitsTaken - h0; }
                        yield return new WaitForSeconds(.1f);
                        if (p.HitsTaken - h0 == now1 && (safe ? now1 == 0 : now1 == 1 || !bare)) right++;
                        if (way.StartsWith("stands")) p.Teleport(centre, burning.Depth > mid ? 1.2f : 4.8f, 1f);   // back, clear of the fire
                        p.Heal(); drawing = false;
                        continue;
                    }
                    drawing = now;
                    yield return null;
                }
                int got = p.HitsTaken - hits;
                Check(Mathf.Abs(taken - Enemy.DetentionTaken) < .01f && rings is >= 3 and <= 5 && rings == boss.RingsDrawn && right == rings && early == 0 && safe == (got == 0),
                    $"罚站, the hero {way}: {rings} rings, {right} right, {got} hits, {early} while one was being drawn, takes ×{taken:0.00}");
                Check(told == rings && whole && onFloor && fair && longest < Enemy.RingDraw + .1f && shortest > Enemy.RingDraw - .1f, $"  each told by its own sound and the mane ({told}), around the hero ({fair}), on the floor ({onFloor}), all of him in the picture as he starts ({whole}), drawn in {shortest:0.00} to {longest:0.00} s");
                Enemy.AiPaused = true;
                yield return new WaitForSeconds(.6f);
                Check(halo && Mathf.Abs(boss.Stats.Get(Stat.DamageTaken) - 1f) < .01f && Left("Prince's ring line") + Hazard.All.Count == 0 && !Halo, "  over: the usual damage again, nothing left on the floor and no halo (there was one)");
            }

            // ---- against the walls and the floor's edges a ring moves back onto the floor (its front corner may pass the end wall: no corner is safe)
            bool inside = true; string rims = "";
            foreach (var spot in new[] { new Vector2(LevelDirector.PlayerMinX, DepthBody.MinDepth), new Vector2(LevelDirector.PlayerMaxX, DepthBody.MaxDepth), new Vector2(LevelDirector.PlayerMinX, DepthBody.MaxDepth) })
            {
                yield return Fresh(centre, mid);
                p.Teleport(spot.x, spot.y, 1f);
                Enemy.AiPaused = false;
                boss.BeginBossMove(Move(BossMoveKind.Detention));
                AttackFootprint a = default;
                yield return Until(() => boss.Drawing(out a, out _), 4f);
                inside &= a.HalfWidth > 0f && a.X - a.HalfWidthAt(0f) >= boss.minX - (spot.y > 3f ? 1.1f : .01f) && a.X + a.HalfWidthAt(0f) <= boss.maxX + (spot.y > 3f ? 1.1f : .01f) && a.Depth - a.HalfDepth >= DepthBody.MinDepth - .01f && a.Depth + a.HalfDepth <= DepthBody.MaxDepth + .01f && a.Contains(p.X, p.Depth);
                rims += $" ({p.X:0.0}, {p.Depth:0.0}) in x {a.X - a.HalfWidthAt(0f):0.0} to {a.X + a.HalfWidthAt(0f):0.0}, depth {a.Depth - a.HalfDepth:0.0} to {a.Depth + a.HalfDepth:0.0};";
                Enemy.AiPaused = true;
            }
            Check(inside, "罚站 in the corners of the room:" + rims);

            // ---- a fifth of his health within ten seconds brings it on as well
            yield return Fresh(centre, mid);
            Enemy.AiPaused = false;
            yield return new WaitForSeconds(.4f);
            boss.hp = Mathf.RoundToInt(boss.maxHp * .79f);
            yield return Until(() => boss.Detaining, 4f);
            Check(boss.Detaining, "罚站: a fifth of his health lost at once brings it on at 79%");

            // ---- 50%: kneels, pants, takes more, rises with a cut that throws; from then on two marks
            yield return Fresh(centre, mid);
            boss.Teleport(centre + 2f, mid);
            boss.Kneel();
            yield return new WaitForSeconds(1f);
            var view = boss.GetComponent<LayeredCharacterView>();
            float open = boss.Stats.Get(Stat.DamageTaken);
            Check(boss.Kneeling && view.clip && view.clip.id == "prince-pant" && Mathf.Abs(open - Enemy.OpeningTaken) < .01f,
                $"跪地喘: {(view.clip ? view.clip.id : "none")}, takes ×{open:0.00}");
            float down = Time.time;
            yield return Until(() => !boss.Kneeling, 5f);
            float knelt = Time.time - down + 1f;
            yield return Until(() => boss.State == EnemyState.Strike, 2f);
            float mane = Time.time - down + 1f - knelt, peak = 0f, light = 0f;
            bool lowered = false;
            for (float t = 0f; t < 1.2f; t += Time.deltaTime)
            {
                peak = Mathf.Max(peak, p.Body.height);
                bool lit = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Any(r => r.sprite && r.color.a > .05f && r.sprite.name.Contains("prince-rise-slash"));
                if (lit) { light = t; lowered |= !view.clip || view.clip.id != "prince-rise" || (t > .4f && view.frame < view.clip.FrameCount - 1); }
                yield return null;
            }
            Check(light > .5f && !lowered, $"起身上挑: the cane stays up while its light is there ({light:0.00} s)");
            Check(Mathf.Abs(knelt - 3.45f) < .2f && mane is > .5f and < .8f && peak > 1.2f,
                $"起身上挑: after {knelt:0.0} s on his knee and {mane:0.00} s of the mane, the hero is thrown {peak:0.0} high");
            yield return new WaitForSeconds(1.5f);
            boss.CallOut(); yield return null;
            Check(boss.SecondPhase && boss.MarksOn == 2 && Left("Prince's ring") == 2, $"after it 点名 marks two ({boss.MarksOn}): the hero and the lane beside it");

            // ---- beaten in the middle of things: nothing stays behind
            Enemy.AiPaused = false;
            boss.BeginBossMove(Move(BossMoveKind.Detention));
            yield return new WaitForSeconds(3f);
            boss.hp = 1;
            boss.TakeHit(new HitInfo { damage = 9999, type = HitType.Light, dirX = 1f, point = boss.Center });
            yield return new WaitForSeconds(.3f);
            Check(!boss.Alive && Left("Prince's ring") + Left("Prince's ring line") + Left("FxClip prince-ring-fire-back") + Left("FxClip prince-ring-fire-front") + Left("Room dims") + Hazard.All.Count == 0,
                $"beaten in 罚站: rings {Left("Prince's ring")}, lines {Left("Prince's ring line")}, dark {Left("Room dims")}, burning {Hazard.All.Count}");
            yield return new WaitForSeconds(3f);

            p.maxHp = maxHp; p.Heal(); p.keyboardEnabled = keys;
            Enemy.AiPaused = paused; Dev.SetGod(god);
            Debug.Log($"[Prince] STATUS {(failed == 0 ? "OK" : "FAILED")} {passed} passed, {failed} failed");
            Destroy(gameObject);
        }

        /// 扑冲 (one run, then two with a dodge), its two false endings, 教鞭连刺 up close: one after another, for a film.
        IEnumerator Moves(string dir)
        {
            bool paused = Enemy.AiPaused, god = Dev.God, keys = p.keyboardEnabled; int maxHp = p.maxHp;
            Dev.SetGod(false); p.keyboardEnabled = false; p.maxHp = 1000000; p.Heal(); p.ClearFollowers();
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != p) other.gameObject.SetActive(false);
            float centre = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f, mid = Enemy.LaneCentre(1);
            yield return Fresh(centre - 3f, mid);
            level.SnapCamera();
            yield return new WaitForSeconds(.6f);
            var film = WindupFilm.Begin(dir, 1920, 1080);
            if (!film) { Destroy(gameObject); yield break; }
            float from = Time.time;
            IEnumerator Do(string name, BossMoveKind kind, float away, Enemy.Crouch ends, int runs)
            {
                p.Teleport(centre - 3f, mid, 1f); p.Heal(); boss.Teleport(centre - 3f + away, mid);
                yield return new WaitForSeconds(.9f);
                Debug.Log($"[Prince] film {Time.time - from:0.00} s {name}");
                Enemy.AiPaused = false;
                boss.BeginBossMove(Move(kind));
                if (kind == BossMoveKind.Charge) { boss.CrouchEnds = ends; boss.RunsLeft = runs; }
                yield return null;
                yield return Until(() => boss.State is not (EnemyState.Windup or EnemyState.Strike or EnemyState.Recover), 7f);
                Enemy.AiPaused = true;
            }
            yield return Do("扑冲", BossMoveKind.Charge, 7f, Enemy.Crouch.Run, 0);
            yield return Do("扑冲两段", BossMoveKind.Charge, 7f, Enemy.Crouch.Run, 1);
            yield return Do("急停接连刺", BossMoveKind.Charge, 2.4f, Enemy.Crouch.Stop, 0);
            yield return Do("后跳再冲", BossMoveKind.Charge, 3f, Enemy.Crouch.Hop, 0);
            yield return Do("教鞭连刺", BossMoveKind.Stabs, 3.2f, Enemy.Crouch.Run, 0);
            yield return new WaitForSeconds(.8f);
            film.End();
            level.ClearEnemies();
            p.maxHp = maxHp; p.Heal(); p.keyboardEnabled = keys; Enemy.AiPaused = paused; Dev.SetGod(god);
            Debug.Log("[Prince] film over");
            Destroy(gameObject);
        }

        /// A whole fight at the first chapter's strength, the statistics bot playing. The hero is healed when it runs low, so
        /// the film shows the fight to its end.
        IEnumerator Fight(string dir)
        {
            level.ClearEnemies();
            yield return new WaitForSeconds(.5f);
            float centre = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f;
            p.Teleport(centre - 4f, Enemy.LaneCentre(1), 1f); p.Heal();
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != p) other.gameObject.SetActive(false);
            level.SnapCamera();
            var film = WindupFilm.Begin(dir);
            if (!film) { Destroy(gameObject); yield break; }
            Enemy.AiPaused = false;
            boss = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "prince"), centre + 4f, Enemy.LaneCentre(1));
            bool keys = p.keyboardEnabled; p.keyboardEnabled = false;
            var bot = new CampaignBot(p);
            int healed = 0, hits = p.HitsTaken; float from = Time.time;
            string last = "";
            while (boss && boss.Alive && Time.time - from < 300f)
            {
                bot.Tick();
                if (p.Hp < p.maxHp * .3f) { p.Heal(); healed++; }
                string now = boss.Kneeling ? "Kneel" : boss.State == EnemyState.Windup ? boss.LastBossMove + (boss.LastBossMove == "Charge" ? " " + boss.CrouchEnds : "") : last;
                if (now != last) { Debug.Log($"[Prince] {Time.time - from:0.0} s {now}, {100f * boss.hp / boss.maxHp:0}% left, hits {p.HitsTaken - hits}"); last = now; }
                yield return null;
            }
            bot.Release();
            yield return new WaitForSeconds(2f);
            film.End();
            p.keyboardEnabled = keys;
            Debug.Log($"[Prince] film over: {Time.time - from:0} s, {(boss && boss.Alive ? $"{100f * boss.hp / boss.maxHp:0}% left" : "beaten")}, hero hit {p.HitsTaken - hits} times, healed {healed}");
            Destroy(gameObject);
        }
    }
}
#endif
