using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 电鳗电池 (首领画像 第 6 节, 主创 12-21). It stands in water that has leaked out of its tank, and water conducts.
    /// - 积水: puddles on the floor, more of them as it is worn down. A live one hurts who stands in it; a jump, or dry floor, does not.
    /// - 放电 (discharge): its hum says which one comes. Short: the puddles near it. Long: all of them.
    /// - 接线柱: the two copper posts have health of their own (PostShare). A blow goes into the post on the side it comes from, half
    ///   of it into the tank; out of a jump the post takes it twice. One post gone, its discharges reach half as far.
    /// - 电极砸地: the shared Slam. 漏电弹 (balls): balls of current hop along the floor, a random number of them, each onto its circle.
    /// - 鳗鱼探头 (peek): bubbles gather on one side, then the eel bites out through the glass along its line.
    /// - 过载 (overload), after the first post: all the floor is wet and goes live like a chequerboard, faster and faster, for
    ///   about 5 seconds; the tank is hot and shocks who touches it.
    /// - Both posts gone: it shorts out and lies for ShortSeconds. The eel's eyes light, it gets up, a ring of current goes out.
    public partial class Enemy
    {
        internal sealed class EelKit : BossKit
        {
            internal const float PostShare = .3f, ShortSeconds = 3f, LeakAt = .45f, NearReach = 3.6f, OnePostReach = 4.9f, BallHop = .52f;
            const float Pitch = 4.3f, CellWide = 2.15f, CellDeep = 1.3f, ArtPixel = .02f, HotEvery = 1.1f;
            static readonly float[] Beats = { 1f, .9f, .8f, .7f, .62f, .56f, .52f };   // the chequerboard's

            /// One puddle.
            sealed class Cell
            {
                internal float x, depth, size, wants, live;
                internal int colour, shape;
                internal bool flip;
                internal SpriteRenderer sr, wet;   // the water, and the damp floor round it
                internal readonly HashSet<PlayerController> heroes = new(); internal readonly HashSet<Summon> summons = new();
                internal int dmg;
                internal Hazard h;
                internal float clock, length;
            }
            sealed class Ball { internal float x0, depth, t, spin; internal int hops, dir; internal float hop; internal SpriteRenderer sr; internal readonly List<Hazard> circles = new(); }

            readonly List<Cell> cells = new();
            readonly List<Ball> balls = new();
            readonly float[] post = { 1f, 1f }, postHit = { 0f, 0f };   // the rear one, the front one: what is left of each
            readonly SpriteRenderer[] posts = new SpriteRenderer[2];
            readonly HashSet<PlayerController> hot = new(); readonly HashSet<Summon> hotSummons = new();
            static Dictionary<string, int[]> seats; static int[] corners;
            bool overloadDue, shortDue, longOne, slept;
            float leak, arcAt, beatAt, hotClock, sparkClock, farFor;
            int beat, toThrow; float throwAt;

            // ---- for checks
            internal int PostsLeft => (post[0] > 0f ? 1 : 0) + (post[1] > 0f ? 1 : 0);
            internal float PostLeft(int i) => post[i];
            /// The side of it (-1, 1) where a post still stands; the hero's own if both or none do.
            internal float PostSide(float x) { float own = Mathf.Sign(x - e.body.x); return PostsLeft != 1 ? own : post[1] > 0f ? Mathf.Sign(e.facing) : -Mathf.Sign(e.facing); }
            internal bool? ForceLong; internal int ForceBalls;
            internal int Wet { get { int n = 0; foreach (var c in cells) if (c.wants > 0f) n++; return n; } }
            internal int Charging { get { int n = 0; foreach (var c in cells) if (c.h && c.h.Pending) n++; return n; } }
            internal int BallsOut => balls.Count;
            internal bool Overloading => Doing("overload") && e.State == EnemyState.Strike;
            internal bool Shorted => Fallen;
            internal int LiveColour { get; private set; }
            /// The nearest place to x, depth no puddle that is about to go live, or has just done so, covers.
            internal Vector2 DryNear(float x, float depth, bool pendingOnly = true)
            {
                Vector2 best = new(x, depth); float far = 99f;
                for (float dx = -4.5f; dx <= 4.5f; dx += .3f)
                    for (float d = DepthBody.MinDepth + .1f; d <= DepthBody.MaxDepth - .1f; d += .3f)
                    {
                        float at = ClampX(x + dx), len = Mathf.Abs(at - x) + Mathf.Abs(d - depth); if (len >= far) continue;
                        bool dry = Mathf.Abs(at - e.body.x) > e.halfWidth + .7f || Mathf.Abs(d - e.body.depth) > 1f;
                        foreach (var c in cells) if (dry && c.size > .1f && (!pendingOnly || c.h) && Covers(c, at, d, 1.12f)) dry = false;
                        if (dry) { far = len; best = new(at, d); }
                    }
                return best;
            }
            internal Vector2 PuddleNear(float x)
            {
                Cell best = null; foreach (var c in cells) if (c.wants > 0f && (best == null || Mathf.Abs(c.x - x) < Mathf.Abs(best.x - x))) best = c;
                return best == null ? new(x, e.body.depth) : new(best.x, best.depth);
            }
/// Is that place under this puddle's water, as it is drawn (k > 1: or that much of its size from it)?
            static bool Covers(Cell c, float x, float d, float k)
            {
                if (water == null) water = JsonUtility.FromJson<WaterFile>(Resources.Load<TextAsset>("EelWater").text);
                float u = FloorDecal.Across(c.x, c.depth, x, d) / (CellWide * c.size * Drawn) * (c.flip ? -1f : 1f), v = (d - c.depth) / (CellDeep * c.size * Drawn), m = k - 1f;
                bool At(float a, float b) { int n = water.n, col = (int)((a * .49f + .5f) * n), row = (int)((.5f - b * .49f) * n); return Mathf.Abs(a) < 1f && Mathf.Abs(b) < 1f && water.shapes[c.shape][row * n + col] == '1'; }
                return At(u, v) || m > .01f && (At(u + m, v) || At(u - m, v) || At(u, v + m) || At(u, v - m));
            }
            [System.Serializable] class WaterFile { public int n; public string[] shapes; }
            static WaterFile water;
            const float Drawn = 1.3f;   // the picture's cell, water, drops and damp, by the puddle's own size

            internal override float Wait => Low(LeakAt) ? .8f : 1.15f;
            internal override float Rest => e.bossMove.id switch { "overload" => 1.2f, "peek" => 1f, _ => .6f };
            internal override bool Glow(out float glow, out Color colour)
            {
                colour = new Color(.86f, 1f, 1f); glow = 0f;
                if (!Doing("overload")) return false;
                glow = e.State is EnemyState.Windup or EnemyState.Strike ? .03f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(clock * 11f)), 7f) : 0f;   // it flares, and the eel still shows in it
                return glow > 0f;
            }

            // -------------------------------------------------------------- all the time
            void Pour()
            {
                float wide = e.maxX - e.minX; int cols = Mathf.Max(3, Mathf.RoundToInt(wide / Pitch));
                float step = wide / cols;
                for (int c = 0; c < cols; c++)
                    for (int r = 0; r < 2; r++)
                        cells.Add(new Cell { x = e.minX + (c + .5f) * step + Random.Range(-.25f, .25f), depth = (r == 0 ? 1.5f : 4.5f) + (c % 2 == 0 ? .3f : -.3f) + Random.Range(-.1f, .1f), colour = (c + r) % 2, flip = Random.value < .5f });
                int was = -1; foreach (var c in cells) { int k = Random.Range(0, 4); c.shape = was = k == was ? (k + 1 + Random.Range(0, 3)) % 4 : k; }   // no two alike side by side
                var near = new List<Cell>(cells);
                near.Sort((a, b) => (Mathf.Abs(a.x - e.body.x) + a.colour * .1f).CompareTo(Mathf.Abs(b.x - e.body.x) + b.colour * .1f));
                for (int i = 0; i < near.Count && i < 7; i++) near[i].wants = Random.Range(.78f, 1.05f);
            }

            internal override void Tick(float dt)
            {
                if (cells.Count == 0) Pour();
                foreach (var c in cells) TickCell(c, dt);
                for (int i = balls.Count - 1; i >= 0; i--) if (!TickBall(balls[i], dt)) { Drop(ref balls[i].sr); balls.RemoveAt(i); }
                postHit[0] -= dt; postHit[1] -= dt;
            }

            void TickCell(Cell c, float dt)
            {
                c.size = Mathf.MoveTowards(c.size, c.wants, dt * (c.wants > c.size ? 1.4f : .5f));
                if (c.size <= .02f) { Drop(ref c.sr); Drop(ref c.wet); return; }
                if (!c.sr)
                {
                    c.sr = WorldUtil.Rect(e.transform.parent, "Eel's water", Vector3.zero, Vector2.one, Color.white, 0);
                    LanVisual.Track(c.sr); FloorDecal.FadeOnEnd(c.sr);
                    c.wet = WorldUtil.Rect(e.transform.parent, "Eel's damp floor", Vector3.zero, Vector2.one, Color.white, DepthBody.Order(DepthBody.MaxDepth) - 14);   // under every puddle's water
                    LanVisual.Track(c.wet); FloorDecal.FadeOnEnd(c.wet);
                }
                float lit = 0f; bool on = false;
                if (c.h && c.h.Pending) { c.clock += dt; lit = Mathf.Clamp01(c.clock / c.length); }
                else if (c.length > 0f) { on = (c.live += dt) < .2f; if (!on) c.length = 0f; else { if (c.live <= dt) Spark(c); if (c.live < .13f) Shock(c); } }
                float half = CellWide * c.size * Drawn, deep = CellDeep * c.size * Drawn, way = c.flip ? -1f : 1f, shape = .1f + .25f * c.shape;
                FloorDecal.Place(c.wet, SpriteFactory.Kind.ThreatWet, c.x, c.depth, half, deep, way);
                c.wet.color = new Color(shape, 1f, 1f, 1f);
                FloorDecal.Place(c.sr, SpriteFactory.Kind.ThreatWater, c.x, c.depth, half, deep, way);
                c.sr.sortingOrder = DepthBody.Order(DepthBody.MaxDepth) - (on || lit > 0f ? 13 : 12);   // where two run together, the live one shows
                c.sr.color = new Color(shape, 1f, 1f, on ? 1f : Mathf.Lerp(.36f, .9f, lit));
            }

            void Spark(Cell c)
            {
                for (int i = 0; i < 3; i++)
                {
                    float x = c.x + Random.Range(-.75f, .75f) * CellWide * c.size, d = ClampD(c.depth + Random.Range(-.6f, .6f) * CellDeep * c.size);
                    FxClip.Play("eel-spark", Floor(x, d, .25f), DepthBody.Order(d) + 4, width: Random.Range(.8f, 1.5f), angle: Random.Range(-40f, 40f), flip: Random.value < .5f, first: Random.Range(0, 4), share: true);
                }
            }

            /// Who stands in it as it goes live: the drawing decides, no circle round it.
            void Shock(Cell c)
            {
                void Hit(float x, float d) { if (Covers(c, x, d, 1f)) e.StrikeArea(new AttackFootprint(x, d, .06f, .06f, SpriteFactory.Kind.ThreatEllipse), c.dmg, false, 0f, c.heroes, c.summons); }
                if (e.level) { foreach (var h in e.level.Heroes) if (h && h.IsAlive) Hit(h.X, h.Depth); } else if (e.target) Hit(e.target.X, e.target.Depth);
                for (int i = Summon.All.Count - 1; i >= 0; i--) if (i < Summon.All.Count && Summon.All[i]) Hit(Summon.All[i].X, Summon.All[i].Depth);
            }

            /// The puddle goes live this long from now.
            void Charge(Cell c, float after, int dmg)
            {
                if (c.h && c.h.Pending || c.wants <= 0f) return;
                float s = Mathf.Max(c.size, c.wants) * Drawn;
                c.h = Hazard.On(e, new AttackFootprint(c.x, c.depth, CellWide * s, CellDeep * s, SpriteFactory.Kind.ThreatEllipse), after, dmg, TeleBlue, .12f).Unseen();
                c.h.Blast = ""; c.h.LandCue = GameAudio.Cue.StatusShock; c.h.Quiet = true; c.dmg = dmg; c.heroes.Clear(); c.summons.Clear();
                c.clock = 0f; c.length = after; c.live = 0f;
            }

            internal override void Phases(float dt)
            {
                if (Fallen) return;
                if (shortDue) { if (e.body.height > .05f || Overloading) return; shortDue = false; overloadDue = false; Bust(); return; }
                if (Low(LeakAt) && (leak -= dt) <= 0f) { leak = 4f; Leak(); }
                if (Free && overloadDue) { overloadDue = false; e.BeginBossMove(Move("overload")); }
            }
            void Leak()
            {
                Cell next = null; foreach (var c in cells) if (c.wants <= 0f && (next == null || Mathf.Abs(c.x - e.body.x) < Mathf.Abs(next.x - e.body.x))) next = c;
                if (next == null) return;
                next.wants = Random.Range(.78f, 1.05f);
                FxClip.Play("water-splash", Floor(next.x, next.depth), DepthBody.Order(next.depth) + 1, width: 1.4f, share: true);
            }

            // -------------------------------------------------------------- the posts
            [System.Serializable] class SeatRow { public string id; public int[] at; }
            [System.Serializable] class SeatFile { public int[] posts; public SeatRow[] clips; }
            static int[] SeatsOf(string clip)
            {
                if (seats == null)
                {
                    seats = new(); var text = Resources.Load<TextAsset>("EelPosts");
                    if (text) { var file = JsonUtility.FromJson<SeatFile>(text.text); corners = file.posts; foreach (var r in file.clips) seats[r.id] = r.at; }
                }
                return clip != null && seats.TryGetValue(clip, out var at) ? at : null;
            }

            /// The posts where the tank's lid is in the picture shown now. In the pictures they are not listed for they are drawn in.
            internal override void Seat()
            {
                var pics = FxClip.Get("eel-post"); var at = SeatsOf(e.view.clip ? e.view.clip.id : null);
                for (int i = 0; i < 2; i++)
                {
                    if (!posts[i])
                    {
                        if (e.hp <= 0) return;
                        posts[i] = e.Piece("Eel's post", "eel-post", i * 2);
                        posts[i].transform.SetParent(e.transform, false);
                    }
                    var sr = posts[i];
                    sr.enabled = pics != null && at != null;
                    if (!sr.enabled) continue;
                    int k = Mathf.Min(e.view.frame * 4, at.Length - 4) + i * 2;
                    sr.sprite = pics.frames[i * 2 + (post[i] > 0f ? 0 : 1)];
                    float shake = postHit[i] > 0f ? Mathf.Sin(postHit[i] * 90f) * .035f : 0f;
                    sr.transform.localPosition = new Vector3((corners[i] + at[k] + 15f - 127.5f) * ArtPixel + shake, (252f - corners[2 + i] - at[k + 1] - 17.5f) * ArtPixel, 0f);
                    sr.sortingOrder = e.view.sortingOrder + 1;
                    float dim = post[i] > 0f ? Mathf.Lerp(.7f, 1f, post[i]) : 1f; var t = e.view.tint;
                    sr.color = new Color(t.r * dim, t.g * dim, t.b * dim, t.a);
                }
                ArcTick(Time.deltaTime);
            }
            Vector3 PostAt(int i) => posts[i] && posts[i].enabled ? posts[i].transform.position : e.Center + Vector3.up;

            /// The current leaps from one post to the other, another way each time.
            void Arc(float seconds) { arcLeft = Mathf.Max(arcLeft, seconds); arcTurn = 0f; }
            SpriteRenderer arc; float arcLeft, arcTurn;
            void ArcTick(float dt)
            {
                if ((arcLeft -= dt) <= 0f || !posts[0] || !posts[0].enabled) { Drop(ref arc); return; }
                if (!arc) { arc = WorldUtil.Rect(e.transform.parent, "Eel's arc", Vector3.zero, Vector2.one, Color.white, 0); LanVisual.Track(arc); }   // its own light, not the room's
                if ((arcTurn -= dt) <= 0f)
                {
                    arcTurn = Random.Range(.035f, .08f); var pics = FxClip.Get("eel-arc").frames; var was = arc.sprite;
                    do arc.sprite = pics[Random.Range(0, pics.Length)]; while (arc.sprite == was);
                    arc.flipX = Random.value < .5f; arc.flipY = Random.value < .5f;
                }
                float up = -.12f * e.visualScale; Vector3 a = PostAt(0), b = PostAt(1); if (b.x < a.x) (a, b) = (b, a);
                a.y += up; b.y += up;
                arc.transform.position = (a + b) * .5f; arc.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
                float k = Vector2.Distance(a, b) / 3.2f; arc.transform.localScale = new Vector3(k, Mathf.Max(k, .8f) * 1.35f, 1f);
                arc.sortingOrder = e.view.sortingOrder + 3; arc.color = Color.white;
            }
            internal override bool Rage() { Arc(.75f); for (int i = 0; i < 2; i++) FxClip.Play("eel-spark", PostAt(i) + Vector3.up * .2f, e.body.SortingOrder + 6, width: Random.Range(.9f, 1.5f), angle: Random.Range(-90f, 90f), first: Random.Range(0, 4), share: true); GameAudio.Action(GameAudio.Cue.StatusShock, e.body.x, .7f); return true; }

            /// Out of a jump (the hero who struck is in the air on that side) the post takes the blow twice.
            bool FromAbove(float side)
            {
                if (e.level) foreach (var h in e.level.Heroes) if (h && h.IsAlive && h.Body.height > .5f && Mathf.Sign(h.X - e.body.x) == side && Mathf.Abs(h.X - e.body.x) < e.halfWidth + 4f) return true;
                return false;
            }

            internal override int Hit(in HitInfo info)
            {
                if (Fallen || info.dirX == 0f || info.damage <= 0) return info.damage;
                float side = -Mathf.Sign(info.dirX); int i = side == Mathf.Sign(e.facing) ? 1 : 0;
                if (post[i] <= 0f || Overloading) return info.damage;
                post[i] -= info.damage * (FromAbove(side) ? 2f : 1f) / (e.maxHp * PostShare);
                if (postHit[i] <= 0f) { postHit[i] = .18f; FxClip.Play("eel-spark", PostAt(i), e.body.SortingOrder + 5, width: .9f, angle: Random.Range(-60f, 60f), share: true); }
                if (post[i] <= 0f) Break(i);
                return Mathf.Max(1, info.damage / 2);
            }
            void Break(int i)
            {
                Arc(.35f); post[i] = 0f;
                for (int k = 0; k < 3; k++) FxClip.Play("eel-spark", PostAt(i) + new Vector3(Random.Range(-.4f, .4f), Random.Range(0f, .7f), 0f), e.body.SortingOrder + 6, width: Random.Range(1f, 1.8f), angle: Random.Range(-90f, 90f), first: Random.Range(0, 4), share: true);
                GameAudio.Action(GameAudio.Cue.ShieldBreak, e.body.x, .85f); GameAudio.Action(GameAudio.Cue.StatusShock, e.body.x, .8f);
                GameFeel.Quake(e.body.x, .24f, .2f);
                if (PostsLeft == 1) overloadDue = true; else shortDue = true;
            }

            /// Both posts gone: it goes dark and falls on its legs.
            void Bust()
            {
                slept = false;
                GameAudio.Action(GameAudio.Cue.HumShort, e.body.x, .6f);
                Fall("shortout", 4, 8, .4f, ShortSeconds, 1.25f, back: false, beat: .3f);
            }
            /// The eel opens its eyes; the current comes back in a ring over the floor.
            protected override void Rising()
            {
                slept = true;
                var c = Hazard.Circle(e, e.body.x, e.body.depth, 6f, 2.7f, 1.2f, e.attackDamage + 8, true, TeleBlue);
                c.Blast = ""; c.LandCue = GameAudio.Cue.StatusShock;
                GameAudio.Action(GameAudio.Cue.HumLong, e.body.x, 1.2f);
            }
            protected override void Risen() { foreach (var c in cells) if (c.wants > 0f && Mathf.Abs(c.x - e.body.x) < 7f) Spark(c); }
            internal bool Awake => slept;

            // -------------------------------------------------------------- choosing: it hardly moves
            internal override void Turn(float dx, float dt) { }   // its posts keep their sides until it looks for somebody
            void Face() { if (e.target) { float dx = e.target.X - e.body.x; if (Mathf.Abs(dx) > .3f) e.facing = Mathf.Sign(dx); } }
            internal override bool Drift(float dt)
            {
                float dx = e.target.X - e.body.x; farFor = Mathf.Abs(dx) > 9f ? farFor + dt : 0f;
                if (farFor < 1.5f) { e.anim.Play(e.idle); return true; }
                e.facing = Mathf.Sign(dx); e.anim.Play(e.move);
                e.body.x = ClampX(e.body.x + e.facing * e.Stats.Get(Stat.MoveSpeed) * .45f * dt);
                return true;
            }
            internal override float Weight(BossMove m, float adx) => m.id switch
            {
                "peek" => e.Greedy(adx) ? 2.5f : 1f,
                "balls" => adx > 6f ? 2f : 1f,
                "discharge" => 1f + Wet * .08f,
                _ => 1f
            };

            // -------------------------------------------------------------- winding up
            internal override void Start(BossMove m, float windup, int dmg)
            {
                sparkClock = 0f;
                switch (m.id)
                {
                    case "discharge":
                    {   // the more water, the likelier the long hum
                        longOne = ForceLong ?? Random.value < .2f + .05f * Wet; ForceLong = null;
                        windup *= longOne ? 1.75f : 1f; e.timer = e.windupTotal = windup;
                        float reach = longOne ? 99f : NearReach;
                        if (PostsLeft == 1) reach = longOne ? OnePostReach : NearReach * .5f;
                        Cell nearest = null; int n = 0;
                        foreach (var c in cells)
                        {
                            if (c.wants <= 0f) continue;
                            float far = Mathf.Abs(c.x - e.body.x);
                            if (nearest == null || far < Mathf.Abs(nearest.x - e.body.x)) nearest = c;
                            if (far <= reach) { Charge(c, windup, dmg); n++; }
                        }
                        if (n == 0 && nearest != null) Charge(nearest, windup, dmg);
                        e.BeginWindupSound(longOne ? GameAudio.Cue.HumLong : GameAudio.Cue.HumShort);
                        break;
                    }
                    case "balls":
                        Face();
                        toThrow = ForceBalls > 0 ? ForceBalls : Random.Range(2, Low(LeakAt) ? 6 : 5); ForceBalls = 0;
                        e.BeginWindup(GameAudio.Cue.WindupShot, false, .7f);
                        break;
                    case "peek":
                        Face();
                        e.BeginWindup(GameAudio.Cue.FishFloat, true, .6f);
                        break;
                    case "overload":
                        beat = 0; beatAt = 0f; hotClock = 0f; arcAt = 0f; hot.Clear(); hotSummons.Clear();
                        foreach (var c in cells) c.wants = 1.12f;   // it bursts out of every seam
                        Shade(new Color(.02f, .05f, .08f, .4f), windup + 6.6f);
                        e.BeginWindupSound(GameAudio.Cue.HumLong, .8f);
                        break;
                }
            }

            internal override void Windup(float dt)
            {
                var clip = e.moveClip; float done = Done;
                switch (e.bossMove.id)
                {
                    case "discharge":
                        e.anim.Hold(clip, (int)(clock / .09f) % 3);
                        PostSparks(dt, longOne ? .16f : .26f);
                        break;
                    case "balls":
                        e.anim.Hold(e.idle, (int)(clock / .14f) % 9);
                        if ((sparkClock -= dt) <= 0f)
                        {   // the crack in the glass
                            sparkClock = .15f;
                            FxClip.Play("eel-spark", OnBody(Random.Range(1.55f, 1.75f), Random.Range(1.75f, 2.45f)), e.body.SortingOrder + 4, width: .6f + done * .7f, angle: Random.Range(-70f, 70f), share: true);
                        }
                        break;
                    case "peek":
                        e.anim.Hold(clip, done < .3f ? (int)(clock / .1f) % 2 : 2);
                        if (Near(out var hero) && done < .6f) e.body.depth = Mathf.MoveTowards(e.body.depth, hero.Depth, 2.2f * dt);
                        break;
                    case "overload":
                        e.anim.Hold(clip, (int)(clock / .07f) % 3);
                        PostSparks(dt, .12f); if (clock >= arcAt) { arcAt = clock + Random.Range(.3f, .6f); Arc(.16f); }
                        break;
                }
            }
            void PostSparks(float dt, float every)
            {
                if ((sparkClock -= dt) > 0f) return;
                sparkClock = every * Random.Range(.7f, 1.3f);
                int i = PostsLeft == 1 ? (post[0] > 0f ? 0 : 1) : Random.Range(0, 2);
                FxClip.Play("eel-spark", PostAt(i) + new Vector3(Random.Range(-.15f, .15f), .2f, 0f), e.body.SortingOrder + 4, width: Random.Range(.7f, 1.3f), angle: Random.Range(-90f, 90f), share: true);
            }

            // -------------------------------------------------------------- striking
            internal override void Strike(int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "discharge":
                        e.timer = .3f;
                        GameFeel.Quake(e.body.x, longOne ? .22f : .12f, .18f);
                        Arc(longOne ? .42f : .28f);
                        break;
                    case "balls": e.timer = toThrow * .32f + .1f; throwAt = 0f; break;
                    case "peek":
                        e.timer = .34f;
                        e.WarnForward(1.3f, .14f, e.halfWidth + 1.1f * e.visualScale, .62f, TeleRed);
                        GameAudio.Action(GameAudio.Cue.EelThrowB, e.body.x, .7f); GameAudio.Action(GameAudio.Cue.ShieldBreak, e.body.x, 1.3f);
                        break;
                    case "overload":
                        e.timer = .4f; foreach (float b in Beats) e.timer += b;
                        LiveColour = Random.Range(0, 2); Next(dmg);
                        break;
                }
            }

            /// The other half of the board comes on.
            void Next(int dmg)
            {
                if (beat >= Beats.Length) return;
                LiveColour = 1 - LiveColour;
                foreach (var c in cells) if (c.colour == LiveColour) Charge(c, Beats[beat], dmg);
                beatAt = clock + Beats[beat]; beat++;
                if (beat > 1) GameAudio.Action(GameAudio.Cue.HumShort, e.body.x, .9f + beat * .07f);
            }

            internal override bool StrikeTick(float dt, int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "discharge": e.anim.Hold(e.moveClip, 2); break;
                    case "balls":
                        e.anim.Hold(e.idle, (int)(clock / .14f) % 9);
                        if (toThrow > 0 && (throwAt -= dt) <= 0f) { throwAt = .32f; toThrow--; Loose(dmg, balls.Count == 0); }
                        break;
                    case "peek":
                        e.anim.Hold(e.moveClip, 3 + (int)(clock / .06f) % 3);
                        if (e.timer > .1f) e.StrikeForward(dt, dmg, true); else e.HideTele();
                        break;
                    case "overload":
                        e.anim.Hold(e.moveClip, (int)(clock / .06f) % 3);
                        if (clock >= beatAt) Next(dmg);
                        Hot(dt, dmg);
                        if (e.timer <= 0f) foreach (var c in cells) c.wants = Mathf.Min(c.wants, Mathf.Abs(c.x - e.body.x) < 9.5f ? .95f : 0f);   // most of it runs off
                        break;
                }
                return false;
            }

            /// Who touches the tank is shocked, once every HotEvery seconds.
            void Hot(float dt, int dmg)
            {
                if ((hotClock += dt) >= HotEvery) { hotClock = 0f; hot.Clear(); hotSummons.Clear(); }
                e.StrikeArea(new AttackFootprint(e.body.x, e.body.depth, e.halfWidth + .35f, .8f, SpriteFactory.Kind.ThreatEllipse), dmg, false, 0f, hot, hotSummons);
                if ((sparkClock -= dt) > 0f) return;
                sparkClock = .11f;
                FxClip.Play("eel-spark", OnBody(Random.Range(-2.2f, 2.2f), Random.Range(.2f, 3.2f)), e.body.SortingOrder + 4, width: Random.Range(.7f, 1.4f), angle: Random.Range(-90f, 90f), share: true);
            }

            internal override void RecoverPose(float done)
            {
                if (e.bossMove.id == "peek" && done < .55f) e.anim.Hold(e.moveClip, 6 + Mathf.Min(2, (int)(done / .18f)));
                else e.anim.Hold(e.idle, (int)(done * 5f) % 9);
            }

            // -------------------------------------------------------------- the balls
            void Loose(int dmg, bool aimed)
            {
                float from = e.body.x + e.facing * e.halfWidth * .85f;
                var b = new Ball { x0 = from, dir = e.facing > 0f ? 1 : -1, depth = aimed && Near(out var hero) ? ClampD(hero.Depth) : Random.Range(DepthBody.MinDepth + .4f, DepthBody.MaxDepth - .4f), hops = Random.Range(3, 6) };
                b.sr = e.Piece("Eel's ball", "eel-ball", 0);
                var m = Move("balls"); float hop = Hop;
                if (aimed && e.target) { float far = Mathf.Abs(e.target.X - from); hop = Mathf.Clamp(far / Mathf.Max(1f, Mathf.Round(far / Hop)), 1.9f, 3.1f); }   // the first comes down where the hero stands
                b.hop = hop;
                for (int i = 1; i <= b.hops; i++)
                {
                    float x = b.x0 + b.dir * hop * i; if (x < e.minX || x > e.maxX) { b.hops = Mathf.Max(1, i - 1); break; }
                    float lands = i * BallHop, shows = Mathf.Min(lands, .8f);
                    var c = Hazard.Circle(e, x, b.depth, m.radius, m.depthHalf, shows, dmg, false, TeleBlue, startAfter: lands - shows);
                    c.Blast = "eel-spark"; c.BlastLift = .2f; c.LandCue = GameAudio.Cue.StatusShock; c.Launched = true;
                    b.circles.Add(c);
                }
                balls.Add(b);
                GameAudio.Action(GameAudio.Cue.EelCannonA, e.body.x, 1.1f);
            }
            const float Hop = 2.5f;

            bool TickBall(Ball b, float dt)
            {
                if (!b.sr) return false;
                b.t += dt; b.spin += dt;
                float n = b.t / BallHop; int i = (int)n; float k = n - i;
                if (i >= b.hops) { FxClip.Play("shot-fizzle", b.sr.transform.position, DepthBody.Order(b.depth) + 3, width: 1.2f, share: true); return false; }
                float start = i == 0 ? 1.7f * (1f - k) : 0f, high = start + 4f * (i == 0 ? .5f : 1.25f) * k * (1f - k) + .35f, s = DepthBody.Scale(b.depth);
                b.sr.sprite = FxClip.Get("eel-ball").frames[(int)(b.spin / .06f) % 8];
                b.sr.transform.position = Floor(b.x0 + b.dir * b.hop * n, b.depth, high * s);
                b.sr.transform.localScale = Vector3.one * s;
                b.sr.sortingOrder = DepthBody.Order(b.depth) + 2;
                return true;
            }

            internal override void End()
            {
                foreach (var b in balls) { foreach (var c in b.circles) if (c) c.Cancel(); Drop(ref b.sr); }
                balls.Clear();
                foreach (var c in cells) { if (c.h) c.h.Cancel(); Drop(ref c.sr); Drop(ref c.wet); }
                cells.Clear();
                Drop(ref posts[0]); Drop(ref posts[1]); Drop(ref arc); arcLeft = 0f;
            }
        }
    }
}
