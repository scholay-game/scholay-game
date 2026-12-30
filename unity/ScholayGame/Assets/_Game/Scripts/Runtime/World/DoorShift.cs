using UnityEngine;
using Side = ScholayGame.CampaignState.MazeSide;

namespace ScholayGame
{
    /// A maze door shutting or opening in front of the party (迷宫变化, planning 第一百五十五段). The chapter's own doors:
    ///   Sprites/door-c{N}-shut-{side|up|down}-00, -01, …   frame 00 is what stands over a door that will shut (第 1 章: a
    ///                                                      shutter box and its rails, the doorway open under it); the
    ///                                                      rest comes down; the last frame stays for the chapter
    ///   Sprites/door-c{N}-open-{side|up|down}-00, -01, …   frame 00 is the shut door in the wall where one will open
    ///                                                      (a fire door, its lamp out); the last frame, open, stays too
    /// Drawn at 20 px a unit (the grain of the rooms' door patches), point sampled, standing on their bottom edge's
    /// middle: a side or up door on the doorway's sill (a quarter unit under the wall's foot) at the doorway's middle, a
    /// down door on the painting's bottom edge. "side" is drawn for the right end; the left one is mirrored. A side door
    /// opened this way is the fire door alone: the room's own painted door, its lamp and frame are not laid (the wall
    /// stays plain under it). An up or down door has the room's own doorway patch under it from the start; a down door's
    /// flaps are part of the floor. Where a chapter has
    /// no frames a barrier wall flashes over the doorway (a stand-in for the checks, not for the lead's eyes).
    internal static class DoorShift
    {
        internal const float Seconds = .7f, FrameSeconds = 1f / 12f;

        // the chapters' own door sounds come with their art; until then a crate's
        internal static GameAudio.Cue ShutCue(int chapter) { var c = Own(chapter, GameAudio.Cue.DoorShutC1, GameAudio.Cue.DoorShutC2); return GameAudio.Has(c) ? c : GameAudio.Cue.CrateLand; }
        internal static GameAudio.Cue OpenCue(int chapter) { var c = Own(chapter, GameAudio.Cue.DoorOpenC1, GameAudio.Cue.DoorOpenC2); return GameAudio.Has(c) ? c : GameAudio.Cue.CrateOpen; }
        /// The chapter's doors have their own sounds in the build.
        internal static bool HasSound(int chapter) => GameAudio.Has(Own(chapter, GameAudio.Cue.DoorShutC1, GameAudio.Cue.DoorShutC2));

        /// How long the door on `side` takes to shut or open: its frames, or the stand-in.
        internal static float Length(int chapter, Side side, bool shut)
        {
            if (!HasArt(chapter, side, shut)) return Seconds;
            int n = 0;
            while (GameSprites.Get($"{Art(chapter, side, shut)}-{n:00}")) n++;
            return n * FrameSeconds;
        }

        /// `run` in `seconds` (at once when 0), unless the room is gone by then.
        internal static void After(Transform world, float seconds, System.Action run)
        {
            if (seconds <= 0f) { run(); return; }
            var go = new GameObject("MazeDoorLater");
            go.transform.SetParent(world, false);
            var l = go.AddComponent<DoorLater>();
            l.left = seconds; l.run = run;
        }

        static GameAudio.Cue Own(int chapter, GameAudio.Cue first, GameAudio.Cue second) =>
            chapter <= 1 ? first : (GameAudio.Cue)((int)second + (Mathf.Clamp(chapter, 2, 6) - 2) * 2);

        /// A down door's flaps lie on the floor round the stairs: over the floor's door patch and its light, under everyone's feet.
        internal const int FloorOrder = -32;

        /// The six special rooms are painted in their own colours, and a chapter's door would jump out of them: its
        /// frames are multiplied by a colour there (art, 12-22; the room's own doorway under an up or down door is not).
        internal static Color Tint(string room, int chapter) => (room, chapter) switch
        {
            ("fdb", 1) => new Color(.76f, .58f, .58f), ("fdb", 2) => new Color(.98f, .86f, .72f), ("fdb", 3) => new Color(1f, .46f, .39f),
            ("fdb", 4) => new Color(1f, .50f, .38f), ("fdb", 5) => new Color(1f, .60f, .57f), ("fdb", 6) => new Color(1f, .58f, .49f),
            ("fmd", 3) => new Color(1f, .62f, .51f), ("fmd", 4) => new Color(1f, .67f, .49f), ("fmd", 5) => new Color(.93f, .75f, .69f), ("fmd", 6) => new Color(.94f, .74f, .60f),
            ("fsk", 1) => new Color(.89f, .99f, .98f), ("fsk", 2) => new Color(.78f, 1f, .81f), ("fsk", 4) => new Color(1f, .73f, .54f),
            ("ftb", 2) => new Color(.90f, 1f, .67f), ("ftb", 3) => new Color(1f, .59f, .40f), ("ftb", 5) => new Color(1f, .76f, .58f),
            ("ftr", 6) => new Color(1f, .98f, .96f),
            ("ftu", 4) => new Color(.92f, .91f, .87f),
            _ => Color.white,
        };

