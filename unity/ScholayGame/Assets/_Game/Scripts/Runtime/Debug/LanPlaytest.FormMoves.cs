#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario formmoves` (two players; also with --latency 30 --jitter 15 --loss 2): the guest plays 雅美, the host casts 白色精灵
    // 长颈鹿 on her, and her own machine taps J and holds it where she stands (nothing may charge), then runs to and fro holding J, then
    // K (YamiFormMoves.cs), through the same input messages as a player's keys. The host must have seen six darts gather, darts hit,
    // pulses of air and an enemy frozen; the guest must have drawn the same: the gallop, as many darts, each with its own tail of
    // particles, and the same number of pulses.
    public sealed partial class LanPlaytest
    {
        const float MovesTap = .6f, MovesStand = 1.4f, MovesStandUp = 2.4f, MovesJ = 3.4f, MovesJUp = 7f, MovesK = 8f, MovesKUp = 13f, MovesEnd = 14.4f, MovesLap = 1.3f;
        float movesGoAt = -1f, movesCastAt = -1f;
        int movesHung, movesTails, movesPulses, movesDrawn, movesTapDamage, movesStandDamage, movesDamage, movesFrozen;
        bool movesRun, movesCall, movesStray, movesTold, movesTapped, movesKPressed;
        string movesGuest;
        readonly List<Enemy> movesFoes = new();

        void HandleFormMoves(int sender, string kind, string payload)
        {
            if (LanSession.IsHost) { if (kind == "qa/moves-saw") movesGuest = payload; return; }
            if (sender == 0 && kind == "qa/moves-go") movesGoAt = Time.realtimeSinceStartup;
        }

        void WatchMoves()
        {
            int heads = 0;
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (!LanWorld.Seen(sr)) continue;
                string name = sr.sprite.name;
                if (name == YamiPracticeCombat.DartHead) heads++;
                movesRun |= name.StartsWith("giraffe-run_", StringComparison.Ordinal);
                movesCall |= name.StartsWith("giraffe-cast_", StringComparison.Ordinal);
            }
            movesHung = Mathf.Max(movesHung, heads);
            float t = Time.realtimeSinceStartup - movesGoAt;
            if (t > MovesStand + .5f && t < MovesStandUp && heads > 1) movesStray = true;
            var bursts = FindObjectsByType<FxBurstPlayer>(FindObjectsSortMode.None);
            movesTails = Mathf.Max(movesTails, bursts.Count(b => b.name == "FxBurst frost-wake"));
            movesPulses = FxBurst.Played.GetValueOrDefault("air-pulse"); movesDrawn = FxBurst.Played.GetValueOrDefault("air-draw");
        }
        string MovesSaw => $"{(movesHung >= 6 ? "6 darts" : movesHung + " darts only")}, {(movesTails >= 6 ? "with tails" : movesTails + " tails only")}, {(movesRun ? "gallop" : "no gallop")}, {(movesCall ? "call" : "no call")}, {(movesStray ? "charged standing" : "nothing charged standing")}, {movesDrawn} drawn in, {movesPulses} pulses";

        void DriveMoves(float t)
        {
            bool tap = t >= MovesTap && !movesTapped, k = t >= MovesK && !movesKPressed;
            movesTapped |= tap; movesKPressed |= k;
            float runs = t >= MovesJ - 1f && t < MovesKUp ? (int)((t - MovesJ + 1f) / MovesLap) % 2 == 0 ? 1f : -1f : 0f;
            LanWorld.TestInput(new Vector2(runs, 0f), fire: t >= MovesStand && t < MovesStandUp || t >= MovesJ && t < MovesJUp, fireTap: tap, melee: k, meleeHeld: t >= MovesK && t < MovesKUp);
        }

        void FormMovesTick(float now)
        {
            if (ordinal == 0) { FormMovesHost(now); return; }
            if (movesGoAt < 0f || movesTold) { LanWorld.TestInput(Vector2.zero); return; }
            WatchMoves(); DriveMoves(now - movesGoAt);
            if (now - movesGoAt < MovesEnd) return;
            movesTold = sentProof = true;
            LanSession.SendHost("qa/moves-saw", MovesSaw);
            LanSession.SendHost("qa/proof", "");
        }

        void FormMovesHost(float now)
        {
            LanWorld.TestInput(Vector2.zero);
            var level = FindAnyObjectByType<LevelDirector>();
            if (!level) return;
            var hero = LanWorld.ForSeat(1);
            if (stage == 0)
            {
                if (now - roomAt < 1.5f || !hero || !hero.IsAlive) return;
                if (hero.Def.id != "giraffe") { Fail($"seat 1 plays {hero.Def.id}, not 雅美"); return; }
                Enemy.AiPaused = true; level.ClearEnemies();
                LanWorld.ForSeat(0).Teleport(-7f, 1f, 1f); hero.Teleport(-1f, 2.6f, 1f);
                nextAdvance = now + 1.2f; stage = 1;
            }
            else if (stage == 1)
            {
                if (now < nextAdvance) return;
                level.ClearEnemies();
                if (!CastForm(hero, "giraffe.fumbo.transform.ult")) { Fail($"the host could not cast the form (state {hero.State})"); return; }
                movesCastAt = now; stage = 2;
            }
            else if (stage == 2)
            {
                if (!hero.Kit.Concealed) { if (now - movesCastAt > 8f) Fail("the guest never changed"); return; }
                foreach (var d in Campaign.AllEnemies())
                    if (d.prefix == "shieldmech")
                    {
                        foreach (float x in new[] { 3f, 4.6f, -3.2f }) level.SpawnCampaignEnemy(d, hero.X + x, hero.Body.depth);
                        break;
                    }
                movesGoAt = now + .8f; stage = 3;
            }
            else if (stage == 3)
            {
                if (now < movesGoAt) return;
                movesFoes.Clear();
                foreach (var e in Enemy.All) if (e && e.Alive) { e.hp = e.maxHp = 100000; movesFoes.Add(e); }
                movesGoAt = now; stage = 4;
                LanSession.Broadcast("qa/moves-go", "");
            }
            else if (stage == 4)
            {
                float t = now - movesGoAt;
                WatchMoves();
                int lost = movesFoes.Sum(e => 100000 - e.hp);
                if (t < MovesStand) movesTapDamage = lost; else if (t < MovesJ - 1f) movesStandDamage = lost - movesTapDamage; else if (t < MovesK) movesDamage = lost - movesTapDamage - movesStandDamage;
                movesFrozen = Mathf.Max(movesFrozen, movesFoes.Count(e => e && e.Frozen));
                if (t > MovesEnd + 6f) { Fail("the guest did not answer"); return; }
                if (t < MovesEnd + .3f || movesGuest == null) return;
                Debug.Log($"[LanTest] formmoves: the host drew {MovesSaw}; tap {movesTapDamage}, standing {movesStandDamage}, darts {movesDamage}, frozen {movesFrozen}. The guest drew {movesGuest}");
                if (movesHung < 6 || movesTails < 6 || movesPulses < 5 || movesDrawn < 2 || !movesRun || !movesCall || movesStray || movesTapDamage <= 0 || movesStandDamage > movesTapDamage || movesDamage < movesTapDamage * 5 || movesFrozen == 0)
                { Fail($"her two moves on the host: {MovesSaw}; tap {movesTapDamage}, standing {movesStandDamage}, darts {movesDamage}, frozen {movesFrozen}"); return; }
                if (movesGuest != MovesSaw) { Fail($"the guest drew {movesGuest}; the host {MovesSaw}"); return; }
                stage = 5; nextAdvance = now + .3f;
            }
            else
            {
                if (proofs.Count == count - 1 && now >= nextAdvance)
                {
                    nextAdvance = now + .3f;
                    LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                }
                if (finishAcks.Count == count - 1) Pass();
            }
        }
    }
}
#endif
