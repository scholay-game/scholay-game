using System.Collections.Generic;
using UnityEngine;
using Side = ScholayGame.CampaignState.MazeSide;

namespace ScholayGame
{
    /// 第 3 章挑战房涨水 (主创 12-22 picked 「漫地」): the water comes in from the bottom of the picture, its foam creeps over the
    /// floor to the old tide mark at the foot of the wall, and that is the par time gone. Only draws, on this machine:
    /// MazeFlood keeps the clock (host, guest and single player alike) and this follows it by itself. The pictures are scripts/maze_flood_art.py's.
    ///
    /// Orders: over the painted floor and its light (-35 to -29), under the room's spill (-24), the floor decals (-18, attack
    /// warnings) and every shadow, so none of those is dimmed by it. The mark lies on the wall and its foot (-34), behind what stands before them.
    internal sealed class FloodWater : MonoBehaviour
    {
        const int Frames = 8, SurfaceOrder = -26, EdgeOrder = -25, MarkOrder = -34;
        const float Cell = .05f, FrameSeconds = .16f, StepSeconds = .28f;
        // rows of the room painting (100 a unit): where the front starts, where it touches the mark, where the picture starts
        const int StartRow = 1330, LineRow = 612, SurfaceRow = 590, MarkRow = 575;

        SpriteRenderer surface, edge;
        SpriteMask mask;
        readonly Dictionary<DepthBody, Wake> wakes = new();
        readonly List<DepthBody> gone = new();
        float level, target, drift, clock, drainT = -1f, drainSeconds, drainFrom;
        Side? drainTo;

        static FloodWater here;
        string cell;   // the flooding room this was laid in; null: laid by hand (films), nothing followed

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            var go = new GameObject("Flood follower") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            go.AddComponent<Follower>();
        }

        /// Lays the water when the room says it floods, takes it up when the party is elsewhere.
        sealed class Follower : MonoBehaviour
        {
            LevelDirector level;

            void Update()
            {
                if (MazeFlood.Here && !level) level = FindFirstObjectByType<LevelDirector>();
                bool flooding = MazeFlood.Here && level;
                if (here && here.cell != null && (!flooding || here.cell != MazeFlood.Cell)) { Destroy(here.gameObject); here = null; }
                if (!flooding) return;
                if (!here)
                {
                    here = Build(level.transform);
                    here.cell = MazeFlood.Cell;
                    here.Level(MazeFlood.Progress, true);
                }
                if (MazeFlood.Now == MazeFlood.Phase.Rising)
                {
                    if (here.drainT >= 0f) { here.drainT = -1f; here.drainTo = null; }   // it floods again (dev)
                    here.Level(MazeFlood.Progress);
                }
                else if (MazeFlood.Now == MazeFlood.Phase.Drained)
                    here.Drain(MazeFlood.DoorSide is int d and >= 0 ? Sides[d] : null, MazeFlood.DrainSeconds);
                else here.Drain(null);
            }
        }

        static readonly Side?[] Sides = { Side.Up, Side.Right, Side.Down, Side.Left };

        sealed class Wake { internal SpriteRenderer ring; internal Vector2 last; internal float walked; internal bool wades; }

        /// The room's old tide mark, dry floor. Lay it when the challenge room is built (it says: this room floods).
        internal static FloodWater Build(Transform world)
        {
            var w = new GameObject("Flood").AddComponent<FloodWater>();
            w.transform.SetParent(world, false);
            var tide = w.Layer("Tide mark", MarkOrder);
            tide.sprite = GameSprites.Get("flood-mark");
            Lay(tide.transform, tide.sprite, 0, MarkRow);
            w.surface = w.Layer("Water", SurfaceOrder);
            w.surface.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            w.edge = w.Layer("Foam", EdgeOrder);
            w.mask = new GameObject("Front").AddComponent<SpriteMask>();
            w.mask.transform.SetParent(w.transform, false);
            w.mask.isCustomRangeActive = true;
            w.mask.frontSortingOrder = SurfaceOrder; w.mask.backSortingOrder = SurfaceOrder - 1;
            w.Draw();
            return w;
        }

