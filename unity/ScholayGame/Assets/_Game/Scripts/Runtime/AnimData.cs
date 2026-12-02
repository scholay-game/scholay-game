using System;
using UnityEngine;

namespace ScholayGame
{
    /// Per-frame anchors for one weapon slot ("near" = in front of the body, "far" = behind it).
    /// Positions are in local units relative to the sprite pivot (feet), +x forward, +y up.
    [Serializable]
    public class ProxyTrack
    {
        public bool present;
        public Vector2[] grip = Array.Empty<Vector2>();       // where the weapon's grip pivot goes (rear hand)
        public Vector2[] frontGrip = Array.Empty<Vector2>();  // front hand, for two-handed weapons
        public float[] angle = Array.Empty<float>();          // degrees, + = aiming up
        public bool[] visible = Array.Empty<bool>();          // false = no weapon in this frame (empty = all visible)

        public bool VisibleAt(int f) => present && f < grip.Length && (visible.Length == 0 || visible[f]);
    }

    /// How a weapon sits in a given clip's hands (from game-assets/holds.json).
    [Serializable]
    public class HoldEntry
    {
        public string clip;
        public string weapon;
        public Vector2 offsetPixels;   // weapon-space pixels, +x forward, +y DOWN (same as the JSON)
        public float angle;
        public float scale = 1f;
    }
}
