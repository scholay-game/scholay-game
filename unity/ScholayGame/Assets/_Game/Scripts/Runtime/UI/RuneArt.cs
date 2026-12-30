using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 符文石的小零件（主创 12-20）：局内、装备页、商人页共用的格子、血条框、地图框。Cut from two image2 sheets (selui-cell*, selui-slab*,
    /// selui-screen*, selui-great, selui-beast). Each call returns false / null while the art is missing, so the old look stays as the fallback.
    internal static class RuneArt
    {
        internal static readonly Color Pine = new Color32(96, 158, 130, 255), Ochre = new Color32(196, 78, 54, 255), Amber = new Color32(226, 162, 72, 255),
            Backdrop = new Color32(74, 98, 86, 255);

        internal static bool Ready => GameSprites.Get("selui-cell");

        /// `image` becomes the part; the part's own height is drawn as `height` units, what is longer than the part stretches between its corners.
        internal static bool Dress(Image image, string art, float height)
        {
            var sprite = GameSprites.Get(art);
            if (!sprite) return false;
            image.sprite = sprite;
            image.type = sprite.border == Vector4.zero ? Image.Type.Simple : Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = sprite.rect.height / Mathf.Max(1f, height);
            image.color = Color.white;
            return true;
        }

        /// A part laid over (or, `grow` &lt; 0, inside) all of `host`, never in the pointer's way. Null without the art.
        internal static Image Over(Transform host, string name, string art, float height, Color color, float grow = 0f)
        {
            if (!GameSprites.Get(art)) return null;
            var go = new GameObject(name, typeof(RectTransform));
            var t = (RectTransform)go.transform;
            t.SetParent(host, false);
            t.anchorMin = Vector2.zero; t.anchorMax = Vector2.one;
            t.offsetMin = new Vector2(-grow, -grow); t.offsetMax = new Vector2(grow, grow);
            var image = go.AddComponent<Image>();
            Dress(image, art, height);
            image.color = color; image.raycastTarget = false;
            return image;
        }

        internal static void Alpha(Image image, float alpha)
        {
            if (!image) return;
            var c = image.color; c.a = alpha; image.color = c;
            image.enabled = alpha > .004f;
        }
    }
}