        /// A chapter's door in any other room takes that room's colour as the painted doors beside it have it (总台 12-22:
        /// 关着的门和开着的门一样吃房间的调色): the hue of the room's measured ground, part of it, a little under full
        /// brightness. A room whose ground was not measured leaves the door as drawn.
        internal static float RoomChroma = .35f, RoomLevel = .86f;
        internal static Color Tint(string room, int chapter, Color ground)
        {
            var listed = Tint(room, chapter);
            if (listed != Color.white || ground.maxColorComponent <= 0f) return listed;
            var c = ActorLighting.Tint(ground, RoomChroma, RoomLevel);
            float top = Mathf.Max(1f, c.maxColorComponent);   // a sprite's colour cannot brighten it
            return new Color(c.r / top, c.g / top, c.b / top, 1f);
        }

        static string Piece(Side side) => side == Side.Up ? "up" : side == Side.Down ? "down" : "side";
        /// The room shown may have doors of its own (the back kitchen, c2b); the others share the chapter's.
        static string Art(int chapter, Side side, bool shut)
        {
            string rest = $"-{(shut ? "shut" : "open")}-{Piece(side)}", own = "door-" + LevelDirector.SideDoorRoom + rest;
            return GameSprites.Get(own + "-00") ? own : $"door-c{Mathf.Clamp(chapter, 1, 6)}{rest}";
        }

        internal static bool HasArt(int chapter, Side side, bool shut) =>
            !SideWay.Painted(LevelDirector.SideDoorRoom, side) && GameSprites.Get(Art(chapter, side, shut) + "-00");   // a room's end painted anew has its own shut door (DoorPaint.LayShut)

        /// The painted things under `root` go from `from` to `to` of their own opacity over Seconds (`thenGone`: and are
        /// destroyed). Light layers are left to their own fade (DoorMarker).
        internal static void Fade(GameObject root, float from, float to, bool thenGone, float after = 0f)
        {
            if (!root) return;
            var f = root.AddComponent<DoorFade>();
            f.from = from; f.to = to; f.gone = thenGone; f.wait = after;
            f.Begin();
        }

        /// The door on `side` shuts or opens `after` seconds from now (its first frame stands till then): the chapter's
        /// frames (returned: they stay), or the stand-in (null).
        internal static Transform Play(Transform world, int chapter, Side side, bool shut, float after = 0f)
        {
            if (HasArt(chapter, side, shut)) return Frames(world, chapter, side, shut, playing: true, last: false, after);
            if (SideWay.Painted(LevelDirector.SideDoorRoom, side)) return null;   // the painted door itself is seen to shut or open
            if (after > 0f) { After(world, after, () => Play(world, chapter, side, shut)); return null; }
            var spot = LevelDirector.MazeDoorSpot(side);
            float lo = DepthBody.MinDepth, hi = DepthBody.MaxDepth;
            float half = side is Side.Left or Side.Right ? 1f : 1.4f;
            var veil = side == Side.Down
                ? BarrierWall.Box(world, "MazeDoorShift-" + side, spot.x - half, spot.x + half, lo, lo + .5f, false, true, true, true, Color.clear)
                : BarrierWall.Box(world, "MazeDoorShift-" + side, spot.x - half, spot.x + half, hi - .7f, hi, true, false, true, true, Color.clear);
            if (!veil) return null;
            var v = veil.gameObject.AddComponent<DoorVeil>();
            v.veil = veil;
            v.tint = shut ? new Color(.95f, .32f, .22f, .9f) : new Color(.5f, .95f, .85f, .9f);
            return null;
        }

        /// A door standing: `last` its last frame (shut or opened before, in a room shown again), else its frame 00 (it
        /// will shut or open when this room's trigger is used). Null without art.
        internal static Transform Lay(Transform world, int chapter, Side side, bool shut, bool last) =>
            HasArt(chapter, side, shut) ? Frames(world, chapter, side, shut, playing: false, last) : null;

        static Transform Frames(Transform world, int chapter, Side side, bool shut, bool playing, bool last, float after = 0f)
        {
            var go = new GameObject("MazeDoorShift-" + side + (shut ? "-shut" : "-open"));
            go.transform.SetParent(world, false);
            var sr = go.AddComponent<SpriteRenderer>();
            var spot = LevelDirector.MazeDoorSpot(side);
            bool down = side == Side.Down;
            go.transform.position = new Vector3(spot.x, down ? PaintedRoom.RoomBottom : PaintedRoom.RoomTop - 7.25f, -.12f);
            sr.sortingOrder = down ? FloorOrder : DepthBody.Order(DepthBody.MaxDepth) - 4;
            sr.flipX = side == Side.Left;
            var f = go.AddComponent<DoorFrames>();
            f.sr = sr; f.art = Art(chapter, side, shut);
            var first = GameSprites.Get(f.art + "-00");
            if (first && first.rect.width > (down ? 280f : 80f)) f.perUnit = 100f / 3f;   // cut in blocks of 3, as the rooms are
            f.wait = after;
            f.Begin(playing, last);
            return go.transform;
        }
    }

