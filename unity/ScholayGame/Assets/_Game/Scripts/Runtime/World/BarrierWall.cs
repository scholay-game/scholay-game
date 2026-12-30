using UnityEngine;

namespace ScholayGame
{
    /// A zone shown as transparent walls of no thickness standing on its edges (the lead, 12-18: zones as 结界墙 in the
    /// camera's own space, not glowing marks laid top-down). Each face is a SpriteRenderer handed to the
    /// Scholay/BarrierWall shader, which stands it on two floor points (x, depth) with the actors' depth rule; the art
    /// (Resources/BarrierWall/veil.png, painted, white with alpha fading upward) tiles along the edge. Code only places,
    /// tints and fades it. Sorting: each face at the depth of its own front end, so who stands inside the zone is behind
    /// its front wall and in front of its back wall.
    internal static class BarrierWall
    {
        static Material material;
        static Texture2D veil;
        static MaterialPropertyBlock block;
        static readonly int FaceId = Shader.PropertyToID("_Face");
        static readonly int WallId = Shader.PropertyToID("_Wall");
        static readonly int ArtId = Shader.PropertyToID("_WallTex");
        static readonly int EndsId = Shader.PropertyToID("_Ends");
        /// How far an open end fades out along the edge, world units.
        internal const float EndFade = .6f;

        internal const float Height = 1.4f;

        static void Init()
        {
            if (!material) { material = new Material(Resources.Load<Shader>("BarrierWall")); FloorDecal.SetRule(); }
            if (!veil)
            {
                veil = Resources.Load<Texture2D>("BarrierWall/veil");
                if (veil) veil.wrapMode = TextureWrapMode.Repeat;
            }
        }

        /// One wall from floor point (x0, d0) to (x1, d1), `height` world units tall at depth 0.
        internal static SpriteRenderer Face(Transform parent, string name, float x0, float d0, float x1, float d1, float height, Color tint,
                                            float fade0 = 0f, float fade1 = 0f)
        {
            Init();
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteFactory.Get(SpriteFactory.Kind.DoorBack);
            sr.sharedMaterial = material;
            Set(sr, x0, d0, x1, d1, height, tint, fade0, fade1);
            return sr;
        }

        /// Move / resize / recolour a face made by Face.
        /// fade0 / fade1: how far the start / end fades out along the edge (0 where another face carries on).
        internal static void Set(SpriteRenderer sr, float x0, float d0, float x1, float d1, float height, Color tint,
                                 float fade0 = 0f, float fade1 = 0f)
        {
            var sprite = sr.sprite;
            // the plain box the face covers on screen (culling only; the shader places the corners)
            float yLo = Mathf.Min(DepthBody.ScreenY(d0), DepthBody.ScreenY(d1)), yHi = Mathf.Max(DepthBody.ScreenY(d0), DepthBody.ScreenY(d1)) + height;
            float ppu = sprite.pixelsPerUnit;
            var t = sr.transform;
            t.position = new Vector3((x0 + x1) / 2f, (yLo + yHi) / 2f, 0f);
            var ls = new Vector3((Mathf.Abs(x1 - x0) + .5f) * ppu / sprite.rect.width, (yHi - yLo + .5f) * ppu / sprite.rect.height, 1f);
            var ps = t.parent ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(ls.x / Mathf.Max(1e-4f, Mathf.Abs(ps.x)), ls.y / Mathf.Max(1e-4f, Mathf.Abs(ps.y)), 1f);
            block ??= new MaterialPropertyBlock();
            block.Clear();
            block.SetTexture(ArtId, veil ? veil : Texture2D.whiteTexture);
            float length = Mathf.Abs(x1 - x0) + Mathf.Abs(d1 - d0) * 1.6f;   // depth runs foreshortened: a little more art per unit
            float tile = veil ? Height * veil.width / veil.height : 2f * Height;
            block.SetVector(FaceId, new Vector4(x0, d0, x1, d1));
            block.SetVector(WallId, new Vector4(height, tile, Mathf.Max(.01f, length), 0f));
            float most = length * .45f;
            block.SetVector(EndsId, new Vector4(Mathf.Min(fade0, most), Mathf.Min(fade1, most), 0f, 0f));
            sr.SetPropertyBlock(block);
            sr.color = tint;
            sr.sortingOrder = DepthBody.Order(Mathf.Min(d0, d1));
        }

        /// Walls on the given edges of the floor box [xMin, xMax] x [dMin, dMax]: the first face made is returned and
        /// carries the others as children (tint them all with Tint, destroy the returned one's GameObject to remove).
        internal static SpriteRenderer Box(Transform parent, string name, float xMin, float xMax, float dMin, float dMax,
                                           bool front, bool back, bool left, bool right, Color tint, float height = Height)
        {
            SpriteRenderer root = null;
            var edges = new System.Collections.Generic.List<(string n, float x0, float d0, float x1, float d1)>();
            if (front) edges.Add(("front", xMin, dMin, xMax, dMin));
            if (back) edges.Add(("back", xMin, dMax, xMax, dMax));
            if (left) edges.Add(("left", xMin, dMin, xMin, dMax));
            if (right) edges.Add(("right", xMax, dMin, xMax, dMax));
            // every end fades: a side wall runs straight into the screen and shows only as a sliver, so even where two
            // walls meet the one facing the camera looks cut off unless its end fades
            foreach (var e in edges)
            {
                var f = Face(root ? root.transform : parent, name + " " + e.n, e.x0, e.d0, e.x1, e.d1, height, tint, EndFade, EndFade);
                if (!root) { root = f; root.gameObject.AddComponent<Fader>().Show(tint); }
                else f.transform.SetParent(root.transform, true);
            }
            return root;
        }

        /// The colour the walls under `root` head for; they ease there (a new room's doors fade in from nothing, a cleared
        /// room's doors turn from red to teal over a moment). `now`: jump there (the vote's own flicker).
        internal static void Tint(SpriteRenderer root, Color tint, bool now = false)
        {
            if (!root) return;
            var f = root.GetComponent<Fader>();
            if (f && !now) { f.Show(tint); return; }
            if (f) f.Jump(tint);
            else foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>()) sr.color = tint;
        }

        sealed class Fader : MonoBehaviour
        {
            Color shown = Color.clear, target;
            internal void Show(Color c) => target = c;
            internal void Jump(Color c) { target = c; shown = c; Paint(); }
            void Update()
            {
                if (shown == target) return;
                float step = Time.unscaledDeltaTime / .45f;
                shown = new Color(Mathf.MoveTowards(shown.r, target.r, step), Mathf.MoveTowards(shown.g, target.g, step),
                                  Mathf.MoveTowards(shown.b, target.b, step), Mathf.MoveTowards(shown.a, target.a, step));
                Paint();
            }
            void Paint() { foreach (var sr in GetComponentsInChildren<SpriteRenderer>()) sr.color = shown; }
        }
    }
}
