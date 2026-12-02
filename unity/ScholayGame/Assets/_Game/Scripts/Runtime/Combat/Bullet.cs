using UnityEngine;

namespace ScholayGame
{
    /// Horizontal projectile travelling along the shooter's depth line (DNF gunner style).
    /// Hits a target when it crosses the target's x range and the depths differ by at most depthTolerance.
    public class Bullet : MonoBehaviour
    {
        float vx, depth, life = 1.5f;
        WeaponFeel feel;

        public static Bullet Spawn(Vector3 muzzle, float direction, float depth, WeaponFeel feel)
        {
            var go = new GameObject("bullet");
            go.transform.position = muzzle;
            go.transform.rotation = Quaternion.Euler(0, 0, direction < 0 ? 180f : 0f);
            go.transform.localScale = Vector3.one * 1.4f;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteFactory.Get(SpriteFactory.Kind.Bullet);
            sr.sortingOrder = 1000 - Mathf.RoundToInt(depth * 100f) + 6;
            var b = go.AddComponent<Bullet>();
            b.vx = Mathf.Sign(direction) * feel.bulletSpeed;
            b.depth = depth;
            b.feel = feel;
            return b;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            float x0 = transform.position.x;
            transform.position += new Vector3(vx * dt, 0, 0);
            float x1 = transform.position.x;
            life -= dt;
            foreach (var h in Hittable.All)
            {
                if (Mathf.Abs(h.Depth - depth) > feel.depthTolerance) continue;
                // swept test on x so fast bullets never tunnel through
                float lo = Mathf.Min(x0, x1), hi = Mathf.Max(x0, x1);
                if (hi < h.X - h.halfWidth || lo > h.X + h.halfWidth) continue;
                float hitX = vx > 0 ? h.X - h.halfWidth : h.X + h.halfWidth;
                h.TakeHit(new Vector3(hitX, transform.position.y, 0), new Vector2(vx, 0), feel);
                Destroy(gameObject);
                return;
            }
            if (life <= 0) Destroy(gameObject);
        }
    }
}
