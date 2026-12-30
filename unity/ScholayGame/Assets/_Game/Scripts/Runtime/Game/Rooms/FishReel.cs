using System;

namespace ScholayGame
{
    /// The five sizes of catch at the fishing places (钓鱼重做, coop49), easiest first.
    public enum FishTier { Small, Good, Big, Odd, King }

    /// The reeling slider's numbers (调参). Heights run 0 (the slot's bottom) to 1 (its top), times in seconds.
    public static class FishReelRules
    {
        /// The piston's length; how hard a held key pushes it up, gravity when let go (both accelerations), how much speed it
        /// loses a second by itself, and how much of its speed comes back off the bottom.
        public static float Bar = .27f, Lift = 2.1f, Gravity = 1.8f, Drag = .7f, Bounce = .3f;
        /// The one number: where it starts, what a second with the fish inside gives and a second without takes.
        public static float Start = .3f, Gain = .3f, Loss = .51f;
        /// How much of that loss each size takes: less for the wild ones, so that a fight with them lasts and is not one lucky moment.
        public static readonly float[] Slip = { 1f, 1f, 1f, .85f, .5f };
        /// How fast fish swim: what a 杂鱼 covers a second on average (a share of the slot), and the fastest any fish ever goes,
        /// so the piston can always follow (a style's wave comes on top).
        public static float Cruise = .13f, Fastest = 1.3f;
        /// What makes a better fish harder, by size (主创 12-20: 难度全在槽里): how many ways of swimming it knows (fewest, most;
        /// a 鱼王 all of them), how many seconds it keeps to one (shortest, longest), and how fast it is (杂鱼 = 1).
        public static readonly int[] KindsMin = { 1, 2, 3, 4, 99 }, KindsMax = { 1, 2, 3, 5, 99 };
        public static readonly float[] ChangeMin = { 0f, 3f, 2f, 1f, .5f }, ChangeMax = { 0f, 4f, 3f, 2f, 1.2f };
        public static readonly float[] Speed = { 1f, 1.25f, 1.6f, 2f, 2.5f };
        /// 怪鱼 and 鱼王 (主创 12-20「越难预测」): each change must show, as another direction or at least this many times faster or
        /// slower than it just went; and after this long one way (seconds; 0 = no such rule) they turn round.
        public static float Shows = 1.8f;
        public static readonly float[] Straight = { 0f, 0f, 0f, 1.4f, .95f };
        /// At a change: how far its speed and the height of its swings may be off, how often it swims the new way upside down,
        /// and how often a 鱼王 goes back to its own way.
        public static float SpeedOff = .25f, SwingOff = .3f, Flip = .4f, Home = .45f;
        /// 宝物: the seconds in after which it may show, how long the piston has to cover it, how much of that slips a second
        /// while it does not.
        public static float ChestFrom = 1f, ChestTo = 2.5f, ChestSeconds = 1.2f, ChestSlip = .35f;
        /// The bite, the same for every fish, so that nothing before the reel tells them apart: the shortest and longest wait, the
        /// seconds a real bite can be struck, how long one 虚惊 lasts, and the fewest and most of them before it.
        public static float WaitMin = 1.5f, WaitMax = 6f, Window = .6f, NibbleSeconds = .35f;
        public static int NibblesMin = 0, NibblesMax = 3;
        /// After a cast, or after anything else K did, it is not heard for this long.
        public static float Deaf = .3f;
    }

    /// One cast's wait (seconds from the float's landing): the 虚惊, then the bite. Rolled by the judge, run on the angler's own machine.
    [Serializable]
    public sealed class FishBite
    {
        public float[] nibbles;
        public float bite, window;

        internal static FishBite Roll(Random dice)
        {
            int n = dice.Next(FishReelRules.NibblesMin, Math.Max(FishReelRules.NibblesMin, FishReelRules.NibblesMax) + 1);
            // each 虚惊 needs room of its own: many of them want a longer wait
            float gap = FishReelRules.NibbleSeconds + .3f, first = .6f;
            float least = Math.Max(FishReelRules.WaitMin, first + n * gap);
            var b = new FishBite { bite = least + (float)dice.NextDouble() * Math.Max(0f, FishReelRules.WaitMax - least), window = FishReelRules.Window, nibbles = new float[n] };
            float spare = b.bite - first - n * gap;
            var cut = new float[n];
            for (int i = 0; i < n; i++) cut[i] = (float)dice.NextDouble() * spare;
            Array.Sort(cut);
            for (int i = 0; i < n; i++) b.nibbles[i] = first + i * gap + cut[i];
            return b;
        }

