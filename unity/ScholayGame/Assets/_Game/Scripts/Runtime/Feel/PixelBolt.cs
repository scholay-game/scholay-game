using UnityEngine;

namespace ScholayGame
{
    /// Lightning drawn grain by grain into a small picture and thrown again every few hundredths of a second (巴克's 电磁炮, order 18): crooked, of
    /// uneven thickness, thick where it starts and frayed where it ends, never the same twice. A part of an FxBurst prefab: it goes along the
    /// burst's own right, so it is mirrored, turned, pooled and sent to co-op guests with the rest of it; every machine rolls its own.
    public sealed class PixelBolt : MonoBehaviour
    {
        public float length = 1f, height = .5f, seconds = .1f, again = .04f, delay;
        public float thick = 2f, thin = 1f;      // grains, at the start and at the end
        public float jag = .3f;                  // how far off the straight way, of the height
        public int strands = 1, forks = 2;       // strands: it frays into so many towards the end
        public float leaves;                     // how much of the way its near end has gone when it is over: it is off, the gun kicks up without it
        public bool anyAngle;                    // points somewhere else every time
        public Material material;

        static readonly Color32 Clear = new(0, 0, 0, 0), Edge = new(38, 74, 168, 235), Body = new(92, 214, 246, 255), Heart = new(226, 248, 255, 255);
        static readonly Vector2[] Way = new Vector2[33];
        static readonly float[] Fat = new float[33];

        Texture2D picture; Sprite sprite; SpriteRenderer shown;
        Color32[] grains;
        int w, h; float began, next;
        internal bool Live { get; private set; }

        internal void Strike(int order)
        {
            if (!shown)
            {
                w = Mathf.CeilToInt(length / FxBurst.Texel); h = Mathf.CeilToInt(height / FxBurst.Texel);
                picture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "bolt" };
                grains = new Color32[w * h];
                sprite = Sprite.Create(picture, new Rect(0, 0, w, h), new Vector2(0f, .5f), 1f / FxBurst.Texel, 0, SpriteMeshType.FullRect);
                shown = gameObject.AddComponent<SpriteRenderer>();
                shown.sprite = sprite; if (material) shown.sharedMaterial = material;
            }
            shown.sortingOrder = order; shown.enabled = false;
            began = Time.time + delay; next = began; Live = true;
        }

        void Update()
        {
            if (!Live) return;
            float t = Time.time - began;
            if (t < 0f) return;
            if (t >= seconds) { Live = false; shown.enabled = false; return; }
            if (Time.time < next) return;
            next = Time.time + again * Random.Range(.7f, 1.4f);
            if (anyAngle) transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            Draw(t / seconds);
            shown.enabled = true;
        }

        void OnDestroy() { if (sprite) Destroy(sprite); if (picture) Destroy(picture); }

        void Draw(float age)
        {
            System.Array.Fill(grains, Clear);
            // whole at first; then it thins, and pieces of it are missing
            float left = 1f - Mathf.Clamp01((age - .35f) / .65f), gaps = Mathf.Clamp01((age - .45f) / .55f) * .75f;
            float split = strands > 1 ? Random.Range(.5f, .68f) : 1f, mid = h * .5f;
            var knot = new Vector2(w * split, mid + Random.Range(-.25f, .25f) * h * jag);
            float off0 = leaves > 0f ? Mathf.Clamp01((age - .1f) / .9f) : 0f, tail = Mathf.Lerp(thick, thin, off0 * 6f);
            Strand(new Vector2(Mathf.Min(w * leaves * off0, knot.x - 8f), mid), knot, tail * left, Mathf.Lerp(thick, thin, split) * left, gaps, forks);
            for (int s = 0; strands > 1 && s < strands; s++)
            {
                float to = w * Random.Range(.8f, 1f), off = (s + Random.value) / strands * 2f - 1f;
                Strand(knot, new Vector2(to, mid + off * h * .42f), Mathf.Lerp(thick, thin, split) * left * Random.Range(.45f, .9f), thin * left, gaps, 1);
            }
            picture.SetPixels32(grains); picture.Apply(false);
        }

        void Strand(Vector2 a, Vector2 b, float from, float to, float gaps, int branches)
        {
            Walk(a, b, from, to);
            Vector2 along = (b - a).normalized;
            for (int pass = 0; pass < 2; pass++) Lay(pass, gaps, pass == 0 ? null : missing);
            for (int k = 0; k < branches; k++)
            {
                int i = Random.Range(3, Way.Length - 6);
                Vector2 root = Way[i], bend = (Vector2)(Quaternion.Euler(0f, 0f, Random.Range(18f, 52f) * (Random.value < .5f ? 1f : -1f)) * along);
                float reach = Mathf.Min(h * Random.Range(.45f, 1.1f), (b - a).magnitude * .5f);
                var keep = (Vector2[])Way.Clone();
                Walk(root, root + bend * reach, Mathf.Max(1f, Fat[i] * .5f), .6f);
                for (int pass = 0; pass < 2; pass++) Lay(pass, gaps, pass == 0 ? null : missing);
                keep.CopyTo(Way, 0);
            }
        }

        /// The crooked way from a to b, by halves, and how thick it is at each knee.
        void Walk(Vector2 a, Vector2 b, float from, float to)
        {
            int n = Way.Length - 1;
            Way[0] = a; Way[n] = b;
            Vector2 side = Vector2.Perpendicular(b - a).normalized;
            float off = Mathf.Min(h * jag, (b - a).magnitude * .28f);
            for (int step = n; step > 1; step /= 2, off *= .56f)
                for (int i = step / 2; i < n; i += step)
                    Way[i] = Vector2.Lerp(Way[i - step / 2], Way[i + step / 2], Random.Range(.38f, .62f)) + side * Random.Range(-off, off);
            for (int i = 0; i <= n; i++) Fat[i] = Mathf.Lerp(from, to, i / (float)n) * Random.Range(.55f, 1.35f);
        }

        static readonly bool[] missing = new bool[33];

        /// First the dark edge under all of it, then body and heart. gaps: how many of its pieces are left out.
        void Lay(int pass, float gaps, bool[] same)
        {
            for (int i = 0; i < Way.Length - 1; i++)
            {
                if (same == null) missing[i] = Random.value < gaps;
                if (missing[i]) continue;
                Vector2 a = Way[i], b = Way[i + 1];
                int steps = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude));
                for (int s = 0; s <= steps; s++)
                {
                    var at = Vector2.Lerp(a, b, s / (float)steps); float r = Mathf.Lerp(Fat[i], Fat[i + 1], s / (float)steps) * .5f;
                    if (pass == 0) Dot(at, r + 1f, Edge);
                    else { Dot(at, r, Body); }
                }
                if (pass == 0) continue;
                for (int s = 0; s <= steps; s++)
                {
                    float r = Mathf.Lerp(Fat[i], Fat[i + 1], s / (float)steps) * .5f;
                    if (r >= .9f) Dot(Vector2.Lerp(a, b, s / (float)steps), r * .42f, Heart);
                }
            }
        }

        void Dot(Vector2 at, float r, Color32 ink)
        {
            int cx = Mathf.RoundToInt(at.x), cy = Mathf.RoundToInt(at.y), k = Mathf.CeilToInt(r); float rr = r * r + .3f;
            for (int y = Mathf.Max(0, cy - k); y <= Mathf.Min(h - 1, cy + k); y++)
                for (int x = Mathf.Max(0, cx - k); x <= Mathf.Min(w - 1, cx + k); x++)
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= rr) grains[y * w + x] = ink;
        }
    }
}
