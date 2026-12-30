using UnityEngine;

namespace ScholayGame
{
    /// The colours of the lamps in the bar over a hero's head (0.2.0 M3 step 4). Each is its own painted lamp
    /// (Resources/Sprites/meter-lamp-*.png, generated, not drawn by code; white and purple are the gold and cyan lamps
    /// with their light recoloured, 12-18). The first six keep their numbers: the LAN snapshot sends `color` as one.
    /// 12-18 lead (「按这个分」): red, cyan and gold are the bullets' 火、冰、电 only (the magazine row, never sent).
    internal enum MeterLamp : byte { Off, Green, White, Red, Orange, Purple, Cyan, Gold }

    /// What the bar over a hero's head shows. No words: a row of lamps, one lamp per unit of what is counted (Buck's
    /// two shells are two lamps, 推山's six rounds six lamps, a charge two lamps filling one after the other), and the
    /// colour says what it is:
    ///   orange  something filling (a charge level, a shell going in, K held down);
    ///   white   full, ready (a full charge level, a loaded shell, 攒劲, 打铁花 ready) or a special unit (a finisher);
    ///   green   what is left of a supply, a form or the wings;
    ///   purple  a cast winding up, a guard held;
    ///   the last seconds of a time limit: the lit lamps blink in their own colour.
    /// Red, cyan and gold light only the bullets' attribute row (MagazineHint): 火、冰、电.
    /// The host fills one per hero every frame; LAN guests get the same fields in the actor snapshot.
    internal struct MeterReading
    {
        internal const int MaxLamps = 8;   // a supply of more units than this is one long lamp that drains

        public int lamps;          // 0: no bar
        public int spent;          // lamps at the left that are out (a string of rounds spends its first lamp first)
        public float lit;          // lamps lit counting from the left, fractional: 2.5 = two full, the third half
        public MeterLamp color;    // a lit lamp's colour
        public bool readyGold;     // a lamp completely lit turns white (a charge level, a loaded shell; named before 12-18)
        public int gold;           // bit i: lamp i is white when lit (a finisher; named before 12-18)
        public bool warning;       // the last seconds of a time limit: the lit lamps blink
        public string command;     // the 搓招 just made, as glyphs above the lamps (see PlayerController.CommandMotion)
        public bool melee;         // the stages of a counted melee move: the hero's own melee units (DamageNumbers.StageRow)

        internal bool Shown => lamps > 0 || !string.IsNullOrEmpty(command);

        /// One long lamp lit to `fraction` (a cast, a timer, a big supply).
        internal MeterReading Bar(float fraction, MeterLamp lamp, bool warn = false)
        {
            lamps = 1; spent = 0; lit = Mathf.Clamp01(fraction); color = lamp; warning = warn;
            return this;
        }

        /// `count` lamps, the first `spent` of them out and the rest lit (a supply of rounds or shots).
        internal MeterReading Units(int count, int left, int goldMask = 0, bool warn = false)
        {
            lamps = Mathf.Clamp(count, 1, MaxLamps);
            spent = Mathf.Clamp(count - left, 0, lamps);
            lit = lamps; color = MeterLamp.Green; gold = goldMask; warning = warn;
            return this;
        }

        /// A counted melee move of `count` stages with `left` still to throw; no cap, each stage is its own unit.
        internal MeterReading Stages(int count, int left, MeterLamp lamp, int finishers = 0, bool warn = false)
        {
            lamps = Mathf.Max(count, 1); spent = Mathf.Clamp(count - left, 0, lamps);
            lit = lamps; color = lamp; gold = finishers; warning = warn; melee = true;
            return this;
        }

        /// `count` lamps filling one after the other: orange while filling, white once full.
        internal MeterReading Filling(int count, float filled)
        {
            lamps = Mathf.Clamp(count, 1, MaxLamps); spent = 0; lit = Mathf.Clamp(filled, 0f, lamps);
            color = MeterLamp.Orange; readyGold = true;
            return this;
        }

        /// The colour lamp i shows (Off when it is out), and how much of it is lit from its left edge (0-1).
        internal MeterLamp LampAt(int i, out float part)
        {
            part = i < spent ? 0f : Mathf.Clamp01(lit - i);
            if (part <= 0f) return MeterLamp.Off;
            if ((gold & (1 << i)) != 0 || readyGold && part >= 1f) return MeterLamp.White;
            return color;
        }
    }
}
