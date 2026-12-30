#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario pace` (主创 12-24: 攻速 and the bullet attribute on K and the 速射, 联机). Every guest's hero in turn, from its
    // own machine, before one enemy that stands still: its K chain and its first 速射, plain, then with 攻速 +30% and 火 3 put
    // on by the host. The host times what it runs, reads the damage and the lamps; the guests must draw the same moves for as
    // long, the same blocks over the head, the round's colour on what flies and the same damage.
    public sealed partial class LanPlaytest
    {
        static readonly string[] PaceSteps = { "K", "K +30% 火3", "速射", "速射 +30% 火3" };
        int paceStep = -1, paceTold, paceHurt, paceHurtHost, paceTap;
        Enemy paceDummy;
        float paceAt, paceEndAt = -1f, paceFrom = -1f, paceUntil, paceClipFrom = -1f, paceClipTo, paceHostSpan;
        bool paceDone, paceCast;
        string paceHostClips, paceHostBlocks, paceHostColours;
        readonly Dictionary<string, float> paceClips = new(), paceBlocks = new(), paceColours = new();
        readonly Dictionary<int, float> paceTook = new();
        readonly HashSet<int> paceAgreed = new();
        readonly object pacePace = new();

        [Serializable] sealed class PaceHit { public int value, victim = -1; }   // what the check reads of world.hit

        void HandlePace(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/pace-same" && payload == paceStep.ToString()) paceAgreed.Add(sender);
                if (kind == "qa/pace-differs") Fail($"seat {sender}: {payload}");
                return;
            }
            if (sender != 0) return;
            if (kind == "world.hit" && JsonUtility.FromJson<PaceHit>(payload) is { victim: < 0 } hit) paceHurt += hit.value;
            if (kind == "qa/pace-go") PaceBegin(int.Parse(payload), Time.realtimeSinceStartup);
            if (kind == "qa/pace-end" && payload.Split('|') is { Length: 6 } told && told[0] == paceStep.ToString())
            {
                paceHostClips = told[1]; paceHostBlocks = told[2]; paceHostColours = told[3]; paceHurtHost = int.Parse(told[4]);
                paceHostSpan = float.Parse(told[5], CultureInfo.InvariantCulture);
                paceEndAt = Time.realtimeSinceStartup;
            }
        }

        void PaceBegin(int step, float now)
        {
            paceStep = step; paceAt = now; paceEndAt = paceFrom = -1f; paceHurt = paceTap = 0; paceDone = paceCast = false; paceClipFrom = -1f; paceClipTo = 0f;
            paceClips.Clear(); paceBlocks.Clear(); paceColours.Clear();
        }

        static void PaceAdd(Dictionary<string, float> to, string what) { to.TryGetValue(what, out float t); to[what] = t + Time.unscaledDeltaTime; }

        // the move's own clips, and how long it is from the first to the last of them. Not the sum of them: 热烈 stands for two or
        // three frames between her bolts, too short for the snapshots. Standing, also with the gun up (move-…), is no move.
        void PaceClip(int seat, float now)
        {
            if (LanWorld.TestSeatClip(seat) is not { } clip || clip.Contains("idle") || clip.StartsWith("move-")) return;
            PaceAdd(paceClips, clip);
            if (paceClipFrom < 0f) paceClipFrom = now;
            paceClipTo = now;
        }
        float PaceSpan => paceClipFrom < 0f ? 0f : paceClipTo - paceClipFrom;

        // the seat's own machine: K tapped for a second and a half, or J held (连点辅助) until the shots are gone
        void PaceDrive(float now)
        {
            int seat = paceStep / PaceSteps.Length + 1, what = paceStep % PaceSteps.Length;
            float t = now - paceAt - .5f;
            if (paceStep < 0 || seat != LanSession.LocalSeat || t < 0f || paceEndAt >= 0f) { LanWorld.TestInput(Vector2.zero); return; }
            if (what < 2) LanWorld.TestInput(Vector2.zero, melee: t < 1f && paceTap++ % 6 == 0);
            else LanWorld.TestInput(Vector2.zero, fire: t > .8f && t < 9f);
        }

        void PaceTick(float now)
        {
            if (ordinal == 0) { PaceHost(now); return; }
            PaceDrive(now);
            if (paceStep < 0 || paceDone) return;
            int seat = paceStep / PaceSteps.Length + 1;
            var world = LanWorld.Current;
            if (!world) return;
            if (paceEndAt < 0f) PaceClip(seat, now);   // as long as the host counts
            if (world.ReplicaBlocks(seat) is { Length: > 0 } blocks) PaceAdd(paceBlocks, blocks);
            foreach (string c in world.ReplicaColours().Select(AmKey).Distinct().ToList()) PaceAdd(paceColours, c);
            if (paceEndAt < 0f || now - paceEndAt < .6f) return;
            paceDone = true;
            string step = $"seat {seat}'s {PaceSteps[paceStep % PaceSteps.Length]}", wrong = null;
            float there = paceHostSpan, here = PaceSpan;
            if (Mathf.Abs(there - here) > .2f) wrong = $"the move ran {there:0.00} s on the host and {here:0.00} s here";
            foreach (var c in PaceRead(paceHostClips)) if (c.Value > .15f && !paceClips.ContainsKey(c.Key)) wrong ??= $"the clip {c.Key} was never here";
            // (world.hit goes out unacknowledged: one may be lost)
            foreach (var b in PaceRead(paceHostBlocks)) if (b.Value > .25f && !paceBlocks.ContainsKey(b.Key)) wrong ??= $"the blocks 「{b.Key}」 were never here";
            static int[] Ch(string k) => k.Split('.').Select(int.Parse).ToArray();
            foreach (var c in PaceRead(paceHostColours))
                if (c.Value > .08f && !paceColours.Keys.Any(k => { var a = Ch(c.Key); var b = Ch(k.Replace(',', '.')); return Enumerable.Range(0, 3).All(i => Mathf.Abs(a[i] - b[i]) <= 1); }))
                    wrong ??= $"the colour {c.Key} was never here";
            if (paceHurt > paceHurtHost || paceHurt < paceHurtHost * .9f) wrong ??= $"{paceHurt} damage shown here, {paceHurtHost} dealt";
            string seen = $"{step}: {here:0.00} s (host {there:0.00}), blocks {Shown(paceBlocks)}, {paceHurt} damage (host {paceHurtHost})";
            if (wrong != null) { LanSession.SendHost("qa/pace-differs", $"{step}: {wrong}"); Fail($"{wrong}; {seen}"); return; }
            Debug.Log($"[LanTest] pace: {seen}");
            LanSession.SendHost("qa/pace-same", paceStep.ToString());
            if (paceStep == (count - 1) * PaceSteps.Length - 1) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }

        static Dictionary<string, float> PaceRead(string told) =>
            (told ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=')).Where(x => x.Length == 2)
            .ToDictionary(x => x[0], x => float.Parse(x[1], CultureInfo.InvariantCulture));

        void PaceHost(float now)
        {
            var level = FindAnyObjectByType<LevelDirector>();
            if (!level) return;
            LanWorld.TestInput(Vector2.zero);
            if (stage == 0)
            {
                if (now - roomAt < 1.5f) return;
                for (int seat = 0; seat < count; seat++) if (LanWorld.ForSeat(seat) is not { IsAlive: true }) return;
                Enemy.AiPaused = true;
                AmmoTuning.StepSingle = AmmoTuning.StepSpread = 10f;   // every shot triggers
                CombatEvents.Hit += e => { if (e.target is Enemy) paceTold += e.damage; };
                stage = 1; nextAdvance = now + .5f;
            }
            else if (stage == 1)
            {
                if (now < nextAdvance) return;
                int next = paceStep + 1;
                if (next >= (count - 1) * PaceSteps.Length) { stage = 3; return; }
                int seat = next / PaceSteps.Length + 1, what = next % PaceSteps.Length;
                var hero = LanWorld.ForSeat(seat);
                level.ClearEnemies();
                for (int s = 0; s < count; s++) LanWorld.ForSeat(s).Teleport(CampTrainingRange.Line.x - (s == seat ? 0f : 5f + s * .5f), CampTrainingRange.Line.y, 1f);
                // the open yard of the training range; 热烈's falling bolts come down close round her
                paceDummy = level.SpawnEnemy(hero.X + (what < 2 || hero.Def.id == "zebra" ? 1.2f : 2.4f), hero.Depth, 900000);
                hero.Stats.RemoveSource(pacePace); hero.Rounds.Dev.Clear(); hero.autoTapAssist = true;
                if (what % 2 == 1) { hero.Stats.Add(StatMod.Pct(Stat.AttackSpeed, .3f), pacePace); hero.Rounds.Dev[AmmoAffix.Fire] = 3; }
                hero.Rounds.Reset();
                paceAgreed.Clear(); PaceBegin(next, now); paceTold = 0;
                LanSession.Broadcast("qa/pace-go", next.ToString());
                stage = 2;
            }
            else if (stage == 2)
            {
                int seat = paceStep / PaceSteps.Length + 1, what = paceStep % PaceSteps.Length;
                var hero = LanWorld.ForSeat(seat);
                if (!hero) { Fail($"seat {seat}'s hero is gone"); return; }
                if (paceEndAt >= 0f)
                {
                    if (paceAgreed.Count == count - 1) { nextAdvance = now + .6f; stage = 1; }
                    else if (now - paceEndAt > 9f) Fail($"only {paceAgreed.Count} guests answered for step {paceStep}");
                    return;
                }
                if (what >= 2 && !paceCast && now - paceAt > .4f)
                {
                    paceCast = true;
                    string id = PracticeSkillBook.GuideId(hero.Def.id, 2, 1);
                    var skill = hero.Kit is YamiKit yami ? yami.TestSkill(id) : hero.Kit.PracticeSkill(id);
                    if (skill == null) { Fail("no " + id); return; }
                    skill.ReadyAt = 0f;
                    if (!hero.UseSkillForTest(skill)) { Fail($"{id} was not cast"); return; }
                }
                bool on = what < 2 ? hero.State == PlayerState.Melee : hero.Supply != null && hero.Supply.SupplyRemaining < hero.Supply.SupplyCapacity;
                if (hero.GetComponent<MagazineHint>() is { } hint && hint.Blocks is { Length: > 0 } lit) PaceAdd(paceBlocks, lit);
                foreach (string c in LanVisual.Active.Where(v => v && v.Sprites != null).SelectMany(v => v.Sprites).Where(r => r && r.enabled && r.color.a > .95f)
                             .Select(r => AmKey(r.color).Replace(',', '.')).Distinct().ToList()) PaceAdd(paceColours, c);
                // as the guests count them: the whole step, with the last shot's motion after the supply is gone
                PaceClip(seat, now);
                if (on)
                {
                    if (paceFrom < 0f) paceFrom = now;
                    paceUntil = now;
                }
                if (paceFrom < 0f) { if (now - paceAt > 8f) Fail($"seat {seat}'s {PaceSteps[what]} never began"); return; }
                if (now - paceUntil < 2.5f) return;   // what still flies and burns
                string stood = paceDummy ? $"the enemy {paceDummy.Body.x - hero.X:0.0} m off, depth {paceDummy.Body.depth - hero.Depth:0.0}, alive {paceDummy.Alive}" : "the enemy is gone";
                level.ClearEnemies();
                paceEndAt = now;
                paceTook[paceStep] = paceUntil - paceFrom;
                Debug.Log($"[LanTest] pace: seat {seat} {hero.Def.id} {PaceSteps[what]}: {paceTook[paceStep]:0.00} s, {paceTold} damage, blocks {Shown(paceBlocks)}, colours {Told(paceColours)}, clips {Shown(paceClips)}; {stood}");
                // (元素陨落 comes down at random places)
                if (paceTold <= 0 && !(what >= 2 && hero.Def.id == "zebra")) { Fail($"seat {seat}'s {PaceSteps[what]} hurt nobody ({stood})"); return; }
                if (what % 2 == 1)
                {
                    float faster = paceTook[paceStep - 1] / Mathf.Max(.01f, paceTook[paceStep]);
                    if (faster is < 1.12f or > 1.45f) { Fail($"seat {seat}'s {PaceSteps[what]} went ×{faster:0.00}, not about ×1.3"); return; }
                    if (paceBlocks.Count == 0) { Fail($"seat {seat}'s {PaceSteps[what]} lit no block"); return; }
                }
                LanSession.Broadcast("qa/pace-end", $"{paceStep}|{Told(paceClips)}|{Told(paceBlocks)}|{Told(paceColours)}|{paceTold}|{PaceSpan.ToString("0.000", CultureInfo.InvariantCulture)}");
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
