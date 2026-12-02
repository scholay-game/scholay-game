using System;
using UnityEngine;

namespace ScholayGame
{
    /// Moves a story NPC across the floor: towards a point (and away for good if it should leave), or after someone,
    /// stopping a little short. Used for the meerkat children (out of the infirmary, around the camp) and the meerkats
    /// who see the heroes off on the third journey.
    public class NpcWalk : MonoBehaviour
    {
        /// Where to go, read every frame as (x, depth). Null: stand still.
        internal Func<Vector2> Target;
        internal float Speed = 3.2f, StopWithin;
        internal bool VanishAtEnd;

        DepthBody body;

        void Awake() => body = GetComponent<DepthBody>();

        void Update()
        {
            if (Target == null || !body) return;
            var goal = Target();
            goal.y = Mathf.Clamp(goal.y, DepthBody.MinDepth, DepthBody.MaxDepth);
            var to = new Vector2(goal.x - body.x, goal.y - body.depth);
            float distance = to.magnitude;
            if (distance <= Mathf.Max(StopWithin, 0.02f))
            {
                if (VanishAtEnd) Destroy(gameObject);
                return;
            }
            float step = Mathf.Min(Speed * Time.deltaTime, distance - StopWithin);
            var move = to / distance * step;
            body.x += move.x; body.depth += move.y;
            if (Mathf.Abs(move.x) > 0.0005f)
            {
                var s = transform.localScale;
                s.x = Mathf.Abs(s.x) * Mathf.Sign(move.x);
                transform.localScale = s;
            }
        }
    }
}
