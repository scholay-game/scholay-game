using UnityEngine;

namespace ScholayGame
{
    /// Painted marks laid flat on the floor (enemy attack warnings, player landing markers), drawn in the floor's own
    /// perspective by the Scholay/GroundWarning shader: the mark is defined in x / depth, and each corner and pixel goes
    /// through the same rule as the actors and PerspectiveFloor (DepthBody.ScreenY / Scale, joints leaning toward the
    /// room centre when the room has a tiled perspective floor). The mark keeps its gameplay centre: at the centre's depth
    /// it is exactly as wide as the area that hits.
    /// Art: Resources/FloorDecals/*.png, generated top-down and tinted here (white = tint, charcoal = dark rim).
    /// The renderer's own transform stays the plain flat box (x, ScreenY(depth), size), so LAN replicas and culling work
    /// as before; the shader reads the area from the property block.
    internal static class FloorDecal
    {
        static Material material;
        /// Water and the damp round it: overlapping ones are drawn as one (each pixel of the floor once, by a stencil bit of its own).
        static Material water, wet;
        static MaterialPropertyBlock block;
        static readonly int AreaId = Shader.PropertyToID("_Area");
        static readonly int MarkId = Shader.PropertyToID("_Mark");
        static readonly int ArtId = Shader.PropertyToID("_DecalTex");
        static readonly int FloorId = Shader.PropertyToID("_FloorRule");
        static readonly int LeanId = Shader.PropertyToID("_FloorLean");
        static readonly Texture2D[] art = new Texture2D[21];

        /// Called by PerspectiveFloor: on a tiled floor the marks lean with its joints toward the vanishing point.
        internal static void SetLean(bool on, float centre)
        {
            leans = on; leanCentre = centre;
            Shader.SetGlobalVector(LeanId, new Vector4(on ? 1f : 0f, centre, 0f, 0f));
        }

        static bool leans;
        static float leanCentre;

        /// How far across a mark centred on (x, depth) a place on the floor lies, in the mark's own x-units: what the shader
        /// does for each pixel. For big marks with parts (狄罚's wheel); small ones hit by their plain shape.
        internal static float Across(float x, float depth, float atX, float atDepth)
        {
            float here = DepthBody.Scale(depth), there = DepthBody.Scale(atDepth);
            float drift = leans ? (x - leanCentre) * (there - here) : 0f;
            return (atX - x - drift) * here / there;
        }

        internal static void SetRule()
        {
            // ScreenY(d) = FloorY + FrontStep * (d - 0.5 * Shrink * d^2), Scale(d) = 1 - Shrink * d
            float shrink = (1f - DepthBody.FarScale) / DepthBody.MaxDepth;
            float frontStep = DepthBody.ScreenPerDepth(0f);
            Shader.SetGlobalVector(FloorId, new Vector4(DepthBody.FloorY, frontStep, shrink, DepthBody.MaxDepth));
        }

        static int Pattern(SpriteFactory.Kind kind) => kind switch
        {
            SpriteFactory.Kind.ThreatEllipse => 0,
            SpriteFactory.Kind.ThreatBox => 1,
            SpriteFactory.Kind.ThreatArrow => 2,
            SpriteFactory.Kind.ThreatCurrent => 3,
            SpriteFactory.Kind.ThreatAim => 5,
            SpriteFactory.Kind.ThreatCrescent => 6,
            SpriteFactory.Kind.Puddle => 7,
            SpriteFactory.Kind.DoorBack => 8,
            SpriteFactory.Kind.PickupGlow => 9,
            SpriteFactory.Kind.ChalkLine => 10,
            SpriteFactory.Kind.ChalkTick => 11,
            SpriteFactory.Kind.ThreatNet => 13,
            SpriteFactory.Kind.ThreatWheel => 14,
            SpriteFactory.Kind.ThreatWater => 15,
            SpriteFactory.Kind.ThreatWet => 16,
            SpriteFactory.Kind.ThreatBeam => 17,
            SpriteFactory.Kind.ThreatPlaster => 18,
            SpriteFactory.Kind.ThreatHoly => 19,
            SpriteFactory.Kind.ThreatDream => 20,
            _ => 4,
        };

