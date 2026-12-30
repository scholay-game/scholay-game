using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Which shadow the actors throw (设置 · 画面 · 影子, GraphicsSettings; do shadowkind): 0 the soft blot of before 12-24,
    /// 1 a flat ellipse with a clear edge, 2 the actor's own picture laid down on the floor, moving as it moves.
    /// 1 and 2 are one flat colour and share one material that darkens each pixel once: people standing together make one patch.
    internal static class FloorShadow
    {
        internal static int Kind = 2;

        /// Under the old blots' -10, so under every warning, puddle and mark drawn after them.
        internal const int Order = -11, FootOrder = -10;

        internal static float Dark = .62f, FootDark = 0f;          // share of the floor's light taken (linear); the round patch under the feet, out since 12-27 (issue 440)
        internal static float Wide = 1.5f, Flat = .2f;               // the ellipse: of the width it was given, and how flat
        internal static float Squash = .45f, Lean = .3f, LampLean = .85f;   // the silhouette: its length of the actor's height, sideways per unit of that height without a lamp and beside one
        static readonly Color Ink = new(.015f, .025f, .022f, 1f);

        internal static readonly Unity.Profiling.ProfilerMarker Cost = new("Floor shadows");   // what the measuring reads (do shadowbench)

        static Material once, always, plain;
        internal static Material Once => once ? once : once = Make(UnityEngine.Rendering.CompareFunction.NotEqual);
        internal static Material Always => always ? always : always = Make(UnityEngine.Rendering.CompareFunction.Always);

        static Material Make(UnityEngine.Rendering.CompareFunction test)
        {
            var m = new Material(Resources.Load<Shader>("FloorShadow")) { name = "floor shadow " + test };
            m.SetFloat("_Comp", (float)test);
            return m;
        }

        internal static Color Colour(float alpha) => new(Ink.r, Ink.g, Ink.b, alpha);

        /// This renderer becomes one of the sharp ellipses. Its size is the caller's.
        internal static void Ellipse(SpriteRenderer sr, float alpha, bool foot, int order)
        {
            if (sr.sprite != SceneAmbience.Ellipse)
            {
                if (!plain) plain = sr.sharedMaterial;
                sr.sprite = SceneAmbience.Ellipse;
            }
            var look = foot || order > 0 ? Always : Once;   // up on a deck: the floor's own shadows under it do not count
            if (sr.sharedMaterial != look) sr.sharedMaterial = look;
            if (sr.sortingOrder != order) sr.sortingOrder = order;
            sr.color = Colour(alpha);
        }

        /// Back to the soft blot after the kind was switched while playing.
        internal static void Soft(SpriteRenderer sr, int order)
        {
            if (sr.sprite != SceneAmbience.Ellipse) return;
            sr.sprite = SceneAmbience.Contact;
            if (plain) sr.sharedMaterial = plain;
            sr.sortingOrder = order;
        }

        /// A car's (牛犀犀's three): the shape of all its parts, or one ellipse `wide` world units wide on `shades[main]`.
        /// height: of its wheels over the floor. sole: how far over its own ground line they are drawn, so the shadow starts at them.
        /// The caller has set `shades` for kind 0.
        internal static FloorShade Rig(Transform root, SpriteRenderer[] shades, int main, float wide, Vector2 ground, float height, float sole = 0f)
        {
            var shade = FloorShade.On(shades[main]);
            if (shade.Parts.Count == 0)
            {
                shade.OwnSoft = true;
                foreach (var part in root.GetComponentsInChildren<SpriteRenderer>(true))
                    if (part.TryGetComponent<RoomStand>(out _) && part.name != "Blade smear") shade.Parts.Add(part);   // not the shades, the flames, the blur of the wings
            }
            shade.Say(ground + Vector2.up * sole, height, wide, .13f, 0f);
            for (int i = 0; i < shades.Length; i++)
            {
                if (i == main) continue;
                if (Kind == 0) Soft(shades[i], -10);
                shades[i].enabled = Kind == 0 && shade.Seen;
            }
            return shade;
        }

        // what the camera shows, once a frame
        static int seenAt = -1;
        static Vector2 eye, half;
        internal static bool InView(Vector2 p, float margin)
        {
            if (seenAt != Time.frameCount)
            {
                seenAt = Time.frameCount;
                var cam = Camera.main;
                half = cam && cam.orthographic ? new Vector2(cam.orthographicSize * cam.aspect, cam.orthographicSize) : Vector2.positiveInfinity;
                if (cam) eye = cam.transform.position;
            }
            return Mathf.Abs(p.x - eye.x) < half.x + margin && Mathf.Abs(p.y - eye.y) < half.y + margin;
        }
    }

    /// An actor's own picture laid down on the floor: one more renderer for each layer of it, showing the same frame. The
    /// layers hang under two nested transforms (turn, squash, turn back) that together tip the picture over towards the
    /// viewer and to the side away from the nearest lamp, so nothing is built or uploaded for it and Unity culls it by itself.
    [DefaultExecutionOrder(10003)]   // after DepthScaleApply: the layers where and as large as they are drawn
    internal sealed class Silhouette : MonoBehaviour
    {
        internal List<SpriteRenderer> Parts = new(6);
        readonly List<SpriteRenderer> copies = new(6);
        Component owner;
        Transform tip;
        Vector2 foot, ground;
        float lift, alpha, cloak = 1f, lean = float.NaN, drawnLean = float.NaN, drawnSize;
        int thrownAt = -1, shown;
        /// How many layers lie on the floor now.
        internal int Drawn => Mathf.Max(0, shown);

        internal static Silhouette New(Component owner, Transform beside)
        {
            var go = new GameObject("Silhouette");
            go.transform.SetParent(beside, false);
            var s = go.AddComponent<Silhouette>();
            s.owner = owner;
            s.tip = new GameObject("tip").transform;
            s.tip.SetParent(go.transform, false);
            return s;
        }

        /// The darkest layer drawn, 0 with none.
        internal float Darkest { get { float d = 0f; for (int i = 0; i < shown; i++) d = Mathf.Max(d, copies[i].color.a); return d; } }

        /// This frame's shadow; without a call it is not drawn. foot: where the picture's feet are, ground: the floor under them,
        /// cloak: the part of the layers' alpha that is a cloak, which the shadow does not share.
        internal void Throw(Vector2 foot, Vector2 ground, float lift, float alpha, float cloak = 1f)
        {
            this.cloak = cloak;
            this.foot = foot; this.ground = ground; this.lift = lift; this.alpha = alpha;
            thrownAt = Time.frameCount;
        }

        void LateUpdate()
        {
            if (!owner) { Destroy(gameObject); return; }
            using var cost = FloorShadow.Cost.Auto();
            if (thrownAt != Time.frameCount || alpha < .03f || !FloorShadow.InView(ground, 4f)) { Show(0); return; }

            float lit = RoomSpill.GroundLight(ground, out var away);
            float want = Mathf.Lerp(FloorShadow.Lean, away.x * FloorShadow.LampLean, Mathf.Clamp01(lit * 2f));
            lean = float.IsNaN(lean) ? want : Mathf.Lerp(lean, want, 1f - Mathf.Exp(-3f * Time.deltaTime));
            float size = 1f - .12f * lift;
            if (Mathf.Abs(lean - drawnLean) > .002f || size != drawnSize || float.IsNaN(drawnLean)) Tip(size);
            transform.position = ground;

            int n = 0;
            var ink = FloorShadow.Colour(alpha);
            foreach (var part in Parts)
            {
                if (!part || !part.enabled || part.forceRenderingOff || !part.sprite || !part.gameObject.activeInHierarchy) continue;
                float solid = Mathf.Min(1f, part.color.a / cloak);
                if (solid < .05f) continue;
                if (n == copies.Count) copies.Add(Copy());
                var copy = copies[n++];
                var m = part.transform.localToWorldMatrix;   // rotation and lossyScale do not say how a mirrored, turned weapon stands
                var x = new Vector2(m.m00, m.m10);
                float wide = x.magnitude, tall = new Vector2(m.m01, m.m11).magnitude;
                if (m.m00 * m.m11 - m.m01 * m.m10 < 0f) { x = -x; wide = -wide; }
                var at = copy.transform;
                at.SetLocalPositionAndRotation(new Vector3(m.m03 - foot.x, m.m13 - foot.y, 0f), Quaternion.Euler(0f, 0f, Mathf.Atan2(x.y, x.x) * Mathf.Rad2Deg));
                at.localScale = new Vector3(wide, tall, 1f);
                if (copy.sprite != part.sprite) copy.sprite = part.sprite;
                if (copy.flipX != part.flipX) copy.flipX = part.flipX;
                ink.a = alpha * solid;
                if (copy.color != ink) copy.color = ink;
            }
            Show(n);
        }

        void Show(int n)
        {
            if (n == shown) return;
            for (int i = 0; i < copies.Count; i++) copies[i].enabled = i < n;
            shown = n;
        }

        SpriteRenderer Copy()
        {
            var sr = new GameObject("layer").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(tip, false);
            sr.sharedMaterial = FloorShadow.Once;
            sr.sortingOrder = FloorShadow.Order;
            shown = -1;   // Show sets every copy again
            return sr;
        }

        /// The two transforms that make (x, y) -> (x + lean y, -squash y): any such matrix is turn, stretch, turn.
        void Tip(float size)
        {
            drawnLean = lean; drawnSize = size;
            float a = size, b = lean * size, d = -FloorShadow.Squash * size;
            float e = (a + d) * .5f, f = (a - d) * .5f, g = b * .5f, h = -b * .5f;
            float q = Mathf.Sqrt(e * e + h * h), r = Mathf.Sqrt(f * f + g * g);
            float a1 = Mathf.Atan2(g, f), a2 = Mathf.Atan2(h, e);
            transform.localRotation = Quaternion.Euler(0f, 0f, (a2 + a1) * .5f * Mathf.Rad2Deg);
            transform.localScale = new Vector3(q + r, q - r, 1f);
            tip.localRotation = Quaternion.Euler(0f, 0f, (a2 - a1) * .5f * Mathf.Rad2Deg);
        }

        void OnDisable() => Show(0);
    }
}