    sealed class DoorLater : MonoBehaviour
    {
        internal float left;
        internal System.Action run;
        void Update()
        {
            if ((left -= Time.unscaledDeltaTime) > 0f) return;
            run?.Invoke();
            Destroy(gameObject);
        }
    }

    sealed class DoorFade : MonoBehaviour
    {
        internal float from, to, wait;
        internal bool gone;
        SpriteRenderer[] paint;
        float[] own;
        float t;

        internal void Begin()
        {
            var all = GetComponentsInChildren<SpriteRenderer>(true);
            paint = System.Array.FindAll(all, sr => sr.name != "light");
            own = new float[paint.Length];
            for (int i = 0; i < paint.Length; i++) own[i] = paint[i].color.a;
            Set(from);
        }

        void Set(float k)
        {
            for (int i = 0; i < paint.Length; i++)
            {
                if (!paint[i]) continue;
                var c = paint[i].color; c.a = own[i] * k; paint[i].color = c;
            }
        }

        void Update()
        {
            if (wait > 0f) { wait -= Time.unscaledDeltaTime; return; }
            t += Time.unscaledDeltaTime / DoorShift.Seconds;
            Set(Mathf.Lerp(from, to, Mathf.SmoothStep(0, 1, t)));
            if (t < 1) return;
            if (gone) Destroy(gameObject); else Destroy(this);
        }
    }

    /// The stand-in: a barrier wall over the doorway, up at once, held, then gone.
    sealed class DoorVeil : MonoBehaviour
    {
        internal SpriteRenderer veil;
        internal Color tint;
        float t;
        bool fading;

        void Start() => BarrierWall.Tint(veil, tint);

        void Update()
        {
            t += Time.unscaledDeltaTime;
            if (!fading && t >= DoorShift.Seconds + .5f) { fading = true; BarrierWall.Tint(veil, Color.clear); }
            if (t >= DoorShift.Seconds + 1.1f) Destroy(gameObject);
        }
    }

    /// The chapter's own door, frame by frame.
    sealed class DoorFrames : MonoBehaviour
    {
        internal SpriteRenderer sr;
        internal string art;
        internal float wait, perUnit = 20f;
        int count;
        float t;
        bool playing;

        internal void Begin(bool play, bool last)
        {
            while (GameSprites.Get($"{art}-{count:00}")) count++;
            playing = play;
            Show(play || !last ? 0 : count - 1);
        }

        void Show(int i)
        {
            var sp = GameSprites.Get($"{art}-{Mathf.Clamp(i, 0, count - 1):00}");
            if (!sp) return;
            sr.sprite = sp;
            // 20 px a unit (or 33.3), whatever the import says, point sampled, standing on the middle of its bottom edge
            if (sp.texture.filterMode != FilterMode.Point) sp.texture.filterMode = FilterMode.Point;
            float k = sp.rect.width / perUnit / sp.bounds.size.x;
            transform.localScale = new Vector3(k, k, 1f);
            var b = sp.bounds;
            offset = new Vector3(-b.center.x * k * (sr.flipX ? -1f : 1f), -b.min.y * k, 0f);
            if (!placed) { placed = true; anchor = transform.position; }
            transform.position = anchor + offset;
        }
        Vector3 anchor, offset;
        bool placed;

        /// Open a crack and fall shut again: from the frame at `from` of the clip to the one at `to` (shares of its
        /// length), `hold` seconds there, then back twice as fast. The seconds until it stands ajar.
        internal float Crack(float from, float to, float hold)
        {
            if (count < 2 || playing) return 0f;
            crackFrom = Mathf.Clamp(Mathf.RoundToInt((count - 1) * from), 0, count - 2);
            crackTo = Mathf.Clamp(Mathf.RoundToInt((count - 1) * to), crackFrom + 1, count - 1);
            crackHold = hold; crackT = 0f;
            return (crackTo - crackFrom) * DoorShift.FrameSeconds;
        }
        int crackFrom, crackTo;
        float crackHold, crackT = -1f;

        void Update()
        {
            if (crackT >= 0f && !playing)
            {
                crackT += Time.unscaledDeltaTime;
                float up = (crackTo - crackFrom) * DoorShift.FrameSeconds, back = crackT - up - crackHold;
                if (back < 0f) Show(Mathf.Min(crackTo, crackFrom + Mathf.FloorToInt(crackT / DoorShift.FrameSeconds) + 1));
                else
                {
                    int at = crackTo - 1 - Mathf.FloorToInt(back / (DoorShift.FrameSeconds * .5f));
                    if (at <= crackFrom) { Show(0); crackT = -1f; } else Show(at);
                }
                return;
            }
            if (!playing) return;
            if (wait > 0f) { wait -= Time.unscaledDeltaTime; return; }
            t += Time.unscaledDeltaTime;
            int i = Mathf.FloorToInt(t / DoorShift.FrameSeconds);
            if (i < count) { Show(i); return; }
            playing = false;
            Show(count - 1);
        }
    }
}
