using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// A window in the back wall with something alive behind it (主创 12-22: the fighting machines behind glass, the tanks'
    /// creatures). Three layers: the film, cut to the hole by a SpriteMask; the glass over it (tint, dirt, dark edges, a dull
    /// reflection); the frame belongs to the room's painting. The film is a sheet of frames at the painting's own grain,
    /// made from a generated clip by scripts/glass_window.py; every cell is one cell of the wall.
    internal sealed class GlassWindow : MonoBehaviour
    {
        internal const float FramesPerSecond = 10f;
        const int PerRow = 4, WallOrder = -40;   // the wall's own order: over the backdrop, under a door painted there (DoorPaint, nearer)
        const float Cell = .03f;   // the room paintings' grain (scripts/room_grain.py)

        /// The rooms with such a window: the glass's left top corner in the painting, the frames of the loop, and of the bout's
        /// two endings (0: no ring behind it).
        static readonly Dictionary<string, (int px, int row, int idle, int end)> Rooms = new()
        { ["c2a"] = (555, 210, 51, 52), ["c3a"] = (168, 225, 38, 0) };

        /// How long an ending runs until the winner stands with its fist up (it stays so afterwards).
        internal const float EndingSeconds = 3.2f;

        /// The window of the room on screen; null in a room without one.
        internal static GlassWindow Here { get; private set; }
        /// Behind it stands the boxing ring (chapter 2), so Win and Hold mean something.
        internal bool Ring => end > 0;
        /// The middle of the glass along the room (the camera's look at a bout out of sight).
        internal float CentreX => transform.position.x + size.x / 200f;

        string art;
        int idle, end;

        sealed class Film { internal Sprite[] frames; internal bool loop; }
        readonly Dictionary<string, Film> films = new();
        static Material unlit;
        Film now;
        SpriteRenderer screen;
        float clock;
        Vector2Int size;

        /// Called as the room's painting is laid: opens its window, if it has one, on the loop.
        internal static void Open(Transform world, string room)
        {
            Here = null;
            if (!Rooms.TryGetValue(room, out var r)) return;
            Here = Build(world, room, r.px, r.row);
            (Here.idle, Here.end) = (r.idle, r.end);
            Here.Loop();
        }

        /// The two mechs circle each other / the creature hangs in its tank, for as long as it takes.
        internal void Loop() => Play(art + "-idle", idle, true);

        /// The bout ends: one knocks the other out, raises its fist and stays so.
        internal void Win(bool red) { if (Ring) Play(art + (red ? "-red" : "-blue"), end, false); }

        /// The bout is over already (the party comes back, a guest joins): the winner stands there.
        internal void Hold(bool red) { Win(red); clock = 999f; }

        /// `px`, `row`: the glass's left top corner in the room painting (100 px a unit). `art`: its mask and glass pictures.
        static GlassWindow Build(Transform world, string art, float px, float row)
        {
            var w = new GameObject("Glass window").AddComponent<GlassWindow>();
            w.transform.SetParent(world, false);
            w.art = art;
            w.transform.position = new Vector3(LevelDirector.RoomMinX + px / 100f, PaintedRoom.RoomTop - row / 100f, 0f);
            var hole = Picture(art + "-mask");
            var mask = w.Child("Hole").AddComponent<SpriteMask>();
            mask.sprite = hole;
            mask.isCustomRangeActive = true;
            mask.frontSortingOrder = WallOrder + 1; mask.backSortingOrder = WallOrder - 1;
            w.screen = w.Child("Film").AddComponent<SpriteRenderer>();
            w.screen.sortingOrder = WallOrder;
            w.screen.transform.localPosition = new Vector3(0f, 0f, DoorPaint.Nearer * .3f);
            // the scene behind the glass has its own lamps: the room's light does not fall on it
            w.screen.sharedMaterial = unlit ? unlit : unlit = new Material(Shader.Find("Sprites/Default"));
            w.screen.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            var glass = w.Child("Glass").AddComponent<SpriteRenderer>();
            glass.sprite = Picture(art + "-glass");
            glass.sortingOrder = WallOrder;
            glass.transform.localPosition = new Vector3(0f, 0f, DoorPaint.Nearer * .6f);
            w.size = hole ? new Vector2Int((int)hole.rect.width, (int)hole.rect.height) : Vector2Int.one;
            return w;
        }

        GameObject Child(string name) { var go = new GameObject(name); go.transform.SetParent(transform, false); return go; }

        static Sprite Picture(string name)
        {
            var t = Resources.Load<Texture2D>("Glass/" + name);
            return t ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0, 1), 1f / Cell, 0, SpriteMeshType.FullRect) : null;
        }

        /// Shows a film from its first frame. One that does not loop stays on its last.
        void Play(string name, int count, bool loop)
        {
            if (!films.TryGetValue(name, out var film))
            {
                var sheet = Resources.Load<Texture2D>("Glass/" + name);
                if (!sheet) return;
                film = films[name] = new Film { frames = new Sprite[count], loop = loop };
                for (int i = 0; i < count; i++)
                    film.frames[i] = Sprite.Create(sheet, new Rect(i % PerRow * size.x, sheet.height - (i / PerRow + 1) * size.y, size.x, size.y),
                        new Vector2(0, 1), 1f / Cell, 0, SpriteMeshType.FullRect);
            }
            now = film; clock = 0f;
            screen.sprite = film.frames[0];
        }

        void Update()
        {
            if (now == null) return;
            clock += Time.deltaTime;
            int f = Mathf.FloorToInt(clock * FramesPerSecond), n = now.frames.Length;
            screen.sprite = now.frames[now.loop ? f % n : Mathf.Min(f, n - 1)];
        }

        void OnDestroy()
        {
            if (Here == this) Here = null;
            foreach (var film in films.Values) foreach (var s in film.frames) Destroy(s);
        }
    }
}
