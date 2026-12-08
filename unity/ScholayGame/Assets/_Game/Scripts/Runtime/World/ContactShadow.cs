using UnityEngine;

namespace ScholayGame
{
    [DefaultExecutionOrder(200)]
    internal sealed class ContactShadow : MonoBehaviour
    {
        DepthBody caster;
        SpriteRenderer contact, projection;
        Vector3 restScale;
        Color restColor;
        float width;

        internal void Init(DepthBody body, SpriteRenderer shadow, float worldWidth)
        {
            caster = body;
            contact = shadow;
            restColor = shadow.color;
            restScale = transform.localScale;
            width = worldWidth;
        }

        void LateUpdate()
        {
            if (!caster) return;
            float lift = Mathf.Clamp01(caster.height / 2.4f);
            transform.localScale = restScale * (1f + .38f * lift);
            var tint = restColor;
            tint.a *= 1f - .72f * lift;
            contact.color = tint;
            Vector2 foot = caster.GroundPoint;
            float strength = RoomSpill.GroundLight(foot, out var away);
            if (strength < .025f || !contact.enabled || contact.forceRenderingOff)
            {
                if (projection) projection.enabled = false;
                return;
            }
            if (!projection)
            {
                var go = new GameObject("Cast shadow");
                go.transform.SetParent(transform.parent, false);
                projection = go.AddComponent<SpriteRenderer>();
                projection.sharedMaterial = contact.sharedMaterial;
                projection.sprite = SceneAmbience.Soft;
                projection.sortingOrder = contact.sortingOrder - 1;
            }
            projection.enabled = true;
            float length = width * (.85f + .75f * Mathf.Clamp01(strength) + lift);
            var tr = projection.transform;
            tr.position = foot + away * length * .38f;
            tr.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(away.y, away.x) * Mathf.Rad2Deg);
            var size = projection.sprite.bounds.size;
            tr.localScale = new Vector3(length * 1.8f / size.x, width * (.66f + lift * .32f) / size.y, 1);
            projection.color = new Color(.06f, .08f, .075f, Mathf.Clamp01(strength) * (.65f - .30f * lift));
        }

        void OnDisable() { if (projection) projection.enabled = false; }
        void OnDestroy() { if (projection) Destroy(projection.gameObject); }
    }
}
