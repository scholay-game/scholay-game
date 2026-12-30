using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Effects made with Unity's own particle system (主创 12-22: every other light effect is perfectly symmetric and looks
    /// unnatural; 打铁花 is the model). A prefab in Resources/FxParticles, played like an FxClip: Play(name, where, order).
    /// The prefab holds the look (how many, how fast, which rows of its frames); every play rolls its own dice, so no two
    /// are alike and none is a mirror image. Made by EditorTools.FxBurstPrefabs, checked by FxRenderCheck.
    /// Pixel rules: frames from a sheet, whole multiples of one texel size, never turned or scaled, no glow added.
    /// Finished ones go back to a pool. Co-op: share sends one small message and each guest rolls its own.
    public static class FxBurst
    {
        const string Folder = "FxParticles/";
        /// World size of one texel at ×1: two screen pixels at 1080p.
        public const float Texel = .02f;
        /// Off = the old symmetric effects (for comparing).
        public static bool On = true;
        /// The casting effects (主创 12-23): the spell flash, the charged J and a move's wind-up as particles in place of the
        /// round sheets. Off until the lead has seen them (dev action castfx).
        public static bool Cast = true;

        /// The spell flash at a point, in the caller's colour and about `width` across. False: play the old sheet.
        public static bool Flash(Vector3 pos, int order, float width, Color tint, bool share = false)
        {
            if (!Cast) return false;
            string name = width < 1.1f ? "cast-flash-s" : width < 2.8f ? "cast-flash" : "cast-flash-l";
            return Play(name, pos, order, light: Mathf.Clamp(width * .45f, .35f, 1.5f), glow: tint, share: share, tint: tint, flicker: .6f);
        }

        static readonly Dictionary<string, GameObject> Prefabs = new();
        static readonly Dictionary<string, Stack<FxBurstPlayer>> Pool = new();
        /// For tests: bursts now on screen.
        public static int Alive { get; internal set; }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        /// How often each was played on this machine.
        internal static readonly Dictionary<string, int> Played = new();
#endif

        /// left: the burst was drawn flying to the right, so this mirrors it. light > 0 flashes a point light of `glow`.
        /// angle: turned that many degrees (a burst drawn flying right). tint: dyes every particle. flicker > 0: the light
        /// trembles at random (each machine its own). follow + seconds: a looping one that stays on that thing, then stops.
        /// floor: the height on screen at which what it drops comes to lie (an empty shell).
        public static FxBurstPlayer Play(string name, Vector3 pos, int order, bool left = false, float light = 0f, Color? glow = null, bool share = false,
            float angle = 0f, Color? tint = null, float flicker = 0f, Transform follow = null, float seconds = 0f, float? floor = null)
        {
            if (!Prefabs.TryGetValue(name, out var prefab) || !prefab) Prefabs[name] = prefab = Resources.Load<GameObject>(Folder + name);
            if (!prefab) return null;
            if (!Pool.TryGetValue(name, out var idle)) Pool[name] = idle = new Stack<FxBurstPlayer>();
            FxBurstPlayer p = null;
            while (idle.Count > 0 && !p) p = idle.Pop();   // a scene change destroys what the pool held
            if (!p)
            {
                p = UnityEngine.Object.Instantiate(prefab).AddComponent<FxBurstPlayer>();
                p.Init(name, idle);
            }
            p.Begin(pos, order, left, angle, tint, follow, seconds, floor);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            Played[name] = Played.GetValueOrDefault(name) + 1;
#endif
            if (light > 0f) SkillFx.Flash(pos, glow ?? Fx.Orange, flicker > 0f ? 2.2f : 1.6f, light, seconds > 0f ? seconds : flicker > 0f ? .26f : .16f, share: share && flicker <= 0f, flicker: flicker);
            if (share && LanWorld.HostWorld)
                LanSession.Broadcast("world.burst", JsonUtility.ToJson(new Shared { epoch = LanSession.RoomEpoch, name = name, x = pos.x, y = pos.y, order = order, left = left, angle = angle,
                    tint = tint.HasValue ? ColorUtility.ToHtmlStringRGB(tint.Value) : "", light = flicker > 0f ? light : 0f, flicker = flicker, drop = floor.HasValue ? pos.y - floor.Value : 0f }));
            return p;
        }

        [Serializable] sealed class Shared { public int epoch, order; public string name, tint; public float x, y, angle, light, flicker, drop; public bool left; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            Alive = 0; Pool.Clear(); Cast = true;   // the casting effects as particles: on (主创 12-23 「够了」); dev: castfx v=0 for the old sheets
            // LAN playtests (scripts/lan_playtest.py with SCHOLAY_CAST_FX=1): every machine with the casting effects on, each burst a guest is sent in its log
            if (Array.Exists(Environment.GetCommandLineArgs(), a => a == "-lanTestCastFx")) Told = true;
            LanSession.Message -= Receive;
            LanSession.Message += Receive;
        }

        static bool Told;
        static void Receive(int seat, string kind, string json)
        {
            if (kind != "world.burst" || LanSession.IsHost || seat != 0 || !LanWorld.Current || !LanWorld.Ready) return;
            var s = JsonUtility.FromJson<Shared>(json);
            if (s.epoch != LanSession.RoomEpoch) return;
            if (Told) Debug.Log($"[LanTest] burst {s.name} tint={s.tint} angle={s.angle:0} light={s.light:0.00} flicker={s.flicker:0.00}");
            Color? tint = !string.IsNullOrEmpty(s.tint) && ColorUtility.TryParseHtmlString("#" + s.tint, out var c) ? c : null;
            Play(s.name, new Vector3(s.x, s.y, 0f), s.order, s.left, s.light, tint, angle: s.angle, tint: tint, flicker: s.flicker, floor: s.drop > 0f ? s.y - s.drop : null);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (Told) LanPlaytest.BurstSeen(s.x);
#endif
        }
    }

    /// One burst on screen: all its particle systems, started together and handed back when the last particle is gone.
    public sealed class FxBurstPlayer : MonoBehaviour
    {
        /// The child of a prefab that stands for the floor (EditorTools.FxCastPrefabs, bounce).
        public const string Ground = "floor";
        Transform ground;
        string id;
        Stack<FxBurstPlayer> home;
        ParticleSystem[] systems;
        ParticleSystemRenderer[] drawn;
        PixelBolt[] bolts;
        int[] layers;   // each system's own place in front of or behind the others
        ParticleSystem.MinMaxGradient[] inks;   // each system's own colour, for when no tint is asked
        float[] rates;
        ParticleSystem.Burst[][] bursts;   // as built, of the systems this starts itself
        bool thinned;
        Transform follow; Vector3 offset; float stopAt;
        bool counted, followed, waiting;

        internal void Init(string name, Stack<FxBurstPlayer> pool)
        {
            id = name; home = pool;
            gameObject.name = "FxBurst " + id;
            ground = transform.Find(Ground);
            systems = GetComponentsInChildren<ParticleSystem>(true);
            drawn = GetComponentsInChildren<ParticleSystemRenderer>(true);
            bolts = GetComponentsInChildren<PixelBolt>(true);
            layers = new int[drawn.Length];
            for (int i = 0; i < drawn.Length; i++) layers[i] = drawn[i].sortingOrder;
            inks = new ParticleSystem.MinMaxGradient[systems.Length]; rates = new float[systems.Length];
            for (int i = 0; i < systems.Length; i++) { inks[i] = systems[i].main.startColor; rates[i] = systems[i].emission.rateOverTime.constant; }
            bursts = new ParticleSystem.Burst[systems.Length][];
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i].transform.parent != transform) continue;   // a sub-emitter thins out with the particles that fire it
                bursts[i] = new ParticleSystem.Burst[systems[i].emission.burstCount];
                systems[i].emission.GetBursts(bursts[i]);
            }
        }

        /// 粒子 halved or whole (GraphicsSettings): each burst throws half as many, never none.
        void Thin(bool half)
        {
            if (half == thinned) return;
            thinned = half;
            for (int i = 0; i < systems.Length; i++)
            {
                if (bursts[i] == null) continue;
                var set = (ParticleSystem.Burst[])bursts[i].Clone();
                if (half)
                    for (int k = 0; k < set.Length; k++)
                    {
                        var c = set[k].count;
                        float low = c.mode == ParticleSystemCurveMode.TwoConstants ? c.constantMin : c.constant, high = c.constantMax;
                        set[k].count = c.mode == ParticleSystemCurveMode.TwoConstants
                            ? new ParticleSystem.MinMaxCurve(Mathf.Ceil(low * .5f), Mathf.Ceil(high * .5f)) : new ParticleSystem.MinMaxCurve(Mathf.Ceil(low * .5f));
                    }
                systems[i].emission.SetBursts(set);
            }
        }
        float Share(int i) => thinned && bursts[i] != null ? .5f : 1f;

        /// A looping one's place, how thick it comes (1 = as built) and its colour, while its owner holds it.
        public void Hold(Vector3 pos, float rate, Color? tint)
        {
            transform.position = pos;
            for (int i = 0; i < systems.Length; i++)
            {
                var e = systems[i].emission; e.rateOverTime = rates[i] * rate * Share(i);
                var m = systems[i].main; m.startColor = tint.HasValue ? tint.Value : inks[i];
            }
        }

        /// No more new particles; those in the air finish.
        public void End()
        {
            stopAt = 0f; followed = false;
            foreach (var s in systems) s.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        internal void Begin(Vector3 pos, int order, bool left, float angle = 0f, Color? tint = null, Transform stay = null, float seconds = 0f, float? floor = null)
        {
            follow = stay; followed = stay; offset = stay ? pos - stay.position : Vector3.zero; stopAt = seconds > 0f ? Time.time + seconds : 0f;
            // half a turn about the upright axis: the way it flies is mirrored, the pictures (always facing the camera) by flip
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, left ? 180f : 0f, angle));
            if (ground) ground.SetPositionAndRotation(new Vector3(pos.x, floor ?? pos.y - 50f, 0f), Quaternion.identity);
            gameObject.SetActive(true);
            Thin(GraphicsSettings.FewerParticles);
            for (int i = 0; i < drawn.Length; i++)
            {
                drawn[i].sortingOrder = order + layers[i];
                drawn[i].flip = new Vector3(left ? 1f : 0f, 0f, 0f);
            }
            for (int i = 0; i < systems.Length; i++)
            {
                var s = systems[i];
                // "~": an arc that points somewhere else every play, so no two bursts lean the same way
                if (s.name.StartsWith("~", StringComparison.Ordinal)) s.transform.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
                var m = s.main; m.startColor = tint.HasValue ? tint.Value : inks[i];
                // "^": a picture that points, turned with the burst (a flash out of a gun held down)
                if (s.name.StartsWith("^", StringComparison.Ordinal)) m.startRotation = (left ? angle : -angle) * Mathf.Deg2Rad;
                var e = s.emission; e.rateOverTime = rates[i] * Share(i);
                s.Clear(false);
                if (s.transform.parent == transform) s.Play(false);   // sub-emitters are fired by their parent
            }
            foreach (var b in bolts) b.Strike(order + 1);
            waiting = stay;   // out of the pool it would fill the way from where it was last: one frame at the new place first
            if (waiting) Emit(false);
            counted = true; FxBurst.Alive++;
        }

        void Update()
        {
            if (waiting) { waiting = false; Emit(true); }
            if (followed) { if (follow) transform.position = follow.position + offset; else End(); }
            if (stopAt > 0f && Time.time >= stopAt) End();
            foreach (var s in systems) if (s.IsAlive(false)) return;
            foreach (var b in bolts) if (b.Live) return;
            gameObject.SetActive(false);
            home.Push(this);
        }

        void Emit(bool on)
        {
            for (int i = 0; i < systems.Length; i++)
                if (bursts[i] is { Length: 0 }) { var e = systems[i].emission; e.enabled = on; }
        }

        void OnDisable() { if (counted) { counted = false; FxBurst.Alive--; } }
    }
}