        static readonly string[] ArtNames = { "enemy-circle", "enemy-band", "enemy-arrow", "enemy-current", "player-target", "enemy-aim", "enemy-crescent",
            "puddle", "door-back", "pickup-glow", "chalk-line", "chalk-tick", null /* 12: free, the shader knows the bosses' marks by 13 on */,
            "enemy-net", "enemy-wheel", "enemy-water", "enemy-wet", "enemy-beam", "enemy-plaster", "enemy-holy", "enemy-dream" };

        static Texture2D Art(int pattern)
        {
            var tex = art[pattern];
            if (tex) return tex;
            tex = Resources.Load<Texture2D>("FloorDecals/" + ArtNames[pattern]);
            if (!tex) return Texture2D.whiteTexture;
            tex.wrapMode = TextureWrapMode.Repeat;
            return art[pattern] = tex;
        }

        /// Attack warnings, target marks and the prints under things lying on the floor: the ones LAN guests restyle from a
        /// shared picture. The door mats and the firing line are drawn by every machine itself and are not in here.
        internal static bool IsDecal(string key) => key != null &&
            (key.StartsWith("shape-Threat", System.StringComparison.Ordinal) || key == "shape-" + nameof(SpriteFactory.Kind.FloorTarget) ||
             key == "shape-" + nameof(SpriteFactory.Kind.Puddle) || key == "shape-" + nameof(SpriteFactory.Kind.ChalkLine) ||
             key == "shape-" + nameof(SpriteFactory.Kind.PickupGlow));   // the print under gear, food and pods guests see (LanVisual)

        /// Hand the renderer to the floor shader for an area centred on (x, depth), halfWidth x-units by halfDepth depth-units.
        /// facing flips direction marks (charge arrows) and the start of the repeating band art.
        internal static void Style(SpriteRenderer sr, SpriteFactory.Kind kind, float x, float depth, float halfWidth, float halfDepth, float facing = 1f)
        {
            if (!material)
            {
                material = new Material(Resources.Load<Shader>("GroundWarning"));   // the rule it reads: RoomSpace.Use
                SetRule();
            }
            sr.sharedMaterial = kind == SpriteFactory.Kind.ThreatWater ? Once(ref water, 128) : kind == SpriteFactory.Kind.ThreatWet ? Once(ref wet, 64) : material;
            block ??= new MaterialPropertyBlock();
            block.Clear();
            int pattern = Pattern(kind);
            if (pattern == 6) facing = -facing;   // the crescent art opens to the right: its thick arc goes ahead, at the hero
            var tex = Art(pattern);
            block.SetTexture(ArtId, tex);
            block.SetVector(AreaId, new Vector4(x, depth, halfWidth * (facing < 0f ? -1f : 1f), halfDepth));
            block.SetVector(MarkId, new Vector4(pattern, (float)tex.width / Mathf.Max(1, tex.height), 0f, 0f));
            sr.SetPropertyBlock(block);
        }

        static Material Once(ref Material m, int bit)
        {
            if (m) return m;
            m = new Material(material);
            m.SetFloat("_Bit", bit); m.SetFloat("_Comp", (float)UnityEngine.Rendering.CompareFunction.NotEqual); m.SetFloat("_Pass", (float)UnityEngine.Rendering.StencilOp.Replace);
            return m;
        }

        /// Plain flat box transform for an area (what culling, sorting and LAN snapshots see).
        internal static void Place(SpriteRenderer sr, SpriteFactory.Kind kind, float x, float depth, float halfWidth, float halfDepth, float facing = 1f)
        {
            var sprite = SpriteFactory.Get(kind);
            sr.sprite = sprite;
            // a little larger than the area: the perspective shape is wider at its front edge
            float ppu = sprite.pixelsPerUnit;
            sr.transform.position = new Vector3(x, DepthBody.ScreenY(depth), sr.transform.position.z);
            sr.transform.localScale = new Vector3((facing < 0f ? -1f : 1f) * 2f * halfWidth * ppu / sprite.rect.width,
                2f * halfDepth * DepthBody.ScreenPerDepth(depth) * ppu / sprite.rect.height, 1f);
            Style(sr, kind, x, depth, halfWidth, halfDepth, facing);
        }

