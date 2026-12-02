using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Something bullets can hit, standing on the depth floor. Placeholder behaviour for the lab:
    /// knockback along x with spring-back, white hit flash, squash wobble, damage numbers.
    [RequireComponent(typeof(SpriteRenderer), typeof(DepthBody))]
    public class Hittable : MonoBehaviour
    {
        public static readonly List<Hittable> All = new List<Hittable>();

        public float halfWidth = 0.45f;
        public float bodyHeight = 0.9f;
        public float springBack = 3f;
        [Header("Stats (read-only at runtime)")]
        public int hits;
        public int totalDamage;

        SpriteRenderer sr;
        DepthBody body;
        MaterialPropertyBlock mpb;
        Vector3 baseScale;
        float homeX, knockX, knockV, flash, wobble, time;

        public float X => body.x;
        public float Depth => body.depth;
        public Vector3 Center => body.GroundPoint + Vector3.up * (body.height + bodyHeight * 0.5f);

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void Awake()
        {
            sr = GetComponent<SpriteRenderer>();
            body = GetComponent<DepthBody>();
            mpb = new MaterialPropertyBlock();
        }

        void Start()
        {
            homeX = body.x;
            baseScale = transform.localScale;
        }

        public void TakeHit(Vector3 point, Vector2 shotDir, WeaponFeel feel)
        {
            int dmg = Random.Range(feel.damageMin, feel.damageMax + 1);
            hits++;
            totalDamage += dmg;
            knockV = feel.knockback * Mathf.Sign(shotDir.x);
            flash = 0.08f;
            ApplyFlash(); // show the flash on the very frame of the hit, not one frame later
            wobble = 1f;
            GameFeel.Shake(feel.shakeOnHit, feel.shakeTime);
            Fx.Impact(point, shotDir, dmg > (feel.damageMin + feel.damageMax) / 2, sr.sortingOrder + 5);
            DamageNumbers.Show(Center + Vector3.up * 0.7f, dmg, dmg >= feel.damageMax - 2);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            time += dt;
            knockX += knockV * dt;
            knockV *= Mathf.Pow(0.002f, dt);
            knockX += (0 - knockX) * Mathf.Min(1, dt * springBack);
            body.x = homeX + knockX;
            sr.sortingOrder = body.SortingOrder;
            wobble = Mathf.Max(0, wobble - dt * 3f);
            float sq = 1f + Mathf.Sin(time * 40f) * 0.08f * wobble;
            transform.localScale = new Vector3(baseScale.x / sq, baseScale.y * sq, 1);

            flash -= Time.unscaledDeltaTime; // flash stays visible during hit-stop
            ApplyFlash();
        }

        void ApplyFlash()
        {
            sr.GetPropertyBlock(mpb);
            mpb.SetFloat("_Flash", flash > 0 ? 1f : 0f);
            sr.SetPropertyBlock(mpb);
        }
    }
}
