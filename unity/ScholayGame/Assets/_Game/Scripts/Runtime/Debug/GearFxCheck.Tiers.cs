#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // The five sets' rules at one, three and five pieces worn (GearSets.cs, 主创 12-28; 随从 and 架挡 are in GearFxCheck.Twelve28.cs), the kinds of armour, and that any three
    // pieces of a set light it. The numbers wanted are gear.json's own.
    public sealed partial class GearFxCheck
    {
        static float RuleN(int set, int tier, string key)
        {
            var r = DesignData.Current.gear.rules.First(x => x.chapter == set);
            float Of(KeyNum[] fx, float fallback) { foreach (var k in fx) if (k.key == key) return (float)k.value; return fallback; }
            return tier == 1 ? Of(r.t1.fx, 0f) : tier == 2 ? Of(r.fx, 0f) : Of(r.t5.fx, Of(r.fx, 0f));
        }

        void Bolt(Enemy foe, Element element) => DamageSystem.Deal(new DamagePacket { attacker = Hero, owner = Hero, source = DamageSource.Weapon, element = element,
            min = 10, max = 10, noCrit = true, procCoef = 1f, reaction = new HitInfo { type = HitType.Light, dirX = Hero.Facing } }, foe);

        IEnumerator TierChecks()
        {
            var g = DesignData.Current.gear;
            Hero.HealFraction(1f);

            // any three pieces of a set light its rule at the second tier, on every hero's body, and none needs a certain piece
            var dark = new List<string>();
            for (int s = 1; s <= 5; s++)
            {
                var five = Outfit(s, 5);
                for (int a = 0; a < 5; a++) for (int b = a + 1; b < 5; b++) for (int c = b + 1; c < 5; c++)
                {
                    Clean(); Wear(five[a]); Wear(five[b]); Wear(five[c]);
                    var fx = Hero.GearFxNow.FirstOrDefault(f => f.item.id == "rule." + s);
                    bool elements = s != 2 || Hero.Rounds.Active().Any(x => x.affix == AmmoAffix.Fire) && Hero.Rounds.Active().Any(x => x.affix == AmmoAffix.Ice);
                    if (fx == null || fx.tier != 2 || !elements) dark.Add($"{s}:{five[a]}+{five[b]}+{five[c]}");
                    yield return null;   // the bullets' attributes are worked out once a frame
                }
            }
            Check(dark.Count == 0, $"五套各任意 3 件都点亮第二档（50 种搭配，没亮的：{(dark.Count == 0 ? "无" : string.Join("；", dark))}）");

            // the kinds of armour: a heavy, a light and a cloth piece each add their own gain and price to the hooks
            foreach (var kind in g.armours)
            {
                Clean();
                var it = g.items.First(i => i.type == "set" && i.armour == kind.id);
                Wear(it.id);
                bool all = kind.hooks.All(h => Mathf.Approximately(Hero.GearHook(h.key), (float)(h.value + it.hooks.Where(k => k.key == h.key).Sum(k => k.value))));
                Check(all && it.attr == kind.attr, $"{kind.name}：{it.name}带上 {string.Join("、", kind.hooks.Select(h => $"{h.key} {h.value:+0;-0}"))}，主属性 {it.attr}");
            }

            // 飞轮
            var foe = Tough(3f);
            foreach (int tier in new[] { 1, 2, 3 })
            {
                Clean(); WearSet(1, tier * 2 - 1);
                foe = Tough(3f);
                yield return Frames(3);
                var wheel = Hero.GearFxOf<FlywheelRuleFx>();
                float speed0 = Hero.Stats.Get(Stat.AttackSpeed), cap = RuleN(1, tier, "cap"), step = RuleN(1, tier, "step");
                Strike(foe, 1);   // a shot does not spin it
                float shot = wheel.Percent;
                Strike(foe, 1, source: DamageSource.Melee); Strike(foe, 1, source: DamageSource.Melee);   // one swing, two enemies' worth
                float once = wheel.Percent;
                for (int i = 0; i < 12; i++) { yield return null; Strike(foe, 1, source: DamageSource.Melee); }
                float top = wheel.Percent, faster = Hero.Stats.Get(Stat.AttackSpeed) - speed0, melee = Hero.GearMeleeScale;
                yield return new WaitForSeconds(RuleN(1, tier, "hold") + .6f);
                float left = wheel.Percent;
                Check(wheel.tier == tier && shot == 0f && Mathf.Approximately(once, step) && Mathf.Approximately(top, cap) && faster > 0f
                      && (tier == 3 ? left > cap - 6f && left < cap && Mathf.Approximately(melee, 1.25f) && Hero.GearMeleeScale == 1f : left == 0f && melee == 1f),
                    $"飞轮 {tier * 2 - 1} 件：近战一下 +{once:0}%，叠到 +{top:0}%（射击不算），近战伤害 ×{melee:0.00}，停手后 +{left:0.#}%");
            }

            // 混调
            foreach (int tier in new[] { 1, 2, 3 })
            {
                Clean(); WearSet(2, tier * 2 - 1);
                var a = Tough(3f); var b = Tough(3.6f);
                yield return Frames(3);
                var mix = Hero.GearFxOf<MixRuleFx>();
                bool fire = Hero.GearFxAffix("fire") == 1, ice = Hero.GearFxAffix("ice") == (tier >= 2 ? 1 : 0);
                a.Status.Apply(StatusDef.Burn, 1, Hero);
                yield return null;
                int ahp = a.hp, bhp = b.hp;
                Bolt(a, Element.Fire); yield return Frames(2);
                int same = mix.Count;
                Bolt(a, Element.Ice); yield return Frames(3);
                Check(mix.tier == tier && fire && ice && same == 0 && mix.Count == (tier >= 2 ? 1 : 0) && a.hp < ahp && (b.hp < bhp) == (tier == 3),
                    $"混调 {tier * 2 - 1} 件：带火（{fire}）{(tier >= 2 ? "带冰" : "不带冰")}（{ice}），火上加冰炸 {mix.Count} 次，旁边那只掉 {bhp - b.hp}");
            }

            // 超频: numbers only
            const int set = 4;
            foreach (int tier in new[] { 1, 2, 3 })
                {
                    Clean(); WearSet(set, tier * 2 - 1);
                    var frame = Hero.GearFxOf<FrameRuleFx>();
                    float hpScale = frame.HealthScale, speed1 = Hero.Stats.Get(Stat.AttackSpeed), move1 = Hero.Stats.Get(Stat.MoveSpeed), taken1 = Hero.Stats.Get(Stat.DamageTaken);
                    int max1 = Hero.maxHp;
                    frame.Off();
                    float speed2 = Hero.Stats.Get(Stat.AttackSpeed), move2 = Hero.Stats.Get(Stat.MoveSpeed), taken2 = Hero.Stats.Get(Stat.DamageTaken);
                    bool Way(float with, float without, string key, float sign) { float n = RuleN(set, tier, key) * sign; return n > 0f ? with > without + .001f : n < 0f ? with < without - .001f : Mathf.Abs(with - without) < .001f; }
                    Check(frame.tier == tier && Mathf.Approximately(hpScale, 1f + RuleN(set, tier, "hp") / 100f) && Way(speed1, speed2, "aspd", 1f) && Way(move1, move2, "move", 1f) && Way(taken1, taken2, "def", -1f),
                        $"超频 {tier * 2 - 1} 件：生命上限 ×{hpScale:0.00}（{max1}），攻速 {speed2:0.00} → {speed1:0.00}，移速 {move2:0.00} → {move1:0.00}，受伤 {taken2:0.00} → {taken1:0.00}");
                }

            Dev.SetGod(true);
            Hero.HealFraction(1f);
            Clean();
        }
    }
}
#endif
