using UnityEngine;

namespace ScholayGame
{
    /// One short-lived effect sprite: moves, falls, grows and fades, then destroys itself. It shows one still sprite,
    /// or the frames of a library clip (FxClip). Uses scaled time, so it freezes during hit-stop like everything else.
    public class FxParticle : MonoBehaviour
    {
        SpriteRenderer sr;
        float life, age, gravity, fadeDelay;
        Vector3 startScale, endScale;
        Vector2 vel;
        Color c0;
        Sprite[] frames;   // null: one still sprite
        int first, last;
        float frameSeconds;
        bool loopFrames;

        public void Init(SpriteRenderer r, float lifeSeconds, float size, float growTo, Vector2 velocity, float g)
        {
            sr = r; life = lifeSeconds; vel = velocity; gravity = g; c0 = r.color;
            float unit = r.sprite ? r.sprite.bounds.size.x : 0.32f;
            startScale = Vector3.one * (size / unit);
            endScale = Vector3.one * (growTo / unit);
            Apply();
        }

        /// Shows clip frames first..last for secondsPerFrame each, looping or then holding the last one, instead of one
        /// still sprite. The fade starts fadeFrom seconds in and runs to the end of the life. Call after Init.
        public void Animate(Sprite[] clipFrames, int from, int to, float secondsPerFrame, bool loop, float fadeFrom)
        {
            frames = clipFrames;
            first = from; last = to;
            frameSeconds = Mathf.Max(1e-4f, secondsPerFrame);
            loopFrames = loop;
            fadeDelay = Mathf.Min(fadeFrom, life);
            Apply();
        }

        /// Moves it to another sorting order (an effect that follows something moving in depth).
        public void Order(int order) { if (sr) sr.sortingOrder = order; }

        /// Flattens it vertically by k from now on (an effect lying on the floor). Call after Init.
        public void Squash(float k)
        {
            startScale.y *= k;
            endScale.y *= k;
            Apply();
        }

        /// Rides along with parent from now on, at the same world size.
        public void Follow(Transform parent)
        {
            transform.SetParent(parent, true);
            var s = parent.lossyScale;   // signed: a parent mirrored for facing must not mirror the effect again
            var k = new Vector3(1f / (Mathf.Abs(s.x) < 1e-4f ? 1e-4f : s.x), 1f / (Mathf.Abs(s.y) < 1e-4f ? 1e-4f : s.y), 1f);
            startScale = Vector3.Scale(startScale, k);
            endScale = Vector3.Scale(endScale, k);
            Apply();
        }

        public void FadeInPlace(SpriteRenderer renderer, float holdSeconds, float fadeSeconds)
        {
            sr = renderer;
            c0 = renderer.color;
            fadeDelay = holdSeconds;
            life = holdSeconds + fadeSeconds;
            startScale = endScale = transform.localScale;
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= life) { Destroy(gameObject); return; }
            vel.y -= gravity * Time.deltaTime;
            vel *= Mathf.Pow(0.2f, Time.deltaTime);
            transform.position += (Vector3)(vel * Time.deltaTime);
            Apply();
        }

        void Apply()
        {
            float t = age / life;   // an endless (looping) clip stays at its start size and never fades
            transform.localScale = Vector3.Lerp(startScale, endScale, t);
            float fade = Mathf.InverseLerp(fadeDelay, life, age);
            var c = c0; c.a = c0.a * (1f - fade * fade);
            sr.color = c;
            if (frames != null)
            {
                int n = last - first + 1, i = (int)(age / frameSeconds);
                sr.sprite = frames[first + (loopFrames ? i % n : Mathf.Min(i, n - 1))];
            }
        }
    }
}
