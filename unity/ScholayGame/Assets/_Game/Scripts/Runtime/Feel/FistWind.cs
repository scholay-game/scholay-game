using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // Painted as stepped pixel ribbons. The caller fits this canvas to the swing's world-space reach.
    internal static class FistWind
    {
        const int Width = 80, Height = 48, Count = 5;
        static readonly Dictionary<(MeleeFx.Path, bool), Sprite[]> cache = new();

        internal static Sprite[] Frames(MeleeFx.Path path, bool ember)
        {
            if (cache.TryGetValue((path, ember), out var frames) && frames[0]) return frames;
            frames = new Sprite[Count];
            for (int i = 0; i < Count; i++) frames[i] = Paint(path, ember, i);
            cache[(path, ember)] = frames;
            return frames;
        }

        static Sprite Paint(MeleeFx.Path path, bool ember, int frame)
        {
            var points = path switch
            {
                MeleeFx.Path.Downstroke => (new Vector2(.13f,.99f), new Vector2(.91f,1.04f), new Vector2(1f,.1f)),
                MeleeFx.Path.Upswing => (new Vector2(.1f,.06f), new Vector2(.90f,-.05f), new Vector2(1f,.98f)),
                MeleeFx.Path.Shoulder => (new Vector2(.03f,.72f), new Vector2(.90f,1.04f), new Vector2(1f,.31f)),
                MeleeFx.Path.LowSweep => (new Vector2(.05f,.82f), new Vector2(.55f,-.22f), new Vector2(1f,.48f)),
                MeleeFx.Path.Cross => (new Vector2(.02f,.22f), new Vector2(.65f,1.22f), new Vector2(1f,.51f)),
                _ => (new Vector2(.02f,.33f), new Vector2(.68f,.47f), new Vector2(1f,.66f))
            };
            Color32 shade = ember ? new Color32(125,55,36,245) : new Color32(60,68,78,232);
            Color32 edge = ember ? new Color32(255,164,53,255) : new Color32(167,190,201,255);
            Color32 core = ember ? new Color32(255,247,183,255) : new Color32(255,252,228,255);
            var pixels = new Color32[Width * Height];
            for (int ribbon = 2; ribbon >= 0; ribbon--)
            {
                float start = .03f + frame * .115f + ribbon * .09f;
                float end = 1f - ribbon * .075f;
                // Paint the outline of the whole ribbon before its fill; later path samples
                // must not paint over highlights from earlier samples on the same curve.
                for (int layer = 0; layer < (ribbon == 0 ? 3 : 2); layer++)
                for (int i = 0; i <= 180; i++)
                {
                    float u = i / 180f, t = Mathf.Lerp(start, end, u);
                    if (ribbon == 2 && u > .32f && u < .51f) continue;
                    Vector2 q = Vector2.Lerp(Vector2.Lerp(points.Item1, points.Item2, t),
                        Vector2.Lerp(points.Item2, points.Item3, t), t);
                    float offset = ribbon * (.145f - .07f * t);
                    q.y += path == MeleeFx.Path.Upswing ? offset : -offset;
                    int x = Mathf.RoundToInt(q.x * (Width - 2)), y = Mathf.RoundToInt(q.y * (Height - 1));
                    int r = Mathf.RoundToInt((ribbon == 0 ? 2.9f : 1.55f) * Mathf.Sin(Mathf.PI * u) * (1f - frame * .085f));
                    if (layer == 0) Dot(pixels, x, y - 1, r + 1, shade);
                    else if (layer == 1) Dot(pixels, x, y, r, edge);
                    else if (u > .12f) Dot(pixels, x, y + 1, Mathf.Max(0,r - 1), core);
                }
            }
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false) {filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp};
            texture.SetPixels32(pixels); texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0,0,Width,Height), new Vector2(.5f,.5f), GameConst.PPU, 0, SpriteMeshType.FullRect);
            sprite.name = "wind-" + path + "-" + frame;
            return sprite;
        }

        static void Dot(Color32[] pixels, int x, int y, int r, Color32 color)
        {
            for (int j = -r; j <= r; j++)
            for (int i = -r; i <= r; i++)
            {
                if (i*i + j*j > r*r + 1 || (uint)(x+i) >= Width || (uint)(y+j) >= Height) continue;
                pixels[(y+j)*Width + x+i] = color;
            }
        }
    }
}