        /// How far into a 虚惊 it is at `t` (0–1), or -1.
        internal float Nibble(float t)
        {
            if (nibbles != null)
                foreach (float n in nibbles)
                    if (t >= n && t < n + FishReelRules.NibbleSeconds) return (t - n) / FishReelRules.NibbleSeconds;
            return -1f;
        }
    }

    /// One thing a fish does (fish.json): where to and for how long, as written, before the go's own small chances.
    [Serializable]
    public sealed class FishStep
    {
        /// glide: slow at both ends · run: one speed all the way · dart: fast off the mark · hold: stays · feint: starts for
        /// `to` and turns back half way, or goes through with it (`odds` of the time)
        public string move;
        public float to, seconds, odds;
        /// How fast it goes as written (slot a second), from where the list has it come from.
        internal float rate;
    }

    /// A way of swimming up and down the slot (fish.json, 走法). A fish knows one or several and changes between them.
    [Serializable]
    public sealed class FishStyle
    {
        public string id, name;
        /// The smallest fish that may know it (0 杂鱼 … 4 鱼王); 9 = only the fish whose own way it is.
        public int from;
        /// A small wave over everything it does: how high, and how long one takes. 0 = none.
        public float wave, waveSeconds = 1f;
        /// Every time round the list it runs this much faster (1 = always the same), up to `fastest`, then from the start again.
        public float quicken = 1f, fastest = 1f;
        public FishStep[] steps;

        float mean;
        /// What it covers a second as written: the styles are brought to one speed by it, so that only the fish's own speed counts.
        internal float Mean
        {
            get
            {
                if (mean > 0f) return mean;
                float at = steps[steps.Length - 1].to, way = 0f, time = 0f;
                for (int round = 0; round < 2; round++)
                {
                    way = time = 0f;
                    foreach (var s in steps)
                    {
                        time += s.seconds;
                        if (s.move == "hold") continue;
                        float far = Math.Abs(s.to - at);
                        s.rate = Math.Max(.05f, far) / Math.Max(.05f, s.seconds);
                        if (s.move == "feint") { way += far; at += (s.to - at) * s.odds; }
                        else { way += far; at = s.to; }
                    }
                }
                return mean = Math.Max(.02f, way / Math.Max(.1f, time));
            }
        }
    }

    /// A fish (fish.json): its size, its own way of swimming, and the two numbers that set how hard this one is within its
    /// size. A new fish is a new entry.
    [Serializable]
    public sealed class FishTrack
    {
        public string id, name;
        /// small, good, big, odd, king
        public string tier;
        /// A king's own place: 1–6 a chapter's pool, 7 the quay. 0 = anywhere.
        public int place;
        /// Its own way (a style's id).
        public string home;
        /// How fast it is within its size (1 = as the size says), and how much of the gain it leaves.
        public float pace = 1f, gain = 1f;
        /// A king's own picture (the clips fish-<art>-hang and -flop) and how long it is.
        public string art;
        public float length;
        /// What a king gives besides its 经费: this piece in purple, or prizes in these tiers (LevelDirector.FunPrize: 2 green,
        /// 3 purple, 4 orange).
        public string piece;
        public int[] prizes;
        internal FishStyle own;
        internal FishStyle[] others;
        internal FishTier Tier => tier switch { "good" => FishTier.Good, "big" => FishTier.Big, "odd" => FishTier.Odd, "king" => FishTier.King, _ => FishTier.Small };
    }

    [Serializable]
    public sealed class FishList
    {
        public FishStyle[] styles;
        public FishTrack[] fish;

        /// The fish with their ways looked up.
        internal FishTrack[] Ready()
        {
            foreach (var f in fish)
            {
                f.own = Array.Find(styles, s => s.id == f.home) ?? throw new InvalidOperationException("fish.json: no style " + f.home);
                f.others = Array.FindAll(styles, s => s != f.own && s.from <= (int)f.Tier);
            }
            return fish;
        }
    }

