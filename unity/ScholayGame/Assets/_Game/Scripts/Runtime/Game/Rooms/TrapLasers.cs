using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 激光走廊 (1 章，5 章会堂安保；入射角等于反射角): a laser at the near end shines along one lane at knee height; the
    /// receiver at the far end (the lock) waits on another. Six standing mirrors in two columns, one on each lane; E by a
    /// mirror turns it 45°: along the beam it lets the light by, across it it stops it, slanted it turns it 90° (into the
    /// room or back along a lane). Bring the light to the receiver and the lock opens; a moment later the laser goes out.
    /// The light burns: a hero in a beam (not jumping over it) loses 10% and is thrown out of it.
    internal sealed class TrapLasers : ChestTrap
    {
        internal static readonly float[] Lanes = { 1.5f, 3f, 4.5f };
        internal const float EmitU = -18f, ColA = -8f, ColB = 8f;
        internal const int Mirrors = 6;
        /// How high the light runs, half its width along a lane and across the room, how high a jump clears it, how long
        /// the laser stays on once the lock is open.
        internal static float BeamHeight = .62f, LaneHalf = .32f, ColumnHalf = .38f, Over = .9f, OffAfter = 1.5f;

        internal struct Seg { internal Vector2 a, b; internal bool AlongLane => Mathf.Abs(a.y - b.y) < .001f; }

        /// How each mirror stands, in u: 0 along the room (—), 1 slanted (/), 2 across (|), 3 slanted the other way (\).
        /// Mirror i stands in column i / 3 (ColA, ColB) on lane i % 3.
        internal readonly int[] turns = new int[Mirrors];
        internal readonly List<Seg> beam = new();
        internal int from, to;   // the laser's lane, the receiver's lane (indices into Lanes)
        internal bool Lit { get; private set; }
        float off = -1f;         // seconds the laser stays on (counting down once the lock is open)
        SpriteRenderer emitter;
        readonly SpriteRenderer[] mirrorArt = new SpriteRenderer[Mirrors];
        readonly float[] mirrorWidth = new float[Mirrors];
        readonly List<SpriteRenderer> beamArt = new();
        string drawn;

        internal TrapLasers(ChestRoom room, int dir) : base(room, TrapKind.Lasers, dir) { }

        internal override string Line => "机关房 · 镜子旁按 E 转镜子，把激光引到接收器上";
        internal override string Science => "光照到镜子上，入射角等于反射角";
        internal override string SolvedLine => "机关房 · 光接上了，锁开了，箱子落下来了";
        protected override string HitClip => "hit-fire";
        protected override GameAudio.Cue HitCue => GameAudio.Cue.StatusBurn;
        protected override bool SolvesByWalking => false;
        /// The light burns until it goes out, OffAfter seconds after the receiver lights.
        protected override bool Running => On;
        internal override Vector2 LockSpot => new(X(LockU), Lanes[to]);
        internal override Vector2 CrateSpot => new(X(LockU - 1.3f), Lanes[to] + (Lanes[to] >= 3f ? -1.1f : 1.1f));
        internal bool On => !room.Solved || off > 0f;

        internal static Vector2 MirrorAt(int i) => new(i < 3 ? ColA : ColB, Lanes[i % 3]);

        // ---------------------------------------------------------------- the puzzle (no room needed: checks deal many)
        /// The room's dice: the laser's lane, the receiver's (another), and how the mirrors stand at first: never lit.
        internal static void Deal(uint seed, out int from, out int to, int[] turns)
        {
            from = (int)(seed % 3u);
            to = (from + 1 + (int)((seed >> 3) & 1)) % 3;
            uint h = ChallengeRules.Hash(seed + ":mirrors");
            for (int i = 0; i < Mirrors; i++) turns[i] = (int)((h >> (2 * i)) & 3);
            int last = 3 + to;   // the mirror before the receiver
            for (int k = 0; k < 3 && Trace(from, to, turns, null); k++) turns[last] = (turns[last] + 1) & 3;
        }

        /// Follow the light from the laser along lanes and across the room, mirror to mirror (u, depth): true when it
        /// reaches the receiver. `beam` (if given) gets the light's pieces.
        internal static bool Trace(int from, int to, int[] turns, List<Seg> beam)
        {
            beam?.Clear();
            var at = new Vector2(EmitU + .5f, Lanes[from]);
            var go = new Vector2(1f, 0f);
            for (int step = 0; step < 16; step++)
            {
                int hit = -1;
                float best = float.MaxValue;
                for (int i = 0; i < Mirrors; i++)
                {
                    var m = MirrorAt(i);
                    float ahead = go.x != 0f ? (Mathf.Abs(m.y - at.y) < .01f ? (m.x - at.x) * go.x : -1f)
                                             : (Mathf.Abs(m.x - at.x) < .01f ? (m.y - at.y) * go.y : -1f);
                    if (ahead > .01f && ahead < best) { best = ahead; hit = i; }
                }
                // the receiver (on its lane, facing the laser's end), the laser itself, the walls
                float toLock = LockU - .3f - at.x;
                if (go.x > 0f && Mathf.Abs(at.y - Lanes[to]) < .01f && toLock > .01f && toLock < best)
                {
                    beam?.Add(new Seg { a = at, b = new Vector2(LockU - .3f, at.y) });
                    return true;
                }
                float toLaser = at.x - EmitU;
                if (go.x < 0f && Mathf.Abs(at.y - Lanes[from]) < .01f && toLaser > .01f && toLaser < best)
                {
                    beam?.Add(new Seg { a = at, b = new Vector2(EmitU + .4f, at.y) });
                    return false;
                }
                if (hit < 0)
                {
                    var end = go.x != 0f ? new Vector2(go.x > 0f ? EndU : -EndU, at.y)
                                         : new Vector2(at.x, go.y > 0f ? DepthBody.MaxDepth : DepthBody.MinDepth);
                    beam?.Add(new Seg { a = at, b = end });
                    return false;
                }
                var stop = MirrorAt(hit);
                beam?.Add(new Seg { a = at, b = stop });
                at = stop;
                switch (turns[hit])
                {
                    case 0: if (go.x == 0f) return false; break;   // along the room: lets a lane's light by, stops the light across
                    case 2: if (go.y == 0f) return false; break;   // across: the other way round
                    case 1: go = new Vector2(go.y, go.x); break;
                    default: go = new Vector2(-go.y, -go.x); break;
                }
            }
            return false;
        }

        /// How the mirrors should stand to light the receiver with the fewest presses from `turns` (null: no way), and
        /// how many presses that is.
        internal static int[] Answer(int from, int to, int[] turns, out int presses)
        {
            presses = int.MaxValue;
            int[] best = null, o = new int[Mirrors];
            for (int code = 0; code < 1 << (2 * Mirrors); code++)
            {
                int cost = 0;
                for (int i = 0; i < Mirrors; i++) { o[i] = (code >> (2 * i)) & 3; cost += (o[i] - turns[i] + 4) & 3; }
                if (cost >= presses || !Trace(from, to, o, null)) continue;
                presses = cost;
                best = (int[])o.Clone();
            }
            return best;
        }

        // ---------------------------------------------------------------- the room
        protected override void Lay()
        {
            Deal(room.Seed, out from, out to, turns);
            // the mirror mounts and the laser's pads painted into the floor (list 5 nos. 9–11): the puzzle fixes where they
            // stand (both ends dressed, so the room's Dir never needs the painting mirrored); three dressings
            string art = $"room-c{Chapter}-lasers";
            int layout = PaintedLayout(art, 3);
            if (layout >= 0) { FloorPatch(art, layout, 0); FloorPatch(art, layout, 1); }
            for (int i = 0; i < Mirrors; i++)
            {
                var m = MirrorAt(i);
                var go = new GameObject($"Mirror {i}");
                go.transform.SetParent(root);
                var prop = go.AddComponent<TrapMirror>();
                prop.owner = this; prop.index = i;
                prop.x = X(m.x); prop.depth = m.y; prop.reachX = 1f; prop.reachDepth = .72f;
                mirrorArt[i] = RoomArt.Stand(go.transform, "Mirror art", "room-c1-mirror", X(m.x), m.y);
                mirrorWidth[i] = mirrorArt[i] ? mirrorArt[i].transform.localScale.x : 1f;
            }
            Lit = Trace(from, to, turns, beam);
            emitter = RoomArt.Stand(root, "Laser", "room-c1-laser-on", X(EmitU), Lanes[from]);
            if (emitter) emitter.flipX = Dir < 0;   // the picture shoots to the right
        }

        /// Is (x, depth) in the light?
        internal bool InBeam(float x, float depth, out Seg seg)
        {
            float u = U(x);
            foreach (var s in beam)
            {
                seg = s;
                if (s.AlongLane)
                {
                    if (Mathf.Abs(depth - s.a.y) <= LaneHalf && u >= Mathf.Min(s.a.x, s.b.x) - .25f && u <= Mathf.Max(s.a.x, s.b.x) + .25f) return true;
                }
                else if (Mathf.Abs(u - s.a.x) <= ColumnHalf && depth >= Mathf.Min(s.a.y, s.b.y) - .2f && depth <= Mathf.Max(s.a.y, s.b.y) + .2f) return true;
            }
            seg = default;
            return false;
        }

        /// A hero by mirror `i` turns it 45° (the judge).
        internal bool Turn(int i)
        {
            if (room.Solved || !ChestRoom.Judges || i < 0 || i >= Mirrors) return false;
            turns[i] = (turns[i] + 1) & 3;
            GameAudio.Play(GameAudio.Cue.Click);
            Lit = Trace(from, to, turns, beam);
            room.Changed();
            return true;
        }

        internal override void DevSolve()
        {
            var a = Answer(from, to, turns, out _);
            if (a == null) return;
            a.CopyTo(turns, 0);
            Lit = Trace(from, to, turns, beam);
            room.Changed();
            JudgeTick(0f);
        }

        // ---------------------------------------------------------------- the judge
        protected override void JudgeTick(float dt)
        {
            if (!room.Solved && Lit) { var at = CrateSpot; room.Solve(at.x, at.y); }
        }

        protected override void Judge(PlayerController p, float dt)
        {
            if (!On || p.Body.height > Over || !InBeam(p.X, p.Depth, out var seg)) return;
            if (!Hurt(p, ChestTraps.Hit)) return;
            // thrown out of the light, sideways to it
            if (seg.AlongLane) Knock(p, 0f, (p.Depth >= seg.a.y ? 1f : -1f) * .9f);
            else Knock(p, (U(p.X) >= seg.a.x ? Dir : -Dir) * 1f, 0f);
        }

        internal override void Write(ChestRoom.Note n) => n.mirrors = (int[])turns.Clone();

        internal override void Read(ChestRoom.Note n)
        {
            if (n.mirrors == null || n.mirrors.Length != Mirrors) return;
            bool changed = false;
            for (int i = 0; i < Mirrors; i++) { changed |= turns[i] != n.mirrors[i]; turns[i] = n.mirrors[i]; }
            if (!changed) return;
            Lit = Trace(from, to, turns, beam);
            GameAudio.Play(GameAudio.Cue.Click);
        }

        // ---------------------------------------------------------------- every machine
        protected override void Show(float dt)
        {
            if (room.Solved)
            {
                if (off < 0f) off = OffAfter;
                else if (off > 0f) off = Mathf.Max(0f, off - dt);
            }
            if (emitter) RoomArt.Show(emitter, On ? "room-c1-laser-on" : "room-c1-laser", Lanes[from]);
            for (int i = 0; i < Mirrors; i++)
            {
                var art = mirrorArt[i];
                if (!art) continue;
                // as seen from the front: face on, slanted one way or the other, edge on (the room's x, not u)
                int o = Dir > 0 || turns[i] % 2 == 0 ? turns[i] : 4 - turns[i];
                float squash = o == 0 ? 1f : o == 2 ? .24f : .62f;
                var s = art.transform.localScale;
                art.transform.localScale = new Vector3(mirrorWidth[i] * squash, s.y, 1f);
                art.flipX = o == 3;
                art.transform.localRotation = Quaternion.Euler(0f, 0f, o == 1 ? -8f : o == 3 ? 8f : 0f);
            }
            string key = On ? string.Join(",", turns) : "off";
            if (key != drawn) { drawn = key; DrawBeam(); }
            float glow = .8f + .2f * Mathf.Sin(Time.time * 23f);
            foreach (var b in beamArt) if (b && b.enabled) b.color = new Color(1f, 1f, 1f, glow);
        }

        void DrawBeam()
        {
            int used = 0;
            if (On)
                foreach (var s in beam)
                {
                    if (s.AlongLane)
                    {
                        float xa = X(s.a.x), xb = X(s.b.x), d = s.a.y;
                        Piece(used++, (xa + xb) / 2f, Mathf.Abs(xb - xa), d, false, DepthBody.ScreenY(d) + BeamHeight * DepthBody.Scale(d));
                        continue;
                    }
                    // across the room: short pieces, each sorted at its own depth
                    float d0 = Mathf.Min(s.a.y, s.b.y), d1 = Mathf.Max(s.a.y, s.b.y);
                    int n = Mathf.Max(1, Mathf.CeilToInt((d1 - d0) / .5f));
                    for (int k = 0; k < n; k++)
                    {
                        float da = Mathf.Lerp(d0, d1, k / (float)n), db = Mathf.Lerp(d0, d1, (k + 1) / (float)n);
                        float ya = DepthBody.ScreenY(da) + BeamHeight * DepthBody.Scale(da), yb = DepthBody.ScreenY(db) + BeamHeight * DepthBody.Scale(db);
                        Piece(used++, X(s.a.x), yb - ya + .02f, (da + db) / 2f, true, (ya + yb) / 2f);
                    }
                }
            for (int i = used; i < beamArt.Count; i++) if (beamArt[i]) beamArt[i].enabled = false;
        }

        /// Piece `i` of the light: `length` long, along the room at height y (its middle), or up the screen (across the room).
        void Piece(int i, float x, float length, float depth, bool across, float y)
        {
            while (beamArt.Count <= i)
            {
                var sr = WorldUtil.Rect(root, "Laser beam", Vector3.zero, Vector2.one, Color.white, 0);
                GameSprites.Use(sr, "room-laser-beam", 1f);
                beamArt.Add(sr);
            }
            var b = beamArt[i];
            b.enabled = true;
            b.sortingOrder = RoomArt.Order(depth) + 1;
            var size = b.sprite ? (Vector2)b.sprite.bounds.size : new Vector2(1.1f, .1f);
            float thick = .115f * DepthBody.Scale(depth);
            b.transform.localScale = new Vector3(length / size.x, thick / size.y, 1f);
            // the picture stands on its bottom edge: along the room its middle is half its thickness up; turned up the
            // screen, its bottom edge faces right
            b.transform.localRotation = Quaternion.Euler(0f, 0f, across ? 90f : 0f);
            b.transform.position = across ? new Vector3(x + thick / 2f, y, 0f) : new Vector3(x, y - thick / 2f, 0f);
        }
    }

    /// One mirror of the 激光走廊: E turns it 45°.
    internal sealed class TrapMirror : RoomProp
    {
        internal override bool Wordless => true;   // the key cap, or nothing (no text in play)
        internal TrapLasers owner;
        internal int index;

        internal override string Hint(Vector2 at, PlayerController hero) => owner != null && !owner.room.Solved ? "E 转镜子" : null;
        internal override bool Use(Vector2 at, PlayerController hero) => owner != null && owner.Turn(index);
    }
}
