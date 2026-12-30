using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The six quality affixes of the bullets (planning/地牢关卡与装备-2026-12-17.md, 子弹词条 v3): 穿透, 追踪, 反弹, 分裂, 爆炸
    /// and 附元素, the element being one of three, so eight kinds in all.
    public enum AmmoAffix { Pierce, Homing, Bounce, Split, Explode, Fire, Ice, Shock }

    /// What one bullet carries: one affix at its level, or several at once (a single ball or a K finisher of a spread hero).
    public sealed class AmmoRound
    {
        public readonly (AmmoAffix affix, int level)[] parts;
        public AmmoRound(params (AmmoAffix, int)[] parts) { this.parts = parts; }
        /// Every element it carries sticks (Shot.Load), not only the first.
        public bool Pressed => parts.Length > 1;
        /// A charged shot that used up the rest of a run (AmmoLoadout.Merge).
        public bool Merged { get; internal set; }
        public bool Heavy => Pressed || Merged;
        /// × the bullet's own damage (the triggered shot of a spread hero, AmmoTuning.SpreadHit).
        public float Hit { get; internal set; } = 1f;

        /// A pressed round's other elements on an enemy it hit (`first` went on with the hit itself).
        internal void StickOthers(Enemy e, ICombatant owner, StatusDef first)
        {
            if (!Pressed || !e || !e.Alive || !e.Status) return;
            foreach (var (affix, level) in parts)
            {
                var st = AmmoAffixes.StatusOf(affix);
                if (st != null && st != first) e.Status.Apply(st, level, owner);
            }
        }

        /// The round on an enemy that a move struck without a Shot of its own (雅美's 速射 arrows and swords, 热烈's falling
        /// bolts) or whose Shot has an element of its own (热烈's bolts): every element it carries sticks, its level in stacks
        /// as with J, once per enemy for the one shot (`stuck`, shared by all that left with it).
        internal void Stick(Enemy e, ICombatant owner, HashSet<Enemy> stuck)
        {
            if (!e || !e.Alive || !e.Status || !stuck.Add(e)) return;
            foreach (var (affix, level) in parts)
                if (AmmoAffixes.StatusOf(affix) is StatusDef st) e.Status.Apply(st, level, owner);
        }

        public AmmoAffix Main => parts[0].affix;

        public int Level(AmmoAffix a)
        {
            int n = 0;
            foreach (var (affix, level) in parts) if (affix == a) n += level;
            return n;
        }

        /// The element the round carries (the first one, when it has more than one).
        public Element Element
        {
            get
            {
                foreach (var (affix, _) in parts)
                    if (AmmoAffixes.ElementOf(affix) != Element.None) return AmmoAffixes.ElementOf(affix);
                return Element.None;
            }
        }

        public Color Color => AmmoAffixes.ColorOf(Main);
        public override string ToString() => string.Join("+", Array.ConvertAll(parts, p => $"{AmmoAffixes.NameOf(p.affix)}{p.level}"));
    }

    public static class AmmoAffixes
    {
        public static readonly AmmoAffix[] All = (AmmoAffix[])Enum.GetValues(typeof(AmmoAffix));

        public static string NameOf(AmmoAffix a) => a switch
        {
            AmmoAffix.Pierce => "穿透", AmmoAffix.Homing => "追踪", AmmoAffix.Bounce => "反弹", AmmoAffix.Split => "分裂",
            AmmoAffix.Explode => "爆炸", AmmoAffix.Fire => "火", AmmoAffix.Ice => "冰", _ => "电",
        };

        /// Ids the developer actions and tests use: pierce, homing, bounce, split, explode, fire, ice, shock.
        public static bool TryParse(string id, out AmmoAffix a) => Enum.TryParse(id, true, out a);

        public static Element ElementOf(AmmoAffix a) => a switch
        {
            AmmoAffix.Fire => Element.Fire, AmmoAffix.Ice => Element.Ice, AmmoAffix.Shock => Element.Shock, _ => Element.None,
        };

        public static StatusDef StatusOf(AmmoAffix a) => a switch
        {
            AmmoAffix.Fire => StatusDef.Burn, AmmoAffix.Ice => StatusDef.Chill, AmmoAffix.Shock => StatusDef.Shock, _ => null,
        };

        /// The round's colour on the bullet, the swing light and the lamps over the head.
        public static Color ColorOf(AmmoAffix a) => a switch
        {
            AmmoAffix.Pierce => new Color32(232, 236, 244, 255),
            AmmoAffix.Homing => new Color32(130, 245, 160, 255),
            AmmoAffix.Bounce => new Color32(255, 176, 80, 255),
            AmmoAffix.Split => new Color32(204, 146, 255, 255),
            AmmoAffix.Explode => new Color32(255, 104, 64, 255),
            AmmoAffix.Fire => new Color32(255, 70, 40, 255),
            AmmoAffix.Ice => new Color32(120, 205, 255, 255),
            _ => new Color32(255, 238, 90, 255),
        };

        /// Melee first version (策划稿 乙): 元素, 爆炸 and 穿透 have their own melee effect; 追踪, 反弹 and 分裂 only colour the
        /// swing for now.
        public static bool HasMeleeEffect(AmmoAffix a) => a is AmmoAffix.Pierce or AmmoAffix.Explode or AmmoAffix.Fire or AmmoAffix.Ice or AmmoAffix.Shock;
    }

    /// Where a hero's affixes come from. Gear registers one (gear-2, once gear.json carries the affix mods); the developer
    /// panel and the checks use AmmoLoadout.Dev.
    public interface IAmmoAffixSource
    {
        void Collect(PlayerController hero, Dictionary<AmmoAffix, int> levels);
    }

    /// The triggered shot of a spread hero (牛犀犀, 巴克): its pellets carry every affix, shared out by the levels.
    public sealed class AmmoSpread
    {
        readonly List<(AmmoAffix affix, int level)> parts;   // the levels as they hit (the same as everyone's, 主创 12-21)
        readonly float hit;          // × each pellet's damage

        internal AmmoSpread(List<(AmmoAffix, int)> parts, float hit = 1f) { this.parts = parts; this.hit = hit; }

        /// Everything on one bullet: a thrown ball, a K finisher.
        public AmmoRound Whole() => new AmmoRound(parts.ToArray());

        /// The pellets of one shot by the ratio: largest remainder, every affix at least one pellet. Fewer pellets than
        /// affixes: each carries them all.
        public AmmoRound[] Split(int pellets)
        {
            var rounds = Share(pellets);
            if (rounds != null) foreach (var r in rounds) r.Hit = hit;
            return rounds;
        }

        AmmoRound[] Share(int pellets)
        {
            if (pellets <= 0) return null;
            var spread = new AmmoRound[pellets];
            if (pellets < parts.Count)
            {
                for (int i = 0; i < pellets; i++) spread[i] = Whole();
                return spread;
            }
            var counts = Ratio(parts.ConvertAll(p => p.level), pellets);
            var rounds = new AmmoRound[pellets];
            int k = 0;
            for (int i = 0; i < parts.Count; i++)
                for (int j = 0; j < counts[i] && k < pellets; j++) rounds[k++] = new AmmoRound(parts[i]);
            // spread them over the fan: interleave rather than one block per affix
            int step = 0;
            for (int start = 0; start < 2 && step < pellets; start++)
                for (int i = start; i < pellets && step < pellets; i += 2) spread[i] = rounds[step++];
            return spread;
        }

        /// Largest-remainder shares of `total` by `weights`, each at least one while total allows.
        internal static int[] Ratio(List<int> weights, int total)
        {
            int n = weights.Count, sum = 0;
            foreach (var w in weights) sum += w;
            var counts = new int[n];
            if (n == 0 || total <= 0 || sum <= 0) return counts;
            var rem = new (float r, int i)[n];
            int given = 0;
            for (int i = 0; i < n; i++)
            {
                float exact = total * weights[i] / (float)sum;
                counts[i] = Mathf.FloorToInt(exact);
                rem[i] = (exact - counts[i], i);
                given += counts[i];
            }
            System.Array.Sort(rem, (x, y) => y.r != x.r ? y.r.CompareTo(x.r) : x.i.CompareTo(y.i));
            for (int k = 0; given < total; k = (k + 1) % n) { counts[rem[k].i]++; given++; }
            if (total >= n)
                for (int i = 0; i < n; i++)
                    while (counts[i] == 0)
                    {   // take one from the largest share
                        int big = 0;
                        for (int j = 1; j < n; j++) if (counts[j] > counts[big]) big = j;
                        counts[big]--; counts[i]++;
                    }
            return counts;
        }
    }

    /// A hero's affixes and when its bullets carry them (主创 12-20: no magazine). A shot is a plain one until the attribute
    /// triggers: the k-th shot since the last time has the chance k × step × the levels added up. 雅美 and 热烈 then draw one
    /// affix by its share of the levels, and this shot and the next ones carry it (AmmoTuning.RunShots in all; no rolls
    /// meanwhile). 牛犀犀 and 巴克 fire one shot with every affix in it, harder (SpreadHit), and start over at once.
    public sealed class AmmoLoadout
    {
        public static readonly List<IAmmoAffixSource> Sources = new();
        /// At most this many affixes at once (策划稿: 4), however many mod slots are open (主创 12-23).
        public const int MaxAffixes = 4;
        /// The longest run the lamps can show.
        public const int MaxRun = 10;

        readonly PlayerController hero;
        /// Affixes given by hand (developer panel, checks), added to the sources'.
        public readonly Dictionary<AmmoAffix, int> Dev = new();
        readonly System.Random rng = new();

        public AmmoLoadout(PlayerController hero) { this.hero = hero; }

        public bool SingleShot => !(hero.Def.pellets > 1 || hero.Def.ThrowsBall);

        public int Slots => MaxAffixes;

        List<(AmmoAffix affix, int level)> cached;
        int cachedFrame = -1;

        /// The affixes in effect, strongest first, cut to the slots (worked out once a frame; do not change the list).
        public List<(AmmoAffix affix, int level)> Active()
        {
            if (cachedFrame == Time.frameCount && cached != null) return cached;
            cachedFrame = Time.frameCount;
            return cached = Collect();
        }

        /// Forget this frame's affixes (the developer panel and the checks change Dev mid-frame).
        public void Changed() { cachedFrame = -1; }

        List<(AmmoAffix affix, int level)> Collect()
        {
            var levels = new Dictionary<AmmoAffix, int>();
            foreach (var s in Sources) s.Collect(hero, levels);
            foreach (var kv in Dev) levels[kv.Key] = (levels.TryGetValue(kv.Key, out var n) ? n : 0) + kv.Value;
            var list = new List<(AmmoAffix affix, int level)>();
            foreach (var kv in levels) if (kv.Value > 0) list.Add((kv.Key, kv.Value));
            list.Sort((a, b) => a.level != b.level ? b.level.CompareTo(a.level) : a.affix.CompareTo(b.affix));
            // cut to the slots from the weakest up; what a lit set brings (混调) stays
            for (int i = list.Count - 1; i >= 0 && list.Count > Slots; i--) if (!hero.GearSetAffix(list[i].affix)) list.RemoveAt(i);
            if (list.Count > Slots) list.RemoveRange(Slots, list.Count - Slots);
            return list;
        }

        // ---------------- the trigger

        int tries;          // rolls since the last trigger
        AmmoRound run;      // what the single-shot hero's run carries

        /// Shots the run still has, and how many it had.
        public int Left { get; private set; }
        public int RunSize { get; private set; }
        public AmmoRound Run => Left > 0 ? run : null;
        /// When the last trigger came and, for a spread hero, what it fired (the lamps flash it).
        internal float TriggeredAt { get; private set; } = -99f;
        internal AmmoRound Flash { get; private set; }
        internal int Tries => tries;
        /// For the checks: triggers, and shots that carried something.
        public int Triggers { get; private set; }
        public int Carried { get; private set; }

        int LevelSum { get { int n = 0; foreach (var (_, level) in Active()) n += level; return n; } }

        /// The chance of the roll after `before` misses.
        internal float Chance(int before) =>
            (before + 1) * (SingleShot ? AmmoTuning.StepSingle : AmmoTuning.StepSpread) * hero.GearTriggerStep * LevelSum;

        bool Roll(int rolls)
        {
            for (int i = 0; i < rolls; i++)
            {
                float chance = Chance(tries++);
                if (rng.NextDouble() < chance) return true;
            }
            return false;
        }

        /// 纸王冠, a crit at 技艺 25: the next trigger comes `n` shots sooner.
        internal void Sooner(int n) { tries += Mathf.Max(0, n); }

        int LevelOf(AmmoAffix a) { foreach (var p in Active()) if (p.affix == a) return p.level; return 1; }

        // one affix, drawn by its share of the levels
        AmmoAffix Draw()
        {
            int at = rng.Next(Mathf.Max(1, LevelSum));
            foreach (var (affix, level) in Active()) if ((at -= level) < 0) return affix;
            return Active()[0].affix;
        }

        /// What this shot (or K finisher) carries; both null: a plain one. A charged shot rolls ChargeRolls times; fired in a
        /// run it uses up the shots left as one stronger bullet.
        public void Next(bool charged, out AmmoRound round, out AmmoSpread spread)
        {
            round = null; spread = null;
            if (Left > 0)
            {
                Carried++;
                if (charged) { round = Merge(run, Left); Left = 0; }
                else { round = run; Left--; }
                return;
            }
            if (Active().Count == 0 || !Roll(charged ? AmmoTuning.ChargeRolls : 1)) return;
            Trigger();
            Carried++;
            if (SingleShot) { round = run; Left--; return; }
            spread = spreadNow;
        }

        AmmoSpread spreadNow;

        void Trigger()
        {
            tries = 0;
            Triggers++;
            TriggeredAt = Time.time;
            GameAudio.Action(GameAudio.Cue.AmmoTrigger, hero.X);   // under the shot's own sound
            if (SingleShot)
            {
                var a = Draw();
                run = new AmmoRound((a, LevelOf(a)));
                Left = RunSize = Mathf.Clamp(AmmoTuning.RunShots, 1, MaxRun);
                return;
            }
            spreadNow = new AmmoSpread(new List<(AmmoAffix, int)>(Active()), AmmoTuning.SpreadHit(hero.Def));
            Flash = spreadNow.Whole();
        }

        /// A charged shot in a run: the `shots` left as one, each after the first adding MergePerShot of the level.
        internal static AmmoRound Merge(AmmoRound r, int shots)
        {
            float k = 1f + (shots - 1) * AmmoTuning.MergePerShot;
            return new AmmoRound(Array.ConvertAll(r.parts, p => (p.affix, Mathf.CeilToInt(p.level * k)))) { Merged = shots > 1 };
        }

        /// For the checks: trigger now without firing (a run stands with all its shots; a spread hero's lamps flash).
        internal void TriggerNow() { if (Active().Count > 0) Trigger(); }

        /// Start over (affixes changed by hand, hero switched).
        public void Reset()
        {
            tries = 0; Left = RunSize = 0; run = null; Flash = null; TriggeredAt = -99f; cachedFrame = -1;
        }
    }
}
