using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// How a thing lying in a room is drawn (the lead, 12-19: chests and items must sit in the room, not look pasted on): it
    /// takes the room's light with the actors' own material (ActorLighting, SpriteFlash), and a soft halo in its quality's
    /// colour follows its outline and breathes slowly. The shadow is WorldUtil.Shadow's, as for an actor.
    /// The halo is a picture of its own named halo-<sprite>, so co-op guests make the same one from the name (LanVisual).
    [DefaultExecutionOrder(10002)]   // after DepthScaleApply: the size it is drawn at
    internal sealed class ItemLook : MonoBehaviour
    {
        internal const string HaloPrefix = "halo-";
        /// The halo at its brightest for 传奇 and up (do itemhalo); lower qualities take a share of it.
        internal static float Halo = .5f;
        const float BreathSeconds = 3.2f, BreathDepth = .22f;

        static readonly int BodyId = Shader.PropertyToID("_Body");
        static readonly Dictionary<string, Sprite> halos = new();
        static MaterialPropertyBlock block;

        SpriteRenderer icon, halo;
        Color colour;
        float strength, seed;
        internal float Fade = 1f;

        /// Puts `icon` in the room's light. quality null: no halo.
        internal static ItemLook Dress(SpriteRenderer icon, string quality = null) =>
            Dress(icon, quality != null ? LanMenu.QualityColor(quality) : Color.clear, Share(quality));

        /// A thing without a quality: its own colour, a fainter halo.
        internal static ItemLook Dress(SpriteRenderer icon, Color colour, float strength)
        {
            if (ActorLighting.SharedMaterial) icon.sharedMaterial = ActorLighting.SharedMaterial;
            if (!icon.TryGetComponent(out ItemLook look)) look = icon.gameObject.AddComponent<ItemLook>();
            look.icon = icon;
            look.colour = colour;
            look.strength = strength;
            look.seed = Random.value * BreathSeconds;
            if (strength > 0f && !look.halo)
            {
                var go = new GameObject("halo");
                go.transform.SetParent(icon.transform, false);
                look.halo = go.AddComponent<SpriteRenderer>();
                Glow(look.halo);
                look.halo.color = Color.clear;
            }
            return look;
        }

        /// Draws `sr` as light added to the room, in its own colour, at 1 instead of the material's 1.6.
        internal static void Glow(SpriteRenderer sr)
        {
            if (!FxClip.Additive) return;
            sr.sharedMaterial = FxClip.Additive;
            var own = new MaterialPropertyBlock();
            sr.GetPropertyBlock(own);
            own.SetFloat("_Intensity", 1f);
            sr.SetPropertyBlock(own);
        }

        /// A thing without a quality (food, study piles): its halo is this much of a quality's.
        internal const float Plain = .4f;
        /// What a thing without a quality glows in: food its warm brown, money its gold.
        internal static readonly Color FoodColour = new Color32(0xF2, 0xB8, 0x6A, 0xFF), MoneyColour = new Color32(0xF2, 0xCC, 0x4B, 0xFF);

        /// A standing place on the floor under `root`: drawn smaller toward the back and with a shadow, both as an actor's.
        internal static DepthBody Stand(Transform root, string name, float x, float depth, float shadowWidth, float height = 0f, float reach = 2.4f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var body = go.AddComponent<DepthBody>();
            body.x = x; body.depth = depth; body.height = height;
            body.shadow = WorldUtil.Shadow(go.transform, shadowWidth);
            body.shadow.GetComponent<ContactShadow>().Reach = reach;
            body.Sync();
            return body;
        }

        internal static SpriteRenderer Picture(DepthBody body, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(body.transform, false);
            return go.AddComponent<SpriteRenderer>();
        }

        /// Puts a picture's foot on its standing place, wherever the sprite's pivot is.
        internal static void Rest(SpriteRenderer sr)
        {
            if (!sr.sprite) return;
            var box = sr.sprite.bounds;
            sr.transform.localPosition = new Vector3(0f, -(box.min.y + .05f * box.size.y) * sr.transform.localScale.y, 0f);
        }

        static float Share(string quality) => quality switch
        {
            null => 0f, "elite" => .6f, "epic" => .95f, "legend" => 1f, "holy" => .9f, "fallen" => 1.2f, _ => .4f
        };

        /// Darkens `sr` towards its foot and catches the room's light at its top edge, as an actor (SpriteFlash). The block also
        /// makes its colour and fade count: without one the batcher draws it white and solid.
        internal static void Tone(SpriteRenderer sr)
        {
            block ??= new MaterialPropertyBlock();
            sr.GetPropertyBlock(block);
            var box = sr.bounds;
            block.SetVector(BodyId, new Vector4(box.min.y, box.size.y > .05f ? 1f / box.size.y : 0f, 1f, 0f));
            sr.SetPropertyBlock(block);
        }

        void LateUpdate()
        {
            if (!icon || !icon.sprite) return;
            Tone(icon);
            if (!halo) return;
            halo.sprite = HaloOf(icon.sprite);
            halo.enabled = icon.enabled && halo.sprite;
            halo.sortingOrder = icon.sortingOrder - 1;
            float breath = 1f - BreathDepth * (.5f + .5f * Mathf.Sin((Time.time + seed) * Mathf.PI * 2f / BreathSeconds));
            var c = colour;
            c.a = Halo * strength * breath * Fade * icon.color.a;
            halo.color = c;
        }

        /// The halo of a shared picture by name, on a guest; null for any other name.
        internal static Sprite Resolve(string name) =>
            name.StartsWith(HaloPrefix, System.StringComparison.Ordinal) ? HaloOf(GameSprites.Get(name.Substring(HaloPrefix.Length))) : null;

        static Sprite HaloOf(Sprite of)
        {
            if (!of) return null;
            if (halos.TryGetValue(of.name, out var made) && made) return made;
            return halos[of.name] = Make(of);
        }

        /// The outline of `of` spread outwards and softened, white, with an empty middle: light at the edge, not a disc behind it.
        static Sprite Make(Sprite of)
        {
            const int Long = 72;   // art pixels on the longer side: soft anyway, and small enough to blur here once
            var rect = of.textureRect;
            float k = Long / Mathf.Max(rect.width, rect.height);
            int w = Mathf.Max(4, Mathf.RoundToInt(rect.width * k)), h = Mathf.Max(4, Mathf.RoundToInt(rect.height * k)), pad = 16;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            var tex = of.texture;
            Graphics.Blit(tex, rt, new Vector2(rect.width / tex.width, rect.height / tex.height), new Vector2(rect.x / tex.width, rect.y / tex.height));
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            var read = new Texture2D(w, h, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(rt);
            var shape = read.GetPixels32();
            Object.Destroy(read);

            int fw = w + pad * 2, fh = h + pad * 2;
            var near = new float[fw * fh];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) near[(y + pad) * fw + x + pad] = shape[y * w + x].a / 255f;
            var wide = (float[])near.Clone();
            for (int i = 0; i < 3; i++) { Blur(near, fw, fh, 1); Blur(wide, fw, fh, 4); }
            var px = new Color32[fw * fh];
            for (int i = 0; i < px.Length; i++)
            {   // bright at the edge, gone at the pad's end
                float a = Mathf.Clamp01(.55f * Mathf.Clamp01(near[i] * 1.6f) + .75f * wide[i]);
                px[i] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01((a - .015f) / .985f) * 255));
            }
            var picture = new Texture2D(fw, fh, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            picture.SetPixels32(px);
            picture.Apply();
            // laid over the icon: same middle, same world size
            var pivot = new Vector2((of.pivot.x * k + pad) / fw, (of.pivot.y * k + pad) / fh);
            var sprite = Sprite.Create(picture, new Rect(0, 0, fw, fh), pivot, of.pixelsPerUnit * k);
            sprite.name = HaloPrefix + of.name;
            return sprite;
        }

        static void Blur(float[] a, int w, int h, int r)
        {
            var b = new float[a.Length];
            float n = 1f / (2 * r + 1);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float s = 0f;
                    for (int d = -r; d <= r; d++) if (x + d >= 0 && x + d < w) s += a[y * w + x + d];
                    b[y * w + x] = s * n;
                }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float s = 0f;
                    for (int d = -r; d <= r; d++) if (y + d >= 0 && y + d < h) s += b[(y + d) * w + x];
                    a[y * w + x] = s * n;
                }
        }
    }
}
