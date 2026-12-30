using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 巨型山魈 (首领画像 第 12 位, 主创 12-21): it runs the yard, from above and from the ground by turns.
    /// - 爬缆 (climb): a cable comes down, up it goes, out of reach. Up there it points crates down for no telling how long: the lamps
    ///   along the wall light one after another to where the next falls. The crates stay, in the way; broken, some have food in them.
    ///   It comes down swinging, from the side of the cable it has hold of.
    /// - 腾跃 (leap), 重拳 (fists): two to four, it beats the ground first. 呼群 (call): crates shake, and what is in them comes out.
    /// - 捶胸 (chest): low beats, then a blow all round.
    /// - 调度高峰 (peak), once at PeakAt: up the cable, every lamp red, crates and rocks for PeakSeconds.
    /// - 扯缆 (rip), once at RipAt: tears the lines out of its back and lies numb for NumbSeconds; then the chest. From there on it
    ///   stays on the ground, in its bare look.
    public partial class Enemy
    {
        internal sealed class MandrillKit : BossKit
        {
            internal const float PeakAt = .5f, RipAt = .28f, PeakSeconds = 6f, NumbSeconds = 3f, FoodShare = .35f;
            internal const int MostCrates = 5, CrateBlows = 3;
            internal const float Perch = 1.6f;   // its face stays in the picture, its feet out of reach
            const float RopeX = 1.107f, LampStep = 2.8f, LampY = 2.35f, LeapHalf = 1.55f, LeapDeep = .75f, ChestHalf = 3.5f, ChestDeep = 1.5f;
            // where the cable is in each frame of the swing, from where it is while it climbs
            static readonly float[] Sway = { 0f, -.26f, -.45f, -.55f, -.48f, -.25f, .05f, .25f, .2f };

            enum Up { No, Climb, Stay, Hop, Back, Fly }
            Up up; float upClock;
            sealed class Crate { internal SpriteRenderer sr; internal BossPart part; internal float x, depth, shake; internal int kind, left; internal bool opens; }
            sealed class Lamp { internal SpriteRenderer sr; internal float x, red; internal int shows; }
            sealed class Cable { internal SpriteRenderer sr; internal float x, sway, down; internal bool held; }
            sealed class Order { internal int from, to, at; internal float clock; internal float depth; internal int kind; }
            readonly List<Crate> crates = new(); readonly List<Lamp> lamps = new(); readonly List<Order> orders = new();
            readonly Cable[] cable = { new(), new() };
            readonly HashSet<PlayerController> hit = new(); readonly HashSet<Summon> hitS = new();
            bool peaked, ripped; float stayFor, callAt, fromX, fromD, fromH, toX, toD, flown, nextFall, smashAt; int hopTo; bool landed;

            // ---- for checks
            internal bool Bare => ripped;
            internal bool High => up != Up.No;
            internal int Crates => crates.Count;
            internal int Lit { get { int n = 0; foreach (var l in lamps) if (l.shows > 0) n++; return n; } }
            internal int Blows { get; private set; }
            internal override bool MoreBlows => Doing("fists") && Blows < wants;
            internal int Side { get; private set; }                      // of the hero, the cable it comes down on: -1 left, 1 right
            internal int Foods { get; private set; }
            internal int Fell { get; private set; }
            internal int Let { get; private set; }
            internal bool Peaking => Doing("peak") && up != Up.No;
            internal int? ForceBlows, ForceSide; internal float? ForceStay;
            internal void Peaked() { peaked = true; }
            internal void Ripped() { ripped = true; }
            internal void Lay(float x, float depth, int kind) => Stand(x, depth, kind);

            LayeredClip Clip(string id) => e.assetsRef.Clip("mandrill-" + id);
            internal override bool Untouchable => up is Up.Stay or Up.Hop or Up.Back || up == Up.Climb && e.body.height > .8f || up == Up.Fly && e.body.height > 1f;
            internal override bool Unseen(BossMove m) => m.id is "fists" or "climb" && up != Up.Fly && up != Up.Back || m.id == "rip" || m.id == "call";
            internal override float Wait => ripped ? .5f : .8f;
            internal override float Rest => e.bossMove.id switch { "climb" or "peak" => 1f, "fists" => .7f, "chest" => .7f, "call" => .4f, _ => .75f };
            internal override bool Rage() { Dust(3); return true; }
            void Dust(int n)
            {
                for (int i = 0; i < n; i++) { float s = i % 2 == 0 ? 1f : -1f; Puff(e.body.x + s * (.9f + .5f * i), e.body.depth + (i - 1) * .3f, s < 0f, i == 1 ? -1 : 2); }
            }
            void Puff(float x, float depth, bool left, int over = 2) =>
                FxBurst.Play("boss-dust", Floor(x, ClampD(depth)), DepthBody.Order(ClampD(depth)) + over, left: left, share: true, tint: new Color(.5f, .42f, .33f));

            // -------------------------------------------------------------- crates
            static readonly float[] CrateWide = { 1.7f, 1.2f, 2.3f };
            static readonly string[] CrateClip = { "md-crate-a", "md-crate-b", "md-crate-c" };
            void Stand(float x, float depth, int kind)
            {
                if (ripped && !e.Alive) return;
                if (crates.Count >= MostCrates) Smash(crates[0], false);
                var c = new Crate { x = x, depth = depth, kind = kind, left = CrateBlows, shake = .18f };
                c.sr = WorldUtil.Rect(e.transform.parent, "Mandrill's crate", Vector3.zero, Vector2.one, Color.white, 0);   // the colours it fell in
                if (FxClip.Get(CrateClip[kind]) is { } look) c.sr.sprite = look.frames[0]; LanVisual.Track(c.sr);
                c.part = new BossPart(e, x, depth, CrateWide[kind] * .45f, 1.3f, "货箱", (by, info) => Beaten(c), true);
                crates.Add(c); Seat(c);
            }
            void Seat(Crate c)
            {
                float k = DepthBody.Scale(c.depth); c.sr.transform.position = Floor(c.x + (c.shake > 0f ? Mathf.Sin(Time.time * 71f) * .05f : 0f), c.depth, -.04f);
                c.sr.transform.localScale = new Vector3(k, k, 1f); c.sr.sortingOrder = DepthBody.Order(c.depth);
            }
            bool Beaten(Crate c)
            {
                if (c.left <= 0) return false;
                c.left--; c.shake = .16f; GameAudio.Action(GameAudio.Cue.CrateSmash, c.x, 1.45f);
                if (c.left > 0) return true;
                Smash(c, true); return true;
            }
            void Smash(Crate c, bool byHero)
            {
                if (!crates.Remove(c)) return;
                c.left = 0; c.part.Gone(); Drop(ref c.sr);
                GameAudio.Action(GameAudio.Cue.CrateSmash, c.x); GameFeel.Shake(.14f, .12f);
                FxBurst.Play("crate-break", Floor(c.x, c.depth, .5f), DepthBody.Order(c.depth) + 2, left: Random.value < .5f, share: true);
                FxClip.Play("md-broken", Floor(c.x, c.depth, -.04f), DepthBody.Order(c.depth) - 1, width: CrateWide[c.kind] * 1.35f * DepthBody.Scale(c.depth), flip: Random.value < .5f, share: true);
                if (c.opens) { Let++; var m = e.level ? e.level.SpawnMinion(ClampX(c.x), c.depth) : null; if (m) Puff(c.x, c.depth, false); }
                else if (byHero && Random.value < FoodShare && e.target && e.level) { Foods++; e.level.FunFood(e.target, 0, c.x, c.depth); }
            }
            static void KeepOff(Crate c, PlayerController h)
            {
                float wide = CrateWide[c.kind] * .5f + .32f; const float deep = .42f;
                if (!h.IsAlive || h.Body.height > 1f) return;
                float u = (h.X - c.x) / wide, v = (h.Depth - c.depth) / deep, m = Mathf.Sqrt(u * u + v * v);
                if (m >= 1f) return;
                if (m < .05f) { u = h.X < c.x ? -1f : 1f; v = 0f; m = 1f; }
                h.Body.x = Mathf.Clamp(c.x + u / m * wide, LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX); h.Body.depth = ClampD(c.depth + v / m * deep);
            }

            // -------------------------------------------------------------- the lamps along the wall
            void Lamps()
            {
                if (lamps.Count > 0) return;
                int n = Mathf.Max(3, Mathf.FloorToInt((e.maxX - e.minX) / LampStep)); float at = (e.minX + e.maxX - (n - 1) * LampStep) * .5f;
                for (int i = 0; i < n; i++)
                {
                    var l = new Lamp { x = at + i * LampStep, sr = e.Piece("Mandrill's lamp", "md-lamp", 0) };
                    l.sr.transform.position = new Vector3(l.x, LampY + (i * 7 % 3 - 1) * .07f, 0f); l.sr.transform.localScale = new Vector3(i * 5 % 3 == 0 ? -.8f : .8f, .8f, 1f); l.sr.sortingOrder = DepthBody.Order(DepthBody.MaxDepth) - 15;
                    lamps.Add(l);
                }
            }
            int LampBy(float x) { int best = 0; for (int i = 1; i < lamps.Count; i++) if (Mathf.Abs(lamps[i].x - x) < Mathf.Abs(lamps[best].x - x)) best = i; return best; }
            void TickLamps(float dt)
            {
                bool all = Peaking && up == Up.Stay;
                for (int i = 0; i < lamps.Count; i++) lamps[i].shows = all ? ((int)(upClock / .22f) + i) % 5 == 0 ? 0 : 2 : (lamps[i].red -= dt) > 0f ? (int)(lamps[i].red / .09f) % 3 == 2 ? 0 : 2 : 0;
                for (int i = orders.Count - 1; i >= 0; i--)
                {   // the light runs along the wall to the lamp it falls under
                    var o = orders[i]; o.clock += dt; const float Step = .1f;
                    int gone = (int)(o.clock / Step), span = Mathf.Abs(o.to - o.from), way = o.to >= o.from ? 1 : -1;
                    if (gone > o.at) { o.at = gone; GameAudio.Action(GameAudio.Cue.YardLamp, lamps[Mathf.Clamp(o.from + way * Mathf.Min(gone, span), 0, lamps.Count - 1)].x, .9f + .04f * gone); }
                    for (int k = Mathf.Max(0, gone - 1); k <= Mathf.Min(gone, span); k++) { var l = lamps[o.from + way * k]; if (l.shows == 0) l.shows = 1; }
                    if (gone < span) continue;
                    orders.RemoveAt(i); lamps[o.to].red = .95f; FallHere(lamps[o.to].x, o.depth, o.kind, .95f);
                }
                foreach (var l in lamps) { var d = FxClip.Get("md-lamp"); if (d != null) l.sr.sprite = d.frames[l.shows]; }
            }
            void FallHere(float x, float depth, int kind, float delay)
            {
                Fell++;
                Drops(x, depth, CrateWide[kind] * .5f + .25f, .55f, delay, e.attackDamage, CrateClip[kind], "", null, GameAudio.Cue.BossLand, CrateWide[kind], 0f, (rx, rd) => { Puff(rx - .7f, rd - .1f, true); Puff(rx + .8f, rd, false, -1); if (e.Alive) Stand(rx, rd, kind); GameFeel.Quake(e.body.x, .2f, .15f); });
            }
            /// The next crate: under the lamp nearest the hero, or one beside it.
            void Send(bool near)
            {
                if (!e.target || lamps.Count == 0) return;
                int to = Mathf.Clamp(LampBy(e.target.X) + (near ? 0 : Random.value < .5f ? -1 : 1), 0, lamps.Count - 1), from = LampBy(e.body.x);
                if (Mathf.Abs(from - to) < 3) from = Mathf.Clamp(to + (from >= to ? 3 : -3), 0, lamps.Count - 1);
                orders.Add(new Order { from = from, to = to, depth = ClampD(e.target.Depth + (near ? 0f : Random.Range(-1f, 1f))), kind = Random.Range(0, 3) });
            }

            // -------------------------------------------------------------- the cables
            void Hang(int i, float x) { var c = cable[i]; if (!c.sr) { c.sr = e.Piece("Mandrill's cable", "md-cable", 0); c.down = 0f; GameAudio.Action(GameAudio.Cue.Cable, x, 1.15f); } c.x = x; }
            void TickCables(float dt)
            {
                for (int i = 0; i < 2; i++)
                {
                    var c = cable[i]; if (!c.sr) continue;
                    bool wanted = up is Up.Climb or Up.Stay or Up.Hop or Up.Back || i == held && Doing("climb") && e.State == EnemyState.Windup || i == held && Doing("peak") && e.State == EnemyState.Windup;
                    c.down = Mathf.MoveTowards(c.down, wanted ? 1f : 0f, dt * (wanted ? 2.6f : 1.4f));
                    if (c.down <= 0f && !wanted) { Drop(ref c.sr); continue; }
                    c.sway = Mathf.MoveTowards(c.sway, 0f, dt * 5f);
                    c.sr.transform.position = new Vector3(c.x, RoomSpace.Top + 3f + (1f - Mathf.SmoothStep(0f, 1f, c.down)) * 13f, 0f);
                    c.sr.transform.rotation = Quaternion.Euler(0f, 0f, c.held ? 0f : c.sway * Mathf.Sin(Time.time * 7f) + 1.2f * Mathf.Sin(Time.time * 1.7f + i * 2f));
                    float k = e.visualScale * DepthBody.Scale(e.body.depth); c.sr.transform.localScale = new Vector3(k, 1.45f, 1f); c.sr.sortingOrder = e.body.SortingOrder - 1;
                }
            }
            int held;
            /// The cable goes through its hands: where the picture has it.
            void Hold(LayeredClip clip, int frame, float shift = 0f)
            {
                e.anim.Hold(clip, frame);
                var c = cable[held]; if (!c.sr) return;
                c.held = true; c.x = e.body.x + e.facing * (RopeX + shift) * e.visualScale * DepthBody.Scale(e.body.depth);
            }

            // -------------------------------------------------------------- all the time
            internal override void Tick(float dt)
            {
                TickDrops(); TickLamps(dt); TickCables(dt);
                foreach (var c in crates) { c.shake = Mathf.Max(0f, c.shake - dt); Seat(c); if (e.level) foreach (var h in e.level.Heroes) if (h) KeepOff(c, h); }
                if ((smashAt -= dt) > 0f || !e.Alive || up != Up.No && up != Up.Fly || e.body.height > .6f) return;
                for (int i = crates.Count - 1; i >= 0; i--)                  // it walks over what is in its own way
                    if (Mathf.Abs(crates[i].x - e.body.x) < CrateWide[crates[i].kind] * .5f + .7f && Mathf.Abs(crates[i].depth - e.body.depth) < .6f) { Smash(crates[i], false); smashAt = .15f; break; }
            }
            internal override void Phases(float dt)
            {
                if (Fallen || !Free) return;
                if (!peaked && Low(PeakAt)) { peaked = true; e.BeginBossMove(Move("peak")); return; }
                if (!ripped && Low(RipAt)) { ripped = true; e.BeginBossMove(Move("rip")); }
            }
            internal override bool May(BossMove m, float adx) => m.id switch { "climb" => !ripped, "leap" => !ripped && adx > 3.6f, "call" => !ripped && crates.Count > 0,   // without its lines it only closes in
                 "fists" => ripped ? adx < 7f : adx < 4.6f, _ => true };
            internal override float Weight(BossMove m, float adx) => m.id switch { "fists" => ripped ? 2.6f : 1.7f, "climb" => 1.5f, "chest" => adx < 3.6f ? 1f : .2f, _ => 1f };

            // -------------------------------------------------------------- winding up
            AttackFootprint Fist => new AttackFootprint(ClampX(e.body.x + e.facing * 2.3f), e.body.depth, 1.65f, .62f, SpriteFactory.Kind.ThreatEllipse);
            AttackFootprint Mark => new AttackFootprint(toX, toD, LeapHalf, LeapDeep, SpriteFactory.Kind.ThreatEllipse);
            void Show(AttackFootprint area, Color tint, float k) { e.ShowTele(area, tint); e.markedArea.Draw(e.tele, e.warningColor, k); }
            void Aim(float x, float depth) { toX = ClampX(x); toD = ClampD(depth); }
            internal override void Start(BossMove m, float windup, int dmg)
            {
                Turn(e.target ? e.target.X - e.body.x : e.facing, 0f);
                hit.Clear(); hitS.Clear(); landed = false; up = Up.No; pounded = -1;
                switch (m.id)
                {
                    case "fists": wants = ForceBlows ?? Random.Range(2, 5); Blows = 0; e.BeginWindup(GameAudio.Cue.WindupHeavy, true); break;
                    case "leap": e.BeginWindup(GameAudio.Cue.WindupPounce, true); break;
                    case "chest": e.BeginWindup(GameAudio.Cue.WindupHeavy, true); break;
                    case "call": GameAudio.Action(GameAudio.Cue.MandrillCall, e.body.x); Shaken(2); break;
                    case "climb": case "peak": Lamps(); held = 0; Hang(0, e.body.x + e.facing * RopeX * e.visualScale * DepthBody.Scale(e.body.depth)); cable[0].sway = 5f; if (m.id == "peak") GameAudio.Action(GameAudio.Cue.MandrillCall, e.body.x, .8f); break;
                    case "rip": GameAudio.Action(GameAudio.Cue.MandrillCall, e.body.x, .7f); break;
                }
            }
            int pounded, wants;
            /// Every `beat` seconds of the wind-up, once.
            bool Beat(float beat) { int n = (int)(clock / beat); if (n == pounded) return false; pounded = n; return true; }
            void Shaken(int n)
            {
                crates.Sort((a, b) => Mathf.Abs(a.x - e.body.x).CompareTo(Mathf.Abs(b.x - e.body.x)));
                for (int i = 0; i < crates.Count; i++) crates[i].opens = i < n;
            }
            internal override void Windup(float dt)
            {
                switch (e.bossMove.id)
                {
                    case "fists":
                        if (Done < .6f)
                        {   // both fists on the ground first
                            bool down = (int)(clock / .13f) % 2 == 1; e.anim.Hold(ripped ? Clip("bare-move") : Clip("call"), ripped ? down ? 2 : 4 : down ? 1 : 0);
                            if (Beat(.26f) && pounded > 0) { GameAudio.Action(GameAudio.Cue.BossLand, e.body.x, 1.25f); GameFeel.Shake(.1f, .1f); Puff(e.body.x + e.facing * 1.7f, e.body.depth - .1f, e.facing < 0f); }
                            if (e.target) e.body.depth = Mathf.MoveTowards(e.body.depth, e.target.Depth, 1.6f * dt);
                        }
                        else Raise((Done - .6f) / .4f, dt);
                        e.ShowTele(Fist, TeleRed);
                        break;
                    case "leap":
                        e.anim.Hold(Clip("attack-leap"), 1 + Mathf.Min(3, (int)(Done * 4f)));
                        if (e.target && Done < .72f) { Aim(e.target.X, e.target.Depth); Turn(toX - e.body.x, 0f); }
                        Show(Mark, TeleRed, Done * .7f); break;
                    case "chest":
                        e.anim.Hold(Clip(ripped ? "bare-chest" : "chest"), 1 + (int)(clock / .11f) % (ripped ? 3 : 5));
                        if (Beat(.22f)) { GameAudio.Action(GameAudio.Cue.BossLand, e.body.x, .6f + .03f * pounded); GameFeel.Shake(.07f + .02f * pounded, .1f); }
                        Show(new AttackFootprint(e.body.x, e.body.depth, ChestHalf, ChestDeep, SpriteFactory.Kind.ThreatEllipse), TeleOrange, Done); break;
                    case "call":
                        e.anim.Hold(e.moveClip, 1 + Mathf.Min(3, (int)(Done * 4f)));
                        foreach (var c in crates) if (c.opens) { c.shake = .1f; if (Beat(.3f)) GameAudio.Action(GameAudio.Cue.CrateSmash, c.x, 1.7f); }
                        break;
                    case "climb": case "peak": if (Done > .55f) Hold(Clip("climb"), 0); else e.anim.Hold(Clip("call"), 1 + Mathf.Min(1, (int)(Done * 5f))); break;
                    case "rip":
                        e.anim.Hold(e.moveClip, Mathf.Min(4, (int)(Done * 5f)));
                        if (Done > .4f && Beat(.24f)) { Spark(-.6f, 3.1f); GameFeel.Shake(.1f, .12f); }
                        break;
                }
            }
            void Spark(float x, float y) => FxClip.Play("eel-spark", OnBody(x, y), e.body.SortingOrder + 3, width: Random.Range(.8f, 1.4f), angle: Random.Range(-60f, 60f), flip: Random.value < .5f, share: true);
            void Raise(float k, float dt)
            {
                e.anim.Hold(Clip(ripped ? "bare-punch" : "attack"), ripped ? 1 + Mathf.Min(2, (int)(k * 3f)) : 1);
                if (!e.target) return;
                float gap = Mathf.Abs(e.target.X - e.body.x); if (gap > 2.3f) e.body.x = ClampX(e.body.x + e.facing * Mathf.Min((ripped ? 11f : 6f) * dt, gap - 2.3f));
            }

            // -------------------------------------------------------------- doing it
            internal override void Strike(int dmg)
            {
                e.timer = 30f;
                switch (e.bossMove.id)
                {
                    case "fists": Punch(dmg); break;
                    case "leap": Fly(e.body.x, e.body.depth, 0f); break;
                    case "chest":
                        e.timer = .5f; e.ShowTele(new AttackFootprint(e.body.x, e.body.depth, ChestHalf, ChestDeep, SpriteFactory.Kind.ThreatEllipse), TeleOrange); e.HitMarkedArea(dmg, true); e.HideTele();
                        GameAudio.Action(GameAudio.Cue.GroundSlam, e.body.x, .75f); GameAudio.Action(GameAudio.Cue.MandrillCall, e.body.x, .8f); GameFeel.Quake(e.body.x, .4f, .35f); GameFeel.Blur(.1f);
                        for (int i = 0; i < 7; i++) { float a = i * .9f + Random.Range(-.25f, .25f), r = Random.Range(.55f, .95f); Puff(e.body.x + Mathf.Cos(a) * ChestHalf * r, e.body.depth + Mathf.Sin(a) * ChestDeep * r, Mathf.Cos(a) < 0f); }
                        for (int i = crates.Count - 1; i >= 0; i--) if (Mathf.Abs(crates[i].x - e.body.x) < ChestHalf && Mathf.Abs(crates[i].depth - e.body.depth) < ChestDeep) Smash(crates[i], false);
                        break;
                    case "call":
                        e.timer = .5f; for (int i = crates.Count - 1; i >= 0; i--) if (crates[i].opens) Smash(crates[i], false);
                        break;
                    case "climb": case "peak":
                        To(Up.Climb); stayFor = e.bossMove.id == "peak" ? PeakSeconds : ForceStay ?? Random.Range(3f, 6.5f); callAt = .3f; nextFall = .35f; called = 0;
                        if (e.bossMove.id == "peak") Shade(new Color(.24f, .03f, .02f, .3f), PeakSeconds + 1.6f);
                        break;
                    case "rip":
                        for (int i = 0; i < 4; i++) Spark(Random.Range(-1f, .4f), Random.Range(2.4f, 3.5f));
                        GameAudio.Action(GameAudio.Cue.Hose, e.body.x); GameFeel.Quake(e.body.x, .3f, .3f); GameFeel.Blur(.1f); e.timer = .55f; break;
                }
            }
            void To(Up next) { up = next; upClock = 0f; }
            float swing; int called;
            void Punch(int dmg)
            {
                swing = 0f; e.hitHeroes.Clear(); e.hitSummons.Clear(); e.ShowTele(Fist, TeleRed); e.HitMarkedArea(dmg, true, fist: Blows + 1 >= wants); e.HideTele(); Blows++;
                GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, (Blows % 2 == 1 ? .75f : .88f) + Random.Range(-.04f, .04f)); GameFeel.Shake(.18f, .14f);
            }
            internal override bool StrikeTick(float dt, int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "fists":
                        swing += dt; const float Through = .2f; float Again = ripped ? .34f : .44f;
                        if (swing < Through) { e.anim.Hold(Clip(ripped ? "bare-punch" : "attack"), ripped ? 4 + Mathf.Min(2, (int)(swing / .07f)) : 2 + Mathf.Min(1, (int)(swing / .1f))); return false; }
                        if (Blows >= wants) { Recover(Rest); return true; }
                        if (swing - dt < Through && e.target) Turn(e.target.X - e.body.x, 0f);
                        if (e.target) e.body.depth = Mathf.MoveTowards(e.body.depth, e.target.Depth, 1.6f * dt);
                        Raise((swing - Through) / Again, dt); e.ShowTele(Fist, TeleRed);
                        if (swing >= Through + Again) Punch(dmg);
                        return false;
                    case "chest": e.anim.Hold(e.moveClip, ripped ? 4 + Mathf.Min(2, (int)(clock / .16f)) : 6 + (int)(clock / .16f) % 2); if (ripped) e.anim.Hold(Clip("bare-chest"), 4 + Mathf.Min(2, (int)(clock / .16f))); return false;
                    case "call": e.anim.Hold(e.moveClip, 5 + (int)(clock / .13f) % 3); return false;
                    case "rip":
                        e.anim.Hold(e.moveClip, clock < .14f ? 5 : 6 + Mathf.Min(2, (int)((clock - .14f) / .12f)));
                        if (clock < .5f) return false;
                        ripped = true; Go(); Fall("numb", 6, 8, .5f, NumbSeconds, .45f, true, .22f); return true;
                    case "leap": if (!Flying(dt, dmg)) return false; Recover(Rest); return true;
                    default: return HighTick(dt, dmg);
                }
            }

            // -------------------------------------------------------------- up there
            bool HighTick(float dt, int dmg)
            {
                upClock += dt;
                var t = e.target; if (!t) { up = Up.No; e.body.height = 0f; Recover(Rest); return true; }
                bool peak = e.bossMove.id == "peak";
                switch (up)
                {
                    case Up.Climb:
                        {
                            const float Whole = .75f; float k = Mathf.Clamp01(upClock / Whole);
                            e.body.height = Perch * k; Hold(Clip("climb"), (int)(upClock / .085f) % 8);
                            if ((int)(upClock / .34f) != (int)((upClock - dt) / .34f)) GameAudio.Action(GameAudio.Cue.Cable, e.body.x);
                            if (k < 1f) break;
                            To(Up.Stay); float other = t.X >= e.body.x ? 1f : -1f; Hang(1, ClampX(t.X + other * 6.5f)); break;
                        }
                    case Up.Stay:
                        {
                            // along the rail, never right over the hero
                            float side = e.body.x < t.X ? -1f : 1f, want = ClampX(t.X + side * 5.6f); e.facing = -side;
                            if (Mathf.Abs(e.body.x - want) > 1.2f) e.body.x = Mathf.MoveTowards(e.body.x, want, 3.4f * dt);
                            var c1 = cable[1 - held]; c1.x = Mathf.MoveTowards(c1.x, ClampX(t.X - side * 5.6f), 3.4f * dt);
                            bool points = upClock - lastCall < .7f; Hold(Clip("perch"), points ? 3 + (int)(upClock / .12f) % 4 : (int)(upClock / .16f) % 2 == 0 ? 7 : 8);
                            if (peak)
                            {
                                if (upClock >= nextFall) { nextFall = upClock + .42f; called++; lastCall = upClock; Rain(); }
                            }
                            else if (upClock >= callAt && upClock < stayFor - 1.2f) { callAt = upClock + Random.Range(1.1f, 1.7f); lastCall = upClock; Send(called++ % 2 == 0); }
                            if (upClock < stayFor) break;
                            lastCall = -9f; hopTo = ForceSide ?? (Random.value < .5f ? -1 : 1);
                            cable[hopTo == (int)side ? held : 1 - held].sway = 9f; GameAudio.Action(GameAudio.Cue.Cable, t.X + hopTo * 6f, 1.2f);
                            fromX = e.body.x; To(hopTo == (int)side ? Up.Back : Up.Hop); Side = hopTo; break;
                        }
                    case Up.Hop:
                        {   // over to the other cable, past the hero's head
                            float k = Mathf.Clamp01(upClock / .5f), x1 = ClampX(t.X + hopTo * 5.6f); cable[held].held = false;
                            e.facing = Mathf.Sign(x1 - fromX); e.body.x = Mathf.Lerp(fromX, x1, k); e.body.height = Perch + 1.2f * 4f * k * (1f - k) * .6f; e.anim.Hold(Clip("attack-leap"), k < .5f ? 6 : 7);
                            if (k < 1f) break;
                            cable[held].sway = 6f; held = 1 - held; e.facing = -hopTo; e.body.height = Perch; To(Up.Back); GameAudio.Action(GameAudio.Cue.Cable, e.body.x); break;
                        }
                    case Up.Back:
                        {   // back on it, and through: where it will come down shows
                            const float Whole = .8f; float k = upClock / Whole; int f = Mathf.Min(5, (int)(k * 6f)); e.facing = -hopTo;
                            Hold(Clip("swing"), f, SwayAt(f));
                            if (k < .7f) Aim(t.X, t.Depth);
                            Show(Mark, TeleRed, k * .65f);
                            if (k < 1f) break;
                            Fly(e.body.x, e.body.depth, e.body.height); To(Up.Fly); break;
                        }
                    case Up.Fly:
                        if (!Flying(dt, dmg)) break;
                        up = Up.No; Recover(Rest); return true;
                }
                return false;
            }
            static float SwayAt(int f) => MandrillKit.Sway[f];
            float lastCall = -9f;
            void Rain()
            {
                var t = e.target; float x = t.X + (called % 3 == 0 ? 0f : Random.Range(-4.5f, 4.5f)), d = called % 3 == 0 ? t.Depth : Random.Range(DepthBody.MinDepth + .3f, DepthBody.MaxDepth - .3f);
                if (called % 3 == 1) { int l = LampBy(x); FallHere(lamps[l].x, d, Random.Range(0, 3), .95f); return; }
                Drops(ClampX(x), ClampD(d), 1.2f, .52f, .95f, e.attackDamage, "idol-rock-" + "abc"[called % 3], "", "stone-break", GameAudio.Cue.BossLand, 1.25f);
            }

            void Fly(float x, float depth, float height) { fromX = x; fromD = depth; fromH = height; flown = 0f; landed = false; e.facing = Mathf.Sign(toX - x + .001f * e.facing); GameAudio.Action(GameAudio.Cue.Jump, x, .7f); }
            bool Flying(float dt, int dmg)
            {
                const float Flight = .52f; flown += dt; float k = Mathf.Clamp01(flown / Flight);
                e.body.x = Mathf.Lerp(fromX, toX, k); e.body.depth = Mathf.Lerp(fromD, toD, k);
                e.body.height = fromH > 0f ? fromH * (1f - k * k) : 4f * 2.1f * k * (1f - k);
                if (up == Up.Fly && k < .34f) { int f = 6 + Mathf.Min(2, (int)(k / .12f)); Hold(Clip("swing"), f, SwayAt(f)); }
                else { if (cable[held].held) { cable[held].held = false; cable[held].sway = 11f; } e.anim.Hold(Clip("attack-leap"), k < .3f ? 5 : k < .9f ? 6 + (int)(k * 9f) % 2 : 8); }
                Show(Mark, TeleRed, .65f + .35f * k);
                if (k < 1f) return false;
                e.body.height = 0f;
                if (!landed)
                {
                    landed = true; e.hitHeroes.Clear(); e.hitSummons.Clear(); e.ShowTele(Mark, TeleRed); e.HitMarkedArea(dmg, true); e.HideTele();
                    GameAudio.Action(GameAudio.Cue.GroundSlam, e.body.x, .9f); GameFeel.Quake(e.body.x, .3f, .22f); Dust(3);
                }
                return true;
            }

            // -------------------------------------------------------------- without its lines
            void Go()
            {   // the look it keeps from now on
                var bare = Clip("bare-idle"); if (!bare) return;
                e.idle = bare; e.move = Clip("bare-move"); e.attack = Clip("bare-punch"); e.hurt = bare; e.death = Clip("bare-death"); e.weak = bare;
                foreach (var l in lamps) l.red = 0f; orders.Clear();
            }
            protected override void Landed() { base.Landed(); Dust(3); }
            protected override void Lying(float lying, float dt) { if ((int)(lying / .55f) != (int)((lying - dt) / .55f) && lying < NumbSeconds - .6f) { Spark(Random.Range(-1.4f, .6f), Random.Range(.7f, 1.5f)); GameAudio.Action(GameAudio.Cue.StatusShock, e.body.x, .8f); } }
            protected override void Risen() => e.StartBoss(Move("chest"), 1.1f);

            internal override void RecoverPose(float done)
            {
                switch (e.bossMove.id)
                {
                    case "climb": case "peak": case "leap": e.anim.Hold(done < .35f ? Clip("attack-leap") : e.idle, done < .35f ? 8 : (int)(done * 9f) % 9); break;
                    case "fists": e.anim.Hold(Clip(ripped ? "bare-punch" : "attack"), ripped ? 7 + Mathf.Min(1, (int)(done * 2f)) : 4 + Mathf.Min(4, (int)(done * 5f))); break;
                    case "chest": e.anim.Hold(Clip(ripped ? "bare-chest" : "chest"), done < .4f ? 7 : 8); break;
                    default: e.anim.Hold(e.moveClip, 8); break;
                }
            }
            internal override void EndMove()
            {
                up = Up.No; e.body.height = 0f; cable[0].held = cable[1].held = false;
                foreach (var c in crates) c.opens = false;
            }
            internal override void End()
            {
                orders.Clear();
                foreach (var c in crates) { c.part.Gone(); Drop(ref c.sr); } crates.Clear();
                foreach (var l in lamps) Drop(ref l.sr); lamps.Clear();
                foreach (var c in cable) Drop(ref c.sr);
            }
        }
    }
}
