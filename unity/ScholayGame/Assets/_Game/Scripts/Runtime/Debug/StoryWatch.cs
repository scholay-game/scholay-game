#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Looks at the picture of a story scene the way a viewer does, line by line: the speaker's face is on screen and nobody
    /// stands in front of it; nobody hides most of anybody else. Measured on what is really drawn, not on where they stand.
    internal static class StoryWatch
    {
        const float Cell = .07f;
        sealed class Shape { internal StoryTheatre.Puppet p; internal HashSet<Vector2Int> cells = new(); internal int top = int.MinValue, bottom = int.MaxValue; }
        static readonly Dictionary<Texture, (Color32[] px, int w, int h)> read = new();

        /// Where they talk as they walk: whoever the words float over is in the picture.
        internal static string Walking(StoryStroll stroll)
        {
            var cam = Camera.main; var body = stroll.Body();
            if (!cam) return null;
            string wrong = Look(stroll.Theatre, null, stroll.Saying);
            if (!body) return "nobody to speak; " + wrong;
            float at = (body.x - cam.transform.position.x) / (cam.orthographicSize * cam.aspect);
            return Mathf.Abs(at) > .95f ? $"the speaker is outside the picture ({at:0.00}); {wrong}" : wrong;
        }

        /// Null when all is well.
        internal static string Look(StoryTheatre stage, string speaks, string says)
        {
            var cam = Camera.main;
            if (!cam || !stage) return null;
            var shapes = new List<Shape>();
            foreach (var p in stage.Everybody)
            {
                if (p.off || !p.drawn || !p.go.activeInHierarchy) continue;
                var s = new Shape { p = p };
                foreach (var sr in p.go.GetComponentsInChildren<SpriteRenderer>())
                    if (sr.enabled && sr.sprite && sr.color.a > .3f && sr.transform != p.body.shadow && !sr.name.Contains("hadow") && sr.name is "Body" or "Over") Trace(sr, s);
                if (s.cells.Count > 0) shapes.Add(s);
            }
            var wrong = new List<string>();   // 迦翌 speaks from her cockpit and has no figure
            if (speaks != null && speaks != "jiayi" && stage.Held != speaks && !shapes.Exists(s => s.p.person == speaks)) wrong.Add(speaks + " speaks and is not drawn");
            float half = cam.orthographicSize * cam.aspect;
            if (says != null) foreach (var what in stage.Named(says)) if (Unseen(stage, what, cam, half, speaks == null) is { } why) wrong.Add($"they speak of {what}: {why}");
            if (stage.Aiming is { } gun && stage.AimedAt is { } mark)
                foreach (var s in shapes)
                    if (stage.InLine(s.p, new Vector2(s.p.body.x, s.p.body.depth), new Vector2(gun.body.x, gun.body.depth), new Vector2(mark.body.x, mark.body.depth))) wrong.Add($"{s.p.person} stands before {gun.person}'s gun");
            foreach (var s in shapes)
            {
                bool lies = s.p.fallen;
                int head = lies ? s.bottom : s.top - Mathf.CeilToInt((s.top - s.bottom) * .38f), heads = 0, headHid = 0, hid = 0;
                float x = 0f; string by = "";
                foreach (var c in s.cells) if (c.y >= head) { heads++; x += c.x; }
                x = x / Mathf.Max(1, heads) * Cell;
                foreach (var c in s.cells)
                    foreach (var o in shapes)
                        if (o != s && o.p.body.SortingOrder > s.p.body.SortingOrder && o.cells.Contains(c)) { hid++; if (c.y >= head) headHid++; if (!by.Contains(o.p.person)) by += " " + o.p.person; break; }
                float inView = (x - cam.transform.position.x) / half, y = (s.top * Cell - cam.transform.position.y) / cam.orthographicSize;
                bool seen = Mathf.Abs(inView) < 1.05f;
                if (s.p.person == speaks && s.p.n == 0 && (Mathf.Abs(inView) > .93f || y > 1.04f || y < -.75f)) wrong.Add($"{speaks} speaks outside the picture ({inView:0.00}, {y:0.00})");
                if (seen && (hid > s.cells.Count * .35f || headHid > heads * .3f)) wrong.Add($"{s.p.person}{s.p.n} hidden {100 * hid / s.cells.Count}% (head {100 * headHid / Mathf.Max(1, heads)}%) by{by}");
            }
            return wrong.Count == 0 ? null : string.Join("; ", wrong);
        }

        /// A thing a line speaks of: drawn at all, and in the picture. As they walk it may still lie ahead of them.
        static string Unseen(StoryTheatre stage, string what, Camera cam, float half, bool walking)
        {
            bool In(float x) => walking || Mathf.Abs(x - cam.transform.position.x) < half;
            if (stage.Drawn(what) is not { } drawn) return stage.Find(what, out var at) && !In(at.x) ? "outside the picture" : null;   // painted
            int shown = 0, near = 0;
            foreach (var r in drawn)
            {
                if (!r || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy || r is SpriteRenderer { sprite: null } || r.name.Contains("hadow")) continue;
                shown++; if (In(r.bounds.center.x)) near++;
            }
            return shown == 0 ? "not drawn" : near == 0 ? "outside the picture" : null;
        }

        static void Trace(SpriteRenderer sr, Shape s)
        {
            var sprite = sr.sprite; var (px, w, h) = Pixels(sprite.texture);
            var t = sr.transform; var b = sr.bounds; var on = sprite.textureRect;
            float kx = (float)w / sprite.texture.width, ky = (float)h / sprite.texture.height;
            for (int cy = Mathf.FloorToInt(b.min.y / Cell); cy <= b.max.y / Cell; cy++)
                for (int cx = Mathf.FloorToInt(b.min.x / Cell); cx <= b.max.x / Cell; cx++)
                {
                    var at = (Vector2)t.InverseTransformPoint(new Vector3(cx * Cell, cy * Cell, t.position.z));
                    if (sr.flipX) at.x = -at.x;
                    var q = at * sprite.pixelsPerUnit + sprite.pivot;
                    q -= sprite.textureRectOffset;   // cut to its outline, on a shared sheet
                    if (q.x < 0 || q.y < 0 || q.x >= on.width || q.y >= on.height) continue;
                    int ix = Mathf.Clamp((int)((on.x + q.x) * kx), 0, w - 1), iy = Mathf.Clamp((int)((on.y + q.y) * ky), 0, h - 1);
                    if (px[iy * w + ix].a < 128) continue;
                    s.cells.Add(new Vector2Int(cx, cy)); s.top = Mathf.Max(s.top, cy); s.bottom = Mathf.Min(s.bottom, cy);
                }
        }

        static (Color32[], int, int) Pixels(Texture2D tex)
        {
            if (read.TryGetValue(tex, out var had)) return had;
            int w = tex.width / 2, h = tex.height / 2;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32); var was = RenderTexture.active;
            Graphics.Blit(tex, rt); RenderTexture.active = rt;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, w, h), 0, 0); copy.Apply();
            RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
            var got = (copy.GetPixels32(), w, h);
            Object.Destroy(copy);
            foreach (var c in got.Item1) if (c.a > 127) return read[tex] = got;
            return got;   // not on the graphics card yet
        }
    }
}
#endif
