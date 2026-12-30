using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 旋转台 (2 章，6 章祭坛；离心力): two turning platforms in each stretch of the room, wall to front edge, fenced by
    /// electric posts with a gap on either side (toward the lock and away from it). On a platform a hero turns with it and
    /// is thrown outward, the harder the further out; a hero who crosses the fence anywhere but a gap (and not over it
    /// in a jump) loses 10% and is thrown back. Keep to the middle and walk out at the far gap. Once the lock is open the
    /// platforms stop (their clock stops) and the fence goes dead: its posts and the bulbs dim, and nothing throws or zaps.
    internal sealed class TrapTurntable : ChestTrap
    {
        /// The fence's radius (depth units; the platform is drawn 3.0), how fast it turns (radians a second), how hard it
        /// throws outward (per second, times the distance from the middle), the gaps' half angle (degrees), how high a
        /// jump clears the fence.
        internal static float Radius = 2.9f, Turn = .6f, Throw = .35f, GapHalf = 22f, FenceTop = 1f;
        const float Drawn = 3f, Middle = 3f, Inner = .9f;
        /// The bulbs and the fence posts with the power off (a tint on their pictures).
        internal static readonly Color BulbOff = new(.45f, .45f, .5f), PostOff = new(.6f, .6f, .66f);
        /// The platform's picture: its top face is the top 416 of its 435 rows (below them its side).
        const float FaceShare = 416f / 435f;

        internal sealed class Disk
        {
            internal float cx, cd;   // the middle (world x, depth)
            internal float spin;     // radians a second, + counter-clockwise as drawn
            internal float start;
            internal Transform face; // squashed onto the floor; its child turns
            internal Transform top;
            internal readonly List<SpriteRenderer> bulbs = new();
            internal readonly List<SpriteRenderer> posts = new();
        }

        internal readonly List<Disk> disks = new();
        /// The judge's clock: seconds since the room started (the platforms' angles); guests take it from room.chest.
        internal float clock;
        readonly Dictionary<PlayerController, Vector2> before = new();

        internal TrapTurntable(ChestRoom room, int dir) : base(room, TrapKind.Turntable, dir) { }

        /// The painted layouts' platform middles (world x from the room's middle; outputs/2026-12-19-机关房整张/c2, c6).
        static readonly float[][] Spacings =
        {
            new[] { -14.8f, -6.9f, 6.9f, 14.8f },
            new[] { -15.6f, -8.4f, 6.2f, 13.4f },
            new[] { -13.4f, -6.2f, 8.4f, 15.6f },
        };

        internal override string Line => "机关房 · 转台往外甩人：贴着中心走，从对面缺口出去";
        internal override string Science => "离中心越远，甩得越狠（离心力）";

        protected override void Lay()
        {
            uint h = room.Seed;
            float[] us = { -14.8f, -6.9f, 6.9f, 14.8f };
            // painted into the floor (list 5 nos. 9–11): three spacings of the platforms, in world x (as for Dir +1)
            string art = $"room-c{Chapter}-turntable";
            int layout = PaintedLayout(art, Spacings.Length);
            if (layout >= 0)
            {
                us = System.Array.ConvertAll(Spacings[layout], w => w * Dir);
                System.Array.Sort(us);
                FloorPatch(art, layout, 0); FloorPatch(art, layout, 1);
            }
            bool ccw = (h & 1) == 0;
            for (int i = 0; i < us.Length; i++)
            {
                var d = new Disk { cx = X(us[i]), cd = Middle, spin = (ccw ? 1f : -1f) * Turn, start = ((h >> (8 + i)) % 628) / 100f };
                ccw = !ccw;
                disks.Add(d);
                // the platform as painted (its brass band and side), then its top again, squashed onto the floor, turning
                float y0 = DepthBody.ScreenY(Middle - Drawn), y1 = DepthBody.ScreenY(Middle + Drawn);
                var b = layout >= 0 ? null : WorldUtil.Rect(root, "Turntable " + i, Vector3.zero, Vector2.one, Color.white, FloorOrder);
                if (b && GameSprites.Use(b, "room-trap-turntable", 2f * Drawn))
                {   // its top face (FaceShare of the picture's height) over the platform's depths, its side below
                    var s = b.transform.localScale;
                    float tall = b.sprite.bounds.size.y * s.y;
                    b.transform.localScale = new Vector3(s.x, s.y * (y1 - y0) / (tall * FaceShare), 1f);
                    b.transform.position = new Vector3(d.cx, y0 - (y1 - y0) * (1f / FaceShare - 1f), 0f);
                }
                d.face = new GameObject("Turntable face " + i).transform;
                d.face.SetParent(root);
                d.face.position = new Vector3(d.cx, (y0 + y1) / 2f, 0f);
                d.face.localScale = new Vector3(1f, (y1 - y0) / (2f * Drawn), 1f);
                d.top = new GameObject("Turntable top " + i).transform;
                d.top.SetParent(d.face, false);
                var t = d.top.gameObject.AddComponent<SpriteRenderer>();
                t.sortingOrder = FloorOrder + 1;
                // with a painted floor, its top is cut from the painting (Sprites/room-c{N}-turntable-top), so the turning part matches
                string topArt = layout >= 0 && GameSprites.Get(art + "-top") ? art + "-top" : "room-trap-turntable-top";
                if (GameSprites.Use(t, topArt, 2f * Drawn * Inner)) t.transform.localPosition = Vector3.zero;
                // the fence: seven posts on either side, the first and last at the gaps' edges
                for (int side = 0; side < 2; side++)
                    for (int k = 0; k < 7; k++)
                    {
                        float a = (side == 0 ? 0f : 180f) + Mathf.Lerp(GapHalf + 3f, 180f - GapHalf - 3f, k / 6f);
                        float r = Mathf.Deg2Rad * a;
                        d.posts.Add(RoomArt.Stand(root, $"Fence post {i}.{side}.{k}", "room-trap-fence-post", d.cx + Mathf.Cos(r) * (Radius + .05f), d.cd + Mathf.Sin(r) * (Radius + .05f)));
                    }
                // eight bulbs on the platform, turning with it
                for (int k = 0; k < 8; k++)
                    d.bulbs.Add(RoomArt.Stand(root, $"Turntable bulb {i}.{k}", "room-trap-bulb", d.cx, d.cd));
            }
        }

        internal float Angle(Disk d) => d.start + d.spin * clock;

        /// On platform `d` (inside its fence)?
        internal static bool On(Disk d, float x, float depth) => (new Vector2(x - d.cx, depth - d.cd)).sqrMagnitude < Radius * Radius;

        /// A gap in the fence at the point where (x, depth) crosses it: on the side toward the lock or away from it.
        static bool InGap(Disk d, Vector2 at) =>
            Mathf.Abs(at.y - d.cd) <= Radius * Mathf.Sin(GapHalf * Mathf.Deg2Rad);

        /// Where a hero stands on platform `d` at distance `r` from the middle, angle `a` (checks).
        internal static Vector2 Spot(Disk d, float r, float a) => new(d.cx + Mathf.Cos(a) * r, d.cd + Mathf.Sin(a) * r);

        // ---------------------------------------------------------------- the judge
        protected override void JudgeTick(float dt) { if (!room.Solved) clock += dt; }

        protected override void Judge(PlayerController p, float dt)
        {
            var now = new Vector2(p.X, p.Depth);
            bool grounded = p.Body.height <= .3f;
            foreach (var d in disks)
            {
                if (!grounded || !On(d, now.x, now.y)) continue;
                // turning with it, and outward
                var r = new Vector2(now.x - d.cx, now.y - d.cd);
                var v = d.spin * new Vector2(-r.y, r.x) + Throw * r;
                Push(p, v.x * dt, v.y * dt);
                now = new Vector2(p.X, p.Depth);
                break;
            }
            // (a step of more than 1.5 in one frame is no walk: a door, a check's teleport)
            if (before.TryGetValue(p, out var was) && p.Body.height < FenceTop && (now - was).sqrMagnitude < 2.25f)
                foreach (var d in disks)
                {
                    bool inWas = On(d, was.x, was.y), inNow = On(d, now.x, now.y);
                    var mid = (was + now) / 2f;
                    bool crossed = inWas != inNow && !InGap(d, mid);
                    // the fence also runs on from the platform to the wall and to the front edge: no way round it
                    if (!crossed && !inWas && !inNow && (was.x - d.cx) * (now.x - d.cx) < 0f && Mathf.Abs(mid.y - d.cd) >= Radius - .05f)
                        crossed = true;
                    if (!crossed) continue;
                    if (!Hurt(p, ChestTraps.Hit)) { Hold(p, was); now = was; break; }
                    // thrown back to the side it came from
                    p.Body.x = was.x; p.Body.depth = was.y;
                    var away = new Vector2(was.x - d.cx, was.y - d.cd);
                    if (away.sqrMagnitude < .01f) away = Vector2.right;
                    away = away.normalized * (inWas ? -1.6f : 1.1f);
                    if (!inWas && !inNow) away = new Vector2(Mathf.Sign(was.x - d.cx) * 1.1f, 0f);
                    Knock(p, away.x, away.y);
                    now = was;
                    break;
                }
            before[p] = new Vector2(p.X, p.Depth);
        }

        /// A hero still spared from the last zap is held back at the fence (no going through it then either).
        static void Hold(PlayerController p, Vector2 at) { p.Body.x = at.x; p.Body.depth = at.y; }

        internal override void Write(ChestRoom.Note n) => n.clock = clock;
        internal override void Read(ChestRoom.Note n) => clock = n.clock;

        // ---------------------------------------------------------------- every machine
        protected override void Show(float dt)
        {
            bool dead = room.Solved;
            if (!ChestRoom.Judges && !dead) clock += dt;
            float glow = .5f + .5f * Mathf.Sin(Time.time * 6f);
            foreach (var d in disks)
            {
                float a = Angle(d);
                foreach (var post in d.posts) if (post) post.color = dead ? PostOff : Color.white;
                if (d.top) d.top.localRotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                for (int k = 0; k < d.bulbs.Count; k++)
                {
                    var b = d.bulbs[k];
                    if (!b) continue;
                    float ak = a + k * Mathf.PI / 4f;
                    var at = Spot(d, Drawn * Inner * .82f, ak);
                    b.transform.position = new Vector3(at.x, DepthBody.ScreenY(at.y), 0f);
                    b.sortingOrder = RoomArt.Order(at.y);
                    b.color = dead ? BulbOff : k % 2 == 0 ? Color.Lerp(Color.white, new Color(1f, .85f, .6f), glow) : Color.white;
                }
            }
        }
    }
}
