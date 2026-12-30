#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 触屏搓招 and 键位 without a phone: rough thumbs drawn by numbers. `tools/unity do touch k=motion`.
    internal static class TouchMotionCheck
    {
        const float Frame = 1f / 60f;

        /// The game's rule: the longest 搓招 the motion ends on.
        static string Match(string drawn, char button, IEnumerable<string> known) =>
            known.Where(m => m[^1] == button && drawn.EndsWith(m.Substring(0, m.Length - 1), System.StringComparison.Ordinal)).OrderByDescending(m => m.Length).FirstOrDefault();

        static Vector2 Way(char c, float facing) => c switch { 'U' => Vector2.up, 'D' => Vector2.down, 'F' => new Vector2(facing, 0f), _ => new Vector2(-facing, 0f) };
        static Vector2 Turn(Vector2 v, float degrees) => Quaternion.Euler(0, 0, degrees) * v;

        /// One thumb drawing `motion`: each direction missed by up to `rough` degrees, `step` seconds a stroke, the thumb running straight
        /// from one to the next and resting there for the rest of the stroke; the stick's middle is where it came down or walked from.
        static string Draw(string motion, float facing, System.Random dice, float rough, float step, bool walking)
        {
            float R(float a, float b) => a + (float)dice.NextDouble() * (b - a);
            var reader = new TouchMotion();
            float t = 0f; Vector2 at = Vector2.zero;
            void Go(Vector2 to, float seconds)
            {
                Vector2 from = at; float run = seconds * R(.45f, .8f);
                for (float s = Frame; s <= seconds + Frame * .5f; s += Frame)
                {
                    at = Vector2.Lerp(from, to, Mathf.SmoothStep(0f, 1f, s / run)) + new Vector2(R(-.03f, .03f), R(-.03f, .03f));
                    t += Frame; reader.Feed(at, t, facing);
                }
            }
            if (walking) Go(Turn(new Vector2(facing, 0f), R(-20f, 20f)) * R(.7f, 1.3f), R(.5f, 1.5f));
            for (int i = 0; i < motion.Length - 1; i++) Go(Turn(Way(motion[i], facing), R(-rough, rough)) * R(.6f, 1.25f), step * R(.8f, 1.25f));
            t += R(0f, .12f);
            return reader.Take(t, out _);
        }

        internal static string Run()
        {
            var says = new List<string>(); int failed = 0;
            void Say(bool ok, string what) { if (!ok) failed++; says.Add((ok ? "PASS " : "FAIL ") + what); }
            var known = SkillCommandCatalog.SlotDefaults;
            var dice = new System.Random(1229);
            foreach (var (label, rough, step, need) in new[] { ("neat", 15f, .11f, .97f), ("rough", 28f, .11f, .9f), ("quick", 22f, .075f, .88f), ("slow", 22f, .19f, .9f) })
                foreach (bool walking in new[] { false, true })
                {
                    int hit = 0, wrong = 0, all = 0; var missed = new Dictionary<string, int>();
                    foreach (string m in known)
                        for (int n = 0; n < 250; n++)
                        {
                            float facing = n % 2 == 0 ? 1f : -1f; all++;
                            string drawn = Draw(m, facing, dice, rough, step, walking), got = Match(drawn, m[^1], known);
                            if (got == m) hit++;
                            else { if (got != null) wrong++; string key = m + "→" + drawn; missed[key] = missed.GetValueOrDefault(key) + 1; }
                        }
                    Say(hit >= all * need, $"{label}{(walking ? ", out of a walk" : "")}: {100f * hit / all:0.0}% cast, {100f * wrong / all:0.0}% another; worst {string.Join(" ", missed.OrderByDescending(x => x.Value).Take(4).Select(x => x.Key + "×" + x.Value))}");
                }
            // walking about and shooting: ten minutes, the way changing every .35 to 1.6 s, a shot or a swing every .25 to .9 s
            {
                var reader = new TouchMotion(); float facing = 1f, t = 0f, turnAt = 0f, pressAt = .3f; Vector2 at = Vector2.zero, to = Vector2.right; int cast = 0, presses = 0;
                float R(float a, float b) => a + (float)dice.NextDouble() * (b - a);
                while (t < 600f)
                {
                    t += Frame;
                    if (t > turnAt) { turnAt = t + R(.35f, 1.6f); to = dice.Next(6) == 0 ? Vector2.zero : Turn(Vector2.right, R(-180f, 180f)) * R(.6f, 1.3f); }
                    at = Vector2.MoveTowards(at, to, Frame * 14f); if (Mathf.Abs(at.x) > .4f) facing = Mathf.Sign(at.x);
                    reader.Feed(at, t, facing);
                    if (t < pressAt) continue;
                    pressAt = t + R(.25f, .9f); presses++;
                    if (Match(reader.Take(t, out _), presses % 2 == 0 ? 'J' : 'K', known) != null) cast++;
                }
                Say(cast <= 10, $"walking and shooting for ten minutes: {presses} presses, {cast} casts nobody asked for");
            }
            bool pack = true;
            foreach (string m in known) foreach (float f in new[] { 1f, -1f }) pack &= TouchMotion.Unpack(TouchMotion.Pack(m[..^1], f), out float back) == m[..^1] && back == f;
            Say(pack && TouchMotion.Unpack(int.MaxValue, out _).Length <= 4 && TouchMotion.Unpack(int.MinValue, out _).Length <= 4 && TouchMotion.Unpack(0, out _) == "", "a motion in the co-op packet comes out as it went in");
            Layouts(Say);
            foreach (var s in says) Debug.Log("[Touch] " + s);
            Debug.Log(failed == 0 ? "[Touch] MOTION PASS" : $"[Touch] MOTION FAIL {failed}");
            return failed == 0 ? "ok" : failed + " failed";
        }

        static void Layouts(System.Action<bool, string> say)
        {
            TouchLayout.Part P(string id, TouchLayout.Side side, float x, float y, float r, bool top = false) => new() { id = id, side = (int)side, x = x, y = y, r = r, top = top };
            var first = new TouchLayout { name = "默认", parts = { P("Fire", TouchLayout.Side.Right, 120, 196, 117), P("Melee", TouchLayout.Side.Right, 300, 380, 78), P("Menu", TouchLayout.Side.Right, 60, 60, 48, true), P("Stick", TouchLayout.Side.Left, 190, 250, 150) } };
            Vector2 phone = new(2000, 1020), square = new(1400, 1040);
            var mine = first.Copy(); var melee = mine["Melee"];
            TouchLayout.Put(melee, new Vector2(5000, -300), phone);
            var at = TouchLayout.Drawn(melee, phone);
            say(Mathf.Approximately(at.x, 2000 - 78) && Mathf.Approximately(at.y, 78), "a button cannot be dragged out of the safe area");
            TouchLayout.Resize(melee, 9f, phone); at = TouchLayout.Drawn(melee, phone);
            say(melee.size == TouchLayout.Largest && at.x + melee.R <= 2000.5f && at.y - melee.R >= -.5f, "nor grow out of it");
            say(mine.Overlaps(phone).Count == 1 && first.Overlaps(phone).Count == 0, "two buttons on one another are marked");
            TouchLayout.Put(melee, new Vector2(1500, 500), phone);
            say(Mathf.Abs((square.x - TouchLayout.Drawn(melee, square).x) - 500f) < 1f, "on another shape of glass it keeps its distance from its own side");
            mine["Menu"].shown = false; mine["Fire"].shown = false; mine["Fire"].clear = 0f;
            string kept = PlayerPrefs.GetString(TouchLayout.StoredUnder, "");
            try
            {
                var shipped = new[] { first, first };
                TouchLayout.Save(new List<TouchLayout> { first.Copy(), mine }, 1);
                var read = TouchLayout.Load(shipped, out int now);
                say(now == 1 && read[1]["Menu"].shown && !read[1]["Fire"].shown && read[1]["Fire"].clear == TouchLayout.Clearest && Mathf.Abs(read[1]["Melee"].x - melee.x) < .01f && read[0]["Fire"].shown, "a scheme comes back as it was saved, 菜单 never hidden");
                PlayerPrefs.SetString(TouchLayout.StoredUnder, "{broken"); read = TouchLayout.Load(shipped, out now);
                say(now == 0 && read.Count == 2 && read[1]["Fire"].shown, "a broken file gives the shipped one");
            }
            finally { if (kept == "") PlayerPrefs.DeleteKey(TouchLayout.StoredUnder); else PlayerPrefs.SetString(TouchLayout.StoredUnder, kept); PlayerPrefs.Save(); }
        }
    }
}
#endif
