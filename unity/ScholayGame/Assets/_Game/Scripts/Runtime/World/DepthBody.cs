using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// DNF-style 2.5D position: x (left/right), depth (walking into / out of the screen) and
    /// height (jumping / being launched). Converts to a screen position and a draw order.
    /// Spec: screenY = floorY + depth * DepthToScreen + height; nearer (smaller depth) draws in front.
    /// The floor is deeper than one screen shows: the camera follows the hero up and down (LevelDirector.CameraY).
    [ExecuteAlways]
    public class DepthBody : MonoBehaviour
    {
        /// The painted rooms show a floor ArtDepth deep with its front edge at ArtFloorY (image row 970 of a 1080 backdrop
        /// standing on y -5.4). PaintedRoom repeats the floor's last tile rows in front of that edge to make it MaxDepth deep.
        public const float ArtDepth = 3f, ArtFloorY = -4.3f;
        public const float DepthToScreen = 0.8f;  // screen units per depth unit
        public const float MinDepth = 0f, MaxDepth = 6f;
        /// How much floor PaintedRoom adds in front of the painted one, in world units.
        public const float ExtraFloor = (MaxDepth - ArtDepth) * DepthToScreen;
        public const float FloorY = ArtFloorY - ExtraFloor;   // world y of depth 0 (the front edge of the floor)

        /// A spot laid out for the old 3-deep floor (spawns, NPC marks, training targets), spread over the deeper one.
        public static float Stretch(float depth) => depth * (MaxDepth / ArtDepth);

        public static readonly List<DepthBody> All = new List<DepthBody>();

        public float x;
        [Range(MinDepth, MaxDepth)] public float depth = 1f;
        [Min(0)] public float height;
        [System.NonSerialized] internal float seatLift;
        [Tooltip("Shadow child that stays on the floor while jumping (optional).")]
        public Transform shadow;

        /// Sorting order for this body: nearer = higher. Leaves room for layered sprites (+-5).
        public int SortingOrder => 1000 - Mathf.RoundToInt(depth * 100f);
        public Vector3 GroundPoint => new Vector3(x, FloorY + depth * DepthToScreen, 0);

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void LateUpdate() => Sync();

        public void Sync()
        {
            depth = Mathf.Clamp(depth, MinDepth, MaxDepth);
            transform.position = GroundPoint + Vector3.up * (height + seatLift);
            if (shadow) shadow.position = GroundPoint + Vector3.up * 0.02f;
        }

        /// Pull x/depth from the current transform (used when placing objects in the editor).
        public void FromTransform()
        {
            x = transform.position.x;
            depth = Mathf.Clamp((transform.position.y - FloorY) / DepthToScreen, MinDepth, MaxDepth);
            height = 0;
        }
    }
}
