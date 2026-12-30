using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 键位自定义 (主创 12-29 「一个和其他游戏一样的 键位自定义布局的引擎」): where every touch button stands, how big, how clear and whether it is there,
    /// in a few schemes kept on this phone alone. Only the numbers: TouchPad draws them, the page moves them.
    /// A place is measured in 1080ths of the glass's height from the safe area's near side (left or right, or its middle) and its
    /// foot or head, so another phone's shape moves the two hands apart and nothing else.
    [Serializable]
    internal sealed class TouchLayout
    {
        internal enum Side { Left, Right, Middle }

        [Serializable]
        internal sealed class Part
        {
            public string id = "";
            public int side; public bool top;
            public float x, y, r, size = 1f, clear = 1f;   // r: as drawn at size 1; clear: its opacity while nobody touches it
            public bool shown = true;
            /// The top row's half width (0: round); how far past the safe area's side a corner button may stand (it is beside the island, not under it).
            [NonSerialized] public float wide, reach;
            internal float R => r * size;
            internal float Across => (wide > 0f ? wide : r) * size;
            internal Part Copy() => (Part)MemberwiseClone();
        }

        public string name = "";
        public bool stickStays;   // 固定位置: the stick's base never leaves its place; else it stands where the thumb comes down
        public List<Part> parts = new();

        internal const float Smallest = .6f, Largest = 1.6f, Clearest = .15f, Touch = 61f;   // Touch: 44 points across
        internal const int Schemes = 4;
        const string Key = "game.touch-layouts.v1";

        internal Part this[string id] => parts.Find(p => p.id == id);

        /// 菜单 is the way back to this page: it always stands and is always seen.
        internal static bool MayHide(string id) => id != "Menu" && id != "Stick";

        /// The safe area in units: its width, its height.
        internal static Vector2 Glass(Vector2 screen, UnityEngine.Rect safe)
        {
            float unit = screen.y / 1080f;
            return new Vector2(safe.width / unit, safe.height / unit);
        }

        internal static Vector2 Place(Part p, Vector2 glass) => new(
            (Side)p.side switch { Side.Left => p.x, Side.Right => glass.x - p.x, _ => glass.x / 2f + p.x }, p.top ? glass.y - p.y : p.y);

        /// The finger let go at `at`: there, or as near as the safe area lets the whole button be. The side it hangs on follows it.
        internal static void Put(Part p, Vector2 at, Vector2 glass)
        {
            at = Inside(p, at, glass);
            p.side = (int)(at.x < glass.x * .4f ? Side.Left : at.x > glass.x * .6f ? Side.Right : Side.Middle);
            p.top = at.y > glass.y * .6f;
            p.x = (Side)p.side switch { Side.Left => at.x, Side.Right => glass.x - at.x, _ => at.x - glass.x / 2f };
            p.y = p.top ? glass.y - at.y : at.y;
        }
        static Vector2 Inside(Part p, Vector2 at, Vector2 glass)
        {
            float r = Mathf.Min(p.R, glass.y / 2f), across = Mathf.Min(p.Across, glass.x / 2f);
            return new Vector2(Mathf.Clamp(at.x, across, glass.x - across + p.reach), Mathf.Clamp(at.y, r, glass.y - r));
        }

        /// The place it is drawn at on this glass: a scheme made on a wider phone still stands inside.
        internal static Vector2 Drawn(Part p, Vector2 glass) => Inside(p, Place(p, glass), glass);

        internal static void Resize(Part p, float size, Vector2 glass)
        {
            var at = Drawn(p, glass);
            p.size = Mathf.Clamp(size, Smallest, Largest);
            Put(p, at, glass);
        }

        /// The shown buttons that lie on one another, to be marked.
        internal List<(Part a, Part b)> Overlaps(Vector2 glass)
        {
            var found = new List<(Part, Part)>();
            for (int i = 0; i < parts.Count; i++)
                for (int j = i + 1; j < parts.Count; j++)
                    if (parts[i].shown && parts[j].shown && Apart(parts[i], parts[j], glass) < -2f)
                        found.Add((parts[i], parts[j]));
            return found;
        }

        /// The gap between two buttons, below zero where they lie on one another. The top row is a bar, the others are round.
        static float Apart(Part a, Part b, Vector2 glass)
        {
            var d = Drawn(a, glass) - Drawn(b, glass);
            float x = Mathf.Max(0f, Mathf.Abs(d.x) - (a.Across - a.R) - (b.Across - b.R));
            return new Vector2(x, d.y).magnitude - a.R - b.R;
        }

        internal TouchLayout Copy()
        {
            var copy = (TouchLayout)MemberwiseClone();
            copy.parts = parts.ConvertAll(p => p.Copy());
            return copy;
        }

        /// What came off the disk, against the layout it began as: unknown buttons go, new ones come, no number out of its range.
        internal TouchLayout Mended(TouchLayout first)
        {
            var good = first.Copy();
            good.name = string.IsNullOrWhiteSpace(name) ? first.name : name.Length > 8 ? name.Substring(0, 8) : name;
            good.stickStays = stickStays;
            foreach (var p in good.parts)
            {
                var own = parts?.Find(q => q != null && q.id == p.id);
                if (own == null || !float.IsFinite(own.x) || !float.IsFinite(own.y) || !float.IsFinite(own.size) || !float.IsFinite(own.clear)) continue;
                p.side = Mathf.Clamp(own.side, 0, 2); p.top = own.top; p.x = own.x; p.y = own.y;
                p.size = Mathf.Clamp(own.size, Smallest, Largest);
                p.clear = Mathf.Clamp(own.clear, Clearest, 1f);
                p.shown = own.shown || !MayHide(p.id);
            }
            return good;
        }

        // ---------------------------------------------------------------- the schemes on this phone

        [Serializable] sealed class Shelf { public int version = 1, now; public List<TouchLayout> own = new(); }

        /// Reads the shelf against the layouts it ships with (`first`, one a scheme). A broken or missing one is the shipped one.
        internal static List<TouchLayout> Load(IReadOnlyList<TouchLayout> first, out int now)
        {
            Shelf shelf = null;
            try { shelf = JsonUtility.FromJson<Shelf>(PlayerPrefs.GetString(Key, "")); }
            catch (ArgumentException e) { Debug.LogWarning("[Touch] 键位读不出来，用默认的: " + e.Message); }
            var all = new List<TouchLayout>();
            for (int i = 0; i < first.Count; i++)
                all.Add(shelf?.own != null && i < shelf.own.Count && shelf.own[i]?.parts is { Count: > 0 } ? shelf.own[i].Mended(first[i]) : first[i].Copy());
            now = Mathf.Clamp(shelf?.now ?? 0, 0, Mathf.Max(0, all.Count - 1));
            return all;
        }

        internal static void Save(List<TouchLayout> all, int now)
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(new Shelf { now = now, own = all }));
            PlayerPrefs.Save();
        }
        internal const string StoredUnder = Key;
    }
}