    /// The reeling slider (as Stardew Valley's): one key pushes the piston up against its weight, the fish runs its own track
    /// up and down the slot, always in sight, and one number fills while the fish is inside the piston and drains while it is
    /// out. Plain logic on fixed steps, with no Unity object in it: the player's own machine runs it, and so do the checks,
    /// with a player by rule (FishHand).
    public sealed class FishReel
    {
        /// A step of the logic: the same feel at any frame rate.
        const float Tick = 1f / 120f;

        internal readonly FishTrack track;
        readonly Random dice;
        readonly FishStyle[] knows;
        FishStyle style;
        int at;
        float into, from, left, length, to, course, quick = 1f, change = float.MaxValue, brisk = 1f, swing = 1f, wave, phase;
        float pace, oneWay;   // how fast it has been going (the last moment's, smoothed), and for how long one way
        bool through, upside, off;   // off: this step sets off at once (the first after a change that must show)

        // ---- what is drawn
        /// The piston's foot and its speed, the fish's height, the one number.
        internal float bar, speed, fish, meter;
        internal float seconds;
        /// How often it has changed its way so far (for the charts and the checks).
        internal int changes;
        /// 0 going on, 1 landed, -1 it got away.
        internal int result;
        /// Never once out of the piston since it was first in it.
        internal bool perfect = true;
        bool met;
        internal bool Inside { get; private set; }
        /// The piston struck the bottom or the top this frame (for the sound): its speed then.
        internal float struck;

        // ---- 宝物
        /// In the slot now, its height, how much of it is had (1 = all).
        internal bool chest;
        internal float chestAt, chestHad;
        readonly float chestIn;
        internal bool ChestWon => chestHad >= 1f;

        internal FishReel(FishTrack track, int seed, bool withChest = false)
        {
            this.track = track;
            dice = new Random(seed);
            knows = Knows();
            style = track.own;
            change = NextChange();
            fish = from = course = .35f;
            bar = fish - FishReelRules.Bar / 2f;
            meter = FishReelRules.Start;
            Begin();
            var other = new Random(seed ^ 0x5f3759);   // its own dice: the fish runs the same with it and without
            chestIn = withChest ? FishReelRules.ChestFrom + (float)other.NextDouble() * (FishReelRules.ChestTo - FishReelRules.ChestFrom) : float.MaxValue;
            chestAt = .15f + .7f * (float)other.NextDouble();
        }

        float Off(float share) => 1f + ((float)dice.NextDouble() * 2f - 1f) * share;

        /// The ways this one knows: its own, and as many others as its size has, drawn anew each go.
        FishStyle[] Knows()
        {
            int t = (int)track.Tier, many = dice.Next(FishReelRules.KindsMin[t], Math.Max(FishReelRules.KindsMin[t], FishReelRules.KindsMax[t]) + 1);
            var pool = (FishStyle[])track.others.Clone();
            int more = Math.Max(0, Math.Min(pool.Length, many - 1));
            var list = new FishStyle[more + 1];
            list[0] = track.own;
            for (int i = 0; i < more; i++)
            {
                int k = dice.Next(i, pool.Length);
                (pool[i], pool[k]) = (pool[k], pool[i]);
                list[i + 1] = pool[i];
            }
            return list;
        }

        float NextChange()
        {
            int t = (int)track.Tier;
            if (knows.Length < 2 || FishReelRules.ChangeMax[t] <= 0f) return float.MaxValue;
            return seconds + FishReelRules.ChangeMin[t] + (float)dice.NextDouble() * Math.Max(0f, FishReelRules.ChangeMax[t] - FishReelRules.ChangeMin[t]);
        }

