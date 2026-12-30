using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public static class GameConst
    {
        public const float PPU = 100f; // pixels per unit; sprites are shown 1:1 at 1920x1080
    }

    /// Draws the far weapon, body, near weapon and gripping hand. A stock can tuck
    /// behind the body, and a sleeve weapon can cover the hand at its cuff.
    /// Facing left = negative X scale on this transform.
    [ExecuteAlways]
    public class LayeredCharacterView : MonoBehaviour
    {
        public LayeredClip clip;
        public WeaponData weapon;
        public HoldTable holds;
        [Min(0)] public int frame;
        public int sortingOrder;
        [Tooltip("Extra recoil rotation in degrees, added on top of the clip's angle.")]
        public float kickNear, kickFar;
        public Color farTint = new Color(0.78f, 0.78f, 0.78f, 1f);
        [Tooltip("False = weapon stowed (DNF gunner rule: the weapon only shows while attacking).")]
        public bool showWeapon = true;
        [Tooltip("Multiplies the weapon scale (used for the 0.05 s pop-in).")]
        public float weaponPop = 1f;
        public Color tint = Color.white;
        /// How much of tint's alpha is a cloak's doing (1 none): the body goes, its shadow on the floor stays (ContactShadow).
        internal float cloak = 1f;
        [Range(0, 1)] public float flash;
        /// What the flash turns the body to: white for a light wind-up or the hero's own signals, red for an enemy's heavy wind-up or an enraged boss.
        public Color flashColor = Color.white;
        [Tooltip("Optional material (Scholay/SpriteFlash). Each renderer gets its own copy in play mode.")]
        public Material material;
        MaterialPropertyBlock mpb;

        SpriteRenderer body, over, nearSprite, farSprite, behindBody;
        Transform nearPivot, farPivot;
        ChargeFeedback charge;
        [System.NonSerialized] public float chargeLift;   // a card's body holds its dart higher than her bow is (YamiPracticeCombat.HandRise)
        SpriteRenderer halo;   // GoldFlash

        internal void SetCharge(float progress, string hero = null)
        {
            if (!charge && progress >= 0f) charge = gameObject.AddComponent<ChargeFeedback>();
            if (charge) charge.SetProgress(this, progress, hero);
        }

        void OnEnable() { Live.Add(this); Build(); Apply(); }
        void OnDisable() => Live.Remove(this);
        void OnValidate() { if (isActiveAndEnabled) { Build(); Apply(); } }
        void LateUpdate() => Apply();

        void Build()
        {
            if (body) return;
            farPivot = Child("FarWeapon", transform);
            farSprite = Renderer("Sprite", farPivot);
            body = Renderer("Body", transform);
            nearPivot = Child("NearWeapon", transform);
            nearSprite = Renderer("Sprite", nearPivot);
            over = Renderer("Over", transform);
        }

        Transform Child(string n, Transform parent)
        {
            var t = parent.Find(n);
            if (!t) { t = new GameObject(n).transform; t.SetParent(parent, false); }
            return t;
        }

        SpriteRenderer Renderer(string n, Transform parent)
        {
            var t = Child(n, parent);
            var r = t.GetComponent<SpriteRenderer>();
            if (!r) r = t.gameObject.AddComponent<SpriteRenderer>();
            // one material instance per renderer: batch-mode captures mix up textures when sprites share a material
            if (Application.isPlaying) r.material = new Material(material ? material : r.sharedMaterial);
            return r;
        }

        /// The drawn layers, for the shadow that has the actor's own shape (Silhouette).
        internal void Layers(System.Collections.Generic.List<SpriteRenderer> into)
        {
            into.Add(body); into.Add(over); into.Add(nearSprite); into.Add(farSprite);
            if (behindBody) into.Add(behindBody);
        }

        public void Apply()
        {
            if (!body) Build();
            if (behindBody) behindBody.enabled = false;
            if (!clip || clip.FrameCount == 0)
            {
                body.sprite = over.sprite = nearSprite.sprite = farSprite.sprite = null;
                return;
            }
            int f = Mathf.Clamp(frame, 0, clip.FrameCount - 1);
            body.sprite = clip.body[f];
            over.sprite = clip.over.Length > f ? clip.over[f] : null;
            body.sortingOrder = sortingOrder;
            over.sortingOrder = sortingOrder + 2;
            body.color = over.color = tint;
            Place(clip.near, nearPivot, nearSprite, f, kickNear, sortingOrder + 1, tint);
            Place(clip.far, farPivot, farSprite, f, kickFar, sortingOrder - 1, farTint * tint);
            if (Application.isPlaying)
            {
                if (mpb == null) mpb = new MaterialPropertyBlock();
                var part = GoldFlash.Part(this, ref halo);
                foreach (var r in new[] { body, over, nearSprite, farSprite, behindBody })
                {
                    if (!r) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetFloat("_Flash", flash);
                    mpb.SetColor("_FlashColor", flashColor);
                    mpb.SetVector(GoldFlash.PartId, part);
                    r.SetPropertyBlock(mpb);
                }
            }
        }

        static readonly List<LayeredCharacterView> Live = new();
        static readonly int BodyId = Shader.PropertyToID("_Body"), UvRectId = Shader.PropertyToID("_UvRect");
        /// Per frame sprite: its place in the sheet, and how far its drawing reaches above and below its pivot (the feet).
        static readonly Dictionary<Sprite, (Vector4 uv, float top, float bottom)> Frames = new();
        float shadeTop;

        /// Enemies so dark that several standing together run into one dark lump: the line along their upper edges is this
        /// much brighter than everyone else's (1 = twice as bright). By clip name, so a co-op guest's copy has it too.
        internal static float BlackRim = .8f;
        static readonly string[] Black = { "shieldmech-", "netguard-", "scrubber-", "apeknight-foot-", "apeknight-fall", "apeknight-kneel", "apeknight-rise", "apeknight-guard", "apeknight-attack", "apeknight-leap", "apeknight-spin" };
        LayeredClip rimClip;
        bool black;

        internal static (Vector4 uv, float top, float bottom) FrameOf(Sprite s)
        {
            if (Frames.TryGetValue(s, out var f)) return f;
            float top = 0f, bottom = 0f;
            foreach (var v in s.vertices) { top = Mathf.Max(top, v.y); bottom = Mathf.Min(bottom, v.y); }   // the mesh follows the drawing
            var at = s.textureRect;
            float w = s.texture.width, h = s.texture.height;
            return Frames[s] = (new Vector4(at.xMin / w, at.yMin / h, at.xMax / w, at.yMax / h), top, bottom);
        }

        static readonly Dictionary<Sprite, Rect> Heads = new();
        /// Where the head of the picture shown now is, in the world: the top quarter of what is drawn, as wide as it is there.
        /// 猿骑士: everything above his knees, for a raised sabre or lance would be the whole top quarter.
        internal bool Head(out Rect at) => HeadOf(body, out at);
        internal static bool HeadOf(SpriteRenderer body, out Rect at)
        {
            at = default;
            if (!body || !body.enabled || !body.sprite) return false;
            var s = body.sprite;
            if (!Heads.TryGetValue(s, out var h))
            {
                float top = FrameOf(s).top, low = top * (s.name.StartsWith("apeknight-", System.StringComparison.Ordinal) ? .45f : .75f), left = 99f, right = -99f; var v = s.vertices; var t = s.triangles;
                for (int i = 0; i < t.Length; i += 3)
                    for (int k = 0; k < 3; k++)
                    {   // the drawing's own mesh, cut at `low`
                        Vector2 a = v[t[i + k]], b = v[t[i + (k + 1) % 3]];
                        if (a.y >= low) { left = Mathf.Min(left, a.x); right = Mathf.Max(right, a.x); }
                        if (a.y < low == b.y < low) continue;
                        float x = Mathf.Lerp(a.x, b.x, (low - a.y) / (b.y - a.y)); left = Mathf.Min(left, x); right = Mathf.Max(right, x);
                    }
                Heads[s] = h = left > right ? default : Rect.MinMaxRect(left, low, right, top);
            }
            Vector2 p = body.transform.TransformPoint(h.min), q = body.transform.TransformPoint(h.max);
            at = Rect.MinMaxRect(Mathf.Min(p.x, q.x), Mathf.Min(p.y, q.y), Mathf.Max(p.x, q.x), Mathf.Max(p.y, q.y));
            return h.height > 0f;
        }

        /// ActorLighting, once everything stands where it is drawn: tells each layer where the actor's feet are and how tall
        /// it is (foot shade), and where its frame lies in the sheet (rim).
        internal static void ShadeAll() { foreach (var v in Live) v.Shade(); }

        void Shade()
        {
            if (!body || !body.sprite) return;
            if (rimClip != clip) { rimClip = clip; black = clip && System.Array.Exists(Black, b => clip.id.StartsWith(b, System.StringComparison.Ordinal)); }
            // the height it has been drawn at lately: a raised arm does not move the shade, lying down does within a moment
            float top = FrameOf(body.sprite).top;
            shadeTop = shadeTop <= 0f ? top : Mathf.Lerp(shadeTop, top, 1f - Mathf.Exp(-4f * Time.deltaTime));
            float height = shadeTop * Mathf.Abs(transform.lossyScale.y);
            var at = new Vector4(transform.position.y, height > .05f ? 1f / height : 0f, 1f, black ? BlackRim : 0f);
            Shade(body, at); Shade(nearSprite, at); Shade(farSprite, at); Shade(behindBody, at);
            at.z = 0f;   // the gripping hand lies on the body: its edges are not the actor's
            Shade(over, at);
        }

        void Shade(SpriteRenderer r, Vector4 at)
        {
            if (!r || !r.enabled || !r.sprite) return;
            mpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetVector(BodyId, at);
            mpb.SetVector(UvRectId, FrameOf(r.sprite).uv);
            r.SetPropertyBlock(mpb);
        }

        /// Give all four layers their own copy of a material (e.g. Scholay/SpriteFlash for hit flashes).
        public void SetMaterial(Material m)
        {
            material = m;
            if (!body) Build();
            if (!m || !Application.isPlaying) return;
            foreach (var r in new[] { body, over, nearSprite, farSprite, behindBody })
                if (r) r.material = new Material(m);
        }

        /// Local position of the near hand (grip) in this frame, for effects; null when the clip has no weapon slot.
        public Vector3? GripWorld()
        {
            if (!clip || !clip.near.present) return null;
            int f = Mathf.Clamp(frame, 0, clip.FrameCount - 1);
            if (!clip.near.VisibleAt(f)) return null;
            return transform.TransformPoint(clip.near.grip[f]);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal Transform VisibleNearWeapon => nearSprite && nearSprite.enabled && showWeapon && weapon && clip ? nearSprite.transform : null;
#endif

        void Place(ProxyTrack track, Transform pivot, SpriteRenderer sr, int f, float kick, int order, Color tint)
        {
            bool on = weapon && showWeapon && track.VisibleAt(f);
            sr.enabled = on;
            if (!on) return;
            var hold = holds ? holds.Find(clip.id, weapon.HoldId) : null;
            float scale = (hold != null ? hold.scale : 1f) * weaponPop;
            pivot.localPosition = track.grip[f];
            pivot.localRotation = Quaternion.Euler(0, 0, track.angle[f] + (hold != null ? hold.angle : 0f) + kick);
            pivot.localScale = new Vector3(scale, scale, 1f);
            sr.transform.localPosition = hold != null
                ? new Vector3(hold.offsetPixels.x / GameConst.PPU, -hold.offsetPixels.y / GameConst.PPU, 0)
                : Vector3.zero;
            var look = clip.weaponVariant.Length > f ? weapon.Variant(clip.weaponVariant[f]) : weapon;
            if (sr == nearSprite && look.behindBody && look.inFront)
            {
                if (!behindBody) behindBody = Renderer("BehindBody", sr.transform);
                behindBody.sprite = look.behindBody;
                behindBody.sortingOrder = sortingOrder - 1;
                behindBody.color = tint;
                behindBody.enabled = true;
                sr.sprite = look.inFront;
            }
            else sr.sprite = look.sprite;
            sr.sortingOrder = sr == nearSprite && look.coversNearHand ? sortingOrder + 3 : order;
            sr.color = tint;
        }

        /// World-space firing direction of the near (or far) weapon, mirrored when facing left.
        public Vector2 AimDirection(bool far = false)
        {
            var pivot = far ? farPivot : nearPivot;
            if (!pivot) return Vector2.right * Mathf.Sign(transform.lossyScale.x);
            Vector2 r = pivot.rotation * Vector3.right;
            return new Vector2(r.x * Mathf.Sign(transform.lossyScale.x), r.y);
        }

        /// World position of the muzzle for "near" (default) or "far" weapon; null if no weapon there.
        public Vector3? MuzzleWorld(bool far = false)
        {
            if (!clip) return null;
            if (!far && clip.HasBakedWeapon)
                return transform.TransformPoint(clip.bakedMuzzle[Mathf.Clamp(frame, 0, clip.FrameCount - 1)]);
            if (!weapon) return null;
            var track = far ? clip.far : clip.near;
            if (!track.present) return null;
            return (far ? farSprite : nearSprite).transform.TransformPoint(weapon.muzzle);
        }
    }
}
