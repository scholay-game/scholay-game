using UnityEngine;

namespace ScholayGame
{
    public sealed class CampTrainingDummy : MonoBehaviour
    {
        public const float WorldHeight = 1.6f;
        public string Label { get; private set; }
        Transform art;
        float struckAt = float.NegativeInfinity, lean;
        float launchVelocity;
        Enemy target;

        internal static string Art(int look) => "camp-dummy-" + (look + 1);   // drawn at their own size (100 px a unit), scaled by the depth they stand at
        internal int Look { get; private set; }

        internal static CampTrainingDummy Spawn(Transform parent, string label, float x, float depth, int look = 0)
        {
            var go = new GameObject(label);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var dummy = go.AddComponent<CampTrainingDummy>();
            dummy.Label = label; dummy.Look = look;
            dummy.target = go.AddComponent<Enemy>();
            dummy.target.InitTrainingTarget(dummy, x, depth);
            dummy.art = new GameObject("Wood").transform;
            dummy.art.SetParent(go.transform, false);
            var sr = dummy.art.gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = GameSprites.Get(Art(look));
            if (ActorLighting.SharedMaterial) sr.sharedMaterial = ActorLighting.SharedMaterial;
            if (sr.sprite) dummy.art.localScale = Vector3.one * (sr.sprite.rect.height / 100f / sr.sprite.bounds.size.y / DepthBody.Scale(depth));
            sr.sortingOrder = dummy.target.Body.SortingOrder;
            go.SetActive(true);
            return dummy;
        }

        internal void Receive(HitInfo hit)
        {
            bool slam = false; int by = DamageNumbers.By(hit.owner);
            if (!hit.tick)
            {
                struckAt = Time.time;
                if (hit.meleeFinisher && hit.type == HitType.Launch) launchVelocity = 7.6f;
                lean = (hit.dirX < 0 ? 1f : -1f) * (hit.big ? 14f : 8f);
                slam = Fx.Impact(hit.point, new Vector2(hit.dirX, 0), hit.big, target.Body.SortingOrder + 5,
                    hit.meleeStyle, hit.meleeFinisher || hit.critical, hit.chargePower, hit.chargeAccent, hit.rhinoCell, hit.element, hit.critical, burst: hit.chargeBurst, by: by);
                GameFeel.Shake(hit.shake, .1f);
            }
            // the readout shows whatever the setting says, like the rest only to the one who struck
            if (DamageNumbers.Mine(by)) DamageNumbers.Hit(GetInstanceID(), DamageNumbers.Over(target, hit.point, hit.dirX), hit.damage, DamageNumbers.Of(hit), hit.dirX, slam);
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
