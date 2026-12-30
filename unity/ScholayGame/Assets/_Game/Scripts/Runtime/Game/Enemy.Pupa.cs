using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 咒之蛹 (首领画像 第 2 节, 主创 12-21). It keeps to the middle of the room and squeezes the floor instead of chasing.
    /// On top of the shared boss rules (Enemy.BossBaseline.cs), in place of their pressure phases:
    /// - 飘带封线 (Ribbon): a depth line lights up as its ribbons shake, then a ribbon lies across the whole room on it for
    ///   SealSeconds. Whoever walks into it is wrapped up for TangleSeconds; a jump or a roll goes through. The line the hero
    ///   stands on is the likeliest. Below HastyPupaAt of its health the ribbons come quicker and stay shorter.
    /// - 公式落雨 (Rain): follows every 飘带封线, and only falls on the lines that are not shut: which line it shut tells where.
    /// - 眼睛凝视 (Gaze): it blinks, opens its eye wide and its look sweeps slowly along a line, away from it. The look hurts
    ///   a little and slows. Jump it, or stand behind it. One time in five it only looks: no blink first, and no light.
    /// - 天罗地网 (Net), once, NetAfter seconds into the fight or at NetAt of its health: it rises out of reach and the floor
    ///   is cut into cells. Nets of cloth lie on them, pull tight and go off beat by beat; the gap moves on by one cell each beat.
    /// - Then it drops and lies there for MoltSeconds, taking OpeningTaken times the damage: its only opening. The crack
    ///   glows, it breaks out (Burst) and the ribbon it swings throws whoever is close.
    /// - From then on it shuts two lines at a time and waits less.
    /// Nothing is written on the screen. The host decides all of it; the ribbons and lights are shared sprites.
    public partial class Enemy
    {
        internal const float SealSeconds = 6f, SealHasty = 4.2f, HastyPupaAt = .4f, TangleSeconds = .8f, GazeSlow = .5f, GazeSlowSeconds = 2f, GazeFeint = .2f;
        internal const float NetAfter = 40f, NetAt = .5f, NetBeat = 1.1f, NetRise = 1.35f, MoltSeconds = 3f;
        internal const int NetBeats = 5;
        const float RibbonWeight = 4f;   // shutting lines is what it is about: as soon as it can again, it mostly does
        const float SealSpeed = 45f, SealFade = .3f, SealTouch = .34f, TangleGuard = 1.6f, NetFall = .4f, FallLie = .5f, GazeReach = 11.5f, GazeWide = .8f, NetNear = 12f;
        static readonly Vector2 PupaEye = new(.1f, 2.38f);   // in its gaze clip: ahead of its middle and above the floor, before its scale
        static readonly Color Amber = new(1f, .58f, .2f, 1f);

        /// A ribbon across the room on one line: its warning first, then the cloth, spreading from where it hangs.
        sealed class Seal
        {
            internal int lane;
            internal float line, from, age, left;
            internal bool shut;
            internal SpriteRenderer warn;
            internal readonly List<SpriteRenderer> cloth = new();
        }

        /// What it has done to one hero: wrapped up (then safe from the ribbons for a moment), or slowed by its look.
        sealed class Caught
        {
            internal float tangled, guard, slowed, age;
            internal SpriteRenderer wrap;
            internal readonly object tangle = new(), slow = new();
        }

        readonly List<Seal> seals = new();
        readonly Dictionary<PlayerController, Caught> caught = new();
        readonly List<Vector3> netCells = new();
        SpriteRenderer gazeSpot, gazeBeam;
        bool netDone, molted, molting, aloft, falling, ribbonLast, gazeFeint, cracked;
        float pupaClock, gazeFrom, gazeTo, gazeLine, moltFacing;
        int netBeat, netWay;

        bool IsPupa => isBoss && bossDef != null && bossDef.prefix == "cursepupa";
        static bool PupaKind(BossMoveKind k) => k is BossMoveKind.Ribbon or BossMoveKind.Rain or BossMoveKind.Gaze or BossMoveKind.Net or BossMoveKind.Burst;
        BossMove PupaMove(BossMoveKind kind) => System.Array.Find(bossDef.moves, m => m.kind == kind);

        /// Up over the room (天罗地网): nothing reaches it.
        internal bool Aloft => aloft;
        /// For checks.
        internal bool Molting => molting;
        internal bool Molted { get => molted; set => molted = value; }
        internal bool GazeIsFeint { set => gazeFeint = value; }
        internal void DropMove() => CancelAttack();
        internal bool NetDone { get => netDone; set => netDone = value; }
        internal float PupaClock { set => pupaClock = value; }
        internal int SealsShut { get { int n = 0; foreach (var s in seals) if (s.shut) n++; return n; } }
        internal bool LaneShut(int lane) { foreach (var s in seals) if (s.lane == lane) return true; return false; }
        internal bool Tangled(PlayerController hero) => caught.TryGetValue(hero, out var c) && c.tangled > 0f;
        /// The gap in the net on beat k: this cell does not go off.
        internal bool NetGap(int column, int row, int k) => ((column + row + netWay * k) % 3 + 3) % 3 == 0;
        internal int NetColumns => Mathf.Max(3, Mathf.RoundToInt((maxX - minX) / 3.2f));
        internal int NetBeatNow => netBeat - 1;

        // ------------------------------------------------------------------ what runs all the time
        /// Its ribbons, and what they do to the heroes, also while it is doing something else.
        void TickPupaLights(float dt)
        {
            if (!IsPupa) return;
            TickSeals(dt);
            TickCaught(dt);
        }

        /// Every frame, in place of the shared pressure phases: when 天罗地网 comes.
        void TickPupa(float dt)
        {
            if (target && target.IsAlive) pupaClock += dt;
            if (netDone || Held || molting || body.height > .05f || State is not (EnemyState.Chase or EnemyState.Recover)) return;
            if (pupaClock < NetAfter && hp > maxHp * NetAt) return;
            CancelAttack();
            EndSeals();
            BeginBossMove(PupaMove(BossMoveKind.Net));
        }

        // ------------------------------------------------------------------ choosing
        /// The rain follows the ribbons. -1: no say in it.
        int PupaPick()
        {
            if (!ribbonLast) return -1;
            ribbonLast = false;
            return System.Array.FindIndex(bossDef.moves, m => m.kind == BossMoveKind.Rain);
        }

        int SealsAtOnce => molted ? 2 : 1;
        bool PupaMay(BossMove m) => m.kind != BossMoveKind.Ribbon || seals.Count == 0;
        float PupaWait => IsPupa && molted ? .55f : 1f;

        /// It floats back to the middle of the room, no nearer to the hero than half the picture needs.
        void PupaDrift(float dt)
        {
            float centre = (minX + maxX) * .5f, tx = centre;
            if (target && Mathf.Abs(target.X - centre) > 7f) tx = Mathf.Clamp(target.X - Mathf.Sign(target.X - centre) * 7f, minX + 3f, maxX - 3f);
            float speed = Stats.Get(Stat.MoveSpeed), mid = LaneCentre(1);
            bool going = Mathf.Abs(tx - body.x) > .3f || Mathf.Abs(mid - body.depth) > .15f;
            anim.Play(going ? move : idle);
            if (!going) return;
            body.x = Mathf.MoveTowards(body.x, tx, speed * dt);
            body.depth = Mathf.MoveTowards(body.depth, mid, speed * .6f * dt);
        }

        // ------------------------------------------------------------------ winding up
        void PupaStart(BossMove m, float windup, int dmg)
        {
            moveClock = 0f;
            ribbonLast = m.kind == BossMoveKind.Ribbon;
            switch (m.kind)
            {
                case BossMoveKind.Ribbon:
                    if (hp <= maxHp * HastyPupaAt) timer = windupTotal = windup * .7f;
                    for (int i = 0; i < SealsAtOnce; i++) PickLine();
                    GameAudio.Action(GameAudio.Cue.BossWarn, body.x, 1.15f);
                    BeginWindup(GameAudio.Cue.WindupHook, false);
                    break;
                case BossMoveKind.Rain:
                    Rain(m, windup, dmg);
                    BeginWindup(GameAudio.Cue.WindupSeals, false);
                    break;
                case BossMoveKind.Gaze:
                    gazeFeint = Random.value < GazeFeint;
                    gazeLine = target ? target.Depth : body.depth;
                    if (target && Mathf.Abs(target.X - body.x) > .3f) facing = Mathf.Sign(target.X - body.x);
                    gazeFrom = Mathf.Clamp(body.x + facing * 1.9f, minX, maxX);
                    gazeTo = Mathf.Clamp(body.x + facing * GazeReach, minX, maxX);
                    BeginWindupSound(GameAudio.Cue.WindupBlink, .8f);
                    break;
                case BossMoveKind.Net:
                    netDone = true; netBeat = 0; falling = false;
                    netWay = Random.value < .5f ? -1 : 1;
                    BeginWindup(GameAudio.Cue.BossEnrage, false);
                    GameFeel.Quake(body.x, .3f, .3f);
                    break;
                case BossMoveKind.Burst:
                    ShowTele(new AttackFootprint(body.x, body.depth, 2.3f * visualScale, 1.15f, SpriteFactory.Kind.ThreatEllipse), TeleRed);
                    BeginWindup(GameAudio.Cue.WindupHeavy, true);
                    break;
            }
        }

        /// One more line to shut, the hero's own three times as likely as another; two of the three at most.
        void PickLine()
        {
            if (seals.Count >= LaneCount - 1) return;
            int mine = target ? LaneOf(target.Depth) : -1, pick = -1; float total = 0f;
            for (int i = 0; i < LaneCount; i++)
            {
                if (LaneShut(i)) continue;
                float w = i == mine ? 3f : 1f;
                total += w;
                if (Random.value * total < w) pick = i;
            }
            if (pick < 0) return;
            var s = new Seal { lane = pick, line = LaneCentre(pick), from = body.x };
            s.warn = WorldUtil.Rect(transform.parent, "Pupa's line", Vector3.zero, Vector2.one, TeleViolet, 0);
            LineOf(s).Draw(s.warn, TeleViolet, 0f);
            LanVisual.Track(s.warn);
            seals.Add(s);
        }

        AttackFootprint LineOf(Seal s) => new((minX + maxX) * .5f, s.line, (maxX - minX) * .5f, SealTouch + .1f, SpriteFactory.Kind.ThreatBox);

        /// Circles on the lines that are open, the first where the hero stands or on the open line nearest to it.
        void Rain(BossMove m, float windup, int dmg)
        {
            var open = new List<int>();
            for (int i = 0; i < LaneCount; i++) if (!LaneShut(i)) open.Add(i);
            if (open.Count == 0) return;
            float tx = target ? target.X : body.x, td = target ? target.Depth : body.depth;
            open.Sort((a, b) => Mathf.Abs(LaneCentre(a) - td).CompareTo(Mathf.Abs(LaneCentre(b) - td)));
            int n = m.Count(molted);
            for (int i = 0; i < n; i++)
            {
                int lane = i == 0 ? open[0] : open[Random.Range(0, open.Count)];
                float x = i == 0 ? tx : tx + Random.Range(-4.6f, 4.6f), d = LaneCentre(lane) + Random.Range(-.3f, .3f);
                if (i == 0) d = Mathf.Clamp(td, LaneCentre(lane) - .5f, LaneCentre(lane) + .5f);
                Hazard.Circle(this, Mathf.Clamp(x, minX, maxX), d, m.radius, m.depthHalf, windup, dmg, m.heavy, TeleViolet, startAfter: i * .2f);
                attackTail = i * .2f;
            }
        }

        void PupaWindup(float dt)
        {
            moveClock += dt;
            timer -= dt;
            float done = windupTotal > 0f ? Mathf.Clamp01(1f - timer / windupTotal) : 1f;
            switch (bossMove.kind)
            {
                case BossMoveKind.Ribbon:   // its ribbons coil up, then shake
                    anim.Hold(moveClip, done < .45f ? WindupFrame(moveClip, done * 1.6f) : (int)(moveClock / .06f) % 2 == 0 ? 3 : 4);
                    foreach (var s in seals) if (!s.shut) LineOf(s).Draw(s.warn, TeleViolet, done);
                    break;
                case BossMoveKind.Gaze:
                    anim.Hold(moveClip, GazeFrame(moveClock));
                    if (!gazeFeint && done > .55f) CastLook(0f, Mathf.InverseLerp(.55f, 1f, done) * .6f);
                    break;
                case BossMoveKind.Net:   // the ribbons fly open and it rises
                    anim.Hold(moveClip, Mathf.Min(StrikeFrame(moveClip), (int)(done * 9f)));
                    aloft = done > .25f;
                    body.height = NetRise * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.2f, 1f, done));
                    break;
                case BossMoveKind.Burst:
                    anim.Hold(moveClip, WindupFrame(moveClip, done));
                    markedArea.Draw(tele, warningColor, done);
                    break;
                default:
                    anim.Hold(moveClip, WindupFrame(moveClip, done));
                    break;
            }
            if (timer > 0f) return;
            BossMoves++;
            if (bossMove.kind == BossMoveKind.Gaze && gazeFeint) { State = EnemyState.Recover; timer = recoverTotal = .3f; return; }
            State = EnemyState.Strike;
            moveClock = 0f;
            PupaStrike(attackDamage + bossMove.bonus);
        }

        /// The real one blinks (frames 1 and 2) before the eye opens; the feint opens it straight away.
        int GazeFrame(float t) => gazeFeint ? t < .2f ? 0 : t < .3f ? 8 : t < windupTotal - .15f ? 4 : 8
                                            : t < .15f ? 0 : t < .25f ? 1 : t < .4f ? 2 : t < .5f ? 3 : 4;

        // ------------------------------------------------------------------ striking
        void PupaStrike(int dmg)
        {
            switch (bossMove.kind)
            {
                case BossMoveKind.Ribbon:
                    timer = .3f;
                    foreach (var s in seals) if (!s.shut) Shut(s);
                    GameAudio.Action(GameAudio.Cue.SwingBow, body.x, .7f);
                    GameAudio.Action(GameAudio.Cue.RopeHaul, body.x, .9f);
                    GameFeel.Shake(.12f, .15f);
                    break;
                case BossMoveKind.Rain:
                    timer = Mathf.Max(.4f, attackTail);
                    GameAudio.Action(GameAudio.Cue.Magic, body.x, .8f);
                    break;
                case BossMoveKind.Gaze:
                    timer = strikeTotal = molted ? 1.9f : 2.4f;
                    ShowTele(GazeArea(0f), TeleOrange);
                    GameAudio.Action(GameAudio.Cue.ChargeRelease, body.x, .6f);
                    break;
                case BossMoveKind.Net:
                    timer = NetBeats * NetBeat + .3f;
                    break;
                case BossMoveKind.Burst:
                    timer = .32f;
                    molted = true;
                    HideTele();
                    StrikeArea(markedArea, dmg, true, 0f, hitHeroes, hitSummons, h => h.TossUp(8f));
                    FxClip.Play("land-dust", body.GroundPoint, body.SortingOrder + 1, width: 3.2f * visualScale, share: true);
                    SkillFx.Flash(Center, Amber, 3.6f, .9f, .3f, share: true);
                    GameAudio.Action(GameAudio.Cue.ShieldBreak, body.x, .7f);
                    GameAudio.Action(GameAudio.Cue.SwingHeavy, body.x, .7f);
                    GameFeel.Quake(body.x, .35f, .3f);
                    break;
            }
        }

        /// Every frame of a strike of its own kinds. True: it has gone on to something else by itself.
        bool PupaStrikeTick(float dt, int dmg)
        {
            moveClock += dt;
            switch (bossMove.kind)
            {
                case BossMoveKind.Gaze:
                {
                    float t = 1f - Mathf.Clamp01(timer / strikeTotal);
                    anim.Hold(moveClip, 3 + Mathf.Min(4, (int)(t * 5f)));   // the pupil goes with it
                    CastLook(t, Mathf.Min(1f, timer / .2f));
                    markedArea = GazeArea(t);
                    StrikeArea(markedArea, Mathf.Max(1, dmg / 2), false, 0f, hitHeroes, hitSummons, Slow);
                    if (timer <= 0f) EndCast();
                    return false;
                }
                case BossMoveKind.Net: return NetTick(dt, dmg);
                case BossMoveKind.Burst:
                    anim.Hold(moveClip, 3 + Mathf.Min(3, (int)((.32f - timer) / .08f)));
                    return false;
                default:
                    anim.Hold(moveClip, StrikeFrame(moveClip));
                    return false;
            }
        }

        // ------------------------------------------------------------------ 飘带封线
        void Shut(Seal s)
        {
            s.shut = true; s.age = 0f; s.from = body.x;
            s.left = hp <= maxHp * HastyPupaAt ? SealHasty : SealSeconds;
            Drop(ref s.warn);
            float piece = 4f * DepthBody.Scale(s.line);
            int n = Mathf.CeilToInt((maxX - minX + 2f) / piece);
            for (int i = 0; i < n; i++)
            {
                var sr = Piece("Pupa's ribbon", "pupa-ribbon", i % 4);
                sr.transform.position = new Vector3(minX - 1f + (i + .5f) * piece, DepthBody.ScreenY(s.line), 0f);
                sr.transform.localScale = Vector3.one * DepthBody.Scale(s.line);
                sr.sortingOrder = DepthBody.Order(s.line);
                sr.enabled = false;
                s.cloth.Add(sr);
            }
        }

        SpriteRenderer Piece(string called, string clip, int frame)
        {
            var sr = new GameObject(called).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform.parent, false);
            var data = FxClip.Get(clip);
            if (data != null)
            {
                sr.sprite = data.frames[frame % data.frames.Length];
                if (data.additive) { if (FxClip.Additive) sr.sharedMaterial = FxClip.Additive; }
                else if (ActorLighting.SharedMaterial) sr.sharedMaterial = ActorLighting.SharedMaterial;   // cloth stands in the room's light, as its body does
            }
            LanVisual.Track(sr);
            return sr;
        }

        static void Drop(ref SpriteRenderer sr)
        {
            if (sr) { LanVisual.End(sr); Destroy(sr.gameObject); }
            sr = null;
        }

        void TickSeals(float dt)
        {
            var clip = seals.Count > 0 ? FxClip.Get("pupa-ribbon") : null;
            for (int i = seals.Count - 1; i >= 0; i--)
            {
                var s = seals[i];
                if (!s.shut) continue;
                s.age += dt;
                if ((s.left -= dt) <= 0f) { EndSeal(s); seals.RemoveAt(i); continue; }
                int beat = clip != null ? (int)(s.age * clip.fps) % 8 : 0;
                var tint = new Color(1f, 1f, 1f, Mathf.Clamp01(s.left / SealFade));
                for (int k = 0; k < s.cloth.Count; k++)
                {
                    var sr = s.cloth[k];
                    if (clip != null) sr.sprite = clip.frames[beat * 4 + k % 4];
                    sr.enabled = Spread(s, sr.transform.position.x);
                    sr.color = tint;
                }
            }
        }

        static bool Spread(Seal s, float x) => Mathf.Abs(x - s.from) <= s.age * SealSpeed + 2f;

        /// Whether the ribbon on this line catches someone standing here.
        bool Touches(Seal s, PlayerController h) => s.shut && s.left > SealFade && Spread(s, h.X) && Mathf.Abs(h.Depth - s.line) < SealTouch;

        static void EndSeal(Seal s)
        {
            Drop(ref s.warn);
            for (int i = 0; i < s.cloth.Count; i++) { var sr = s.cloth[i]; Drop(ref sr); }
            s.cloth.Clear();
        }

        void EndSeals() { foreach (var s in seals) EndSeal(s); seals.Clear(); }

        // ------------------------------------------------------------------ what it does to the heroes
        Caught Of(PlayerController h) => caught.TryGetValue(h, out var c) ? c : caught[h] = new Caught();

        void Touch(PlayerController h)
        {
            if (!h || !h.IsAlive || !LanWorld.Available(h) || h.Invulnerable || h.Body.height >= AttackFootprint.ClearHeight) return;
            if (caught.TryGetValue(h, out var had) && (had.tangled > 0f || had.guard > 0f)) return;
            foreach (var s in seals)
            {
                if (!Touches(s, h)) continue;
                var c = Of(h);
                c.tangled = TangleSeconds; c.age = 0f;
                h.Stats.Add(new[] { StatMod.Mul(Stat.MoveSpeed, 0f) }, c.tangle);
                h.Stats.AddFlags(ActorFlag.NoDodge, c.tangle);
                c.wrap = Piece("Pupa's wrap", "pupa-wrap", 0);
                GameAudio.Action(GameAudio.Cue.HookBite, h.X, 1.2f);
                return;
            }
        }

        /// Its look: half as fast for a while.
        void Slow(PlayerController h)
        {
            var c = Of(h);
            if (c.slowed <= 0f) h.Stats.Add(new[] { StatMod.Mul(Stat.MoveSpeed, GazeSlow) }, c.slow);
            c.slowed = GazeSlowSeconds;
        }

        void TickCaught(float dt)
        {
            if (seals.Count > 0)
            {
                if (level) foreach (var h in level.Heroes) Touch(h);
                else Touch(target);
            }
            var clip = caught.Count > 0 ? FxClip.Get("pupa-wrap") : null;
            foreach (var (h, c) in caught)
            {
                if (!h) { Drop(ref c.wrap); continue; }
                c.age += dt; c.guard -= dt;
                if (c.slowed > 0f && (c.slowed -= dt) <= 0f) h.Stats.RemoveSource(c.slow);
                if (c.tangled <= 0f) continue;
                if ((c.tangled -= dt) <= 0f || !h.IsAlive) { Free(h, c); c.guard = TangleGuard; continue; }
                if (!c.wrap) continue;
                int f = (int)(c.age * 12f);
                if (clip != null) c.wrap.sprite = clip.frames[f < 3 ? f : 3 + (f - 3) % 5];
                float scale = DepthBody.Scale(h.Depth);
                c.wrap.transform.position = h.Body.GroundPoint + Vector3.up * h.Body.height;
                c.wrap.transform.localScale = new Vector3(h.Facing < 0f ? -scale : scale, scale, 1f);
                c.wrap.sortingOrder = h.Body.SortingOrder + 3;
            }
        }

        static void Free(PlayerController h, Caught c)
        {
            c.tangled = 0f;
            if (h) h.Stats.RemoveSource(c.tangle);
            Drop(ref c.wrap);
        }

        void EndCaught()
        {
            foreach (var (h, c) in caught) { Free(h, c); if (h) h.Stats.RemoveSource(c.slow); }
            caught.Clear();
        }

        // ------------------------------------------------------------------ 眼睛凝视
        AttackFootprint GazeArea(float t)
            => new(Mathf.Lerp(gazeFrom, gazeTo, t), gazeLine, GazeWide, .6f, SpriteFactory.Kind.ThreatEllipse);

        /// The light on the floor and the beam from its eye to it, t along the way.
        void CastLook(float t, float bright)
        {
            if (!gazeSpot) { gazeSpot = Piece("Pupa's look", "pupa-gaze-spot", 0); gazeBeam = Piece("Pupa's beam", "pupa-gaze-beam", 0); }
            int f = (int)(moveClock * 8f);
            if (FxClip.Get("pupa-gaze-spot") is { } a) gazeSpot.sprite = a.frames[f % a.frames.Length];
            if (FxClip.Get("pupa-gaze-beam") is { } b) gazeBeam.sprite = b.frames[f % b.frames.Length];
            var at = new Vector3(Mathf.Lerp(gazeFrom, gazeTo, t), DepthBody.ScreenY(gazeLine), 0f);
            var eye = Tip(PupaEye);
            float scale = DepthBody.Scale(gazeLine), wide = Mathf.Lerp(1f, .92f, t);
            gazeSpot.transform.position = at;
            gazeSpot.transform.localScale = new Vector3(scale * wide, scale, 1f);
            gazeSpot.sortingOrder = DepthBody.Order(gazeLine + .7f) - 6;
            Vector2 to = at - eye;
            gazeBeam.transform.position = eye;
            gazeBeam.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg);
            gazeBeam.transform.localScale = new Vector3(to.magnitude / 6f, 1.25f * scale, 1f);
            gazeBeam.sortingOrder = Mathf.Max(body.SortingOrder, DepthBody.Order(gazeLine)) + 4;
            gazeSpot.color = gazeBeam.color = new Color(1f, 1f, 1f, bright);
        }

        void EndCast() { Drop(ref gazeSpot); Drop(ref gazeBeam); }

        // ------------------------------------------------------------------ 天罗地网
        bool NetTick(float dt, int dmg)
        {
            if (falling)
            {   // its ribbons go up as it comes down
                float t = Mathf.Clamp01(moveClock / NetFall);
                body.height = NetRise * (1f - t * t);
                anim.Hold(assetsRef.Clip("cursepupa-fall"), Mathf.Min(2, (int)(t * 3f)));
                timer = 1f;
                if (t < 1f) return true;
                Molt();
                return true;
            }
            body.height = NetRise + .18f * Mathf.Sin(moveClock * 2.6f);
            anim.Hold(moveClip, StrikeFrame(moveClip) + ((int)(moveClock / .18f) % 2));
            int beat = (int)(moveClock / NetBeat);
            if (beat >= netBeat && netBeat > 0) NetBlast();
            if (beat >= netBeat && netBeat < NetBeats) Lay(netBeat++, dmg);
            else if (beat >= netBeat) netBeat++;
            if (timer > 0f) return false;
            falling = true; moveClock = 0f; timer = 1f;
            GameAudio.Action(GameAudio.Cue.CrateFall, body.x, .9f);
            return true;
        }

        /// The cells of one beat, all but the gap: they go off just before the next beat's light up.
        void Lay(int k, int dmg)
        {
            int columns = NetColumns;
            float w = (maxX - minX) / columns;
            netCells.Clear();
            for (int c = 0; c < columns; c++)
            {
                if (!HeroNear(minX + (c + .5f) * w)) continue;   // a room is two and a half screens wide: only where someone can see it
                for (int r = 0; r < LaneCount; r++)
                {
                    if (NetGap(c, r, k)) continue;
                    var area = new AttackFootprint(minX + (c + .5f) * w, LaneCentre(r), w * .5f - .1f, LaneWidth * .5f - .1f, SpriteFactory.Kind.ThreatNet, Random.value < .5f ? -1f : 1f);
                    Hazard.On(this, area, NetBeat - .06f, dmg, TeleViolet, 0f);
                    netCells.Add(new Vector3(area.X, area.Depth, w));
                }
            }
            GameAudio.Action(GameAudio.Cue.ChargeReady, target ? target.X : body.x, .8f + .06f * k);
        }

        bool HeroNear(float x)
        {
            if (level) foreach (var h in level.Heroes) if (h && h.IsAlive && Mathf.Abs(h.X - x) < NetNear) return true;
            return target && Mathf.Abs(target.X - x) < NetNear;
        }

        void NetBlast()
        {
            foreach (var c in netCells)
            {
                var at = new Vector3(c.x + Random.Range(-.5f, .5f), DepthBody.ScreenY(c.y) + .15f, 0f);
                FxBurst.Play("charge-impact", at, DepthBody.Order(c.y) + 4, left: Random.value < .5f, share: true, angle: Random.Range(60f, 120f), tint: TeleViolet);
            }
            netCells.Clear();
            GameAudio.Action(GameAudio.Cue.GroundSlam, target ? target.X : body.x, 1.15f);
        }

        // ------------------------------------------------------------------ on the floor, and out of the shell
        internal void Molt()
        {
            falling = aloft = false; cracked = false;
            molting = true; moltFacing = facing;
            body.height = 0f; vx = 0f;
            moveClock = 0f; timer = FallLie + MoltSeconds;
            State = EnemyState.Down;
            PoiseBreaks++;
            openingLeft = timer;
            Stats.RemoveSource(openingToken);
            Stats.Add(new[] { StatMod.Pct(Stat.DamageTaken, OpeningTaken - 1f) }, openingToken);
            FxClip.Play("land-dust", body.GroundPoint, body.SortingOrder + 1, width: 3.4f * visualScale, share: true);
            GameFeel.Quake(body.x, .35f, .3f);
            GameAudio.Action(GameAudio.Cue.BossBreak, body.x);
            GameAudio.Action(GameAudio.Cue.GroundSlam, body.x, .75f);
        }

        /// While it lies there (from the Down state).
        void MoltTick(float dt)
        {
            moveClock += dt; vx = 0f; facing = moltFacing;
            var fall = assetsRef.Clip("cursepupa-fall"); var molt = assetsRef.Clip("cursepupa-molt");
            if (moveClock < FallLie) anim.Hold(fall, 3 + Mathf.Min(5, (int)(moveClock / .08f)));
            else if (molt && anim.Clip != molt) anim.Play(molt, true, false, true);
            else anim.Tick(dt);
            if (!cracked && timer < 1.1f)
            {   // the crack lights up: get away from it
                cracked = true;
                SkillFx.Flash(Center, Amber, 3.4f, 1.1f, 1.1f, share: true, peakAt: .9f);
                GameAudio.Action(GameAudio.Cue.IronCrackle, body.x, .7f);
            }
            if ((timer -= dt) > 0f) return;
            molting = false;
            BeginBossMove(PupaMove(BossMoveKind.Burst));
        }

        /// The crack's glow while it lies on the floor, stronger until it breaks out.
        bool PupaGlow(out float glow)
        {
            glow = 0f;
            if (!molting || timer > 1.1f) return false;
            glow = Mathf.Lerp(.08f, .015f, timer / 1.1f) * (.75f + .25f * Mathf.Sin(moveClock * 22f));
            return true;
        }

        // ------------------------------------------------------------------ over
        /// Whatever cuts its move short (CancelAttack). Ribbons already across the room stay.
        void EndPupaMove()
        {
            for (int i = seals.Count - 1; i >= 0; i--) if (!seals[i].shut) { EndSeal(seals[i]); seals.RemoveAt(i); }
            EndCast();
            netCells.Clear();
            if (aloft) body.height = 0f;
            aloft = falling = molting = false;
        }

        /// Gone, or beaten: the ribbons too, and the heroes are free.
        void EndPupa() { EndPupaMove(); EndSeals(); EndCaught(); }
    }
}
