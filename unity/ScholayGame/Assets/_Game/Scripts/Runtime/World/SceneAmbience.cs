using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// Life for a painted room: 2D lights over the glowing paint (pulsing chambers, flickering monitors),
    /// ambient particles (dust, bubbles, steam, sparks) and a light post-processing pass (bloom, vignette, grade).
    /// Only scenery uses the lit sprite material. The actors' SpriteFlash shader gets its light from ActorLighting (the
    /// colour of the room's ground and the same lamps), so they sit in the room without going as dark as the paint.
    public static class SceneAmbience
    {
        public const float AmbientLight = 0.78f;   // global light under the room (1 = as painted)

        public static readonly Color Tone = new Color(0.9f, 1f, 0.97f);   // a cool, slightly teal room tone

        public static void Build(SceneArt art, Transform world, SpriteRenderer doorLamp)
        {
            var root = new GameObject("Ambience").transform;
            root.SetParent(world);
            ActorLighting.Attach(root, art.floorColor, art.space.width > 0f);

            foreach (var l in Object.FindObjectsByType<Light2D>(FindObjectsSortMode.None))
                if (l.lightType == Light2D.LightType.Global)
                {
                    bool place = art.space.width > 0f;   // painted with its own lamps and night: shown as it is
                    l.intensity = place ? art.space.ambient : AmbientLight;
                    l.color = place ? Color.white : Tone;
                }

            var glows = new List<GlowAnim>();
            int i = 0;
            foreach (var g in art.lights)
            {
                var point = PointLight(root, $"{(g.follow == SceneArt.Glow.StaysWithDoor ? "Stays" : "Glow")}_{g.mode}_{i}", g.pos, g.radius, g.color, g.intensity);
                RoomSpill.Build(point, g);
                var anim = point.gameObject.AddComponent<GlowAnim>();
                anim.Init(g.mode, g.intensity, i++ * 1.37f);
                glows.Add(anim);
                if (art.space.width <= 0f) continue;
                point.targetSortingLayers = new int[0];   // its glow is in the painting: it lights only the people (ActorLighting)
                if (g.mode != "fire") continue;
                var glow = PointLight(root, $"FireGlow_{i}", g.pos, g.radius, g.color, .3f);   // a fire also moves the light on the ground
                glow.gameObject.AddComponent<GroundGlow>();
                glow.gameObject.AddComponent<GlowAnim>().Init("ember", .3f, i * 1.37f);
            }
            if (doorLamp)
            {
                var lamp = PointLight(root, "DoorLampLight", doorLamp.transform.position, 1.3f, PaintedRoom.LampTone(doorLamp), 1.4f);
                lamp.gameObject.AddComponent<LampLight>().source = doorLamp;
            }

            foreach (var e in art.emitters)
            {
                var em = new GameObject("Emitter_" + e.kind).AddComponent<AmbientEmitter>();
                em.transform.SetParent(root);
                em.transform.position = e.pos;
                GlowAnim near = null;
                if (e.kind == "sparks")   // sparks make the nearest light jump
                    foreach (var g in glows)
                        if (!near || ((Vector2)g.transform.position - e.pos).sqrMagnitude < ((Vector2)near.transform.position - e.pos).sqrMagnitude) near = g;
                em.Init(e.kind, e.size, e.order, near);
            }

            BuildPostFx(root);
        }

        static Light2D PointLight(Transform parent, string name, Vector2 pos, float radius, Color color, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.position = pos;
            var l = go.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.pointLightOuterRadius = radius;
            l.pointLightInnerRadius = radius * 0.12f;
            l.falloffIntensity = 0.7f;
            l.color = color;
            l.intensity = intensity;
            return l;
        }

        static Bloom bloomNow;
        /// 光晕 on or off (GraphicsSettings).
        internal static bool GlowShown => bloomNow && bloomNow.active;
        internal static void ShowGlow(bool on) { if (bloomNow) bloomNow.active = on; }

        static void BuildPostFx(Transform parent)
        {
            var cam = Camera.main;
            if (!cam) return;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var vol = new GameObject("PostFX").AddComponent<Volume>();
            vol.transform.SetParent(parent);
            vol.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            vol.sharedProfile = profile;
            // threshold above 1: only light-boosted (HDR) pixels bloom, never the plain HUD or a white sprite
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.value = 1.0f;
            bloom.intensity.value = 1.3f;
            bloom.scatter.value = 0.62f;
            bloom.tint.value = new Color(0.85f, 1f, 0.97f);
            bloomNow = bloom;
            ShowGlow(GraphicsSettings.Glow);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.value = 0.2f;
            vig.smoothness.value = 0.5f;
            vig.color.value = new Color(0.03f, 0.09f, 0.08f);
            var grade = profile.Add<ColorAdjustments>(true);
            grade.contrast.value = 8f;
            grade.saturation.value = 6f;
        }

        // ---------------------------------------------------------------- soft sprites
        static Sprite soft, bubble, contact, ellipse;

        /// Grounded core with a soft edge that spreads as the caster rises.
        public static Sprite Contact => contact ? contact : contact = Named("shade-contact", 40, (r, _) =>
            1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.48f, 1f, r)));

        /// Radial falloff dot (dust, steam, glints).
        public static Sprite Soft => soft ? soft : soft = Named("shade-soft", 64, (r, _) => Mathf.Pow(Mathf.Clamp01(1f - r), 2.2f));

        /// A flat disc with a clear edge (FloorShadow).
        internal static Sprite Ellipse => ellipse ? ellipse : ellipse = Named("shade-ellipse", 128, (r, _) => Mathf.Clamp01((1f - r) * 32f));

        /// Thin bubble ring with a small highlight.
        public static Sprite Bubble => bubble ? bubble : bubble = MakeSprite(32, (r, a) =>
        {
            float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.82f) / 0.14f);
            float hi = r < 0.5f && Mathf.Abs(a - 2.3f) < 0.5f && r > 0.3f ? 0.9f : 0f;
            return Mathf.Max(ring * 0.9f, hi) + 0.12f * Mathf.Clamp01(1f - r);
        });

        /// The two shadows under shared things, by the names guests hear (LanVisual).
        internal static Sprite Resolve(string name) => name == "shade-contact" ? Contact : name == "shade-soft" ? Soft : name == "shade-ellipse" ? Ellipse : null;

        static Sprite Named(string name, int size, System.Func<float, float, float> alpha)
        {
            var sprite = MakeSprite(size, alpha);
            sprite.name = name;
            return sprite;
        }

        static Sprite MakeSprite(int size, System.Func<float, float, float> alpha)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy), ang = Mathf.Atan2(dy, dx);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(r > 1f ? 0f : alpha(r, ang)) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);   // 1 world unit wide
        }
    }

    /// Animates one glow light: slow breathing (pulse), unsteady screen light (flicker) or a faint shimmer (steady).
    public class GlowAnim : MonoBehaviour
    {
        Light2D l;
        string mode;
        float baseIntensity, phase, kick, dipUntil = -1f, nextDip;

        public void Init(string m, float intensity, float ph)
        {
            l = GetComponent<Light2D>();
            mode = m; baseIntensity = intensity; phase = ph;
            nextDip = 2f + (ph * 7.3f) % 6f;
        }

        /// A sudden brightening that fades out (sparks, discharges).
        public void Kick(float amount) => kick = Mathf.Max(kick, amount);

        void Update()
        {
            if (!l) return;
            float t = Time.time + phase, k;
            switch (mode)
            {
                case "pulse":
                    k = 0.72f + 0.28f * (0.5f + 0.5f * Mathf.Sin(t * 1.7f)) + 0.05f * Mathf.Sin(t * 5.3f);
                    break;
                case "flicker":
                    k = 0.86f + 0.14f * Mathf.PerlinNoise(t * 6f, phase);
                    if (Time.time >= nextDip) { dipUntil = Time.time + Random.Range(0.06f, 0.16f); nextDip = Time.time + Random.Range(3f, 8f); }
                    if (Time.time < dipUntil) k *= 0.45f;
                    break;
                case "still": k = 1f; break;
                case "fire": k = 0.78f + 0.34f * Mathf.PerlinNoise(t * 4.5f, phase); break;   // uneven, never dips out
                case "ember": k = Mathf.Max(0f, Mathf.PerlinNoise(t * 4.5f, phase) * 1.6f - .3f); break;
                default:
                    k = 0.95f + 0.05f * Mathf.Sin(t * 1.3f);
                    break;
            }
            kick = Mathf.MoveTowards(kick, 0f, Time.deltaTime * 4f);
            l.intensity = baseIntensity * k + kick;
        }
    }

    /// A light on the scenery only: ActorLighting leaves it out.
    public class GroundGlow : MonoBehaviour { }

    /// Keeps the exit lamp's light the same colour as the lamp sprite (red while locked, teal once open).
    public class LampLight : MonoBehaviour
    {
        public SpriteRenderer source;
        Light2D l;
        void Awake() => l = GetComponent<Light2D>();
        void LateUpdate()
        {
            if (!source || !l) return;
            l.enabled = source.enabled;   // no lamp where the room has no door (DoorPaint)
            var c = PaintedRoom.LampTone(source); c.a = 1f;
            l.color = c;
            l.intensity = 1.2f + 0.25f * Mathf.Sin(Time.time * 4f);
        }
    }

    /// Small pooled sprite particles for room ambience. Scaled time: freezes with hit-stop like everything else.
    public class AmbientEmitter : MonoBehaviour
    {
        class Mote { public SpriteRenderer sr; public Vector2 pos, vel; public float age, life, size0, size1, phase; public Color color; public bool alive; }

        string kind;
        Vector2 size;
        int order;
        GlowAnim kickLight;
        readonly List<Mote> motes = new List<Mote>();
        float timer;
        Transform cam;

        const float ViewHalfW = 10.6f, ViewBottom = -4.8f, ViewTop = 5.2f;

        public void Init(string k, Vector2 area, int sortingOrder, GlowAnim light)
        {
            kind = k; size = area; order = sortingOrder; kickLight = light;
            cam = Camera.main ? Camera.main.transform : null;
            if (kind == "dust")
            {   // persistent motes that wrap around the view: most behind the actors, a few big soft ones in front
                for (int i = 0; i < 46; i++)
                {
                    bool front = i >= 38;
                    var m = NewMote(SceneAmbience.Soft, front ? 2450 : -12);
                    m.alive = true;
                    m.pos = new Vector2(Random.Range(-ViewHalfW, ViewHalfW) + CamX, Random.Range(ViewBottom, ViewTop) + CamY);
                    m.vel = new Vector2(Random.Range(0.04f, 0.16f), Random.Range(-0.05f, 0.06f));
                    m.size0 = front ? Random.Range(0.16f, 0.28f) : Random.Range(0.06f, 0.13f);
                    m.color = front ? new Color(1f, 0.98f, 0.9f, 0.13f) : new Color(1f, 0.97f, 0.86f, Random.Range(0.25f, 0.55f));
                    m.phase = Random.Range(0f, 10f);
                }
            }
        }

        float CamX => cam ? cam.position.x : 0f;
        float CamY => cam ? cam.position.y : 0f;   // the camera follows the hero up and down the deep floor

        Mote NewMote(Sprite sprite, int sortingOrder)
        {
            var go = new GameObject("mote");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = sortingOrder;
            var m = new Mote { sr = sr };
            motes.Add(m);
            return m;
        }

        Mote Spawn(Sprite sprite)
        {
            foreach (var m in motes) if (!m.alive) { m.sr.sprite = sprite; m.alive = true; m.age = 0; m.sr.enabled = true; return m; }
            var n = NewMote(sprite, order);
            n.alive = true;
            return n;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector2 c = transform.position;
            timer -= GraphicsSettings.FewerParticles && kind != "sparks" ? dt * .5f : dt;
            switch (kind)
            {
                case "bubbles":
                    if (timer <= 0f)
                    {
                        timer = Random.Range(0.18f, 0.5f);
                        var m = Spawn(SceneAmbience.Bubble);
                        m.pos = c + new Vector2(Random.Range(-0.5f, 0.5f) * size.x, -size.y / 2f);
                        m.vel = new Vector2(0, Random.Range(0.45f, 0.85f));
                        m.life = size.y / m.vel.y;
                        m.size0 = Random.Range(0.05f, 0.11f); m.size1 = m.size0 * 1.25f;
                        m.color = new Color(0.86f, 1f, 0.97f, 0.85f);
                        m.phase = Random.Range(0f, 6f);
                    }
                    break;
                case "steam":
                    if (timer <= 0f)
                    {
                        timer = Random.Range(0.25f, 0.5f);
                        var m = Spawn(SceneAmbience.Soft);
                        m.pos = c + new Vector2(Random.Range(-0.5f, 0.5f) * size.x, 0);
                        m.vel = new Vector2(Random.Range(-0.06f, 0.1f), Random.Range(0.25f, 0.45f));
                        m.life = Random.Range(1.6f, 2.4f);
                        m.size0 = Random.Range(0.18f, 0.28f); m.size1 = m.size0 * 3.2f;
                        m.color = new Color(0.92f, 0.98f, 0.96f, 0.22f);
                        m.phase = Random.Range(0f, 6f);
                    }
                    break;
                case "sparks":
                    if (timer <= 0f)
                    {
                        timer = Random.Range(2.2f, 5f);
                        int n = GraphicsSettings.Some(Random.Range(7, 12));
                        for (int i = 0; i < n; i++)
                        {
                            var m = Spawn(SceneAmbience.Soft);
                            m.pos = c + new Vector2(Random.Range(-0.5f, 0.5f) * size.x, Random.Range(-0.5f, 0.5f) * size.y);
                            m.vel = Random.insideUnitCircle.normalized * Random.Range(1.2f, 2.8f) + Vector2.up * 0.8f;
                            m.life = Random.Range(0.25f, 0.45f);
                            m.size0 = Random.Range(0.07f, 0.12f); m.size1 = 0.02f;
                            m.color = new Color(0.75f, 1f, 1f, 1f);
                            m.phase = -1f;   // marks gravity
                        }
                        if (kickLight) kickLight.Kick(1.6f);
                    }
                    break;
            }

            float camX = CamX, camY = CamY;
            int drawn = GraphicsSettings.Some(motes.Count), nth = 0;
            foreach (var m in motes)
            {
                if (!m.alive) continue;
                if (kind == "dust")
                {
                    bool show = nth++ % 2 == 0 || drawn == motes.Count;   // every other one: the few big ones in front thin out too
                    if (m.sr.enabled != show) m.sr.enabled = show;
                    if (!show) continue;
                    m.pos += (m.vel + new Vector2(0, 0.05f * Mathf.Sin(Time.time * 0.7f + m.phase))) * dt;
                    if (m.pos.x > camX + ViewHalfW) m.pos.x -= 2 * ViewHalfW;
                    if (m.pos.x < camX - ViewHalfW) m.pos.x += 2 * ViewHalfW;
                    if (m.pos.y > camY + ViewTop) m.pos.y -= ViewTop - ViewBottom;
                    if (m.pos.y < camY + ViewBottom) m.pos.y += ViewTop - ViewBottom;
                    float tw = 0.65f + 0.35f * Mathf.Sin(Time.time * 1.3f + m.phase * 3f);
                    Apply(m, m.size0, m.color.a * tw);
                    continue;
                }
                m.age += dt;
                if (m.age >= m.life) { m.alive = false; m.sr.enabled = false; continue; }
                float t = m.age / m.life;
                if (m.phase < 0f) m.vel.y -= 4f * dt;   // sparks fall
                else m.pos.x += 0.08f * Mathf.Sin(m.age * 7f + m.phase) * dt * 6f;   // bubbles / steam wobble
                m.pos += m.vel * dt;
                float fade = kind == "bubbles" ? (t < 0.8f ? 1f : (1f - t) / 0.2f) : (1f - t) * Mathf.Clamp01(t * 6f);
                if (kind == "sparks") fade = 1f - t * t;
                Apply(m, Mathf.Lerp(m.size0, m.size1, t), m.color.a * fade);
            }
        }

        static void Apply(Mote m, float s, float a)
        {
            m.sr.transform.position = new Vector3(m.pos.x, m.pos.y, 0);
            m.sr.transform.localScale = Vector3.one * s;
            var col = m.color; col.a = a;
            m.sr.color = col;
        }
    }
}
