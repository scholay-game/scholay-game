using UnityEngine;

namespace ScholayGame
{
    public partial class Enemy
    {
        const float MechStride = .95f;
        float trodden;
        int walkOrder;
        PlayerController walkTarget;
        float approachDistance, approachStartDepth;
        Vector2 walkVelocity; // fractions of maximum horizontal and depth speed

        void ResetApproach()
        {
            walkTarget = null;
            walkVelocity = Vector2.zero;
        }

        /// lineUp: hold the current distance and walk straight onto the target's depth line (a boss setting up a charge).
        void WalkToTarget(float reachX, float speedScale, float dt, bool lineUp = false)
        {
            float x = body.x, depth = body.depth, targetDepth = target.Body.depth;
            float dx = lineUp ? 0f : Mathf.Clamp(target.Body.x - facing * reachX, minX, maxX) - x;
            float gap = Mathf.Abs(dx);
            if (walkTarget != target || gap > approachDistance + 1f)
            {
                walkTarget = target;
                approachDistance = Mathf.Max(gap, .1f);
                approachStartDepth = depth;
            }

            // Aim a few strides ahead on one broad arc. Alternating flanks give a wave room to
            // spread. The curve tapers into the actual attack lane as the remaining gap closes.
            float stride = 1.65f + (walkOrder % 3) * .22f;
            float ahead = Mathf.Clamp01(1f - (gap - stride) / approachDistance);
            float width = (isBoss ? 1f : 1.45f) + (walkOrder % 3) * .22f;
            float flank = (walkOrder & 1) == 0 ? width : -width;
            float front = targetDepth - DepthBody.MinDepth, back = DepthBody.MaxDepth - targetDepth;
            float wall = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Min(front, back) / 1.65f);
            flank = Mathf.Lerp(flank, (front < back ? width : -width), wall);
            float aimDepth = Mathf.Lerp(approachStartDepth, targetDepth, ahead) + flank * (4f * ahead * (1f - ahead));
            if (lineUp) aimDepth = targetDepth;
            aimDepth = Mathf.Clamp(aimDepth, DepthBody.MinDepth, DepthBody.MaxDepth);

            float speedX = Mathf.Max(.001f, moveSpeed), speedD = Mathf.Max(.001f, depthSpeed);
            var steering = new Vector2(Mathf.Clamp(dx, -stride, stride) / speedX, (aimDepth - depth) / speedD);
            // Slow down within a quarter-second of the aiming point, especially at melee range.
            steering = Vector2.ClampMagnitude(steering * 4f, 1f);
            if (!isBoss)
            {
                float separation = Mathf.Lerp(.12f, .48f, Mathf.Clamp01(gap / 2f));
                steering = Vector2.ClampMagnitude(steering + SpaceFromNeighbours() * separation, 1f);
            }
            walkVelocity = Vector2.MoveTowards(walkVelocity, steering, (isBoss ? 3f : 4f) * dt);
            body.x = Mathf.Clamp(x + walkVelocity.x * moveSpeed * speedScale * dt, minX, maxX);
            body.depth = Mathf.Clamp(depth + walkVelocity.y * depthSpeed * speedScale * dt, DepthBody.MinDepth, DepthBody.MaxDepth);
            // a machine's tread, one a stride
            trodden += Mathf.Abs(body.x - x) + Mathf.Abs(body.depth - depth);
            if (trodden > MechStride && !isBoss && Mechanical(clipPrefix)) { trodden = 0f; GameAudio.Action(GameAudio.Cue.MechStep, body.x, isElite ? .85f : 1f); }
            anim.Play(Mathf.Abs(body.x - x) + Mathf.Abs(body.depth - depth) > .01f * dt ? move : idle);
        }

        Vector2 SpaceFromNeighbours()
        {
            Vector2 away = Vector2.zero;
            foreach (var other in All)
            {
                if (other == this || !other.Alive || !other.body) continue;
                var delta = new Vector2((body.x - other.body.x) / 1.15f, (body.depth - other.body.depth) / .7f);
                float distance = delta.magnitude;
                if (distance >= 1f) continue;
                if (distance < .001f) away.y += walkOrder < other.walkOrder ? -1f : 1f;
                else away += delta * ((1f - distance) / distance);
            }
            return Vector2.ClampMagnitude(away, 1f);
        }
    }
}
