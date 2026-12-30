#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    // 主创 12-28 「都按建议」 (outputs/2026-12-28-装备重做/方案.md 七): the two new rules, 随从 and 架挡, the six new pieces and the 挂钩
    // that changed. The numbers wanted are gear.json's own.
    public sealed partial class GearFxCheck
    {
        static float FxN(string id, string key) { foreach (var k in DesignData.Current.Item(id).fx) if (k.key == key) return (float)k.value; return 0f; }
        static float HookN(string id, string key) { foreach (var k in DesignData.Current.Item(id).hooks) if (k.key == key) return (float)k.value; return 0f; }

        /// Every move at level 1. Taking a piece off unlearns what its points no longer carry (TrimLearned), so again after each change.
        void Learned() { var g = Hero.RunGrowth; if (g != null) for (int i = 0; i < g.levels.Length; i++) g.levels[i] = Mathf.Max(1, g.levels[i]); Hero.Kit?.RefreshRunSkills(); }

        /// 长按 K until the stance stands, then a blow `late` seconds into it.
        IEnumerator CatchOne(float late)
        {
            for (float t = 0; t < 3f && (Hero.State != PlayerState.Free || Hero.Invulnerable); t += Time.deltaTime) yield return null;
            Learned(); yield return null;
            var core = Move(PracticeSkillBook.GuideId(Hero.Def.id, 4, 0));
            if (core != null) core.ReadyAt = 0f;
            Hero.autoMeleePress = true; Hero.autoMeleeHeld = true;
            for (float t = 0; t < 1.5f && !Hero.InCatchStance; t += Time.deltaTime) yield return null;
            for (float t = 0; t < late; t += Time.deltaTime) yield return null;
            Hero.TakeHit(12, Hero.X + Hero.Facing * .8f, false);
            yield return null;
            Hero.autoMeleeHeld = false;
            for (float t = 0; t < 3f && Hero.State != PlayerState.Free; t += Time.deltaTime) yield return null;
        }

        /// One tap of J, counted by the hero's own shots (the counter a catch sets off throws things of its own).
        IEnumerator Tap()
        {
            yield return new WaitForSeconds(1f);
            for (float t = 0; t < 3f && Hero.State != PlayerState.Free; t += Time.deltaTime) yield return null;
            int before = Hero.ShotsFired;
            Hero.QueueRangedEdge(true); yield return null; Hero.QueueRangedEdge(false);
            for (float t = 0; t < 1.5f && Hero.ShotsFired == before; t += Time.deltaTime) yield return null;
            yield return null;
        }

        IEnumerator NewRuleChecks()
        {
            var growth = Hero.RunGrowth;
            if (growth == null) yield break;
            var kept = (int[])growth.levels.Clone();
            for (int i = 0; i < growth.levels.Length; i++) growth.levels[i] = 1;
            float room = PlayerController.PassiveChance;

            // 随从
            foreach (int tier in new[] { 0, 1, 2, 3 })
            {
                Clean(); Hero.ClearFollowers();
                if (tier > 0) WearSet(3, tier * 2 - 1);
                yield return Frames(2);
                float own = 0f;   // the pieces' own 挂钩 add to it too
                if (tier > 0) foreach (var id in Outfit(3, tier * 2 - 1)) own += HookN(id, "follow");
                float want = room + (own + (tier > 0 ? RuleN(3, tier, "follow") : 0f)) / 100f;
                Learned();
                int cap = PlayerController.MaxFollowers + (tier > 0 ? (int)RuleN(3, tier, "followers") : 0), came = 0;
                for (int i = 0; i < cap + 2; i++) if (Hero.AddFollower(null)) came++;
                float wide = FollowerFuse.BlastRadius(Hero) / SkillRules.FollowerBlastRadius, wantWide = 1f + (tier > 0 ? RuleN(3, tier, "burst") : 0f) / 100f;
                Check(Mathf.Abs(Hero.FollowerChance - want) < .001f && came == cap && Hero.Followers == cap && Mathf.Abs(wide - wantWide) < .001f,
                    $"随从 {(tier == 0 ? 0 : tier * 2 - 1)} 件：杀小怪 {Hero.FollowerChance:P0} 出随从，最多同时 {came} 只（应为 {cap}），最后那一炸范围 ×{wide:0.00}");
            }
            // a boss: one for each quarter of its health
            Clean(); Hero.ClearFollowers(); WearSet(3, 3);
            Learned();
            Enemy.AiPaused = true;
            var foe = Hero.Level.SpawnBoss(Hero.X + 4f, 2f, "prince"); foe.maxHp = foe.hp = 100000;
            yield return Frames(3);
            var rule = Hero.GearFxOf<FollowerRuleFx>();
            int asked = 0, wrong = 0;
            foreach (float left in new[] { .8f, .74f, .6f, .49f, .24f })
            {
                foe.hp = Mathf.RoundToInt(foe.maxHp * left);
                yield return Frames(3);
                int quarters = left > .75f ? 0 : left > .5f ? 1 : left > .25f ? 2 : 3;
                if (rule == null || rule.Asked != quarters) wrong++; else asked = rule.Asked;
            }
            Check(wrong == 0 && Hero.Followers >= 1, $"随从：领主的血掉到两成多，前后出了 {asked} 次（应为 3），场上 {Hero.Followers} 只");
            Enemy.AiPaused = false;
            Clean(); Hero.ClearFollowers();

            // 架挡
            foreach (int tier in new[] { 1, 2, 3 })
            {
                Clean(); WearSet(5, tier * 2 - 1); Hero.HealFraction(1f);
                yield return Frames(2);
                var brace = Hero.GearFxOf<BraceRuleFx>();
                bool sturdy = Mathf.Approximately(brace.HealthScale, 1f + RuleN(5, tier, "hp") / 100f);
                foe = Tough(3f);
                Dev.SetGod(false);
                int precise = Hero.PreciseCatches, tanked = Hero.TankedBlows, shots = Hero.BracedShots;
                Enemy.AiPaused = true;
                yield return CatchOne(PlayerController.CatchWindow + .08f);
                bool stood = Hero.TankedBlows == tanked + 1, loaded = Hero.BraceLoaded, plain = !brace.Sure;
                yield return CatchOne(0f);
                bool caught = Hero.PreciseCatches == precise + 1, sure = brace.Sure;
                bool light = Hero.ChargeShown > 1f;
                Dev.SetGod(true);
                yield return Tap();
                float power = Hero.LastRangedPower;
                bool gone = !Hero.BraceLoaded && Hero.BracedShots == shots + (tier >= 2 ? 1 : 0);
                bool crits = Hero.SureCrit(2f);
                yield return Tap();
                float after = Hero.LastRangedPower;
                Enemy.AiPaused = false;
                Check(sturdy && stood && caught && plain && loaded == tier >= 2 && light == tier >= 2 && gone && power > 1f == tier >= 2 && after <= 1f && sure == (tier == 3) && crits == (tier == 3),
                    $"架挡 {tier * 2 - 1} 件：硬扛（{stood}）上了一枪（{loaded}），精准（{caught}）必暴（{sure}），亮着（{light}），点一下 J 威力 {power:0.00}，再点一下 {after:0.00}");
            }
            // a sure one is a critical hit
            Clean(); WearSet(5, 5); yield return Frames(2);
            foe = Tough(2.5f); yield return Frames(3);
            int crit = 0, all = 0;
            void Count(HitEvent h) { if (h.owner == (ICombatant)Hero && h.chargePower > 1f) { all++; if (h.crit) crit++; } }
            CombatEvents.Hit += Count;
            for (int i = 0; i < 4; i++)
            {
                Hero.GearFxOf<BraceRuleFx>().Caught(true);
                if (!foe || !foe.Alive) { foe = Tough(2.5f); yield return Frames(3); }
                yield return Fire();
                yield return new WaitForSeconds(.9f);
            }
            CombatEvents.Hit -= Count;
            Check(all > 0 && crit == all, $"架挡 5 件：精准之后的蓄满弹打中 {all} 下，暴击 {crit} 下");

            System.Array.Copy(kept, growth.levels, kept.Length);
            Clean(); Hero.HealFraction(1f);
        }

        IEnumerator NewPieceChecks()
        {
            var growth = Hero.RunGrowth;
            if (growth == null) yield break;
            var kept = (int[])growth.levels.Clone();
            for (int i = 0; i < growth.levels.Length; i++) growth.levels[i] = 1;
            int was = Hero.CharIndex;

            Clean(); yield return Frames(2);
            float charge0 = Hero.ChargeSeconds, evade0 = Hero.EvadeWait, window0 = Hero.PreciseWindow, chance0 = Hero.FollowerChance;
            int cap0 = Hero.FollowerCap;
            Wear("gift.6");
            Check(Hero.FollowerCap == cap0 + (int)FxN("gift.6", "followers"), $"随从腰带：随从上限 {cap0} → {Hero.FollowerCap}");
            Clean(); Wear("c2.dice");
            Check(Mathf.Abs(Hero.FollowerChance - chance0 - HookN("c2.dice", "follow") / 100f) < .001f, $"灌铅骰子：出随从 {chance0:P0} → {Hero.FollowerChance:P0}");
            Clean(); Wear("c3.eel");
            Check(Mathf.Abs(Hero.EvadeWait / evade0 - (1f - HookN("c3.eel", "evade") / 100f)) < .001f, $"{DesignData.Current.Item("c3.eel").name}：空中规避间隔 {evade0:0.0} → {Hero.EvadeWait:0.0} 秒");
            Clean(); Wear("c5.catch");
            Check(Mathf.Approximately(Hero.PreciseWindow, FxN("c5.catch", "window")) && Hero.PreciseWindow > window0
                  && PlayerController.CatchOutcome(window0 + .03f, Hero.PreciseWindow) == CatchResult.Precise && PlayerController.CatchOutcome(window0 + .03f) == CatchResult.Tanked,
                $"接招衣：精准接招的空当 {window0:0.00} → {Hero.PreciseWindow:0.00} 秒");

            // 蓄力靴: sooner full, dearer while it charges
            Clean(); Wear("devil.3"); yield return Frames(2);
            float quick = Hero.ChargeSeconds;
            Dev.SetGod(false); Hero.HealFraction(1f);
            for (float t = 0; t < 3f && (Hero.State != PlayerState.Free || Hero.Invulnerable); t += Time.deltaTime) yield return null;
            int hp = Hero.Hp;
            Hero.ApplyDamage(20, new HitInfo { tick = true }, null);
            int idle = hp - Hero.Hp;
            Hero.QueueRangedEdge(true); yield return new WaitForSeconds(.5f);
            bool charging = Hero.IsChargingRanged;
            hp = Hero.Hp;
            Hero.ApplyDamage(20, new HitInfo { tick = true }, null);
            int busy = hp - Hero.Hp;
            Hero.QueueRangedEdge(false); yield return Frames(3);
            Dev.SetGod(true);
            Check(Mathf.Abs(quick / charge0 - (1f - FxN("devil.3", "charge") / 100f)) < .001f && charging && idle == 20 && busy == Mathf.RoundToInt(20 * (1f + FxN("devil.3", "hurt") / 100f)),
                $"蓄力靴：蓄满 {charge0:0.00} → {quick:0.00} 秒，挨 20 点平时掉 {idle}、蓄力时掉 {busy}（在蓄力 {charging}）");

            // 体术腰带 and 显卡: hits of a move, against the same hero with a shot's move as the yardstick
            string martial = PracticeSkillBook.GuideId(Hero.Def.id, 5, 0), technique = PracticeSkillBook.GuideId(Hero.Def.id, 4, 0);
            int Lost(string move) { var foe = Tough(3f); int full = foe.hp; MoveHit(foe, 1000, move); return full - foe.hp; }
            Clean(); yield return Frames(2);
            int m0 = Lost(martial), t0 = Lost(technique), max0 = Hero.maxHp;
            Clean(); Wear("devil.4"); yield return Frames(2);
            int m1 = Lost(martial), t1 = Lost(technique);
            float scale = Hero.GearFxOf<NumbersFx>().HealthScale;
            Check(Mathf.Abs(m1 / (float)m0 / (t1 / (float)t0) - (1f + FxN("devil.4", "body") / 100f)) < .01f && Mathf.Approximately(scale, 1f + FxN("devil.4", "hp") / 100f),
                $"体术腰带：体术 {m0} → {m1}，近战技 {t0} → {t1}（不算），生命上限 ×{scale:0.00}（{max0} → {Hero.maxHp}）");

            // 速射靴 and 变身靴 on the heroes themselves
            for (int hero = 0; hero < 4; hero++)
            {
                var loads = new int[2];
                for (int with = 0; with < 2; with++)
                {
                    yield return As((hero + 1) % 4); yield return As(hero);   // whatever the last cast left goes with the hero
                    if (with == 1) Wear("c6.rapid");
                    yield return Frames(3);
                    Learned(); yield return null;
                    var skill = Move(PracticeSkillBook.GuideId(Hero.Def.id, 2, 1));
                    if (skill == null) break;
                    skill.ReadyAt = 0f;
                    Hero.UseSkillForTest(skill);
                    for (float t = 0; t < 3f && Hero.Supply == null; t += Time.deltaTime) yield return null;
                    loads[with] = Hero.Supply?.SupplyCapacity ?? 0;
                }
                // the last cast is an 乌斯塔 move: 显卡 raises what it hits for
                Clean(); yield return null;
                float move0 = SchoolGrowth.For(Hero, DamageSource.Skill) / (1f + Hero.GearCraftDamage);
                Wear("c4.gpu");
                float move1 = SchoolGrowth.For(Hero, DamageSource.Skill) / (1f + Hero.GearCraftDamage);
                Check(Mathf.Abs(move1 / move0 - (1f + HookN("c4.gpu", "ustadi") / 100f)) < .001f, $"显卡：{Hero.Def.id} 的速射招 ×{move1 / move0:0.00}");
                Check(loads[0] > 0 && Mathf.Abs(loads[1] - loads[0] * (1f + FxN("c6.rapid", "rapid") / 100f)) <= 1.01f, $"速射靴：{Hero.Def.id} 一次 {loads[0]} → {loads[1]} 发");
            }
            foreach (int hero in new[] { 1, 2, 3 })
            {
                var spans = new float[2];
                for (int with = 0; with < 2; with++)
                {
                    yield return As((hero + 1) % 4); yield return As(hero);
                    if (with == 1) Wear("gift.7");
                    yield return Frames(3);
                    Learned(); yield return null;
                    var skill = Move(Hero.Def.id + (hero == 1 ? ".fumbo.ride.a" : ".fumbo.transform.b"));
                    if (skill == null) break;
                    skill.ReadyAt = 0f;
                    Hero.UseSkillForTest(skill);
                    for (float t = 0; t < 5f && Span() <= 0f; t += Time.deltaTime) yield return null;
                    spans[with] = Span() / (hero == 1 ? Hero.maxHp : 1f);   // 巴克's armour is a share of his own health
                }
                float Span() => hero == 1 ? Hero.SuitHealth.max : Hero.TimedForm?.FormSeconds ?? 0f;
                Check(spans[0] > 0f && Mathf.Abs(spans[1] / spans[0] - (1f + FxN("gift.7", "form") / 100f)) < .02f, $"变身靴：{Hero.Def.id} {(hero == 1 ? "重铠的血（生命上限的几倍）" : "变身秒数")} {spans[0]:0.##} → {spans[1]:0.##}");
            }
            yield return As((was + 1) % 4); yield return As(was);

            System.Array.Copy(kept, growth.levels, kept.Length);
            Clean(); Hero.HealFraction(1f);
        }

        Skill Move(string id) => Hero.Kit is YamiKit yami ? yami.TestSkill(id) : Hero.Kit.PracticeSkill(id);
    }
}
#endif
