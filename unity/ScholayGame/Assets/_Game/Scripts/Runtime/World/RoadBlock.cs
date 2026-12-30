using UnityEngine;

namespace ScholayGame
{
    /// The road barriers at a room's right end (主创 12-22:「凡是门上带标的， 边上要用路障封路， 门要打开」): painted into the end
    /// (SideWay.Painted, scripts/side_ends.py). Nobody walks past them, or stands before them where they would be drawn over them.
    [DefaultExecutionOrder(95)]   // after everything that moves a body, WalkGuard too
    internal sealed class RoadBlock : MonoBehaviour
    {
        const float AtDoor = 1.9f, AtFront = 2.3f;   // how far from the room's end the way is closed, at the back wall and in front

        internal static void Lay(Transform world)
        {
            if (!SideWay.Barred) return;
            var go = new GameObject("RoadBlock");
            go.transform.SetParent(world, false);
            go.AddComponent<RoadBlock>();
        }

        static void Hold(DepthBody body)
        {
            if (!body || body.seatLift > .5f) return;   // up on 牛犀犀's 公交车: over them
            float to = LevelDirector.RoomMaxX - Mathf.Lerp(AtFront, AtDoor, Mathf.InverseLerp(DepthBody.MaxDepth - 2f, DepthBody.MaxDepth, body.depth));
            if (body.x > to) body.x = to;
        }

        void Update()
        {
            foreach (var hero in FindObjectsByType<PlayerController>(FindObjectsSortMode.None)) Hold(hero.Body);
            foreach (var enemy in FindObjectsByType<Enemy>(FindObjectsSortMode.None)) if (!enemy.PastEnds) Hold(enemy.GetComponent<DepthBody>());
        }
    }
}
