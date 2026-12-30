using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 黑拳台 on the scope's screen (MazeBout): a red and a blue mech square off, trade blows, and the loser goes down. Drawn
    /// over the hanging screen while it is grown into the broadcast window, then gone. Placeholder mechs: chapter 2's
    /// shield mech, tinted (the ring's own art comes with 7h, the scope's skins).
    internal sealed class ScopeBout : MonoBehaviour
    {
        internal const float Seconds = 3.4f;
        static readonly Color RedTint = new Color32(255, 96, 84, 255), BlueTint = new Color32(96, 156, 255, 255);

        Image left, right, flash, rope;
        Sprite[] idle, attack, down;
        bool redWins;
        float t;
        RectTransform screen;

        internal static void Play(RectTransform screen, LevelDirector level, bool redWins)
        {
            if (!screen) return;
            foreach (var old in screen.GetComponentsInChildren<ScopeBout>()) Destroy(old.gameObject);
            var root = MazeMapView.Fill(screen, "黑拳台", 0, 0, screen.sizeDelta.x, screen.sizeDelta.y, new Color(0.03f, 0.02f, 0.04f, .92f));
            var b = root.gameObject.AddComponent<ScopeBout>();
            b.screen = root; b.redWins = redWins;
            var assets = level ? level.assets : null;
            b.idle = Frames(assets, "shieldmech-idle");
            b.attack = Frames(assets, "shieldmech-attack");
            b.down = Frames(assets, "shieldmech-knockdown");
            float w = root.sizeDelta.x, h = root.sizeDelta.y;
            // the ring: a floor and its ropes, the corners in the fighters' colours
            MazeMapView.Fill(root, "台", w * .08f, h * .7f, w * .84f, h * .2f, new Color32(58, 44, 52, 255));
            b.rope = MazeMapView.Fill(root, "绳", w * .08f, h * .38f, w * .84f, Mathf.Max(2, h * .02f), new Color32(220, 210, 200, 255)).GetComponent<Image>();
            MazeMapView.Fill(root, "红角", w * .06f, h * .34f, w * .03f, h * .56f, RedTint);
            MazeMapView.Fill(root, "蓝角", w * .91f, h * .34f, w * .03f, h * .56f, BlueTint);
            b.left = b.Fighter("红方", RedTint, false);
            b.right = b.Fighter("蓝方", BlueTint, true);
            b.flash = MazeMapView.Fill(root, "闪", 0, 0, w, h, Color.clear).GetComponent<Image>();
        }

        static Sprite[] Frames(GameAssets assets, string id)
        {
            var clip = assets ? assets.Clip(id) : null;
            return clip && clip.body.Length > 0 ? clip.body : null;
        }

        Image Fighter(string name, Color tint, bool facingLeft)
        {
            float h = screen.sizeDelta.y * .62f;
            var rt = MazeMapView.Rect(screen, name, 0, 0, h, h);
            rt.pivot = new Vector2(.5f, 0);
            var img = rt.gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            img.preserveAspect = true;
            img.color = tint;
            img.sprite = idle != null ? idle[0] : null;
            rt.localScale = new Vector3(facingLeft ? -1 : 1, 1, 1);
            return img;
        }

        void Place(Image img, float x, float lift = 0, float tilt = 0)
        {
            var rt = img.rectTransform;
            float w = screen.sizeDelta.x, h = screen.sizeDelta.y;
            rt.anchoredPosition = new Vector2(x * w, -(h * .86f) + lift * h);
            rt.localEulerAngles = new Vector3(0, 0, tilt);
        }

        static Sprite Frame(Sprite[] frames, float time, float fps = 8)
        {
            if (frames == null || frames.Length == 0) return null;
            return frames[Mathf.FloorToInt(time * fps) % frames.Length];
        }

        void Update()
        {
            t += Time.unscaledDeltaTime;
            float w = screen.sizeDelta.x;
            // 0–0.6 s: in from the corners; 0.6–2.2: three exchanges; 2.2–: the loser goes down, the winner's colour flashes
            float approach = Mathf.Clamp01(t / .6f);
            float gap = Mathf.Lerp(.3f, .1f, approach);
            float lx = .5f - gap, rx = .5f + gap;
            var loser = redWins ? right : left;
            var winner = redWins ? left : right;
            if (t < .6f)
            {
                left.sprite = Frame(idle, t) ?? left.sprite; right.sprite = Frame(idle, t + .3f) ?? right.sprite;
                Place(left, lx); Place(right, rx);
            }
            else if (t < 2.2f)
            {
                float u = t - .6f;
                int beat = Mathf.FloorToInt(u / .53f);
                float inBeat = u - beat * .53f;
                bool leftHits = beat % 2 == 0;
                var hitter = leftHits ? left : right;
                var hit = leftHits ? right : left;
                hitter.sprite = Frame(attack, inBeat, 12) ?? hitter.sprite;
                hit.sprite = Frame(idle, u) ?? hit.sprite;
                float shake = inBeat > .25f && inBeat < .4f ? (leftHits ? .02f : -.02f) : 0;
                Place(left, lx + (leftHits ? .03f : 0) + (leftHits ? 0 : shake));
                Place(right, rx - (leftHits ? 0 : .03f) + (leftHits ? shake : 0));
                flash.color = inBeat > .25f && inBeat < .32f ? new Color(1, 1, 1, .35f) : Color.clear;
            }
            else
            {
                float u = Mathf.Clamp01((t - 2.2f) / .45f);
                loser.sprite = Frame(down, Mathf.Min(t - 2.2f, .4f)) ?? loser.sprite;
                bool loserLeft = loser == left;
                Place(loser, (loserLeft ? lx - .06f * u : rx + .06f * u), 0, (loserLeft ? 1 : -1) * 70 * u);
                var c = loser.color; c.a = 1 - .55f * u; loser.color = c;
                winner.sprite = Frame(idle, t) ?? winner.sprite;
                Place(winner, winner == left ? lx : rx, .03f * Mathf.Abs(Mathf.Sin(t * 9)));
                bool on = Mathf.Repeat(t * 5, 1) < .5f;
                var tint = redWins ? RedTint : BlueTint;
                flash.color = on ? new Color(tint.r, tint.g, tint.b, .22f) : Color.clear;
                rope.color = on ? tint : new Color32(220, 210, 200, 255);
            }
            if (t >= Seconds) Destroy(screen.gameObject);
        }
    }
}
