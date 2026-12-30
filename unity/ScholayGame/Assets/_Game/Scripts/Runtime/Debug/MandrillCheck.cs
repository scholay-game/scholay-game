#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    /// 巨型山魈's own moves (Enemy.Mandrill.cs).
    internal sealed class MandrillCheck : BossCheck
    {
        protected override string Prefix => "mandrill";
        Enemy.MandrillKit Kit => boss.Kit<Enemy.MandrillKit>();
        protected override void Ready() { Kit.Peaked(); Kit.ForceBlows = null; Kit.ForceSide = null; Kit.ForceStay = null; }
        protected override string Now => $"high {Kit?.High}, crates {Kit?.Crates}, bare {Kit?.Bare}";
        void Awaken(float hold = 60f) { Enemy.AiPaused = false; boss.HoldAttacksOf(hold); }
        string Shown => boss.GetComponent<LayeredCharacterView>().clip.id;

        protected override IEnumerator Checks()
        {
            // ---- 爬缆: out of reach, lamps, crates that stay, down from the side of its cable
            foreach (int side in new[] { -1, 1 })
            {
                yield return Fresh(-4f, Mid); Awaken(); Kit.ForceSide = side; Kit.ForceStay = 4.5f; int fell = Kit.Fell, was = p.HitsTaken;
                Do("climb"); yield return Until(() => Kit.High && boss.Body.height > Enemy.MandrillKit.Perch - .1f, 5f); int hp = boss.hp; Blow(5000); bool safe = boss.hp == hp; string up = Shown; float from = Time.time; int lit = 0, stand = 0; float top = 0f;
                while (boss.Body.height > Enemy.MandrillKit.Perch * .6f && Time.time - from < 9f) { lit = Mathf.Max(lit, Kit.Lit); stand = Mathf.Max(stand, Kit.Crates); top = Mathf.Max(top, boss.Body.height); yield return null; }
                float came = Mathf.Sign(boss.X - p.X), stayed = Time.time - from; int crushed = p.HitsTaken - was; was = p.HitsTaken; yield return Until(() => boss.State != EnemyState.Strike, 2f);
                Check(safe && up.StartsWith("mandrill-") && lit is >= 1 and <= 4 && Kit.Fell - fell >= 2 && came == side && p.HitsTaken == was + 1, $"爬缆 {side}: unhurt up there ({safe}, {top:0.0} high) for {stayed:0.0} s, {lit} lamps at once, {Kit.Fell - fell} crates fell ({crushed} hits), down from its cable's side ({came == side}) on one who stands {p.HitsTaken - was}");
                yield return Over(); yield return Wait(1f);
                if (side < 0) continue;
                Check(stand > 0, $"crates left standing while it is up there: {stand}, after it came down among them: {Kit.Crates}");
            }
            // ---- a crate: in the way, broken by blows
            yield return Fresh(-6f, Mid); Awaken(); p.Teleport(Centre - 7f, Mid, 1f); Kit.Lay(Centre - 5f, Mid, 0); yield return Wait(.2f);
            yield return Go(Centre - 3f, Mid, 1.2f); float stood = p.X; bool stops = stood < Centre - 5.6f || Mathf.Abs(p.Depth - Mid) > .3f;
            { int n = Kit.Crates; for (int i = 0; i < 3; i++) { foreach (var t in FindObjectsByType<Enemy>(FindObjectsSortMode.None)) if (t != boss && Mathf.Abs(t.X - (Centre - 5f)) < .2f) Strike(t); yield return Wait(.15f); } Check(stops && n == 1 && Kit.Crates == 0, $"a crate stops one who walks at it ({stops}); three blows: {n} → {Kit.Crates}"); }
            // ---- 呼群: one gone before it is opened lets nobody out
            Kit.Lay(Centre - 3f, .8f, 1); Kit.Lay(Centre + 5f, 5f, 2); yield return Wait(.2f); Do("call"); yield return Over(); Check(Kit.Let == 2 && Kit.Crates == 0, $"呼群: {Kit.Let} out of 2 crates"); level.ClearEnemies(); yield return null;
            // ---- 腾跃, 重拳, 捶胸
            foreach (bool stays in new[] { true, false })
            {
                yield return Fresh(-6f, Mid); Awaken(); int was = p.HitsTaken; Do("leap"); yield return Until(() => boss.State == EnemyState.Strike, 3f); if (!stays) p.Teleport(p.X - 2.6f, p.Depth, 1f); yield return Until(() => boss.State != EnemyState.Strike, 2f);
                Check(p.HitsTaken - was == (stays ? 1 : 0), $"腾跃, the hero {(stays ? "stays" : "steps off the mark")}: {p.HitsTaken - was} hits"); yield return Over();
            }
            foreach (int n in new[] { 2, 4 }) { yield return Fresh(-2.4f, Mid); Awaken(); Kit.ForceBlows = n; int was = p.HitsTaken; Do("fists"); yield return Over(); Check(Kit.Blows == n && p.HitsTaken > was, $"重拳 ×{n}: {Kit.Blows} blows, {p.HitsTaken - was} hits"); }
            yield return Fresh(-2.6f, Mid); Awaken(); { int was = p.HitsTaken; Do("chest"); yield return Over(); int near = p.HitsTaken - was; yield return Wait(1.5f); p.Teleport(boss.X - 5f, Mid, 1f); was = p.HitsTaken; Do("chest"); yield return Over(); Check(near == 1 && p.HitsTaken == was, $"捶胸: near {near}, away {p.HitsTaken - was}"); }

            // ---- 调度高峰 at half health, then 扯缆 when it is low
            level.ClearEnemies(); yield return null; yield return Fresh(-5f, Mid); level.ClearEnemies(); yield return null;
            boss = level.SpawnBoss(Centre, Mid, Prefix); boss.maxHp = boss.hp = 1000000; yield return null; yield return null; Awaken(); boss.hp = 490000;
            yield return Until(() => Kit.Peaking && boss.Body.height > Enemy.MandrillKit.Perch - .1f, 6f);
            { float from = Time.time; int was = p.HitsTaken, fell = Kit.Fell, red = 0, places = 0; while (boss.Body.height > Enemy.MandrillKit.Perch - .1f && Time.time - from < 12f) { red = Mathf.Max(red, Kit.Lit); places = Mathf.Max(places, Circles); yield return null; } float took = Time.time - from;
              Check(took is > 5.6f and < 8f && red > 4 && places >= 2 && Kit.Fell - fell >= 3 && p.HitsTaken > was, $"调度高峰: {took:0.0} s, {red} lamps red, {places} places at once, {Kit.Fell - fell} crates, {p.HitsTaken - was} hits on one who stands"); }
            yield return Over(); boss.hp = 270000; yield return Until(() => Kit.Fallen, 6f); yield return Wait(.8f);
            { bool lies = Kit.Fallen; string clip = Shown; float open = boss.Stats.Get(Stat.DamageTaken), from = Time.time; p.Teleport(boss.X - 2f, boss.Depth, 1f); yield return Until(() => !Kit.Fallen, 6f); float lay = Time.time - from; int was = p.HitsTaken; yield return Until(() => boss.LastBossMove == "chest", 1f); yield return Over(); yield return null; string after = Shown;
              Check(lies && clip == "mandrill-numb" && open > 1.4f && lay is > 2.2f and < 3.4f && p.HitsTaken == was + 1 && after.StartsWith("mandrill-bare"), $"扯缆: numb {lay:0.0} s more ({clip}, ×{open:0.00}); its chest {p.HitsTaken - was} hit on one who stayed; now {after}"); }
            boss.HoldAttacksOf(0f); { int high = 0; string pipes = ""; for (float t = 0f; t < 12f; t += Time.deltaTime) { if (Kit.High) high++; if (!Shown.StartsWith("mandrill-bare") && !Shown.EndsWith("numb")) pipes = $"{Shown} in {boss.LastBossMove}"; p.Heal(); yield return null; } Check(high == 0 && pipes == "", $"afterwards: up the cable {high} frames in 12 s, its old look seen ({pipes})"); }
            Kit.Lay(Centre - 3f, .8f, 1); boss.hp = 1; Blow(9999); yield return Wait(.6f); string fell_ = Shown; yield return Wait(1.9f);
            Check(Left("Mandrill's crate") + Left("Mandrill's lamp") + Left("Mandrill's cable") + Left("Room dims") == 0 && Hazard.All.Count == 0 && fell_ == "mandrill-bare-death", $"beaten ({fell_}): {Left("Mandrill's crate")} crates, {Left("Mandrill's lamp")} lamps, {Left("Mandrill's cable")} cables, {Left("Room dims")} shades, {Hazard.All.Count} places left");
        }

        protected override IEnumerator Moves()
        {
            Awaken(999f);
            IEnumerator Again(float s = .5f) { yield return Over(16f); boss.HoldAttacksOf(999f); yield return Wait(s); }
            void Set(float hero, float it) { p.Teleport(Centre + hero, Mid, Mathf.Sign(it - hero)); boss.Teleport(Centre + it, Mid); level.SnapCamera(); }
            IEnumerator Aside() { while (Circles > 0 || Kit.High) { Hazard near = null; foreach (var h in Hazard.All) if (h && h.Owner == boss && Mathf.Abs(h.X - p.X) < 1.9f && Mathf.Abs(h.Depth - p.Depth) < 1f) near = h; if (near) yield return Go(p.X + (p.X >= near.X ? 3f : -3f), p.Depth, .3f); else if (boss.Telegraph && boss.Telegraph.enabled) { yield return Wait(.35f); yield return Go(p.X + (p.X > Centre ? -3f : 3f), p.Depth, .5f); } else yield return null; } }
            Say("爬缆：上去，灯一格一格亮，箱子落下来，再荡下来");
            Set(-3f, 2f); Kit.ForceStay = 4.6f; Kit.ForceSide = 1; Do("climb"); yield return Until(() => Kit.High, 3f); yield return Aside(); yield return Again();
            Say("呼群：箱子抖，放出小怪；打碎一个就少一个");
            if (Kit.Crates < 2) { Kit.Lay(Centre + 1f, 4.6f, 2); Kit.Lay(Centre - 1f, 1.2f, 0); } yield return Wait(.3f); Do("call"); yield return Again(1f); level.ClearEnemies(); yield return null; boss = level.SpawnBoss(Centre + 3f, Mid, Prefix); boss.maxHp = boss.hp = 1000000; yield return null; Kit.Peaked(); Awaken(999f);
            Say("腾跃"); Set(-3.5f, 3f); yield return Wait(.3f); Do("leap"); yield return Until(() => boss.State == EnemyState.Strike, 2f); yield return Go(p.X - 3f, p.Depth, .5f); yield return Again();
            Say("重拳：先捶地，两下到四下"); Set(-1.5f, 1f); Kit.ForceBlows = 3; Do("fists"); yield return Wait(.7f); yield return Go(p.X - 6f, p.Depth, 1.6f); yield return Again();
            Say("捶胸：低频，再炸开"); Set(-1.6f, 1f); Do("chest"); yield return Wait(.5f); yield return Go(p.X - 5f, p.Depth, .8f); yield return Again();
            Say("血过半：调度高峰，灯全红，箱子和石头"); Set(-2f, 3f); Do("peak"); yield return Until(() => Kit.High, 3f); yield return Aside(); yield return Again();
            Say("血低：扯断背缆，麻倒，起身前捶胸"); Set(-2f, 1.2f); Do("rip"); yield return Until(() => Kit.Fallen, 4f); yield return Go(boss.X - 2.2f, Mid, .4f); yield return Beat(2f, 7000); yield return Go(p.X - 5f, p.Depth, 1f); yield return Until(() => !Kit.Fallen, 4f); yield return Again();
            Kit.Ripped(); Say("扯断以后：只打近战，拳更快"); Set(-4f, 1f); Kit.ForceBlows = 4; Do("fists"); yield return Wait(.6f); yield return Go(p.X - 6f, p.Depth, 1.6f); yield return Again(1f);
        }
    }
}
#endif
