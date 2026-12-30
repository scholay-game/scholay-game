#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// The painted camp on foot, with a real (simulated) keyboard: from the pad to every spot there is something to do at and
    /// back, held up by every fence, river and house on the way; then out of the camp by the ornithopter.
    /// tools/unity do campwalk, then the console: [Camp] PASS or FAIL.
    public sealed class CampWalkCheck : MonoBehaviour
    {
        static readonly (string name, float x, float y)[] Spots =
        {
            ("bench", 3690, 1665), ("chief", 3060, 2085), ("gate", 3640, 2150), ("shed", 4330, 2080), ("stones", 5760, 2150),
            ("firing line", 4780, 1260), ("workshop", 5420, 950), ("bridge", 6270, 1300), ("range", 7100, 1200), ("market", 1960, 1440),
            ("archive", 2000, 900), ("lookout", 1060, 715), ("swamp steps", 800, 1370), ("den", 900, 2060), ("pad", 3750, 950),
        };

        /// From a free spot, walking straight this way for 3 s must stop before the far side.
        static readonly (string name, float x, float y, Key key, float stop)[] Walls =
        {
            ("river from the yard", 6120, 1120, Key.D, 6330), ("river from the range", 6640, 1120, Key.A, 6420),
            ("palisade", 4400, 2240, Key.S, 2300), ("shut gate", 3640, 2140, Key.S, 2210), ("shed's back", 4330, 1760, Key.S, 1840),
            ("left edge of the tents", 2500, 900, Key.W, 780), ("camp fire", 3690, 1480, Key.W, 1390), ("yard fence", 5200, 1440, Key.S, 1530),
        };

        internal static void Begin(LevelDirector level) => new GameObject("CampWalkCheck").AddComponent<CampWalkCheck>().StartCoroutine(Run(level));

        static IEnumerator Run(LevelDirector level)
        {
            int failed = 0;
            void Check(bool ok, string what) { if (!ok) failed++; Debug.Log($"[Camp] {(ok ? "ok" : "FAIL")} {what}"); }
            using var devices = new TestDevices("camp-walk");
            var p = level.Player;
            var map = RoomSpace.Walk;
            Vector2 Here() => new(p.X, p.Depth);
            IEnumerator Keys(params Key[] keys) { InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys)); yield return null; }
            var arrived = new Vector2(p.X, p.Depth);
            Check(map.Free(arrived.x, arrived.y), "the hero arrives on free ground");
            foreach (var s in Spots)
            {
                var goal = map.Nearest(Camp.At(s.x, s.y));
                var way = map.Path(Here(), goal);
                float until = Time.time + 40f, began = Time.time;
                int at = 0, again = 0;
                Vector2 was = Here();
                float wasAt = Time.time;
                bool outside = false;
                while (at < way.Count && Time.time < until)
                {
                    if (Time.time - wasAt > .8f)
                    {   // keys only walk eight ways: caught on a corner beside the line, look again like a player would
                        if ((Here() - was).magnitude < .3f && again++ < 4) { way = map.Path(Here(), goal); at = 0; }
                        was = Here(); wasAt = Time.time;
                    }
                    var d = way[at] - Here();
                    if (d.magnitude < .13f) { at++; continue; }
                    var h = Mathf.Abs(d.x) > .07f ? d.x > 0f ? Key.D : Key.A : Key.None;
                    var v = Mathf.Abs(d.y) > .07f ? d.y > 0f ? Key.W : Key.S : Key.None;
                    // a straight line to the corner: let the longer axis run alone part of the time
                    if (h != Key.None && v != Key.None)
                    {
                        float part = Mathf.Min(Mathf.Abs(d.x), Mathf.Abs(d.y) * 1.6f) / Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y) * 1.6f);
                        if (Mathf.Repeat(Time.time * 6f, 1f) > part) { if (Mathf.Abs(d.x) > Mathf.Abs(d.y) * 1.6f) v = Key.None; else h = Key.None; }
                    }
                    if (h == Key.None) yield return Keys(v); else if (v == Key.None) yield return Keys(h); else yield return Keys(h, v);
                    yield return new WaitForEndOfFrame();
                    var q = Here();
                    outside |= !map.Free(q.x, q.y);
                }
                yield return Keys();
                Check(way.Count > 0 && at == way.Count && !outside, $"walked to the {s.name} in {Time.time - began:F1} s{(outside ? ", off the ground on the way" : "")}{(at < way.Count ? $", stuck at ({p.X:F2}, {p.Depth:F2})" : "")}");
            }
            foreach (var w in Walls)
            {
                var from = Camp.At(w.x, w.y);
                p.Teleport(from.x, from.y, 1f);
                yield return new WaitForSeconds(.2f);
                yield return Keys(w.key);
                yield return new WaitForSeconds(3f);
                yield return Keys();
                yield return null;
                float px = (p.X - RoomSpace.StandardMinX) * 100f, py = (RoomSpace.StandardTop - DepthBody.ScreenY(p.Depth)) * 100f;
                bool held = w.key switch { Key.D => px < w.stop, Key.A => px > w.stop, Key.W => py > w.stop, _ => py < w.stop };
                Check(held && map.Free(p.X, p.Depth), $"the {w.name} holds ({w.x:F0},{w.y:F0} -> {px:F0},{py:F0})");
            }
            var pad = Camp.At(3750, 910);
            p.Teleport(pad.x, pad.y, 1f);
            yield return new WaitForSeconds(1f);
            Check(!level.Completed, "standing on a landing does not leave the camp");
            Debug.Log($"[Camp] {(failed == 0 ? "PASS" : $"{failed} FAILED")}");
            yield return Keys(Key.E);
            yield return null; yield return null;
            yield return Keys();
            float end = Time.time + 2f;
            while (!level.Completed && Time.time < end) yield return null;
            Debug.Log($"[Camp] {(level.Completed ? "ok" : "FAIL")} E on the landing leaves the camp");
        }
    }
}
#endif
