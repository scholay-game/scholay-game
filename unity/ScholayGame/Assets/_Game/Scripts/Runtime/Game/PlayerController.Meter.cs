using UnityEngine;

namespace ScholayGame
{
    // The bar over the head (0.2.0 M3 step 4): what it shows, as lamps (MeterReading; DamageNumbers draws them).
    // 主创 12-06: no words, only shapes, and the shapes carry the meaning: one lamp per unit (Buck's two shells, the
    // rounds of a string), a charge filling two lamps one after the other, and a special unit in its own colour.
    public partial class PlayerController
    {
        internal MeterReading Meter
        {
            get
            {
                var m = new MeterReading { command = CastCommandMotion };
                bool staged = MeleeStages(m, out var stages);
                var ranged = RangedSupply;
                bool melee = LastCountedMelee(staged ? stages.lamps - stages.spent : 0, ranged);
                if (CastingSkill != null) return m.Bar(CastProgress, MeterLamp.Purple);
                // 压炮 (the lead, 2026-12-11): 打铁花's charge is one tube filling with the hold, as its reach grows with it
                if (IsChargingRanged && BatCharging) { m = m.Bar(ChargeLit(RangedChargeProgress) / 3f, MeterLamp.Orange); m.readyGold = true; return m; }
                if (IsChargingRanged) return m.Filling(ChargeLamps, ChargeLit(RangedChargeProgress));
                if (HoldMeleeShown) return HoldMeter(m);
                // one row (主创 12-18): a counted melee move and a ranged count open together take turns, the last used shows
                if (staged && (melee || ranged == null && !TryGetShellSlots(out _))) return stages;
                if (ranged != null) return SupplyMeter(m, ranged);
                if (TimedForm is { } form) return m.Bar(TimedFraction(form), MeterLamp.Green, form.FormSecondsLeft <= 3f);
                if (Kit is BuckKit buck && buck.Combat && buck.Combat.WingsOut)
                    return m.Bar(1f - buck.Combat.WingsHeldSeconds / BuckSkillCombat.WingSeconds, MeterLamp.Green);
                if (TryGetShellSlots(out var slots)) return m.Filling(2, slots.x + slots.y);
                float charge = BraceLoaded ? 1f : RangedChargeProgress;   // Rhino's storm and aimed throw, Buck's rail cannon: two lamps too; 架挡's loaded shot: both lit
                return charge >= 0f ? m.Filling(2, 2f * charge) : m;
            }
        }

        // A counted melee move: one stage a tap of K, the ones thrown out from the left (DamageNumbers.StageRow draws them
        // as the hero's own units, however many there are). The stances in green with a white finisher, 热烈's 少阳拳 /
        // 少阴拳 purple for a black fist and white for a white one.
        bool MeleeStages(MeterReading m, out MeterReading stages)
        {
            stages = m;
            if (TryGetComponent<ComboStance>(out var stance) && stance.SupplyActive)
            {
                stages = m.Stages(stance.SupplyCapacity, stance.SupplyRemaining, MeterLamp.Green, stance.GoldMask, stance.SupplyExpiring);
                return true;
            }
            if (TimedForm == null && Kit is WizardKit wizard && wizard.Practice && wizard.Practice.FistLamps(out int fists, out int white))
            {
                stages = m.Stages(4, fists, MeterLamp.Purple, white);
                return true;
            }
            return false;
        }

        // The supply in hand that is not a melee stance (J's rounds, or 雅美's timed melee buffs).
        ISkillSupply RangedSupply
        {
            get
            {
                if (Supply is var first && first is not ComboStance) return first;
                foreach (var s in GetComponents<ISkillSupply>()) if (s is not ComboStance && s.SupplyActive) return s;
                return null;
            }
        }

        ISkillSupply countedSupply;
        int countedRounds, countedShots, countedStages;
        bool countedMelee;

        // Which of the two was used last: opened, or one of its units spent (a shot for 巴克's shells). Melee on a tie.
        bool LastCountedMelee(int stages, ISkillSupply ranged)
        {
            int rounds = ranged?.SupplyRemaining ?? 0;
            if (ShotsFired != countedShots || ranged != null && (ranged != countedSupply || rounds < countedRounds)) countedMelee = false;
            if (stages > 0 && stages != countedStages) countedMelee = true;
            countedSupply = ranged; countedRounds = rounds; countedShots = ShotsFired; countedStages = stages;
            return countedMelee;
        }

        /// The last seconds of a supply's or a form's time limit: the lit lamps blink.
        internal bool MeterWarning => Meter.warning;

        /// The power a held J lets go with after `held` seconds (a tap is 1).
        internal static float ChargedPower(float held) => held < RangedHoldThreshold ? 1f :
            Mathf.Lerp(1.35f, 2f, Mathf.InverseLerp(RangedHoldThreshold, RangedFullChargeTime, held));

        // 打铁花 pulls a ball out of the schoolbag for each lamp (BatBalls); every other charge is two lamps (主创 12-06:
        // 蓄力先按两段), each half of the hold the bar shows (it appears at RangedHoldThreshold, full at RangedFullChargeTime).
        bool BatCharging => Def != null && Def.ThrowsBall && batFlurry;

        internal int ChargeLamps => BatCharging ? 1 : 2;   // 打铁花: one tube (压炮)

        float ChargeLit(float progress)
        {
            float held = progress * RangedFullChargeTime;
            if (!BatCharging) return 2f * Mathf.InverseLerp(RangedHoldThreshold, RangedFullChargeTime, held);
            return 3f * Mathf.InverseLerp(RangedHoldThreshold, RangedFullChargeTime, held);   // linear, as the reach
        }

        // Holding K: [guard][攒劲]. The first lamp fills orange while K goes down and turns cyan once the catch stance
        // is up; the second lights gold when a tanked blow has charged it (CatchCharge, at most CatchChargeMax).
        MeterReading HoldMeter(MeterReading m)
        {
            m.lamps = 1 + CatchChargeMax;
            if (!InCatchStance)
            {
                m.lit = HoldMeleeProgress;
                m.color = MeterLamp.Orange;
                return m;
            }
            m.lit = 1 + Mathf.Clamp(CatchCharge, 0, CatchChargeMax);
            m.color = MeterLamp.Purple;
            m.gold = ((1 << m.lamps) - 1) & ~1;
            return m;
        }

        // A supply of rounds or shots is one lamp per unit, spent from the left; a big
        // supply, or one counted in seconds, is one long lamp that drains.
        static MeterReading SupplyMeter(MeterReading m, ISkillSupply s)
        {
            bool warn = s.SupplyExpiring;
            if (s is YamiPracticeCombat || s.SupplyCapacity <= 0 || s.SupplyCapacity > MeterReading.MaxLamps)
                return m.Bar(SupplyFraction(s), MeterLamp.Green, warn);
            return m.Units(s.SupplyCapacity, s.SupplyRemaining, 0, warn);
        }
    }
}