        /// 变招: another way of swimming from where it is now, at another speed and height, maybe upside down, maybe in the middle
        /// of what it was doing.
        void Change()
        {
            changes++;
            var was = style;
            float went = pace, best = -1f;
            bool turn = oneWay >= FishReelRules.Straight[(int)track.Tier];
            (FishStyle style, int at, bool upside, float brisk, float swing, float to, float length, bool through) pick = default;
            bool show = FishReelRules.Straight[(int)track.Tier] > 0f;
            quick = 1f; off = show;
            for (int tries = 0; tries < 30; tries++)
            {
                style = was;
                if (track.Tier == FishTier.King && was != track.own && dice.NextDouble() < FishReelRules.Home) style = track.own;
                else while (style == was) style = knows[dice.Next(knows.Length)];
                brisk = Off(FishReelRules.SpeedOff); swing = Off(FishReelRules.SwingOff);
                upside = style != track.own && dice.NextDouble() < FishReelRules.Flip;
                // it starts with something that shows: not with a rest, nor with a place it is at already
                for (int k = 0; k < 8; k++)
                {
                    at = dice.Next(style.steps.Length);
                    if (style.steps[at].move != "hold" && Math.Abs(Goal(style.steps[at]) - course) > .22f) break;
                }
                Begin();
                if (!show) break;
                float goes = (to - course) / length * (style.steps[at].move == "run" ? 1f : style.steps[at].move == "feint" && !through ? 1.57f : 2f);   // as it sets off
                float differs = Differs(went, goes);
                if (turn && went * goes > 0f) differs *= .1f;
                if (Math.Abs(to - course) < .15f) differs *= .2f;
                if (differs > best) { best = differs; pick = (style, at, upside, brisk, swing, to, length, through); }
                if (differs >= 1f) break;
            }
            if (show) (style, at, upside, brisk, swing, to, length, through) = pick;
            if (went * (to - course) <= 0f || !show) oneWay = 0f;
            change = NextChange();
        }

        /// 1 and more: going `b` after `a` is plainly another thing (the other way, or so much faster or slower).
        static float Differs(float a, float b)
        {
            const float still = .12f;   // slower than this it is at rest, as the eye sees it
            float fast = Math.Max(Math.Abs(a), still), next = Math.Max(Math.Abs(b), still);
            if (a * b < 0f && Math.Abs(a) > still && Math.Abs(b) > still) return 2f;
            return Math.Min(Math.Max(fast / next, next / fast) / FishReelRules.Shows, Math.Abs(a - b) / .3f);
        }

        float Goal(FishStep s) => .5f + ((upside ? 1f - s.to : s.to) - .5f) * swing;

        void Begin()
        {
            const float loose = .12f;
            var s = style.steps[at];
            into = 0f; from = course;
            float swims = FishReelRules.Cruise / style.Mean * FishReelRules.Speed[(int)track.Tier] * track.pace * brisk * quick;
            to = s.move == "hold" ? course : Clamp(Goal(s) + ((float)dice.NextDouble() * 2f - 1f) * loose / 3f, .04f, .96f);
            // a way keeps its speed wherever it is taken up: the time goes by how far it is from here
            float time = s.move == "hold" ? s.seconds : Math.Max(.12f, Math.Abs(to - course) / s.rate);
            length = Math.Max(.05f, time * Off(loose) / Math.Max(.05f, swims));
            through = dice.NextDouble() < s.odds;
            // its top speed on the way: a step too quick for the piston takes longer
            float peak = s.move switch { "run" => 1f, "dart" => 2f, "feint" => 1.6f, _ => 1.5f } * Math.Abs(to - from);
            if (off) peak = Math.Max(peak, 2f * Math.Abs(to - from));
            length = Math.Max(length, peak / FishReelRules.Fastest);
        }

        /// One frame: `held` = the key is down now.
        internal void Run(float dt, bool held)
        {
            struck = 0f;
            left += Math.Min(dt, .1f);
            while (left >= Tick && result == 0) { left -= Tick; Once(held); }
        }

