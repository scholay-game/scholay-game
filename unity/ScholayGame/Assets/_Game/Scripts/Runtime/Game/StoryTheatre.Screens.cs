using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 屏墙: the wall of screens in 调度中枢. 3-F-1: what the mandrill sees, the four in red frames; 3-F-2: snow; then dark for good.
    /// The number up in its corner is drawn in lit segments.
    internal sealed partial class StoryTheatre
    {
        /// The opening in the painting that holds the screens (world), and where a close picture of it is centred.
        static readonly Rect Wall = Rect.MinMaxRect(18.55f, -.7f, 29.35f, 4f);
        /// Things up on the wall: what the camera looks at when it turns to one (x, y).
        static readonly Dictionary<(string room, string what), Vector2> OnWall = new() { [("fin3a", "屏墙")] = new(24.25f, 1.35f), [("t4", "供电灯图")] = new(24.18f, 1.8f) };
        float WallY { get { foreach (var w in OnWall) if (w.Key.room == place.room) return w.Value.y; return 0f; } }
        const string Number = "0417";
        // which of the segments top, upper left, upper right, middle, lower left, lower right, bottom are lit
        static readonly Dictionary<char, string> Segments = new() { ['0'] = "1110111", ['4'] = "0111010", ['1'] = "0010010", ['7'] = "1010010" };
        static readonly Color Lit = new(1f, .2f, .16f, .95f);

        Transform screens;
        SpriteRenderer sheet, roll;
        readonly List<SpriteRenderer> snow = new(), digits = new();
        readonly Dictionary<string, Transform> seen = new();
        float snowAt, screenClock;
        bool snowing;

        /// 1-4: the lights of the old town go out on the map, one part after another.
        IEnumerator OldTownDark(bool instant)
        {
            if (place.room != "t4") yield break;
            if (!instant)
            {
                running++;
                yield return new WaitForSecondsRealtime(.5f);
                running--;
                yield return new WaitForSecondsRealtime(.9f);   // the camera is on its way there
                var parts = new[] { new Vector2(23.4f, 1.02f), new Vector2(20.52f, 1.59f), new Vector2(19.01f, 1.95f), new Vector2(18.59f, 3.44f) };
                for (int i = 0; i < parts.Length; i++) { Patch("room-t4-citymap-off-" + (i + 1), parts[i].x, parts[i].y, order: -32); yield return new WaitForSecondsRealtime(i % 2 == 0 ? .25f : .4f); }
            }
            else Patch("room-t4-citymap-off", 24.18f, 2.25f, order: -32);
        }

        void Screens()
        {
            if (screens) Destroy(screens.gameObject);
            snow.Clear(); digits.Clear(); seen.Clear();
            screens = new GameObject("屏墙").transform;
            screens.SetParent(transform, false);
            bool eyes = Scene.id is "3-F-1" or "3-6"; snowing = Scene.id == "3-F-2";
            sheet = Plate("画面", Wall.center, Wall.size, eyes ? new Color(.3f, .335f, .36f, .88f) : snowing ? new Color(.24f, .27f, .3f, .84f) : new Color(.01f, .012f, .018f, .72f), -29);
            if (!eyes && !snowing) return;
            roll = Plate("扫描", Wall.center, new Vector2(Wall.width, .5f), new Color(.8f, .86f, .9f, .07f), -26);
            for (int i = 0; i < (snowing ? 70 : 22); i++) snow.Add(Plate("雪花", Wall.center, new Vector2(.2f, .05f), Color.clear, -25));
            for (int i = 0; i < Number.Length; i++) Digit(Number[i], new Vector2(Wall.xMax - 2.75f + i * .62f, Wall.yMax - 1.15f));
            if (eyes) foreach (var p in puppets) if (IsHero(p.person)) See(p);
        }

        SpriteRenderer Plate(string name, Vector2 at, Vector2 size, Color color, int order, Transform on = null)
        {
            var sr = WorldUtil.Rect(on ? on : screens, name, Vector3.zero, size, color, order);
            sr.transform.position = at;
            return sr;
        }

        void Digit(char c, Vector2 at)
        {
            const float W = .4f, H = .38f, T = .085f;
            var place = new[] { new Vector3(W / 2f, H * 2f, 0f), new Vector3(0f, H * 1.5f, 1f), new Vector3(W, H * 1.5f, 1f), new Vector3(W / 2f, H, 0f), new Vector3(0f, H / 2f, 1f), new Vector3(W, H / 2f, 1f), new Vector3(W / 2f, 0f, 0f) };
            for (int i = 0; i < place.Length; i++)
                if (Segments[c][i] == '1')
                    digits.Add(Plate("字", at + (Vector2)place[i], place[i].z > 0f ? new Vector2(T, H - .05f) : new Vector2(W - .05f, T), Lit, -24));
        }

        /// One of the four as the machine sees it: grey, with a frame round it.
        void See(Puppet p)
        {
            if (Figure(p) is not { } art) return;
            int k = System.Array.IndexOf(Four, p.person);
            var on = new GameObject(p.person).transform;
            on.SetParent(screens, false);
            on.position = new Vector3(Wall.xMin + 1.5f + new[] { 3.9f, 1.95f, 5.95f, 0f }[k], Wall.yMin + .55f + new[] { 0f, .3f, .2f, .1f }[k]);
            float s = 2.2f / Mathf.Max(.1f, art.bounds.size.y);
            var sr = new GameObject("人").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(on, false);
            sr.sprite = art; sr.sortingOrder = -28; sr.color = new Color(.82f, .86f, .9f);
            sr.transform.localScale = new Vector3(s, s, 1f);
            sr.transform.localPosition = -new Vector3(art.bounds.center.x, art.bounds.min.y) * s;
            Plate("灰", (Vector2)on.position + new Vector2(0f, 1.1f), new Vector2(1.75f, 2.35f), new Color(.45f, .49f, .52f, .3f), -27, on);
            for (int i = 0; i < 4; i++)
                Plate("框", (Vector2)on.position + new Vector2(i == 0 ? -.88f : i == 1 ? .88f : 0f, i < 2 ? 1.1f : i == 2 ? -.08f : 2.28f), i < 2 ? new Vector2(.07f, 2.43f) : new Vector2(1.83f, .07f), Lit, -26, on);
            seen[p.person] = on;
        }

        /// Only this one is framed from now on.
        void LockOn(string who)
        {
            foreach (var s in seen)
                if (s.Key != who) foreach (var r in s.Value.GetComponentsInChildren<SpriteRenderer>()) if (r.name == "框") r.enabled = false;
        }

        void DropScreens()
        {
            if (!screens) return;
            foreach (var r in screens.GetComponentsInChildren<SpriteRenderer>()) if (r != sheet) r.enabled = false;
            if (sheet) sheet.color = new Color(.01f, .012f, .018f, .72f);
            snow.Clear(); digits.Clear(); roll = null;
        }

        void TickScreens(float dt)
        {
            if (!screens || snow.Count == 0) return;
            screenClock += dt;
            if (roll) roll.transform.position = new Vector3(Wall.center.x, Mathf.Lerp(Wall.yMax - .3f, Wall.yMin + .3f, Mathf.Repeat(screenClock / 3.1f, 1f)));
            bool on = snowing ? Mathf.Repeat(screenClock, 1.7f) < 1.05f : Mathf.Repeat(screenClock, 2.3f) > .1f;
            foreach (var d in digits) if (d) d.enabled = on;
            if ((snowAt -= dt) > 0f) return;
            snowAt = .07f;
            foreach (var s in snow)
            {
                s.transform.position = new Vector3(Random.Range(Wall.xMin + .6f, Wall.xMax - .6f), Random.Range(Wall.yMin + .1f, Wall.yMax - .1f));
                s.color = new Color(.85f, .9f, .95f, Random.Range(.03f, snowing ? .42f : .16f));
            }
        }
    }
}
