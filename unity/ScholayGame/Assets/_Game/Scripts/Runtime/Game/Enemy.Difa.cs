using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 狄罚 (首领画像 第 4 节, 主创 12-21). 骰子定招: he throws the die off his cane and its pips say what he does next.
    /// - 掷骰 (throw): the die spins through the air and is a part of its own there. Struck before it lands it comes up 1
    ///   (截胡). Now and then (FlipChance) he knocks the floor with his cane and the die turns over to another number.
    /// - 1-2 手杖 (cane): a few steps, a knock with the cane, then 拍桌 (the shared Slam).
    /// - 3-4 筹码弹幕 (chips): out of his pocket, in arcs, each onto its circle.
    /// - 5 追债 (collect): the cane points at the hero, then he runs along that line. Nothing on the floor shows it.
    /// - 6 通杀 (sweep): the light turns red, six places round the hero go off one after another; one that has gone off is safe.
    /// - 轮盘 (wheel), after two sixes running and once at WheelAt of his health: a wheel lies on the floor round him. Of its
    ///   six sectors two stay out of it each time, and those move on by one every beat. Nothing hurts him meanwhile, and a
    ///   hero who has left the wheel gets his chips.
    /// - 出老千 (cheat): a hero who keeps hitting him has him at its back.
    /// - 爆庄: after two dice struck in the air he sits down on the floor for SlumpSeconds.
    /// Low on health (TwoDiceAt) he throws two dice, one after the other, and does both.
    public partial class Enemy
    {
        internal sealed class DifaKit : BossKit
        {
            internal const float SlumpSeconds = 3f, FlipChance = .2f, WheelAt = .4f, TwoDiceAt = .4f, DieFlight = 1.15f, DieShows = .5f, WheelHalf = 8.6f, WheelBeat = .95f, WheelFirst = 1.5f;
            internal const int WheelBeats = 5, CatchesToBust = 2;
            const float SweepGap = .42f, SweepWarn = 1.05f, CollectSpeed = 11.5f, CheatEvery = 9f;

            /// One die, from the cane to when it has faded from the floor.
            sealed class Die
            {
                internal float x, depth, fromX, fromD, toX, toD, high, apex, t, flight, spin, down = -1f, turning = -1f, fade = -1f;
                internal int face, was;
                internal bool caught, read;
                internal SpriteRenderer sr, shadow;
                internal BossPart part;
                internal bool Lies => down >= 0f;
            }

            struct Chip { internal float at, x, depth; internal bool lands; }
            sealed class Left { internal SpriteRenderer sr; internal float t; }

            readonly List<Die> dice = new();
            readonly Queue<int> results = new();
            readonly List<Chip> chips = new();
            readonly List<Left> lying = new();
            SpriteRenderer wheel;
            float wheelX, wheelD, wheelT, wheelNext, cheatCd = 3f, runDust;
            int beat, safe, catches, sixes, thrown, throws, caughtOf;
            bool wheelDone, wheelDue, cheated, laughed;
            readonly HashSet<PlayerController> burnt = new(); readonly HashSet<Summon> burntSummons = new();

            /// Chips and dice burst out of his coat, more to one side than the other.
            internal override bool Rage()
            {
                bool more = Random.value < .5f;
                for (int i = 0; i < 3; i++) FxBurst.Play("chips-fly", OnBody(Random.Range(-.3f, .3f), Random.Range(1f, 1.7f)), e.body.SortingOrder + 5 - i * 3, left: i == 2 ? !more : more, share: true);
                GameAudio.Action(GameAudio.Cue.Chips, e.body.x, .85f);
                return true;
            }

            // ---- for checks
            internal int Catches => catches;
            internal int DiceOut => dice.Count;
            internal int LastFace { get; private set; }
            internal int ForceFace;                     // the next die comes up this (0: chance)
            internal bool? ForceFlip;
            internal bool Busted => Fallen;
            internal bool Spinning => wheel;
            internal float WheelX => wheelX; internal float WheelD => wheelD; internal int SafePair => safe;
            internal void WheelAgain() => wheelDone = false;
            internal void NoWheel() { wheelDone = true; wheelDue = false; }
            internal void HoldCheat(float seconds) => cheatCd = seconds;
            internal Enemy DieTarget => dice.Find(d => !d.Lies)?.part?.Target;

            internal override bool Untouchable => wheel;
            internal override float Wait => Low(TwoDiceAt) ? 1f : 1.5f;   // throws, waits, moves
            internal override bool Drift(float dt) => Keep(3.6f, 8.5f, .8f, dt);
            internal override float Rest => e.bossMove.id switch { "throw" => .15f, "collect" => .9f, "sweep" => .9f, "wheel" => 1.1f, "cheat" => .8f, _ => .6f };

            // -------------------------------------------------------------- all the time
            internal override void Phases(float dt)
            {
                cheatCd -= dt;
                if (Fallen) return;
                if (!wheelDone && Low(WheelAt)) { wheelDone = true; wheelDue = true; }
                if (!Free) return;
                if (catches >= CatchesToBust) { catches = 0; results.Clear(); Bust(); return; }
                if (wheelDue && dice.TrueForAll(d => d.Lies)) { wheelDue = false; results.Clear(); e.BeginBossMove(Move("wheel")); return; }
                if (results.Count > 0) { Play(results.Dequeue()); return; }
                if (cheatCd <= 0f && Near(out var hero) && e.Greedy(Mathf.Abs(hero.X - e.body.x)))
                {
                    cheatCd = CheatEvery;
                    e.BeginBossMove(Move("cheat"));
                }
            }

            /// What the die says.
            void Play(int face)
            {
                sixes = face == 6 ? sixes + 1 : 0;
                if (sixes >= 2) { sixes = 0; wheelDue = true; }
                e.BeginBossMove(Move(face <= 2 ? "cane" : face <= 4 ? "chips" : face == 5 ? "collect" : "sweep"));
            }

            void Bust()
            {
                GameAudio.Action(GameAudio.Cue.Chips, e.body.x, .8f);
                for (int i = 0; i < 9; i++) Scatter(e.body.x + Random.Range(-1.7f, 1.9f), e.body.depth + Random.Range(-.8f, .7f), 3.4f);
                Fall("slump", 3, 8, .3f, SlumpSeconds, .4f);
            }

            internal override void Tick(float dt)
            {
                for (int i = dice.Count - 1; i >= 0; i--) if (!TickDie(dice[i], dt)) { Remove(dice[i]); dice.RemoveAt(i); }
                for (int i = chips.Count - 1; i >= 0; i--)
                {
                    var c = chips[i];
                    if ((c.at -= dt) > 0f) { chips[i] = c; continue; }
                    chips.RemoveAt(i);
                    if (!c.lands) { Toss(c); continue; }
                    bool many = Doing("sweep");   // they stay lying a while: here it has been
                    for (int k = 0; k < (many ? 6 : 2); k++) Scatter(c.x + Random.Range(-1f, 1f) * (many ? 1.5f : .5f), c.depth + Random.Range(-1f, 1f) * (many ? .9f : .25f), many ? 3f : 1.4f);
                }
                for (int i = lying.Count - 1; i >= 0; i--)
                {
                    var l = lying[i];
                    if ((l.t -= dt) <= 0f) { Drop(ref l.sr); lying.RemoveAt(i); continue; }
                    l.sr.color = new Color(1f, 1f, 1f, Mathf.Clamp01(l.t / .5f));
                }
            }

            // -------------------------------------------------------------- the die
            int Roll()
            {
                if (ForceFace > 0) { int f = ForceFace; ForceFace = 0; return f; }
                float far = Near(out var hero) ? Mathf.Abs(hero.X - e.body.x) : 0f;
                float five = far > 6f ? 2.5f : 1f, six = e.Greedy(far) ? 2.5f : 1f, r = Random.value * (4f + five + six);
                return r < 4f ? 1 + (int)r : r < 4f + five ? 5 : 6;
            }

            void Throw()
            {
                float to = Near(out var hero) ? Mathf.Clamp(Mathf.Abs(hero.X - e.body.x) * .55f, 2f, 4.2f) : 3f;
                if (Low(TwoDiceAt)) to = thrown == 0 ? 2f : 4f;   // two of them: apart
                var d = new Die { fromX = e.body.x + e.facing * 1.1f, fromD = e.body.depth, toX = ClampX(e.body.x + e.facing * (to + Random.Range(-.4f, .4f))),
                    toD = ClampD(e.body.depth + (Low(TwoDiceAt) ? thrown == 0 ? -.9f : .7f : Random.Range(-.8f, .8f))), apex = 2.3f, flight = DieFlight, face = Roll(), high = 1.5f };
                d.x = d.fromX; d.depth = d.fromD;
                d.sr = e.Piece("Difa's die", "difa-die", 0);
                d.shadow = WorldUtil.Shadow(d.sr.transform, .8f).GetComponent<SpriteRenderer>();
                LanVisual.Track(d.shadow);
                d.part = new BossPart(e, d.x, d.depth, .5f, 1.2f, "骰子", (by, info) => Catch(d));
                dice.Add(d);
                Place(d);
                GameAudio.Action(GameAudio.Cue.SwingStaff, e.body.x, .9f);
            }

            /// Struck in the air: it drops where it is and comes up 1.
            bool Catch(Die d)
            {
                if (d.Lies || d.caught || d.t < .3f) return false;   // not off his cane
                d.caught = true; d.face = 1;
                if (caughtOf != throws) { caughtOf = throws; catches++; }   // one a throw, also of two dice
                d.fromX = d.x; d.fromD = d.depth; d.toX = ClampX(d.x + e.facing * .5f); d.toD = d.depth;
                d.t = 0f; d.flight = .32f; d.apex = .35f;
                FxClip.Play("parry", d.sr.transform.position, DepthBody.Order(d.depth) + 7, width: 2.1f, angle: Random.Range(-30f, 30f), share: true);
                GameAudio.Action(GameAudio.Cue.Block, d.x, 1.3f);
                GameFeel.Shake(.14f, .12f);
                d.part.Gone();
                return true;
            }

            bool TickDie(Die d, float dt)
            {
                if (!d.sr) return false;
                if (!d.Lies)
                {
                    d.t += dt / d.flight; d.spin += dt;
                    float t = Mathf.Clamp01(d.t);
                    d.x = Mathf.Lerp(d.fromX, d.toX, t); d.depth = Mathf.Lerp(d.fromD, d.toD, t);
                    d.high = Mathf.Lerp(d.caught ? 1.4f : 1.5f, 0f, t) + 4f * d.apex * t * (1f - t);
                    d.part.At(d.x, d.depth, Mathf.Max(0f, d.high - .3f));   // up there only a jump reaches it
                    if (d.t >= 1f)
                    {
                        d.down = 0f; d.high = 0f; d.part.Gone();
                        GameAudio.Action(GameAudio.Cue.Dice, d.x);
                        FxClip.Play("land-dust", Floor(d.x, d.depth), DepthBody.Order(d.depth) - 1, width: 1f, share: true);
                    }
                }
                else
                {
                    d.down += dt;
                    d.high = d.down < .24f ? .28f * Mathf.Sin(d.down / .24f * Mathf.PI) : 0f;   // one small hop
                    if (d.turning >= 0f) { d.turning += dt; d.high = .5f * Mathf.Sin(Mathf.Clamp01(d.turning / .26f) * Mathf.PI); }
                    if (d.fade >= 0f && (d.fade += dt) > .35f) return false;
                    if (d.down > 9f) d.fade = Mathf.Max(d.fade, 0f);
                }
                Place(d);
                return true;
            }

            void Place(Die d)
            {
                var clip = FxClip.Get("difa-die");
                float k = DepthBody.Scale(d.depth);
                bool rolling = !d.Lies || d.down < .24f || (d.turning >= 0f && d.turning < .26f);
                if (clip != null) d.sr.sprite = clip.frames[rolling ? (int)((d.spin + Mathf.Max(0f, d.down) + Mathf.Max(0f, d.turning)) / .055f) % 8 : 7 + d.face];
                d.sr.transform.position = Floor(d.x, d.depth, d.high * k);
                d.sr.transform.localScale = Vector3.one * k;
                d.sr.sortingOrder = DepthBody.Order(d.depth) + 1;
                float a = d.fade < 0f ? 1f : Mathf.Clamp01(1f - d.fade / .35f);
                d.sr.color = new Color(1f, 1f, 1f, a);
                if (!d.shadow) return;
                d.shadow.transform.position = Floor(d.x, d.depth);
                d.shadow.sortingOrder = DepthBody.Order(d.depth) - 2;
                var c = d.shadow.color; c.a = .4f * a / (1f + d.high * .4f); d.shadow.color = c;
            }

            void Remove(Die d)
            {
                d.part?.Gone();
                Drop(ref d.sr);
                Drop(ref d.shadow);
            }

            // -------------------------------------------------------------- chips
            void Toss(Chip c)
            {
                foreach (var h in Hazard.All)
                    if (h && h.Owner == e && h.Pending && Mathf.Abs(h.X - c.x) < .01f && Mathf.Abs(h.Depth - c.depth) < .01f) h.Launched = true;
                bool above = Doing("sweep");
                var to = Floor(c.x, c.depth);
                for (int i = 0; i < (above ? 5 : 2); i++)
                {   // a few together, never in step
                    var at = to + new Vector3(Random.Range(-.55f, .55f), Random.Range(-.12f, .12f), 0f) * (above ? 2f : 1f);
                    var from = above ? at + new Vector3(Random.Range(-.6f, .6f), 7f + Random.Range(0f, 1.6f), 0f) : OnBody(.5f, 1.5f);
                    EnemyLob.Throw(e.transform.parent, from, at, ChipFlight, above ? 0f : 1.3f + .1f * Mathf.Abs(to.x - from.x) + Random.Range(0f, .35f),
                        DepthBody.Order(Mathf.Min(e.body.depth, c.depth)) + 6, "difa-chip", .62f, false);
                }
                if (!above) GameAudio.Action(GameAudio.Cue.SwingBow, e.body.x, 1.3f);
            }
            const float ChipFlight = .6f;

            /// A circle and the chips that come down on it.
            void ChipCircle(float x, float depth, float after, BossMove m, int dmg, float radius = 0f, float half = 0f)
            {
                x = ClampX(x); depth = ClampD(depth);
                var c = Hazard.Circle(e, x, depth, radius > 0f ? radius : m.radius, half > 0f ? half : m.depthHalf, after + ChipFlight, dmg, m.heavy, TeleOrange);
                Falls(c, after);
            }
            void Falls(Hazard c, float after)
            {
                c.Blast = "land-dust"; c.BlastLift = 0f; c.LandCue = GameAudio.Cue.Chips;
                chips.Add(new Chip { at = after, x = c.X, depth = c.Depth });
                chips.Add(new Chip { at = after + ChipFlight, x = c.X, depth = c.Depth, lands = true });
            }

            /// The foot of his cane on the boards in front of him.
            void Knock()
            {
                FxClip.Play("dash-dust", OnBody(1.25f, 0f), e.body.SortingOrder + 1, width: 1.5f, flip: e.facing < 0f, share: true);
                GameAudio.Action(GameAudio.Cue.BossLand, e.body.x, 1.3f);
                GameFeel.Shake(.12f, .12f);
            }

            void Scatter(float x, float depth, float seconds)
            {
                depth = ClampD(depth);
                var sr = e.Piece("Difa's chip", "difa-chip", 6 + Random.Range(0, 2));
                float k = DepthBody.Scale(depth);
                sr.transform.position = Floor(ClampX(x), depth);
                sr.transform.localScale = new Vector3(Random.value < .5f ? -k : k, k, 1f);
                sr.sortingOrder = DepthBody.Order(depth) - 1;
                lying.Add(new Left { sr = sr, t = seconds });
            }

            // -------------------------------------------------------------- winding up
            internal override void Start(BossMove m, float windup, int dmg)
            {
                float tx = e.target ? e.target.X : e.body.x + e.facing * 4f, td = e.target ? e.target.Depth : e.body.depth;
                Turn(tx - e.body.x, 0f);
                switch (m.id)
                {
                    case "throw":
                        thrown = 0; throws++;
                        foreach (var d in dice) if (d.Lies && d.fade < 0f) d.fade = 0f;
                        e.BeginWindupSound(GameAudio.Cue.WindupShot, .8f);
                        break;
                    case "cane":
                        e.BeginWindup(GameAudio.Cue.WindupMelee, false, .85f);
                        break;
                    case "chips":
                    {   // one on the hero, the rest round about, each a moment later
                        int n = Low(TwoDiceAt) ? 7 : 5;
                        for (int i = 0; i < n; i++)
                            ChipCircle(i == 0 ? tx : tx + Random.Range(-3.6f, 3.6f), i == 0 ? td : Random.Range(DepthBody.MinDepth + .3f, DepthBody.MaxDepth - .3f), windup + i * .13f, m, dmg);
                        FxClip.Play("draw-glint", OnBody(-.35f, 1.55f), e.body.SortingOrder + 3, width: 1.1f, share: true);   // at his pocket
                        e.BeginWindup(GameAudio.Cue.Chips, false, 1.25f);
                        break;
                    }
                    case "collect":
                        e.BeginWindup(GameAudio.Cue.WindupCharge, true);
                        break;
                    case "sweep":
                    {
                        Shade(new Color(.42f, .02f, .03f, .42f), windup + 6 * SweepGap + SweepWarn + .8f);
                        // two rows of three round the hero, in no order; together they leave no way out but over one that is spent
                        var at = new List<Vector2>();
                        float mid = Mathf.Clamp(tx, e.minX + 3f, e.maxX - 3f), skew = Random.Range(-.7f, .7f);
                        for (int i = 0; i < 6; i++)
                            at.Add(new Vector2(mid + (i % 3 - 1) * 4.3f + (i < 3 ? skew : -skew), (i < 3 ? 1.55f : 4.4f) + Random.Range(-.25f, .25f)));
                        for (int i = 5; i > 0; i--) { int j = Random.Range(0, i + 1); (at[i], at[j]) = (at[j], at[i]); }
                        for (int i = 0; i < 6; i++)
                        {
                            float start = windup * .5f + i * SweepGap;
                            var c = Hazard.Circle(e, ClampX(at[i].x), ClampD(at[i].y), m.radius, m.depthHalf, SweepWarn, dmg, m.heavy, TeleRed, startAfter: start);
                            Falls(c, start + SweepWarn - ChipFlight);
                        }
                        laughed = false;
                        e.BeginWindup(GameAudio.Cue.BossWarn, true, .8f);
                        break;
                    }
                    case "cheat":
                        cheated = false;
                        e.BeginWindup(null, false);
                        e.BeginWindupSound(GameAudio.Cue.RopeHaul, 1.5f);
                        break;
                    case "wheel":
                        beat = -1; wheelT = 0f;
                        wheelX = Mathf.Clamp(e.body.x, e.minX + 5f, e.maxX - 5f); wheelD = (DepthBody.MinDepth + DepthBody.MaxDepth) * .5f;
                        e.BeginWindupSound(GameAudio.Cue.BossEnrage);
                        Shade(new Color(.03f, .02f, .05f, .45f), windup + WheelFirst + WheelBeats * WheelBeat + 1f);
                        break;
                }
            }

            internal override void Windup(float dt)
            {
                var clip = e.moveClip; float done = Done;
                switch (e.bossMove.id)
                {
                    case "throw": e.anim.Hold(clip, Mathf.Min(2, (int)(done * 3f))); break;
                    case "cane":
                        e.anim.Hold(clip, done < .15f ? 1 : done < .35f ? 2 : 3 + (int)(done * 9f) % 3);
                        if (Near(out var hero) && done < .8f)
                        {   // a few long steps with the cane up
                            float gap = Mathf.Abs(hero.X - e.body.x);
                            if (gap > 1.9f) e.body.x = ClampX(e.body.x + e.facing * 6.5f * dt);
                            e.body.depth = Mathf.MoveTowards(e.body.depth, hero.Depth, 2.6f * dt);
                        }
                        break;
                    case "chips": e.anim.Hold(e.idle, 0); break;   // his hand in his pocket
                    case "collect":
                        e.anim.Hold(clip, done < .12f ? 0 : 1 + (int)(clock / .16f) % 3);
                        if (Near(out hero) && done < .55f) { Turn(hero.X - e.body.x, dt); e.body.depth = Mathf.MoveTowards(e.body.depth, hero.Depth, 2.6f * dt); }
                        break;
                    case "sweep": e.anim.Hold(clip, done < .3f ? 0 : 1 + (int)(clock / .15f) % 4); break;
                    case "cheat":
                        e.anim.Hold(clip, clock < .1f ? 1 : 2 + (int)(clock / .07f) % 2);   // his beard shakes
                        if (!cheated && e.timer <= .34f)
                        {   // gone, and at the back of the one who would not stop
                            cheated = true;
                            FxClip.Play("blink-out", e.Center, e.body.SortingOrder + 5, width: 2.6f, share: true);
                            GameAudio.Action(GameAudio.Cue.WindupBlink, e.body.x, 1.1f);
                            if (Near(out hero))
                            {
                                e.body.x = ClampX(hero.X - hero.Facing * 1.7f); e.body.depth = hero.Depth;
                                Turn(hero.X - e.body.x, dt);
                            }
                            FxClip.Play("blink-out", e.Center, e.body.SortingOrder + 5, width: 2.6f, share: true);
                        }
                        if (cheated) e.anim.Hold(clip, 4 + (int)(clock / .1f) % 2);
                        break;
                    case "wheel":
                        e.anim.Hold(e.move, (int)(clock / .08f) % 9);
                        Turn(wheelX - e.body.x, dt);
                        e.body.x = Mathf.MoveTowards(e.body.x, wheelX, 9f * dt); e.body.depth = Mathf.MoveTowards(e.body.depth, wheelD, 6f * dt);
                        if (Mathf.Abs(e.body.x - wheelX) + Mathf.Abs(e.body.depth - wheelD) < .1f) e.anim.Hold(clip, 0);
                        break;
                }
            }

            // -------------------------------------------------------------- striking
            internal override void Strike(int dmg)
            {
                var m = e.bossMove;
                switch (m.id)
                {
                    case "throw": e.timer = 20f; Throw(); thrown = 1; break;
                    case "cane":
                        e.timer = .3f; e.WarnForward(.7f, .16f, 1.6f * e.visualScale, .55f, TeleRed); e.StrikeForward(.05f, dmg, false);
                        GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, 1f);
                        Knock();
                        break;
                    case "chips": e.timer = .9f; break;
                    case "collect":
                        e.timer = .95f; runDust = 0f;
                        e.WarnForward(CollectSpeed * .95f, .95f, 1.1f * e.visualScale, .55f, TeleRed);
                        GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .79f);
                        break;
                    case "sweep": e.timer = m.windup * -.5f + 5 * SweepGap + SweepWarn + .25f; break;
                    case "cheat":
                        e.timer = .28f; e.WarnForward(.5f, .16f, 1.5f * e.visualScale, .6f, TeleRed); e.StrikeForward(.05f, dmg, true);
                        GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .9f);
                        Knock();
                        break;
                    case "wheel":
                        e.timer = WheelFirst + (WheelBeats - 1) * WheelBeat + .5f;
                        e.body.x = wheelX; e.body.depth = wheelD;
                        wheel = WorldUtil.Rect(e.transform.parent, "Difa's wheel", Vector3.zero, Vector2.one, Color.white, 0);
                        LanVisual.Track(wheel);
                        safe = Random.Range(0, 3); wheelT = 0f; wheelNext = WheelFirst; beat = 0;
                        DrawWheel(0f, false);
                        GameAudio.Action(GameAudio.Cue.Chips, e.body.x, .7f);
                        break;
                }
            }

            internal override bool StrikeTick(float dt, int dmg)
            {
                var clip = e.moveClip;
                switch (e.bossMove.id)
                {
                    case "throw": return ThrowTick(dt);
                    case "cane":
                        e.anim.Hold(clip, 6);
                        if (e.timer > .16f) e.StrikeForward(dt, dmg, false); else e.HideTele();
                        if (e.timer > 0f) return false;
                        e.HideTele();
                        e.StartBoss(Move("slam"), Low(TwoDiceAt) ? .55f : .7f);   // 接拍桌
                        return true;
                    case "chips": e.anim.Hold(clip, clock < .1f ? 1 : 2 + (int)(clock / .13f) % 2); return false;
                    case "collect":
                        e.anim.Hold(clip, 4 + (int)(clock / .065f) % 5);
                        e.StrikeForward(dt, dmg, true);
                        if ((runDust -= dt) <= 0f)
                        {
                            runDust = .13f;
                            FxClip.Play("dash-dust", e.body.GroundPoint - new Vector3(e.facing * .6f, 0f, 0f), e.body.SortingOrder - 1, width: 1.6f, flip: e.facing > 0f, share: true);
                            GameAudio.Action(GameAudio.Cue.RunHeavyLeft, e.body.x);
                        }
                        if (e.body.x <= e.minX || e.body.x >= e.maxX) e.timer = 0f;
                        return false;
                    case "sweep":
                        e.anim.Hold(clip, e.timer > .5f ? 1 + (int)(clock / .15f) % 4 : 5 + (int)(clock / .15f) % 4);
                        if (!laughed) { laughed = true; GameAudio.Action(GameAudio.Cue.NoticeBeast, e.body.x, .7f); }
                        return false;
                    case "cheat":
                        e.anim.Hold(clip, 6);
                        if (e.timer > .12f) e.StrikeForward(dt, dmg, true); else e.HideTele();
                        return false;
                    case "wheel": WheelTick(dt, dmg); return false;
                }
                return false;
            }

            /// He waits for the die, looks at it, and may turn it over.
            bool ThrowTick(float dt)
            {
                var clip = e.moveClip; int want = Low(TwoDiceAt) ? 2 : 1;
                if (thrown < want && clock > .42f) { Throw(); thrown++; clock = 0f; }
                e.anim.Hold(clip, clock < .12f ? 3 : clock < .8f ? 4 + (int)(clock / .1f) % 3 : 7 + Mathf.Min(1, (int)((clock - .8f) / .1f)));
                bool all = thrown >= want;
                foreach (var d in dice)
                {
                    if (d.fade >= 0f || d.read) continue;
                    if (!d.Lies) { all = false; continue; }
                    if (d.turning < 0f && d.down > .3f && !d.caught && d.was == 0)
                    {
                        d.was = d.face;
                        if (ForceFlip ?? Random.value < FlipChance)
                        {   // the cane knocks the floor, the die jumps
                            d.turning = 0f; d.down = .24f; d.face = 1 + (d.face + Random.Range(0, 5)) % 6;
                            GameAudio.Action(GameAudio.Cue.BossLand, e.body.x, 1.5f);
                            GameAudio.Action(GameAudio.Cue.Dice, d.x, 1.15f);
                            FxClip.Play("land-dust", OnBody(1.15f, 0f), e.body.SortingOrder + 1, width: .9f, share: true);
                        }
                    }
                    if (d.turning is >= 0f and < .5f) { e.anim.Hold(clip, 1); all = false; }
                    if (d.down < DieShows) all = false;
                }
                if (!all) return false;
                foreach (var d in dice) if (d.fade < 0f && !d.read) { d.read = true; LastFace = d.face; results.Enqueue(d.face); }
                Recover(.12f);
                return true;
            }

            internal override void RecoverPose(float done)
            {
                var clip = e.moveClip;
                switch (e.bossMove.id)
                {
                    case "throw": e.anim.Hold(clip, 8); break;
                    case "collect": e.anim.Hold(done < .3f ? clip : e.idle, done < .3f ? 8 : 0); break;
                    case "sweep": case "wheel": e.anim.Hold(clip, done < .7f ? 5 + (int)(done * 9f) % 4 : 0); break;
                    case "cheat": e.anim.Hold(clip, done < .6f ? 7 : done < .8f ? 1 : 0); break;
                    default: e.anim.Hold(clip, done < .5f ? clip.FrameCount - 1 : 0); break;
                }
                if (done > .4f) foreach (var d in dice) if (d.read && d.fade < 0f && e.bossMove.id != "throw") d.fade = 0f;
            }

            // -------------------------------------------------------------- the wheel
            /// Which pair of its sectors (0-2; opposite sectors are one pair) a place on the floor lies on, -1 off the wheel.
            internal int PairAt(float x, float depth)
            {
                float u = FloorDecal.Across(wheelX, wheelD, x, depth) / WheelHalf, v = (depth - wheelD) / WheelDeep;
                if (u * u + v * v > 1f) return -1;
                return Mathf.FloorToInt(Mathf.Repeat(Mathf.Atan2(u, v) / (Mathf.PI * 2f) + 1f / 12f, 1f) * 6f) % 3;   // clockwise from the back, a sector's middle there
            }
            static float WheelDeep => (DepthBody.MaxDepth - DepthBody.MinDepth) * .5f + .35f;

            void DrawWheel(float progress, bool hits)
            {
                if (!wheel) return;
                FloorDecal.Place(wheel, SpriteFactory.Kind.ThreatWheel, wheelX, wheelD, WheelHalf, WheelDeep);
                wheel.sortingOrder = DepthBody.Order(DepthBody.MaxDepth) - 9;
                // the clock in the alpha as for every warning, the pair that is safe in the green (the shader reads both)
                wheel.color = new Color(1f, .1f + .4f * safe, 1f, hits ? 1f : Mathf.Lerp(.36f, .9f, progress));
                wheel.enabled = true;
            }

            void WheelTick(float dt, int dmg)
            {
                e.anim.Hold(e.moveClip, 5 + (int)(clock / .2f) % 4);   // leans on his cane in the middle of it
                if (beat >= WheelBeats) { if (wheel && clock > wheelT + .3f) Drop(ref wheel); return; }
                float len = beat == 0 ? WheelFirst : WheelBeat, left = wheelNext - clock;
                if (left > 0f)
                {
                    bool after = beat > 0 && len - left < .2f;   // the last one still burns
                    if (!after) DrawWheel(1f - left / len, false);
                    if (after && len - left + dt >= .2f) safe = (safe + 1) % 3;   // and the safe pair has moved on
                    return;
                }
                wheelT = clock; wheelNext = clock + WheelBeat; beat++;
                DrawWheel(1f, true);
                GameAudio.Action(GameAudio.Cue.GroundSlam, wheelX, 1f + beat * .05f);
                GameFeel.Shake(.16f, .15f);
                for (int s = 0; s < 6; s++)
                {
                    if (s % 3 == safe) continue;
                    for (int i = 0; i < 2; i++)
                    {
                        float a = (s * 60f + Random.Range(-17f, 17f)) * Mathf.Deg2Rad, r = i == 0 ? .42f : .8f;
                        float x = wheelX + Mathf.Sin(a) * r * WheelHalf, d = ClampD(wheelD + Mathf.Cos(a) * r * WheelDeep);
                        FxClip.Play("ground-fire", Floor(x, d), DepthBody.Order(d) + 1, width: Random.Range(1.3f, 1.9f), flip: Random.value < .5f, seconds: Random.Range(.45f, .65f), fade: .2f, share: true);
                    }
                }
                burnt.Clear(); burntSummons.Clear();
                var all = new AttackFootprint(wheelX, wheelD, WheelHalf * 1.12f, WheelDeep, SpriteFactory.Kind.ThreatBox);
                if (e.level) foreach (var h in e.level.Heroes) if (h) { int at = PairAt(h.X, h.Depth); if (at < 0 || at == safe) burnt.Add(h); }
                foreach (var s in Summon.All) if (s) { int at = PairAt(s.X, s.Depth); if (at < 0 || at == safe) burntSummons.Add(s); }
                e.StrikeArea(all, dmg, false, 0f, burnt, burntSummons);
                if (e.level && beat < WheelBeats)
                    foreach (var h in e.level.Heroes)   // off the wheel: his chips
                        if (LanWorld.Available(h) && PairAt(h.X, h.Depth) < 0) ChipCircle(h.X, h.Depth, .15f, Move("chips"), dmg);
            }

            internal override void EndMove() { chips.Clear(); Drop(ref wheel); }

            internal override void End()
            {
                foreach (var d in dice) Remove(d);
                dice.Clear(); results.Clear();
                foreach (var l in lying) Drop(ref l.sr);
                lying.Clear();
            }
        }
    }
}
