using UnityEngine;

namespace ScholayGame
{
    /// A glob a 显色巡检球 spits (Enemy.Spit.cs): it flies in an arc from its mouth onto the circle warned on the floor and
    /// is gone as it lands, when the circle (a Hazard) goes off in its splash and does the damage. It only shows the way:
    /// it hits nothing itself. Co-op guests see it fly (a shared FxClip following it).
    [DefaultExecutionOrder(30)]
    public class EnemyLob : MonoBehaviour
    {
        Vector3 from, to;
        float flight, apex, clock;
        int createdFrame;
        bool turns;

        internal static EnemyLob Throw(Transform parent, Vector3 from, Vector3 to, float flight, float apex, int order,
            string clip = "shot-acid", float width = .75f, bool turns = true)
        {
            var go = new GameObject("Enemy lob");
            go.transform.SetParent(parent, false);
            var l = go.AddComponent<EnemyLob>();
            l.from = from; l.to = to; l.flight = Mathf.Max(.05f, flight); l.apex = apex;
            l.turns = turns;   // false: it tumbles in its own frames (狄罚's chips)
            l.createdFrame = Time.frameCount;
            l.Place(0f);
            // the glob faces right like every library projectile; it turns along its arc (Place)
            FxClip.Play(clip, go.transform.position, order, width: width, loop: true, follow: go.transform, share: true);
            return l;
        }

        void Place(float t)
        {
            transform.position = Vector3.Lerp(from, to, t) + Vector3.up * (4f * apex * t * (1f - t));
            if (!turns) return;
            // the way it is going: along the line, rising at first and falling at the end
            var heading = (to - from) + Vector3.up * (4f * apex * (1f - 2f * t));
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || Time.frameCount == createdFrame) return;
            clock += dt;
            float t = Mathf.Clamp01(clock / flight);
            Place(t);
            if (t >= 1f) Destroy(gameObject);
        }
    }
}
