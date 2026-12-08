using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Small procedural sprites for placeholders and effects (no art needed yet).
    public static class SpriteFactory
    {
        public enum Kind { Square, Circle, Ring, Star, Bullet, Blob, ShotTracer, FistWave, ThreatEllipse, ThreatBox, ThreatArrow, ThreatCurrent, FloorTarget, ThreatAim, ThreatCrescent }
        static readonly Dictionary<Kind, Sprite> cache = new Dictionary<Kind, Sprite>();

        public static Sprite Get(Kind k)
        {
            if (cache.TryGetValue(k, out var s) && s) return s;
            s = Make(k);
            s.name = "shape-" + k;
            cache[k] = s;
            return s;
        }

        static Sprite Make(Kind k)
        {
            int w = 32, h = 32;
            if (k == Kind.Bullet) { w = 32; h = 8; }
            if (k == Kind.Blob) { w = 64; h = 56; }
            if (k == Kind.ShotTracer) { w = (int)GameConst.PPU; h = 4; }
            if (k == Kind.FistWave) { w = 64; h = 48; }
            if (k >= Kind.ThreatEllipse) { w = 256; h = 128; }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = Pixel(k, x + 0.5f, y + 0.5f, w, h);
            tex.SetPixels32(px);
            tex.Apply();
            var pivot = k == Kind.Blob ? new Vector2(0.5f, 0.02f) : new Vector2(0.5f, 0.5f);
            if (k == Kind.ShotTracer) pivot = new Vector2(1f, 0.5f); // the tip follows the actual pellet
            return Sprite.Create(tex, new Rect(0, 0, w, h), pivot, GameConst.PPU, 0,
                k >= Kind.ThreatEllipse ? SpriteMeshType.FullRect : SpriteMeshType.Tight);
        }

        static Color32 Pixel(Kind k, float x, float y, int w, int h)
        {
            var clear = new Color32(0, 0, 0, 0);
            var white = new Color32(255, 255, 255, 255);
            float cx = w / 2f, cy = h / 2f, dx = x - cx, dy = y - cy, r = Mathf.Sqrt(dx * dx + dy * dy);
            switch (k)
            {
                case Kind.Square: return white;
                case Kind.ThreatBox:
                case Kind.ThreatArrow:
                case Kind.ThreatCurrent:
                case Kind.ThreatEllipse:
                case Kind.FloorTarget:
                case Kind.ThreatAim:
                case Kind.ThreatCrescent:
                {
                    float u = Mathf.Abs(dx / cx), v = Mathf.Abs(dy / cy);
                    float edge = k == Kind.ThreatEllipse ? u * u + v * v : Mathf.Max(u, v);
                    if (edge > 1f) return clear;
                    return edge >= .93f ? white : new Color32(255, 255, 255, 125);
                }
                case Kind.FistWave:
                {
                    float bend = dy / cy;
                    float rim = x - (w * .8f - w * .42f * bend * bend);
                    if (rim >= -4f && rim <= 1f) return new Color32(255, 236, 165, 245);
                    if (Mathf.Abs(bend) < .8f && rim > -13f && rim < -9f) return new Color32(255, 128, 54, 210);
                    return clear;
                }
                case Kind.ShotTracer:
                {
                    float t = x / w;
                    if (t < 0.55f && Mathf.Abs(dy) > 1f) return clear;
                    return new Color32(255, 255, 255, (byte)Mathf.Lerp(95f, 255f, Mathf.Min(1f, 1.5f * t)));
                }
                case Kind.Circle: return r <= w / 2f ? white : clear;
                case Kind.Ring: return r <= w / 2f && r >= w / 2f - 3 ? white : clear;
                case Kind.Star:
                {
                    float a = Mathf.Atan2(dy, dx);
                    float lim = (w / 2f) * (0.45f + 0.55f * Mathf.Pow(Mathf.Abs(Mathf.Cos(a * 2f)), 6f));
                    return r <= lim ? white : clear;
                }
                case Kind.Bullet:
                {
                    // capsule: orange body, cream tip on the right
                    float ex = Mathf.Abs(dx) / (w / 2f), ey = Mathf.Abs(dy) / (h / 2f);
                    if (ex * ex * ex * ex + ey * ey > 1f) return clear;
                    if (x > w * 0.72f) return new Color32(255, 251, 232, 255);
                    return new Color32(255, 194, 116, 255);
                }
                case Kind.Blob:
                {
                    // placeholder "ink blob" target: dark outline, purple body, highlight, two eyes
                    float ex = dx / (w / 2f), ey = (y - h * 0.48f) / (h * 0.48f);
                    float d = ex * ex + ey * ey;
                    if (d > 1f) return clear;
                    if (d > 0.82f) return new Color32(41, 66, 61, 255);
                    float hx = (x - w * 0.34f) / 6f, hy = (y - h * 0.7f) / 2.5f;
                    if (hx * hx + hy * hy < 1f) return new Color32(220, 218, 236, 255);
                    foreach (var exx in new[] { w * 0.38f, w * 0.62f })
                    {
                        float ox = x - exx, oy = y - h * 0.42f;
                        if (ox * ox + oy * oy < 5f) return new Color32(35, 57, 50, 255);
                    }
                    return new Color32(109, 105, 133, 255);
                }
            }
            return clear;
        }
    }
}
