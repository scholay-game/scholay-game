#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 讲解员机甲's own moves (Enemy.Concierge.cs).
    internal sealed class ConciergeCheck : BossCheck
    {
        protected override string Prefix => "concierge";
        Enemy.ConciergeKit Kit => boss ? boss.Kit<Enemy.ConciergeKit>() : null;
        protected override string Now => Kit == null ? "" : $"copies {Kit.Copies}, fangs {Kit.Fanged}, cracks {Kit.Cracked:0.00}";
        string Clip => boss.GetComponent<LayeredCharacterView>().clip.id;
        int Shadows => FindObjectsByType<ContactShadow>(FindObjectsSortMode.None).Count(s => s.Caster && s.Caster.GetComponent<Enemy>());

        /// So far from it on the room's side (behind it there may be a door, and this room's are open).
        float Inside(float far) => boss.X + (boss.X > Centre ? -far : far);

        /// Its face changes and the tour of the room runs; the hero stands, or jumps each sweep.
        IEnumerator Turn(bool jumps, bool say = false)
        {
            boss.HoldAttacksOf(60f);
            boss.hp = Mathf.RoundToInt(boss.maxHp * .45f); Enemy.AiPaused = false;
            yield return Until(() => boss.Transforming, 3f); yield return Until(() => Kit.Touring, 8f);
            if (say) Say("全景导览，跳着躲");
            while (Kit.Touring) { if (jumps) Hop(); yield return null; }
        }
        void Hop()
        {
            if (Kit == null || !Kit.SweepAt(out float d, out float soon) || soon > 0f || p.Body.height > .05f) return;
            float gap = Mathf.Abs(d - p.Depth);
            if (gap < 2.6f && gap > .5f) p.autoJumpPress = true;
        }

        protected override IEnumerator Checks()
        {
            // ---- three of it, one with a shadow
            yield return Fresh(-5f, Mid);
            int one = Shadows; Do("project"); yield return Over();
            float apart = Mathf.Min(Mathf.Abs(Kit.CopyAt(0).y - boss.Depth) + Mathf.Abs(Kit.CopyAt(0).x - boss.X), Mathf.Abs(Kit.CopyAt(1).y - boss.Depth) + Mathf.Abs(Kit.CopyAt(1).x - boss.X));
            Check(Kit.Copies == 2 && Shadows == one && apart > 1.2f && Left("Concierge's hologram") == 2, $"投影分身: {Kit.Copies} holograms, {Shadows} shadow(s) as before ({one}), the nearest {apart:0.0} away");
            // ---- one struck: it breaks, the body is not touched, a small beam after
            int hp = boss.hp, was = p.HitsTaken; var at = Kit.CopyAt(0); p.Teleport(at.x + (at.x - 2.5f > LevelDirector.PlayerMinX ? -2.5f : 2.5f), at.y, 1f); yield return null; yield return null;
            Strike(Kit.CopyTarget(0)); int left = Kit.Copies; yield return Wait(1.1f);
            Check(left == 1 && boss.hp == hp && p.HitsTaken == was + 1, $"one struck: {left} left, the body lost {hp - boss.hp}, its beam hits {p.HitsTaken - was} on the line");
            // ---- 讲解光束: on the row it goes to, and on the other side
            foreach (int way in new[] { 1, -1 })
            {
                int[] got = new int[2];
                for (int side = 0; side < 2; side++)
                {
                    yield return Fresh(-6f, Mid);
                    p.Teleport(p.X, Mid + (side == 0 ? way : -way) * 2f, 1f); was = p.HitsTaken;
                    Kit.ForceWay = way; Do("beam"); yield return Over(); got[side] = p.HitsTaken - was;
                }
                Check(got[0] == 1 && got[1] == 0 && Left("Concierge's beam") == 0, $"讲解光束 {(way > 0 ? "away" : "towards")}: {got[0]} on the row it sweeps to, {got[1]} on the other");
            }
            // ---- all three, one after another
            yield return Fresh(-6f, Mid); Do("project"); yield return Over(); Enemy.AiPaused = false; boss.HoldAttacksOf(60f); Do("beam"); int most = 0; float t0 = Time.time, first = -1f, last = 0f;
            while (Time.time - t0 < 6f && !(Idle && Kit.BeamsOut == 0)) { int n = Kit.BeamsLit; if (n > 0) { if (first < 0f) first = Time.time - t0; last = Time.time - t0; } most = Mathf.Max(most, n); yield return null; }
            Check(most is 1 or 2 && last - first > 1.4f, $"three beams: from {first:0.00} to {last:0.00} s, at most {most} at once");
            // ---- 导览冲刺
            yield return Fresh(-5f, Mid);
            was = p.HitsTaken; Do("dash"); yield return Over(); int hit = p.HitsTaken - was;
            yield return Fresh(-5f, Mid);
            was = p.HitsTaken; Do("dash"); yield return Wait(.68f); p.Teleport(p.X, p.Depth > 3f ? p.Depth - 1.8f : p.Depth + 1.8f, 1f); yield return Over();
            Check(hit == 1 && p.HitsTaken == was && Left("Attack warning") <= 1, $"导览冲刺: {hit} on its line, {p.HitsTaken - was} off it");

            // ---- the face changes: the tour
            foreach (bool jumps in new[] { false, true })
            {
                yield return Fresh(-3f, Mid);
                was = p.HitsTaken; float from = 0f; StartCoroutine(Turn(jumps)); yield return Until(() => Kit.Touring, 9f); from = Time.time; yield return Wait(1.6f);
                hp = boss.hp; Blow(5000); int lost = hp - boss.hp, copies = Kit.Copies; bool broke = copies > 0 && Strike(Kit.CopyTarget(0)) && Kit.Copies < copies;
                yield return Until(() => !Kit.Touring, 9f);
                Check(Kit.Fanged && lost == 0 && !broke && copies == 2 && Time.time - from is > 6f and < 8.5f && (jumps ? p.HitsTaken - was <= 1 : p.HitsTaken - was >= 3), $"全景导览 {Time.time - from:0.0} s: a blow takes {lost}, {copies} holograms stay ({!broke}); the hero {(jumps ? "jumps" : "stands")}: {p.HitsTaken - was} hits");
                yield return Until(() => Idle, 3f);
            }
            // ---- 长臂擒拿: held a second and thrown; struggling; a jump
            IEnumerator Close() { yield return Until(() => Idle, 6f); boss.HoldAttacksOf(60f); yield return Until(() => Kit.BeamsOut == 0 && Idle && p.State == PlayerState.Free, 5f); p.Heal(); p.Teleport(Inside(2.4f), boss.Depth, 1f); yield return Wait(1.1f); p.Teleport(p.X, boss.Depth, 1f); }
            yield return Close(); was = p.HitsTaken; float x = p.X; Do("grab"); yield return Until(() => Kit.Holding, 2f); bool caught = Kit.Holding; float t = Time.time; yield return Wait(.5f); float up = p.Body.height;
            yield return Until(() => !Kit.Holding, 4f); float kept = Time.time - t; yield return Wait(.7f);
            Check(caught && up > 1f && kept is > 1.2f and < 1.8f && p.HitsTaken == was + 1 && Mathf.Abs(p.X - boss.X) > 3f, $"长臂擒拿: held {kept:0.00} s {up:0.0} above the floor, {p.HitsTaken - was} blow, thrown to {Mathf.Abs(p.X - boss.X):0.0} away");
            yield return Over(); yield return Wait(1f);
            yield return Close(); was = p.HitsTaken; Do("grab"); yield return Until(() => Kit.Holding, 2f); caught = Kit.Holding; t = Time.time;
            while (Kit.Holding && Time.time - t < 3f) { p.autoFirePress = true; yield return Wait(.07f); }
            kept = Time.time - t; yield return Wait(.6f);
            Check(caught && kept < .8f && p.HitsTaken == was && p.State == PlayerState.Free && p.Body.height < .05f, $"struggling: held {caught}, last move {boss.LastBossMove}, {Mathf.Abs(p.X - boss.X):0.0} / {p.Depth - boss.Depth:0.0} from it: free after {kept:0.00} s, {p.HitsTaken - was} blows, on its feet ({p.State})");
            yield return Over();
            yield return Close(); was = p.HitsTaken; Do("grab"); yield return Until(() => boss.State == EnemyState.Strike, 2f); p.Teleport(p.X, p.Depth, 1f); p.Body.height = 1.5f; yield return Wait(.05f); caught = Kit.Holding; yield return Over(); 
            Check(!caught && p.HitsTaken == was, $"in the air as the claw comes: held {caught}");

            // ---- its screen broken
            yield return Close(); int blow = Mathf.RoundToInt(boss.maxHp * Enemy.ConciergeKit.CrackShare * .5f); boss.hp = Mathf.RoundToInt(boss.maxHp * .44f);
            Blow(blow); yield return Wait(.3f); bool cracks = Left("Concierge's cracks") == 1; Blow(blow + 10);
            yield return Until(() => Kit.Crashed, 3f); float down = Time.time; yield return Wait(1f); string lying = Clip; bool bar = Left("Concierge's loading bar") == 1; float taken = boss.Stats.Get(Stat.DamageTaken);
            yield return Until(() => !Kit.Crashed, 8f); float lay = Time.time - down;
            yield return Until(() => Kit.Copies == 2, 4f);
            Check(cracks && lying == "concierge-blue" && bar && Mathf.Abs(taken - Enemy.OpeningTaken) < .01f && lay is > 4.2f and < 5f && Kit.Copies == 2 && Left("Concierge's cracks") == 0, $"screen broken: cracks first ({cracks}), {lying} for {lay:0.0} s with its bar ({bar}), takes ×{taken:0.00}, then {Kit.Copies} holograms again");
            Blow(blow * 2); yield return Wait(.5f); Check(!Kit.Crashed, "it breaks only once");
            // ---- beaten with everything out
            yield return Over(); boss.HoldAttacksOf(60f); Do("beam"); yield return Wait(1.2f);
            boss.hp = 1; Blow(9999); yield return Wait(2.5f);
            Check(Left("Concierge's hologram") + Left("Concierge's beam") + Left("Concierge's light") + Left("Concierge's screen") + Left("Room dims") == 0 && Hazard.All.Count == 0 && Shadows == 0, $"beaten: {Left("Concierge's hologram")} holograms, {Left("Concierge's beam")} beams, {Left("Concierge's screen")} screens, {Hazard.All.Count} lines left");
        }

        protected override IEnumerator Moves()
        {
            Enemy.AiPaused = false; boss.HoldAttacksOf(999f);
            IEnumerator Next(float s = .7f) { yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(s); }
            Say("投影分身"); p.Teleport(boss.X - 5f, Mid, 1f); Do("project"); yield return Next(1.6f);
            Say("讲解光束，三个身子交错"); Do("beam"); yield return Next(1.4f);
            Say("打碎一个分身，它放一道小光束"); { var at = Kit.CopyAt(0); p.Teleport(at.x + (at.x > Centre ? -3.4f : 3.4f), at.y, Mathf.Sign(at.x - Centre)); yield return Wait(.25f); p.autoFirePress = true; Strike(Kit.CopyTarget(0)); yield return Go(p.X, p.Depth > 3f ? p.Depth - 1.8f : p.Depth + 1.8f, .8f); yield return Wait(.5f); }
            Say("导览冲刺，换线躲开"); p.Teleport(boss.X - 5f, Mid, 1f); Do("dash"); yield return Wait(.6f); yield return Go(p.X, 5f, .8f); yield return Next();
            Say("半血换脸"); yield return Turn(true, true); yield return Next();
            Say("长臂擒拿，被扔出去"); p.Teleport(Inside(2.6f), boss.Depth, Mathf.Sign(boss.X - Centre)); yield return null; Do("grab"); yield return Next(1.4f);
            Say("长臂擒拿，挣脱"); p.Teleport(Inside(2.6f), boss.Depth, Mathf.Sign(boss.X - Centre)); yield return null; Do("grab"); yield return Until(() => Kit.Holding, 2f);
            while (Kit.Holding) { p.autoFirePress = true; yield return Wait(.09f); }
            yield return Next(.9f);
            Say("獠牙的冲刺，分身抢在前面"); p.Teleport(boss.X > Centre ? boss.X - 6f : boss.X + 6f, Mid, 1f); Do("dash"); yield return Next(1f);
            Say("打碎屏幕，蓝屏，重启，重新投影"); p.Teleport(boss.X > Centre ? boss.X - 3f : boss.X + 3f, boss.Depth, 1f); boss.HoldAttacksOf(999f);
            yield return Beat(3f, 60000, () => Kit.Broken);
            yield return Until(() => Kit.Crashed, 3f); yield return Beat(2.4f, 20); yield return Go(p.X + (p.X > boss.X ? 5f : -5f), p.Depth, 1.4f);
            yield return Until(() => !Kit.Crashed, 4f); yield return Until(() => Kit.Copies == 2, 4f); boss.HoldAttacksOf(999f);
            yield return Wait(1.6f);
        }

        /// Jumps what sweeps the room, steps off a dash's line, shakes the claw off (not always at once).
        float shook;
        protected override void Play(CampaignBot bot)
        {
            if (Kit == null) return;
            if (Kit.Holding == p) { if ((shook -= Time.deltaTime) <= 0f) { shook = .19f; p.autoFirePress = true; } return; }
            if (Kit.Touring) { p.autoMove = Vector2.zero; Hop(); return; }
            if (boss.State == EnemyState.Windup && boss.LastBossMove == "dash" && Mathf.Abs(boss.Depth - p.Depth) < 1.3f) Walk(p.X, p.Depth > 3f ? p.Depth - 2f : p.Depth + 2f);
        }
    }
}
#endif
