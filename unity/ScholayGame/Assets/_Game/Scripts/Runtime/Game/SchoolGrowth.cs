using UnityEngine;

namespace ScholayGame
{
    /// 整局难度 A + B (主创 12-21, 「都按建议」): in a run, a hero's damage grows only with the school it studies.
    /// The six routes are three schools, as SkillOccupancy.Attr counts them: 符巫姆 (Fa + Fb: summons and forms),
    /// 乌斯塔 (Ua + Ub: J, air shots and ranged moves), 塔吉巴 (Ta + Tb: K and melee moves). L is the sum of the school's
    /// skill levels (two routes × four moves × up to 5: 0–40) and Grow(L) = 1 + Gain·L/(L + Knee) (1.0 at 0, ≈1.55 at 8,
    /// ≈2.05 at 40).
    /// - 普攻 (J, air shots, K) start at Start of the old numbers (each hero's own since 12-22, .65 for all before) and grow with
    ///   their own school: Start × Grow(L). The school not studied stays at Start; nothing weakens another school.
    /// - Moves, summons and forms keep today's absolute numbers and grow from there: Grow(L) of the move's own school
    ///   (the ÷0.65 of the table: a move just learned is as strong as today).
    /// - 技艺's damage (gear d.atk, points and 攻击力 挂钩) multiplies every hit from the first room on (主创 12-28 「都按建议」; from
    ///   12-21 to then only the grown part, so it did nothing before the first levels). Statuses keep to 状态强度.
    /// - What a piece deals by itself (混调's burst, 复眼's bug) grows with the hero's most studied school (OfGear).
    /// The 数据 tiers' damage stays a flat bonus on Stat.Damage, as before.
    /// Outside a run (camp trial, developer all-skills, the editor checks: no RunGrowth) everything stays at 1 (+ 技艺).
    /// Applied once per hit in DamageSystem.Deal, on the hero that owns the hit (its summons' hits too).
    public static class SchoolGrowth
    {
        /// Start and Gain are each hero's own (CharacterDef.growthStart, growthGain); Knee is one for everyone (growth.knee).
        public static float Knee = 12f;
        public const int Fumbo = 0, Ustadi = 1, Tajriba = 2;
        internal static readonly string[] Names = { "符巫姆", "乌斯塔", "塔吉巴" };

        internal static float Grow(CharacterDef hero, int levels) =>
            1f + hero.growthGain * levels / (levels + Mathf.Max(.01f, Knee));

        /// The school's skill levels added up (its two routes, every stage).
        internal static int Levels(RunSkillGrowth growth, int school)
        {
            if (growth == null || school < 0 || school > 2) return 0;
            int sum = 0;
            for (int route = school * 2; route < school * 2 + 2; route++)
                for (int stage = 0; stage < RunSkillGrowth.Stages; stage++) sum += growth.Level(route, stage);
            return sum;
        }

        /// The school a hit belongs to and whether it is a 普攻 (starts at Start) or a move's (starts at 1). False: no
        /// school (statuses, item effects, a move whose route is not known). `move`: the move the hit itself names, so what
        /// lands late keeps the school of the move that threw it; a hit that names none is the current move's.
        internal static bool Of(PlayerController hero, DamageSource source, string move, out int school, out bool plain)
        {
            school = -1; plain = false;
            bool form = hero.TimedForm != null;        // a form's own blows are the form's (符巫姆)
            bool supply = hero.Supply != null;         // a fast-fire move's shots and swings are the move's
            switch (source)
            {
                case DamageSource.Weapon:
                case DamageSource.AirShot:
                    if (form) { school = Fumbo; return true; }
                    if (supply) return MoveSchool(hero, move, out school);
                    school = Ustadi; plain = true; return true;
                case DamageSource.Melee:
                    if (form) { school = Fumbo; return true; }
                    if (supply) return MoveSchool(hero, move, out school);
                    school = Tajriba; plain = true; return true;
                case DamageSource.Summon:
                    school = Fumbo; return true;
                case DamageSource.Skill:
                    return MoveSchool(hero, move, out school);
                default:
                    return false;
            }
        }

        static bool MoveSchool(PlayerController hero, string move, out int school)
        {
            int route = PracticeSkillBook.RouteOfSkill(move);
            if (route < 0) route = hero.CastRoute;
            school = route >= 0 ? route / 2 : -1;
            return school >= 0;
        }

        /// Whether a hit is the hero's melee (近战 挂钩, 飞轮, 撞锤; 主创 12-28): K, and the moves of 塔吉巴 (近战技 and 体术).
        /// `move`: the move the hit itself names, else the last one cast.
        internal static bool IsMelee(PlayerController hero, DamageSource source, string move)
        {
            if (source == DamageSource.Melee) return true;
            int route = MoveRoute(hero, source, move);
            return route >= 0 && route / 2 == Tajriba;
        }

        /// Whether a hit is one of 体术's moves (Tb; the body 挂钩).
        internal static bool IsMartial(PlayerController hero, DamageSource source, string move) => MoveRoute(hero, source, move) == PlayerController.ComboSlot;

        /// The route of the hero's own move a hit belongs to, or -1.
        static int MoveRoute(PlayerController hero, DamageSource source, string move)
        {
            if (!hero || source != DamageSource.Skill || hero.TimedForm != null) return -1;
            int route = PracticeSkillBook.RouteOfSkill(move);
            return route < 0 ? hero.CastRoute : route;
        }

        /// × what a worn piece deals by itself: a move's growth, by the school studied most, and 技艺. 1 with nothing learned.
        internal static float OfGear(PlayerController hero)
        {
            if (!hero) return 1f;
            int most = 0;
            if (hero.RunGrowth != null) for (int s = 0; s < 3; s++) most = Mathf.Max(most, Levels(hero.RunGrowth, s));
            return Grow(hero.Def, most) * (1f + hero.GearCraftDamage);
        }

        /// The multiplier for one hit of `source` dealt by (or for) `hero`.
        static readonly string[] SchoolHook = { "fumbo", "ustadi", "tajriba" };

        internal static float For(PlayerController hero, DamageSource source, string move = null)
        {
            if (!hero) return 1f;
            float craft = hero.GearCraftDamage;
            var growth = hero.RunGrowth;
            if (growth == null) return 1f + craft;   // outside a run: as before 12-21 (技艺 on every hit)
            if (!Of(hero, source, move, out int school, out bool plain)) return 1f;
            float grow = Grow(hero.Def, Levels(growth, school)) * (1f + craft);
            // 12-22 挂钩 fumbo / ustadi / tajriba: that school's skills (not its normal attacks)
            return plain ? hero.Def.growthStart * grow : grow * (1f + hero.GearHook(SchoolHook[Mathf.Clamp(school, 0, 2)]) / 100f);
        }
    }
}
