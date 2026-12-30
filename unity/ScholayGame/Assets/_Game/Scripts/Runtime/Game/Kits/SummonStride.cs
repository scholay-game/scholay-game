using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The legs of a summon (12-24): the pictures of its walk and its run follow the ground it covers, not the clock. Each picture is
    /// shown for as far as the planted foot goes back from it to the next, so the foot comes down where it stood; what a pace needs
    /// beyond the drawn steps goes into the pictures with no foot on the floor. Slow it walks, fast it runs, and from one to the
    /// other it goes on with the picture whose foot is nearest to where the last one stood.
    /// Whoever moves the body calls Move once a frame, shows `Clip`'s picture `Picture`, and draws it `Back` behind its place.
    internal sealed class SummonStride
    {
        /// One clip's round, in the pictures' own pixels (100 to a unit). step: how far the planted foot goes back from each picture to
        /// the next; 0: no foot is down from this one to the next. foot: where the foot that goes on to the next picture stands,
        /// from the anchor, forward positive; Up: none does.
        internal sealed class Round
        {
            internal readonly float[] step, foot;
            internal readonly float planted;
            internal readonly int aloft, furthest;
            internal Round(float[] step, float[] foot)
            {
                this.step = step; this.foot = foot;
                for (int i = 0; i < step.Length; i++)
                {
                    planted += step[i];
                    if (step[i] == 0f) aloft++;
                    if (float.IsNaN(foot[furthest]) || foot[i] > foot[furthest]) furthest = i;
                }
            }
        }

        internal sealed class Gait
        {
            internal string name;       // summon-<name>-…
            internal Round run, walk;   // walk null: it has the one clip only ("move"), and that is a run
            internal int start, startBack;   // the first picture out of standing, going forwards and going backwards
            internal float stroll = 1.5f;    // slower than this it walks (units a second at the pictures' own size)
            internal float slow, slowRounds, fast, fastRounds;   // rounds a second at a slow run and at a fast one
        }

        const float Up = float.NaN;
        internal const float StrollPace = 1.2f;   // how fast a summon shuffles to a place a step or two off
        static readonly Gait[] Gaits =
        {
            new() { name = "buck-loader", start = 6, startBack = 2, slow = 2.7f, slowRounds = 1.3f, fast = 6f, fastRounds = 2.1f,
                run = new(new float[] { 49, 18, 0, 22, 27, 42, 0, 0 }, new[] { 46, -3, -17, 44, 22, -4, -40, Up }),
                walk = new(new float[] { 8, 6, 4, 5, 9, 10, 8, 6 }, new float[] { 17, 9, 4, 14, 9, 0, -10, 23 }) },
            new() { name = "buck-stripper-monkey", start = 7, startBack = 3, slow = 2.7f, slowRounds = 1.3f, fast = 5.6f, fastRounds = 2.1f,
                run = new(new float[] { 0, 28, 42, 0, 0, 36, 56, 0 }, new[] { Up, 53, 25, -17, Up, 47, 11, -45 }),
                walk = new(new float[] { 9, 8, 8, 8, 8, 8, 9, 10 }, new float[] { 19, 10, 2, 16, 8, 0, -8, 29 }) },
            new() { name = "buck-jailbreaker", start = 7, startBack = 3, slow = 2.7f, slowRounds = 1.15f, fast = 5.6f, fastRounds = 1.95f,
                run = new(new float[] { 0, 46, 54, 0, 0, 52, 44, 0 }, new[] { Up, 44, -2, -56, Up, 21, -31, -75 }),
                walk = new(new float[] { 12, 16, 9, 10, 8, 13, 12, 11 }, new float[] { -6, -18, -33, -1, -11, -19, -32, 5 }) },
            new() { name = "buck-sage", start = 7, startBack = 3, slow = 2.7f, slowRounds = 1.25f, fast = 5.6f, fastRounds = 2.05f,
                run = new(new float[] { 0, 35.5f, 43, 0, 0, 47, 49, 0 }, new[] { Up, 26, -9.5f, -52.5f, Up, 29.5f, -17.5f, -66.5f }),
                walk = new(new float[] { 10, 8, 9, 6, 14.5f, 13, 10.5f, 9 }, new[] { 18, 8, -2.5f, 10, 4, -10.5f, -23.5f, 27 }) },
            new() { name = "buck-kid-baboon", start = 7, startBack = 3, slow = 2.7f, slowRounds = 1.6f, fast = 5.6f, fastRounds = 2.6f,
                run = new(new float[] { 0, 18, 43, 0, 0, 19, 38, 0 }, new[] { Up, 22, 4, -39, Up, 34, 15, -23 }),
                walk = new(new float[] { 10, 10, 9, 13, 11.5f, 12, 12, 11 }, new[] { 7.5f, -2.5f, -12.5f, 21, 8, -3.5f, -15.5f, 19 }) },
            // a low bounding run, its quills laid flat
            new() { name = "yami-porcupine", start = 6, startBack = 2, stroll = 1.4f, slow = 2.5f, slowRounds = 1.5f, fast = 4.2f, fastRounds = 2.2f,
                run = new(new float[] { 0, 27, 26, 0, 30, 27, 0, 0 }, new[] { Up, 70, 43, 17, -7, -37, -64, Up }),
                walk = new(new float[] { 7, 6, 6, 5, 7, 5, 6, 8 }, new float[] { 40, 33, 27, 21, 41, 34, 29, 23 }) },
            // the two hyenas gallop in different time: the spotted one in longer bounds, the striped one quicker and more in the air
            new() { name = "yami-hyena-spot", start = 7, startBack = 3, slow = 2.7f, slowRounds = 1.35f, fast = 8f, fastRounds = 2.6f,
                run = new(new float[] { 0, 35, 44, 0, 0, 19, 69, 0 }, new[] { Up, 76, 41, -3, Up, -9, -28, -97 }),
                walk = new(new float[] { 13, 18, 12, 15, 18, 17, 18, 11 }, new float[] { 51, 39, 21, 90, 75, 57, 40, 22 }) },
            new() { name = "yami-hyena-stripe", start = 6, startBack = 2, slow = 2.7f, slowRounds = 1.6f, fast = 8f, fastRounds = 2.9f,
                run = new(new[] { 0, 48, 19.5f, 0, 0, 27, 0, 0 }, new[] { Up, 79, 31, 11.5f, Up, -9, -36, Up }),
                walk = new(new float[] { 15, 18, 11, 13, 16, 14, 15, 13 }, new float[] { 47, 32, 14, 84, 71, 55, 42, 27 }) },
            // a trot, drawn half as large again: slow and heavy, ten pictures
            new() { name = "relie-lion", start = 9, startBack = 4, stroll = 1.2f, slow = 1.4f, slowRounds = .85f, fast = 3.6f, fastRounds = 1.5f,
                run = new(new float[] { 0, 20, 18, 29, 0, 0, 21, 21, 34, 0 }, new[] { Up, 87, 67, 49, 20, Up, 104, 83, 62, 28 }),
                walk = new(new[] { 12, 11.5f, 9.5f, 12, 13, 12, 12, 11 }, new float[] { 60, 47, 35, 83, 71, 58, 46, 71 }) },
            // the dogs' one clip each is of the first summons; 杜宾's and 金毛's last pictures are their first ones over again
            new() { name = "relie-shepherd", start = 2, startBack = 7, slow = 2.7f, slowRounds = 1.9f, fast = 9.4f, fastRounds = 4f,
                run = new(new[] { 10, 9, 0, 0, 0, 19.5f, 20, 0, 32 }, new[] { -39, -49, -58, Up, Up, 45, 26, 6, -7 }) },
            new() { name = "relie-doberman", start = 2, startBack = 0, slow = 2.7f, slowRounds = 2.2f, fast = 9.4f, fastRounds = 5f,
                run = new(new float[] { 12, 12, 19, 13, 0, 0, 20 }, new[] { 11.5f, -.5f, 45.5f, 26.5f, 13, Up, 32 }) },
            new() { name = "relie-retriever", start = 1, startBack = 0, slow = 2.7f, slowRounds = 2.4f, fast = 9.4f, fastRounds = 5.2f,
                run = new(new[] { 11, 9, 11.5f, 11, 9.5f, 0, 0, 16.5f }, new[] { 16, 5, 50, 38.5f, 27.5f, 18, Up, 32.5f }) },
        };

        /// The legs of a summon by the name in its clips ("buck-sage"); null: it has none of its own, its walk goes by the clock.
        internal static SummonStride For(string name)
        {
            foreach (var g in Gaits) if (g.name == name) return new SummonStride(g);
            return null;
        }

        readonly Gait gait;
        SummonStride(Gait gait) => this.gait = gait;

        internal bool On { get; private set; }        // on its feet and going
        internal bool Walking { get; private set; }   // on "move"; else on "run" (a dog: always on "move")
        internal int Picture { get; private set; }
        Round Now => Walking ? gait.walk : gait.run;

        bool backing;
        float speed, into, late, way, looks, size = 1f;   // into: since the picture was due; late: how much of it had passed when it came

        /// How far behind its place it is drawn (along x, world units).
        internal float Back => On ? late * size * way : 0f;

        internal void Stand() => On = false;

        /// It has gone `along` x and `across` in depth this frame, looking to `facing`, drawn at `scale`.
        /// walks: whether it walks or runs, where somebody else says so; else its pace does.
        internal void Move(float along, float across, float dt, float facing, float scale, bool? walks = null)
        {
            if (dt <= 0f) return;
            bool sideways = Mathf.Abs(along) > Mathf.Abs(across) * .6f;
            float gone = Mathf.Abs(sideways ? along : across);
            float to = sideways ? Mathf.Sign(along) : 0f;
            bool back = to * facing < 0f;
            size = Mathf.Max(.05f, scale);
            gone /= size;
            float pace = gone / dt;
            if (!On)
            {
                On = true; speed = pace; into = late = 0f; backing = back; looks = facing;
                Walking = gait.walk != null && (walks ?? speed < gait.stroll);
                Picture = Walking ? back ? 4 : 0 : back ? gait.startBack : gait.start;
                gone = 0f;   // its feet stand where they are seen now
            }
            else if (facing != looks) { into = late = gone = 0f; backing = back; looks = facing; }   // turned round: the same
            else if (back != backing) { into = -into; late = -late; backing = back; }   // the same steps the other way round
            if (sideways) way = to; else if (gone > 0f) late = 0f;   // in depth its feet are not measured
            bool off = gait.walk != null && pace > gait.stroll * 2f;
            speed = off && Walking ? pace : Mathf.Lerp(speed, pace, 1f - Mathf.Exp(-dt * 10f));
            into += gone;
            bool walk = gait.walk != null && (walks ?? (!off && speed < gait.stroll * (Walking ? 1.1f : .9f)));
            if (walk != Walking && Change(walk)) return;
            var round = Now;
            int n = round.step.Length;
            for (int guard = 0; guard < n; guard++)
            {
                int next = (Picture + (back ? n - 1 : 1)) % n;
                float length = Length(round, back ? next : Picture);
                if (into + gone * .5f < length) break;   // the nearest change: a long frame shows the foot off by half of what it went in it at most
                into = Mathf.Min(into - length, gone);   // a flight cut short by a slower pace leaves nothing over for the foot that lands
                Picture = next;
                late = sideways ? Mathf.Clamp(into, -.12f, .12f) : 0f;
            }
        }

        /// From the walk to the run or back, on the same foot. A run steps out further than a walk: it goes on until the foot has come
        /// back to where the walk has one.
        bool Change(bool walk)
        {
            float stood = Now.foot[Picture];
            var round = walk ? gait.walk : gait.run;
            if (float.IsNaN(stood))
            {   // out of the air: the next foot comes down
                Walking = walk; Picture = round.furthest; into = late = 0f;
                return true;
            }
            float least = float.PositiveInfinity, was = into;
            int best = 0;
            for (int i = 0; i < round.foot.Length; i++)
            {
                if (float.IsNaN(round.foot[i])) continue;
                float off = was + (backing ? stood - round.foot[i] : round.foot[i] - stood) * .01f;
                if (Mathf.Abs(off) >= least) continue;
                least = Mathf.Abs(off); best = i; into = off;
            }
            if (walk && least > .04f) { into = was; return false; }
            Walking = walk; Picture = best;
            late = into = Mathf.Clamp(into, -.12f, .12f);
            return true;
        }

        float Length(Round round, int i)
        {
            if (round.step[i] > 0f) return round.step[i] * .01f;
            // longer strides and quicker ones, the faster it goes
            float rounds = Mathf.Lerp(gait.slowRounds, gait.fastRounds, Mathf.InverseLerp(gait.slow, gait.fast, speed));
            return Mathf.Max(.06f, (speed / rounds - round.planted * .01f) / round.aloft);
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        /// For the checks: a summon was drawn as `was`, and now it is as `now`, `gone` further along x: how far the foot it stands on came
        /// down from where it stood, in pixels of a 1080p picture. NaN: no foot stands through the change,
        /// or these are no steps; infinity: it is the same step still (装弹手's hands moved on).
        internal static float Miss(string was, string now, float gone, float facing, float scale, out string name)
        {
            name = null;
            foreach (var g in Gaits)
            {
                if (!Copy.Has(was, g.name) || !Copy.Has(now, g.name)) continue;
                name = g.name;
                var from = Of(g, was, out int a);
                var to = Of(g, now, out int b);
                if (from == null || to == null) return float.NaN;
                if (from == to && a == b) return float.PositiveInfinity;
                float back;
                if (from != to) back = from.foot[a] - to.foot[b];   // from the walk to the run
                else if (gone * facing >= 0f) back = Down(from, a, b);
                else back = -Down(from, b, a);
                return gone * facing * 100f - back * scale;
            }
            return float.NaN;
        }
        static Round Of(Gait gait, string picture, out int at)
        {
            int from = "summon-".Length + gait.name.Length + 1, end = picture.IndexOf("-body_", from, System.StringComparison.Ordinal);
            at = 0;
            if (end < 0 || !int.TryParse(picture.Substring(end + 6), out at)) return null;
            string clip = picture.Substring(from, end - from);
            var round = clip == "move" ? gait.walk ?? gait.run : clip.StartsWith("run", System.StringComparison.Ordinal) ? gait.run : null;
            return round != null && at < round.step.Length ? round : null;
        }
        /// How far the foot goes back from picture a to b; NaN if another foot came down on the way.
        static float Down(Round round, int a, int b)
        {
            float back = 0f;
            for (int i = a; i != b; i = (i + 1) % round.step.Length)
            {
                if (round.step[i] == 0f || i != a && Mathf.Abs(round.foot[a] - back - round.foot[i]) > 6f) return float.NaN;
                back += round.step[i];
            }
            return back;
        }
#endif

        // ---- on a guest's screen
        // The host's pictures come a moment before the place they belong to, and not all of them come: a guest takes from them only what
        // the summon is doing (going, standing, striking) and works out the steps from the way it draws it going.
        internal sealed class Copy
        {
            const string Prefix = "summon-";
            readonly SummonStride legs;
            readonly string name;
            string doing, clip;
            Sprite sent, still;
            Vector3 last;
            bool placed;
            float restless;   // until when it counts as going

            Copy(SummonStride legs, string name) { this.legs = legs; this.name = name; }

            /// The copy that draws this picture's summon: `was` if it is the same one's; null if the summon's legs go by the clock.
            internal static Copy Of(Copy was, string picture)
            {
                if (picture == null || !picture.StartsWith(Prefix, System.StringComparison.Ordinal)) return null;
                if (was != null && Has(picture, was.name)) return was;
                foreach (var g in Gaits) if (Has(picture, g.name)) return new Copy(new SummonStride(g), g.name);
                return null;
            }
            internal static bool Has(string picture, string name) => picture.Length > Prefix.Length + name.Length &&
                picture[Prefix.Length + name.Length] == '-' && string.CompareOrdinal(picture, Prefix.Length, name, 0, name.Length) == 0;

            internal void Receive(string picture, Sprite sprite)
            {
                sent = sprite;
                int from = Prefix.Length + name.Length + 1, end = picture.IndexOf("-body_", from, System.StringComparison.Ordinal);
                doing = end > from ? picture.Substring(from, end - from) : "";
                bool going = doing == "move" || doing.StartsWith("run", System.StringComparison.Ordinal);
                if (going) clip = Prefix + name + "-" + doing;
                else still = sprite;
                if (!going && doing != "idle") legs.Stand();   // it strikes, it leaves: at once, wherever it is
            }

            /// The picture for the place it is drawn at now, and that place moved by the step's remainder.
            internal Sprite Draw(ref Vector3 at, float dt, float facing, float scale, GameAssets assets)
            {
                var gone = at - last;
                last = at;
                if (!placed || gone.sqrMagnitude > 2.25f) { placed = true; legs.Stand(); return sent; }
                bool striking = doing != "idle" && clip != Prefix + name + "-" + doing;
                if (gone.sqrMagnitude > .000004f) restless = Time.unscaledTime + .06f;
                if (striking || clip == null || Time.unscaledTime > restless)
                {   // it has arrived; or it is on its way there and has not left here
                    legs.Stand();
                    return doing == "idle" || striking || !still ? sent : still;
                }
                legs.Move(gone.x, gone.y / DepthBody.ScreenPerDepth(DepthBody.DepthAt(at.y)), dt, facing, scale,
                    clip.EndsWith("-move", System.StringComparison.Ordinal));
                at.x -= legs.Back;
                // told to walk, it runs on until a foot is where the walk has one (Change): the pictures are its legs', not the host's word
                bool runs = legs.gait.walk != null && !legs.Walking && clip.EndsWith("-move", System.StringComparison.Ordinal);
                var shown = assets ? assets.Clip(runs ? Prefix + name + "-run" : clip) : null;
                return shown && legs.Picture < shown.FrameCount ? shown.body[legs.Picture] : sent;
            }
        }
    }
}
