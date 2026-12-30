#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// Attack speed on the shots, and that every piece and set rule in the drops is at work.
    public sealed partial class GearFxCheck
    {
        /// One tap of J, then its recovery.
        IEnumerator Fire()
        {
            int before = Shot.Spawned;
            for (float t = 0; t < 1.5f && Hero.State != PlayerState.Free; t += Time.deltaTime) yield return null;
            Hero.QueueRangedEdge(true);
            yield return null;
            Hero.QueueRangedEdge(false);
            for (float t = 0; t < 1.5f && Shot.Spawned == before; t += Time.deltaTime) yield return null;
            fired = Shot.Spawned - before;
        }
        int fired;

        IEnumerator As(int character)
        {
            Clean();
            for (float t = 0; t < 2f && Hero.State != PlayerState.Free; t += Time.deltaTime) yield return null;
            if (Hero.CharIndex != character && !CharacterSelection.TryDeveloperSwitch(character, out var reason)) Check(false, "换角色：" + reason);
            yield return Frames(3);
        }

        Enemy Tough(float ahead)
        {
            var foe = Spawn("shieldmech", ahead);
            if (foe) foe.maxHp = foe.hp = 100000;
            return foe;
        }

        IEnumerator ShotChecks()
        {
            int was = Hero.CharIndex;
            yield return As(3);
            // 射速 (主创 12-21): attack speed shortens 巴克's reload as much as the time between his shots
            yield return As(1);
            Clean();
            var token = new object();
            float plainReload = Hero.ReloadSeconds, plainGap = Hero.FireInterval;
            Hero.Stats.Add(StatMod.Pct(Stat.AttackSpeed, .5f), token);
            float fastReload = Hero.ReloadSeconds, fastGap = Hero.FireInterval;
            yield return Fire(); yield return Fire();
            for (float t = 0; t < 1f && !Hero.Reloading; t += Time.deltaTime) { Hero.StartReload(); yield return null; }
            float took = 0f;
            for (; took < 3f && (Hero.Reloading || Hero.Ammo < 2); took += Time.deltaTime) yield return null;
            Hero.Stats.RemoveSource(token);
            Check(Mathf.Abs(fastReload - plainReload / 1.5f) < .01f && Mathf.Abs(fastGap - plainGap / 1.5f) < .01f && took < plainReload * .85f,
                $"射速：攻速 +50% 时巴克换弹 {plainReload:0.00} → {fastReload:0.00} 秒（实测 {took:0.00}），两枪间隔 {plainGap:0.00} → {fastGap:0.00} 秒");

            yield return As(was);
            Clean();
        }

        /// No piece with a 词条 that can drop is without its effect, and every set rule works.
        void AllLive()
        {
            var g = DesignData.Current.gear;
            var asleep = g.items.Where(it => !it.hold && !string.IsNullOrEmpty(it.use) && it.type != "affix" && it.type != "stat" && it.type != "filler" && !GearEffects.Live(it.id)).Select(it => it.id).ToList();
            Check(asleep.Count == 0, $"能掉落的装备都有效果（还没生效：{(asleep.Count == 0 ? "无" : string.Join("、", asleep))}）");
            var rules = g.rules.Where(r => !GearEffects.RuleLive(r.chapter)).Select(r => r.name).ToList();
            Check(rules.Count == 0, $"五套规则都有效果（还没生效：{(rules.Count == 0 ? "无" : string.Join("、", rules))}）");
        }
    }
}
#endif
