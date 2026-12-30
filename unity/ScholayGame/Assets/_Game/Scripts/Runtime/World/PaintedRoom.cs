using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Builds a room from painted SceneArt (replaces LevelDirector's procedural placeholder room).
    /// Layer order: backdrop (-40) < overlays (-30) < door mat (-19) < shadows (-10) < props/actors (depth sorted ~400..1000)
    /// < foreground (2500) < HUD canvas (5000).
    /// A perspective floor fills the space between the wall and the bottom of the screen (RoomBottom): no dark front lip,
    /// the floor runs on under the bottom edge in front of depth 0. Rooms with the original shallow floor extend its last
    /// tile rows down to RoomBottom; the painted lip below their floor is not drawn.
    public static class PaintedRoom
    {
        /// World y of the bottom and top of a deepened room: the camera never looks past them (LevelDirector.CameraY).
        public static float RoomTop => RoomSpace.Top;
        public static float RoomBottom => RoomSpace.Bottom;
        public const float WallBaseY = -1.6f;    // row 700 in the 1080 px painted backdrops
        const int FallbackPeriod = 125;   // two 60/65 px tile rows: the most common repeat in the painted floors
        public struct Result
        {
            public Transform parallax;      // LevelDirector drives this one (nothing painted on it yet)
            public SpriteRenderer doorLamp; // red while locked, LevelDirector tints it on OpenExit
        }

        public static Result Build(SceneArt art, Transform world, float exitX)
        {
            var r = new Result();
            ParallaxPiece.Scenery.Clear();   // the playtest re-enters play mode without a domain reload
            r.parallax = new GameObject("Parallax").transform;
            r.parallax.SetParent(world);

            var cuts = world.gameObject.AddComponent<RuntimeSprites>();
            if (art.space.width > 0f) { PaintedPlace.Build(art, world, cuts); return r; }
            int period = art.floorPeriod > 0 ? art.floorPeriod : FallbackPeriod;
            bool hasFloor = art.perspectiveFloor != null || art.floorTile != null;
            foreach (var p in art.backdrop)
                PlaceDeepened(world, "Backdrop", p.sprite, p.x, p.y, 0f, -40, period, cuts, hasFloor);
            GlassWindow.Open(world, art.name);
            foreach (var p in art.overlays)
                PlaceDeepened(world, "Overlay", p.sprite, p.x, p.y, 0.5f, -30, period, cuts, hasFloor);

            if (art.floorTile)
            {   // tiled floor drawn with the actors' depth rule (DepthBody.ScreenY / Scale), so sizes always agree
                var probe = world.GetComponentInChildren<SpriteRenderer>();
                PerspectiveFloor.Build(world, art.floorTile, probe ? probe.sharedMaterial : null, LevelDirector.RoomMinX,
                                       LevelDirector.RoomMaxX, WallBaseY, -35, art.floorTilePhase);
            }
            else if (hasFloor)
            {
                // painted down to RoomBottom (620 rows), or, for an older painting, to depth 0 only (510 rows)
                var size = art.perspectiveFloor.bounds.size;
                float bottom = size.y > WallBaseY - DepthBody.FloorY + 0.5f ? RoomBottom : DepthBody.FloorY;
                var floor = Place(world, "Perspective Floor", art.perspectiveFloor,
                    new Vector3(LevelDirector.RoomMinX, bottom, 0), -35);
                floor.transform.localScale = new Vector3((LevelDirector.RoomMaxX - LevelDirector.RoomMinX) / size.x,
                    // cut in blocks of 3 it begins a row higher (699), under the wall's last block: not squeezed
                    Mathf.Abs(size.y - (WallBaseY - bottom)) < .02f ? 1f : (WallBaseY - bottom) / size.y, 1f);
                PerspectiveFloor.SeamShade(world, floor.sharedMaterial, LevelDirector.RoomMinX, LevelDirector.RoomMaxX, WallBaseY, -34);
            }

            var props = new GameObject("Props").transform;
            props.SetParent(world);
            foreach (var p in art.props)
            {
                var sr = Place(props, p.sprite ? p.sprite.name : "Prop", p.sprite, Vector3.zero, 0);
                var body = sr.gameObject.AddComponent<DepthBody>();
                body.x = p.x; body.depth = p.depth + (DepthBody.MaxDepth - DepthBody.ArtDepth);   // still against the back wall
                ParallaxPiece.Scenery.Add(body);
                body.Sync();
                sr.sortingOrder = body.SortingOrder - 3;   // an actor standing at the same depth draws in front
                if (p.sprite)
                {   // contact shadow, same look as the actors' floor shadows
                    var shadow = WorldUtil.Shadow(sr.transform, p.sprite.bounds.size.x * 0.95f, furniture: true);
                    shadow.position = body.GroundPoint + Vector3.up * 0.02f;
                }
            }

            FloorDressing.Build(art, world, exitX);

            var fore = new GameObject("Foreground").transform;
            fore.SetParent(world);
            foreach (var (p, x, mirrored) in ForegroundSpots(art.foreground, art.foregroundFill))
            {   // they stand on the room's new front edge and come into view as the camera follows a hero to the front;
                // "top" pieces hang from the top of the screen
                bool top = p.anchor == "top";
                var sr = Place(fore, "Fore", p.sprite, new Vector3(x, top ? RoomTop + p.y : RoomBottom + p.y, 0), 2500);
                sr.flipX = mirrored;
                var f = sr.gameObject.AddComponent<ParallaxPiece>();
                f.anchorX = x; f.factor = p.parallax; f.anchorY = RoomBottom + (top ? 0f : p.y);
                f.hangsFromTop = top; f.topLift = top ? p.y : 0f;
            }

            // exit: the door itself is painted; the lamp above it is live
            r.doorLamp = WorldUtil.Rect(world, "DoorLamp", new Vector3(art.doorLamp.x, art.doorLamp.y, 0), new Vector2(0.3f, 0.3f),
                                        new Color32(0xF0, 0x4A, 0x3C, 0xFF), -29, SpriteFactory.Kind.Circle);
            if (SetLamp(r.doorLamp, false)) r.doorLamp.gameObject.AddComponent<ExitLamp>();
            SceneAmbience.Build(art, world, r.doorLamp);
            return r;
        }

        const float LampWidth = 0.42f;
        static readonly Color LampLocked = new Color32(0xF0, 0x4A, 0x3C, 0xFF), LampOpen = new Color32(0x7F, 0xE0, 0xC8, 0xFF);

        /// The exit lamp: the painted bulb (Sprites/exit-lamp-locked / -open) swaps with the state. False when the art is
        /// missing: then the old dot stays and is tinted as before.
        internal static bool SetLamp(SpriteRenderer lamp, bool open)
        {
            if (!lamp || !GameSprites.Use(lamp, open ? "exit-lamp-open" : "exit-lamp-locked", LampWidth)) return false;
            lamp.color = Color.white;
            return true;
        }

        internal static Color LampTone(SpriteRenderer lamp) =>
            lamp && lamp.sprite && lamp.sprite.name.StartsWith("exit-lamp-", System.StringComparison.Ordinal)
                ? (lamp.sprite.name.EndsWith("open", System.StringComparison.Ordinal) ? LampOpen : LampLocked)
                : lamp ? lamp.color : LampLocked;

        /// The painted foreground pieces plus mirrored repeats of them in the wide empty stretches between, so the front of
        /// the floor is dressed the whole way along (each room paints four).
        static IEnumerable<(SceneArt.Piece piece, float x, bool mirrored)> ForegroundSpots(SceneArt.Piece[] pieces, bool fill)
        {
            const float MinGap = 10f, Left = -9.6f, Right = 38.4f;
            var painted = new List<SceneArt.Piece>();
            foreach (var p in pieces) if (p.sprite) painted.Add(p);
            var spots = new List<(SceneArt.Piece piece, float x, bool mirrored)>();
            foreach (var p in painted) spots.Add((p, p.x, false));
            if (painted.Count == 0 || !fill) return spots;
            var xs = new List<float> { Left, Right };
            foreach (var p in painted) xs.Add(p.x);
            xs.Sort();
            int next = 0;
            for (int i = 0; i + 1 < xs.Count; i++)
            {
                float gap = xs[i + 1] - xs[i];
                // a gap at the room's end needs to be wider: a piece hard against the side wall is rarely on screen
                bool end = i == 0 || i + 2 == xs.Count;
                if (gap < (end ? MinGap * 1.5f : MinGap)) continue;
                spots.Add((painted[next++ % painted.Count], (xs[i] + xs[i + 1]) / 2f, true));
            }
            return spots;
        }

        /// Places one backdrop / overlay, deepening the painted floor where the piece reaches its front edge (see the class).
        static void PlaceDeepened(Transform parent, string name, Sprite sprite, float x, float y, float pivotX, int order, int period,
                                  RuntimeSprites cuts, bool hasFloor)
        {
            int extra = Mathf.RoundToInt(DepthBody.ExtraFloor * GameConst.PPU);
            if (!sprite || extra <= 0) { Place(parent, name, sprite, new Vector3(x, y, 0), order); return; }
            var rect = sprite.rect;
            float grain = RuntimeSprites.Grain(sprite);
            int w = Mathf.RoundToInt(rect.width * grain), h = Mathf.RoundToInt(rect.height * grain);   // in screen pixels, as everything below
            int front = Mathf.RoundToInt((DepthBody.ArtFloorY - y) * GameConst.PPU);   // the piece's rows below the floor's front edge
            float edge = hasFloor ? WallBaseY : DepthBody.ArtFloorY;
            int upperCut = hasFloor ? Mathf.RoundToInt((edge - y) * GameConst.PPU) : front;
            if (hasFloor && upperCut > 0 && grain > 1f)   // whole blocks: the wall's last one reaches a little under the floor, which is drawn over it
            {
                upperCut -= upperCut % Mathf.RoundToInt(grain);
                edge = y + upperCut / GameConst.PPU;
            }
            if (upperCut < 0) { Place(parent, name, sprite, new Vector3(x, y, 0), order); return; }           // all above the floor
            if (front >= h) return;   // all in the lip: the floor runs on there instead
            float left = x - pivotX * w / GameConst.PPU;
            if (upperCut < h) PlaceCut(parent, name, cuts.Cut(sprite, upperCut, h - upperCut), left, edge, order);
            if (!hasFloor)
            {
                int strip = Mathf.Min(period, h - front);
                int down = extra + front;   // to RoomBottom: the extra depth plus where the lip was
                for (int done = 0, n = 0; done < down; n++)
                {
                    int take = Mathf.Min(strip, down - done);
                    PlaceCut(parent, name + " floor " + n, cuts.Cut(sprite, front + strip - take, take), left, edge - (done + take) / GameConst.PPU, order);
                    done += take;
                }
            }
            // below the edge (the dark lip, the camp's near ground) is not drawn: the floor runs to the bottom of the screen
        }

        static void PlaceCut(Transform parent, string name, Sprite cut, float left, float bottom, int order) =>
            Place(parent, name, cut, new Vector3(left, bottom, 0), order);

        static SpriteRenderer Place(Transform parent, string name, Sprite sprite, Vector3 pos, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.position = pos;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }
    }

    /// Sprites cut out of a room's painted textures at runtime (PaintedRoom.PlaceDeepened); freed with the room.
    public class RuntimeSprites : MonoBehaviour
    {
        readonly List<Sprite> made = new List<Sprite>();

        /// How many screen pixels (GameConst.PPU to a unit) one pixel of the picture covers. The rooms are painted in
        /// blocks of 5 (or 3) screen pixels: a painting may be stored block for block (20 pixels a unit, grain 5) or with every
        /// block spelled out (100 pixels a unit, grain 1). Rows and rectangles below are always counted in screen pixels,
        /// so a room's data does not change when its picture is stored smaller.
        internal static float Grain(Sprite picture)
        {
            float grain = GameConst.PPU / picture.pixelsPerUnit, whole = Mathf.Round(grain);
            return Mathf.Abs(grain - whole) < .001f ? whole : grain;   // 100 / 33.33… is 3: a rectangle a hair too large is refused
        }

        /// `rows` screen-pixel rows of the sprite starting `from` rows above its bottom, as a sprite standing on its bottom-left corner.
        public Sprite Cut(Sprite source, int from, int rows)
        {
            var r = source.rect;
            float grain = Grain(source);
            var cut = Sprite.Create(source.texture, new Rect(r.x, r.y + from / grain, r.width, rows / grain), Vector2.zero, source.pixelsPerUnit, 0,
                                    SpriteMeshType.FullRect);
            cut.name = source.name + "-" + from;
            made.Add(cut);
            return cut;
        }

        /// The rectangle `r` (screen pixels from the picture's bottom left corner) as a sprite standing on its bottom-left corner.
        public Sprite Cut(Sprite source, Rect r)
        {
            float grain = Grain(source);
            var cut = Sprite.Create(source.texture, new Rect(r.x / grain, r.y / grain, r.width / grain, r.height / grain), Vector2.zero,
                                    source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            made.Add(cut);
            return cut;
        }

        void OnDestroy() { foreach (var s in made) if (s) Destroy(s); }
    }

    /// Foreground piece that slides faster than the camera (factor > 1) or slower (factor < 1).
    /// It sits exactly at anchorX when the camera is centred on anchorX, and at anchorY while the camera is at its lowest
    /// (looking at the front of the floor); as the camera rises it sinks a little faster, like something closer.
    /// Runs after the camera follow. Fades out while an actor stands behind it, so it never hides the fight.
    [DefaultExecutionOrder(100)]
    public class ParallaxPiece : MonoBehaviour
    {
        public const float HiddenAlpha = 0.35f;
        /// Depth bodies that are scenery (props), not actors: they never make a foreground piece fade.
        public static readonly HashSet<DepthBody> Scenery = new HashSet<DepthBody>();

        public float anchorX, factor = 1f;
        public float anchorY = float.NaN;   // NaN: keep the y it was placed at
        public bool hangsFromTop;           // pinned to the top of the screen instead of standing on anchorY
        public float topLift;               // a hanging piece's top this far above the screen's top
        Camera cam;
        SpriteRenderer sr;

        void Awake() => sr = GetComponent<SpriteRenderer>();

        void LateUpdate()
        {
            if (!cam) { cam = Camera.main; if (!cam) return; }
            var c = cam.transform.position;
            var p = transform.position;
            float y = p.y;
            if (hangsFromTop)
                y = c.y + cam.orthographicSize + topLift;
            else if (!float.IsNaN(anchorY))
            {
                float lowest = PaintedRoom.RoomBottom + cam.orthographicSize;
                y = anchorY - Mathf.Max(0f, c.y - lowest) * (factor - 1f);
            }
            transform.position = new Vector3(anchorX + (anchorX - c.x) * (factor - 1f), y, p.z);
            if (!sr || !sr.sprite) return;

            var box = sr.bounds;
            box.Expand(new Vector3(0.6f, 0.6f, 10f));   // start fading a little before the actor touches it
            bool covering = false;
            foreach (var b in DepthBody.All)
            {
                if (Scenery.Contains(b)) continue;
                var gp = b.GroundPoint;
                var mid = gp + Vector3.up * (b.height + 0.8f);   // roughly the actor's chest
                if (box.Contains(new Vector3(gp.x, gp.y + b.height, box.center.z)) || box.Contains(new Vector3(mid.x, mid.y, box.center.z)))
                { covering = true; break; }
            }
            var col = sr.color;
            col.a = Mathf.MoveTowards(col.a, covering ? HiddenAlpha : 1f, Time.unscaledDeltaTime * 4f);
            sr.color = col;
        }
    }

    /// The rest of the game opens the exit by tinting its lamp mint (LevelDirector, the maze); the painted lamp turns that
    /// tint into its open picture and stays untinted.
    internal sealed class ExitLamp : MonoBehaviour
    {
        SpriteRenderer sr;
        void Awake() => sr = GetComponent<SpriteRenderer>();
        void LateUpdate()
        {
            if (!sr) return;
            var c = sr.color;
            if (c.r > .99f && c.g > .99f && c.b > .99f) return;   // untinted (alpha may fade)
            PaintedRoom.SetLamp(sr, c.g > c.r);
        }
    }
}
