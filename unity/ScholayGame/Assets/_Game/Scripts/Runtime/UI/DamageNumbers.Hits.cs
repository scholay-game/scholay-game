using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 伤害数字 (主创 12-25: a switch in the settings, so that players can see what they deal; smaller; a good critical hit).
    /// Only this machine's own hero's damage, summons, vehicles and burns included. Blows that come close together on one
    /// enemy add up in one number, a burn's ticks in another; a critical hit slams a number of its own down on a torn red
    /// scrap (scripts/crit_art.py) thrown the way the blow went. Everything is drawn from a pool.
    public partial class DamageNumbers
    {
        internal enum Weight { Tick, Plain, Heavy, Crit }

        // ---------------------------------------------------------------- the look, all in one place
        /// The numbers' own font (主创 12-25): Jersey 10, a pixel font whose digits are ten cells high, with strokes two cells wide.
        const string FontPath = "Fonts/Jersey10-Regular";
        /// It is drawn into its texture at this size, exactly three texels a cell, unsmoothed, then scaled to Cell canvas pixels a cell.
        /// Half steps still give strokes of whole pixels.
        const int FontSize = 56; const float Texels = 3f;
        static readonly float[] Cell = { 1.5f, 2f, 2.5f, 3f };
        static readonly Color32[] Ink = { new(190, 178, 154, 255), new(255, 244, 215, 255), new(255, 244, 215, 255), new(255, 182, 62, 255) };
        static readonly Color32 Edge = new(36, 24, 22, 255);

        /// Most numbers on screen at once; past it the plainest and oldest goes, a critical hit last.
        internal const int Most = 12;
        /// Blows this close together add up; one number takes no more after Whole seconds.
        const float Together = .26f, TogetherTicks = .75f, Whole = 1.2f, WholeTicks = 2.4f;
        const float PlainLife = .62f, CritLife = .95f, CritHold = .62f;
        const float Lift = .26f;   // how far one rises

        // ---------------------------------------------------------------- whose blow it was

        /// Seat + 1 of the hero a blow counts for, 0 for nobody's (an enemy's, a solo helper's).
        internal static int By(ICombatant owner) =>
            owner is PlayerController { Companion: null } hero ? (LanSession.Active ? hero.LanSeat + 1 : 1) : 0;
        internal static bool Mine(int by) => by > 0 && by == (LanSession.Active ? LanSession.LocalSeat + 1 : 1);

        /// Where a target's number starts: over its head, or beside a tall one's wound, off its face, on the side the blow drives to.
        internal static Vector3 Over(ICombatant target, Vector3 point, float dir)
        {
            if (target is not Enemy e) return point + Vector3.up * .6f;
            float side = Mathf.Sign(dir == 0f ? 1f : dir);
            var feet = e.Body.GroundPoint + Vector3.up * e.Height;
            if (!e.Head(out var head)) return feet + new Vector3(side * .15f, e.bodyHeight + .3f);
            float top = Mathf.Min(head.yMax, feet.y + e.bodyHeight * 2f);   // a raised blade is not its head
            return top - feet.y > 2.5f
                ? new Vector3(side > 0f ? head.xMax + .45f : head.xMin - .45f, Mathf.Min(point.y + .7f, top - .3f))
                : new Vector3(e.X + side * .15f, top + .26f);
        }

        // ---------------------------------------------------------------- showing one

        /// A blow on an enemy as this machine sees it. `slam`: this critical hit gets the whole show (Fx.Impact's answer).
        internal static void Show(Enemy target, in HitInfo info, bool slam)
        {
            target.ShownDamage = info.damage;
            if (!GameSettings.DamageNumbers || !Mine(By(info.owner))) return;
            Hit(target.GetInstanceID(), Over(target, info.point, info.dirX), info.damage, Of(info), info.dirX, slam);
        }

        internal static Weight Of(in HitInfo info) => info.tick ? Weight.Tick : info.critical ? Weight.Crit : info.big || info.meleeFinisher ? Weight.Heavy : Weight.Plain;

        /// A number that is always shown: a boss's dice roll.
        public static void Number(Vector3 world, int value, bool big, bool critical = false) =>
            Hit(0, world, value, critical ? Weight.Crit : big ? Weight.Heavy : Weight.Plain, 1f, critical);

        /// foe: what tells one target from another, 0 = never added to.
        internal static void Hit(int foe, Vector3 world, int value, Weight weight, float dir, bool slam)
        {
            if (!inst || value <= 0) return;
            if (foe != 0) Told += value;
            bool tick = weight == Weight.Tick;
            if (foe != 0)
            {
                Entry on = null;
                foreach (var n in inst.live)
                {
                    if (n.foe != foe) continue;
                    // the rest of the same critical blow, and crits too soon for a show of their own, join the one that is up
                    bool takes = n.slam ? weight == Weight.Crit && n.age < CritHold - .12f && (!slam || n.age < .05f)
                        : !slam && n.tick == tick && n.since < (tick ? TogetherTicks : Together) && n.age < (tick ? WholeTicks : Whole);
                    if (takes && (on == null || n.slam)) on = n;
                }
                if (on != null) { on.Add(value, weight); return; }
            }
            inst.Room(weight);
            var fresh = inst.idle.Count > 0 ? inst.idle.Pop() : new Entry(inst.transform, inst.NumberFont);
            fresh.Begin(foe, inst.Free(world, dir, weight, slam), value, weight, dir == 0f ? 1f : Mathf.Sign(dir), slam);
            inst.live.Add(fresh);
            Peak = Mathf.Max(Peak, inst.live.Count);
        }

        readonly List<Entry> live = new();
        readonly Stack<Entry> idle = new();
        Font numberFont;
        Font NumberFont
        {
            get
            {
                if (numberFont) return numberFont;
                numberFont = Resources.Load<Font>(FontPath);
                numberFont.RequestCharactersInTexture("0123456789", FontSize);
                numberFont.material.mainTexture.filterMode = FilterMode.Point;
                return numberFont;
            }
        }

        /// Screen pixels to a canvas pixel, for cells that come out even at any resolution.
        float Dense
        {
            get
            {
                var cam = canvas.worldCamera ? canvas.worldCamera : Camera.main;
                return cam ? Mathf.Max(.25f, canvas.transform.lossyScale.y * cam.pixelHeight / (cam.orthographicSize * 2f)) : 1f;
            }
        }
        static float Scale(float cell, float dense) => Mathf.Max(1f, Mathf.Round(cell * dense * 2f) * .5f) / dense / Texels;

        /// For tests: the numbers now up, how many were ever made, the most at once.
        internal static int Up => inst ? inst.live.Count : 0;
        internal static int Made { get; private set; }
        internal static int Peak { get; private set; }
        internal static long Told { get; private set; }   // all the damage told so far

        void Room(Weight coming)
        {
            while (live.Count >= Most)
            {
                int out_ = 0;
                for (int i = 1; i < live.Count; i++)
                    if (Rank(live[i]) < Rank(live[out_])) out_ = i;   // the list is oldest first
                Drop(out_);
            }
            static int Rank(Entry n) => n.slam ? 9 : (int)n.weight;
        }

        void Drop(int i) { live[i].Hide(); idle.Push(live[i]); live.RemoveAt(i); }

        /// A place near `world` where no other number is: a little to the sides, then higher.
        Vector3 Free(Vector3 world, float dir, Weight weight, bool slam)
        {
            float side = dir < 0f ? -1f : 1f, wide = weight == Weight.Crit ? 1.1f : .6f, high = weight == Weight.Crit ? .5f : .32f;
            float up = slam ? 0f : Lift;   // where it comes to rest is what counts, for the others too
            Vector3 best = world; float most = float.MinValue;
            for (int i = 0; i < Tries.Length; i++)
            {
                var at = world + new Vector3(Tries[i].x * side + Random.Range(-.06f, .06f), Tries[i].y + Random.Range(-.03f, .03f));
                float gap = float.MaxValue;
                foreach (var n in live)
                {
                    float w = (wide + (n.slam ? 1.1f : .6f)) * .5f, h = (high + (n.slam ? .5f : .32f)) * .5f;
                    gap = Mathf.Min(gap, Mathf.Max(Mathf.Abs(n.Rest.x - at.x) / w, Mathf.Abs(n.Rest.y - at.y - up) / h));
                }
                if (gap >= 1f) return at;
                if (gap > most) { most = gap; best = at; }
            }
            return best;
        }
        static readonly Vector2[] Tries = { new(0f, 0f), new(.55f, .1f), new(-.5f, .16f), new(.12f, .42f), new(.75f, .5f), new(-.55f, .56f), new(.2f, .86f), new(1.15f, .24f), new(.8f, .95f), new(-.4f, 1f) };

        void TickNumbers()
        {
            float dt = Time.deltaTime;
            for (int i = live.Count - 1; i >= 0; i--)
                if (!live[i].Tick(dt, this)) Drop(i);
        }

        Vector2 OnCanvas(Vector3 world)
        {
            var cam = canvas.worldCamera ? canvas.worldCamera : Camera.main;
            if (!cam) return Vector2.zero;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform, cam.WorldToScreenPoint(world),
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cam, out var at);
            return at;
        }

        // ---------------------------------------------------------------- the torn scrap behind a critical hit

        const int ScrapW = 104, ScrapH = 64, ScrapRows = 8, ScrapFrames = 5;
        static Sprite[] scraps;
        static int lastScrap = -1;
        static Sprite Scrap(int row, int frame)
        {
            if (scraps == null || !scraps[0])
            {
                var sheet = Resources.Load<Texture2D>("FxParticles/crit-back");
                if (!sheet) return null;
                scraps = new Sprite[ScrapRows * ScrapFrames];
                for (int i = 0; i < scraps.Length; i++)
                    scraps[i] = Sprite.Create(sheet, new Rect(i % ScrapFrames * ScrapW, sheet.height - (i / ScrapFrames + 1) * ScrapH, ScrapW, ScrapH),
                        new Vector2(46f / ScrapW, 31f / ScrapH), 100f, 0, SpriteMeshType.FullRect);
            }
            return scraps[row * ScrapFrames + frame];
        }

        // ---------------------------------------------------------------- one number

        sealed class Entry
        {
            readonly GameObject go;
            readonly RectTransform rt, face;
            readonly Text text;
            readonly CanvasGroup group;
            readonly Image scrap;
            internal int foe;
            internal Weight weight;
            internal bool slam, tick;
            internal float age, since;
            internal Vector3 at;
            Vector3 from;
            internal Vector3 Rest => slam ? from : from + Vector3.up * Lift;
            int value, row, frame;
            float dir, pop, tilt, scale;

            internal Entry(Transform parent, Font font)
            {
                Made++;
                go = new GameObject("hit number", typeof(RectTransform), typeof(CanvasGroup));
                rt = (RectTransform)go.transform; rt.SetParent(parent, false);
                group = go.GetComponent<CanvasGroup>(); group.blocksRaycasts = group.interactable = false;
                scrap = new GameObject("scrap", typeof(RectTransform)).AddComponent<Image>();
                scrap.rectTransform.SetParent(rt, false);
                scrap.raycastTarget = false;
                scrap.rectTransform.sizeDelta = new Vector2(ScrapW, ScrapH) * 2f;   // two canvas pixels a texel, as FxBurst
                scrap.rectTransform.pivot = new Vector2(46f / ScrapW, 31f / ScrapH);
                text = new GameObject("face", typeof(RectTransform)).AddComponent<Text>();
                face = text.rectTransform; face.SetParent(rt, false); face.sizeDelta = Vector2.zero;
                text.font = font; text.fontSize = FontSize; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
                text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
                var o = text.gameObject.AddComponent<Outline>();
                o.effectColor = Edge; o.effectDistance = new Vector2(Texels, -Texels); o.useGraphicAlpha = true;
            }

            internal void Begin(int foe, Vector3 where, int value, Weight weight, float dir, bool slam)
            {
                this.foe = foe; this.value = value; this.weight = weight; this.dir = dir; this.slam = slam;
                tick = weight == Weight.Tick;
                at = from = where; age = since = 0f; pop = slam ? 0f : 1f;
                tilt = slam ? Random.Range(3f, 9f) * dir : 0f;
                frame = -1;
                if (slam) { do row = Random.Range(0, ScrapRows); while (row == lastScrap); lastScrap = row; }
                scrap.enabled = false;
                scrap.rectTransform.localScale = new Vector3(dir, 1f, 1f);
                face.localRotation = Quaternion.Euler(0f, 0f, tilt);
                go.SetActive(true);
                rt.SetAsLastSibling();
                Write();
                Tick(0f, inst);
            }

            internal void Hide() => go.SetActive(false);

            internal void Add(int more, Weight w)
            {
                value += more; since = 0f; pop = 1f;
                if (w > weight) weight = w;   // a crit among quick shots only turns the number amber and larger
                Write();
            }

            void Write()
            {
                text.text = value.ToString();
                scale = Scale(Cell[(int)(weight == Weight.Crit && !slam ? Weight.Heavy : weight)], inst.Dense);
                text.color = Ink[(int)weight];
            }

            /// False once it is over.
            internal bool Tick(float dt, DamageNumbers home)
            {
                age += dt; since += dt; pop = Mathf.MoveTowards(pop, 0f, dt / .11f);
                return slam ? Slam(home) : Rise(home);
            }

            bool Rise(DamageNumbers home)
            {
                float life = tick ? PlainLife + .3f : PlainLife;
                if (since >= life) return false;
                float drop = Mathf.Max(0f, since - life + .2f);
                at = from + new Vector3(0f, Lift * (1f - Mathf.Exp(-7f * age)) - 3.2f * drop * drop);
                group.alpha = Mathf.Clamp01((life - since) / .14f);
                face.localScale = Vector3.one * scale * (1f + (age < .11f ? .28f : .2f) * pop);
                rt.anchoredPosition = home.OnCanvas(at);
                return true;
            }

            /// Comes down large, bites, holds with a short tremble, then falls away the way the blow went: under a second.
            bool Slam(DamageNumbers home)
            {
                if (age >= CritLife) return false;
                const float land = .07f;
                float size = age < land ? Mathf.Lerp(2.1f, .88f, age / land * (age / land)) : Mathf.Lerp(.88f, 1f, (age - land) / .05f);
                if (since < age) size += .14f * pop;   // more of the same blow came in
                var shake = Vector2.zero;
                if (age > land && age < land + .16f)
                {   // a few hard jolts, each weaker, never the same
                    float k = 1f - (age - land) / .16f; int beat = (int)(age * 45f) * 7919 + row * 131;
                    shake = new Vector2(Mathf.PerlinNoise(beat * .37f, 3.1f) - .5f, Mathf.PerlinNoise(7.7f, beat * .53f) - .5f) * (13f * k);
                }
                float fall = Mathf.Max(0f, age - CritHold);
                at = from + new Vector3(dir * .9f * fall, .25f * fall - 4.6f * fall * fall);
                group.alpha = Mathf.Clamp01((CritLife - age) / .12f);
                face.localScale = Vector3.one * scale * size;
                face.anchoredPosition = shake;
                face.localRotation = Quaternion.Euler(0f, 0f, tilt - dir * 34f * fall);
                int f = age < land ? -1 : age < land + .035f ? 0 : age < .34f ? 1 : age < CritHold ? 2 : age < CritHold + .14f ? 3 : 4;
                if (f != frame)
                {
                    frame = f; scrap.enabled = f >= 0 && Scrap(row, f);
                    if (scrap.enabled) scrap.sprite = Scrap(row, f);
                }
                // the scrap stays where it was struck while the number drops off it
                scrap.rectTransform.anchoredPosition = home.OnCanvas(from) - home.OnCanvas(at) + shake * .4f;
                rt.anchoredPosition = home.OnCanvas(at);
                return true;
            }
        }
    }
}
