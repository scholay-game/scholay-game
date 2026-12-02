using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Drawn sprites for icons, props and projectiles, by name (game-assets/sprites/*.png, imported into Resources/Sprites).
    /// Returns null when a sprite hasn't been drawn yet, so callers can fall back to a procedural shape.
    public static class GameSprites
    {
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        public static Sprite Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (!cache.TryGetValue(id, out var s)) { s = Resources.Load<Sprite>("Sprites/" + id); cache[id] = s; }
            return s;
        }

        /// A world sprite of the given width (world units), or the procedural fallback shape of the given size.
        public static SpriteRenderer World(Transform parent, string name, string id, Vector3 pos, float width, Color color, int order,
                                           SpriteFactory.Kind fallback, Vector2 fallbackSize)
        {
            var sp = Get(id);
            var sr = WorldUtil.Rect(parent, name, pos, fallbackSize, color, order, fallback);
            if (sp)
            {
                sr.sprite = sp;
                float k = width / sp.bounds.size.x;
                sr.transform.localScale = new Vector3(k, k, 1f);
            }
            return sr;
        }

        /// Point an existing renderer at a drawn sprite (keeping the procedural one when there's none), sized to a width.
        public static bool Use(SpriteRenderer sr, string id, float width)
        {
            var sp = Get(id);
            if (!sp || !sr) return false;
            sr.sprite = sp;
            float k = width / sp.bounds.size.x;
            var s = sr.transform.localScale;
            sr.transform.localScale = new Vector3(k * Mathf.Sign(s.x == 0 ? 1 : s.x), k, 1f);
            return true;
        }
    }
}
