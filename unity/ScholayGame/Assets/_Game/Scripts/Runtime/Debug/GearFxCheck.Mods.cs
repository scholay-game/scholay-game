#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // 改装件 (主创 12-23: 弹药, 弹头, 机件): what the new pieces and the re-sorted ones do on the hero.
    public sealed partial class GearFxCheck
    {
        int LevelOf(AmmoAffix a) => Hero.Rounds.Active().Where(x => x.affix == a).Sum(x => x.level);

        IEnumerator ModChecks()
        {
            var g = DesignData.Current.gear;
            Bag.doneForTests = 0;
            // an ordinary piece brings its affixes by itself, 穿透 and 追踪 too
            foreach (var (id, a, b) in new[] { ("c2.mixer", AmmoAffix.Fire, AmmoAffix.Ice), ("c3.fin", AmmoAffix.Pierce, AmmoAffix.Homing) })
            {
                Clean(); Wear(id); yield return Frames(2);
                Check(LevelOf(a) == 1 && LevelOf(b) == 1 && Hero.Rounds.Active().Count == 2, $"{DesignData.Current.Item(id).name}：子弹带 {a} {LevelOf(a)} 级、{b} {LevelOf(b)} 级");
            }
            foreach (var (id, a, s) in new[] { ("c1.burner", AmmoAffix.Fire, StatusDef.Burn), ("c3.post", AmmoAffix.Shock, StatusDef.Shock), ("c4.nitrogen", AmmoAffix.Ice, StatusDef.Chill) })
            {
                Clean(); Wear(id); yield return Frames(2);
                Check(LevelOf(a) == 1 && Hero.GearStackBonus(s) == 1, $"{DesignData.Current.Item(id).name}：子弹带 {a} {LevelOf(a)} 级，多叠 {Hero.GearStackBonus(s)} 层");
            }

            // 獾爪绞盘: every melee blow, a shot not
            Clean(); Wear("c1.winch");
            Check(Mathf.Approximately(Hero.GearMeleeScale, 1.15f), $"獾爪绞盘：近战伤害 ×{Hero.GearMeleeScale:0.00}");

            // 撞锤: the first melee blow after a roll, and only that one
            Clean(); Wear("c4.ram");
            var foe = Spawn("shieldmech", 2f); yield return Frames(3);
            foe.maxHp = foe.hp = 100000;
            int Lost(int damage, DamageSource source) { int was = foe.hp; Strike(foe, damage, source: source); return was - foe.hp; }
            int plain = Lost(1000, DamageSource.Melee); yield return Frames(2);
            CombatEvents.Act(Hero, ActionKind.Dodge);
            int shot = Lost(1000, DamageSource.Weapon); yield return Frames(2);
            int first = Lost(1000, DamageSource.Melee); yield return Frames(2);
            int second = Lost(1000, DamageSource.Melee);
            Check(plain > 0 && Mathf.Abs(first / (float)plain - 1.4f) < .01f && second == plain && shot > 0,
                $"撞锤：平时 {plain}，翻滚后先开一枪不算，第一下近战 {first}，第二下 {second}");
            CombatEvents.Act(Hero, ActionKind.Dodge);
            yield return new WaitForSeconds(3.1f);
            Check(Mathf.Approximately(Hero.GearMeleeScale, 1f), $"撞锤：翻滚 3 秒后没打，加伤过期（×{Hero.GearMeleeScale:0.00}）");

            // 导火索: what a fallen enemy carried goes to the one beside it, not to a far one; one that carried nothing passes nothing
            Clean(); Wear("c2.fuse");
            var a1 = Spawn("shieldmech", 2f); var near = Spawn("shieldmech", 3f); var far = Spawn("shieldmech", 7f);
            yield return Frames(3);
            foreach (var e in new[] { a1, near, far }) { e.maxHp = e.hp = 100000; e.Status.ClearAll(); }
            a1.Status.Apply(StatusDef.Burn, 3, Hero); a1.Status.Apply(StatusDef.Shock, 1, Hero);
            Strike(a1, 9999999); yield return Frames(3);
            Check(near.Status.Stacks(StatusDef.Burn) == 2 && near.Status.Stacks(StatusDef.Shock) == 1 && !near.Status.Has(StatusDef.Chill) && far.Status.Count == 0,
                $"导火索：倒下的带火 3 层、电 1 层，旁边那只得到火 {near.Status.Stacks(StatusDef.Burn)}、电 {near.Status.Stacks(StatusDef.Shock)}，远处 {far.Status.Count} 种");

            // the caps: at most four affixes live, however many the pieces bring
            Clean(); Bag.doneForTests = 6;
            foreach (var id in new[] { "c2.mixer", "mod.arc", "c3.fin", "mod.split" }) Wear(id);
            yield return Frames(2);
            Check(Bag.worn.Count(p => p.slot == "mod") == 4 && Hero.Rounds.Active().Count == AmmoLoadout.MaxAffixes, $"四件带来六种，子弹上同时 {Hero.Rounds.Active().Count} 种");
            Bag.doneForTests = -1;
            Clean();
        }
    }
}
#endif
