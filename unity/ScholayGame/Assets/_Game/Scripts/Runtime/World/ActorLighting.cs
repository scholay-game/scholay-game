using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// Lets the actors (Scholay/SpriteFlash: heroes, enemies, bosses) stand in the room's light instead of on top of it.
    /// The lead, 12-19: against the rooms the actors were too bright and vivid. They now take the colour of the room's own
    /// ground (SceneArt.floorColor) at one brightness in every room, a pull towards grey, the nearest lamps on top; from the
    /// waist down they darken, and their upper edges catch a thin line of the room's colour. Flashes, shots and effects are
    /// not dimmed. A room whose ground was not measured keeps the old light (the global light's tint, Amount of it).
    /// Runs after DepthScaleApply, so it sees every actor where and as large as it is drawn.
    [DefaultExecutionOrder(10001)]
    public class ActorLighting : MonoBehaviour
    {
        // all of them can be turned while playing: do actorlight / actorlum / actorlift / actorcap / actorchroma / actordesat / actorfoot / actorrim
        public static float Amount = 0.8f;   // share of the lamps' light the actors take (0 = no room light at all)
        public static float Level = 0.64f;   // the actors' brightness in a room (as seen: sRGB, 1 = as drawn)
        public static float Lift = 0.16f;    // added to Level in the darkest rooms, where a dark hero would sink into the ground
        public static float Cap = 1f;        // the most a room's lamps can light them, as a share of the light before 12-19
        public static float Chroma = 0.27f;  // how much of the ground's hue they take
        public static float Desat = 0.36f;   // pull towards grey
        public static float Foot = 0.34f;    // how much darker the feet are than the waist
        public static float Rim = 0.33f;     // brightness of the line along the upper edges

        static Material shared;
        /// A SpriteFlash material for plain sprites that should take the room light too (training dummies, props).
        public static Material SharedMaterial
        {
            get
            {
                if (shared) return shared;
                var shader = Shader.Find("Scholay/SpriteFlash");
                return shader ? shared = new Material(shader) : null;
            }
        }

        static Material puppet;
        /// The same, with everything drawn turned into the one yellow paper-and-red of 热烈's puppets (enemies she caught).
        public static Material PuppetMaterial
        {
            get
            {
                if (puppet || !SharedMaterial) return puppet;
                puppet = new Material(SharedMaterial) { name = "puppet" };
                puppet.SetFloat("_Puppet", 1f);
                return puppet;
            }
        }

        const int Max = 12, FlashRoom = 3;
        static readonly int AmbientId = Shader.PropertyToID("_ActorAmbient");
        static readonly int CapId = Shader.PropertyToID("_ActorCap");
        static readonly int DesatId = Shader.PropertyToID("_ActorDesat");
        static readonly int FootId = Shader.PropertyToID("_ActorFoot");
        static readonly int RimId = Shader.PropertyToID("_ActorRim");
        static readonly int CountId = Shader.PropertyToID("_ActorLightCount");
        static readonly int PosId = Shader.PropertyToID("_ActorLightPos");
        static readonly int ColId = Shader.PropertyToID("_ActorLightCol");

        readonly List<Light2D> lamps = new();
        readonly List<(Light2D lamp, float away)> lit = new();
        readonly HashSet<Light2D> flashes = new();   // effects' lights (Notice), not the room's
        readonly List<PlayerController> heroes = new();
        readonly Vector4[] pos = new Vector4[Max], col = new Vector4[Max];
        readonly Vector4[] footprints = new Vector4[Max], occlusion = new Vector4[Max];
        Light2D global;
        float rescanAt;

        static readonly List<ActorLighting> Live = new();

        Color floor;   // SceneArt.floorColor
        bool place;    // a whole painting (SceneArt.space), whose global light is not the rooms'

        public static void Attach(Transform room, Color floorColor, bool wholePainting = false)
        {
            if (!room.TryGetComponent<ActorLighting>(out var light)) light = room.gameObject.AddComponent<ActorLighting>();
            light.floor = floorColor; light.place = wholePainting;
        }

        static float Luma(Color c) => Mathf.Max(0.02f, 0.299f * c.r + 0.587f * c.g + 0.114f * c.b);

        /// The ground's hue, `chroma` of it, at brightness `level` (both sRGB).
        internal static Color Tint(Color ground, float chroma, float level)
        {
            var hue = Color.LerpUnclamped(Color.white, ground / Luma(ground), chroma);
            return hue * (level / Luma(hue));
        }

        /// A light that has just appeared, such as an effect's flash: it lights the actors from this frame on instead
        /// of from the next rescan, which could come after a short flash is already gone.
        public static void Notice(Light2D light)
        {
            if (!light || light.lightType != Light2D.LightType.Point) return;
            foreach (var a in Live)
            {
                a.flashes.Add(light);
                if (!a.lamps.Contains(light)) a.lamps.Add(light);
            }
        }

        void OnEnable() => Live.Add(this);

        void OnDisable()
        {
            Live.Remove(this);
            Shader.SetGlobalVector(AmbientId, Vector4.zero);
        }

        void Rescan()
        {
            lamps.Clear();
            global = null;
            foreach (var l in FindObjectsByType<Light2D>(FindObjectsSortMode.None))
                if (l.lightType == Light2D.LightType.Global) global = l;
                else if (l.lightType == Light2D.LightType.Point && !l.TryGetComponent<GroundGlow>(out _)) lamps.Add(l);
            heroes.Clear();
            heroes.AddRange(FindObjectsByType<PlayerController>(FindObjectsSortMode.None));
            rescanAt = Time.unscaledTime + 1f;   // lamps come and go with the room; a second is soon enough
        }

        void LateUpdate()
        {
            if (Time.unscaledTime >= rescanAt) Rescan();
            bool measured = floor.a > 0f;
            // the light every actor stood in before 12-19, whatever the room: no room lamp makes them brighter than that
            var old = Color.Lerp(Color.white, place ? SceneAmbience.Tone * SceneAmbience.AmbientLight : global ? global.color * global.intensity : Color.white, Amount);
            var amb = measured ? Tint(floor, Chroma, Level + Lift * Mathf.InverseLerp(.28f, .18f, Luma(floor))).linear
                               : old;
            Shader.SetGlobalFloat(CapId, measured ? Luma(old) * Cap : 100f);
            Shader.SetGlobalVector(AmbientId, new Vector4(amb.r, amb.g, amb.b, Mathf.Clamp01(Amount)));
            Shader.SetGlobalFloat(DesatId, measured ? Desat : 0.22f * Amount);
            Shader.SetGlobalFloat(FootId, Foot);
            Shader.SetGlobalVector(RimId, Rim > 0f ? (Vector4)Tint(measured ? floor : new Color(.9f, 1f, .97f), .9f, Rim) : Vector4.zero);
            LayeredCharacterView.ShadeAll();

            // of the lamps that reach the screen, the nearest to any hero; the freshest combat flashes keep FlashRoom of the places
            lamps.RemoveAll(l => !l);
            flashes.RemoveWhere(l => !l);
            lit.Clear();
            int flashing = 0;
            var cam = Camera.main;
            float middle = cam ? cam.transform.position.x : 0f, half = cam && cam.orthographic ? cam.orthographicSize * cam.aspect : float.MaxValue;
            view = cam && cam.orthographic ? new Rect(middle - half, cam.transform.position.y - cam.orthographicSize, 2f * half, 2f * cam.orthographicSize)
                                           : new Rect(-1e6f, -1e6f, 2e6f, 2e6f);
            foreach (var l in lamps)
            {
                if (!l.isActiveAndEnabled || l.intensity <= 0f || !Reaches(l, middle - half, middle + half)) continue;
                if (place && Mathf.Abs(l.transform.position.y - view.center.y) > view.height / 2f + l.pointLightOuterRadius) continue;
                lit.Add((l, FromHeroes(l)));
                if (flashes.Contains(l)) flashing++;
            }
            lit.Sort((a, b) => a.away.CompareTo(b.away));
            int roomLamps = Max - Mathf.Min(flashing, FlashRoom), flashRoom = Max - Mathf.Min(lit.Count - flashing, roomLamps), n = 0;
            foreach (var (l, _) in lit)
            {
                bool flash = flashes.Contains(l);
                if (flash ? flashRoom-- <= 0 : roomLamps-- <= 0) continue;
                var p = l.transform.position;
                pos[n] = new Vector4(p.x, p.y, l.pointLightOuterRadius, l.intensity);
                col[n] = new Vector4(l.color.r, l.color.g, l.color.b, flash ? 1f : 0f);
                if (l.TryGetComponent<PostLight>(out _))
                {   // a door post's lamp shows its colour on whoever stands beside it, above the cap, at a part of its strength
                    pos[n].w *= PostLamp.OnPeople;
                    col[n].w = 1f;
                }
                bool spills = RoomSpill.Find(l, out var field);
                footprints[n] = spills ? field.Footprint : Vector4.zero;
                occlusion[n++] = spills ? field.Occlusion : Vector4.zero;
            }
            Shader.SetGlobalFloat(CountId, n);
            Shader.SetGlobalVectorArray(PosId, pos);
            Shader.SetGlobalVectorArray(ColId, col);
            Shader.SetGlobalVectorArray("_ActorLightFootprint", footprints);
            Shader.SetGlobalVectorArray("_ActorLightOcclusion", occlusion);
        }

        /// Whether the lamp, or the pool it throws on the ground, lights anything between those two x.
        static bool Reaches(Light2D lamp, float left, float right)
        {
            float x = lamp.transform.position.x, r = lamp.pointLightOuterRadius, from = x - r, to = x + r;
            if (RoomSpill.Find(lamp, out var field))   // read each frame: a hanging lamp swings its pool along; z and w are half widths
            {
                Vector4 f = field.Footprint;
                from = Mathf.Min(from, x - f.z, f.x - f.w);
                to = Mathf.Max(to, x + f.z, f.x + f.w);
            }
            return to > left && from < right;
        }

        Rect view;   // what this machine's camera shows

        /// How far the lamp, or the pool it throws on the ground, is from the nearest hero (from the camera when there is none).
        float FromHeroes(Light2D lamp)
        {
            Vector2 p = lamp.transform.position;
            bool spills = RoomSpill.Find(lamp, out var field);
            float best = float.MaxValue;
            void Near(Vector2 c)
            {
                best = Mathf.Min(best, (p - c).sqrMagnitude);
                if (spills) best = Mathf.Min(best, ((Vector2)field.Footprint - c).sqrMagnitude);
            }
            foreach (var h in heroes)
                if (h && h.isActiveAndEnabled && (!place || view.Contains(h.transform.position))) Near(h.transform.position);   // the camp is too large to count who is out of sight
            if (best == float.MaxValue) Near(Camera.main ? (Vector2)Camera.main.transform.position : Vector2.zero);
            return best;
        }
    }
}
