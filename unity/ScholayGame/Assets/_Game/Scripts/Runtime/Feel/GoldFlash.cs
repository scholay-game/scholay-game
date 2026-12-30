using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 王子 wears black, so a flash over his whole body makes one flat lump of him (总台 12-22). His flashes light only what is
    /// gold on him: the mane, the cane and the trim (Scholay/SpriteFlash, _FlashPart). Mane is his own glow: the mane alone,
    /// with a halo behind the head. All of it follows from the clip, the frame and the flash, which a co-op guest has too.
    internal static class GoldFlash
    {
        internal static readonly int PartId = Shader.PropertyToID("_FlashPart");
        /// flashColor of the mane's glow: told from the other flashes by its alpha.
        internal static readonly Color Mane = new Color(1f, .8f, .22f, 0f);
        internal const string HaloName = "prince-halo";
        const float HeadRadius = .82f, HaloSize = 4.4f;

        // the middle of his head in each frame, from the feet, before his scale (measured on the sheets)
        static readonly Vector2 Standing = new(-.44f, 3.12f);
        static readonly Dictionary<string, Vector2[]> Heads = new()
        {
            ["prince-attack"] = new Vector2[] { new(-.44f, 3.12f), new(-.46f, 3.1f), new(-.42f, 2.92f), new(-.47f, 2.9f), new(-.5f, 2.88f), new(-.51f, 2.88f), new(-.35f, 2.78f), new(.28f, 2.46f), new(.2f, 2.48f) },
            ["prince-rise"] = new Vector2[] { new(.14f, 1.88f), new(-.02f, 2.12f), new(-.03f, 2.1f), new(-.02f, 2.12f), new(-.03f, 2.1f), new(.13f, 1.7f), new(.36f, 1.88f), new(.29f, 2.42f), new(-.01f, 2.94f), new(-.21f, 2.88f), new(-.31f, 3.18f), new(-.38f, 3.14f), new(-.33f, 3.2f) },
        };

        /// What the view's flash covers this frame (_FlashPart), and the halo behind the head while the mane glows.
        internal static Vector4 Part(LayeredCharacterView view, ref SpriteRenderer halo)
        {
            bool his = view.clip && view.clip.id != null && view.clip.id.StartsWith("prince-", System.StringComparison.Ordinal);
            bool mane = his && view.flash > 0f && view.flashColor.a < .5f;
            if (halo) halo.enabled = mane;
            if (!mane) return new Vector4(0f, 0f, 0f, his ? 1f : 0f);
            var at = Heads.TryGetValue(view.clip.id, out var frames) ? frames[Mathf.Clamp(view.frame, 0, frames.Length - 1)] : Standing;
            if (!halo)
            {
                halo = new GameObject("Halo").AddComponent<SpriteRenderer>();
                halo.transform.SetParent(view.transform, false);
                halo.sprite = Soft();
                if (FxClip.Additive) halo.sharedMaterial = FxClip.Additive;
            }
            halo.transform.localPosition = at;
            halo.transform.localScale = Vector3.one * HaloSize;
            halo.sortingOrder = view.sortingOrder - 2;
            // the same faint light throughout: it does not flare with the mane
            halo.color = new Color(1f, .7f, .28f, .19f * Mathf.Clamp01(view.flash / .06f) * view.tint.a);
            Vector2 head = view.transform.TransformPoint(at);
            return new Vector4(head.x, head.y, HeadRadius * Mathf.Abs(view.transform.lossyScale.y), 1f);
        }

        static Sprite soft;

        /// A round light one unit wide, fading out to its edge.
        static Sprite Soft()
        {
            if (soft) return soft;
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float d = Mathf.Clamp01(1f - new Vector2(x + .5f - N / 2, y + .5f - N / 2).magnitude / (N / 2));
                px[y * N + x] = new Color32(255, 255, 255, (byte)(255f * d * d));
            }
            tex.SetPixels32(px); tex.Apply();
            soft = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(.5f, .5f), N, 0, SpriteMeshType.FullRect);
            soft.name = HaloName;
            return soft;
        }
    }
}
