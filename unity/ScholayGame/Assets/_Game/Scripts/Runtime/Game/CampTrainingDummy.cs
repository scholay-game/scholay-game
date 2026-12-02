using UnityEngine;

namespace ScholayGame
{
    public sealed class CampTrainingDummy : MonoBehaviour
    {
        public const float WorldHeight = 1.55f;
        public string Label { get; private set; }
        Transform art;
        float struckAt = float.NegativeInfinity, lean;
        float launchVelocity;
        Enemy target;

        internal static CampTrainingDummy Spawn(Transform parent, string label, float x, float depth)
        {
            var go = new GameObject(label);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var dummy = go.AddComponent<CampTrainingDummy>();
            dummy.Label = label;
            dummy.target = go.AddComponent<Enemy>();
            dummy.target.InitTrainingTarget(dummy, x, depth);
            dummy.art = new GameObject("Wood").transform;
            dummy.art.SetParent(go.transform, false);
            var sr = dummy.art.gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = GameSprites.Get("camp-training-dummy");
            if (ActorLighting.SharedMaterial) sr.sharedMaterial = ActorLighting.SharedMaterial;
            if (sr.sprite) dummy.art.localScale = Vector3.one * (WorldHeight / sr.sprite.bounds.size.y);
            sr.sortingOrder = dummy.target.Body.SortingOrder;
            go.SetActive(true);
            return dummy;
        }

        internal void Receive(HitInfo hit)
        {
            if (!hit.tick)
            {
                struckAt = Time.time;
                if (hit.meleeFinisher && hit.type == HitType.Launch) launchVelocity = 7.6f;
                lean = (hit.dirX < 0 ? 1f : -1f) * (hit.big ? 14f : 8f);
                Fx.Impact(hit.point, new Vector2(hit.dirX, 0), hit.big, target.Body.SortingOrder + 5,
                    hit.meleeStyle, hit.meleeFinisher || hit.critical, hit.chargePower, hit.chargeAccent, hit.rhinoCell, hit.element, hit.critical);
                GameFeel.Shake(hit.shake, .1f);
            }
            DamageNumbers.Number(target.Center + Vector3.up * .45f, hit.damage, hit.big, hit.critical);
        }

        void Update()
        {
            if (launchVelocity != 0f || target.Height > 0f)
            {
                float dt = Time.deltaTime;
                target.Body.height = Mathf.Max(0f, target.Height + launchVelocity * dt - 12f * dt * dt);
                launchVelocity = target.Height > 0f ? launchVelocity - 24f * dt : 0f;
                target.Body.Sync();
            }
            float age = Time.time - struckAt;
            if (age < .36f)
                art.localRotation = Quaternion.Euler(0, 0, lean * Mathf.Sin(age * 36f) * Mathf.Exp(-13f * age));
            else if (art.localRotation != Quaternion.identity)
                art.localRotation = Quaternion.identity;
        }
    }
}
