using UnityEngine;

namespace ScholayGame
{
    /// The reeling slider as this player sees it: the rune-stone parts (Sprites/fishing-*, 主创 12-20, the illustrations'
    /// outputs/2026-12-20-钓鱼/界面/说明.md), put together here. Sizes are the sample's: the frame 290 pixels high at 1080p, the rest
    /// in the frame picture's own pixels. One fish sign for every fish: what it is shows in how it moves.
    internal sealed class FishGauge : MonoBehaviour
    {
        const int Order = 30000;
        /// World units for one pixel of the frame's picture (147 × 620, the water channel at x 25–120, y 58–552 from the top).
        const float Px = 2.9f / 620f, FrameWide = 147f, FrameTall = 620f, ChannelX = 72.5f, ChannelWide = 95f, ChannelTop = 58f, ChannelTall = 494f;
        /// The rail beside the frame, and its groove in the rail's picture (49 × 597).
        const float RailX = 147f + 4f, RailScale = 534f / 597f, GrooveX = 13f, GrooveTop = 28f, GrooveWide = 18f, GrooveTall = 540f;
        const float SliderPicture = 130f, FishWide = 40f, RingWide = 56f, ChestWide = 33f;   // the last three in pixels at 1080p
        const float ScreenPx = 2.9f / 290f;

        SpriteRenderer frame, caught, lost, on, off, rail, fishShade, fish, ring, chest, hole;
        readonly SpriteRenderer[] chips = new SpriteRenderer[3];
        FishDial fill, had;
        float over;

        internal static FishGauge Make(Transform parent)
        {
            var g = new GameObject("Slider").AddComponent<FishGauge>();
            g.transform.SetParent(parent, false);
            g.Build();
            return g;
        }

        SpriteRenderer Part(string id, int order, float scale)
        {
            var sr = new GameObject(id).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = Resources.Load<Sprite>("Sprites/fishing-" + id);
            if (!sr.sprite) Debug.LogError("[Rooms] no picture fishing-" + id);
            sr.sortingOrder = Order + order;
            sr.transform.localScale = Vector3.one * scale * 100f;   // the pictures come in at 100 pixels a unit
            return sr;
        }

        /// From the frame's foot (its bottom middle), a point given in the frame picture's pixels from its top left.
        static Vector3 At(float x, float y) => new((x - FrameWide / 2f) * Px, (FrameTall - y) * Px, 0f);
        static Vector3 InChannel(float h) => At(ChannelX, ChannelTop + ChannelTall * (1f - h));

        void Build()
        {
            frame = Part("frame", 0, Px); caught = Part("frame-caught", 0, Px); lost = Part("frame-lost", 0, Px);
            foreach (var f in new[] { frame, caught, lost }) f.transform.localPosition = At(FrameWide / 2f, FrameTall / 2f);
            on = Part("slider-on", 1, ChannelWide / SliderPicture * Px); off = Part("slider-off", 1, ChannelWide / SliderPicture * Px);
            foreach (var s in new[] { on, off }) s.drawMode = SpriteDrawMode.Sliced;
            rail = Part("rail", 0, Px * RailScale);
            rail.transform.localPosition = At(RailX + 49f * RailScale / 2f, ChannelTop - 20f + FrameRail / 2f);
            fill = FishDial.Make(transform, "fishing-fill", Order + 1, false);
            fill.transform.localPosition = At(RailX + (GrooveX + GrooveWide / 2f) * RailScale, ChannelTop - 20f + (GrooveTop + GrooveTall) * RailScale);
            fill.transform.localScale = new Vector3(GrooveWide * RailScale * Px, GrooveTall * RailScale * Px, 1f);
            hole = new GameObject("hole").AddComponent<SpriteRenderer>();
            hole.transform.SetParent(transform, false);
            hole.sprite = SpriteFactory.Get(SpriteFactory.Kind.Circle); hole.color = new Color32(12, 26, 28, 235); hole.sortingOrder = Order + 2;
            hole.transform.localScale = Vector3.one * (RingWide - 8f) * ScreenPx / hole.sprite.bounds.size.x;
            ring = Part("ring", 3, RingWide * ScreenPx / 151f);
            had = FishDial.Make(transform, "fishing-ring-full", Order + 4, true);
            had.transform.localScale = new Vector3(RingWide * ScreenPx, RingWide * ScreenPx * 155f / 151f, 1f);
            chest = Part("chest", 5, ChestWide * ScreenPx / 165f);
            fishShade = Part("fish", 6, FishWide * ScreenPx / 240f * 1.14f); fishShade.color = new Color32(6, 12, 12, 200);
            fishShade.transform.localScale = Vector3.Scale(fishShade.transform.localScale, new Vector3(1f, 1.12f, 1f));
            fish = Part("fish", 7, FishWide * ScreenPx / 240f);
            for (int i = 0; i < chips.Length; i++) chips[i] = Part("chip-" + (i + 1), 8, Px * .32f);
        }
        const float FrameRail = 597f * RailScale;

