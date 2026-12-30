using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 触屏搓招 (主创 12-29 「也要支持搓招释放」): what the left thumb drew before 射击 or 近战 went down, as the 搓招's directions.
    /// A thumb is rougher than keys: it cuts corners, so only four directions are read, one is left only well past the diagonal, and
    /// one merely brushed on the way across is none. Walking is held, a 搓招 is quick: steps far apart in time are not one motion.
    internal sealed class TouchMotion
    {
        /// Share of the stick's reach at which a direction begins, and under which the thumb is back in the middle.
        internal const float Out = .42f, In = .26f;
        /// Degrees past the diagonal before the neighbouring direction takes over.
        internal const float Cling = 9f;
        /// Seconds: a shorter stay between two others was only passed through; the longest between two steps; from the last to the button.
        internal const float Brush = .035f, Gap = .32f, Button = .30f;
        internal static float Whole(int steps) => .2f + .22f * steps;

        struct Step { internal int way; internal float at, facing; internal bool fresh; }   // way: 0 right, 1 up, 2 left, 3 down; fresh: out of the middle
        readonly List<Step> steps = new();
        int now = -1;

        internal void Clear() { steps.Clear(); now = -1; }

        /// Every frame: where the thumb is from the stick's middle, as a share of its reach; which way the hero faces (before it turns).
        internal void Feed(Vector2 pull, float time, float facing)
        {
            float far = pull.magnitude;
            if (far < (now < 0 ? Out : In)) { now = -1; return; }
            float angle = Mathf.Atan2(pull.y, pull.x) * Mathf.Rad2Deg;
            int way = Mathf.RoundToInt(Mathf.Repeat(angle, 360f) / 90f) % 4;
            if (way == now || now >= 0 && Mathf.Abs(Mathf.DeltaAngle(angle, now * 90f)) < 45f + Cling) return;
            bool fresh = now < 0;
            now = way;
            if (steps.Count > 0 && !fresh && time - steps[^1].at < Brush)
            {   // the last one was only on the way here
                var brushed = steps[^1];
                steps.RemoveAt(steps.Count - 1);
                fresh = brushed.fresh;
                if (!fresh && steps.Count > 0 && steps[^1].way == way) return;   // and back where it came from
            }
            steps.Add(new Step { way = way, at = time, facing = facing < 0f ? -1f : 1f, fresh = fresh });
            if (steps.Count > SkillCommandCatalog.MaxDirections + 2) steps.RemoveAt(0);
        }

        /// The button went down: the directions of the motion that led to it (U D, F before him, B behind him as he stood at its first
        /// step), up to four, "" for none. A motion is read once.
        internal string Take(float time, out float facing)
        {
            string drawn = Read(time, out facing);
            steps.Clear();   // `now` stays: a direction still held is no new step
            return drawn;
        }
        internal string Peek(float time) => Read(time, out _);

        string Read(float time, out float facing)
        {
            facing = 1f;
            int first = steps.Count;
            float next = time;
            while (first > 0 && steps.Count - first < SkillCommandCatalog.MaxDirections)
            {
                var s = steps[first - 1];
                bool quick = next - s.at <= (first == steps.Count ? Button : Gap) && time - s.at <= Whole(steps.Count - first + 1);
                // walking that way already: a thumb does not lift to press it again, so two quick steps after it make it the first
                if (!quick && (steps.Count - first < 2 || time - next > Whole(steps.Count - first))) break;
                next = s.at; first--;
                if (!quick) break;
            }
            string drawn = "";
            if (first < steps.Count) facing = steps[first].facing;
            for (int i = first; i < steps.Count; i++)
                drawn += steps[i].way switch { 1 => 'U', 3 => 'D', 0 => facing > 0f ? 'F' : 'B', _ => facing > 0f ? 'B' : 'F' };
            return drawn;
        }

        /// For the co-op packet: the directions as one number, below zero when he faced left.
        internal static int Pack(string drawn, float facing)
        {
            int code = 0;
            foreach (char c in drawn) code = code * 5 + "UDFB".IndexOf(c) + 1;
            return facing < 0f ? -code : code;
        }
        internal static string Unpack(int code, out float facing)
        {
            facing = code < 0 ? -1f : 1f;
            string drawn = "";
            for (long left = code < 0 ? -(long)code : code; left > 0; left /= 5)
            {
                if (left % 5 == 0 || drawn.Length == SkillCommandCatalog.MaxDirections) return "";   // not one of ours
                drawn = "UDFB"[(int)(left % 5) - 1] + drawn;
            }
            return drawn;
        }
    }
}
