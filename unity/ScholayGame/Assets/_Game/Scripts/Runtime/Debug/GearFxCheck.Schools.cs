#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // 主创 12-28 「改掉」 (outputs/2026-12-28-装备重做/41招算错派.md): every move's hits grow with the move's own school. The moves are
    // read off the skill book and SkillCastTimings, so one added later is cast here too. Every move is cast, wind-up or not: what lands
    // late must keep its own school as well.
    public sealed partial class GearFxCheck
    {
        /// Moves without a wind-up that deal no damage of a move's own: 机械翅膀 only keeps him up.
        static readonly HashSet<string> NoDamage = new() { "gorilla.fumbo.ride.core" };

        IEnumerator MoveSchoolChecks()
        {
            if (Hero.RunGrowth == null) yield break;
            int was = Hero.CharIndex, moves = 0;
            bool paused = Enemy.AiPaused;
            Enemy.AiPaused = true;
            for (int hero = 0; hero < 4; hero++)
            {
                yield return As(hero);
                string id = Hero.Def.id;
                var growth = Hero.RunGrowth;   // each hero has his own
                var kept = (int[])growth.levels.Clone();
                castBefore.Clear();
                // each school its own level, so a hit reckoned by the wrong one shows: 8, 16 and 24 in all
                void Study()
                {
                    for (int route = 0; route < 6; route++)
                        for (int stage = 0; stage < RunSkillGrowth.Stages; stage++) growth.levels[route * RunSkillGrowth.Stages + stage] = route / 2 + 1;
                    Hero.Kit?.RefreshRunSkills();
                }
                Study(); yield return null;
                bool levelled = Enumerable.Range(0, 3).All(s => SchoolGrowth.Levels(growth, s) == 8 * (s + 1));
                Check(levelled, $"招的派：{id} 三派等级 {SchoolGrowth.Levels(growth, 0)}、{SchoolGrowth.Levels(growth, 1)}、{SchoolGrowth.Levels(growth, 2)}");

                // a real move of 符巫姆 first: its pets stay about and hit as 符巫姆 the whole time
                yield return Rested();
                var before = Move(PracticeSkillBook.GuideId(id, 1, 1));
                bool cast = before != null && Hero.UseSkillForTest(before);
                for (float t = 0; t < 3f && (Hero.CastingSkill != null || Hero.State != PlayerState.Free); t += Time.deltaTime) yield return null;
                castBefore.Add(PracticeSkillBook.GuideId(id, 1, 1));
                Check(cast && Hero.CastRoute == 1, $"招的派：{id} 先放一招召唤（{before?.name}），这时算第 {Hero.CastRoute} 条路线");

                for (int route = 0; route < 6; route++)
                    for (int stage = 0; stage < RunSkillGrowth.Stages; stage++)
                    {
                        string guide = PracticeSkillBook.GuideId(id, route, stage);
                        var skill = Move(guide);
                        bool woundUp = skill != null && SkillCastTimings.Duration(id, skill) > 0f;
                        if (!woundUp) moves++;
                        int school = route / 2;
                        string other = PracticeSkillBook.GuideId(id, (school + 1) % 3 * 2 + 1, 1);
                        string name = $"招的派：{skill?.name ?? PracticeSkillBook.Name(guide)}（{guide}{(woundUp ? "" : "，没有起手")}）";
                        Hero.MoveNow = other;
                        if (skill == null || skill.passive || guide.EndsWith("ustadi.charge.core"))
                        {   // held J is 乌斯塔's, a follower 符巫姆's, whatever was cast before
                            yield return Rested();
                            if (skill == null && stage != 0) { Check(false, name + " 拿不到这一招"); continue; }
                            var source = school == SchoolGrowth.Fumbo ? DamageSource.Summon : DamageSource.Weapon;
                            bool known = SchoolGrowth.Of(Hero, source, null, out int passive, out _);
                            Check(known && passive == school && Hero.Supply == null && Hero.TimedForm == null, $"{name} 被动，算{(known ? SchoolGrowth.Names[passive] : "哪派都不是")}");
                            continue;
                        }
                        Study(); yield return null;   // a piece or a kill may have moved them
                        float want = SchoolGrowth.Grow(Hero.Def, SchoolGrowth.Levels(growth, school)), got = SchoolGrowth.For(Hero, DamageSource.Skill, guide);
                        yield return CastOne(guide, skill, other);
                        bool none = NoDamage.Contains(guide);
                        Check(went && Mathf.Abs(got - want) < .001f && wrongHits.Count == 0 && (woundUp || (none ? moveHits == 0 : moveHits > 0)),
                            $"{name} 放出 {went}，打中 {moveHits} 下，算{SchoolGrowth.Names[school]} ×{got:0.00}" + (wrongHits.Count > 0 ? "，算错的：" + string.Join("、", wrongHits) : ""));
                    }
                System.Array.Copy(kept, growth.levels, kept.Length);
                Hero.Kit?.RefreshRunSkills();
            }
            Check(moves >= 41, $"招的派：没有起手的招一共查了 {moves} 招");
            Enemy.AiPaused = paused;
            yield return As((was + 1) % 4); yield return As(was);
            Clean(); Hero.HealFraction(1f);
        }

        bool went;
        int moveHits;
        readonly HashSet<string> wrongHits = new(), castBefore = new();   // castBefore: a storm or a trap of a move cast before may still be there

        /// Free again: no wind-up, no shots left, no form, and 巴克's gun put away (Origin-12 empty takes three seconds).
        IEnumerator Rested()
        {
            for (float t = 0; t < 20f && (Hero.State != PlayerState.Free || Hero.Supply != null || Hero.TimedForm != null || Hero.CastingSkill != null || Hero.Body.height > .05f
                 || Hero.Kit is BuckKit { Combat: { RangedBusy: true } }); t += Time.deltaTime) yield return null;
        }

        /// Casts it with four tough ones ahead, taps J and K while it hands out shots or blows, and all along the hero passes for
        /// one who has just cast `other`: only what the hit itself names can put it right.
        IEnumerator CastOne(string guide, Skill skill, string other)
        {
            DevMode.KillAll();
            yield return Rested();
            Hero.Teleport(LevelDirector.PlayerMinX + 2.5f, Hero.Depth, 1f);
            yield return Frames(2);
            foreach (float ahead in new[] { .8f, 1.7f, 2.7f, 3.7f }) Tough(ahead);
            yield return Frames(3);
            int route = PracticeSkillBook.RouteOfSkill(guide);
            moveHits = 0; wrongHits.Clear();
            void Struck(HitEvent e)
            {
                if (e.owner != (ICombatant)Hero || e.source != DamageSource.Skill) return;
                if (PracticeSkillBook.RouteOfSkill(e.move) is int at && at == route) { if (e.damage > 0) moveHits++; }
                else if (e.move == other || !castBefore.Contains(e.move ?? "")) wrongHits.Add(string.IsNullOrEmpty(e.move) ? "没写是哪一招" : e.move);
            }
            CombatEvents.Hit += Struck;
            skill.ReadyAt = 0f;
            Hero.MoveNow = other;
            went = Hero.UseSkillForTest(skill);
            bool down = false;
            float quiet = 0f;
            for (float t = 0; went && t < 9f && quiet < 2.6f; t += Time.deltaTime)
            {
                Hero.MoveNow = other;
                bool supply = Hero.Supply != null;
                if (supply && Hero.Supply is ComboStance) { if (Time.frameCount % 6 == 0) Hero.autoMeleePress = true; }
                else if (supply || down) { if (Time.frameCount % 4 == 0) { down = supply && !down; Hero.QueueRangedEdge(down); } }
                quiet = supply || Hero.State != PlayerState.Free ? 0f : quiet + Time.deltaTime;   // what lands late has this long
                yield return null;
            }
            if (down) Hero.QueueRangedEdge(false);
            CombatEvents.Hit -= Struck;
            castBefore.Add(guide);
        }
    }
}
#endif
