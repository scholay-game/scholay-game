using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 白昼 (首领画像 第 2 章 酒馆, 主创 12-21): a yak among the stew pots.
    /// - 掀汤 (soup): trots to a pot, hooks it with its horns and tosses the stew; puddles lie for SoupSeconds, scald and slow.
    ///   Below FlipAllAt it throws up everything there is. A pot rocks back onto its legs after a while.
    /// - 牦牛冲撞 (charge): paws the ground, for no telling how long, and runs its line; through a puddle it is wider by the splash.
    ///   Three in ten it stops short and stamps instead: a snort, just before, tells.
    /// - 踏地 (stomp). 喝汤 (drink): head in a pot, a little health back; a chance.
    /// - 横冲直撞 (rampage), once at RampageAt: to the wall, off it, back; nothing hurts it. The last time its horns stay in the wall for
    ///   StuckSeconds: the one big opening. It tears loose with the bricks.
    public partial class Enemy
    {
        internal sealed class BaizhouKit : BossKit
        {
            internal const float SoupSeconds = 8f, RampageAt = .5f, FlipAllAt = .25f, StuckSeconds = 2.5f, StopShort = .3f, PotBack = 7f, DrinkSeconds = 2.4f;
            internal const int Runs = 5;
            const float ArtPixel = .0212f, Speed = 13f, Wild = 17f, Horns = 2.35f;

            internal bool Raging => Doing("rampage") && e.State is EnemyState.Windup or EnemyState.Strike;
            internal bool Stuck => Fallen;
            internal int Puddles => soups.Count;
            internal int PotsFull { get { int n = 0; foreach (var p in pots) if (p.full) n++; return n; } }
            internal int RunsDone { get; private set; }
            internal bool Splashing { get; private set; }               // the run it is in goes through stew now
            /// For checks: the next charge runs through (false) or stops short (true).
            internal bool? ForceStop;
            internal void Raged() { raged = true; }
            internal float PotX(int i) => pots[i].x;
            internal bool Wet(float x, float depth) { foreach (var s in soups) if (s.Has(x, depth)) return true; return false; }

            sealed class Pot { internal SpriteRenderer sr; internal float x, depth, t, steam; internal bool full = true, flip; }
            readonly List<Pot> pots = new(); Pot at;
            sealed class Soup
            {
                internal SpriteRenderer sr; internal float x, depth, size, t, steam; internal int shape; internal bool flip;
                internal float Half => 1.2f * size;
                internal float Deep => sr ? sr.sprite.rect.height / 50f * size * .5f / DepthBody.ScreenPerDepth(depth) : .7f;
                /// Where it is drawn, it scalds.
                internal bool Has(float x, float depth)
                {
                    if (t > SoupSeconds - .4f) return false;
                    float u = (x - this.x) / Half * (flip ? -1f : 1f), v = (depth - this.depth) / Deep;
                    if (Mathf.Abs(u) >= 1f || Mathf.Abs(v) >= 1f) return false;
                    Shapes(); if (shapes == null) return u * u + v * v < .8f;
                    int n = shapes.n; return shapes.shapes[shape][(int)((.5f - v * .5f) * n) * n + (int)((u * .5f + .5f) * n)] == '1';
                }
            }
            readonly List<Soup> soups = new();
            [System.Serializable] class ShapeFile { public int n; public string[] shapes; }
            static ShapeFile shapes;
            static void Shapes() { if (shapes == null) { var t = Resources.Load<TextAsset>("SoupShape"); if (t) shapes = JsonUtility.FromJson<ShapeFile>(t.text); } }
            readonly Dictionary<PlayerController, float> scald = new(); readonly HashSet<PlayerController> wading = new(); readonly object wade = new();
            sealed class Hole { internal SpriteRenderer sr; internal float t; }
            readonly List<Hole> holes = new(); SpriteRenderer hole;

            bool raged, stops, turned, tossed; float paw, ran, endX, dustAt, nextGulp, wallX; int run;
            readonly HashSet<Soup> through = new(); readonly HashSet<PlayerController> hit = new(); readonly HashSet<Summon> hitS = new();

            LayeredClip Clip(string id) => e.assetsRef.Clip("baizhou-" + id);
            Vector3 Art(float x, float y) => OnBody((x - 128f) * ArtPixel, (248f - y) * ArtPixel);
            Vector3 Nose => Art(228f, 190f);

            internal override bool Untouchable => Raging;
            internal override float Wait => raged ? .7f : 1f;
            internal override float Rest => e.bossMove.id switch { "soup" => raged ? .35f : .6f, "charge" => .9f, "stomp" => .9f, "drink" => .5f, "free" => .8f, _ => .7f };
            internal override bool Unseen(BossMove m) => m.id != "stomp";
            internal override bool Rage()
            {   // steam off its coat
                for (int i = 0; i < 5; i++) FxBurst.Play("steam-puff", OnBody(Random.Range(-1.6f, 1.6f), Random.Range(1.6f, 2.9f)), e.body.SortingOrder + 2, left: i % 2 == 0, share: true);
                return false;
            }

            // -------------------------------------------------------------- pots and puddles
            internal override void Tick(float dt)
            {
                if (pots.Count == 0) for (int i = 0; i < 2; i++) pots.Add(new Pot { x = ClampX(Mathf.Clamp(e.body.x, e.minX + 8f, e.maxX - 8f) + (i == 0 ? -5.6f : 6.3f)), depth = DepthBody.MaxDepth - (i == 0 ? .5f : .9f), flip = i == 1, steam = i });
                foreach (var p in pots) TickPot(p, dt);
                for (int i = soups.Count - 1; i >= 0; i--) if (!TickSoup(soups[i], dt)) { Drop(ref soups[i].sr); soups.RemoveAt(i); }
                for (int i = holes.Count - 1; i >= 0; i--) { holes[i].t -= dt; var c = holes[i].sr.color; c.a = Mathf.Clamp01(holes[i].t); holes[i].sr.color = c; if (holes[i].t <= 0f) { Drop(ref holes[i].sr); holes.RemoveAt(i); } }
                Scald(dt);
            }
            void TickPot(Pot p, float dt)
            {
                if (!p.sr) p.sr = e.Piece("Baizhou's pot", "bz-pot", 0);
                var data = FxClip.Get("bz-pot"); int f = 0;
                if (!p.full)
                {   // over it goes, lies there, and rocks back
                    p.t += dt;
                    f = p.t < .55f ? Mathf.Min(8, 2 + (int)(p.t / .08f)) : p.t < PotBack ? 8 : Mathf.Max(0, 8 - (int)((p.t - PotBack) / .09f));
                    if (p.t > PotBack && p.t - dt <= PotBack) GameAudio.Action(GameAudio.Cue.Pot, p.x, .8f);
                    if (p.t > PotBack + .8f) { p.full = true; p.steam = .4f; }
                }
                else if ((p.steam -= dt) <= 0f) { p.steam = Random.Range(.7f, 1.3f); FxBurst.Play("steam-puff", Floor(p.x + Random.Range(-.3f, .3f), p.depth, 1.55f), DepthBody.Order(p.depth) + 1, left: Random.value < .5f, share: true); }
                if (data != null) p.sr.sprite = data.frames[f];
                float k = DepthBody.Scale(p.depth) * 1.15f;
                p.sr.transform.position = Floor(p.x, p.depth); p.sr.transform.localScale = new Vector3(p.flip ? -k : k, k, 1f);
                p.sr.sortingOrder = DepthBody.Order(p.depth);
            }
            internal void Pour(float x, float depth, float size, float after = 0f)
            {
                soups.Add(new Soup { x = ClampX(x), depth = Mathf.Clamp(depth, .5f, DepthBody.MaxDepth - .4f), size = size, shape = Random.Range(0, 3), flip = Random.value < .5f, t = -after, steam = Random.Range(.2f, 1f) });
            }
            bool TickSoup(Soup s, float dt)
            {
                s.t += dt;
                if (s.t < 0f) return true;
                if (s.t >= SoupSeconds) return false;
                if (!s.sr) { s.sr = e.Piece("Baizhou's soup", "bz-soup", s.shape); s.sr.sortingOrder = 3; }
                float k = s.size * Mathf.SmoothStep(.3f, 1f, Mathf.Clamp01(s.t / .18f));
                s.sr.transform.position = Floor(s.x, s.depth); s.sr.transform.localScale = new Vector3(s.flip ? -k : k, k, 1f);
                var c = Color.white; float left = SoupSeconds - s.t; c.a = Mathf.Clamp01(left / .7f); s.sr.color = c;
                if ((s.steam -= dt) <= 0f && left > 1f) { s.steam = Random.Range(1f, 2.1f); FxBurst.Play("steam-puff", Floor(s.x + Random.Range(-.6f, .6f) * s.size, s.depth, .15f), DepthBody.Order(s.depth) + 1, left: Random.value < .5f, share: true); }
                return true;
            }
            void Scald(float dt)
            {
                if (!e.level) return;
                foreach (var h in e.level.Heroes)
                {
                    if (!h) continue;
                    bool inIt = h.IsAlive && !h.Gripped && h.Body.height < .2f && e.hp > 0 && Wet(h.X, h.Depth);
                    if (inIt && wading.Add(h)) h.Stats.Add(new[] { StatMod.Pct(Stat.MoveSpeed, -.35f) }, wade);
                    if (!inIt && wading.Remove(h)) h.Stats.RemoveSource(wade);
                    scald.TryGetValue(h, out float wait); wait -= dt;
                    if (inIt && wait <= 0f) { wait = .6f; h.Status.Apply(StatusDef.Burn, 1, e); GameAudio.Action(GameAudio.Cue.Soup, h.X, 1.4f); }
                    scald[h] = wait;
                }
            }
            /// Stew through the air from the pot onto a place.
            void Fling(Vector3 from, float x, float depth, float size, float flight, int dmg)
            {
                x = ClampX(x); depth = Mathf.Clamp(depth, .5f, DepthBody.MaxDepth - .4f);
                EnemyLob.Throw(e.transform.parent, from, Floor(x, depth, .1f), flight, 1.6f, DepthBody.Order(depth) + 6, "bz-glob", .95f * size);
                var c = Hazard.Circle(e, x, depth, 1.2f * size, .7f * size, flight, dmg, false, TeleOrange);
                c.Blast = "bz-splash"; c.BlastLift = 0f; c.LandCue = GameAudio.Cue.Soup; c.Liquid = true;
                Pour(x, depth, size, flight);
            }

            // -------------------------------------------------------------- choosing
            internal override void Phases(float dt)
            {
                if (Fallen || !Free) return;
                if (!raged && Low(RampageAt)) { raged = true; e.BeginBossMove(Move("rampage")); }
            }
            bool Behind()
            {   // the hero keeps a puddle between them
                var h = e.target; if (!h) return false;
                foreach (var s in soups) if (Mathf.Abs(s.depth - h.Depth) < 1f && (s.x - e.body.x) * (h.X - s.x) > 0f) return true;
                return false;
            }
            Pot Nearest(float x) { Pot best = null; foreach (var p in pots) if (p.full && (best == null || Mathf.Abs(p.x - x) < Mathf.Abs(best.x - x))) best = p; return best; }
            internal override bool May(BossMove m, float adx) => m.id switch
            {
                "soup" => Near(out var h) && Nearest(h.X) != null && Mathf.Abs(Nearest(h.X).x - e.body.x) < 14f,
                "drink" => e.hp < e.maxHp * .85f && Nearest(e.body.x) != null && Mathf.Abs(Nearest(e.body.x).x - e.body.x) < 8f,
                "charge" => e.target && Mathf.Abs(e.target.Depth - e.body.depth) < 2.6f,
                _ => true
            };
            internal override float Weight(BossMove m, float adx) => m.id switch { "soup" => Behind() ? 3f : soups.Count == 0 ? 2f : .7f, "charge" => Behind() ? .6f : 1.3f, "drink" => .6f, _ => 1f };
            internal override bool Drift(float dt) => Near(out _) && Keep(3.4f, 7f, .8f, dt);

            // -------------------------------------------------------------- winding up
            internal override void Start(BossMove m, float windup, int dmg)
            {
                float tx = e.target ? e.target.X : e.body.x + e.facing * 4f, td = e.target ? e.target.Depth : e.body.depth;
                Turn(tx - e.body.x, 0f);
                tossed = false; hit.Clear(); hitS.Clear(); through.Clear(); Splashing = false;
                switch (m.id)
                {
                    case "soup":
                        at = Nearest(tx); e.BeginWindupSound(GameAudio.Cue.WindupHeavy, .8f);
                        if (at != null) Turn(tx - at.x, 0f);
                        break;
                    case "drink": at = Nearest(e.body.x); nextGulp = 0f; break;
                    case "charge":
                        paw = e.timer = e.windupTotal = Random.Range(.6f, 1.4f); stops = ForceStop ?? Random.value < StopShort; dustAt = .1f;
                        e.BeginWindup(GameAudio.Cue.WindupCharge, true);
                        break;
                    case "stomp":
                        e.ShowTele(new AttackFootprint(e.body.x, e.body.depth, m.radius, m.depthHalf, SpriteFactory.Kind.ThreatEllipse), TeleOrange);
                        e.BeginWindup(GameAudio.Cue.WindupHeavy, true);
                        break;
                    case "rampage":
                        run = 0; RunsDone = 0; dustAt = .1f; wallX = (e.target ? e.target.X : e.body.x) < (e.minX + e.maxX) * .5f ? -1f : 1f;   // the wall on the hero's side: it comes past on the way there and back
                        e.BeginWindup(GameAudio.Cue.BossEnrage, true); Shade(new Color(.2f, .06f, .03f, .3f), windup + 6f);
                        break;
                    case "free": GameAudio.Action(GameAudio.Cue.Snort, e.body.x, .8f); e.BeginWindup(null, true); break;
                }
            }
            internal override void Windup(float dt)
            {
                switch (e.bossMove.id)
                {
                    case "soup": case "drink":
                    {
                        if (at == null) { e.anim.Hold(e.idle, 0); break; }
                        // its nose to the pot first
                        float side = e.bossMove.id == "soup" ? e.facing : Mathf.Sign(at.x - e.body.x == 0f ? e.facing : at.x - e.body.x), k = e.visualScale * DepthBody.Scale(at.depth);
                        float x = ClampX(at.x - side * (e.bossMove.id == "soup" ? 2.25f : 2.05f) * k), d = Mathf.Max(0f, at.depth - .12f);
                        if (!tossed && (Mathf.Abs(x - e.body.x) > .1f || Mathf.Abs(d - e.body.depth) > .06f) && clock < 3.2f)
                        {
                            e.timer = e.windupTotal; bool run = Mathf.Abs(x - e.body.x) > 1.5f;
                            if (Mathf.Abs(x - e.body.x) > .1f) e.facing = Mathf.Sign(x - e.body.x);
                            e.body.x = Mathf.MoveTowards(e.body.x, x, (run ? 8.5f : 5f) * dt); e.body.depth = Mathf.MoveTowards(e.body.depth, d, 3.4f * dt);
                            if (run) e.anim.Hold(Clip("gallop"), (int)(clock / .075f) % 6); else e.anim.Hold(e.move, (int)(clock / .08f) % e.move.FrameCount);
                            break;
                        }
                        if (!tossed) { tossed = true; e.facing = side; }
                        if (e.bossMove.id == "soup")
                        {
                            e.anim.Hold(e.moveClip, 1 + Mathf.Min(3, (int)(Done * 4f)));
                            if (Done > .35f && Done - dt / e.windupTotal <= .35f) { GameAudio.Action(GameAudio.Cue.Pot, at.x, 1.1f); }
                        }
                        else e.anim.Hold(e.moveClip, 1);
                        break;
                    }
                    case "charge": Paw(dt); break;
                    case "rampage": Paw(dt); if ((int)(clock / .22f) != (int)((clock - dt) / .22f)) Rage(); break;
                    case "stomp": e.anim.Hold(e.moveClip, Mathf.Min(5, 1 + (int)(Done * 4.6f))); e.markedArea.Draw(e.tele, e.warningColor, Done); break;
                    case "free": e.anim.Hold(e.moveClip, Mathf.Min(3, (int)(Done * 4f))); break;
                }
            }
            void Paw(float dt)
            {
                // it lines up while it paws
                if (e.target && Done < .7f) { e.body.depth = Mathf.MoveTowards(e.body.depth, e.target.Depth, 2.2f * dt); Turn(e.bossMove.id == "rampage" ? wallX : e.target.X - e.body.x, 0f); }
                int f = (int)(clock / .1f) % 5; e.anim.Hold(e.attack, f);
                if (f == 4 && clock > dustAt)
                {
                    dustAt = clock + .3f; GameAudio.Action(GameAudio.Cue.Hoof, e.body.x);
                    FxBurst.Play("boss-dust", Art(205f, 246f), e.body.SortingOrder + 1, left: e.facing > 0f, share: true, tint: new Color(.52f, .43f, .34f));
                }
            }
            void Snort()
            {
                GameAudio.Action(GameAudio.Cue.Snort, e.body.x);
                for (int i = 0; i < 2; i++) FxBurst.Play("nose-steam", Nose + new Vector3(0f, i * .12f, 0f), e.body.SortingOrder + 3, left: e.facing < 0f, share: true);
            }

            // -------------------------------------------------------------- doing it
            internal override void Strike(int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "soup":
                    {
                        e.timer = .45f;
                        if (at == null) break;
                        bool all = Low(FlipAllAt);
                        GameAudio.Action(GameAudio.Cue.Pot, at.x); GameFeel.Quake(e.body.x, .2f, .16f);
                        at.full = false; at.t = 0f; at.flip = e.facing < 0f;
                        var from = Floor(at.x, at.depth, 1.5f); var h = e.target;
                        int n = all ? 7 : raged ? 4 : 3;
                        for (int i = 0; i < n; i++)
                        {   // a fan ahead of it, one of them at the hero
                            float far = 3f + i * (all ? 1.35f : 1.7f) + Random.Range(-.4f, .4f), x = at.x + e.facing * far, d = at.depth - 1f - Random.Range(0f, 3.6f);
                            if (i == 0 && h && (h.X - at.x) * e.facing > 0f && Mathf.Abs(h.X - at.x) < 11f) { x = h.X; d = h.Depth; }
                            Fling(from, x, d, Random.Range(.95f, 1.25f), .5f + Mathf.Abs(x - at.x) * .045f + i * .03f, dmg);
                        }
                        break;
                    }
                    case "drink": e.timer = DrinkSeconds; break;
                    case "charge": Off(e.body.x + e.facing * 12f, dmg); break;
                    case "rampage": e.timer = 30f; NextRun(); break;
                    case "stomp":
                        e.timer = .3f; e.HitMarkedArea(dmg, true); Stamp();
                        break;
                    case "free":
                        e.timer = .3f; Wrench(dmg);
                        break;
                }
            }
            void Stamp()
            {
                GameAudio.Action(GameAudio.Cue.GroundSlam, e.body.x, .8f); GameFeel.Quake(e.body.x, .36f, .28f); GameFeel.Blur(.08f);
                var foot = Art(200f, 247f); FxBurst.Play("stone-break", foot, e.body.SortingOrder + 3, left: e.facing < 0f, share: true);
                for (int i = 0; i < 4; i++) { float s = i % 2 == 0 ? 1f : -1f; FxBurst.Play("boss-dust", Floor(e.body.x + s * (1.1f + .5f * i), ClampD(e.body.depth + (i - 1.5f) * .3f)), e.body.SortingOrder + (i < 2 ? 2 : -1), left: s < 0f, share: true, tint: new Color(.52f, .43f, .34f)); }
            }
            void Off(float to, int dmg)
            {
                endX = Mathf.Clamp(to, e.minX + 1f, e.maxX - 1f); ran = 0f; e.timer = Mathf.Abs(endX - e.body.x) / Speed + .02f; turned = false; dustAt = 0f;
                GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .7f);
            }
            /// One step of a run; what it goes through splashes, as wide again.
            void Gallop(float speed, float dt, int dmg)
            {
                float was = e.body.x; e.body.x = Mathf.MoveTowards(was, endX, speed * dt); ran += Mathf.Abs(e.body.x - was);
                e.anim.Hold(Clip("gallop"), (int)(ran / .95f) % 6);
                Splashing = false;
                foreach (var s in soups)
                {
                    if (s.t < 0f || s.t > SoupSeconds - .5f || Mathf.Abs(s.depth - e.body.depth) > s.Deep + .3f || Mathf.Abs(s.x - e.body.x) > s.Half + 1.1f) continue;
                    Splashing = true;
                    if (!through.Add(s)) continue;
                    GameAudio.Action(GameAudio.Cue.Soup, s.x, .85f); GameFeel.Shake(.1f, .1f);
                    FxClip.Play("bz-splash", Floor(s.x - e.facing * .3f, Mathf.Max(0f, s.depth - .7f)), DepthBody.Order(Mathf.Max(0f, s.depth - .7f)) + 2, width: 3f, flip: e.facing < 0f, share: true);
                    FxClip.Play("bz-splash", Floor(s.x + e.facing * .7f, ClampD(s.depth + .8f)), DepthBody.Order(ClampD(s.depth + .8f)) - 1, width: 2.2f, flip: e.facing > 0f, share: true);
                }
                float half = Splashing ? 1.35f : .6f;
                e.StrikeArea(new AttackFootprint(e.body.x + e.facing * .8f, e.body.depth, 2f, half, SpriteFactory.Kind.ThreatArrow, e.facing), dmg, true, e.facing, hit, hitS);
                if ((dustAt -= dt) > 0f) return;
                dustAt = .13f; GameAudio.Action(GameAudio.Cue.Hoof, e.body.x, 1.1f);
                FxBurst.Play("boss-dust", Floor(e.body.x - e.facing * 1.4f, e.body.depth), e.body.SortingOrder - 1, left: e.facing > 0f, share: true, tint: new Color(.52f, .43f, .34f));
            }
            internal override bool StrikeTick(float dt, int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "soup": e.anim.Hold(e.moveClip, clock < .09f ? 6 : 7); break;
                    case "stomp": e.anim.Hold(e.moveClip, clock < .12f ? 6 : 7); break;
                    case "free": e.anim.Hold(e.moveClip, 4); break;
                    case "drink":
                        e.anim.Hold(e.moveClip, 2 + (int)(clock / .16f) % 3);
                        if (clock >= nextGulp) { nextGulp = clock + .6f; GameAudio.Action(GameAudio.Cue.Slurp, e.body.x); e.Heal(Mathf.RoundToInt(e.maxHp * .006f)); }
                        break;
                    case "charge":
                        Gallop(Speed, dt, dmg);
                        if (stops && !turned && ran > 1.6f) { turned = true; Snort(); }   // the snort, then it digs its hooves in
                        if (stops && ran > 4.2f)
                        {
                            stops = false; e.HideTele(); GameAudio.Action(GameAudio.Cue.Hoof, e.body.x, .7f);
                            slide = 5.5f; e.StartBoss(Move("stomp"), .62f);
                            return true;
                        }
                        if (Mathf.Abs(e.body.x - endX) > .02f) { e.timer = 1f; break; }
                        Recover(Rest);
                        return true;
                    case "rampage": return RampageTick(dt, dmg);
                }
                return false;
            }
            float slide;
            internal override void RecoverPose(float done)
            {
                switch (e.bossMove.id)
                {
                    case "charge": e.anim.Hold(Clip("skid"), Mathf.Min(8, 2 + (int)(done * 7f))); e.body.x = ClampX(e.body.x + e.facing * 4f * Mathf.Max(0f, .35f - done) * Time.deltaTime * 3f); break;
                    case "drink": e.anim.Hold(e.moveClip, 5); break;
                    case "free": e.anim.Hold(e.moveClip, done < .5f ? 5 : 6); break;
                    case "rampage": e.anim.Hold(Clip("skid"), 8); break;
                    default: base.RecoverPose(done); break;
                }
            }
            internal override void Seat()
            {   // still sliding as it rears up
                if (slide <= 0f) return;
                if (!Doing("stomp") || e.State != EnemyState.Windup) { slide = 0f; return; }
                e.body.x = ClampX(e.body.x + e.facing * slide * Time.deltaTime); slide -= 14f * Time.deltaTime;
                e.ShowTele(new AttackFootprint(e.body.x, e.body.depth, e.bossMove.radius, e.bossMove.depthHalf, SpriteFactory.Kind.ThreatEllipse), TeleOrange);
            }

            // -------------------------------------------------------------- 横冲直撞
            float Wall => wallX > 0f ? RoomSpace.MaxX - Horns * e.visualScale * .9f - .8f : RoomSpace.MinX + Horns * e.visualScale * .9f + .8f;
            float pause;
            void NextRun()
            {
                bool toWall = run % 2 == 0; run++;
                hit.Clear(); hitS.Clear(); through.Clear(); ran = 0f; dustAt = 0f; pause = 0f;
                endX = Wall;
                if (!toWall)
                {   // past the hero, and round again
                    float over = e.target ? Mathf.Abs(Wall - e.target.X) + 3.2f : 12f;
                    endX = Mathf.Clamp(Wall - wallX * Mathf.Clamp(over, 9f, 18f), e.minX + 2f, e.maxX - 2f);
                }
                e.facing = Mathf.Sign(endX - e.body.x);
                if (e.target) lineD = ClampD(e.target.Depth);
                if (run == Runs) lineD = DepthBody.MaxDepth - .25f;   // the last one goes into the wall at the back
                GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .7f);
            }
            float lineD;
            bool RampageTick(float dt, int dmg)
            {
                e.timer = 1f;
                if (pause > 0f)
                {   // off the wall, or its hooves dug in, and round again on another line
                    pause -= dt; e.anim.Hold(Clip("skid"), pause > .14f ? 3 : 4);
                    e.body.x = ClampX(e.body.x + (run % 2 == 1 ? -wallX * 3f : e.facing * 4f * pause / .26f) * dt);
                    if (e.target && run < Runs - 1) e.body.depth = Mathf.MoveTowards(e.body.depth, ClampD(e.target.Depth), 5f * dt);
                    if (pause <= 0f) NextRun();
                    return false;
                }
                float was = ran;
                e.body.depth = Mathf.MoveTowards(e.body.depth, lineD, (run == Runs ? 5f : 1.4f) * dt);
                Gallop(Wild, dt, dmg);
                if ((int)(ran / 5.5f) != (int)(was / 5.5f) && soups.Count < 9) Pour(e.body.x - e.facing * 2f, e.body.depth + Random.Range(-.7f, .7f), Random.Range(.75f, 1f));   // the stew in its coat
                if (Mathf.Abs(e.body.x - endX) > .02f) return false;
                RunsDone = run; pause = .26f;
                if (run % 2 == 0) return false;
                GameAudio.Action(GameAudio.Cue.WallBreak, e.body.x, run < Runs ? 1.2f : .9f); GameFeel.Quake(e.body.x, run < Runs ? .3f : .5f, .3f); GameFeel.Blur(.08f);
                var horns = Art(236f, 150f); FxBurst.Play("brick-fly", horns, e.body.SortingOrder + 3, left: wallX > 0f, share: true);
                if (run < Runs) return false;
                Jam();
                return true;
            }
            void Jam()
            {
                hole = e.Piece("Baizhou's wall", "bz-wall", 0);
                var p = Art(240f, 144f); hole.transform.position = p; float k = 1.25f * e.visualScale * DepthBody.Scale(e.body.depth); hole.transform.localScale = new Vector3(e.facing * k, k, 1f); hole.sortingOrder = e.body.SortingOrder - 1;
                Fall("stuck", 1, 6, .1f, StuckSeconds, .12f, true, .12f);
            }
            protected override void Landed() { }
            protected override void Lying(float lying, float dt)
            {   // it tugs; dust runs down the wall, more and more
                if ((int)(lying / .42f) == (int)((lying - dt) / .42f)) return;
                GameAudio.Action(GameAudio.Cue.Hoof, e.body.x, .8f);
                if (hole) FxBurst.Play("boss-dust", hole.transform.position + new Vector3(Random.Range(-.6f, .2f) * e.facing, Random.Range(-.5f, .3f), 0f), e.body.SortingOrder + 1, left: e.facing > 0f, share: true, tint: new Color(.55f, .49f, .42f));
                if (lying > StuckSeconds - 1f) GameFeel.Shake(.1f, .12f);
            }
            protected override void Risen() => e.StartBoss(Move("free"), .5f);
            void Wrench(int dmg)
            {
                GameAudio.Action(GameAudio.Cue.WallBreak, e.body.x); GameFeel.Quake(e.body.x, .45f, .35f);
                var from = Art(232f, 120f);
                if (hole) { var d = FxClip.Get("bz-wall"); if (d != null) hole.sprite = d.frames[1]; holes.Add(new Hole { sr = hole, t = 9f }); hole = null; }
                FxBurst.Play("brick-fly", from, e.body.SortingOrder + 4, left: e.facing > 0f, share: true); FxBurst.Play("brick-fly", from, e.body.SortingOrder + 4, left: e.facing > 0f, share: true);
                // bricks over its shoulder, on whoever stayed near
                var h = e.target;
                for (int i = 0; i < 4; i++)
                {
                    float x = i == 0 && h && Mathf.Abs(h.X - e.body.x) < 7f ? h.X : e.body.x - e.facing * (1.2f + i * 1.5f), d = i == 0 && h ? h.Depth : ClampD(e.body.depth + Random.Range(-1.8f, 1.8f)), flight = .5f + i * .07f;
                    EnemyLob.Throw(e.transform.parent, from, Floor(ClampX(x), d, .1f), flight, 1.5f, DepthBody.Order(d) + 6, i % 2 == 0 ? "bz-brick-a" : "bz-brick-b", .8f);
                    var c = Hazard.On(e, new AttackFootprint(ClampX(x), d, 1.05f, .5f, SpriteFactory.Kind.ThreatPlaster), flight, dmg, new Color(Random.value, 1f, 1f), 0f, true); c.Blast = "land-dust"; c.BlastLift = 0f; c.LandCue = GameAudio.Cue.CrateSmash;
                }
            }

            internal override void EndMove() { slide = 0f; Splashing = false; if (hole && !Fallen) { holes.Add(new Hole { sr = hole, t = 3f }); hole = null; } }
            internal override void End()
            {
                foreach (var h in wading) if (h) h.Stats.RemoveSource(wade); wading.Clear();
                foreach (var p in pots) Drop(ref p.sr); pots.Clear();
                foreach (var s in soups) Drop(ref s.sr); soups.Clear();
                foreach (var h in holes) Drop(ref h.sr); holes.Clear(); Drop(ref hole);
            }
        }
    }
}