        /// A player landing / target marker on the floor. Halves default to a round mark (depth half = half the width).
        internal static void Target(SpriteRenderer sr, float x, float depth, float halfWidth, Color tint, float halfDepth = -1f)
        {
            if (halfDepth <= 0f) halfDepth = halfWidth * .5f;
            Place(sr, SpriteFactory.Kind.FloorTarget, x, depth, halfWidth, halfDepth);
            sr.color = tint;
            sr.enabled = true;
        }

        /// A friendly zone painted on the floor (door mat, pickup glow, the camp's firing line): the art tinted, alpha from
        /// the tint. A negative facing mirrors it (a door mat on the left wall points left).
        internal static void Zone(SpriteRenderer sr, SpriteFactory.Kind kind, float x, float depth, float halfWidth, float halfDepth,
                                  Color tint, float facing = 1f)
        {
            Place(sr, kind, x, depth, halfWidth, halfDepth, facing);
            sr.color = tint;
        }

        /// A new renderer under parent carrying a Zone.
        internal static SpriteRenderer NewZone(Transform parent, string name, SpriteFactory.Kind kind, float x, float depth,
                                               float halfWidth, float halfDepth, Color tint, int order, float facing = 1f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = order;
            Zone(sr, kind, x, depth, halfWidth, halfDepth, tint, facing);
            return sr;
        }

        /// The mark under a thing lying on the floor (gear, food, resource piles, prizes): a worn ring of paint printed on the
        /// floor in its perspective (FloorDecals/pickup-glow), matte, steady, tinted lightly by quality or kind (the lead,
        /// list 5 no. 5). Round on the floor: depth half = half the width on screen.
        internal static SpriteRenderer NewItemMark(Transform parent, float x, float depth, float halfWidth, Color colour, int order)
            => NewZone(parent, "mark", SpriteFactory.Kind.PickupGlow, x, depth, halfWidth, ItemHalfDepth(halfWidth, depth), ItemTint(colour), order);

        internal static float ItemHalfDepth(float halfWidth, float depth) => .5f * halfWidth / DepthBody.ScreenPerDepth(depth);

        /// A light wash of the colour: paint, not light.
        internal static Color ItemTint(Color colour, float alpha = .62f)
        {
            var c = Color.Lerp(colour, new Color(.5f, .5f, .5f), .25f); c.a = alpha;
            return c;
        }

        /// Keeps an enemy warning's print on the floor for a moment after it is switched off or removed, fading out, so it
        /// never pops away (the lead, 12-19: 消散的边缘要有过渡). Added once per renderer; the warning itself is untouched.
        internal static void FadeOnEnd(SpriteRenderer sr)
        {
            if (sr && !sr.GetComponent<EndFade>()) sr.gameObject.AddComponent<EndFade>();
        }

        internal const float FadeSeconds = .3f;

        sealed class EndFade : MonoBehaviour
        {
            static bool quitting;
            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
            static void Reset() { quitting = false; Application.quitting -= Quit; Application.quitting += Quit; }
            static void Quit() => quitting = true;

            SpriteRenderer sr;
            MaterialPropertyBlock last;
            Color tint;
            bool drawn;

            void Awake() => sr = GetComponent<SpriteRenderer>();

            void LateUpdate()
            {
                if (sr && sr.enabled)
                {
                    last ??= new MaterialPropertyBlock();
                    sr.GetPropertyBlock(last);
                    tint = sr.color;
                    drawn = true;
                }
                else if (drawn) Leave();
            }

            void OnDisable() { if (drawn) Leave(); }

