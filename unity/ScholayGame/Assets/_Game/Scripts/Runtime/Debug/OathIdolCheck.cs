#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 誓约圣像's own moves (Enemy.OathIdol.cs).
    internal sealed class OathIdolCheck : BossCheck
    {
        protected override string Prefix => "oathidol";
        Enemy.OathIdolKit Kit => boss.Kit<Enemy.OathIdolKit>();
        protected override void Ready() { Kit.Collapsed(); Kit.Still = true; }
        protected override string Now => $"{Kit?.Awake} cracks {(Kit != null && Kit.Cracked ? Kit.CracksLeft : -1)}";

        void Awaken(float hold = 60f) { Enemy.AiPaused = false; boss.HoldAttacksOf(hold); }
        /// The hero goes to its front (1) or back (-1), so far off.
        void Side(int side, float far = 3f) => p.Teleport(boss.X + side * boss.Facing * far, Mid, -side * boss.Facing);
        const Enemy.OathIdolKit.Head Ox = Enemy.OathIdolKit.Head.Ox, Wolf = Enemy.OathIdolKit.Head.Wolf;

        protected override IEnumerator Checks()
        {
            // ---- whose side is open
            yield return Fresh(-4f, Mid); Awaken();
            int[] took = new int[4];
            Kit.Wake(Ox); Side(1); took[0] = Blow(500); Side(-1); took[1] = Blow(500);
            Kit.Wake(Wolf); Side(1); took[2] = Blow(500); Side(-1); took[3] = Blow(500);
            Check(took[0] > 0 && took[1] == 0 && took[2] == 0 && took[3] > 0, $"双头: ox awake, front {took[0]} back {took[1]}; wolf awake, front {took[2]} back {took[3]}");

            // ---- they change: by the clock, sooner when struck hard
            yield return Fresh(-4f, Mid); Awaken(); Kit.Still = false; Kit.Wake(Ox);
            float from = Time.time; yield return Until(() => Kit.Changes == 1, 30f); float slow = Time.time - from; int feints = Kit.Feints;
            Check(Kit.Awake == Wolf && slow > 11.5f && slow < 14f + feints * 5f, $"changes after {slow:0.0} s ({feints} feints)");
            Kit.Wake(Ox); Side(1); from = Time.time; Blow((int)(boss.maxHp * .09f)); int changed = Kit.Changes;
            yield return Until(() => Kit.Changes > changed, 4f);
            Check(Kit.Awake == Wolf && Time.time - from < 2f, $"9 % of its health at once: changes after {Time.time - from:0.0} s");

            // ---- 圣光分线
            yield return Fresh(-5f, Mid); Awaken(); Kit.Wake(Ox);
            int was = p.HitsTaken; Do("light"); yield return null; int lines = Circles;
            p.Teleport(p.X, Enemy.LaneCentre(Kit.DarkLane), 1f); yield return Over(); int dark = p.HitsTaken - was;
            Do("light"); yield return null; p.Teleport(p.X, Enemy.LaneCentre((Kit.DarkLane + 1) % 3), 1f); yield return Over();
            Check(lines == 2 && dark == 0 && p.HitsTaken == was + 1, $"圣光分线: {lines} lines; on the dark one {dark} hits, on a lit one {p.HitsTaken - was - dark}");

            // ---- 圣盾
            yield return Fresh(-4f, Mid); Awaken(); Kit.Wake(Ox); Side(1);
            Do("shield"); yield return Over(); int up = Kit.Shields, lost = 0;
            for (int i = 0; i < 3; i++) { lost += Blow(500); yield return Wait(.35f); }
            Check(up == 3 && lost == 0 && Kit.Shields == 0 && Blow(500) > 0, $"圣盾: {up} slabs, three blows take {lost}, {Kit.Shields} left, the next one hurts");

            // ---- 石臂横扫
            yield return Fresh(-4f, Mid); Awaken(); Kit.Wake(Wolf);
            int[] hit = new int[4];
            for (int i = 0; i < 4; i++)
            {   // in front, behind, over it, out of its reach
                p.Teleport(boss.X + boss.Facing * (i == 1 ? -3.4f : i == 3 ? 6.4f : 3f), Mid - .4f, 1f); was = p.HitsTaken; Do("arm");
                if (i == 2) { yield return Until(() => boss.State == EnemyState.Windup && Hazard.All.Any(h => h && h.Owner == boss && h.Warns(out _, out float left, out _) && left < .24f), 3f); p.autoJumpPress = true; }
                yield return Over(); hit[i] = p.HitsTaken - was; yield return Wait(1.2f);
            }
            Check(hit[0] == 1 && hit[1] == 1 && hit[2] == 0 && hit[3] == 0, $"石臂横扫: in front {hit[0]}, behind {hit[1]}, jumped {hit[2]}, out of reach {hit[3]}");

            // ---- 狼嚎召集
            yield return Fresh(-4f, Mid); Awaken(); Kit.Wake(Wolf); Do("howl"); yield return Over();
            int flock = Enemy.All.Count(o => o && !o.isBoss && o.Living); Check(flock == 2, $"狼嚎召集: {flock}");

            // ---- 崩塌 at 40 %
            yield return Fresh(-4f, Mid); boss.GetType(); level.ClearEnemies(); yield return null;
            boss = level.SpawnBoss(Centre, Mid, Prefix); boss.maxHp = boss.hp = 1000000; yield return null; yield return null; Kit.Still = true; Awaken();
            boss.hp = (int)(boss.maxHp * .39f); was = p.HitsTaken;
            yield return Until(() => boss.LastBossMove == "collapse" && boss.State == EnemyState.Strike, 5f); bool both = Kit.Awake == Enemy.OathIdolKit.Head.Both; from = Time.time; int most = 0;
            while (boss.State == EnemyState.Strike && Time.time - from < 12f) { most = Mathf.Max(most, Kit.RubbleOut); yield return null; }
            float razed = Time.time - from; yield return Until(() => Kit.Awake != Enemy.OathIdolKit.Head.Both && Idle, 4f);
            Check(both && most >= 3 && razed is > 5f and < 8f && Kit.Cracked && Kit.CracksLeft == 3, $"崩塌 {razed:0.0} s: both awake ({both}), {most} heaps at most, one who stands {p.HitsTaken - was} hits; then {Kit.CracksLeft} cracks");
            // a heap is in the way
            // ---- the cracks
            Side(1); for (int i = 0; i < 3; i++) Blow((int)(boss.maxHp * .031f)); int one = Kit.CracksLeft;
            Side(-1); for (int i = 0; i < 3; i++) Blow((int)(boss.maxHp * .031f));
            yield return Until(() => Kit.Stiff, 4f); from = Time.time; yield return Wait(.8f);
            Side(1); int front = Blow(500); Side(-1); int back = Blow(500);
            yield return Until(() => boss.LastBossMove == "clap" && boss.State == EnemyState.Windup, 6f); float stiff = Time.time - from; int relit = Kit.CracksLeft;
            Side(1, 3f); was = p.HitsTaken; yield return Until(() => boss.State == EnemyState.Recover, 4f);
            Check(one == 1 && front > 0 && back > 0 && stiff is > 3f and < 4.6f && relit == 3 && p.HitsTaken == was + 1, $"裂缝: {one} left after its front, stiff {stiff:0.0} s, takes {front} and {back}; {relit} lit again, 双臂合砸 {p.HitsTaken - was} hit");
            yield return Over();

            // ---- beaten with everything out
            Kit.Wake(Ox); Do("shield"); yield return Over(); Do("light"); yield return Wait(.3f);
            Raze(); yield return Wait(2.5f);
            Check(Left("Idol's slab") + Left("Idol's rubble") + Left("Idol's crack") + Left("Room dims") == 0 && Hazard.All.Count == 0, $"beaten: {Left("Idol's slab")} slabs, {Left("Idol's rubble")} heaps, {Left("Idol's crack")} cracks, {Left("Room dims")} shades, {Hazard.All.Count} places left");
        }
        void Raze() { boss.hp = 1; Side(1); for (int i = 0; i < 4 && boss.Alive; i++) { Kit.Wake(Ox); StartCoroutine(Late()); } }
        IEnumerator Late() { for (int i = 0; i < 8 && boss && boss.Alive; i++) { Blow(9999); yield return Wait(.35f); } }

        protected override IEnumerator Moves()
        {
            Awaken(999f); Kit.Still = true;
            IEnumerator Again() { yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.5f); }
            Say("牛头醒着：打它这边掉血，打狼头那边弹开");
            Kit.Wake(Ox); Side(1, 2.6f); yield return Beat(1.2f, 2000); Side(-1, 2.6f); yield return Beat(1.2f, 2000);
            Say("圣光分线，换到暗的那条");
            for (int i = 0; i < 2; i++) { Side(1, 4.5f); Do("light"); yield return Wait(.35f); yield return Go(p.X, Enemy.LaneCentre(Kit.DarkLane), .8f); yield return Again(); }
            Say("圣盾：三块石板，挡一下碎一块");
            Side(1, 3.6f); Do("shield"); yield return Over(); boss.HoldAttacksOf(999f); yield return Beat(1.9f, 2000);
            Say("换头：先假动一下，再真换");
            Side(1, 4f); yield return Turn(true); yield return Turn(false);
            Say("石臂横扫：跳过去；再来一次站着挨");
            Side(1, 3.4f); Do("arm"); yield return Until(() => Hazard.All.Any(h => h && h.Owner == boss && h.Warns(out _, out float left, out _) && left < .24f), 3f); p.autoJumpPress = true; yield return Again();
            Side(1, 3.4f); Do("arm"); yield return Again(); yield return Wait(.8f);
            Say("狼嚎召集"); Side(1, 5f); Do("howl"); yield return Over(); foreach (var m in Enemy.All) if (m && !m.isBoss) m.HoldAttacksOf(99f); boss.HoldAttacksOf(999f); yield return Wait(1f);
            foreach (var m in Enemy.All.ToArray()) if (m && !m.isBoss) for (int i = 0; i < 30 && m.Living; i++) Strike(m);
            Say("崩塌：石头落下来挡路，两轮圣光");
            Side(1, 5f); Do("collapse");
            yield return null;
            while (boss.LastBossMove == "collapse" && !Idle && boss.State != EnemyState.Recover) { Dodge(); yield return null; }
            p.autoMove = Vector2.zero; yield return Until(() => Kit.Awake != Enemy.OathIdolKit.Head.Both && Idle, 5f); boss.HoldAttacksOf(999f);
            Say("三处裂缝打碎，僵住；贪刀挨双臂合砸");
            Kit.Wake(Ox); Side(1, 2.4f); yield return Beat(1.2f, 16000); Side(-1, 2.4f); yield return Beat(1.2f, 16000, () => Kit.CracksLeft == 0);
            yield return Until(() => Kit.Stiff, 4f); Side(1, 2.4f); yield return Beat(3.2f, 9000);
            yield return Until(() => boss.LastBossMove == "clap", 4f); yield return Over(); yield return Wait(1f);
        }
        IEnumerator Turn(bool feint)
        {
            for (int i = 0; i < 40; i++)
            {
                Random.InitState(i); if (Random.value < Enemy.OathIdolKit.FeintChance == feint) { Random.InitState(i); break; }
            }
            Kit.Still = false; Kit.Hurry(); int f = Kit.Feints, c = Kit.Changes;
            yield return Until(() => Kit.Feints > f || Kit.Changes > c, 5f); Kit.Still = true; yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.5f);
        }
        /// Off whatever is about to fall or light up where the hero stands.
        void Dodge()
        {
            bool Bad(float x, float d) => Hazard.All.Any(h => h && h.Owner == boss && h.Warns(out var a, out _, out _) && Mathf.Abs(a.X - x) < a.HalfWidth + .4f && Mathf.Abs(a.Depth - d) < a.HalfDepth + .3f);
            if (!Bad(p.X, p.Depth)) { p.autoMove = Vector2.zero; return; }
            float best = 99f; var to = new Vector2(p.X, p.Depth);
            for (int i = -3; i <= 3; i++)
                for (int lane = 0; lane < 3; lane++)
                {
                    float x = p.X + i * 1.1f, d = Enemy.LaneCentre(lane), far = Mathf.Abs(i) * .8f + Mathf.Abs(d - p.Depth);
                    if (Mathf.Abs(x - Centre) > 8.5f || Bad(x, d) || far >= best) continue;
                    best = far; to = new Vector2(x, d);
                }
            Walk(to.x, to.y);
        }

        /// A hero who knows it goes to the side that is awake.
        protected override void Play(CampaignBot bot)
        {
            if (Kit == null || bot.Doing == "evade" || Kit.Awake == Enemy.OathIdolKit.Head.Both || Kit.Stiff) return;
            float want = boss.X + (Kit.Awake == Ox ? 1f : -1f) * boss.Facing * 2.4f;
            if ((p.X - boss.X) * (want - boss.X) < 0f) Walk(want, p.Depth);
        }
    }
}
#endif