        void Once(bool held)
        {
            seconds += Tick;
            Swim();
            speed += ((held ? FishReelRules.Lift : -FishReelRules.Gravity) - speed * FishReelRules.Drag) * Tick;
            bar += speed * Tick;
            float top = 1f - FishReelRules.Bar;
            if (bar <= 0f)
            {
                if (speed < -.15f) struck = speed;
                bar = 0f; speed = speed < -.15f ? -speed * FishReelRules.Bounce : 0f;
            }
            else if (bar >= top) { if (speed > .15f) struck = speed; bar = top; speed = Math.Min(0f, speed); }
            Inside = fish >= bar && fish <= bar + FishReelRules.Bar;
            if (Inside) met = true;
            else if (met) perfect = false;
            chest = seconds >= chestIn && !ChestWon;
            if (chest)
            {
                bool over = chestAt >= bar && chestAt <= bar + FishReelRules.Bar;
                chestHad = Math.Max(0f, chestHad + (over ? 1f / FishReelRules.ChestSeconds : -FishReelRules.ChestSlip) * Tick);
            }
            meter += (Inside ? FishReelRules.Gain * track.gain : -FishReelRules.Loss * FishReelRules.Slip[(int)track.Tier]) * Tick;
            if (meter >= 1f) { meter = 1f; result = 1; }
            else if (meter <= 0f) { meter = 0f; result = -1; }
        }

        void Swim()
        {
            float straight = FishReelRules.Straight[(int)track.Tier];
            if (seconds >= change || straight > 0f && oneWay >= straight && knows.Length > 1) Change();
            var s = style.steps[at];
            into += Tick;
            float t = Math.Min(1f, into / length), way;
            switch (s.move)
            {
                case "run": way = t; break;
                case "dart": way = 1f - (1f - t) * (1f - t); break;
                case "hold": way = 0f; break;
                case "feint": way = through ? off ? 1f - (1f - t) * (1f - t) : t * t * (3f - 2f * t) : .5f * (float)Math.Sin(t * Math.PI); break;
                default: way = off ? 1f - (1f - t) * (1f - t) : t * t * (3f - 2f * t); break;
            }
            float before = course;
            course = from + (to - from) * way;
            float now = (course - before) / Tick;
            pace += (now - pace) * Tick / .12f;
            // one way for too long: it thinks of something else
            if (Math.Abs(now) < .08f || now * pace < 0f) oneWay = 0f; else oneWay += Tick;
            // the wave comes and goes over a third of a second, so a change of ways never makes it jump
            wave += Math.Max(-Tick * .2f, Math.Min(Tick * .2f, style.wave - wave));
            phase += Tick / Math.Max(.1f, style.waveSeconds);
            fish = Clamp(course + wave * (float)Math.Sin(phase * Math.PI * 2.0), .03f, .97f);
            if (into < length) return;
            if (++at >= style.steps.Length)
            {
                at = 0;
                quick *= style.quicken;
                if (quick > style.fastest + .001f) quick = 1f;
            }
            off = false;
            Begin();
        }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }

    /// A player by rule, for the checks: sees the slot a moment late, aims a little off, and taps or holds so that the piston
    /// would come to rest on the fish. Two hands: an ordinary player's and a practised one's.
    internal sealed class FishHand
    {
        readonly float late, off, every;
        readonly Random dice;
        readonly (float t, float fish)[] seen = new (float, float)[256];
        int head;
        float clock, next, error;
        bool held;

        internal FishHand(bool practised, int seed, float sharp = 0f)
        {
            dice = new Random(seed);
            // no two goes alike: now sharper, now clumsier
            float form = sharp > 0f ? sharp : .5f + 1f * (float)dice.NextDouble();
            late = (practised ? .155f : .26f) * form; off = (practised ? .05f : .08f) * form; every = practised ? .06f : .1f;
        }

        internal bool Hold(FishReel reel, float dt)
        {
            clock += dt;
            head = (head + 1) % seen.Length;
            seen[head] = (clock, reel.fish);
            if (clock < next) return held;
            next = clock + every * (.7f + .6f * (float)dice.NextDouble());
            error += ((float)(dice.NextDouble() + dice.NextDouble() - 1.0) * off * 2f - error) * .35f;
            var s = seen[head];
            for (int i = 0, k = head; i < seen.Length && seen[k].t > 0f; i++, k = (k + seen.Length - 1) % seen.Length) { s = seen[k]; if (clock - s.t >= late) break; }
            // its own piston it feels as it is; where it would stop by itself if the key changed now
            float mid = reel.bar + FishReelRules.Bar / 2f, speed = reel.speed;
            float stop = speed * Math.Abs(speed) / (2f * (speed > 0f ? FishReelRules.Gravity : FishReelRules.Lift));
            held = mid + stop < s.fish + error;
            return held;
        }
    }
}
