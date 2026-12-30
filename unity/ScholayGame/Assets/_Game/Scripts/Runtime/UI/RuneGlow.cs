using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 符石光效 (主创 12-22 「三种符石在 UI 上缺少一些光效，导致看不清加成」, samples in outputs/2026-12-22-符石光效/, 「都按建议」):
    /// a rune stone (智力 / 技艺 / 体能 icon) wears a light of its own colour by its points, in four steps (0–9 none,
    /// 10–19 faint, 20–29 bright, 30 on bright with a ring), so the highest one shows at a glance. Where it moves
    /// (the HUD, the gear page's row) a change shows too: up flashes white, the number rolls to the new value and a
    /// rising +N, with a rising sound; down dims for a beat with a grey −N; crossing a step (gear.json steps: 体能 15 / 30,
    /// 技艺 25) sends a ring out with a heavier sound. On the gear page the stones the looked-at
    /// piece would change wear a dashed ring. No words: light, sound and numbers only.
    internal sealed class RuneGlow : MonoBehaviour
    {
        /// What one place last showed for an attribute, and when its last change began: a page that is rebuilt on every
        /// change (the gear page) carries the animation on in its new picture.
        sealed class Seen { public float value = -1, from, changedAt = -9, ringAt = -9; public int sign; }
        static readonly Dictionary<string, Seen> seen = new();

        // the times are this play's: kept into the next one (the editor keeps statics) they draw a ring over the whole screen
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => seen.Clear();

        /// Sends a ring out from a stone without a change of its points (a mod slot of its colour opened).
        internal static void Ring(string place, int attr) { if (seen.TryGetValue(place + ":" + attr, out var s)) s.ringAt = Time.unscaledTime; }

        const float Flash = .5f, Roll = .4f, Rise = .9f, RingTime = .9f;
        static readonly Color GreyDown = new Color32(138, 106, 98, 255);

        Graphic icon;
        Image glow, ring, dash;
        Text number, floater;
        Seen s;
        int attr;
        bool moves;
        float shown = -1, preview;
        string finalText;   // what the count says when it is not rolling

        /// Puts the light behind `icon` (a sibling under it, so it is drawn first). `place` names where it stands (the
        /// same place keeps its last value across rebuilds); `number`, if given, is the stone's count, rolled on a change;
        /// `moves`: false for the pages that only show the steady light (装备卡, 罗盘).
        internal static RuneGlow On(Graphic icon, string place, int attr, Text number = null, bool moves = true, float spread = 2.3f)
        {
            if (!icon) return null;
            var g = icon.gameObject.GetComponent<RuneGlow>() ?? icon.gameObject.AddComponent<RuneGlow>();
            g.icon = icon; g.attr = attr; g.number = number; g.moves = moves;
            g.finalText = number ? number.text : null;
            string key = place + ":" + attr;
            if (!seen.TryGetValue(key, out g.s)) seen[key] = g.s = new Seen();
            g.Build(spread);
            return g;
        }

        void Build(float spread)
        {
            if (glow) return;
            var rt = icon.rectTransform;
            var parent = rt.parent;
            Image Layer(string name, Sprite sprite, float scale)
            {
                var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
                r.SetParent(parent, false);
                r.anchorMin = rt.anchorMin; r.anchorMax = rt.anchorMax; r.pivot = new Vector2(.5f, .5f);
                r.sizeDelta = rt.sizeDelta * scale;
                r.anchoredPosition = rt.anchoredPosition + new Vector2((.5f - rt.pivot.x) * rt.sizeDelta.x, (.5f - rt.pivot.y) * rt.sizeDelta.y);
                r.SetSiblingIndex(rt.GetSiblingIndex());
                var img = r.gameObject.AddComponent<Image>();
                img.sprite = sprite; img.raycastTarget = false; img.color = Color.clear;
                return img;
            }
            glow = Layer("符石光", Soft, spread);
            ring = Layer("符石环", Annulus, 1.5f);
            dash = Layer("符石预亮", Dashed, 1.55f);
        }

        /// The stone's points now (every frame, or when the page is drawn).
        internal void Show(float value)
        {
            float now = Time.unscaledTime;
            if (s.value >= 0 && Mathf.Abs(value - s.value) > .001f && moves)
            {
                s.from = s.value; s.changedAt = now; s.sign = value > s.value ? 1 : -1;
                bool step = false;
                foreach (var st in Steps(attr)) if (s.from < st && value >= st) step = true;
                if (step) { s.ringAt = now; GameAudio.Play(GameAudio.Cue.ChargeImpact); }
                else GameAudio.Play(s.sign > 0 ? GameAudio.Cue.ChargeReady : GameAudio.Cue.UiBack);
            }
            s.value = value;
            shown = value;
        }

        /// The piece looked at on the gear page would change this stone by `diff` (0: no dashed ring).
        internal void Preview(float diff) => preview = diff;

        /// Off (the HUD shows 文献 / 数据 / 样本 in these places outside 学招改占用).
        internal void Hide() { shown = -1; preview = 0; Paint(); }

        static IEnumerable<float> Steps(int attr)
        {
            var g = DesignData.Current?.gear;
            if (g?.steps == null) yield break;
            string id = attr == 0 ? "int" : attr == 1 ? "tech" : "phys";
            foreach (var st in g.steps) if (st.attr == id) yield return st.at;
        }

        internal static int Tier(float points) => points >= 30 ? 3 : points >= 20 ? 2 : points >= 10 ? 1 : 0;
        static readonly float[] TierLight = { 0f, .35f, .65f, .95f };

        void LateUpdate() => Paint();

        void Paint()
        {
            if (!glow) return;
            bool on = shown >= 0 && icon && icon.isActiveAndEnabled;
            Color hue = PromptArt.AttrColors[attr];
            float t = Time.unscaledTime, since = t - s.changedAt;
            float light = on ? TierLight[Tier(shown)] : 0f;
            Color g = new Color(hue.r, hue.g, hue.b, light);
            if (on && moves && since < Flash)
            {
                float p = since / Flash;
                if (s.sign > 0) g = Color.Lerp(new Color(1, 1, 1, 1), g, p);
                else g.a *= .2f + .8f * p;
            }
            glow.color = g;
            if (icon) icon.color = on && moves && s.sign < 0 && since < Flash ? Color.Lerp(new Color(.45f, .45f, .45f, 1), Color.white, since / Flash) : Color.white;
            // the ring: a step crossed sends one out; 30 on keeps a faint one
            float ringSince = t - s.ringAt;
            if (on && moves && ringSince < RingTime)
            {
                float p = ringSince / RingTime;
                ring.rectTransform.localScale = Vector3.one * (1f + 1.2f * p);
                var c = Color.Lerp(Color.white, hue, Mathf.Min(1, p * 2));
                ring.color = new Color(c.r, c.g, c.b, 1 - p);
            }
            else
            {
                ring.rectTransform.localScale = Vector3.one * 1.15f;
                ring.color = on && Tier(shown) == 3 ? new Color(hue.r, hue.g, hue.b, .45f) : Color.clear;
            }
            dash.color = on && preview != 0 ? new Color(hue.r, hue.g, hue.b, .5f + .3f * Mathf.Sin(t * 5f)) : Color.clear;
            dash.rectTransform.localEulerAngles = new Vector3(0, 0, -t * 30f);
            // the count rolls, the +N rises
            if (number && on && moves && since < Roll) number.text = $"{Mathf.RoundToInt(Mathf.Lerp(s.from, shown, since / Roll))}";
            else if (number && finalText != null && number.text != finalText) number.text = finalText;
            if (on && moves && since < Rise) Float(since / Rise);
            else if (floater) floater.enabled = false;
        }

        void Float(float p)
        {
            if (!floater)
            {
                var r = new GameObject("符石差值", typeof(RectTransform)).GetComponent<RectTransform>();
                r.SetParent(icon.rectTransform.parent, false);
                var irt = icon.rectTransform;
                r.anchorMin = irt.anchorMin; r.anchorMax = irt.anchorMax; r.pivot = new Vector2(0, .5f);
                r.sizeDelta = new Vector2(60, irt.sizeDelta.y);
                floater = r.gameObject.AddComponent<Text>();
                floater.font = number ? number.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                floater.fontSize = Mathf.Max(12, Mathf.RoundToInt((number ? number.fontSize : 16) * .8f));
                floater.alignment = TextAnchor.MiddleLeft; floater.raycastTarget = false;
                floater.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            var ir = icon.rectTransform;
            floater.enabled = true;
            float d = shown - s.from;
            floater.text = (d > 0 ? "+" : "−") + Mathf.Abs(d).ToString("0");
            var hue = s.sign > 0 ? (Color)PromptArt.AttrColors[attr] : GreyDown;
            floater.color = new Color(hue.r, hue.g, hue.b, 1 - p);
            floater.rectTransform.anchoredPosition = ir.anchoredPosition + new Vector2((1 - ir.pivot.x) * ir.sizeDelta.x + 2, (.5f - ir.pivot.y) * ir.sizeDelta.y + ir.sizeDelta.y * (.4f + 1.1f * p));
        }

        // ---- the light's pictures, drawn here: a soft round light, a thin ring, the same ring in dashes
        static Sprite soft, annulus, dashed;
        internal static Sprite Soft => soft ? soft : soft = Make("rune-soft", (r, _) => Mathf.Pow(Mathf.Clamp01(1 - r), 2.2f));
        static Sprite Annulus => annulus ? annulus : annulus = Make("rune-ring", (r, _) => Mathf.Clamp01(1 - Mathf.Abs(r - .82f) / .09f));
        static Sprite Dashed => dashed ? dashed : dashed = Make("rune-dash", (r, a) => Mathf.Repeat(a / (2 * Mathf.PI) * 14f, 1f) < .55f ? Mathf.Clamp01(1 - Mathf.Abs(r - .86f) / .06f) : 0f);
        static Sprite Make(string name, System.Func<float, float, float> alpha)
        {
            const int N = 96;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + .5f) / N * 2 - 1, dy = (y + .5f) / N * 2 - 1;
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(255 * alpha(Mathf.Sqrt(dx * dx + dy * dy), Mathf.Atan2(dy, dx) + Mathf.PI)));
                }
            tex.SetPixels32(px); tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(.5f, .5f), 100);
        }
    }
}
