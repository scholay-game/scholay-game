using UnityEngine;

namespace ScholayGame
{
    internal static class BuckRecorderSpin
    {
        internal const float Release = .060f, Contact = .160f, Finish = .220f;
        internal static float RearGap(float heroX, float facing, float minX, float maxX)
        {
            float room = facing > 0f ? heroX-minX : maxX-heroX;
            return Mathf.Clamp(room + .32f, .32f, 2.36f);
        }
        internal static float RearX(float x, float facing, float minX, float maxX) =>
            x - Mathf.Sign(facing)*RearGap(x,facing,minX,maxX);
        internal static float RearDepth(float depth,float gap) =>
            depth + Mathf.Lerp(.95f,.10f,Mathf.InverseLerp(.32f,2.36f,gap));
        internal static float PoseTime(float age) => Mathf.Clamp(Mathf.Min(age, Finish-age), 0f, .090f);

        internal static Vector3 CenterAtPalm(Vector3 hand, float canonicalAngle, float facing, Vector2 scale)
        {
            // Pass under the centre of the closed prop at (80,37) in top-left native pixels.
            var offset = new Vector3(-2f * scale.x * facing / 100f, 8f * scale.y / 100f);
            return hand + Quaternion.Euler(0, 0, canonicalAngle*facing) * offset;
        }

        internal static Vector3 Arc(Vector3 start, Vector3 end, float t, float height)
        {
            float phase = Mathf.PI * Mathf.Clamp01(t);
            return Vector3.Lerp(start, end, .5f - .5f * Mathf.Cos(phase)) + Vector3.up * (height * Mathf.Sin(phase));
        }

        internal static void Apply(SpriteRenderer gun, Vector3 center, float canonicalAngle, float facing, int order)
        {
            var sprite = gun.sprite;
            if (!sprite) return;
            gun.flipX = facing < 0f;
            var angle = Quaternion.Euler(0, 0, canonicalAngle*facing);
            var size = gun.transform.lossyScale;
            // Texture centres use half-pixel coordinates. Keep the firearm's normal firing pivot intact.
            var offset = new Vector3((78.5f-sprite.pivot.x)*Mathf.Abs(size.x)*facing,
                (sprite.rect.height-29.5f-sprite.pivot.y)*Mathf.Abs(size.y),0) / sprite.pixelsPerUnit;
            gun.transform.SetPositionAndRotation(center-angle*offset, angle);
            gun.sortingOrder = order;
        }
    }
}
