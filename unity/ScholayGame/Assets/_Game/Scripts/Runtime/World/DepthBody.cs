using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// DNF-style 2.5D position: x (left/right), depth (walking into / out of the screen) and
    /// height (jumping / being launched). Converts to a screen position and a draw order.
    /// Perspective: the room is seen from slightly above, so the back is drawn smaller than the front. One rule drives it all:
    /// Scale(depth) goes from 1 at the floor's front edge to FarScale at the back wall; a depth step covers screen height in
    /// proportion to it (ScreenY), the actors are drawn at that size (DepthScaleDriver) and PerspectiveFloor draws its rows
    /// with the same function, so a hero standing on a floor row is always the size of that row.
    /// Gameplay (hits, ranges, AI, LAN) stays in x / depth / height and is not affected.
    /// The floor is deeper than one screen shows: the camera follows the hero up and down (LevelDirector.CameraY).
    [ExecuteAlways]
    public class DepthBody : MonoBehaviour
    {
        /// The painted rooms show a floor ArtDepth deep with its front edge at ArtFloorY (image row 970 of a 1080 backdrop
        /// standing on y -5.4). PaintedRoom repeats the floor's last tile rows in front of that edge to make it MaxDepth deep.
        public const float ArtDepth = 3f, ArtFloorY = -4.3f;
        public const float DepthToScreen = 0.8f;  // average screen units per depth unit (the floor's total height / MaxDepth)
        public const float MinDepth = 0f, StandardDepth = 6f;
        /// The floor of the room being played (RoomSpace): StandardDepth deep in every room but the camp.
        public static float MaxDepth { get; private set; } = StandardDepth;
        /// How much floor PaintedRoom adds in front of the painted one, in world units.
        public const float ExtraFloor = (StandardDepth - ArtDepth) * DepthToScreen;
        public const float StandardFloorY = ArtFloorY - ExtraFloor;
        public static float FloorY { get; private set; } = StandardFloorY;   // world y of depth 0 (the front edge of the floor)

        /// Size of anything at the back wall relative to the front edge. Kept mild for a brawler: the back stays readable.
        public const float FarScale = 0.82f;
        static float Shrink = (1f - FarScale) / StandardDepth;   // scale lost per depth unit
        /// Screen units per depth unit at the front edge; chosen so the whole floor keeps its height (MaxDepth * DepthToScreen).
        static float FrontStep = DepthToScreen / (1f - 0.5f * (1f - FarScale));

        internal static void UseFloor(float floorY, float maxDepth)
        {
            FloorY = floorY; MaxDepth = maxDepth;
            Shrink = (1f - FarScale) / maxDepth;   // FrontStep is the same for every depth
        }

        /// Draw order of something standing at a depth: nearer = higher, 1000 at the front edge, 400 at the back wall.
        public static int Order(float depth) => 1000 - Mathf.RoundToInt(depth * (600f / MaxDepth));

        /// Drawing size at a depth: 1 at the front edge, FarScale at the back wall.
        public static float Scale(float depth) => 1f - Shrink * Mathf.Clamp(depth, MinDepth, MaxDepth);
        /// World y of the floor at a depth (steps get shorter toward the back, in step with Scale).
        public static float ScreenY(float depth) => FloorY + FrontStep * (depth - 0.5f * Shrink * depth * depth);
        /// Screen units one depth unit covers at this depth (for flat floor marks sized in depth units).
        public static float ScreenPerDepth(float depth) => FrontStep * Scale(depth);
        /// Inverse of ScreenY: the depth of the floor at a world y.
        public static float DepthAt(float y)
        {
            float o = (y - FloorY) / FrontStep, disc = 1f - 2f * Shrink * o;
            return disc <= 0f ? 1f / Shrink : (1f - Mathf.Sqrt(disc)) / Shrink;
        }

        /// A spot laid out for the old 3-deep floor (spawns, NPC marks, training targets), spread over the deeper one.
        public static float Stretch(float depth) => depth * (StandardDepth / ArtDepth);

        public static readonly List<DepthBody> All = new List<DepthBody>();

        public float x;
        [Min(MinDepth)] public float depth = 1f;
        [Min(0)] public float height;
        [System.NonSerialized] internal float seatLift;
        /// Standing on something that moves about over the floor (牛犀犀的公交车): how high it is. The shadow falls on it.
        [System.NonSerialized] internal float deckLift;
        [Tooltip("Shadow child that stays on the floor while jumping (optional).")]
        public Transform shadow;
        [Tooltip("Draw smaller toward the back (DepthScaleDriver). Off for things that size themselves.")]
        public bool perspectiveScale = true;
        // what DepthScaleDriver applied this frame, so it can hand the unscaled value back to gameplay code next frame
        [System.NonSerialized] internal Vector3 unscaledScale, drawnScale;
        [System.NonSerialized] internal bool scaled;

        /// Sorting order for this body: nearer = higher. Leaves room for layered sprites (+-5).
        public int SortingOrder => Order(depth);
        public Vector3 GroundPoint => new Vector3(x, ScreenY(depth), 0);
        /// What he stands on as drawn: the floor, or the deck over it. Dust and the like go here.
        internal Vector3 FeetPoint => GroundPoint + Vector3.up * deckLift;

        void OnEnable() { All.Add(this); DepthScaleDriver.Ensure(); }
        void OnDisable() { DepthScaleDriver.Restore(this); All.Remove(this); }

        void LateUpdate() => Sync();

        public void Sync()
        {
            depth = Mathf.Clamp(depth, MinDepth, MaxDepth);
            transform.position = GroundPoint + Vector3.up * (height + seatLift);
            if (shadow) shadow.position = GroundPoint + Vector3.up * (0.02f + deckLift);
        }

        /// Pull x/depth from the current transform (used when placing objects in the editor).
        public void FromTransform()
        {
            x = transform.position.x;
            depth = Mathf.Clamp(DepthAt(transform.position.y), MinDepth, MaxDepth);
            height = 0;
        }
    }

    /// Draws every DepthBody at its perspective size (DepthBody.Scale) without gameplay code ever seeing it: the scale is
    /// put on after all LateUpdates, just before rendering, and taken off before the next frame's Updates. If something
    /// rewrote a body's localScale in between (facing flips, hit squash), that value is kept as the new unscaled one.
    [DefaultExecutionOrder(-10000)]
    public class DepthScaleDriver : MonoBehaviour
    {
        static DepthScaleDriver instance;

        internal static void Ensure()
        {
            if (instance || !Application.isPlaying) return;
            var go = new GameObject("DepthScaleDriver") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            instance = go.AddComponent<DepthScaleDriver>();
            go.AddComponent<DepthScaleApply>();
        }

        /// Before any gameplay Update: hand back the unscaled localScale.
        void Update() { foreach (var b in DepthBody.All) Restore(b); }

        internal static void Restore(DepthBody b)
        {
            if (!b || !b.scaled) return;
            b.scaled = false;
            if (b.transform.localScale == b.drawnScale) b.transform.localScale = b.unscaledScale;
        }

        internal static void Apply()
        {
            foreach (var b in DepthBody.All)
            {
                if (!b || !b.perspectiveScale) continue;
                if (b.scaled) Restore(b);
                float f = DepthBody.Scale(b.depth);
                var t = b.transform;
                b.unscaledScale = t.localScale;
                b.drawnScale = new Vector3(b.unscaledScale.x * f, b.unscaledScale.y * f, b.unscaledScale.z);
                t.localScale = b.drawnScale;
                b.scaled = true;
            }
        }
    }

    /// The late half of DepthScaleDriver: runs after every other LateUpdate.
    [DefaultExecutionOrder(10000)]
    public class DepthScaleApply : MonoBehaviour
    {
        void LateUpdate() => DepthScaleDriver.Apply();
    }
}
