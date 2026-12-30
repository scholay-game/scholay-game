#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 白昼's own moves (Enemy.Baizhou.cs).
    internal sealed class BaizhouCheck : BossCheck
    {
        protected override string Prefix => "baizhou";
        Enemy.BaizhouKit Kit => boss.Kit<Enemy.BaizhouKit>();
        protected override void Ready() { Kit.Raged(); Kit.ForceStop = false; }
        protected override string Now => $"puddles {Kit?.Puddles}, runs {Kit?.RunsDone}";
        void Awaken(float hold = 60f) { Enemy.AiPaused = false; boss.HoldAttacksOf(hold); }

        protected override IEnumerator Checks()
        {
            // ---- 掀汤, the puddles
            yield return Fresh(-5f, Mid); Awaken();
            int was = p.HitsTaken; Do("soup"); yield return Until(() => boss.State == EnemyState.Strike, 6f); yield return Over(); yield return Wait(.6f);
            int puddles = Kit.Puddles, full = Kit.PotsFull;
            float speed = p.Stats.Get(Stat.MoveSpeed); Vector2 dry = new(p.X, p.Depth); bool found = false;
            for (float x = Centre - 9f; x < Centre + 9f && !found; x += .3f) for (float d = .6f; d < 5.6f && !found; d += .3f) if (Kit.Wet(x, d)) { p.Teleport(x, d, 1f); found = true; }
            yield return Wait(.3f); float wading = p.Stats.Get(Stat.MoveSpeed); int burns = p.Status.Stacks(StatusDef.Burn); int hp = p.Hp; yield return Wait(1.1f); int burnt = hp - p.Hp;
            p.Teleport(dry.x, dry.y, 1f); yield return Wait(.2f); float after = p.Stats.Get(Stat.MoveSpeed);
            Check(puddles == 4 && full == 1 && found && wading < speed * .8f && burns > 0 && burnt > 0 && Mathf.Abs(after - speed) < .01f, $"掀汤: {puddles} puddles, {full} pot still up; in one: speed {speed:0.0} → {wading:0.0}, burnt {burnt}, out of it {after:0.0}");
            yield return Until(() => Kit.Puddles == 0, 10f); yield return Until(() => Kit.PotsFull == 2, 6f);
            Check(Kit.Puddles == 0 && Kit.PotsFull == 2, $"dried up ({Kit.Puddles}), the pot stands again ({Kit.PotsFull})");

            // ---- 冲撞: through, short, and wider through a puddle
            yield return Fresh(-5f, Mid); Awaken();
            was = p.HitsTaken; float x0 = boss.X; Do("charge"); yield return Until(() => boss.State == EnemyState.Strike, 3f); yield return Over();
            Check(Mathf.Abs(boss.X - x0) > 8f && p.HitsTaken == was + 1, $"牦牛冲撞: {Mathf.Abs(boss.X - x0):0.0} far, {p.HitsTaken - was} hit on its line");
            yield return Fresh(-7f, Mid); Awaken(); Kit.ForceStop = true;
            x0 = boss.X; Do("charge"); yield return Until(() => boss.LastBossMove == "stomp", 5f); float ran = Mathf.Abs(boss.X - x0); yield return Over();
            Check(boss.LastBossMove == "stomp" && ran is > 3f and < 6f, $"stops short after {ran:0.0}, then {boss.LastBossMove}");
            int[] wide = new int[2];
            for (int i = 0; i < 2; i++)
            {
                yield return Fresh(-5f, Mid); Awaken(); Do("charge");
                yield return Until(() => boss.State == EnemyState.Strike, 3f);
                p.Teleport(boss.X + boss.Facing * 4f, Mathf.Min(DepthBody.MaxDepth, boss.Depth + 1.15f), 1f); if (i == 1) Kit.Pour(boss.X + boss.Facing * 4f, boss.Depth, 1.2f);
                was = p.HitsTaken; yield return Over(); wide[i] = p.HitsTaken - was;
            }
            Check(wide[0] == 0 && wide[1] == 1, $"beside its line: dry {wide[0]}, through a puddle {wide[1]}");

            // ---- 踏地, 喝汤
            yield return Fresh(-2f, Mid); Awaken(); was = p.HitsTaken; Do("stomp"); yield return Over(); int near = p.HitsTaken - was;
            yield return Wait(1.5f); p.Teleport(boss.X - 5f, Mid, 1f); was = p.HitsTaken; Do("stomp"); yield return Over();
            Check(near == 1 && p.HitsTaken == was, $"踏地: near {near}, away {p.HitsTaken - was}");
            yield return Fresh(-5f, Mid); Awaken(); boss.hp = (int)(boss.maxHp * .8f); int h0 = boss.hp; Do("drink"); yield return Until(() => boss.State == EnemyState.Strike, 5f); yield return Over();
            Check(boss.hp > h0 && boss.hp < h0 + boss.maxHp * .05f, $"喝汤: {100f * (boss.hp - h0) / boss.maxHp:0.0} % back");

            // ---- 横冲直撞 at half health
            level.ClearEnemies(); yield return null; yield return Fresh(-5f, Mid); level.ClearEnemies(); yield return null;
            boss = level.SpawnBoss(Centre, Mid, Prefix); boss.maxHp = boss.hp = 1000000; yield return null; yield return null; Awaken();
            boss.hp = (int)(boss.maxHp * .49f);
            yield return Until(() => Kit.Raging && boss.State == EnemyState.Strike, 4f); hp = boss.hp; Blow(5000); bool safe = boss.hp == hp; float from = Time.time; was = p.HitsTaken;
            yield return Until(() => Kit.Stuck, 14f); float raged = Time.time - from; int runs = Kit.RunsDone; bool wall = Mathf.Abs(boss.X - Centre) > 5f;
            from = Time.time; yield return Wait(.5f); float taken = boss.Stats.Get(Stat.DamageTaken); string clip = boss.GetComponent<LayeredCharacterView>().clip.id; int holes = Left("Baizhou's wall");
            p.Teleport(boss.X - boss.Facing * 2.4f, boss.Depth, boss.Facing); int hits = p.HitsTaken;
            yield return Until(() => boss.LastBossMove == "free", 6f); float stuck = Time.time - from; yield return Over(); yield return Wait(.6f);
            Check(safe && runs == Enemy.BaizhouKit.Runs && raged is > 4f and < 9f && wall && holes == 1 && clip == "baizhou-stuck" && taken > 1.4f && stuck is > 2.4f and < 3.4f && hits > was && p.HitsTaken > hits,
                $"横冲直撞: {runs} runs in {raged:0.0} s, unhurt ({safe}), {hits - was} hits on one who stands; stuck {stuck:0.0} s ({clip}, ×{taken:0.00}, {holes} hole), the bricks {p.HitsTaken - hits} hits");

            // ---- beaten with everything out
            Do("soup"); yield return Until(() => boss.State == EnemyState.Strike, 6f); yield return Wait(1f);
            boss.hp = 1; Blow(9999); yield return Wait(2.5f);
            Check(Left("Baizhou's pot") + Left("Baizhou's soup") + Left("Baizhou's wall") + Left("Room dims") == 0 && Hazard.All.Count == 0 && Mathf.Abs(p.Stats.Get(Stat.MoveSpeed) - speed) < .01f, $"beaten: {Left("Baizhou's pot")} pots, {Left("Baizhou's soup")} puddles, {Left("Baizhou's wall")} holes, {Left("Room dims")} shades, {Hazard.All.Count} places left");
        }

        protected override IEnumerator Moves()
        {
            Awaken(999f);
            IEnumerator Again() { yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.5f); }
            Say("掀汤：顶翻一口锅，地上留热汤");
            Do("soup"); yield return Until(() => boss.State == EnemyState.Strike, 6f); yield return Go(p.X - 3f, Enemy.LaneCentre(0), .8f); yield return Again(); yield return Wait(.5f);
            Say("冲撞穿过热汤，溅得更宽");
            p.Teleport(Centre - 5f, Mid, 1f); boss.Teleport(Centre + 5f, Mid); level.SnapCamera(); Kit.Pour(Centre + 1f, Mid, 1.25f); Kit.Pour(Centre - 2.4f, Mid, 1.1f); yield return Wait(.4f);
            Do("charge"); yield return Wait(.5f); yield return Go(p.X, Enemy.LaneCentre(0), 1.1f); yield return Again();
            Say("冲撞急停：先喷一口气，再踏地");
            p.Teleport(Centre + 5f, Mid, -1f); boss.Teleport(Centre - 4f, Mid); level.SnapCamera(); Kit.ForceStop = true; Do("charge"); yield return Until(() => boss.LastBossMove == "stomp", 5f); yield return Go(p.X + 4f, p.Depth, .7f); yield return Again(); Kit.ForceStop = false;
            Say("喝汤：给一个小机会");
            yield return Until(() => Kit.PotsFull > 0, 9f); boss.hp = (int)(boss.maxHp * .8f); Do("drink"); yield return Until(() => boss.State == EnemyState.Strike, 5f); p.Teleport(boss.X - boss.Facing * 2.2f, boss.Depth, boss.Facing); yield return Beat(2f, 2000); yield return Again();
            Say("血过半：横冲直撞，最后角卡进墙里，挣脱甩砖");
            float stay = LevelDirector.PlayerMaxX - 7f; boss.Teleport(Centre + 1f, Mid); p.Teleport(stay, Mid, -1f); level.SnapCamera(); Do("rampage"); yield return null;
            while (Kit.Raging) { float d = p.Depth > Mid ? 5.4f : .5f; if (Mathf.Abs(boss.Depth - p.Depth) < 1.4f) d = boss.Depth > Mid ? .4f : 5.5f; Walk(stay, d); yield return null; }
            p.autoMove = Vector2.zero; yield return Until(() => Kit.Stuck, 3f);
            for (float t = 0f; t < 1.6f && Mathf.Abs(boss.X - p.X) > 2.6f; t += Time.deltaTime) { Walk(boss.X - boss.Facing * 2.2f, boss.Depth); yield return null; }
            p.autoMove = Vector2.zero; yield return Beat(2.2f, 9000, () => !Kit.Stuck); yield return Until(() => boss.LastBossMove == "free", 5f); yield return Go(p.X - boss.Facing * 5f, p.Depth, .7f); yield return Again();
            Say("血低了：整锅掀了");
            yield return Until(() => Kit.PotsFull == 2, 9f); boss.hp = (int)(boss.maxHp * .22f); p.Teleport(Centre - 5f, Mid, 1f); boss.Teleport(Centre + 3f, Mid); level.SnapCamera(); Do("soup"); yield return Until(() => boss.State == EnemyState.Strike, 6f); yield return Go(p.X - 3f, Enemy.LaneCentre(0), 1f); yield return Again(); yield return Wait(1.5f);
        }
    }
}
#endif
