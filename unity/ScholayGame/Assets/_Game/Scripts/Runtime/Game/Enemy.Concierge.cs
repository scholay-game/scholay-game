using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 讲解员机甲 (首领画像 第 7 节, 主创 12-21). It throws two holograms of itself and all three act together.
    /// - Which one is real: only it has a shadow, its screen is a beat behind the others and now and then jumps. A struck hologram
    ///   breaks up and lets go of one small beam as it does.
    /// - 投影分身 (project): its screen goes white, two pools of light on the floor; then the three stand there in no known order.
    /// - 讲解光束 (beam): the eyes become a gun-sight, one after another. An arm up: the beam goes away from the viewer, one line
    ///   back; arms in: towards the viewer.
    /// - 导览冲刺 (dash): points, then runs along its line. 长臂擒拿 (grab): only with the fangs, only when somebody keeps hitting it
    ///   up close: the claw drawn back, open; it holds for a second and throws. Every key pressed in it is a struggle.
    /// - 全景导览 (panorama), once, as the face changes: colour bars, the lights out, the three in the room's corners sweep it in turn.
    /// - Once, with the fangs: enough blows break its screen (CrackShare). It hangs for DownSeconds, a loading bar on the screen; as it
    ///   comes back its arms swing once all round, and it projects again.
    public partial class Enemy
    {
        internal sealed class ConciergeKit : BossKit
        {
            internal const float CrackShare = .2f, DownSeconds = 3f, HoldSeconds = 1f, Stagger = .45f, Sweep = .75f, BeamDeep = .55f, PanoramaBeat = 1.2f;
            internal const int PanoramaBeats = 5, StrugglesToFree = 6;
            const float ArtPixel = .02f, DashSpeed = 14f, DashFar = 11f;
            const int Sight = 0, Bars = 1, Snow = 2, CrackSmall = 3, CrackBig = 4, White = 5;

            enum Do { None, Beam, Dash }

            /// One of the three: a hologram, or (real) the boss itself.
            sealed class Shape
            {
                internal bool real;
                internal float x, depth, facing, slotX, slotD, slotAt, nextX, nextD, age, glitch, jump, step;
                internal SpriteRenderer sr, face; internal BossPart part;
                internal LayeredClip clip; internal int frame, screen = -1; internal float screenFor;
                internal Do act; internal float clock, wait, wind, ran, runTo; internal int way; internal bool begun, fired;
                internal readonly HashSet<PlayerController> heroes = new(); internal readonly HashSet<Summon> summons = new();
            }
            /// A beam: from a screen (or a place in the air) to a row of the floor, the row moving from d0 to d1.
            sealed class Ray { internal Shape from; internal Vector3 eye; internal float x0, x1, d0, d1, t, delay, seconds; internal SpriteRenderer strip, fan; internal bool sounded; internal float dust; internal int dmg; internal bool strikes; internal readonly HashSet<PlayerController> heroes = new(); internal readonly HashSet<Summon> summons = new(); }

            readonly Shape self = new() { real = true };
            readonly List<Shape> shapes = new();   // the holograms
            readonly List<Ray> rays = new();
            readonly List<SpriteRenderer> pools = new();
            readonly List<Vector2> spots = new();
            static Dictionary<string, FaceRow> faces;
            SpriteRenderer crack, boot;
            float cracked, snowAt = 2f, projectIn = 1.5f; bool broken, breakDue, projectDue, panoramaDue, panoramaDone;
            PlayerController held; float holdClock; bool throwing;
            // the panorama
            int sweepNo, corner0; readonly int[] cornerOf = new int[3]; readonly List<int> order = new();
            readonly HashSet<PlayerController> swept = new(); readonly HashSet<Summon> sweptSummons = new(); Ray sweepRay;

            // ---- for checks
            internal int Copies => shapes.Count;
            internal Enemy CopyTarget(int i) => shapes[i].part.Target;
            internal Vector2 CopyAt(int i) => new(shapes[i].x, shapes[i].depth);
            internal bool Fanged => e.Look == e.clipPrefix;
            internal bool Touring => Doing("panorama");
            internal bool Broken => broken;
            internal bool Crashed => Fallen;
            internal float Cracked => cracked;
            internal PlayerController Holding => held;
            internal int? ForceWay;
            internal int BeamsOut => rays.Count;
            internal int BeamsLit { get { int n = 0; foreach (var r in rays) if (r.t >= r.delay) n++; return n; } }
            internal bool SweepAt(out float depth, out float inSeconds) { depth = 0f; inSeconds = 0f; if (sweepRay == null) return false; depth = RowOf(sweepRay); inSeconds = Mathf.Max(0f, sweepRay.delay - sweepRay.t); return true; }

            /// What a player reads off it that lies in no Hazard (the test bot does): the lines the three are about to run or are running,
            /// and the light of the tour, which crosses the whole floor: from when it lies there to when it reaches `depth`.
            internal void Lines(float x, float depth, float seen, System.Action<AttackFootprint, float> tell)
            {
                void Dash(Shape s)
                {
                    float t = s.clock - s.wait; if (s.act != Do.Dash || t < seen) return;
                    float row = t < s.wind * .75f ? s.slotD : s.depth, far = s.fired ? s.runTo : s.x + s.facing * DashFar, front = s.facing * 1.65f;
                    tell(new AttackFootprint((s.x + far + front) * .5f, row, Mathf.Abs(far + front - s.x) * .5f, .6f, SpriteFactory.Kind.ThreatBox),
                        Mathf.Max(0f, s.wind - t) + Mathf.Max(0f, (x - s.x - front) * s.facing) / DashSpeed);
                }
                Dash(self); foreach (var s in shapes) Dash(s);
                if (!Touring || sweepRay == null || sweepRay.t < seen) return;
                float way = Mathf.Sign(sweepRay.d1 - sweepRay.d0), speed = Mathf.Abs(sweepRay.d1 - sweepRay.d0) / sweepRay.seconds;
                float ahead = (depth - RowOf(sweepRay)) * way;
                if (ahead < -BeamDeep || sweepRay.t > sweepRay.delay + sweepRay.seconds) return;   // it has gone over
                tell(new AttackFootprint((e.minX + e.maxX) * .5f, DepthBody.MaxDepth * .5f, e.maxX - e.minX, DepthBody.MaxDepth, SpriteFactory.Kind.ThreatBox),
                    Mathf.Max(0f, sweepRay.delay - sweepRay.t) + Mathf.Max(0f, ahead - BeamDeep) / speed);
            }

            internal override bool Untouchable => Touring;
            internal override float Wait => Fanged ? .85f : 1.5f;   // polite and slow, until it is not
            internal override float Rest => .7f;
            /// Its picture bursts: bits of a jammed screen fly off it and the holograms.
            internal override bool Rage()
            {
                Screen(self, Snow, .5f);
                void Off(Shape s, int n) { for (int i = 0; i < n; i++) FxBurst.Play("screen-shards", Eye(s) + new Vector3(Random.Range(-.3f, .3f), Random.Range(-.9f, .3f), 0f), DepthBody.Order(s.depth) + 6, left: i % 2 == 1, share: true); }
                Take(); Off(self, 3); foreach (var s in shapes) { Screen(s, Snow, .4f); Off(s, 1); }
                GameAudio.Action(GameAudio.Cue.HoloBreak, e.body.x, .8f);
                return true;
            }
            internal override bool HeadBehind(Rect at) { foreach (var s in shapes) if (s.sr && LayeredCharacterView.HeadOf(s.sr, out var h) && h.Overlaps(at)) return true; return false; }

            // -------------------------------------------------------------- where its screen is in each picture (scripts: 出讲解员动作表.py)
            [System.Serializable] class FaceRow { public string id; public float r; public int[] at; }
            [System.Serializable] class FaceFile { public FaceRow[] clips; }
            static bool FaceOf(LayeredClip clip, int frame, out Vector2 at)
            {
                if (faces == null)
                {
                    faces = new(); var text = Resources.Load<TextAsset>("ConciergeFace");
                    if (text) foreach (var r in JsonUtility.FromJson<FaceFile>(text.text).clips) faces[r.id] = r;
                }
                at = default;
                if (!clip || !faces.TryGetValue(clip.id, out var row)) return false;
                int k = Mathf.Clamp(frame, 0, row.at.Length / 2 - 1) * 2;
                at = Art(row.at[k], row.at[k + 1], clip.id.StartsWith("concierge-calm"));
                return true;
            }
            static Vector2 Art(float x, float y, bool calm = false) => new((x - 128f) * ArtPixel, ((calm ? 248f : 252f) - y) * ArtPixel);
            Vector3 On(Shape s, Vector2 at)
            {
                float k = e.visualScale * DepthBody.Scale(s.depth);
                return new Vector3(s.x + s.facing * at.x * k, DepthBody.ScreenY(s.depth) + at.y * k, 0f);
            }
            Vector3 Eye(Shape s) => On(s, FaceOf(s.clip, s.frame, out var at) ? at : Fanged ? Art(157f, 60f) : Art(135f, 29f, true));
            LayeredClip Clip(string id) => e.assetsRef.Clip(e.Look + "-" + id) ?? e.assetsRef.Clip(e.clipPrefix + "-" + id);

            // -------------------------------------------------------------- the three
            void Show(Shape s, LayeredClip clip, int frame)
            {
                if (!clip) return;
                s.clip = clip; s.frame = Mathf.Clamp(frame, 0, clip.FrameCount - 1);
                if (s.real) e.anim.Hold(clip, s.frame);
            }
            void Screen(Shape s, int picture, float seconds) { s.screen = picture; s.screenFor = seconds; }

            Shape Make(float x, float depth)
            {
                var s = new Shape { x = x, depth = depth, facing = Toward(x), clip = e.idle, step = Random.value * 3f };
                s.sr = new GameObject("Concierge's hologram").AddComponent<SpriteRenderer>();
                s.sr.transform.SetParent(e.transform.parent, false);
                if (ActorLighting.SharedMaterial) s.sr.sharedMaterial = ActorLighting.SharedMaterial;
                s.sr.sprite = e.idle.body[0]; s.sr.color = Color.clear;
                LanVisual.Track(s.sr);
                s.part = new BossPart(e, x, depth, e.halfWidth, e.bodyHeight, "全息分身", (_, _) => { if (Touring || !shapes.Contains(s)) return false; Shatter(s, true); return true; });
                shapes.Add(s);
                return s;
            }
            float Toward(float x) => e.target ? (e.target.X >= x ? 1f : -1f) : e.facing;

            /// It breaks up; struck, it lets go of one small beam.
            void Shatter(Shape s, bool beam)
            {
                var size = 256f * ArtPixel * e.visualScale * DepthBody.Scale(s.depth);
                FxClip.Play(Fanged ? "con-shatter-fang" : "con-shatter-calm", Floor(s.x, s.depth), DepthBody.Order(s.depth) + 2, width: size, flip: s.facing < 0f, share: true);
                GameAudio.Action(GameAudio.Cue.HoloBreak, s.x, Random.Range(.92f, 1.08f));
                if (beam)
                {
                    float dir = Toward(s.x), x0 = ClampX(s.x + dir * .6f), x1 = ClampX(s.x + dir * 6.5f);
                    Fire(null, Eye(s), x0, x1, s.depth, s.depth, .5f, .3f, e.attackDamage, true);
                }
                Remove(s);
            }
            void Remove(Shape s) { Drop(ref s.sr); Drop(ref s.face); s.part.Gone(); shapes.Remove(s); }

            // ---- room for each: next to one another at least a body apart, and none on another's line
            float Gap => Mathf.Max(2.4f, Wide * 1.08f);
            float Wide
            {
                get
                {
                    var pic = e.idle.body[0];
                    if (wideOf != pic) { float a = 9f, b = -9f; foreach (var v in pic.vertices) { a = Mathf.Min(a, v.x); b = Mathf.Max(b, v.x); } wideOf = pic; wide = b - a; }
                    return wide * e.visualScale;
                }
            }
            Sprite wideOf; float wide;
            float MinX => e.minX + 1.2f; float MaxX => e.maxX - 1.2f;

            /// Places for n of them round the hero, from left to right. `stay`: one of them is where the boss stands.
            void Places(List<Vector2> into, int n, bool stay = false)
            {
                float tx = e.target ? e.target.X : e.body.x, near = Fanged ? 2.6f : 4.8f; var lanes = new List<int>();
                for (int tries = 0; ; tries++)
                {
                    into.Clear();
                    int left = n == 1 ? Random.Range(0, 2) : Random.Range(tries < 20 ? 1 : 0, tries < 20 ? n : n + 1); bool fits = true;
                    lanes.Clear(); for (int i = 0; i < 3; i++) lanes.Insert(Random.Range(0, i + 1), i);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = tx + side * (near + Random.Range(0f, 1.8f));
                        for (int i = 0; i < (side < 0 ? left : n - left); i++, x += side * (Gap + Random.Range(0f, 1.2f)))
                        {
                            if (x < MinX || x > MaxX) fits = false;
                            into.Add(new Vector2(Mathf.Clamp(x, MinX, MaxX), ClampD(LaneCentre(lanes[into.Count % 3]) + Random.Range(-.3f, .3f))));
                        }
                    }
                    if (stay)
                    {
                        int at = 0; for (int i = 1; i < n; i++) if (Mathf.Abs(into[i].x - e.body.x) < Mathf.Abs(into[at].x - e.body.x)) at = i;
                        into[at] = new Vector2(e.body.x, e.body.depth); (into[0], into[at]) = (into[at], into[0]);
                        for (int i = 1; i < n; i++) if (Mathf.Abs(into[i].y - e.body.depth) < .8f) fits = false;
                    }
                    for (int i = 0; i < n; i++) for (int k = 0; k < i; k++) if (Mathf.Abs(into[i].x - into[k].x) < Gap * .98f) fits = false;
                    if (fits) return;
                    if (tries < 60) continue;
                    // no such place round a hero in a corner: side by side from the boss on, towards where there is room
                    float dir = e.body.x < (e.minX + e.maxX) * .5f ? 1f : -1f, x0 = stay ? e.body.x : dir > 0f ? MinX : MaxX;
                    for (int i = 0; i < n; i++) into[i] = new Vector2(Mathf.Clamp(x0 + dir * Gap * i, MinX, MaxX), i == 0 && stay ? e.body.depth : ClampD(LaneCentre((lanes[i] + 3) % 3)));
                    return;
                }
            }

            /// All of them go to new places together, keeping their order from left to right, so that none walks through another.
            void Slots()
            {
                slotsIn = Random.Range(3f, 5f); walkers.Clear();
                if (self.act == Do.None) walkers.Add(self); foreach (var s in shapes) if (s.act == Do.None) walkers.Add(s);
                Places(spots, walkers.Count); spots.Sort((a, b) => a.x.CompareTo(b.x)); walkers.Sort((a, b) => a.x.CompareTo(b.x));
                for (int i = 0; i < walkers.Count; i++) { var s = walkers[i]; s.nextX = spots[i].x; s.nextD = spots[i].y; s.slotAt = Random.Range(0f, 1f); }
            }
            readonly List<Shape> walkers = new(); float slotsIn; bool placed;

            /// No nearer to another than a body: who walks there waits, who stands too near gives way.
            float Room(Shape s, float to)
            {
                float push = 0f;
                void From(Shape o)
                {
                    if (o == s || o.act != Do.None) return;
                    float dx = s.x - o.x, now = Mathf.Abs(dx), side = now > .01f ? Mathf.Sign(dx) : s.real ? 1f : -1f;
                    if (now < Gap - .05f) push += side; else if (Mathf.Abs(to - o.x) < Gap || Mathf.Sign(to - o.x) != side) to = o.x + side * Gap;
                }
                From(self); foreach (var o in shapes) From(o);
                return push == 0f ? to : s.x + Mathf.Sign(push) * 3f;
            }

            /// Its own unhurried way about: every few seconds somewhere else at its distance.
            bool Walk(Shape s, float dt)
            {
                var t = e.target; if (!t) return false;
                if (!placed) { placed = true; Settle(self); slotsIn = 0f; }
                if (s.real && (slotsIn -= dt) <= 0f) Slots();
                if (s.slotAt > 0f && (s.slotAt -= dt) <= 0f) { s.slotX = s.nextX; s.slotD = s.nextD; }
                float v = e.Stats.Get(Stat.MoveSpeed) * (Fanged ? 1.15f : .8f), to = Mathf.Clamp(Room(s, s.slotX), MinX, MaxX);
                bool go = Mathf.Abs(to - s.x) > .15f || Mathf.Abs(s.slotD - s.depth) > .1f;
                s.x = Mathf.MoveTowards(s.x, to, v * dt); s.depth = Mathf.MoveTowards(s.depth, s.slotD, v * .45f * dt);
                s.facing = Toward(s.x);
                s.step += dt;
                var clip = go ? e.move : e.idle;
                Show(s, clip, clip ? clip.FrameAt(Mathf.Repeat(s.step, clip.FrameStart(clip.FrameCount))) : 0);
                return go;
            }
            internal override void Turn(float dx, float dt) { }
            internal override bool Drift(float dt) { Take(); Walk(self, dt); Give(); return true; }
            void Take() { self.x = e.body.x; self.depth = e.body.depth; self.facing = e.facing; }
            void Give() { e.body.x = self.x; e.body.depth = self.depth; e.facing = self.facing; }

            // -------------------------------------------------------------- all the time
            internal override void Tick(float dt)
            {
                for (int i = pools.Count - 1; i >= 0; i--) if (!pools[i]) pools.RemoveAt(i);
                if (e.State == EnemyState.Transform) { Clear(); return; }
                float lit = dt; if (AiPaused && e.State == EnemyState.Chase) dt = 0f;   // a beam already let go of runs on
                bool still = e.Held || e.Frozen;
                foreach (var s in shapes)
                {
                    s.age += dt;
                    if (still || Touring) continue;
                    if (s.act == Do.None) Walk(s, dt); else Act(s, dt, e.attackDamage + 4);
                }
                for (int i = rays.Count - 1; i >= 0; i--) if (!TickRay(rays[i], still && rays[i].from != null ? 0f : lit)) { DropRay(rays[i]); rays.RemoveAt(i); }
                TickHold(dt);
                if (shapes.Count > 0 && (snowAt -= dt) <= 0f) { snowAt = Random.Range(1.8f, 3.4f); Screen(self, Snow, .13f); }   // only the real one's screen jumps
            }

            internal override void Phases(float dt)
            {
                if (Fanged && !panoramaDone) { panoramaDone = panoramaDue = true; }
                if (Fallen) return;
                if (breakDue && held == null && !Touring) { breakDue = false; Crash(); return; }
                if (!Free) return;
                if (panoramaDue) { panoramaDue = false; e.BeginBossMove(Move("panorama")); return; }
                if (projectDue) { projectDue = false; e.BeginBossMove(Move("project")); }
            }

            // -------------------------------------------------------------- being hit
            internal override void Hurt(in HitInfo info)
            {
                if (!Fanged || broken || Fallen || info.damage <= 0) return;
                float was = cracked; cracked += info.damage / (e.maxHp * CrackShare);
                if (was < .34f && cracked >= .34f || was < .7f && cracked >= .7f) { GameAudio.Action(GameAudio.Cue.HoloBreak, e.body.x, 1.35f); Screen(self, Snow, .16f); }
                if (cracked >= 1f) { broken = breakDue = true; }
            }

            /// Its screen gives: blue, and it hangs where it stands. What it was projecting goes out with it.
            void Crash()
            {
                Clear();
                GameAudio.Action(GameAudio.Cue.ScreenDown, e.body.x);
                Fall("blue", 5, 8, .5f, DownSeconds, 1.1f, back: false, beat: .24f);
            }
            protected override void Landed()
            {
                GameAudio.Action(GameAudio.Cue.Land, e.body.x, .7f);
                FxClip.Play("land-dust", e.body.GroundPoint, e.body.SortingOrder + 1, width: 1.6f * e.visualScale, share: true);
                boot = e.Piece("Concierge's loading bar", "con-boot", 0);
            }
            protected override void Lying(float lying, float dt)
            {
                var clip = FxClip.Get("con-boot");
                if (!boot || clip == null) return;
                boot.sprite = clip.frames[Mathf.Clamp((int)(Mathf.Pow(lying / DownSeconds, 1.3f) * 7f), 0, clip.frames.Length - 1)];   // it stalls, then runs
                Pin(boot, OnBody((122f - 128f) * ArtPixel, (252f - 101f) * ArtPixel), e.body.depth, e.facing, e.body.SortingOrder + 3);
            }
            /// Up again: both arms once all round, then it projects anew.
            protected override void Rising()
            {
                Drop(ref boot);
                GameAudio.Action(GameAudio.Cue.ScreenUp, e.body.x);
                var c = Hazard.Circle(e, e.body.x, e.body.depth, 3.9f, 1.7f, .5f, e.attackDamage + 6, true, TeleRed);
                c.Blast = "wind-sweep"; c.BlastLift = .3f; c.LandCue = GameAudio.Cue.SwingHeavy;
            }
            protected override void Risen() { projectDue = true; e.attackCd = .3f; }

            // -------------------------------------------------------------- choosing
            internal override bool May(BossMove m, float adx) => m.id switch
            {
                "project" => shapes.Count < 2,
                "grab" => Fanged && e.Greedy(adx),
                _ => true
            };
            internal override float Weight(BossMove m, float adx) => m.id switch
            {
                "project" => shapes.Count == 0 ? 4f : .7f,
                "grab" => 6f,
                "dash" => Fanged ? 2f : .8f,
                "beam" => Fanged ? 1f : 1.6f,
                _ => 1f
            };

            // -------------------------------------------------------------- winding up
            internal override void Start(BossMove m, float windup, int dmg)
            {
                Take(); throwing = false;
                switch (m.id)
                {
                    case "beam": case "dash":
                    {   // one after another, nobody knows in which order
                        var turn = new List<Shape> { self }; foreach (var s in shapes) if (s.act == Do.None) turn.Add(s);
                        for (int i = turn.Count - 1; i > 0; i--) { int k = Random.Range(0, i + 1); (turn[i], turn[k]) = (turn[k], turn[i]); }
                        if (m.id == "dash" && Fanged && turn.Remove(self)) turn.Add(self);   // the copies push past it
                        int line = 0; int? way = ForceWay; ForceWay = null;
                        for (int i = 0; i < turn.Count; i++)
                        {
                            var s = turn[i];
                            s.act = m.id == "beam" ? Do.Beam : Do.Dash; s.clock = 0f; s.wait = i * Stagger; s.wind = windup; s.begun = s.fired = false; s.ran = 0f; s.heroes.Clear(); s.summons.Clear();
                            s.way = way ?? (Random.value < .5f ? 1 : -1);
                            if (s.depth + s.way * 2f > DepthBody.MaxDepth || s.depth + s.way * 2f < DepthBody.MinDepth) s.way = -s.way;
                            float td = e.target ? e.target.Depth : s.depth;
                            s.slotD = ClampD(s.real ? td : td + (line++ == 0 ? 1.7f : -1.7f));
                        }
                        e.timer = e.windupTotal = self.wait + windup;
                        break;
                    }
                    case "project":
                        e.facing = self.facing = Toward(e.body.x);
                        Screen(self, White, windup);
                        Places(spots, 3, stay: true);   // it stays one of the three places itself
                        for (int i = 1; i < 3; i++) Pool(spots[i], windup + .25f);
                        e.BeginWindupSound(GameAudio.Cue.HoloBeam, .8f);
                        break;
                    case "grab":
                        e.facing = self.facing = Toward(e.body.x);
                        e.BeginWindup(GameAudio.Cue.WindupHook, true, .8f);
                        break;
                    case "panorama":
                        EndActs();
                        Screen(self, Bars, .2f);
                        Shade(new Color(.01f, .02f, .035f, .8f), windup + PanoramaBeats * PanoramaBeat + .6f);
                        e.BeginWindupSound(GameAudio.Cue.HoloBeam, .6f);
                        break;
                }
            }

            /// A pool of light where one of them is going to stand (it does nothing).
            void Pool(Vector2 at, float seconds)
            {
                FxClip.Play("con-spot", Floor(at.x, at.y), DepthBody.Order(DepthBody.MaxDepth) - 10, width: 3f * e.visualScale * DepthBody.Scale(at.y), loop: true, duration: seconds, fade: .2f, share: true);
            }

            internal override void Windup(float dt)
            {
                float done = Done;
                switch (e.bossMove.id)
                {
                    case "beam": case "dash": Take(); Act(self, dt, e.attackDamage + e.bossMove.bonus); Give(); break;
                    case "project":
                        Show(self, Clip("attack-beam"), 1 + (int)(done * 3.9f));
                        self.screen = (int)(clock / .09f) % 3 == 2 ? Snow : White;
                        break;
                    case "grab":
                        if (Near(out var hero) && done < .7f) e.body.depth = Mathf.MoveTowards(e.body.depth, hero.Depth, 2.4f * dt);
                        Take(); Show(self, Clip("grab"), 1 + (int)(done * 3.9f));
                        break;
                    case "panorama":
                        Show(self, e.idle, (int)(clock / .12f) % 9); Screen(self, Bars, .2f);
                        foreach (var s in shapes) { Screen(s, Bars, .2f); Show(s, e.idle, (int)(clock / .12f + s.step * 7f) % 9); }
                        break;
                }
            }

            // -------------------------------------------------------------- striking
            internal override void Strike(int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "beam": e.timer = 9f; break;   // Act says when it is over
                    case "dash": e.timer = 9f; break;
                    case "project":
                    {
                        while (shapes.Count > 0) Remove(shapes[0]);
                        for (int i = 2; i > 0; i--) { int k = Random.Range(0, i + 1); (spots[i], spots[k]) = (spots[k], spots[i]); }
                        e.body.x = spots[0].x; e.body.depth = spots[0].y; e.facing = Toward(e.body.x); Take(); Settle(self);
                        for (int i = 1; i < 3; i++) Settle(Make(spots[i].x, spots[i].y));
                        self.glitch = .3f; foreach (var s in shapes) s.glitch = .3f;
                        Screen(self, -1, 0f); snowAt = Random.Range(1.2f, 2.4f);
                        GameAudio.Action(GameAudio.Cue.HoloBreak, e.body.x, .7f);
                        e.timer = .35f;
                        break;
                    }
                    case "grab":
                        e.timer = .3f;
                        GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .85f);
                        break;
                    case "panorama":
                        while (shapes.Count < 2) Make(e.body.x, e.body.depth);
                        order.Clear(); for (int i = 0; i < PanoramaBeats; i++) order.Add(i % 3);
                        corner0 = Random.Range(0, 4);
                        for (int i = 0; i < 3; i++) { cornerOf[i] = (corner0 + i) % 4; ToCorner(i); }
                        sweepNo = -1; sweepRay = null;
                        e.timer = PanoramaBeats * PanoramaBeat + .4f;
                        break;
                }
            }
            void Settle(Shape s) { s.slotX = s.x; s.slotD = s.depth; s.slotAt = 0f; slotsIn = Random.Range(1f, 2f); }

            internal override bool StrikeTick(float dt, int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "beam": case "dash":
                        Take(); Act(self, dt, dmg); Give();
                        if (self.act != Do.None) return false;
                        Recover(e.bossMove.id == "dash" ? .8f : .5f);
                        return true;
                    case "project":
                        Take(); Show(self, e.idle, (int)(clock / .12f) % 9);
                        return false;
                    case "grab": return GrabTick(dt, dmg);
                    case "panorama": PanoramaTick(dt, dmg); return false;
                }
                return false;
            }
            internal override void RecoverPose(float done)
            {
                Take();
                switch (e.bossMove.id)
                {
                    case "grab": Show(self, Clip(throwing ? "throw" : "grab"), 8); break;
                    default: Show(self, e.idle, (int)(done * 7.9f)); break;
                }
            }

            // ---- a beam or a dash of one of them
            void Act(Shape s, float dt, int dmg)
            {
                s.clock += dt;
                float t = s.clock - s.wait;
                if (t < 0f) { Show(s, e.idle, (int)(s.clock / .12f) % 9); return; }
                if (!s.begun)
                {
                    s.begun = true; s.facing = Toward(s.x);
                    if (s.act == Do.Beam) Aim(s, dmg); else { GameAudio.Action(GameAudio.Cue.WindupDash, s.x, Fanged ? .8f : 1.1f); }
                }
                if (s.act == Do.Beam)
                {
                    bool up = s.way > 0; float w = Mathf.Clamp01(t / s.wind);
                    if (s.screen < 0 && t > (s.real && shapes.Count > 0 ? .22f : 0f) && t < s.wind + Sweep) Screen(s, Sight, s.wind + Sweep - t);   // the real one is a beat late
                    if (t < s.wind) Show(s, Clip(up ? "attack" : "attack-beam"), up ? 1 + (int)(w * 2.9f) : 2 + (int)(w * 3.9f));
                    else Show(s, Clip("attack-beam"), t < s.wind + Sweep * .7f ? 6 : 7);
                    if (t >= s.wind + Sweep + .1f) Done1(s);
                    return;
                }
                var clip = Clip("dash"); int run = Fanged ? 5 : 4;
                if (t < s.wind)
                {
                    float w = t / s.wind;
                    if (w < .75f) { s.depth = Mathf.MoveTowards(s.depth, s.slotD, 3.4f * dt); if (!s.real) s.facing = Toward(s.x); }
                    Show(s, clip, 1 + (int)(w * (run - 1.01f)));
                    return;
                }
                if (!s.fired) { s.fired = true; s.runTo = StopAt(s); GameAudio.Action(GameAudio.Cue.SwingHeavy, s.x, 1.15f); }
                float was = s.x; s.x = Mathf.MoveTowards(s.x, s.runTo, DashSpeed * dt); s.ran += Mathf.Abs(s.x - was);
                Show(s, clip, run + (int)(s.ran / 1.05f) % (clip.FrameCount - run));
                if ((int)(s.ran / 2.2f) != (int)((s.ran - Mathf.Abs(s.x - was)) / 2.2f)) FxClip.Play("dash-dust", Floor(s.x, s.depth), DepthBody.Order(s.depth) - 1, width: 2.2f, flip: s.facing < 0f, share: true);
                e.StrikeArea(new AttackFootprint(s.x + s.facing * .5f, s.depth, 1.15f, .6f, SpriteFactory.Kind.ThreatArrow, s.facing), dmg, s.real, s.facing, s.heroes, s.summons);
                if (Mathf.Abs(s.x - s.runTo) < .02f) Done1(s);
            }
            /// Where its run ends: short of where another stands or is going to stop.
            float StopAt(Shape s)
            {
                float to = Mathf.Clamp(s.x + s.facing * DashFar, MinX, MaxX);
                for (int again = 0; again < 3; again++)
                {
                    void Short(Shape o) { if (o == s) return; float at = o.act == Do.Dash && o.fired ? o.runTo : o.x; if (Mathf.Abs(to - at) < Gap) to = at - s.facing * Gap; }
                    Short(self); foreach (var o in shapes) Short(o);
                }
                return (to - s.x) * s.facing > 2f ? to : Mathf.Clamp(s.x + s.facing * DashFar, MinX, MaxX);
            }
            void Done1(Shape s) { s.act = Do.None; Settle(s); if (s.screen == Sight) s.screen = -1; }

            void Aim(Shape s, int dmg)
            {
                GameAudio.Action(GameAudio.Cue.WindupShot, s.x, .8f);
                float x0 = ClampX(s.x + s.facing * 1.1f), x1 = s.facing > 0f ? e.maxX + .5f : e.minX - .5f;
                float to = ClampD(s.depth + s.way * 2f);
                Fire(s, default, x0, x1, s.depth, to, s.wind, Sweep, dmg, true);
            }

            // -------------------------------------------------------------- the beams
            static float RowOf(Ray r) => Mathf.Lerp(r.d0, r.d1, Mathf.Clamp01((r.t - r.delay) / r.seconds));

            /// A beam onto the floor from x0 to x1, its row moving from d0 to d1 in `seconds`, that long from now. Until
            /// then its light lies dim and flickering on the row it starts from, as deep as it will hit; the arm says which way it goes.
            /// (The panorama hits by itself: no `mark`.)
            Ray Fire(Shape from, Vector3 eye, float x0, float x1, float d0, float d1, float delay, float seconds, int dmg, bool mark)
            {
                var r = new Ray { from = from, eye = eye, x0 = x0, x1 = x1, d0 = d0, d1 = d1, delay = delay, seconds = seconds, dmg = dmg, strikes = mark };
                rays.Add(r);
                if (!mark) return r;
                int rows = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(d1 - d0) / 1.0f) + (Mathf.Abs(d1 - d0) > .1f ? 1 : 0));
                for (int i = 0; i < rows; i++)
                {
                    float k = rows == 1 ? 0f : i / (rows - 1f), stay = seconds / rows;
                    var h = Hazard.Line(e, (x0 + x1) * .5f, Mathf.Lerp(d0, d1, k), Mathf.Abs(x1 - x0) * .5f, BeamDeep, delay + k * (seconds - stay), dmg, false, TeleBlue, stay).Unseen();
                    if (from == null) h.Launched = true;
                    h.Quiet = true;   // what dodges reads the rows; the light itself strikes, where it is drawn
                }
                return r;
            }

            bool TickRay(Ray r, float dt)
            {
                r.t += dt;
                if (r.from != null && !r.from.real && !shapes.Contains(r.from)) return false;
                if (r.t >= r.delay + r.seconds) return false;
                bool on = r.t >= r.delay;
                if (on && !r.sounded) { r.sounded = true; GameAudio.Action(GameAudio.Cue.HoloBeam, r.x0, Random.Range(.95f, 1.1f)); }
                if (!r.strip)
                {
                    r.strip = WorldUtil.Rect(e.transform.parent, "Concierge's beam", Vector3.zero, Vector2.one, Color.clear, 0); LanVisual.Track(r.strip); FloorDecal.FadeOnEnd(r.strip);
                    r.fan = e.Piece("Concierge's light", "con-fan", 0);
                }
                float row = RowOf(r), left = Mathf.Clamp01((r.delay + r.seconds - r.t) / .08f), half = Mathf.Abs(r.x1 - r.x0) * .5f, dir = Mathf.Sign(r.x1 - r.x0);
                // on the floor: just what it hits
                FloorDecal.Place(r.strip, SpriteFactory.Kind.ThreatBeam, (r.x0 + r.x1) * .5f, row, half, BeamDeep * 1.1f, dir);
                r.strip.sortingOrder = DepthBody.Order(DepthBody.MaxDepth) - 8;
                float dim = Mathf.PerlinNoise(r.t * 9f, r.x0) < .38f ? .46f : .74f;
                r.strip.color = new Color(1f, 1f, 1f, on ? Mathf.Lerp(.6f, 1f, left) : dim * Mathf.Clamp01(r.t / .1f));
                // the shaft between the screen and the floor
                var eye = r.from != null ? Eye(r.from) : r.eye; float foot = DepthBody.ScreenY(row) - .1f;
                r.fan.sprite = FxClip.Get("con-fan").frames[(int)(r.t * (on ? 12f : 5f)) & 1];
                r.fan.transform.position = eye;
                r.fan.transform.localScale = new Vector3((r.x1 - eye.x) / 4f, Mathf.Max(.2f, eye.y - foot) / 4f, 1f);
                r.fan.sortingOrder = DepthBody.Order(row) + 4;
                r.fan.color = new Color(1f, 1f, 1f, on ? .95f * left : dim * .5f);
                if (!on) return true;
                if (r.strikes) e.StrikeArea(new AttackFootprint((r.x0 + r.x1) * .5f, row, half, BeamDeep, SpriteFactory.Kind.ThreatBox), r.dmg, false, 0f, r.heroes, r.summons);
                if ((r.dust -= dt) <= 0f)
                {   // motes in the light
                    r.dust = .13f; float x = Mathf.Lerp(r.x0, r.x1, Random.value * Random.value);
                    FxBurst.Play("beam-motes", Floor(x, ClampD(row + Random.Range(-.5f, .5f)), .15f), DepthBody.Order(row) + 5, left: Random.value < .5f, share: true);
                }
                return true;
            }
            void DropRay(Ray r) { Drop(ref r.strip); Drop(ref r.fan); if (sweepRay == r) sweepRay = null; }

            // -------------------------------------------------------------- 长臂擒拿
            bool GrabTick(float dt, int dmg)
            {
                Take();
                if (held)
                {
                    e.timer = 1f; holdClock += dt;
                    if (!throwing)
                    {
                        Show(self, Clip("grab"), 6 + (int)(holdClock / .16f) % 3);
                        float shake = held.Struggles > 0 ? Mathf.Sin(holdClock * 46f) * .06f : 0f;
                        Hang(Art(228f, 88f), shake);
                        if (held.Struggles >= StrugglesToFree) { LetGo(.6f); GameAudio.Action(GameAudio.Cue.ShieldBreak, e.body.x, 1.3f); Recover(1.2f); return true; }
                        if (holdClock >= HoldSeconds) { throwing = true; holdClock = 0f; GameAudio.Action(GameAudio.Cue.WindupHeavy, e.body.x, .9f); }
                        return false;
                    }
                    const float up = .42f; float k = holdClock / up;
                    Show(self, Clip("throw"), k < 1f ? 1 + (int)(k * 3.9f) : 5);
                    if (k < 1f) { float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k / .55f)); Hang(Vector2.Lerp(Art(228f, 88f), Art(52f, 34f), a) + Vector2.up * (Mathf.Sin(a * Mathf.PI) * .7f), 0f); return false; }
                    var hero = held;
                    Hang(Art(200f, 100f), 0f);
                    LetGo(0f);
                    hero.TakeHit(dmg, e.body.x - e.facing * 3f, true, e);
                    hero.TossUp(6f); hero.Fling(e.facing * 9f);
                    GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .7f); GameFeel.Quake(e.body.x, .22f, .18f);
                    Recover(1f);
                    return true;
                }
                // the claw shoots out
                Show(self, Clip("grab"), 5);
                e.body.x = ClampX(e.body.x + e.facing * 6f * Mathf.Clamp01(e.timer / .3f) * dt);
                if (clock < .2f && Reach(out var caught) && caught.Grip())
                {
                    held = caught; holdClock = 0f; throwing = false;
                    GameAudio.Action(GameAudio.Cue.ClawClamp, e.body.x); GameAudio.Action(GameAudio.Cue.HookBite, e.body.x, .8f);
                    return false;
                }
                if (e.timer > 0f) return false;
                Recover(1f);
                return true;
            }
            bool Reach(out PlayerController hero)
            {
                hero = null;
                bool In(PlayerController h) => LanWorld.Available(h) && !h.Invulnerable && !RhinoMachines.Aloft(h) && h.Body.height < AttackFootprint.ClearHeight && Mathf.Abs(h.Depth - e.body.depth) < .8f &&
                    (h.X - e.body.x) * e.facing is > -.4f and < 4.1f;
                if (e.level) { foreach (var h in e.level.Heroes) if (h && In(h)) { hero = h; return true; } return false; }
                if (e.target && In(e.target)) hero = e.target;
                return hero;
            }
            /// It hangs from the claw by the back (its back is about 1.15 above its feet).
            void Hang(Vector2 claw, float shake)
            {
                var p = OnBody(claw.x, claw.y); float ground = DepthBody.ScreenY(e.body.depth);
                held.GripAt(p.x + shake, Mathf.Max(DepthBody.MinDepth, e.body.depth - .05f), p.y - ground - 1.15f, -e.facing);
            }
            void TickHold(float dt)
            {
                if (held && (!held.IsAlive || !Doing("grab") || e.State != EnemyState.Strike)) LetGo(.4f);
            }
            void LetGo(float safe) { if (held) held.Ungrip(safe); held = null; holdClock = 0f; }

            // -------------------------------------------------------------- 全景导览
            Shape At(int i) => i == 0 ? self : shapes[i - 1];
            void ToCorner(int i)
            {
                int c = cornerOf[i]; bool left = c is 0 or 3, back = c < 2;
                var s = At(i); float inside = back && e.maxX - e.minX > Gap * 4f ? Gap : 0f; s.x = left ? MinX + inside : MaxX - inside; s.depth = back ? DepthBody.MaxDepth - .3f : DepthBody.MinDepth + .5f; s.facing = left ? 1f : -1f; s.glitch = .22f;
                if (i == 0) Give();
            }
            void PanoramaTick(float dt, int dmg)
            {
                for (int i = 0; i < 3; i++)
                {
                    var s = At(i); bool mine = sweepNo >= 0 && sweepNo < PanoramaBeats && order[sweepNo] == i;
                    Screen(s, Bars, .2f);
                    if (mine) Show(s, Clip("attack-beam"), 6); else Show(s, e.idle, (int)(clock / .12f + i * 3) % 9);
                }
                int beat = (int)(clock / PanoramaBeat);
                if (beat != sweepNo && beat < PanoramaBeats)
                {
                    if (sweepNo >= 0)
                    {   // the one that has swept goes to the corner nobody stands in
                        int gone = order[sweepNo], free = 6 - cornerOf[0] - cornerOf[1] - cornerOf[2];
                        cornerOf[gone] = free; ToCorner(gone);
                        GameAudio.Action(GameAudio.Cue.WindupBlink, At(gone).x, 1.2f);
                    }
                    sweepNo = beat; swept.Clear(); sweptSummons.Clear();
                    var s = At(order[beat]); bool back = s.depth > 3f;
                    sweepRay = Fire(s, default, s.facing > 0f ? e.minX - .5f : e.maxX + .5f, s.facing > 0f ? e.maxX + .5f : e.minX - .5f,
                        back ? DepthBody.MaxDepth : DepthBody.MinDepth, back ? DepthBody.MinDepth : DepthBody.MaxDepth, .42f, .72f, dmg, false);
                }
                if (sweepRay != null && sweepRay.t >= sweepRay.delay)
                    e.StrikeArea(new AttackFootprint((e.minX + e.maxX) * .5f, RowOf(sweepRay), (e.maxX - e.minX) * .5f + 1f, BeamDeep, SpriteFactory.Kind.ThreatBox), dmg, false, 0f, swept, sweptSummons);
            }

            // -------------------------------------------------------------- over
            void EndActs() { foreach (var s in shapes) { s.act = Do.None; s.screen = -1; } self.act = Do.None; self.screen = -1; }
            internal override void EndMove()
            {
                LetGo(.4f); EndActs();
                foreach (var r in rays) DropRay(r);
                rays.Clear();
            }
            void Clear() { while (shapes.Count > 0) Shatter(shapes[0], false); }
            internal override void End()
            {
                if (shapes.Count > 0 && e.gameObject.activeInHierarchy && e.hp <= 0) Clear();
                while (shapes.Count > 0) Remove(shapes[0]);
                for (int i = Hazard.All.Count - 1; i >= 0; i--) if (Hazard.All[i] && Hazard.All[i].Owner == e) Hazard.All[i].Cancel();
                Drop(ref crack); Drop(ref boot); Drop(ref self.face);
            }

            // -------------------------------------------------------------- the pictures
            static readonly Color Light = new(.64f, .9f, 1f, 1f);
            static readonly int BodyId = Shader.PropertyToID("_Body"), UvRectId = Shader.PropertyToID("_UvRect");
            MaterialPropertyBlock block;
            /// Foot shade and rim as the real one has them. (Without a block of its own a batched sprite also loses its colour.)
            void Shade(SpriteRenderer sr)
            {
                block ??= new MaterialPropertyBlock();
                var f = LayeredCharacterView.FrameOf(sr.sprite); float tall = f.top * Mathf.Abs(sr.transform.lossyScale.y);
                sr.GetPropertyBlock(block);
                block.SetVector(BodyId, new Vector4(sr.transform.position.y, tall > .05f ? 1f / tall : 0f, 1f, 0f)); block.SetVector(UvRectId, f.uv);
                sr.SetPropertyBlock(block);
            }
            Color Filter(Shape s)
            {
                float t = Time.time * 7f + (s.real ? 0f : s.step * 5f);
                var c = Light; c.a = .86f + .06f * Mathf.Sin(t) + .05f * Mathf.Sin(t * 2.7f + 1f);
                if (s.glitch > 0f) c.a *= ((int)(s.glitch / .045f) & 1) == 0 ? .35f : 1f;
                return c;
            }
            void Pin(SpriteRenderer sr, Vector3 at, float depth, float facing, int sorting)
            {
                float k = e.visualScale * DepthBody.Scale(depth);
                sr.transform.position = at; sr.transform.localScale = new Vector3(facing < 0f ? -k : k, k, 1f); sr.sortingOrder = sorting;
            }
            void Face(Shape s, float dt, int sorting)
            {
                if (s.screen >= 0 && (s.screenFor -= dt) <= 0f) s.screen = -1;
                bool on = s.screen >= 0 && FaceOf(s.clip, s.frame, out _);
                if (!on) { if (s.face) s.face.enabled = false; return; }
                if (!s.face) s.face = e.Piece("Concierge's screen", "con-screen", s.screen);
                var clip = FxClip.Get("con-screen"); if (clip == null) return;
                s.face.enabled = true; s.face.sprite = clip.frames[s.screen];
                Pin(s.face, Eye(s), s.depth, s.facing, sorting);
            }

            /// After its own picture is set, once a frame.
            internal override void Seat()
            {
                float dt = Time.deltaTime;
                if (e.hp <= 0) return;
                self.clip = e.view.clip; self.frame = e.view.frame; self.x = e.body.x; self.depth = e.body.depth; self.facing = e.facing;
                self.glitch -= dt;
                if (shapes.Count > 0 && !Fallen) { var f = Filter(self); e.view.tint = new Color(e.view.tint.r * f.r, e.view.tint.g * f.g, e.view.tint.b * f.b, e.view.tint.a * f.a); e.view.Apply(); }
                Face(self, dt, e.view.sortingOrder + 3);
                Cracks();
                foreach (var s in shapes)
                {
                    s.glitch -= dt;
                    if ((s.jump -= dt) <= 0f) { s.jump = Random.Range(.9f, 2.2f); if (s.glitch <= 0f) s.glitch = .09f; }
                    int sorting = DepthBody.Order(s.depth);
                    s.sr.sprite = s.clip.body[Mathf.Clamp(s.frame, 0, s.clip.body.Length - 1)];
                    var c = Filter(s); c.a *= Mathf.Clamp01(s.age / .12f + .3f); s.sr.color = c;
                    Pin(s.sr, Floor(s.x + (s.glitch > 0f ? .05f : 0f), s.depth), s.depth, s.facing, sorting);
                    Shade(s.sr);
                    s.part.At(s.x, s.depth);
                    Face(s, dt, sorting + 3);
                }
            }

            /// The screen as far as it is broken, on the screen where the picture has it.
            void Cracks()
            {
                bool on = !broken && cracked >= .34f && Fanged && self.screen < 0 && FaceOf(self.clip, self.frame, out _);
                if (!on) { if (crack) { if (broken) Drop(ref crack); else crack.enabled = false; } return; }
                if (!crack) crack = e.Piece("Concierge's cracks", "con-screen", CrackSmall);
                var clip = FxClip.Get("con-screen"); if (clip == null) return;
                crack.enabled = true; crack.sprite = clip.frames[cracked < .7f ? CrackSmall : CrackBig];
                Pin(crack, Eye(self), self.depth, self.facing, e.view.sortingOrder + 2);
            }
        }
    }
}
