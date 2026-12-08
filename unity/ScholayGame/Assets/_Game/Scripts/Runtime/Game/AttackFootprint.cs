using UnityEngine;

namespace ScholayGame
{
    /// All dimensions use the walkable floor, before projecting depth onto screen Y.
    internal readonly struct AttackFootprint
    {
        public readonly float X, Depth, HalfWidth, HalfDepth;
        readonly SpriteFactory.Kind mark;
        readonly float facing;
        public bool Elliptical => mark == SpriteFactory.Kind.ThreatEllipse;
        public const float ClearHeight = .7f;

        public AttackFootprint(float x, float depth, float halfWidth, float halfDepth, SpriteFactory.Kind mark, float facing = 1f)
        {
            X = x; Depth = depth; HalfWidth = halfWidth; HalfDepth = halfDepth; this.mark = mark; this.facing = facing;
        }

        public static AttackFootprint Forward(float from, float to, float facing, float reach, float depth, float halfDepth, float minX, float maxX,
            SpriteFactory.Kind mark = SpriteFactory.Kind.ThreatArrow)
        {
            float back = Mathf.Clamp(from - facing * .2f, minX, maxX), front = Mathf.Clamp(to + facing * reach, minX, maxX);
            return new AttackFootprint((back + front) * .5f, depth, Mathf.Abs(front - back) * .5f, halfDepth, mark, facing);
        }

        public bool Contains(float x, float depth)
        {
            float dx = Mathf.Abs(x - X), dd = Mathf.Abs(depth - Depth);
            if (dx > HalfWidth || dd > HalfDepth) return false;
            if (!Elliptical) return true;
            float u = dx / HalfWidth, v = dd / HalfDepth;
            return u * u + v * v <= 1f;
        }

        public void Draw(SpriteRenderer sr, Color tint, float progress, bool active = false)
        {
            FloorDecal.Place(sr, mark, X, Depth, HalfWidth, HalfDepth, facing);
            sr.sortingOrder = 1000 - Mathf.RoundToInt((Depth + HalfDepth) * 100f) - 8;
            // The tint alpha carries the clock in the ordinary LAN sprite snapshot as well.
            tint.a = active ? 1f : Mathf.Lerp(.36f, .9f, progress);
            sr.color = tint;
            sr.enabled = true;
        }

        internal static bool IsMarker(string key) => FloorDecal.IsDecal(key);
        internal static void StyleReplica(SpriteRenderer sr, string key) => FloorDecal.StyleReplica(sr, key);
    }
}
