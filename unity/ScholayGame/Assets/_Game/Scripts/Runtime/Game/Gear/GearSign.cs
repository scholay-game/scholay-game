using UnityEngine;

namespace ScholayGame
{
    /// Pictures instead of floating words (the lead 12-18, 清点 装08–装26, 装34): Show pops a picture over a head that rises
    /// a little and fades, with digits beside it when a number matters (攻速 4 = the die and a 4); Fly sends a picked-up
    /// thing's icon to the hero (into the bag when it was not worn). Local to the machine that runs the gear, as the words were.
    internal sealed class GearSign : MonoBehaviour
    {
        const float ShowSeconds = 1.1f, FlySeconds = .38f, SignWidth = .5f;
        SpriteRenderer sr;
        Vector3 from, rise;
        Transform target;
        float age, seconds, width;
        Color tint;

        internal static int Shown { get; private set; }   // for the checks
        internal static string LastSprite { get; private set; }

        /// A picture `sprite` over `at` (tinted), and `digits` beside it in `digitColor` when given.
        internal static void Show(Vector3 at, string sprite, Color tint, string digits = null, Color? digitColor = null)
        {
            var sign = Make(sprite, at, tint, SignWidth);
            if (sign)
            {
                sign.rise = Vector3.up * .45f;
                sign.seconds = ShowSeconds;
                if (sprite.StartsWith("currency-", System.StringComparison.Ordinal)) ItemLook.Dress(sign.sr, ItemLook.MoneyColour, ItemLook.Plain);
            }
            if (!string.IsNullOrEmpty(digits)) DamageNumbers.Word(at + Vector3.right * .45f, digits, digitColor ?? tint);
        }

        /// The icon `sprite` flies from `at` into `hero` and shrinks away.
        internal static void Fly(string sprite, Vector3 at, PlayerController hero, bool intoBag = false, string quality = null)
        {
            if (!hero) return;
            var sign = Make(sprite, at, Color.white, SignWidth * .9f);
            if (!sign) return;
            if (quality != null) ItemLook.Dress(sign.sr, quality);   // in the room's light with its halo, as it lay
            sign.target = hero.transform;
            sign.rise = intoBag ? new Vector3(-.25f * hero.Facing, .55f, 0f) : new Vector3(0f, 1.15f, 0f);   // the pack on the back, or the chest
            sign.seconds = FlySeconds;
            LanVisual.Track(sign);   // co-op: whoever took it sees it fly too
        }

        static GearSign Make(string sprite, Vector3 at, Color tint, float width)
        {
            var sp = GameSprites.Get(sprite);
            if (!sp) return null;
            var go = new GameObject("GearSign " + sprite);
            var sign = go.AddComponent<GearSign>();
            sign.sr = go.AddComponent<SpriteRenderer>();
            sign.sr.sprite = sp;
            sign.sr.sortingOrder = 4000;
            sign.width = width / Mathf.Max(.01f, sp.bounds.size.x);
            go.transform.position = sign.from = at;
            go.transform.localScale = Vector3.one * sign.width;
            sign.tint = tint;
            sign.sr.color = tint;
            Shown++;
            LastSprite = sprite;
            return sign;
        }

        void Update()
        {
            age += Time.deltaTime;
            float t = Mathf.Clamp01(age / Mathf.Max(.01f, seconds));
            if (target)
            {   // ease into the hero, shrinking
                var to = target.position + rise;
                transform.position = Vector3.Lerp(from, to, 1f - (1f - t) * (1f - t));
                transform.localScale = Vector3.one * width * Mathf.Lerp(1f, .35f, t);
            }
            else
            {   // pop in, rise, fade over the last third
                float pop = t < .15f ? Mathf.Lerp(.6f, 1.15f, t / .15f) : Mathf.Lerp(1.15f, 1f, Mathf.Clamp01((t - .15f) / .15f));
                transform.position = from + rise * Mathf.Sqrt(t);
                transform.localScale = Vector3.one * width * pop;
                var c = tint; c.a *= t < .66f ? 1f : 1f - (t - .66f) / .34f;
                sr.color = c;
            }
            if (t < 1f) return;
            if (target) LanVisual.End(this);
            Destroy(gameObject);
        }
    }
}
