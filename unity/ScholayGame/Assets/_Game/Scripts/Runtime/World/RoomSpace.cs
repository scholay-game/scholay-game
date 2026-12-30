using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// How large the room being played is. Every combat room has the standard size (48 wide, a floor 6 deep); the camp is one
    /// whole painting, four screens wide and 2.4 high (SceneArt.space), with its own walkable ground (WalkMap). Set whenever
    /// a room is built (LevelDirector.BuildRoom), before anyone is placed in it.
    public static class RoomSpace
    {
        public const float StandardMinX = -9.6f, StandardMaxX = 38.4f, StandardTop = 5.4f;

        public static float MinX { get; private set; } = StandardMinX;
        public static float MaxX { get; private set; } = StandardMaxX;
        public static float Top { get; private set; } = StandardTop;
        public static float Bottom { get; private set; } = StandardBottom;
        const float StandardBottom = -5.4f - DepthBody.ExtraFloor;

        /// The walkable ground of a painted place; null in a standard room, where the whole floor is free.
        public static WalkMap Walk { get; private set; }

        /// The sky is above the room being played (SceneArt.outdoor).
        public static bool Outdoor { get; private set; }

        public static void Use(SceneArt art)
        {
            Outdoor = art && art.outdoor;
            var s = art ? art.space : null;
            if (s == null || s.width <= 0f)
            {
                MinX = StandardMinX; MaxX = StandardMaxX; Top = StandardTop; Bottom = StandardBottom;
                Walk = null;
                DepthBody.UseFloor(DepthBody.StandardFloorY, DepthBody.StandardDepth);
            }
            else
            {
                MinX = StandardMinX; MaxX = MinX + s.width; Top = StandardTop; Bottom = Top - s.height;
                // as many depth units as the floor is high, at the standard screen step: a step in depth covers what it does elsewhere
                DepthBody.UseFloor(s.front, (s.back - s.front) / DepthBody.DepthToScreen);
                Walk = new WalkMap(art);
            }
            FloorDecal.SetRule();
            FloorDecal.SetLean(false, 0f);   // a tiled floor turns it on again (PerspectiveFloor)
        }
    }

    /// The painted place's free ground, cell by cell (SceneArt.walk), in x and world height.
    public sealed class WalkMap
    {
        const int Coarse = 2;   // path cells are 2 x 2 walk cells
        readonly bool[] free;
        readonly int w, h;
        readonly float cell, left, top;

        internal WalkMap(SceneArt art)
        {
            w = art.walkWidth; h = art.walkHeight; cell = art.space.width / Mathf.Max(1, w);
            left = RoomSpace.StandardMinX; top = RoomSpace.StandardTop;
            free = new bool[w * h];
            for (int i = 0; i < free.Length; i++) free[i] = (art.walk[i >> 3] >> (i & 7) & 1) != 0;
        }

        int Col(float x) => Mathf.FloorToInt((x - left) / cell);
        int Row(float depth) => Mathf.FloorToInt((top - DepthBody.ScreenY(depth)) / cell);
        bool At(int c, int r) => c >= 0 && r >= 0 && c < w && r < h && free[r * w + c];
        Vector2 Spot(int c, int r) => new(left + (c + .5f) * cell, DepthBody.DepthAt(top - (r + .5f) * cell));

        public bool Free(float x, float depth) => At(Col(x), Row(depth));

        /// Close a box of the ground (a gate that stands shut), in x and depth.
        internal void Close(float x0, float x1, float front, float back)
        {
            for (int r = Mathf.Max(0, Row(back)); r <= Mathf.Min(h - 1, Row(front)); r++)
                for (int c = Mathf.Max(0, Col(x0)); c <= Mathf.Min(w - 1, Col(x1)); c++) free[r * w + c] = false;
        }

        /// Walk from a to b: stops at what is in the way and slides along it.
        public Vector2 Slide(Vector2 a, Vector2 b)
        {
            var move = b - a;
            int steps = Mathf.Max(1, Mathf.CeilToInt(move.magnitude / (cell * .6f)));
            var step = move / steps;
            for (int i = 0; i < steps; i++)
            {
                if (Try(ref a, step)) continue;
                // along a slanting fence both axes alone are blocked: give way sideways
                float give = step.magnitude;
                if (Mathf.Abs(step.x) >= Mathf.Abs(step.y))
                {
                    if (Try(ref a, new Vector2(step.x, 0f)) || Try(ref a, new Vector2(step.x * .6f, give)) || Try(ref a, new Vector2(step.x * .6f, -give))) continue;
                    if (Try(ref a, new Vector2(0f, step.y))) continue;
                }
                else
                {
                    if (Try(ref a, new Vector2(0f, step.y)) || Try(ref a, new Vector2(give, step.y * .6f)) || Try(ref a, new Vector2(-give, step.y * .6f))) continue;
                    if (Try(ref a, new Vector2(step.x, 0f))) continue;
                }
                break;
            }
            return a;
        }

        bool Try(ref Vector2 at, Vector2 step)
        {
            if (step.sqrMagnitude < 1e-10f) return false;
            var to = at + step;
            if (!Free(to.x, to.y)) return false;
            at = to;
            return true;
        }

        /// The free spot nearest to a point (the point itself when it is free).
        public Vector2 Nearest(Vector2 p)
        {
            if (Free(p.x, p.y)) return p;
            int c0 = Mathf.Clamp(Col(p.x), 0, w - 1), r0 = Mathf.Clamp(Row(p.y), 0, h - 1);
            for (int ring = 1; ring < Mathf.Max(w, h); ring++)
            {
                int best = int.MaxValue, bc = 0, br = 0;
                for (int dr = -ring; dr <= ring; dr++)
                    for (int dc = -ring; dc <= ring; dc += Mathf.Abs(dr) == ring ? 1 : 2 * ring)
                        if (At(c0 + dc, r0 + dr) && dc * dc + dr * dr < best) { best = dc * dc + dr * dr; bc = c0 + dc; br = r0 + dr; }
                if (best < int.MaxValue) return Spot(bc, br);
            }
            return p;
        }

        /// The same, no further from the point than it must be: only what is blocked of its x and its depth is moved to the free cell.
        internal Vector2 Edge(Vector2 p)
        {
            var near = Nearest(p);
            if (Col(near.x) == Col(p.x)) near.x = p.x;
            if (Row(near.y) == Row(p.y)) near.y = p.y;
            return near;
        }

        public bool Clear(Vector2 a, Vector2 b)
        {
            int n = Mathf.CeilToInt((b - a).magnitude / (cell * .7f));
            for (int i = 1; i <= n; i++)
            {
                var p = Vector2.Lerp(a, b, i / (float)n);
                if (!Free(p.x, p.y)) return false;
            }
            return true;
        }

        // ---- the way round (NpcWalk): A* over the coarse cells, then straightened
        float[] cost;
        int[] from;
        readonly List<(float f, int i)> open = new();

        /// Corners to walk by from a to b, the last one b (moved to free ground). Empty when there is no way.
        internal List<Vector2> Path(Vector2 a, Vector2 b)
        {
            var way = new List<Vector2>();
            a = Nearest(a); b = Nearest(b);
            if (Clear(a, b)) { way.Add(b); return way; }
            int W = w / Coarse, H = h / Coarse;
            cost ??= new float[W * H]; from ??= new int[W * H];
            System.Array.Fill(cost, float.MaxValue);
            int Cell(Vector2 p) => Mathf.Clamp(Row(p.y) / Coarse, 0, H - 1) * W + Mathf.Clamp(Col(p.x) / Coarse, 0, W - 1);
            int start = Cell(a), goal = Cell(b), gx = goal % W, gy = goal / W;
            bool Open(int cx, int cy) => cx >= 0 && cy >= 0 && cx < W && cy < H &&
                (cy * W + cx == goal || At(cx * Coarse, cy * Coarse) && At(cx * Coarse + 1, cy * Coarse) && At(cx * Coarse, cy * Coarse + 1) && At(cx * Coarse + 1, cy * Coarse + 1));
            open.Clear(); Push(0f, start); cost[start] = 0f; from[start] = -1;
            while (open.Count > 0)
            {
                int i = Pop();
                if (i == goal) break;
                int cx = i % W, cy = i / W;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if ((dx == 0 && dy == 0) || !Open(cx + dx, cy + dy)) continue;
                        if (dx != 0 && dy != 0 && (!Open(cx + dx, cy) || !Open(cx, cy + dy))) continue;
                        int n = (cy + dy) * W + cx + dx;
                        float c = cost[i] + (dx != 0 && dy != 0 ? 1.414f : 1f);
                        if (c >= cost[n]) continue;
                        cost[n] = c; from[n] = i;
                        Push(c + Mathf.Sqrt((cx + dx - gx) * (cx + dx - gx) + (cy + dy - gy) * (cy + dy - gy)), n);
                    }
            }
            if (cost[goal] == float.MaxValue) return way;
            var cells = new List<Vector2> { b };
            for (int i = from[goal]; i >= 0 && i != start; i = from[i]) cells.Add(Spot(i % W * Coarse + 1, i / W * Coarse + 1));
            cells.Add(a);
            cells.Reverse();
            for (int at = 0; at < cells.Count - 1;)
            {   // the furthest corner still in sight
                int next = at + 1;
                for (int k = Mathf.Min(cells.Count - 1, at + 60); k > at + 1; k -= 3)
                    if (Clear(cells[at], cells[k])) { next = k; break; }
                way.Add(cells[next]);
                at = next;
            }
            return way;
        }

        void Push(float f, int i)
        {
            open.Add((f, i));
            for (int k = open.Count - 1; k > 0 && open[k].f < open[(k - 1) / 2].f; k = (k - 1) / 2) (open[k], open[(k - 1) / 2]) = (open[(k - 1) / 2], open[k]);
        }

        int Pop()
        {
            int top = open[0].i, last = open.Count - 1;
            open[0] = open[last]; open.RemoveAt(last);
            for (int k = 0; ;)
            {
                int c = 2 * k + 1;
                if (c >= last) break;
                if (c + 1 < last && open[c + 1].f < open[c].f) c++;
                if (open[k].f <= open[c].f) break;
                (open[k], open[c]) = (open[c], open[k]); k = c;
            }
            return top;
        }
    }

    /// The legs of a summon that walks (寄居蟹 to 大圣和小狒狒; what flies goes straight over, the lead 12-20): in a painted place it
    /// goes round fences and water, and one with no way to its master is beside the master again. In a standard room the
    /// goal comes back as it is.
    internal sealed class SummonLegs
    {
        const float Rethink = .4f, StuckAfter = 2f;
        readonly List<Vector2> way = new();
        Vector2 wayGoal, stuckAt;
        float rethinkAt, steppedAt = float.NegativeInfinity, stuckSince;

        /// A spot beside someone, kept on that one's side of whatever runs between them. Blocked, it is the free ground nearest to it
        /// where that is in sight: how far one slides from the anchor hangs on where in its cell the anchor stands, and who was
        /// sent there trembled between two places as the anchor walked (12-25).
        internal static Vector2 Beside(Vector2 anchor, Vector2 spot)
        {
            Beside(anchor, spot, out var to);
            return to;
        }

        /// False: the spot is behind something, and `to` is as far as one gets sliding along it.
        static bool Beside(Vector2 anchor, Vector2 spot, out Vector2 to)
        {
            to = spot;
            var map = RoomSpace.Walk;
            if (map == null) return true;
            var from = map.Nearest(anchor);
            to = map.Edge(spot);
            if (map.Clear(from, to)) return true;
            to = map.Slide(from, spot);
            return false;
        }

        /// The same for one who follows someone: behind something it stays with the spot it had until there is a better one.
        internal Vector2 Follow(Vector2 anchor, Vector2 spot)
        {
            if (Beside(anchor, spot, out var to)) kept = null;
            else if (kept is { } had && RoomSpace.Walk.Free(had.x, had.y) && (had - to).sqrMagnitude < 1f && (had - spot).magnitude < (to - spot).magnitude + .15f) return had;
            else kept = to;
            return to;
        }
        Vector2? kept;

        /// Where to walk now on the way to the goal. `at` changes only when there is no way left but back to the master.
        internal Vector2 Aim(ref Vector2 at, Vector2 goal, Vector2 master)
        {
            var map = RoomSpace.Walk;
            if (map == null) return goal;
            float now = Time.time;
            if (now - steppedAt > .5f || (at - stuckAt).sqrMagnitude > .04f || (at - goal).sqrMagnitude < .25f) { stuckAt = at; stuckSince = now; }
            steppedAt = now;
            if (way.Count == 0 || now >= rethinkAt)
            {
                rethinkAt = now + Rethink; wayGoal = goal;
                way.Clear(); way.AddRange(map.Path(at, goal));
                if (way.Count == 0) way.AddRange(map.Path(at, master));
                if (way.Count == 0 || now - stuckSince > StuckAfter)
                {
                    at = map.Nearest(master);
                    stuckAt = at; stuckSince = now; way.Clear();
                    return at;
                }
            }
            while (way.Count > 1 && (way[0] - at).sqrMagnitude < .01f) way.RemoveAt(0);
            // in sight of it: the goal as it is now, not as it was when the way was found
            return way.Count == 1 && (way[0] - wayGoal).sqrMagnitude < .01f ? goal : way[0];
        }

        /// The step just taken, held by what is in the way.
        internal static Vector2 Hold(Vector2 was, Vector2 now)
        {
            var map = RoomSpace.Walk;
            return map == null ? now : map.Free(was.x, was.y) ? map.Slide(was, now) : map.Nearest(now);
        }
    }

    /// Keeps a hero on the painted place's free ground, however the frame moved it (walking, dodging, skills, vehicles):
    /// runs after all of those and slides the hero along what is in the way. A long jump (teleport) lands on the nearest free spot.
    [DefaultExecutionOrder(90)]
    public sealed class WalkGuard : MonoBehaviour
    {
        DepthBody body;
        Vector2 last;
        bool placed;

        void Awake() => body = GetComponent<DepthBody>();

        internal static void Attach(GameObject go)
        {
            if (RoomSpace.Walk != null && !go.GetComponent<WalkGuard>()) go.AddComponent<WalkGuard>();
        }

        void Update() => Hold();

        internal void Hold()
        {
            var map = RoomSpace.Walk;
            if (map == null || !body) return;
            if (body.seatLift > .5f) { placed = false; return; }   // up on 牛犀犀's 公交车
            var at = new Vector2(body.x, body.depth);
            if (placed && at == last) return;
            last = placed && (at - last).sqrMagnitude < 4f && map.Free(last.x, last.y) ? map.Slide(last, at) : map.Nearest(at);
            placed = true;
            body.x = last.x; body.depth = last.y;
        }
    }
}
