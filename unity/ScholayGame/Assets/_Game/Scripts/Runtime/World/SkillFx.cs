using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// Layered skill effects (planning/特效制作规范.md). A layer is a frame sequence in Resources/SkillFx/<id>/ with its
    /// anchor baked into the sprite pivot and <id>.json saying whether it is glow (added as light) or matter (rock, smoke,
    /// a ground decal, drawn over). A skill composes its effect from layers, timing and placing each one; this class only
    /// plays a layer: its frames at the layer's pace, then an optional hold on the last frame and a fade, then it is gone.
    internal sealed class SkillFx : MonoBehaviour
    {
        internal sealed class Layer
        {
            internal string id;
            internal Sprite[] frames;
            internal bool glow;
            internal float frameSeconds;
        }

        [Serializable] sealed class Meta { public string kind; public float frame_ms = 80f; }

        static readonly Dictionary<string, Layer> Cache = new();
        static readonly Dictionary<Sprite, string> Keys = new();   // frame -> skillfx-<id>-<index>, the name guests resolve
        static Material additive;

        internal static Layer Get(string id)
        {
            if (Cache.TryGetValue(id, out var layer)) return layer;
            var frames = Resources.LoadAll<Sprite>("SkillFx/" + id);
            Array.Sort(frames, (a, b) => string.CompareOrdinal(a.name, b.name));
            var json = Resources.Load<TextAsset>("SkillFx/" + id);
            var meta = json ? JsonUtility.FromJson<Meta>(json.text) : new Meta();
            layer = frames.Length == 0 ? null : new Layer
            {
                id = id, frames = frames, glow = meta.kind == "fx", frameSeconds = Mathf.Max(.02f, meta.frame_ms / 1000f)
            };
            for (int i = 0; i < frames.Length; i++) Keys[frames[i]] = $"{KeyPrefix}{id}-{i}";
            Cache[id] = layer;
            return layer;
        }

        internal const string KeyPrefix = "skillfx-";

        /// The name a replicated layer frame travels under (skillfx-<layer>-<index>), or null for any other sprite.
        internal static string KeyOf(Sprite sprite) => sprite && Keys.TryGetValue(sprite, out var key) ? key : null;

        /// A layer frame by that name, on a guest.
        internal static Sprite Resolve(string name)
        {
            if (!name.StartsWith(KeyPrefix, StringComparison.Ordinal)) return null;
            int dash = name.LastIndexOf('-');
            if (dash <= KeyPrefix.Length || !int.TryParse(name.Substring(dash + 1), out int i)) return null;
            var layer = Get(name.Substring(KeyPrefix.Length, dash - KeyPrefix.Length));
            return layer != null && i >= 0 && i < layer.frames.Length ? layer.frames[i] : null;
        }

        static Material Additive
        {
            get
            {
                if (additive) return additive;
                var shader = Shader.Find("Scholay/SkillFxAdditive");
                return shader ? additive = new Material(shader) : null;
            }
        }

        Layer layer;
        SpriteRenderer sr;
        float age, frameSeconds, hold, fade;
        int first, last;
        Color tint = Color.white;

        /// Plays a layer once with its anchor at pos. frameSeconds &lt;= 0 keeps the layer's own pace; first skips leading
        /// frames and stopAt ends early (the layer's brightest frame, say; -1 = its last); hold keeps the final frame that
        /// long, then it fades out over fade seconds. brightness tints the layer (below 1 darkens smoke or dims a glow).
        internal static SkillFx Play(string id, Vector3 pos, int order, bool flip = false, float frameSeconds = 0f,
            int first = 0, float hold = 0f, float fade = 0f, float brightness = 1f, int stopAt = -1)
        {
            var layer = Get(id);
            if (layer == null) return null;
            var go = new GameObject("SkillFx " + id);
            go.transform.position = pos;
            var fx = go.AddComponent<SkillFx>();
            fx.layer = layer;
            fx.sr = go.AddComponent<SpriteRenderer>();
            fx.sr.sortingOrder = order;
            fx.sr.flipX = flip;
            if (layer.glow && Additive) fx.sr.sharedMaterial = Additive;
            fx.frameSeconds = frameSeconds > 0f ? frameSeconds : layer.frameSeconds;
            fx.first = Mathf.Clamp(first, 0, layer.frames.Length - 1);
            fx.last = stopAt < 0 ? layer.frames.Length - 1 : Mathf.Clamp(stopAt, fx.first, layer.frames.Length - 1);
            fx.hold = hold; fx.fade = fade;
            fx.tint = new Color(brightness, brightness, brightness, 1f);
            fx.sr.color = fx.tint;
            fx.sr.sprite = layer.frames[fx.first];
            LanVisual.Track(fx);
            return fx;
        }

        void Update()
        {
            age += Time.deltaTime;   // scaled: hit-stop freezes the effect with everything else
            int count = last - first + 1;
            float run = count * frameSeconds;
            if (age < run)
            {
                sr.sprite = layer.frames[first + Mathf.Min(count - 1, (int)(age / frameSeconds))];
                return;
            }
            sr.sprite = layer.frames[last];
            float after = age - run - hold;
            if (after < 0f) return;
            if (fade <= 0f || after >= fade) { Destroy(gameObject); return; }
            var c = tint; c.a = 1f - after / fade;
            sr.color = c;
        }

        /// A short point light that flares and dies away: lava lighting up the floor and the fighters next to it.
        internal static void Flash(Vector3 pos, Color color, float radius, float intensity, float seconds,
                                   bool share = false, float peakAt = .15f, float flicker = 0f)
        {
            if (share) LanWorld.ShareLight(pos, color, radius, intensity, seconds, peakAt);
            var go = new GameObject("SkillFx light");
            go.transform.position = pos;
            var light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.pointLightOuterRadius = radius;
            light.pointLightInnerRadius = radius * .15f;
            light.falloffIntensity = .65f;
            light.color = color;
            light.intensity = 0;
            go.AddComponent<LightFade>().Init(light, intensity, seconds, peakAt, flicker);
            ActorLighting.Notice(light);
        }

        sealed class LightFade : MonoBehaviour
        {
            Light2D light;
            SpriteRenderer surface;
            float peak, seconds, peakAt, age, flicker, seed;
            internal void Init(Light2D l, float i, float s, float peakTime, float tremble = 0f)
            {
                flicker = tremble; seed = UnityEngine.Random.value * 100f;
                light = l;
                surface = RoomSpill.FlashSurface(l.transform, l.pointLightOuterRadius);
                peak = i; seconds = s; peakAt = Mathf.Clamp(peakTime, .01f, .99f);
            }
            void Update()
            {
                age += Time.deltaTime;
                float t = age / seconds;
                if (t >= 1f) { Destroy(gameObject); return; }
                light.intensity = peak * (t < peakAt ? t / peakAt : (1f - t) / (1f - peakAt));   // quick in, slow out
                if (flicker > 0f) light.intensity *= Mathf.Max(0f, 1f + flicker * (Mathf.PerlinNoise(seed, age * 26f) * 2f - 1f));   // a flame's tremble, not a smooth lamp
                var tint = light.color;
                tint.a = Mathf.Clamp01(light.intensity * .68f);
                surface.color = tint;
            }
        }
    }
}
