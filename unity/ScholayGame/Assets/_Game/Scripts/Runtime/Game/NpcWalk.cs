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

        readonly System.Collections.Generic.List<Vector2> way = new();
        Vector2 wayGoal;
        float rethinkAt;

        /// In a painted place with fences and houses: the next corner on the way to the goal.
        Vector2 Waypoint(WalkMap map, Vector2 goal)
        {
            var at = new Vector2(body.x, body.depth);
            if (way.Count == 0 || (goal - wayGoal).sqrMagnitude > .04f && Time.time >= rethinkAt)
            {
                wayGoal = goal; rethinkAt = Time.time + .5f;
                way.Clear(); way.AddRange(map.Path(at, goal));
                if (way.Count == 0) way.Add(at);
            }
            while (way.Count > 1 && (way[0] - at).sqrMagnitude < .0025f) way.RemoveAt(0);
            return way[0];
        }

        void Awake() => body = GetComponent<DepthBody>();

        void Update()
        {
            if (Target == null || !body) return;
            var goal = Target();
            goal.y = Mathf.Clamp(goal.y, DepthBody.MinDepth, DepthBody.MaxDepth);
            if (RoomSpace.Walk != null) goal = Waypoint(RoomSpace.Walk, goal);
            var to = new Vector2(goal.x - body.x, goal.y - body.depth);
            float distance = to.magnitude;
            float StopWithin = way.Count > 1 ? 0f : this.StopWithin;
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