        SpriteRenderer Layer(string name, int order)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sortingOrder = order;
            return sr;
        }

        /// 0 dry, 1 at the line. `now`: at once (a guest coming in), else it follows smoothly.
        internal void Level(float k, bool now = false)
        {
            if (drainT >= 0f) return;
            target = Mathf.Clamp01(k);
            if (now) level = target;
        }

        /// The room is over: the water runs out through the door that opened (`to`), or, too late, just sinks away (null).
        internal void Drain(Side? to, float seconds = 0f)
        {
            if (drainT >= 0f) return;
            drainTo = to; drainSeconds = seconds > 0f ? seconds : to == null ? 4f : 2f; drainT = 0f; drainFrom = level;
        }

        internal bool Dry => drainT >= drainSeconds && drainSeconds > 0f;

        /// Puts the top left corner of a picture (a cell a pixel) at a pixel of the room painting.
        static void Lay(Transform at, Sprite sprite, float px, float row)
        {
            if (!sprite) return;
            var b = sprite.bounds;
            float k = Cell * sprite.rect.width / b.size.x;
            at.localScale = new Vector3(k, k, 1f);
            at.position = new Vector3(LevelDirector.RoomMinX + px / 100f - b.min.x * k, PaintedRoom.RoomTop - row / 100f - b.max.y * k, 0f);
        }

        static float Row(float level) => Mathf.Lerp(StartRow, LineRow, level);

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            clock += dt; drift += dt;
            if (drainT >= 0f)
            {
                drainT += dt;
                float u = Mathf.Clamp01(drainT / drainSeconds);
                level = drainTo is Side.Up or Side.Left or Side.Right ? drainFrom : Mathf.Lerp(drainFrom, 0f, u * u * (3f - 2f * u));
            }
            else level = Mathf.MoveTowards(level, target, dt * Mathf.Max(.05f, Mathf.Abs(target - level) * 2f));
            Draw();
            Feet(dt);
        }

        void Draw()
        {
            bool wet = level > .001f && !Dry;
            surface.enabled = edge.enabled = mask.enabled = wet;
            if (!wet) return;
            string n = (Mathf.FloorToInt(clock / FrameSeconds) % Frames).ToString("00");
            surface.sprite = GameSprites.Get("flood-surface-" + n);
            edge.sprite = GameSprites.Get("flood-edge-" + n);
            mask.sprite = GameSprites.Get("flood-mask-" + n);
            // running out. Up: the near water goes first and draws up to the door in the wall; a side door: the far end
            // goes first; the door below, or none: the front falls back the way it came
            float u = drainT < 0f ? 0f : Mathf.Clamp01(drainT / drainSeconds);
            float go = u * u * (3f - 2f * u);
            float dx = drainTo == Side.Left ? -go * 5400f : drainTo == Side.Right ? go * 5400f : 0f;
            bool up = u > 0f && drainTo == Side.Up;
            if (up) mask.sprite = GameSprites.Get("flood-out-" + n);
            float thin = up ? 1f - Mathf.Clamp01((u - .75f) / .25f) : 1f;
            surface.color = edge.color = new Color(1f, 1f, 1f, thin);
            // the front is wider than the room and wanders sideways, so the same tongues do not march in step up the floor
            float side = Mathf.Round((-600f + 290f * Mathf.Sin(drift * .045f)) / 5f) * 5f;
            float row = Mathf.Round(Row(level) / 5f) * 5f;
            Lay(surface.transform, surface.sprite, Mathf.Round(dx * .12f / 5f) * 5f, SurfaceRow);
            Lay(edge.transform, edge.sprite, side + dx, row);
            Lay(mask.transform, mask.sprite, side + dx, row);
            if (!up) return;
            float k = mask.transform.localScale.y * Mathf.Max(.06f, 1f - go);
            mask.transform.localScale = new Vector3(mask.transform.localScale.x, k, 1f);
            var at = mask.transform.position;
            mask.transform.position = new Vector3(at.x, PaintedRoom.RoomTop - row / 100f - mask.sprite.bounds.max.y * k, at.z);
        }

        /// Whoever stands in it has rings round the feet, and kicks up a little water with each step. The rings lie just
        /// behind the body, so the feet stay in sight.
        void Feet(float dt)
        {
            float front = PaintedRoom.RoomTop - (Row(level) + 70f) / 100f;
            bool wet = surface.enabled && (drainT < 0f || drainT < drainSeconds * .35f || drainTo is null or Side.Down);
            foreach (var body in DepthBody.All)
            {
                if (!body) continue;
                if (!wakes.TryGetValue(body, out var w))
                    wakes[body] = w = new Wake { wades = body.shadow && (body.GetComponent<PlayerController>() || body.GetComponent<Enemy>() || body.GetComponentInChildren<LayeredCharacterView>()), last = new Vector2(body.x, body.depth) };
                if (!w.wades) continue;
                var here = new Vector2(body.x, body.depth);
                float moved = Vector2.Distance(here, w.last); w.last = here;
                bool stands = wet && body.height < .08f && DepthBody.ScreenY(body.depth) < front;
                if (!stands) { if (w.ring) w.ring.enabled = false; w.walked = 0f; continue; }
                float size = DepthBody.Scale(body.depth) * (body.shadow ? Mathf.Clamp(body.shadow.lossyScale.x / Mathf.Max(.01f, Mathf.Abs(body.transform.lossyScale.x)), .8f, 1.6f) : 1f);
                if (!w.ring) w.ring = Layer("Ripple", 0);
                w.ring.enabled = true;
                w.ring.sortingOrder = body.SortingOrder - 6;
                Put(w.ring, "flood-ripple-" + (Mathf.FloorToInt((clock + body.GetInstanceID() % 7 * .1f) / .12f) % Frames & 7).ToString("00"), body.GroundPoint, 1.38f * size, .5f);
                w.walked = moved > .0005f && moved < 1f ? w.walked + dt : StepSeconds * .6f;
                if (w.walked < StepSeconds || moved <= .0005f) continue;
                w.walked = 0f;
                var s = Layer("Step", body.SortingOrder - 6).gameObject.AddComponent<Splash>();
                s.at = body.GroundPoint; s.width = 1.2f * size;
            }
            gone.Clear();
            foreach (var pair in wakes) if (!pair.Key) { if (pair.Value.ring) Destroy(pair.Value.ring.gameObject); gone.Add(pair.Key); }
            foreach (var body in gone) wakes.Remove(body);
        }

        /// A picture `width` units wide with the row `foot` (0 top, 1 bottom) of it on a point of the floor.
        static void Put(SpriteRenderer sr, string art, Vector3 at, float width, float foot)
        {
            sr.sprite = GameSprites.Get(art);
            if (!sr.sprite) return;
            var b = sr.sprite.bounds;
            float k = width / b.size.x;
            sr.transform.localScale = new Vector3(k, k, 1f);
            sr.transform.position = new Vector3(at.x - b.center.x * k, at.y - Mathf.Lerp(b.max.y, b.min.y, foot) * k, at.z);
        }

        sealed class Splash : MonoBehaviour
        {
            internal Vector3 at;
            internal float width;
            float t;
            SpriteRenderer sr;
            void Awake() => sr = GetComponent<SpriteRenderer>();
            void LateUpdate()
            {
                int f = Mathf.FloorToInt(t / .06f);
                if (f > 5) { Destroy(gameObject); return; }
                Put(sr, "flood-splash-" + f.ToString("00"), at, width, .77f);
                t += Time.deltaTime;
            }
        }
    }
}