        /// The slider as it stands (null: put away), its foot at `foot`.
        internal void Show(FishReel r, Vector3 foot)
        {
            gameObject.SetActive(r != null);
            if (r == null) { over = 0f; return; }
            over = r.result != 0 ? over + Time.deltaTime : 0f;
            bool won = r.result > 0, gone = r.result < 0;
            float shake = !r.Inside && r.result == 0 ? Mathf.Sin(Time.time * 60f) * .012f : gone ? Mathf.Sin(over * 70f) * .04f * Mathf.Clamp01(1f - over / .25f) : 0f;
            transform.position = foot + Vector3.right * shake;
            frame.enabled = r.result == 0; caught.enabled = won; lost.enabled = gone;   // 脱钩: the slider and the fish go first, so the crack shows
            on.enabled = !gone && r.Inside; off.enabled = !gone && !r.Inside;
            foreach (var s in new[] { on, off })
            {
                s.size = new Vector2(SliderPicture / 100f, FishReelRules.Bar * ChannelTall / ChannelWide * SliderPicture / 100f);
                s.transform.localPosition = InChannel(r.bar + FishReelRules.Bar / 2f);
            }
            fish.enabled = fishShade.enabled = !gone;
            fish.transform.localPosition = fishShade.transform.localPosition = InChannel(Mathf.Lerp(.03f, .97f, r.fish));
            fill.Show(gone ? 0f : r.meter);
            bool box = r.chest && !gone;
            ring.enabled = chest.enabled = hole.enabled = box;
            had.Show(box ? r.chestHad : 0f);
            hole.transform.localPosition = ring.transform.localPosition = chest.transform.localPosition = had.transform.localPosition = InChannel(r.chestAt);
            for (int i = 0; i < chips.Length; i++)
            {   // chips fall off the cracked stone
                chips[i].enabled = gone && over < .6f;
                float dx = (i - 1) * .5f + .15f;
                chips[i].transform.localPosition = At(i == 1 ? 130f : 20f, i == 1 ? 430f : 70f) + new Vector3(dx * over, .6f * over - 4.5f * over * over, 0f);
                chips[i].transform.localRotation = Quaternion.Euler(0f, 0f, over * (i - 1.4f) * 260f);
            }
        }
    }

    /// A picture shown in part: from its foot up to a share of its height, or (round) clockwise from the top. One unit big.
    internal sealed class FishDial : MonoBehaviour
    {
        MeshRenderer mr;
        Mesh mesh;
        bool round;
        float shown = -1f;

        internal static FishDial Make(Transform parent, string sprite, int order, bool round)
        {
            var d = new GameObject(sprite).AddComponent<FishDial>();
            d.transform.SetParent(parent, false);
            d.round = round;
            d.mesh = new Mesh { name = sprite };
            d.gameObject.AddComponent<MeshFilter>().sharedMesh = d.mesh;
            d.mr = d.gameObject.AddComponent<MeshRenderer>();
            var s = Resources.Load<Sprite>("Sprites/" + sprite);
            d.mr.material = new Material(Shader.Find("Sprites/Default")) { mainTexture = s ? s.texture : null };
            d.mr.sortingOrder = order;
            return d;
        }

        internal void Show(float share)
        {
            share = Mathf.Clamp01(share);
            mr.enabled = share > .001f;
            if (!mr.enabled || Mathf.Approximately(share, shown)) return;
            shown = share;
            var v = new System.Collections.Generic.List<Vector3>();
            var tri = new System.Collections.Generic.List<int>();
            if (!round) v.AddRange(new[] { new Vector3(-.5f, 0f), new Vector3(-.5f, share), new Vector3(.5f, share), new Vector3(.5f, 0f) });
            else
            {   // a fan round the middle, out to the picture's edge
                v.Add(Vector3.zero);
                int n = Mathf.Max(2, Mathf.CeilToInt(share * 48f) + 1);
                for (int i = 0; i < n; i++)
                {
                    float a = share * i / (n - 1) * Mathf.PI * 2f, x = Mathf.Sin(a), y = Mathf.Cos(a);
                    v.Add(new Vector3(x, y) * (.5f / Mathf.Max(Mathf.Abs(x), Mathf.Abs(y))));
                }
            }
            for (int i = 1; i < v.Count - 1; i++) { tri.Add(0); tri.Add(i); tri.Add(i + 1); }
            mesh.Clear();
            mesh.SetVertices(v);
            mesh.SetUVs(0, v.ConvertAll(p => new Vector2(p.x + .5f, round ? p.y + .5f : p.y)));
            mesh.SetColors(v.ConvertAll(_ => Color.white));
            mesh.SetTriangles(tri, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
        }

        void OnDestroy() { Destroy(mesh); if (mr) Destroy(mr.material); }
    }
}
