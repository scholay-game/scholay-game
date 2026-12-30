#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 狄罚's own moves (Enemy.Difa.cs).
    internal sealed class DifaCheck : BossCheck
    {
        protected override string Prefix => "difa";
        Enemy.DifaKit Kit => boss.Kit<Enemy.DifaKit>();
        protected override void Ready() { Kit.NoWheel(); Kit.HoldCheat(999f); Kit.ForceFlip = false; }
        protected override string Now => $"caught {Kit?.Catches}";

        /// He throws, the die comes up `face`; what he does next.
        IEnumerator Thrown(int face, List<string> after)
        {
            Kit.ForceFace = face;
            Do("throw");
            yield return null;
            for (float t = 0f; t < 14f; t += Time.deltaTime)
            {
                if (boss.State == EnemyState.Windup && boss.LastBossMove != "throw" && (after.Count == 0 || after[^1] != boss.LastBossMove)) after.Add(boss.LastBossMove);
                if (after.Count > 0 && Idle) break;
                yield return null;
            }
        }

        protected override IEnumerator Checks()
        {
            var said = new List<string>();
            for (int face = 1; face <= 6; face++)
            {
                yield return Fresh(-5f, Mid);
                Enemy.AiPaused = false; boss.HoldAttacksOf(60f);
                int hits = p.HitsTaken;
                var after = new List<string>();
                yield return Thrown(face, after);
                string want = face <= 2 ? "cane,slam" : face <= 4 ? "chips" : face == 5 ? "collect" : "sweep", got = string.Join(",", after);
                Check(got == want && Kit.LastFace == face && p.HitsTaken > hits, $"{face} pips: {got} (LastFace {Kit.LastFace}), {p.HitsTaken - hits} hits on one who stands still");
            }
            // ---- turned over
            yield return Fresh(-5f, Mid);
            Kit.ForceFlip = true; { var after = new List<string>(); Enemy.AiPaused = false; boss.HoldAttacksOf(60f); yield return Thrown(3, after); }
            Check(Kit.LastFace != 3 && Kit.LastFace > 0, $"the cane knocks: a 3 becomes a {Kit.LastFace}");

            // ---- 截胡: struck in the air it is a 1; the second time he sits down
            yield return Fresh(-4f, Mid);
            Enemy.AiPaused = false; boss.HoldAttacksOf(60f);
            Kit.ForceFace = 6; Do("throw");
            yield return Until(() => Kit.DieTarget, 2f);
            yield return Wait(.75f);
            bool struck = Strike(Kit.DieTarget); bool again = Kit.DieTarget && Strike(Kit.DieTarget);
            yield return Until(() => boss.State == EnemyState.Windup && boss.LastBossMove != "throw", 5f);
            Check(struck && !again && Kit.Catches == 1 && Kit.LastFace == 1 && boss.LastBossMove == "cane", $"截胡: struck in the air ({struck}), a six comes up {Kit.LastFace}, then {boss.LastBossMove}");
            yield return Over();
            Kit.ForceFace = 6; Do("throw");
            yield return Until(() => Kit.DieTarget, 2f);
            yield return Wait(.7f);
            Strike(Kit.DieTarget);
            yield return Until(() => Kit.Busted, 4f);
            float from = Time.time; yield return Wait(.6f);
            float taken = boss.Stats.Get(Stat.DamageTaken); string clip = boss.GetComponent<LayeredCharacterView>().clip.id; int hitsDown = p.HitsTaken;
            yield return Until(() => !Kit.Busted, 6f);
            float down = Time.time - from;
            yield return Wait(.1f);
            Check(clip == "difa-slump" && Mathf.Abs(taken - Enemy.OpeningTaken) < .01f && down is > 3f and < 4.2f && p.HitsTaken == hitsDown && Mathf.Abs(boss.Stats.Get(Stat.DamageTaken) - 1f) < .01f && Kit.Catches == 0,
                $"爆庄 after the second: {clip} for {down:0.0} s, takes ×{taken:0.00}, then as before");

            // ---- walking out of it
            yield return Fresh(-5f, Mid);
            int was = p.HitsTaken; Do("collect"); yield return Wait(.6f); p.Teleport(p.X, Enemy.LaneCentre(0), 1f); float x0 = boss.X;
            yield return Over(); Check(p.HitsTaken == was && Mathf.Abs(boss.X - x0) > 7f && Left("Attack warning") <= 1, $"追债, off his line: runs {Mathf.Abs(boss.X - x0):0.0}, {p.HitsTaken - was} hits");
            yield return Fresh(-5f, Mid);
            was = p.HitsTaken; Do("sweep"); yield return null; int six = Circles; var spent = new List<Vector2>();
            {   // stands on the last place, walks to the first when it has gone off
                var all = Hazard.All.Where(h => h && h.Owner == boss).ToList();
                var order = new List<Hazard>(all);
                Vector2 At(Hazard h) => new(h.X, h.Depth);
                p.Teleport(At(order[5]).x, At(order[5]).y, 1f); var first = At(order[0]);
                int fired = Hazard.Fired; yield return Until(() => Hazard.Fired > fired, 4f); yield return Wait(.12f);   // the first of them
                p.Teleport(first.x, first.y, 1f);
                yield return Over();
            }
            Check(six == 6 && p.HitsTaken == was && Left("Room dims") <= 1, $"通杀: {six} places, {p.HitsTaken - was} hits on one who goes to a place already spent");

            // ---- 出老千
            yield return Fresh(-1.8f, Mid);
            Kit.HoldCheat(0f); Enemy.AiPaused = false; boss.HoldAttacksOf(60f);
            float side = Mathf.Sign(boss.X - p.X); was = p.HitsTaken; float facing = p.Facing;
            for (int i = 0; i < 7; i++) { Blow(10); yield return Wait(.08f); }
            yield return Until(() => boss.LastBossMove == "cheat" && boss.State == EnemyState.Strike, 3f);
            float now = Mathf.Sign(boss.X - p.X);
            yield return Over();
            Check(boss.LastBossMove == "cheat" && now == -facing && p.HitsTaken == was + 1, $"出老千: struck over and over he comes out behind the hero ({side} → {now}), {p.HitsTaken - was} hits");

            // ---- 轮盘: standing still is hit, following the pair is not; nothing hurts him
            foreach (bool follows in new[] { false, true })
            {
                yield return Fresh(-4f, Mid);
                Do("wheel");
                yield return Until(() => Kit.Spinning, 4f);
                was = p.HitsTaken; int hp = boss.hp; Blow(5000); bool safe = boss.hp == hp; from = Time.time; var pairs = new HashSet<int>();
                while (Kit.Spinning && Time.time - from < 9f)
                {
                    pairs.Add(Kit.SafePair);
                    if (follows)
                    {
                        float best = 99f, bx = p.X, bd = p.Depth;
                        for (int s = 0; s < 6; s++)
                        {
                            if (s % 3 != Kit.SafePair) continue;
                            float a = s * 60f * Mathf.Deg2Rad, x = Kit.WheelX + Mathf.Sin(a) * 3.6f, d = Kit.WheelD + Mathf.Cos(a) * 1.5f, far = Mathf.Abs(x - p.X) + Mathf.Abs(d - p.Depth);
                            if (far < best) { best = far; bx = x; bd = d; }
                        }
                        Walk(bx, bd);
                    }
                    yield return null;
                }
                p.autoMove = Vector2.zero;
                Check(safe && pairs.Count == 3 && (follows ? p.HitsTaken == was : p.HitsTaken > was) && Time.time - from is > 5f and < 6.2f,
                    $"轮盘 {Time.time - from:0.0} s, the hero {(follows ? "walks with the safe pair" : "stands still")}: {p.HitsTaken - was} hits; unhurt meanwhile ({safe})");
            }
            // ---- it comes at 40 %, and two dice from there
            yield return Fresh(-5f, Mid);
            boss.Kit<Enemy.DifaKit>().WheelAgain(); Enemy.AiPaused = false; boss.HoldAttacksOf(60f);
            boss.hp = (int)(boss.maxHp * .395f);
            yield return Until(() => Kit.Spinning, 4f); bool came = Kit.Spinning;
            yield return Until(() => !Kit.Spinning, 9f); yield return Over();
            boss.HoldAttacksOf(60f); Do("throw");
            int two = 0; for (float t = 0f; t < 1.6f; t += Time.deltaTime) { two = Mathf.Max(two, Kit.DiceOut); yield return null; }
            Check(came && two == 2, $"at 40 % the wheel comes ({came}), then {two} dice at once");
            // ---- beaten with everything out
            Kit.ForceFace = 6; yield return Wait(2f);
            boss.hp = 1; Blow(9999); yield return Wait(2.2f);
            Check(Left("Difa's die") + Left("Difa's chip") + Left("Difa's wheel") + Left("Room dims") == 0 && Hazard.All.Count == 0 && !Enemy.AttackTargets.Any(t => t && t.name == "Boss part"), $"beaten: {Left("Difa's die")} dice, {Left("Difa's chip")} chips, {Left("Difa's wheel")} wheels, {Left("Room dims")} shades, {Hazard.All.Count} circles, {Enemy.AttackTargets.Count(t => t && t.name == "Boss part")} parts left");
        }

        protected override IEnumerator Moves()
        {
            Enemy.AiPaused = false; boss.HoldAttacksOf(999f);
            IEnumerator Next(int face) { Kit.ForceFace = face; Do("throw"); yield return Until(() => boss.State == EnemyState.Windup && boss.LastBossMove != "throw", 5f); }
            Say("掷出 1：手杖一敲，接拍桌，往后退");
            yield return Next(1); yield return Wait(.45f); yield return Go(p.X - 6f, p.Depth, 1.3f);
            yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.5f);
            Say("掷出 3：筹码弹幕，走出圈");
            p.Teleport(boss.X - 5f, Mid, 1f); yield return Next(3); yield return Wait(.5f); yield return Go(p.X - 5f, p.Depth, .9f);
            yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.6f);
            Say("掷出 5：追债，换线");
            p.Teleport(boss.X - 6f, Mid, 1f); yield return Next(5); yield return Wait(.55f); yield return Go(p.X, Enemy.LaneCentre(0), .5f);
            yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.5f);
            Say("掷出 6：通杀，等第一处炸过走过去");
            boss.Teleport(Centre + 2f, Mid); p.Teleport(Centre - 3f, Mid, 1f); level.SnapCamera(); yield return Next(6); yield return null;
            {
                var order = Hazard.All.Where(h => h && h.Owner == boss).ToList(); var first = order.Count > 0 ? new Vector2(order[0].X, order[0].Depth) : new Vector2(p.X, p.Depth);
                float side = p.X < first.x ? -1f : 1f; int fired = Hazard.Fired;
                yield return Go(first.x + side * 2.9f, first.y, Mathf.Min(1.3f, 1.3f));
                yield return Until(() => Hazard.Fired > fired, 3f); yield return Wait(.08f);
                yield return Go(first.x, first.y, 1.2f);
            }
            yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.6f);
            Say("掷出 2，手杖敲地，骰子翻成别的");
            Kit.ForceFlip = true; p.Teleport(boss.X - 6f, Mid, 1f); yield return Next(2); Kit.ForceFlip = false; yield return Go(p.X - 3f, Enemy.LaneCentre(0), .8f);
            yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.5f);
            Say("出老千：贪刀，闪到背后一敲");
            p.Teleport(boss.X - 1.8f, Mid, 1f); Kit.HoldCheat(0f);
            yield return Beat(2.2f, 3000, () => boss.LastBossMove == "cheat" && boss.State == EnemyState.Windup);
            yield return Over(); Kit.HoldCheat(999f); boss.HoldAttacksOf(999f); yield return Wait(.6f);
            Say("截胡两次，爆庄");
            for (int i = 0; i < 2; i++)
            {
                p.Teleport(boss.X - 3.2f, boss.Depth, 1f); Kit.ForceFace = 6; Do("throw");
                yield return Until(() => Kit.DieTarget, 2f);
                for (float t = 0f; t < .8f && Kit.DieTarget; t += Time.deltaTime) { Walk(Kit.DieTarget.X - .8f, Kit.DieTarget.Depth); yield return null; }
                p.autoMove = Vector2.zero; p.autoFirePress = true; yield return Wait(.06f); Strike(Kit.DieTarget);
                if (i == 0) { yield return Until(() => boss.LastBossMove == "cane" && boss.State == EnemyState.Windup, 4f); yield return Go(p.X - 5f, p.Depth, 1.4f); yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.3f); }
            }
            yield return Until(() => Kit.Busted, 4f); yield return Wait(.3f);
            yield return Go(boss.X - 1.7f, boss.Depth, .5f); yield return Beat(2f, 12000);
            yield return Until(() => !Kit.Busted, 4f); boss.HoldAttacksOf(999f); yield return Wait(.5f);
            Say("轮盘，跟着没烧起来的那两块走");
            boss.Teleport(Centre, Mid); p.Teleport(Centre - 4f, Mid, 1f); level.SnapCamera(); Do("wheel");
            yield return Until(() => Kit.Spinning, 4f);
            while (Kit.Spinning)
            {
                float best = 99f, bx = p.X, bd = p.Depth;
                for (int s = 0; s < 6; s++)
                {
                    if (s % 3 != Kit.SafePair) continue;
                    float a = s * 60f * Mathf.Deg2Rad, x = Kit.WheelX + Mathf.Sin(a) * 3.6f, d = Kit.WheelD + Mathf.Cos(a) * 1.5f, far = Mathf.Abs(x - p.X) + Mathf.Abs(d - p.Depth);
                    if (far < best) { best = far; bx = x; bd = d; }
                }
                Walk(bx, bd); yield return null;
            }
            p.autoMove = Vector2.zero;
            yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.5f);
            Say("血低了：一次两颗");
            boss.hp = (int)(boss.maxHp * .3f); p.Teleport(boss.X - 5.5f, Mid, 1f);
            Kit.ForceFace = 3; Do("throw");
            yield return Until(() => boss.State == EnemyState.Windup && boss.LastBossMove != "throw", 6f);
            yield return Go(p.X - 5f, p.Depth, 1.2f); yield return Wait(4f);
        }

        /// A hero who knows him walks to the die while it is in the air and strikes it, now and then.
        protected override void Play(CampaignBot bot)
        {
            if (!Kit?.DieTarget) { tried = false; return; }
            if (!tried) { tried = true; goes = Random.value < .35f; }
            if (!goes || bot.Doing == "evade") return;
            var die = Kit.DieTarget;
            Walk(die.X - Mathf.Sign(die.X - p.X) * .9f, die.Depth);
            if (Mathf.Abs(die.X - p.X) < 1.5f && Mathf.Abs(die.Depth - p.Depth) < .5f) { p.autoFirePress = true; }
        }
        bool tried, goes;
    }
}
#endif
