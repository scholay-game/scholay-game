#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario prince` (with --shots <dir>): in the first maze room the host has 王子 (Enemy.Prince.cs) mark one hero and
    // charge, then mark two and charge both, sweep the floor, keep everyone in detention, kneel and rise. Every machine
    // films it, and every guest must see the most rings at once, the gold line, the floor light, the dark and his clips.
    public sealed partial class LanPlaytest
    {
        string princeHost;
        readonly HashSet<string> princeSeen = new();
        int princeRings, ringsAroundMe;
        SpriteRenderer myRing;
        float myRingSeen = -9f, myRingAway;

        /// Every frame, on every machine: which of his pictures are on the screen.
        void PrinceWatch()
        {
            if (Application.isBatchMode && Camera.main) Camera.main.orthographicSize = 5.4f;   // the picture a player has (CameraFit)
            int rings = 0;
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (!LanWorld.Seen(sr)) continue;
                string n = sr.sprite.name;
                if (n == "prince-call-ring") rings++;
                if (n.StartsWith("fxlib-prince-ring-0", System.StringComparison.Ordinal)) { if (sr != myRing) RingStarts(sr); }   // its first quarter: a busy machine misses the very start
                else if (sr == myRing) myRing = null;
                foreach (string part in new[] { "prince-ring", "prince-ring-fire-back", "prince-ring-fire-mid", "prince-ring-fire-front", "prince-ground-arc", "prince-tip-sparks", "prince-rise-slash", GoldFlash.HaloName })
                    if (n.Contains(part)) princeSeen.Add(part);
            }
            foreach (var view in FindObjectsByType<LayeredCharacterView>(FindObjectsSortMode.None))
                if (view.clip && view.clip.id is "prince-call" or "prince-pounce" or "prince-thrust" or "prince-lash" or "prince-pant" or "prince-rise") princeSeen.Add(view.clip.id);
            princeRings = Mathf.Max(princeRings, rings);
        }

        /// A ring has begun: when it is around this machine's own hero, all of 王子 has to be in its picture.
        void RingStarts(SpriteRenderer ring)
        {
            var world = FindAnyObjectByType<LanWorld>();
            var at = ring.transform.position;
            if (!world || Mathf.Abs(world.ViewX - at.x) > .4f || Mathf.Abs(world.ViewDepth - DepthBody.DepthAt(at.y)) > .6f) return;
            foreach (var view in FindObjectsByType<LayeredCharacterView>(FindObjectsSortMode.None))
            {
                if (!view.clip || view.clip.id != "prince-lash") continue;
                myRing = ring; ringsAroundMe++;
                Debug.Log($"[LanTest] prince: ring {ringsAroundMe} around this machine's hero, first seen at {ring.sprite.name}");
                myRingSeen = Time.time; myRingAway = world.ViewDepth > 3f ? -1f : 1f;
                var feet = view.transform.position;
                if (!Enemy.AllInView(feet.x, feet.y, world.ViewDepth)) Fail($"prince: part of him is outside the picture as he starts the ring around this hero (feet {feet.x:0.0}, {feet.y:0.0}; camera {Camera.main.transform.position.x:0.0})");
                return;
            }
        }

        /// This machine's own hero in 罚站: it runs out of every other ring drawn around it, and stands still in the rest.
        Vector2 PrinceInput()
        {
            float t = Time.time - myRingSeen;
            return windupFilm && windupFilm.StepName == "detention" && ringsAroundMe % 2 == 1 && t > .05f && t < .8f ? new Vector2(0f, myRingAway) : Vector2.zero;
        }

        string PrinceSeen() => $"rings {princeRings}, " + string.Join(" ", princeSeen.OrderBy(s => s, System.StringComparer.Ordinal));

        IEnumerator StagePrince(LevelDirector level)
        {
            void Say(string name) { windupFilm.Step(name); LanSession.Broadcast("qa/windup-step", name); }
            bool paused = Enemy.AiPaused, god = Dev.God;
            Dev.SetGod(false);
            var heroes = level.Heroes.Where(h => h).ToArray();
            foreach (var h in heroes) { h.maxHp = 100000; h.Heal(); h.ClearFollowers(); }
            float centre = Mathf.Clamp(18f, LevelDirector.PlayerMinX + 8f, LevelDirector.PlayerMaxX - 8f);
            void Place()
            {
                for (int i = 0; i < heroes.Length; i++)
                { heroes[i].Teleport(centre - 1.5f + i * 1.6f, Enemy.LaneCentre(i % 2 == 0 ? 0 : 2), 1f); heroes[i].Heal(); }
            }
            Place();
            Say("start");
            Enemy.AiPaused = true;
            var boss = level.SpawnBoss(centre + 6f, Enemy.LaneCentre(1), "prince");
            boss.maxHp = boss.hp = 1000000;
            yield return new WaitForSeconds(1.5f);
            IEnumerator Do(string name, BossMoveKind kind, float seconds)
            {
                Say(name);
                Enemy.AiPaused = false;
                boss.BeginBossMove(System.Array.Find(boss.bossDef.moves, m => m.kind == kind));
                if (kind == BossMoveKind.Charge) { boss.CrouchEnds = Enemy.Crouch.Run; boss.RunsLeft = name == "charge-two" ? 1 : 0; }
                yield return new WaitForSeconds(seconds);
            }
            yield return Do("mark-one", BossMoveKind.Mark, 1.4f);
            yield return Do("charge", BossMoveKind.Charge, 2.6f);
            Enemy.AiPaused = true; Place(); boss.Teleport(centre + 6f, Enemy.LaneCentre(0));
            yield return Do("lash", BossMoveKind.Lash, 2f);
            Enemy.AiPaused = true; Place(); boss.Teleport(centre + 5f, Enemy.LaneCentre(1));
            yield return Do("stabs", BossMoveKind.Stabs, 2.2f);
            Enemy.AiPaused = true; Place(); boss.Teleport(centre + 5f, Enemy.LaneCentre(1));
            var ringed = new HashSet<PlayerController>();
            Say("detention");
            Enemy.AiPaused = false;
            boss.BeginBossMove(System.Array.Find(boss.bossDef.moves, m => m.kind == BossMoveKind.Detention));
            yield return null;
            boss.RingsLeft = 5;   // one for each of four heroes
            for (float t = 0f; t < 9f; t += Time.deltaTime) { if (boss.Drawing(out _, out _)) ringed.Add(boss.Ringed); yield return null; }
            if (ringed.Count < Mathf.Min(heroes.Length, 4)) Fail($"prince: 罚站 drew rings around {ringed.Count} of {heroes.Length} heroes");
            Enemy.AiPaused = true; Place(); boss.Teleport(centre + 3f, Enemy.LaneCentre(1));
            Say("kneel");
            boss.Kneel();
            yield return new WaitForSeconds(6f);
            Place(); boss.Teleport(centre + 6f, Enemy.LaneCentre(1));
            yield return new WaitForSeconds(.5f);
            yield return Do("mark-two", BossMoveKind.Mark, 1.4f);
            yield return Do("charge-two", BossMoveKind.Charge, 4f);
            // the two stand at the two edges of the floor: one run each, and both are hit
            string missed = string.Join(" ", heroes.Take(2).Where(h => h.Hp >= h.maxHp).Select(h => h.name));
            if (missed != "") Fail($"prince: a marked hero was not run at ({missed})");
            Enemy.AiPaused = true;
            Say("end");
            level.ClearEnemies();
            yield return new WaitForSeconds(.6f);
            Enemy.AiPaused = paused; Dev.SetGod(god);
            if (ringsAroundMe == 0) Fail("prince: no ring began around the host's hero");
            princeHost = PrinceSeen();
            windupFilm.End();
            LanSession.Broadcast("qa/windup-end", "");
        }
    }
}
#endif
