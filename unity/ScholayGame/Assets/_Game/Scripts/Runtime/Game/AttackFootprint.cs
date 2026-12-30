using UnityEngine;

namespace ScholayGame
{
    /// All dimensions use the walkable floor, before projecting depth onto screen Y.
    internal readonly struct AttackFootprint
    {
        public readonly float X, Depth, HalfWidth, HalfDepth;
        readonly SpriteFactory.Kind mark;
        readonly float facing;
        /// How much wider than HalfWidth its front edge is (and its back edge narrower): 王子's ring, drawn in the floor's perspective.
        public readonly float Lean;
        public bool Elliptical => mark is SpriteFactory.Kind.ThreatEllipse or SpriteFactory.Kind.ThreatPlaster;
        public const float ClearHeight = .7f;

        public AttackFootprint(float x, float depth, float halfWidth, float halfDepth, SpriteFactory.Kind mark, float facing = 1f, float lean = 0f)
        {
            X = x; Depth = depth; HalfWidth = halfWidth; HalfDepth = halfDepth; this.mark = mark; this.facing = facing; Lean = lean;
        }

        internal AttackFootprint At(float x, float depth) => new(x, depth, HalfWidth, HalfDepth, mark, facing, Lean);

        public float HalfWidthAt(float depth) => Lean == 0f ? HalfWidth : HalfWidth + Lean * Mathf.Clamp((Depth - depth) / HalfDepth, -1f, 1f);

        public static AttackFootprint Forward(float from, float to, float facing, float reach, float depth, float halfDepth, float minX, float maxX,
            SpriteFactory.Kind mark = SpriteFactory.Kind.ThreatArrow)
        {
            float back = Mathf.Clamp(from - facing * .2f, minX, maxX), front = Mathf.Clamp(to + facing * reach, minX, maxX);
            return new AttackFootprint((back + front) * .5f, depth, Mathf.Abs(front - back) * .5f, halfDepth, mark, facing);
        }

        public bool Contains(float x, float depth)
        {
            float dx = Mathf.Abs(x - X), dd = Mathf.Abs(depth - Depth);
            if (dx > HalfWidthAt(depth) || dd > HalfDepth) return false;
            if (!Elliptical) return true;
            float u = dx / HalfWidth, v = dd / HalfDepth;
            return u * u + v * v <= 1f;
        }

        public void Draw(SpriteRenderer sr, Color tint, float progress, bool active = false)
        {
            FloorDecal.Place(sr, mark, X, Depth, HalfWidth, HalfDepth, facing);
            sr.sortingOrder = DepthBody.Order(Depth + HalfDepth) - 8;
            // The tint alpha carries the clock in the ordinary LAN sprite snapshot as well.
            tint.a = active ? 1f : Mathf.Lerp(.36f, .9f, progress);
            sr.color = tint;
            sr.enabled = true;
            FloorDecal.FadeOnEnd(sr);   // the print fades out after the strike instead of popping away
        }

        /// An attack warning or target mark (not the prints under things lying on the floor).
        internal static bool IsMarker(string key) => FloorDecal.IsDecal(key) && key != "shape-" + nameof(SpriteFactory.Kind.PickupGlow);
        internal static void StyleReplica(SpriteRenderer sr, string key) => FloorDecal.StyleReplica(sr, key);
    }
}