            void Leave()
            {
                drawn = false;
                if (quitting || !Application.isPlaying || !sr || !sr.sprite || sr.forceRenderingOff || !gameObject.scene.isLoaded) return;
                var go = new GameObject("floor print fading");
                go.transform.SetParent(transform.parent, false);
                go.transform.SetPositionAndRotation(transform.position, transform.rotation);
                var parentScale = transform.parent ? transform.parent.lossyScale : Vector3.one;
                var ls = transform.lossyScale;
                go.transform.localScale = new Vector3(ls.x / Mathf.Max(1e-4f, parentScale.x), ls.y / Mathf.Max(1e-4f, parentScale.y), 1f);
                var g = go.AddComponent<SpriteRenderer>();
                g.sprite = sr.sprite; g.sharedMaterial = sr.sharedMaterial; g.flipX = sr.flipX;
                g.sortingLayerID = sr.sortingLayerID; g.sortingOrder = sr.sortingOrder;
                g.color = tint;
                go.AddComponent<Ghost>().Begin(last, tint);
            }
        }

        /// The fading copy left by EndFade. Its tint alpha is the warning's clock, so it fades through _Mark.z instead.
        internal sealed class Ghost : MonoBehaviour
        {
            SpriteRenderer sr;
            MaterialPropertyBlock print;
            float left = FadeSeconds;

            internal void Begin(MaterialPropertyBlock from, Color tint)
            {
                sr = GetComponent<SpriteRenderer>();
                print = new MaterialPropertyBlock();
                if (from != null)
                {
                    print.SetTexture(ArtId, from.GetTexture(ArtId) ? from.GetTexture(ArtId) : Texture2D.whiteTexture);
                    print.SetVector(AreaId, from.GetVector(AreaId));
                    print.SetVector(MarkId, from.GetVector(MarkId));
                }
                sr.color = tint;
                Paint();
            }

            void Update()
            {
                left -= Time.deltaTime;
                if (left <= 0f) { Destroy(gameObject); return; }   // no delayed Destroy: scene reloads hang on those
                Paint();
            }

            void Paint()
            {
                var mark = print.GetVector(MarkId);
                mark.z = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(left / FadeSeconds));
                print.SetVector(MarkId, mark);
                sr.SetPropertyBlock(print);
            }
        }

        static readonly System.Collections.Generic.Dictionary<string, Sprite> strips = new();

        /// A painted mark from Resources/FloorDecals as a plain sprite one world unit tall (strips laid along a path, arrow heads).
        internal static Sprite Strip(string name)
        {
            if (strips.TryGetValue(name, out var s) && s) return s;
            var tex = Resources.Load<Texture2D>("FloorDecals/" + name);
            if (!tex) return null;
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f), tex.height, 0, SpriteMeshType.FullRect);
            s.name = "strip-" + name;
            return strips[name] = s;
        }

        /// Lay a seamless strip (Resources/FloorDecals/name, tiling left to right) from one screen point to another, width
        /// world units across. Code only places, rotates and tiles it; the tint comes from sr.color.
        internal static bool Lay(SpriteRenderer sr, string name, Vector3 from, Vector3 to, float width)
        {
            var sprite = Strip(name);
            if (!sprite) return false;
            sr.sprite = sprite;
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.tileMode = SpriteTileMode.Continuous;
            Vector3 delta = to - from;
            float length = delta.magnitude;
            sr.transform.position = (from + to) * .5f;
            sr.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            sr.transform.localScale = new Vector3(width, width, 1f);
            sr.size = new Vector2(Mathf.Max(.01f, length / width), 1f);
            return true;
        }

        /// LAN guests receive the flat box transform; read the area back from it.
        internal static void StyleReplica(SpriteRenderer sr, string key)
        {
            if (!System.Enum.TryParse(key.Substring(6), out SpriteFactory.Kind kind) || !sr.sprite) return;
            var rect = sr.sprite.rect;
            var scale = sr.transform.lossyScale;
            var pos = sr.transform.position;
            float depth = DepthBody.DepthAt(pos.y);
            float halfWidth = Mathf.Abs(scale.x) * rect.width / (2f * sr.sprite.pixelsPerUnit);
            float halfDepth = Mathf.Abs(scale.y) * rect.height / (2f * sr.sprite.pixelsPerUnit) / DepthBody.ScreenPerDepth(depth);
            Style(sr, kind, pos.x, depth, halfWidth, halfDepth, scale.x < 0f ? -1f : 1f);
            if (key.StartsWith("shape-Threat", System.StringComparison.Ordinal)) FadeOnEnd(sr);
        }
    }
}
