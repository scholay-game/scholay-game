#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    // 接线 (主创 12-28 「都按建议」): 攻击力 is on every hit from the first room on, 近战 means K, 近战技 and 体术, and what a piece deals
    // by itself grows with the hero's moves.
    public sealed partial class GearFxCheck
    {
        /// A hit of a move, as its kit deals it.
        void MoveHit(Enemy foe, int damage, string move) => DamageSystem.Deal(new DamagePacket
        {
            attacker = Hero, owner = Hero, source = DamageSource.Skill, min = damage, max = damage, noCrit = true, procCoef = 1f, move = move,
            reaction = new HitInfo { type = HitType.Light, dirX = Hero.Facing },
        }, foe);

        IEnumerator WiringChecks()
        {
            var growth = Hero.RunGrowth;
            Check(growth != null, "接线：这一局有成长（没有就量不到）");
            if (growth == null) yield break;
            var kept = (int[])growth.levels.Clone();
            void Study(int level) { for (int i = 0; i < growth.levels.Length; i++) growth.levels[i] = level; }

            // 攻击力: nothing learned at all, and it still counts, on every kind of blow
            Study(0);
            Clean(); yield return Frames(2);
            float start = Hero.Def.growthStart, shot0 = SchoolGrowth.For(Hero, DamageSource.Weapon);
            Wear("c4.arm"); yield return Frames(2);
            float craft = Hero.GearCraftDamage, shot1 = SchoolGrowth.For(Hero, DamageSource.Weapon), k1 = SchoolGrowth.For(Hero, DamageSource.Melee),
                pet1 = SchoolGrowth.For(Hero, DamageSource.Summon);
            Check(Mathf.Approximately(shot0, start) && craft >= .08f && Mathf.Abs(shot1 / start - (1f + craft)) < .001f && Mathf.Abs(k1 / start - (1f + craft)) < .001f
                  && Mathf.Abs(pet1 - (1f + craft)) < .001f, $"攻击力：一招没学时，液压臂让射击、K、随从都 ×{1f + craft:0.00}（原来 ×1）");

            // 近战: a 近战技 and a 体术 count, a 速射 does not
            string technique = PracticeSkillBook.GuideId(Hero.Def.id, 4, 0), martial = PracticeSkillBook.GuideId(Hero.Def.id, 5, 0), rapid = PracticeSkillBook.GuideId(Hero.Def.id, 2, 0);
            Clean(); yield return Frames(2);
            var foe = Tough(3f); yield return Frames(3);
            int Lost(string move) { int was = foe.hp; MoveHit(foe, 1000, move); return was - foe.hp; }
            int t0 = Lost(technique), m0 = Lost(martial), r0 = Lost(rapid);
            Wear("c1.winch"); yield return Frames(2);
            if (!foe || !foe.Alive) { foe = Tough(3f); yield return Frames(3); }
            int t1 = Lost(technique), m1 = Lost(martial), r1 = Lost(rapid);
            // the piece's own points may raise other numbers: the shot of a move is the yardstick
            float own = r1 / (float)r0;
            Check(t0 > 0 && Mathf.Abs(t1 / (float)t0 / own - 1.15f) < .01f && Mathf.Abs(m1 / (float)m0 / own - 1.15f) < .01f,
                $"近战：獾爪绞盘让近战技 {t0} → {t1}、体术 {m0} → {m1}，速射 {r0} → {r1}（不算）");
            Clean(); WearSet(1, 3); yield return Frames(2);
            foe = Tough(3f); yield return Frames(3);
            var wheel = Hero.GearFxOf<FlywheelRuleFx>();
            MoveHit(foe, 1, rapid); yield return null;
            float none = wheel.Percent;
            MoveHit(foe, 1, technique); yield return null;
            MoveHit(foe, 1, martial); yield return null;
            Check(none == 0f && Mathf.Approximately(wheel.Percent, 2f * RuleN(1, 2, "step")), $"飞轮：速射不算（+{none:0}%），近战技、体术各一下 +{wheel.Percent:0}%");

            // what a piece deals by itself
            var bites = new int[2]; var grows = new float[2];
            for (int i = 0; i < 2; i++)
            {
                Clean(); Wear("boss.1.复眼护目镜"); yield return Frames(2);
                Study(i == 0 ? 0 : 3);
                grows[i] = SchoolGrowth.OfGear(Hero);
                var a = Spawn("shieldmech", 2.5f); var b = Tough(3.5f);
                yield return Frames(3);
                int was = b.hp;
                Strike(a, 9999999);
                yield return new WaitForSeconds(.6f);
                bites[i] = was - b.hp;
            }
            float grown = grows[1] / grows[0];
            Check(bites[0] > 0 && grown > 1.3f && Mathf.Abs(bites[1] / (float)bites[0] - grown) < .1f, $"装备自己的伤害：小虫咬 {bites[0]}，学了 24 级后咬 {bites[1]}（应约 ×{grown:0.00}）");

            System.Array.Copy(kept, growth.levels, kept.Length);
            Clean();
        }
    }
}
#endif
