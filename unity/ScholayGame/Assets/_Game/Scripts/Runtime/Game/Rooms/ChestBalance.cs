using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 天平配重 (策划稿: 压力板要配重配平——杠杆平衡；房间线问题 3: 一块板上压着几点重的配重，地上散着三个配重，E 拿起、E 放下，
    /// 在另一块板上凑成一样重，锁就开): a beam balance. The left pan carries the lock's load (three, four or five dots of
    /// weights); three loose weights (one, two and three dots) lie about the room. A hero carries one at a time over
    /// its head (E picks it up, E sets it down, E at the right pan puts it on or takes the top one off). When the right
    /// pan weighs what the left does the beam comes level, the lock's lamp lights and the crate falls before the balance.
    /// Too much tips it the other way. The dots are the only marks on the weights (no numbers in the art).
    internal sealed class ChestBalance
    {
        internal const int Loose = 3;
        /// The loose weights' dots (and the pictures room-weight-1..3).
        internal static int Dots(int weight) => weight + 1;

        readonly ChestRoom room;
        /// The left pan's load in dots (3, 4 or 5).
        internal int target;
        /// Each loose weight: 0 on the floor, 1 on the right pan, 2 carried; who carries it (seat, -1); where it lies.
        internal readonly int[] where = new int[Loose];
        internal readonly int[] carrier = { -1, -1, -1 };
        internal readonly float[] wx = new float[Loose], wd = new float[Loose];
        /// The right pan's weights in the order they went on.
        internal readonly List<int> pan = new();

        internal float X { get; private set; }
        internal float Depth { get; private set; }
        float angle;   // the beam's tilt as drawn (degrees; + = the left end down)
        Transform pivot;
        SpriteRenderer stand, beam, leftPan, rightPan, lockArt;
        readonly SpriteRenderer[] loose = new SpriteRenderer[Loose];
        readonly List<SpriteRenderer> load = new();
        float beamHalf, beamHook, panHeight;
        readonly Vector2[] lastAt = new Vector2[8];   // the judge: each seat's last spot (a carrier who drops out leaves it there)

        static readonly Vector2[] FloorSpots =
        {
            new(-7.0f, 1.4f), new(-4.6f, 4.8f), new(-9.4f, 3.4f), new(6.6f, 1.2f), new(8.8f, 4.4f), new(-2.4f, .9f),
        };

        internal static ChestBalance Build(ChestRoom room)
        {
            var b = new ChestBalance(room);
            b.X = LevelDirector.MidX + 1.2f;
            b.Depth = DepthBody.Stretch(1.8f);
            uint h = room.Seed;
            b.target = 3 + (int)((h >> 3) % 3u);
            // three of the floor spots, by the room's dice
            var spots = new List<int> { 0, 1, 2, 3, 4, 5 };
            for (int i = 0; i < Loose; i++)
            {
                int j = (int)((h >> (5 + 4 * i)) % (uint)spots.Count);
                var s = FloorSpots[spots[j]];
                spots.RemoveAt(j);
                b.wx[i] = LevelDirector.MidX + s.x; b.wd[i] = s.y;
            }
            b.BuildArt(room.transform);
            var go = new GameObject("Chest balance (E)");
            go.transform.SetParent(room.transform);
            var prop = go.AddComponent<ChestBalanceProp>();
            prop.owner = b; prop.x = b.X; prop.depth = b.Depth;
            return b;
        }

        ChestBalance(ChestRoom room) { this.room = room; }

        void BuildArt(Transform parent)
        {
            float k = DepthBody.Scale(Depth);
            int order = RoomArt.Order(Depth);
            stand = RoomArt.Stand(parent, "Balance stand", "room-balance-stand", X, Depth);
            float standHeight = RoomArt.Height("room-balance-stand", Depth);
            pivot = new GameObject("Balance pivot").transform;
            pivot.SetParent(parent);
            pivot.position = new Vector3(X, DepthBody.ScreenY(Depth) + standHeight * .93f, 0f);
            beam = RoomArt.Stand(pivot, "Balance beam", "room-balance-beam", X, Depth, 1);
            float beamHeight = RoomArt.Height("room-balance-beam", Depth);
            beam.transform.localPosition = new Vector3(0f, -beamHeight * .5f, 0f);   // turns about its middle
            beamHalf = RoomArt.Width("room-balance-beam", Depth) * .5f;
            beamHook = beamHalf * .91f;
            panHeight = RoomArt.Height("room-balance-pan", Depth);
            leftPan = RoomArt.Stand(parent, "Balance pan left", "room-balance-pan", X - beamHook, Depth, 2);
            rightPan = RoomArt.Stand(parent, "Balance pan right", "room-balance-pan", X + beamHook, Depth, 2);
            // the lock's load: 3 = three ones, 4 = two twos, 5 = two twos and a one (not the loose weights' answer)
            var dots = target == 3 ? new[] { 1, 1, 1 } : target == 4 ? new[] { 2, 2 } : new[] { 2, 2, 1 };
            foreach (int d in dots) load.Add(RoomArt.Stand(parent, "Balance load " + d, "room-weight-" + d, X, Depth, 3));
            for (int i = 0; i < Loose; i++) loose[i] = RoomArt.Stand(parent, "Balance weight " + Dots(i), "room-weight-" + Dots(i), wx[i], wd[i]);
            lockArt = RoomArt.Stand(parent, "Balance lock", RoomArt.Lock(false), X - 3.6f * k, Depth);
            _ = order;
        }

        int Right()
        {
            int sum = 0;
            foreach (int w in pan) sum += Dots(w);
            return sum;
        }

        /// The line's word on the tilt.
        internal string TiltWords()
        {
            int right = Right();
            return right == 0 || right == target ? "" : right < target ? " · 左边还重" : " · 右边太重了";
        }

        /// Where the crate falls: before the balance.
        internal Vector2 CrateSpot => new Vector2(X, Mathf.Max(DepthBody.MinDepth + .4f, Depth - 1.7f));
        /// Where a hero stands to reach the right pan.
        internal Vector2 PanSpot => new Vector2(X + beamHook * 1.05f, Depth - .5f);

        bool NearPan(Vector2 at) => Mathf.Abs(at.x - (X + beamHook)) <= 1.0f && Mathf.Abs(at.y - Depth) <= 1.1f;

        internal int Carried(int seat)
        {
            for (int i = 0; i < Loose; i++) if (where[i] == 2 && carrier[i] == seat) return i;
            return -1;
        }

        int FloorWeightAt(Vector2 at)
        {
            int best = -1; float bestD = float.MaxValue;
            for (int i = 0; i < Loose; i++)
            {
                if (where[i] != 0) continue;
                float dx = Mathf.Abs(at.x - wx[i]), dd = Mathf.Abs(at.y - wd[i]);
                if (dx > .85f || dd > .7f) continue;
                if (dx + dd < bestD) { bestD = dx + dd; best = i; }
            }
            return best;
        }

        /// What E does for a hero at `at` (seat `seat`), and the spot it ranks by among the room's things.
        internal string Hint(Vector2 at, int seat, out Vector2 spot)
        {
            spot = at;
            if (room.Solved) return null;
            int held = Carried(seat);
            if (held >= 0)
            {
                if (NearPan(at)) { spot = new Vector2(X + beamHook, Depth); return "E 把配重放上右边的秤盘"; }
                return "E 放下配重";
            }
            int k = FloorWeightAt(at);
            if (k >= 0) { spot = new Vector2(wx[k], wd[k]); return "E 拿起配重"; }
            if (NearPan(at) && pan.Count > 0) { spot = new Vector2(X + beamHook, Depth); return "E 从右边秤盘拿下一个配重"; }
            return null;
        }

        /// A hero pressed E (the judge).
        internal bool Use(Vector2 at, PlayerController hero)
        {
            if (room.Solved || !ChestRoom.Judges) return false;
            int seat = ChestRoom.SeatOf(hero);
            int held = Carried(seat);
            if (held >= 0)
            {
                carrier[held] = -1;
                if (NearPan(at))
                {
                    where[held] = 1; pan.Add(held);
                    GameAudio.Play(GameAudio.Cue.Block);
                    if (Right() == target) { var c = CrateSpot; room.Solve(c.x, c.y); }
                }
                else
                {
                    where[held] = 0;
                    float facing = hero ? hero.Facing : 1f;
                    wx[held] = Mathf.Clamp(at.x + facing * .55f, LevelDirector.PlayerMinX + .4f, LevelDirector.PlayerMaxX - .4f);
                    wd[held] = Mathf.Clamp(at.y, DepthBody.MinDepth + .2f, DepthBody.MaxDepth - .2f);
                    GameAudio.Play(GameAudio.Cue.Land);
                }
                room.Changed();
                return true;
            }
            int k = FloorWeightAt(at);
            if (k < 0 && NearPan(at) && pan.Count > 0) { k = pan[pan.Count - 1]; pan.RemoveAt(pan.Count - 1); }
            if (k < 0) return false;
            where[k] = 2; carrier[k] = seat;
            GameAudio.Play(GameAudio.Cue.Pickup);
            room.Changed();
            return true;
        }

        PlayerController HeroOf(int seat) => LanSession.Active ? LanWorld.ForSeat(seat) : room.Level ? room.Level.Player : null;

        /// Where this machine draws a seat's hero: the hero itself (solo, the co-op host), or a guest's copy of it, which
        /// stands a moment behind the host's snapshots (its own one ahead of them).
        bool Shown(int seat, out Vector2 at)
        {
            at = default;
            var p = HeroOf(seat);
            if (p) { at = new Vector2(p.X, p.Depth); return true; }
            return LanSession.Active && LanWorld.TryShownSeat(seat, out at);
        }

        /// The judge: a carrier who is gone or down sets the weight down where it last stood.
        internal void JudgeTick()
        {
            for (int i = 0; i < Loose; i++)
            {
                if (where[i] != 2) continue;
                int seat = Mathf.Clamp(carrier[i], 0, lastAt.Length - 1);
                var p = HeroOf(seat);
                if (p && p.isActiveAndEnabled && p.IsAlive) { lastAt[seat] = new Vector2(p.X, p.Depth); continue; }
                where[i] = 0; carrier[i] = -1; wx[i] = lastAt[seat].x; wd[i] = lastAt[seat].y;
                room.Changed();
            }
        }

        /// Every machine: the beam's tilt, the pans and what is on them, the loose weights, the lock.
        internal void Draw(float dt)
        {
            if (!pivot) return;
            int right = Right();
            float aim = room.Solved || right == target ? 0f : Mathf.Clamp((target - right) * 5f, -14f, 14f);
            angle = Mathf.MoveTowards(angle, aim, 30f * dt);
            pivot.rotation = Quaternion.Euler(0f, 0f, angle);
            float a = angle * Mathf.Deg2Rad;
            Vector3 c = pivot.position, along = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f), down = new Vector3(Mathf.Sin(a), -Mathf.Cos(a), 0f);
            float hookDrop = RoomArt.Height("room-balance-beam", Depth) * .3f;
            Vector3 leftHook = c - along * beamHook + down * hookDrop, rightHook = c + along * beamHook + down * hookDrop;
            leftPan.transform.position = leftHook - Vector3.up * panHeight;
            rightPan.transform.position = rightHook - Vector3.up * panHeight;
            float dish = panHeight * .16f;
            Stack(load, leftPan.transform.position + Vector3.up * dish, RoomArt.Order(Depth) + 3);
            var onPan = new List<SpriteRenderer>();
            foreach (int w in pan) onPan.Add(loose[w]);
            Stack(onPan, rightPan.transform.position + Vector3.up * dish, RoomArt.Order(Depth) + 3);
            for (int i = 0; i < Loose; i++)
            {
                if (!loose[i] || where[i] == 1) continue;
                if (where[i] == 2)
                {
                    if (Shown(carrier[i], out var p))
                    {   // held over the carrier's head
                        float k = DepthBody.Scale(p.y);
                        Size(loose[i], i, p.y);
                        loose[i].transform.position = new Vector3(p.x, DepthBody.ScreenY(p.y) + 2.15f * k, 0f);
                        loose[i].sortingOrder = RoomArt.Order(p.y) + 8;
                        continue;
                    }
                }
                Size(loose[i], i, wd[i]);
                loose[i].transform.position = new Vector3(wx[i], DepthBody.ScreenY(wd[i]), 0f);
                loose[i].sortingOrder = RoomArt.Order(wd[i]);
            }
            RoomArt.Show(lockArt, room.Solved ? RoomArt.Lock(true) : RoomArt.Lock(false), Depth);
        }

        static void Size(SpriteRenderer sr, int weight, float depth) => RoomArt.Show(sr, "room-weight-" + Dots(weight), depth);

        /// Weights on a pan: two to a row, pressed together to fit the dish, rows on top of each other.
        void Stack(List<SpriteRenderer> items, Vector3 floor, int order)
        {
            float fit = RoomArt.Width("room-balance-pan", Depth) * .78f;
            float y = floor.y;
            for (int row = 0; row * 2 < items.Count; row++)
            {
                int n = Mathf.Min(2, items.Count - row * 2);
                float total = 0f, tallest = 0f;
                for (int i = 0; i < n; i++)
                {
                    var sr = items[row * 2 + i];
                    total += sr.bounds.size.x; tallest = Mathf.Max(tallest, sr.bounds.size.y);
                }
                float squeeze = total > fit ? fit / total : 1f, x = floor.x - total * squeeze * .5f;
                for (int i = 0; i < n; i++)
                {
                    var sr = items[row * 2 + i];
                    float w = sr.bounds.size.x;
                    if (sr.name.StartsWith("Balance weight")) Size(sr, System.Array.IndexOf(loose, sr), Depth);
                    sr.transform.position = new Vector3(x + w * squeeze * .5f, y, 0f);
                    sr.sortingOrder = order + row;
                    x += w * squeeze;
                }
                y += tallest * .78f;
            }
        }

        internal void Write(ChestRoom.Note n)
        {
            n.target = target;
            n.where = (int[])where.Clone(); n.carrier = (int[])carrier.Clone(); n.pan = pan.ToArray();
            n.wx = (float[])wx.Clone(); n.wd = (float[])wd.Clone();
        }

        internal void Read(ChestRoom.Note n)
        {
            if (n.where == null || n.where.Length != Loose || n.carrier == null || n.wx == null || n.wd == null) return;
            System.Array.Copy(n.where, where, Loose); System.Array.Copy(n.carrier, carrier, Loose);
            System.Array.Copy(n.wx, wx, Loose); System.Array.Copy(n.wd, wd, Loose);
            pan.Clear();
            if (n.pan != null) foreach (int w in n.pan) if (w >= 0 && w < Loose) pan.Add(w);
        }

        /// Checks: the weights that balance it (the judge), straight onto the pan.
        internal void DevSolve()
        {
            if (room.Solved || !ChestRoom.Judges) return;
            pan.Clear();
            for (int i = 0; i < Loose; i++) { where[i] = 0; carrier[i] = -1; }
            foreach (int w in Answer()) { where[w] = 1; pan.Add(w); }
            room.Changed();
            if (Right() == target) { var c = CrateSpot; room.Solve(c.x, c.y); }
        }

        /// A set of the loose weights that weighs the target (3: the three; 4: one and three; 5: two and three).
        internal int[] Answer() => target == 3 ? new[] { 2 } : target == 4 ? new[] { 0, 2 } : new[] { 1, 2 };

        /// Where loose weight `w` lies now (checks walk a hero there).
        internal Vector2 FloorSpot(int w) => new Vector2(wx[w], wd[w]);
    }

    /// The balance's one E: picks up, sets down, puts on and takes off the right pan, whatever is at hand. It ranks among
    /// the room's things by the spot its prompt is about (Hint moves it there first).
    internal sealed class ChestBalanceProp : RoomProp
    {
        internal override bool Wordless => true;   // the key cap, or nothing (no text in play)
        internal ChestBalance owner;

        internal override bool InReach(Vector2 at) => owner != null;

        internal override string Hint(Vector2 at, PlayerController hero)
        {
            if (owner == null) return null;
            string said = owner.Hint(at, ChestRoom.SeatOf(hero), out var spot);
            x = spot.x; depth = spot.y;   // RoomProp.At ranks by this spot (it asks Hint first)
            return said;
        }

        internal override bool Use(Vector2 at, PlayerController hero) => owner != null && owner.Use(at, hero);
    }
}
