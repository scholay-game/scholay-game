using UnityEngine;

namespace ScholayGame
{
    /// Where melee summons stand so a pack fanned around one enemy does not collapse into a single sprite. The n-th
    /// summon on a target takes slot n: the near side, then the far side, then each side again one depth lane up and
    /// one down, then a step further out. Every slot stays inside the summon's reach.
    internal static class SummonSlots
    {
        // per ring: depth lane (strikes land within .26 of the target's depth) and how much further out it stands, so
        // a summon on another lane is also offset sideways and never hides straight behind the one in front
        static readonly float[] Lanes = { 0f, .21f, -.21f }, Steps = { 0f, .34f, .17f };

        /// clear: how far from the target's side the summon's feet stay (a long muzzle or a raised paw needs room).
        internal static Vector2 Around(Enemy target, int slot, float fromX, float reach, float clear = .2f)
        {
            float near = fromX <= target.X ? -1f : 1f;
            float side = slot % 2 == 0 ? near : -near;
            int ring = slot / 2, lane = ring % Lanes.Length;
            float gap = Mathf.Min(reach - .08f, target.halfWidth + clear + Steps[lane] + ring / Lanes.Length * .3f);
            return new Vector2(target.X + side * gap, target.Depth + Lanes[lane]);
        }

        /// Behind the owner while nothing is in range: two columns staggered in depth, each pair a step further back.
        internal static Vector2 Follow(float ownerX, float ownerDepth, float facing, int rank) =>
            new(ownerX - facing * (1.15f + rank / 2 * .62f), ownerDepth + (rank % 2 == 0 ? .14f : -.12f));
    }
}
