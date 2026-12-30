using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 食梦貘 (首领画像 第 13 节, 主创 12-21): it plays the hero's own dream back at them.
    /// - 录梦 (record): the canopy mists over and a violet ribbon turns round the hero for RecordFor seconds: where they go and every
    ///   blow they strike is kept in a bubble over its head. 回放 (play): some while later the bubble breaks and "the hero in the
    ///   dream" walks the same way and strikes the same blows, at the hero. Now and then it keeps nothing (the bubble floats off).
    /// - 催眠波 (wave): two of the three lines ahead of it. 机械爪 (claw): for whoever stands still; otherwise it keeps its distance.
    /// - 噩梦 (nightmare), once, at NightmareAt: the picture violet and turned over, the sounds drawn out, bad dreams from both sides.
    ///   From then on it records two stretches and plays both at once.
    /// - Once, at SleepAt, it really falls asleep for SleepFor seconds. What it takes meanwhile swells the bubble at its nose; that
    ///   breaks as it wakes and comes back as a ring of dreams, the more of them the more it took.
    public partial class Enemy
    {
        internal sealed class TapirKit : BossKit
        {
            internal const float RecordFor = 3f, SleepFor = 3f, NightmareFor = 5f, NightmareAt = .5f, SleepAt = .3f, StillFor = 1.5f, FullSleep = .06f;
            internal const int RingLeast = 6, RingMost = 15, MostDeeds = 7;
            const float Lead = .5f, Outline = .85f, GhostBlow = 1.45f;

            // ---- what is kept of a hero
            struct Look { internal Sprite art; internal Vector3 at, size; internal float turn, alpha; internal int over; }
            sealed class Snap { internal float at, x, depth, height, facing; internal Look[] looks; }
            sealed class Deed { internal float at; internal bool far, shown, done; internal float x, depth, way; }
            sealed class Dream { internal readonly List<Snap> snaps = new(); internal readonly List<Deed> deeds = new(); }
            sealed class Ghost { internal Dream dream; internal float clock; internal int next; internal SpriteRenderer[] looks; internal SpriteRenderer lying; internal float facing; internal PlayerController hero; }
            /// A bad dream on its way, or (wide) a turn of the hypnotic wave.
            sealed class Bolt
            {
                internal SpriteRenderer sr, shade; internal float x, depth, vx, vd, age, life, bob; internal float from = float.NaN; internal int dmg; internal bool wide;
                internal HashSet<PlayerController> heroes = new(); internal HashSet<Summon> summons = new();
            }
            readonly List<Dream> kept = new(); readonly List<Ghost> ghosts = new(); readonly List<Bolt> bolts = new();
            readonly List<SpriteRenderer> clouds = new(), minds = new();
            Dream taking; PlayerController dreamer; SpriteRenderer[] parts; float takeClock, nextSnap, lastDeed; int shots, stretches; PlayerState was;
            SpriteRenderer ringBack, ringFront, nose, veil; float veilClock = 9f, nightClock, nextWave, stillClock, stillX, stillD, playIn, floatOff, taken, noseOut; int waves, dark = 1; bool night, slept, feinted, waveAgain;

            // ---- for checks
            internal bool Recording => taking != null;
            internal int Kept => kept.Count;
            internal int Ghosts => ghosts.Count;
            internal int Deeds { get { int n = 0; foreach (var d in kept) n += d.deeds.Count; foreach (var g in ghosts) n += g.dream.deeds.Count; return n; } }
            internal int Bolts => bolts.Count;
            internal bool GhostAt(out float x, out float depth) { x = depth = 0f; if (ghosts.Count == 0 || !ghosts[0].looks[0]) return false; x = lastGhost.x; depth = lastGhost.y; return ghosts[0].clock > 0f; }
            Vector2 lastGhost;
            internal bool Dreaming => Doing("nightmare") && e.State == EnemyState.Strike;
            internal int DarkLane => dark;
            internal int Rung { get; private set; }
            internal bool? ForceFeint; internal float? ForceGap;
            internal void Dreamt() { night = true; }
            internal void Slept() { slept = true; }
            internal bool Coming(float x, float depth, out float inSeconds, out float side)
            {   // the nearest bad dream headed for this place
                inSeconds = 99f; side = 0f;
                foreach (var b in bolts)
                {
                    float deep = b.wide ? LaneWidth * .5f : .55f, t = Mathf.Abs(b.vx) < .1f ? 99f : (x - b.x) / b.vx;
                    if (t < -.05f || t > inSeconds || Mathf.Abs(b.depth + b.vd * t - depth) > deep) continue;
                    inSeconds = t; side = depth >= b.depth + b.vd * t ? 1f : -1f;
                }
                return inSeconds < 90f;
            }

            LayeredClip Clip(string id) => e.assetsRef.Clip("tapirmech-" + id);
            internal override bool Untouchable => Doing("nightmare");
            internal override float Wait => night ? .7f : 1f;
            internal override float Rest => e.bossMove.id switch { "record" => .3f, "play" => .8f, "nightmare" => 1.6f, "wake" => 1f, "claw" => .8f, _ => .6f };
            internal override bool Unseen(BossMove m) => m.id != "claw";
            internal override bool Rage() { for (int i = 0; i < 4; i++) Speck(Head(Random.Range(-.8f, .8f), Random.Range(-.2f, .6f)), Random.value < .5f); GameAudio.Action(GameAudio.Cue.Bubble, e.body.x, .8f); return true; }
            Vector3 Head(float dx, float dy) { var at = e.view && e.view.Head(out var r) ? new Vector3(r.center.x, r.yMax, 0f) : OnBody(0f, 3f); return at + new Vector3(e.facing * dx, dy, 0f); }
            void Speck(Vector3 at, bool left) => FxBurst.Play("dream-bits", at, e.body.SortingOrder + 6, left: left, share: true);

            // -------------------------------------------------------------- 录梦
            void Take(PlayerController hero)
            {
                dreamer = hero; taking = new Dream(); takeClock = nextSnap = 0f; lastDeed = -1f; shots = hero.ShotsFired; was = hero.State;
                var found = new List<SpriteRenderer>();
                foreach (var name in new[] { "Body", "Over", "NearWeapon/Sprite", "FarWeapon/Sprite" })
                    if (hero.View.transform.Find(name) is { } t && t.TryGetComponent(out SpriteRenderer sr)) found.Add(sr);
                parts = found.ToArray();
            }
            void TickTake(float dt)
            {
                if (taking == null) { Drop(ref ringBack); Drop(ref ringFront); return; }
                if (!dreamer || !dreamer.IsAlive) { taking = null; return; }
                Ring();
                takeClock += dt;
                if (takeClock >= nextSnap)
                {
                    nextSnap += 1f / 30f; var foot = Floor(dreamer.X, dreamer.Depth); int body = parts[0].sortingOrder;
                    var s = new Snap { at = takeClock, x = dreamer.X, depth = dreamer.Depth, height = dreamer.Body.height, facing = dreamer.Facing, looks = new Look[parts.Length] };
                    for (int i = 0; i < parts.Length; i++)
                    {
                        var r = parts[i]; if (!r || !r.enabled || !r.sprite) continue;
                        s.looks[i] = new Look { art = r.sprite, at = r.transform.position - foot, size = r.transform.lossyScale, turn = r.transform.eulerAngles.z, alpha = r.color.a, over = r.sortingOrder - body };
                    }
                    taking.snaps.Add(s);
                }
                bool shot = dreamer.ShotsFired > shots, began = dreamer.State != was && dreamer.State is PlayerState.Attack or PlayerState.Melee or PlayerState.Punch or PlayerState.Cast;
                shots = dreamer.ShotsFired; was = dreamer.State;
                if ((shot || began) && takeClock - lastDeed > .34f && taking.deeds.Count < MostDeeds)
                {   // the blow lands a moment after it begins, a shot is out at once
                    lastDeed = takeClock; float at = Mathf.Min(RecordFor, takeClock + (shot ? 0f : .16f));
                    taking.deeds.Add(new Deed { at = at, far = shot || dreamer.State == PlayerState.Cast, x = dreamer.X, depth = dreamer.Depth, way = dreamer.Facing });
                }
                if (takeClock < RecordFor) return;
                kept.Add(taking); GameAudio.Action(GameAudio.Cue.Tape, dreamer.X, 1.15f); GameAudio.Action(GameAudio.Cue.Bubble, e.body.x);
                taking = null;
                if (--stretches > 0) { Take(dreamer); return; }
                bool nothing = ForceFeint ?? (!feinted && Random.value < .3f); feinted = nothing;
                if (nothing) { floatOff = 1.6f; playIn = 0f; } else playIn = ForceGap ?? Random.Range(.7f, 3f);
            }
            /// The ribbon turns round the hero: half of it behind them, half in front.
            void Ring()
            {
                if (!ringBack) { ringBack = e.Piece("Dream ribbon", "tp-ring-back", 0); ringFront = e.Piece("Dream ribbon", "tp-ring-front", 0); }
                var b = FxClip.Get("tp-ring-back"); var f = FxClip.Get("tp-ring-front"); if (b == null || f == null) return;
                int i = (int)(Time.time / .07f) % b.frames.Length; ringBack.sprite = b.frames[i]; ringFront.sprite = f.frames[i];
                float k = DepthBody.Scale(dreamer.Depth) * Mathf.Clamp01(takeClock / .25f + (kept.Count > 0 ? 1f : 0f));
                var at = Floor(dreamer.X, dreamer.Depth, dreamer.Body.height + .62f + .07f * Mathf.Sin(Time.time * 3.1f)); var c = new Color(1f, 1f, 1f, .85f);
                foreach (var r in new[] { ringBack, ringFront }) { r.transform.position = at; r.transform.localScale = new Vector3(k, k, 1f); r.color = c; }
                ringBack.sortingOrder = DepthBody.Order(dreamer.Depth) - 3; ringFront.sortingOrder = DepthBody.Order(dreamer.Depth) + 5;
            }
            /// What it has kept hangs over its head, the dreamer small inside.
            void TickClouds(float dt)
            {
                while (clouds.Count > kept.Count) { int last = clouds.Count - 1; var c = clouds[last]; Drop(ref c); clouds.RemoveAt(last); var m = minds[last]; Drop(ref m); minds.RemoveAt(last); }
                while (clouds.Count < kept.Count)
                {
                    var d = kept[clouds.Count]; clouds.Add(e.Piece("Dream bubble", "tp-bubble", 0));
                    var m = e.Piece("Dream bubble", "tp-bubble", 0); m.sprite = d.snaps.Count > 0 ? d.snaps[d.snaps.Count / 2].looks[0].art : null; minds.Add(m);
                }
                float gone = floatOff > 0f ? Mathf.Clamp01(floatOff / 1.6f) : 1f;
                for (int i = 0; i < clouds.Count; i++)
                {
                    float w = Mathf.Sin(Time.time * 1.7f + i * 2f);
                    var at = Head(-.75f - i * 1.15f, .15f - i * .5f + .08f * w + (1f - gone) * 2.2f); float k = (.78f - i * .1f) * (1f + .03f * w);
                    clouds[i].transform.position = at; clouds[i].transform.localScale = new Vector3(k, k, 1f); clouds[i].sortingOrder = e.body.SortingOrder + 3; clouds[i].color = new Color(1f, 1f, 1f, .92f * gone);
                    var m = minds[i]; if (!m.sprite) continue;
                    float small = .52f / Mathf.Max(.1f, LayeredCharacterView.FrameOf(m.sprite).top); m.transform.position = at + new Vector3(.05f, -.3f, 0f); m.transform.localScale = new Vector3(small, small, 1f);
                    m.sortingOrder = e.body.SortingOrder + 4; m.color = new Color(.42f, .3f, .55f, .9f * gone);
                }
                if (floatOff > 0f && (floatOff -= dt) <= 0f) kept.Clear();
            }

            // -------------------------------------------------------------- 回放
            /// Two that would walk in each other's shoes: the second goes the same way a line further up or down.
            static void Apart(Dream one, Dream other)
            {
                float gap = 0f; int n = Mathf.Min(one.snaps.Count, other.snaps.Count); if (n == 0) return;
                for (int i = 0; i < n; i++) gap += Mathf.Abs(one.snaps[i].depth - other.snaps[i].depth) + .4f * Mathf.Abs(one.snaps[i].x - other.snaps[i].x);
                if (gap / n > 1.3f) return;
                float by = other.snaps[0].depth > (DepthBody.MinDepth + DepthBody.MaxDepth) * .5f ? -1.9f : 1.9f;
                foreach (var s in other.snaps) s.depth = ClampD(s.depth + by);
                foreach (var d in other.deeds) d.depth = ClampD(d.depth + by);
            }
            void Wake(Dream d)
            {
                var g = new Ghost { dream = d, clock = -Outline, hero = e.target };
                g.looks = new SpriteRenderer[4]; for (int i = 0; i < 4; i++) { g.looks[i] = new GameObject("The hero in the dream").AddComponent<SpriteRenderer>(); g.looks[i].transform.SetParent(e.transform.parent, false); g.looks[i].color = Color.clear; if (i == 0) LanVisual.Track(g.looks[i]); }
                g.lying = new GameObject("The dreamer's outline").AddComponent<SpriteRenderer>(); g.lying.transform.SetParent(e.transform.parent, false); LanVisual.Track(g.lying);
                ghosts.Add(g);
            }
            void Off(Ghost g)
            {
                for (int i = 0; i < g.looks.Length; i++) Drop(ref g.looks[i]);
                Drop(ref g.lying); ghosts.Remove(g);
            }
            float Toward(Ghost g, float x, float else_) => g.hero && g.hero.IsAlive && Mathf.Abs(g.hero.X - x) > .1f ? Mathf.Sign(g.hero.X - x) : else_;
            void TickGhosts(float dt)
            {
                for (int n = ghosts.Count - 1; n >= 0; n--)
                {
                    var g = ghosts[n]; g.clock += dt; var snaps = g.dream.snaps;
                    if (snaps.Count == 0 || g.clock > RecordFor + .35f) { if (snaps.Count > 0) Speck(new Vector3(lastGhost.x, DepthBody.ScreenY(lastGhost.y) + 1f, 0f), n % 2 == 0); Off(g); continue; }
                    while (g.next < snaps.Count - 1 && snaps[g.next + 1].at <= g.clock) g.next++;
                    var s = snaps[g.next]; if (n == 0) lastGhost = new Vector2(s.x, s.depth);
                    // where it is about to strike: it looks that way, and the place shows
                    float facing = s.facing;
                    foreach (var d in g.dream.deeds)
                    {
                        if (!d.shown && g.clock >= d.at - Lead)
                        {
                            d.shown = true; d.way = Toward(g, d.x, d.way);
                            if (!d.far) { var h = Hazard.On(e, new AttackFootprint(ClampX(d.x + d.way * GhostBlow), d.depth, 1.45f, .7f, SpriteFactory.Kind.ThreatEllipse), Mathf.Max(.2f, d.at - g.clock), e.attackDamage, TeleViolet, 0f); h.Blast = "tp-hit"; h.BlastLift = .4f; h.LandCue = GameAudio.Cue.SwingHeavy; }
                        }
                        if (d.shown && g.clock < d.at + .3f) facing = d.way;
                        if (d.done || g.clock < d.at) continue;
                        d.done = true;
                        if (d.far) { Send(d.x + d.way * .7f, d.depth, d.way * 8f, 0f, 1.7f, e.attackDamage).from = d.x; GameAudio.Action(GameAudio.Cue.Bubble, d.x, 1.2f); }
                    }
                    float up = Mathf.Clamp01((g.clock + .25f) / .25f), fade = Mathf.Clamp01((RecordFor + .35f - g.clock) / .35f), thin = .62f + .1f * Mathf.Sin(Time.time * 11f + n);
                    int order = DepthBody.Order(s.depth);
                    for (int i = 0; i < g.looks.Length; i++)
                    {
                        var sr = g.looks[i]; bool on = i < s.looks.Length && s.looks[i].art && up > 0f; sr.enabled = on; if (!on) continue;
                        var l = s.looks[i]; float turn = facing * s.facing < 0f ? -1f : 1f;
                        sr.sprite = l.art; sr.sortingOrder = order + l.over; sr.color = new Color(.66f, .5f, .95f, thin * up * fade * l.alpha);
                        sr.transform.position = Floor(s.x, s.depth) + new Vector3(l.at.x * turn, l.at.y, 0f);
                        sr.transform.localScale = new Vector3(l.size.x * turn, l.size.y, 1f); sr.transform.rotation = Quaternion.Euler(0f, 0f, l.turn * turn);
                    }
                    // first only its outline, on the floor where it will get up
                    var first = snaps[0]; float lie = Mathf.Clamp01((g.clock + Outline) / .3f) * (1f - up);
                    g.lying.enabled = lie > 0f && first.looks[0].art;
                    if (!g.lying.enabled) continue;
                    g.lying.sprite = first.looks[0].art; g.lying.sortingOrder = 4; g.lying.color = new Color(.36f, .16f, .52f, .78f * lie);
                    g.lying.transform.position = Floor(first.x, first.depth); g.lying.transform.localScale = new Vector3(first.looks[0].size.x, -Mathf.Abs(first.looks[0].size.y) * .42f, 1f);
                }
            }

            // -------------------------------------------------------------- bad dreams on their way
            static readonly string[] Faces = { "tp-eye", "tp-teeth", "tp-curl" };
            Bolt Send(float x, float depth, float vx, float vd, float life, int dmg, bool wide = false)
            {
                var b = new Bolt { x = x, depth = depth, vx = vx, vd = vd, life = life, dmg = dmg, wide = wide, bob = Random.value * 6f };
                b.sr = e.Piece("Bad dream", wide ? "tp-ripple" : Faces[Random.Range(0, Faces.Length)], 0); b.sr.color = Color.clear;
                b.shade = WorldUtil.Rect(e.transform.parent, "Bad dream", Vector3.zero, Vector2.one, Color.clear, 2, SpriteFactory.Kind.Circle);
                bolts.Add(b); return b;
            }
            void TickBolts(float dt)
            {
                for (int i = bolts.Count - 1; i >= 0; i--)
                {
                    var b = bolts[i]; b.age += dt; b.x += b.vx * dt; b.depth += b.vd * dt;
                    bool over = b.age >= b.life || b.depth < DepthBody.MinDepth - .8f || b.depth > DepthBody.MaxDepth + .8f || b.x < e.minX - 5f || b.x > e.maxX + 5f;
                    float k = DepthBody.Scale(Mathf.Clamp(b.depth, 0f, DepthBody.MaxDepth)), a = Mathf.Clamp01(Mathf.Min(b.age / .12f, (b.life - b.age) / .2f)), sway = Mathf.Sin(Time.time * 5f + b.bob);
                    var foot = new Vector3(b.x, DepthBody.ScreenY(b.depth), 0f); float dir = b.vx < 0f ? -1f : 1f;
                    if (b.wide)
                    {   // the turns of the wave: they lean over the line one after another, each a little larger
                        float grow = Mathf.Min(1f, .55f + b.age * 1.2f); b.sr.transform.position = foot + Vector3.up * (.95f * grow + .06f * sway);
                        b.sr.transform.localScale = new Vector3(dir * k * .55f * grow, k * grow, 1f); if (FxClip.Get("tp-ripple") is { } turns) b.sr.sprite = turns.frames[(int)((b.age + 1f) / .06f) % turns.frames.Length];
                    }
                    else { b.sr.transform.position = foot + Vector3.up * (.72f + .09f * sway); b.sr.transform.localScale = new Vector3(dir * k, k * (1f + .06f * sway), 1f); b.sr.transform.rotation = Quaternion.Euler(0f, 0f, 7f * sway); }
                    b.sr.color = new Color(1f, 1f, 1f, a * (b.wide ? .8f : 1f)); b.sr.sortingOrder = DepthBody.Order(Mathf.Clamp(b.depth, 0f, DepthBody.MaxDepth)) + 3;
                    b.shade.transform.position = foot; b.shade.transform.localScale = new Vector3((b.wide ? 1.2f : .8f) * k / .32f, .22f * k / .32f, 1f); b.shade.color = new Color(.05f, .02f, .08f, .34f * a);
                    if (!over && b.age > .08f)
                    {
                        int got = e.StrikeArea(new AttackFootprint(b.x, b.depth, b.wide ? .55f : .42f, b.wide ? LaneWidth * .5f - .16f : .36f, SpriteFactory.Kind.ThreatBox), b.dmg, false, dir, b.heroes, b.summons, from: b.from);
                        b.from = float.NaN;
                        if (got > 0 && !b.wide) { FxClip.Play("tp-pop", b.sr.transform.position, b.sr.sortingOrder + 1, width: 1f, flip: dir < 0f, share: true); GameAudio.Action(GameAudio.Cue.Bubble, b.x, 1.4f); over = true; }
                    }
                    if (!over) continue;
                    Drop(ref b.sr); if (b.shade) Destroy(b.shade.gameObject); bolts.RemoveAt(i);
                }
            }

            // -------------------------------------------------------------- all the time
            internal override void Tick(float dt)
            {
                TickClouds(dt); TickVeil(dt);
                if (!e.Alive || e.hp <= 0) return;
                TickTake(dt); TickGhosts(dt); TickBolts(dt);
                if (e.target)
                {
                    if (Mathf.Abs(e.target.X - stillX) > .25f || Mathf.Abs(e.target.Depth - stillD) > .2f) { stillX = e.target.X; stillD = e.target.Depth; stillClock = 0f; }
                    else stillClock += dt;
                }
                if (Fallen) Nose(); else Drop(ref nose);
            }
            internal override void Phases(float dt)
            {
                if (Fallen || !Free) return;
                if (!night && Low(NightmareAt)) { night = true; Forget(); e.BeginBossMove(Move("nightmare")); return; }
                if (night && !slept && Low(SleepAt)) { slept = true; Forget(); taken = 0f; Fall("doze", 3, 7, .55f, SleepFor, .06f, true, .3f); return; }
                if (playIn > 0f && kept.Count > 0 && (playIn -= dt) <= 0f) { playIn = .01f; e.BeginBossMove(Move("play")); }
            }
            /// Whatever it was dreaming of, it is gone.
            void Forget() { taking = null; kept.Clear(); playIn = floatOff = 0f; stretches = 0; }
            internal override bool May(BossMove m, float adx) => m.id switch
            {
                "record" => taking == null && kept.Count == 0 && ghosts.Count == 0 && e.target && e.target.View,
                "claw" => adx < 4.2f || stillClock > StillFor,
                "wave" => adx > 2.2f,
                _ => true
            };
            internal override float Weight(BossMove m, float adx) => m.id switch { "record" => 3f, "claw" => stillClock > StillFor ? 3f : 1f, _ => 1.2f };
            internal override bool Drift(float dt) => Near(out _) && Keep(4.6f, 8f, 1f, dt);

            // -------------------------------------------------------------- winding up
            internal override void Start(BossMove m, float windup, int dmg)
            {
                Turn(e.target ? e.target.X - e.body.x : e.facing, 0f);
                switch (m.id)
                {
                    case "record": GameAudio.Action(GameAudio.Cue.Tape, e.body.x, .9f); break;
                    case "play": e.BeginWindup(null, true); GameAudio.Action(GameAudio.Cue.TapeBack, e.body.x); for (int i = 0; i < kept.Count; i++) { if (i > 0) Apart(kept[0], kept[i]); Wake(kept[i]); } break;
                    case "wave": waveAgain = night; e.BeginWindup(GameAudio.Cue.WindupBlink, false); Lines(windup, dmg); break;
                    case "claw": e.BeginWindup(GameAudio.Cue.WindupMelee, true); break;
                    case "nightmare": e.BeginWindup(null, true); GameAudio.Action(GameAudio.Cue.Nightmare, e.body.x); Shade(new Color(.17f, .05f, .27f, .55f), windup + NightmareFor + .8f); break;
                }
            }
            AttackFootprint Claws => new AttackFootprint(ClampX(e.body.x + e.facing * 2.5f), e.body.depth, 1.75f, .7f, SpriteFactory.Kind.ThreatEllipse);
            /// Two of the three lines ahead of it; the third stays clear.
            void Lines(float after, int dmg)
            {
                dark = (dark + 1 + Random.Range(0, 2)) % 3; float end = e.facing > 0f ? e.maxX + .6f : e.minX - .6f, from = e.body.x + e.facing * .8f;
                for (int i = 0; i < 3; i++)
                {
                    if (i == dark) continue;
                    var h = Hazard.On(e, new AttackFootprint((from + end) * .5f, LaneCentre(i), Mathf.Abs(end - from) * .5f, LaneWidth * .5f - .16f, SpriteFactory.Kind.ThreatDream), after, dmg, Color.white, .3f);   // the turns show the rest; the haze of one wave is gone before the next draws its own
                    h.Quiet = true;
                }
            }
            const float WaveSpeed = 12f;
            void Roll(int dmg)
            {
                var heroes = new HashSet<PlayerController>(); var summons = new HashSet<Summon>();   // the turns of one wave strike once between them
                for (int i = 0; i < 3; i++)
                    if (i != dark) for (int n = 0; n < 3; n++) { var b = Send(e.body.x + e.facing * (.9f - n * 1.05f), LaneCentre(i), e.facing * WaveSpeed, 0f, 3f, dmg, true); b.age = -.05f * n; b.from = e.body.x; b.heroes = heroes; b.summons = summons; }
                GameAudio.Action(GameAudio.Cue.Bubble, e.body.x, .7f); GameFeel.Shake(.12f, .15f);
            }

            internal override void Windup(float dt)
            {
                switch (e.bossMove.id)
                {
                    case "record": e.anim.Hold(e.moveClip, Mathf.Min(6, (int)(Done * 7f))); break;
                    case "play": e.anim.Hold(e.moveClip, Mathf.Min(4, (int)(Done * 5f))); break;
                    case "wave": case "nightmare": e.anim.Hold(e.moveClip, 1 + Mathf.Min(3, (int)(Done * 4f))); break;
                    case "wake": e.anim.Hold(e.moveClip, Mathf.Min(2, (int)(Done * 3f))); break;
                    case "claw":
                        e.anim.Hold(e.moveClip, Mathf.Min(4, (int)(Done * 5f)));
                        if (e.target && Done < .62f)
                        {   // it comes for whoever is not coming
                            float gap = Mathf.Abs(e.target.X - e.body.x); Turn(e.target.X - e.body.x, dt);
                            if (gap > 2.6f) e.body.x = ClampX(e.body.x + e.facing * Mathf.Min(9f * dt, gap - 2.6f));
                            e.body.depth = Mathf.MoveTowards(e.body.depth, e.target.Depth, 3f * dt);
                        }
                        e.ShowTele(Claws, TeleRed); e.markedArea.Draw(e.tele, e.warningColor, Done);
                        break;
                }
            }

            // -------------------------------------------------------------- doing it
            internal override void Strike(int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "record": e.timer = .35f; if (e.target) { stretches = night ? 2 : 1; Take(e.target); } break;
                    case "play":
                        e.timer = .5f; playIn = 0f; for (int i = 0; i < kept.Count; i++) FxClip.Play("tp-pop", clouds.Count > i ? clouds[i].transform.position : Head(-.8f, .2f), e.body.SortingOrder + 6, width: 1.5f, flip: i % 2 == 1, share: true);
                        GameAudio.Action(GameAudio.Cue.Bubble, e.body.x, .9f); kept.Clear();
                        break;
                    case "wave": e.timer = waveAgain ? 1.6f : .5f; Roll(dmg); break;
                    case "claw":
                        e.timer = .28f; e.hitHeroes.Clear(); e.hitSummons.Clear(); e.ShowTele(Claws, TeleRed); e.HitMarkedArea(dmg, true, fist: true); e.HideTele();
                        GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .85f); GameFeel.Shake(.18f, .14f);
                        break;
                    case "nightmare": e.timer = NightmareFor + .3f; nightClock = 0f; nextWave = .55f; waves = 0; veilClock = 0f; turned = false; break;
                    case "wake":
                        e.timer = .5f; Rung = RingLeast + Mathf.RoundToInt((RingMost - RingLeast) * Mathf.Clamp01(taken / (e.maxHp * FullSleep)));
                        float start = Random.value * 6.28f;
                        for (int i = 0; i < Rung; i++)
                        {   // all round, but no two as fast, none quite where the last would have it
                            float a = start + (i + Random.Range(-.22f, .22f)) * 6.2832f / Rung, fast = i % 3 == 0 ? 6.6f : Random.Range(4.4f, 5.6f);
                            Send(e.body.x + Mathf.Cos(a) * .8f, e.body.depth + Mathf.Sin(a) * .35f, Mathf.Cos(a) * fast, Mathf.Sin(a) * fast * .55f, 3f, dmg).from = e.body.x;
                        }
                        GameAudio.Action(GameAudio.Cue.Bubble, e.body.x, .6f); GameFeel.Quake(e.body.x, .26f, .25f);
                        break;
                }
            }
            bool turned;
            internal override bool StrikeTick(float dt, int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "record": e.anim.Hold(e.moveClip, 7); break;
                    case "play": e.anim.Hold(e.moveClip, Mathf.Min(7, 5 + (int)(clock / .14f))); break;
                    case "wave":
                        e.anim.Hold(e.moveClip, 5 + (int)(clock / .1f) % 4);
                        if (waveAgain && clock > .36f && clock - dt <= .36f) Lines(.8f, dmg);
                        if (waveAgain && clock >= 1.16f) { waveAgain = false; Roll(dmg); }
                        break;
                    case "claw": e.anim.Hold(e.moveClip, clock < .1f ? 5 : 6); break;
                    case "wake": e.anim.Hold(e.moveClip, Mathf.Min(6, 3 + (int)(clock / .1f))); break;
                    case "nightmare": NightTick(dt, dmg); break;
                }
                return false;
            }

            // -------------------------------------------------------------- 噩梦
            void NightTick(float dt, int dmg)
            {
                nightClock += dt; e.anim.Hold(e.moveClip, 5 + (int)(nightClock / .16f) % 4);
                if (!turned && nightClock >= VeilIn) { turned = true; NightmareView.Begin(NightmareFor - VeilIn); }
                if (nightClock >= NightmareFor - VeilIn && nightClock - dt < NightmareFor - VeilIn) veilClock = 0f;   // it turns back behind the same dark
                if (nightClock < nextWave || nightClock > NightmareFor - .9f || !e.target) return;
                nextWave += .82f; float side = waves++ % 2 == 0 ? -1f : 1f;
                // five rows from one side; two that lie together stay open, and which ones changes
                int open = Random.Range(0, 4); if (open == lastOpen) open = (open + 2) % 4; lastOpen = open;
                float x = e.target.X + side * 10.5f;
                for (int r = 0; r < 5; r++) if (r != open && r != open + 1) Send(x + side * Random.Range(0f, 1.4f), .55f + r * 1.2f, -side * Random.Range(7f, 8f), 0f, 3.2f, dmg);
                GameAudio.Action(GameAudio.Cue.Bubble, e.target.X + side * 7f, .8f);
            }
            int lastOpen = -1;
            const float VeilIn = .28f;
            /// Dark closes over the picture for a moment: it turns over behind it.
            void TickVeil(float dt)
            {
                if (veilClock > VeilIn * 2.2f) { Drop(ref veil); return; }
                veilClock += dt; float k = veilClock < VeilIn ? veilClock / VeilIn : 1f - (veilClock - VeilIn) / (VeilIn * 1.2f);
                if (!veil) { veil = WorldUtil.Rect(e.transform.parent, "Nightmare", new Vector3(e.body.x, 0f, 0f), new Vector2(90f, 30f), Color.clear, 3000); LanVisual.Track(veil); }
                veil.color = new Color(.10f, .03f, .17f, .97f * Mathf.Clamp01(k * 1.25f));
            }

            // -------------------------------------------------------------- 真睡
            internal override int Hit(in HitInfo info) { if (Fallen) taken += info.damage; return info.damage; }   // a fallen boss gets no Hurt
            protected override void Landed() { noseOut = 0f; GameAudio.Action(GameAudio.Cue.Snore, e.body.x); }   // no stars, no thud: it nods off
            protected override void Lying(float lying, float dt)
            {
                if ((int)(lying / 1.45f) != (int)((lying - dt) / 1.45f)) GameAudio.Action(GameAudio.Cue.Snore, e.body.x, Random.Range(.92f, 1.02f));
                if ((int)(lying / .42f) != (int)((lying - dt) / .42f)) FxClip.Play("tp-small", Head(.35f, .1f) + new Vector3(Random.Range(-.3f, .5f), Random.Range(0f, .5f), 0f), e.body.SortingOrder + 4, width: Random.Range(.22f, .42f), share: true);
                float want = Mathf.Lerp(.35f, .7f, lying / SleepFor) + 1.05f * Mathf.Clamp01(taken / (e.maxHp * FullSleep));
                noseOut = Mathf.MoveTowards(noseOut, want, 1.6f * dt);
            }
            void Nose()
            {
                if (noseOut <= 0f) return;
                if (!nose) nose = e.Piece("Dream at its nose", "tp-bubble", 0);
                float w = 1f + .06f * Mathf.Sin(Time.time * 4.3f), k = noseOut * w; nose.transform.position = Head(.55f + .3f * k, -.15f + .35f * k); nose.transform.localScale = new Vector3(e.facing * k, k * (2f - w), 1f);
                nose.sortingOrder = e.body.SortingOrder + 5; nose.color = new Color(1f, 1f, 1f, .94f);
            }
            protected override void Rising()
            {
                if (nose) { FxClip.Play("tp-pop", nose.transform.position, e.body.SortingOrder + 6, width: 1.4f + noseOut, flip: e.facing < 0f, share: true); Speck(nose.transform.position, e.facing < 0f); }
                noseOut = 0f; GameAudio.Action(GameAudio.Cue.Bubble, e.body.x, .75f);
            }
            protected override void Risen() => e.BeginBossMove(Move("wake"));

            internal override void EndMove() { if (Doing("nightmare") && turned) { turned = false; NightmareView.Begin(0f); } }
            internal override void End()
            {
                Forget(); Drop(ref ringBack); Drop(ref ringFront); Drop(ref nose); Drop(ref veil); veilClock = 9f; TickClouds(0f);
                for (int i = ghosts.Count - 1; i >= 0; i--) Off(ghosts[i]);
                foreach (var b in bolts) { Drop(ref b.sr); if (b.shade) Destroy(b.shade.gameObject); }
                bolts.Clear();
            }
        }
    }
}
