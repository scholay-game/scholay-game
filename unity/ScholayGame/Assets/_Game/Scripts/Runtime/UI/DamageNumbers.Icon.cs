using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    public partial class DamageNumbers
    {
        /// An icon with a number by it that floats up like a number (第五张清单: icon and number, no words): 经费 coming
        /// in (the funds icon, 「+5」), or the funds icon alone in red when a purse is short. `tint` colours the icon.
        public static void Icon(Vector3 world, string sprite, string number, Color tint, Color numberColour)
        {
            if (!inst) return;
            var icon = Resources.Load<Sprite>("Sprites/" + sprite);
            if (!icon && string.IsNullOrEmpty(number)) return;
            var go = new GameObject("icon word", typeof(RectTransform));
            go.transform.SetParent(inst.transform, false);
            go.AddComponent<CanvasGroup>();
            var t = go.AddComponent<Text>();
            t.font = inst.font;
            t.text = number ?? "";
            t.fontSize = 36;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleLeft;
            t.color = numberColour;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var o = go.AddComponent<Outline>();
            o.effectColor = new Color32(33, 57, 44, 255);
            o.effectDistance = new Vector2(3, -3);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(string.IsNullOrEmpty(number) ? 0f : t.preferredWidth, 44f);
            rt.pivot = new Vector2(string.IsNullOrEmpty(number) ? .5f : .2f, .5f);
            if (icon)
            {
                var im = new GameObject("icon", typeof(RectTransform)).AddComponent<Image>();
                im.transform.SetParent(go.transform, false);
                im.sprite = icon;
                im.color = tint;
                im.preserveAspect = true;
                var irt = (RectTransform)im.transform;
                irt.anchorMin = irt.anchorMax = new Vector2(0f, .5f);
                irt.pivot = new Vector2(1f, .5f);
                irt.sizeDelta = new Vector2(44f, 44f);
                irt.anchoredPosition = new Vector2(string.IsNullOrEmpty(number) ? 22f : -4f, 0f);
            }
            go.AddComponent<FloatingNumber>().Init(world);
        }
    }
}
