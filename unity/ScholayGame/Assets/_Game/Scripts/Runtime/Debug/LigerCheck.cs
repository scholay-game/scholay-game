#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 狮虎兽's own moves (Enemy.Liger.cs).
    internal sealed class LigerCheck : BossCheck
    {
        protected override string Prefix => "liger";
        Enemy.LigerKit Kit => boss.Kit<Enemy.LigerKit>();
        protected override void Ready() { Kit.Hunted(); Kit.Calm(99f); Kit.ForceDecoy = false; }
        protected override string Now => $"red {Kit?.Red}, away {Kit?.Away}, shorts {Kit?.Shorts}";
        void Awaken(float hold = 60f) { Enemy.AiPaused = false; boss.HoldAttacksOf(hold); }
        bool OffScreen => Mathf.Abs(boss.X - p.X) > 11f;

        protected override IEnumerator Checks()
        {
            // ---- 绕行侧扑: out of the picture, untouchable there, back from the side its steps are on
            foreach (bool lies in new[] { false, true })
            {
                yield return Fresh(-4f, Mid); Awaken(); Kit.ForceDecoy = lies;
                int was = p.HitsTaken; Do("prowl"); yield return Until(() => Kit.Away, 5f); bool gone = Kit.Away; float from = Time.time;
                yield return Wait(.25f); int hp = boss.hp; bool off = OffScreen; Blow(5000); bool safe = boss.hp == hp;
                int side = Kit.Side; bool shade = false; float marked = 0f, came = 0f;
                for (float t = 0f; t < 7f && !(boss.State == EnemyState.Recover || Idle || boss.LastBossMove == "bite"); t += Time.deltaTime)
                {
                    shade |= Left("Liger's shadow") > 0;
                    if (Kit.Away && boss.Telegraph && boss.Telegraph.enabled) marked += Time.deltaTime;
                    if (!Kit.Away && came == 0f) { came = Mathf.Sign(boss.X - p.X); from = Time.time - from; }
                    yield return null;
                }
                Check(gone && off && safe && shade && marked > .35f && came == side && p.HitsTaken == was + 1, $"绕行{(lies ? "，影子骗人" : "")}: off the picture ({off}), unhurt there ({safe}), a shadow ({shade}), marked {marked:0.00} s before, back after {from:0.0} s from the side of its steps ({came == side}); one who stands {p.HitsTaken - was} hit");
                yield return Over();
            }
            // ---- 扑杀: the mark is where it hits
            foreach (bool stays in new[] { true, false })
            {
                yield return Fresh(-6f, Mid); Awaken(); int was = p.HitsTaken; Do("pounce"); yield return Until(() => boss.State == EnemyState.Strike, 3f);
                if (!stays) p.Teleport(p.X - 2.4f, p.Depth, 1f); yield return Until(() => boss.State != EnemyState.Strike, 2f); int hits = p.HitsTaken - was;
                Check(stays ? hits == 1 : hits == 0, $"扑杀, the hero {(stays ? "stays" : "steps off the mark")}: {hits} hits"); yield return Over();
            }
            // ---- 撕咬: as many as it means to
            foreach (int n in new[] { 2, 4 })
            {
                yield return Fresh(-2.2f, Mid); Awaken(); Kit.ForceBlows = n; float from = Time.time; Do("bite"); yield return Over();
                Check(Kit.Blows == n, $"撕咬 ×{n}: {Kit.Blows} blows in {Time.time - from:0.0} s"); 
            }
            // ---- 咆哮: far away and unhurt
            yield return Fresh(-2.5f, Mid); Awaken(); { int was = p.HitsTaken; float gap = Mathf.Abs(p.X - boss.X); Do("roar"); yield return Over(); float now = Mathf.Abs(p.X - boss.X); Check(p.HitsTaken == was && now > gap + 3f, $"咆哮: {gap:0.0} → {now:0.0} away, {p.HitsTaken - was} hits"); }

            // ---- the collar: red, shorted twice at most, the leak at the end
            yield return Fresh(-2.2f, Mid); Awaken();
            for (int n = 1; n <= 3; n++)
            {
                Kit.Calm(0f); yield return Wait(.2f); bool red = Kit.Red; bool lamp = Left("Liger's collar") > 0; float took = boss.Stats.Get(Stat.DamageTaken);
                p.Teleport(boss.X - 2.2f, boss.Depth, 1f); Blow(8000); Blow(8000); yield return Wait(.3f); bool down = Kit.Fallen; float from = Time.time; int was = p.HitsTaken;
                yield return Wait(.5f); string clip = boss.GetComponent<LayeredCharacterView>().clip.id; bool leak = Left("Liger's leak") > 0; float open = boss.Stats.Get(Stat.DamageTaken);
                yield return Until(() => !Kit.Fallen, 6f); float lay = Time.time - from;
                if (n < 3) Check(red && lamp && took > 1.2f && down && clip == "liger-shock" && leak && open > 1.4f && lay is > 2.6f and < 3.6f && p.HitsTaken == was + 1, $"颈圈变红 {n}: lamp ({lamp}), ×{took:0.00}; struck, down {lay:0.0} s ({clip}, ×{open:0.00}, leak {leak}); one who stays by it {p.HitsTaken - was} hit");
                else Check(red && !down, $"颈圈变红 {n}: struck again, down ({down})");
                yield return Wait(1.6f); p.Heal();
            }
            // ---- 围猎 the first time it turns red
            level.ClearEnemies(); yield return null; yield return Fresh(-4f, Mid); level.ClearEnemies(); yield return null;
            boss = level.SpawnBoss(Centre, Mid, Prefix); boss.maxHp = boss.hp = 1000000; yield return null; yield return null; Awaken(); Kit.Calm(0f);
            yield return Until(() => Kit.Hunting && boss.State == EnemyState.Strike, 4f);
            {
                float from = Time.time; int was = p.HitsTaken, sides = 0; float last = 0f; int leaps = 0;
                while (Kit.Hunting && Time.time - from < 14f)
                {
                    if (Kit.Leaps != leaps) { leaps = Kit.Leaps; float s = Mathf.Sign(boss.X - p.X); if (s != last) { sides++; last = s; } }
                    yield return null;
                }
                float took = Time.time - from; int hits = p.HitsTaken - was;
                Check(Kit.Passes is >= Enemy.LigerKit.HuntLeast and <= Enemy.LigerKit.HuntMost && sides >= 4 && took is > 4.5f and < 10f && hits > 0, $"围猎: {Kit.Passes} leaps in {took:0.0} s, sides changed {sides} times, {hits} hits on one who stands");
            }
            yield return Over();
            // ---- low: it stays
            boss.hp = (int)(boss.maxHp * .2f); { int away = 0; boss.HoldAttacksOf(0f); for (float t = 0f; t < 12f; t += Time.deltaTime) { if (Kit.Away) away++; p.Heal(); yield return null; } Check(away == 0, $"血低: away {away} frames in 12 s"); }
            yield return Until(() => boss.State != EnemyState.Strike, 3f);
            Kit.Calm(0f); yield return Wait(.2f); boss.hp = 1; Blow(9999); yield return Wait(2.5f);
            Check(Left("Liger's collar") + Left("Liger's shadow") + Left("Liger's leak") + Left("Room dims") == 0 && Hazard.All.Count == 0, $"beaten: {Left("Liger's collar")} lamps, {Left("Liger's shadow")} shadows, {Left("Liger's leak")} leaks, {Left("Room dims")} shades, {Hazard.All.Count} places left");
        }

        protected override IEnumerator Moves()
        {
            Awaken(999f);
            IEnumerator Again(float s = .5f) { yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(s); }
            void Set(float hero, float it) { p.Teleport(Centre + hero, Mid, Mathf.Sign(it - hero)); boss.Teleport(Centre + it, Mid); level.SnapCamera(); }
            IEnumerator Dodge(float away) { yield return Until(() => !Kit.Away, 5f); yield return Go(p.X + away, p.Depth, .5f); }
            Say("绕行：倒退出画面，影子掠过，脚步停下的那边扑过来");
            Set(-2f, 2.5f); Do("prowl"); yield return Until(() => Kit.Away, 5f); yield return Dodge(-3f * Kit.Side); yield return Again();
            Say("再来一次：影子在一边，真扑从另一边");
            Set(0f, 4f); Kit.ForceDecoy = true; Do("prowl"); yield return Until(() => Kit.Away, 5f); yield return Dodge(-3f * Kit.Side); yield return Again(); Kit.ForceDecoy = false;
            Say("撕咬：两下，再来四下");
            Set(-1.5f, 1f); Kit.ForceBlows = 2; Do("bite"); yield return Again(); Set(-1.5f, 1f); Kit.ForceBlows = 4; Do("bite"); yield return Wait(.3f); yield return Go(p.X - 6f, p.Depth, 2.2f); yield return Again(); Kit.ForceBlows = null;
            Say("咆哮：推开，不伤人");
            Set(-1.5f, 1f); Do("roar"); yield return Again();
            Say("颈圈变红：第一次变红就围猎");
            Set(-1f, 3f); Kit.Calm(0f); yield return Wait(.6f); Do("hunt"); yield return null;
            while (Kit.Hunting) { yield return Until(() => !Kit.Away || !Kit.Hunting, 2f); yield return Go(p.X + (p.X > Centre ? -3f : 3f), p.Depth > Mid ? .6f : 5.2f, .42f); yield return Until(() => Kit.Away || !Kit.Hunting, 2f); }
            yield return Again();
            Say("变红时打它：过载电倒，最后半秒漏电变大");
            Set(-2f, .4f); Kit.Calm(0f); yield return Wait(.7f); yield return Beat(2.4f, 7000); yield return Go(p.X - 4f, p.Depth, 1f); yield return Until(() => !Kit.Fallen, 4f); yield return Wait(1f);
            Say("再电倒一次，贪刀的挨电");
            Set(-2f, .4f); Kit.Calm(0f); yield return Wait(.5f); yield return Beat(4f, 7000, () => !Kit.Fallen && Kit.Shorts > 1); yield return Wait(1.6f);
        }
    }
}
#endif
