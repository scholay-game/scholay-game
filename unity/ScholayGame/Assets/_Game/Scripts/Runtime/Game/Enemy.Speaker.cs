using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 议长 (首领画像 第 5 章, 主创 12-21): a crocodile that makes up the rules of the house as it goes.
    /// - 敲槌立规 (gavel): the gavel comes down, signs drop on their chains and one rule holds for RuleSeconds: 肃静 (footprints on
    ///   the floor: whoever jumps gets a gavel on the head), 表决 (hands: the half of the chamber with more members in it is
    ///   voted down) or 休会 (nothing hurts it while members come in; sometimes it is over at once).
    /// - 甩尾 (turns its back first), 议事槌 (gavels from the ceiling), 死亡翻滚 (on all fours, jaws open: bites hold and rolls, keys
    ///   struggle free; it misses who stepped aside).
    /// - 弹劾 (impeach), once at ImpeachAt: rows of gavels cross the chamber, one lane open and it shifts; nothing hurts it meanwhile.
    /// - 假投降, once at SlyAt: sits down with its hands up, as beaten. Its eyes narrow, its hands sink, it bites.
    public partial class Enemy
    {
        internal sealed class SpeakerKit : BossKit
        {
            internal const float RuleSeconds = 8f, ImpeachAt = .5f, SlyAt = .2f, RollSeconds = 1.5f, SlySeconds = 3f;
            internal const int StrugglesToFree = 6, Seats = 3;
            const float ArtPixel = .02f, RollSpeed = 3.4f, Warn = 1f, Locks = .56f, Half = 1.25f, Deep = .5f, Chamber = 10.5f;
            const string Gavel = "spk-gavel", Broken = "spk-gavel-break", Splinters = "gavel-break";

            internal enum House { None, Silence, Vote, Recess }
            internal House Rule { get; private set; }
            internal float RuleLeft { get; private set; }
            internal int Votes { get; private set; }
            internal int Condemned { get; private set; }             // the half the last vote went against: -1 left, 1 right
            internal bool Impeaching => Doing("impeach") && e.State is EnemyState.Windup or EnemyState.Strike;
            internal bool Adjourned => Doing("recess") && e.State == EnemyState.Strike;
            internal bool Pretending => sly && Fallen;
            internal PlayerController Bitten => held;
            /// For checks: the next rule, and what is still to come.
            internal House ForceRule;
            internal void Held(bool impeach, bool slyness) { impeached = impeach; surrendered = slyness; }

            House lastRule; int nextVote; float homeX;
            readonly Dictionary<PlayerController, float> called = new();
            sealed class Over { internal Hazard mark; internal PlayerController hero; }
            readonly List<Over> over = new();
            sealed class Sign { internal SpriteRenderer sr; internal float x, y, v, swing, lean; }
            readonly List<Sign> signs = new(); float signsAt;
            readonly List<Enemy> seats = new();
            bool impeached, surrendered, sly, early;
            PlayerController held; float rolled; int row, rows, gap; float nextRow, sitNext, tick;

            float Left => Mathf.Max(e.minX, homeX - Chamber);
            float Right => Mathf.Min(e.maxX, homeX + Chamber);
            float Middle => (Left + Right) * .5f;
            int Members { get { seats.RemoveAll(s => !s || !s.Living); return seats.Count; } }

            internal override bool Untouchable => Impeaching;
            internal override bool Unseen(BossMove m) => m.id != "tail";
            internal override int Hit(in HitInfo info)
            {
                if (!Adjourned) return info.damage;
                if (tick <= 0f) { tick = .12f; GameAudio.Action(GameAudio.Cue.StoneTick, e.body.x, .7f); }
                return -1;
            }
            internal override float Rest => e.bossMove.id switch { "gavel" => .5f, "roll" => 1.15f, "impeach" => 1.3f, "recess" => .5f, _ => .7f };
            internal override float Wait => Low(ImpeachAt) ? .8f : 1.05f;

            // -------------------------------------------------------------- all the time
            internal override void Tick(float dt)
            {
                if (homeX == 0f) homeX = Mathf.Clamp(e.body.x, e.minX + 6f, e.maxX - 6f);
                TickDrops(); tick -= dt;
                TickSigns(dt);
                if (held && (!held.IsAlive || !Doing("roll") || e.State != EnemyState.Strike)) LetGo(.4f);
                for (int i = over.Count - 1; i >= 0; i--)
                {   // it hangs over the hero until it falls
                    var o = over[i];
                    if (!o.mark || o.mark.WentOff || !o.hero) { over.RemoveAt(i); continue; }
                    if (o.mark.Warns(out _, out float left, out _) && left > Locks) o.mark.MoveTo(ClampX(o.hero.X), ClampD(o.hero.Depth));
                }
                if (Rule == House.None || e.hp <= 0) return;
                RuleLeft -= dt;
                if (Rule == House.Silence) Hush(dt);
                else if (Rule == House.Vote && nextVote < 2 && RuleSeconds - RuleLeft > (nextVote == 0 ? 2.6f : 6.2f)) { nextVote++; Count(); }
                if (RuleLeft <= 0f && Rule != House.Recess) Repeal();
            }

            void Hush(float dt)
            {
                if (!e.level) return;
                foreach (var h in e.level.Heroes)
                {
                    if (!h || !h.IsAlive) continue;
                    called.TryGetValue(h, out float wait); called[h] = wait -= dt;
                    if (wait > 0f || h.Gripped || h.Body.height < .25f || RuleLeft < .2f) continue;
                    called[h] = 1.2f;
                    over.Add(new Over { hero = h, mark = Drops(h.X, h.Depth, Half, Deep, Warn, e.attackDamage + 2, Gavel, Broken, Splinters, GameAudio.Cue.GavelDrop, 1.5f) });
                    GameAudio.Action(GameAudio.Cue.BossWarn, h.X, 1.2f);
                }
            }

            /// Hands counted: the half with more members is voted down.
            void Count()
            {
                int left = 0, right = 0; float mid = Middle; Members.ToString();
                foreach (var s in seats) if (s.X < mid) left++; else right++;
                int side = left > right ? -1 : right > left ? 1 : e.target && e.target.X < mid ? -1 : 1;
                Votes++; Condemned = side;
                GameAudio.Action(GameAudio.Cue.Gavel, mid + side * 4f, 1.25f);
                float a = side < 0 ? Left : mid, b = side < 0 ? mid : Right; int cols = Mathf.Max(2, Mathf.RoundToInt((b - a) / 2.5f)); float step = (b - a) / cols;
                for (int c = 0; c < cols; c++)
                    for (int r = 0; r < 3; r++)
                        Drops(a + (c + .5f) * step + (r % 2 == 0 ? .25f : -.25f) + Random.Range(-.16f, .16f), 1f + 2f * r + Random.Range(-.14f, .14f), step * .56f, 1.02f, 1.15f, e.attackDamage + 4, Gavel, Broken, Splinters, GameAudio.Cue.GavelDrop, 1.8f, Random.Range(0f, .22f));
            }

            void Lay(House rule)
            {
                Rule = lastRule = rule; RuleLeft = RuleSeconds; nextVote = 0; called.Clear();
                Shade(rule == House.Silence ? new Color(.36f, .03f, .03f, .3f) : rule == House.Vote ? new Color(.36f, .24f, .03f, .28f) : new Color(.1f, .11f, .13f, .4f), RuleSeconds);
                int n = Mathf.Max(1, Mathf.RoundToInt((Right - Left) / 9f)); signsAt = PaintedRoom.RoomBottom + 9f;
                for (int i = 0; i < n; i++)
                {
                    var sr = e.Piece("Speaker's sign", "spk-board", (int)rule - 1);
                    sr.sortingOrder = DepthBody.Order(DepthBody.MaxDepth) - 6;
                    signs.Add(new Sign { sr = sr, x = Mathf.Lerp(Left, Right, (i + .5f) / n) + Random.Range(-1.2f, 1.2f), y = signsAt + 4.4f + Random.Range(0f, 1.6f), swing = Random.Range(3.2f, 4.2f), lean = Random.Range(3f, 6f) * (Random.value < .5f ? -1f : 1f) });
                }
                GameAudio.Action(GameAudio.Cue.RopeDrop, e.body.x, .8f);
                if (rule == House.Vote) for (int i = Members; i < 2; i++) Seat(i);
            }
            void Repeal()
            {
                Rule = House.None; RuleLeft = 0f;
                foreach (var s in signs) s.v = 1f;   // drawn up again
            }
            void TickSigns(float dt)
            {
                for (int i = signs.Count - 1; i >= 0; i--)
                {
                    var s = signs[i];
                    if (Rule == House.None && s.v > 0f)
                    {
                        s.v += 14f * dt; s.y += s.v * dt;
                        if (s.y > signsAt + 5f) { Drop(ref s.sr); signs.RemoveAt(i); continue; }
                    }
                    else if (s.y > signsAt || s.v < -.4f)
                    {   // it drops to the end of its chain and jerks
                        s.v -= 30f * dt; s.y += s.v * dt;
                        if (s.y <= signsAt) { s.y = signsAt; if (s.v < -3f) s.lean *= 1.5f; s.v = -s.v * .22f; if (s.v < .9f) s.v = 0f; }
                    }
                    s.lean *= Mathf.Exp(-.35f * dt);
                    // the chains run up out of the picture: it swings from up there
                    float a = s.lean * Mathf.Sin(Time.time * s.swing + i) * Mathf.Deg2Rad * .35f; const float chain = 5.4f;
                    s.sr.transform.position = new Vector3(s.x + Mathf.Sin(a) * chain, s.y + (1f - Mathf.Cos(a)) * chain + 3.2f, 0f);
                    s.sr.transform.rotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                }
            }

            /// A member comes in and takes a seat: one side of the chamber, then the other.
            void Seat(int i)
            {
                if (!e.level) return;
                float side = (seats.Count + i) % 2 == 0 ? -1f : 1f;
                var m = e.level.SpawnMinion(Mathf.Clamp(Middle + side * Random.Range(3.4f, 7f), Left + 1f, Right - 1f), Random.Range(DepthBody.MinDepth + .6f, DepthBody.MaxDepth - .6f));
                if (m) { seats.Add(m); FxBurst.Play("boss-dust", Floor(m.X, m.Depth), DepthBody.Order(m.Depth) + 1, share: true, tint: new Color(.52f, .43f, .34f)); }
            }

            // -------------------------------------------------------------- choosing
            internal override void Phases(float dt)
            {
                if (Fallen || !Free) return;
                if (!surrendered && Low(SlyAt)) { surrendered = true; Surrender(); return; }
                if (!impeached && Low(ImpeachAt)) { impeached = true; e.BeginBossMove(Move("impeach")); }
            }
            internal override bool May(BossMove m, float adx) => m.id switch
            {
                "gavel" => Rule == House.None && Falling == 0,
                "gavels" => Rule != House.Vote && Falling == 0,
                "tail" => Rule != House.Recess,
                "roll" => adx > .4f,
                _ => true
            };
            internal override float Weight(BossMove m, float adx) => m.id switch { "gavel" => 1.6f, "tail" => 2.6f, "roll" => e.Greedy(adx) ? 2.4f : adx < 3.4f ? 1.4f : .7f, _ => 1f };
            internal override bool Drift(float dt) => Near(out _) && Keep(1.6f, 6f, .85f, dt);   // it lets the hero come up to it: the tail is for that

            // -------------------------------------------------------------- winding up
            internal override void Start(BossMove m, float windup, int dmg)
            {
                float tx = e.target ? e.target.X : e.body.x + e.facing * 4f, td = e.target ? e.target.Depth : e.body.depth;
                Turn(tx - e.body.x, 0f);
                switch (m.id)
                {
                    case "gavel": e.BeginWindupSound(GameAudio.Cue.WindupHeavy, .8f); break;
                    case "gavels":
                    {   // one over the hero, the others round about, a beat apart
                        int n = Low(ImpeachAt) ? 5 : 3;
                        for (int i = 0; i < n; i++)
                            Drops(i == 0 ? tx : tx + Random.Range(-4.2f, 4.2f), i == 0 ? td : Random.Range(DepthBody.MinDepth + .4f, DepthBody.MaxDepth - .4f), m.radius, m.depthHalf, windup + .35f, dmg,
                                  Gavel, Broken, Splinters, GameAudio.Cue.GavelDrop, 1.5f, i * .16f);
                        e.BeginWindupSound(GameAudio.Cue.WindupHeavy);
                        break;
                    }
                    case "roll":
                        e.WarnForward(3.2f, .34f, 1.5f, .7f, TeleRed);
                        e.BeginWindup(null, true);
                        GameAudio.Action(GameAudio.Cue.CrocGrowl, e.body.x);
                        break;
                    case "tail":
                        e.ShowTele(new AttackFootprint(e.body.x, e.body.depth, m.radius, m.depthHalf, SpriteFactory.Kind.ThreatEllipse), TeleOrange);
                        e.BeginWindup(GameAudio.Cue.WindupHeavy, true);
                        break;
                    case "impeach":
                        row = 0; gap = Random.Range(0, 3); nextRow = 0f; rows = 0;
                        if (Rule != House.None) Repeal();
                        Shade(new Color(.3f, .03f, .05f, .34f), windup + 7f);
                        e.BeginWindupSound(GameAudio.Cue.BossEnrage);
                        break;
                    case "recess": sitNext = .3f; early = Random.value < .35f; break;
                }
            }
            internal override void Windup(float dt)
            {
                switch (e.bossMove.id)
                {
                    case "gavel": case "impeach": e.anim.Hold(e.moveClip, Mathf.Min(3, (int)(Done * 4.2f))); break;
                    case "gavels": e.anim.Hold(e.moveClip, Mathf.Min(3, (int)(Done * 4f))); break;
                    case "roll": e.anim.Hold(e.moveClip, Done < .25f ? 0 : 1); break;
                    case "tail": e.anim.Hold(e.moveClip, Mathf.Min(StrikeFrame(e.moveClip) - 1, (int)(Done * StrikeFrame(e.moveClip)))); e.markedArea.Draw(e.tele, e.warningColor, Done); break;
                    default: e.anim.Hold(e.moveClip, 0); break;
                }
            }

            // -------------------------------------------------------------- doing it
            internal override void Strike(int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "gavel": e.timer = .5f; Knock(); Lay(Next()); break;
                    case "gavels": e.timer = .3f; Knock(); break;
                    case "tail":
                        e.timer = .28f; e.HitMarkedArea(dmg, true, fist: true); e.HideTele();
                        GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .7f); GameFeel.Quake(e.body.x, .28f, .2f);
                        for (int i = 0; i < 4; i++)
                        {   // dust where the tail has passed: behind it, round to the front
                            float far = new[] { -2.4f, -1.1f, .9f, 2.3f }[i], deep = new[] { .1f, -.65f, -.7f, -.15f }[i];
                            FxBurst.Play("boss-dust", Floor(e.body.x + e.facing * far, ClampD(e.body.depth + deep)), e.body.SortingOrder + (i == 0 ? -1 : 3), left: e.facing < 0f, share: true, tint: new Color(.52f, .43f, .34f));
                        }
                        break;
                    case "roll":
                        e.timer = .34f; rolled = 0f;
                        GameAudio.Action(GameAudio.Cue.CrocSnap, e.body.x);
                        break;
                    case "impeach": e.timer = 30f; Knock(); break;
                    case "recess": e.timer = 30f; break;
                }
            }
            /// The gavel hits the block.
            void Knock()
            {
                GameAudio.Action(GameAudio.Cue.Gavel, e.body.x); GameFeel.Quake(e.body.x, .26f, .2f);
                FxBurst.Play("boss-dust", OnBody(1.5f, .1f), e.body.SortingOrder + 1, left: e.facing < 0f, share: true, tint: new Color(.52f, .43f, .34f));
            }
            House Next()
            {
                if (ForceRule != House.None) { var f = ForceRule; ForceRule = House.None; return f; }
                if (lastRule == House.None) return Random.value < .6f ? House.Silence : House.Vote;
                float s = lastRule == House.Silence ? 0f : 1f, v = lastRule == House.Vote ? 0f : 1f, r = lastRule == House.Recess ? 0f : .55f, at = Random.value * (s + v + r);
                return at < s ? House.Silence : at < s + v ? House.Vote : House.Recess;
            }

            internal override bool StrikeTick(float dt, int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "gavel":
                        e.anim.Hold(e.moveClip, clock < .1f ? 4 : 5 + (int)(clock / .13f) % 3);
                        if (e.timer > 0f) return false;
                        if (Rule == House.Recess) { e.BeginBossMove(Move("recess")); return true; }
                        return false;
                    case "gavels": e.anim.Hold(e.moveClip, 4 + Mathf.Min(2, (int)(clock / .1f))); return false;
                    case "tail": e.anim.Hold(e.moveClip, Mathf.Min(e.moveClip.FrameCount - 1, StrikeFrame(e.moveClip) + (int)(clock / .09f))); return false;
                    case "recess": return RecessTick(dt);
                    case "impeach": return ImpeachTick(dt, dmg);
                    case "roll": return RollTick(dt, dmg);
                }
                return false;
            }
            internal override void RecoverPose(float done)
            {
                switch (e.bossMove.id)
                {
                    case "gavel": e.anim.Hold(e.moveClip, 8); break;
                    case "impeach": case "roll": if (done < .55f) e.anim.Hold(e.assetsRef.Clip("speaker-biteroll"), done < .3f ? 8 : 0); else e.anim.Hold(e.idle, (int)(done * 8f)); break;
                    case "recess": e.anim.Hold(e.idle, (int)(done * 7.9f)); break;
                    default: base.RecoverPose(done); break;
                }
            }

            bool RecessTick(float dt)
            {
                e.anim.Hold(e.moveClip, (int)(clock / .16f) % e.moveClip.FrameCount);
                if (clock > sitNext && Members < Seats && RuleLeft > 1f) { sitNext = clock + 2.5f; Seat(0); }
                if (!(early ? clock > 2f : RuleLeft <= 0f)) return false;
                early = false; Repeal(); GameAudio.Action(GameAudio.Cue.Recess, e.body.x, 1.1f); Shade(Color.clear, .1f);
                Recover(.5f);
                return true;
            }

            // -------------------------------------------------------------- 死亡翻滚
            bool RollTick(float dt, int dmg)
            {
                var clip = e.moveClip;
                if (!held)
                {
                    e.anim.Hold(clip, clock < .1f ? 1 : clock < .22f ? 2 : 3);
                    if (rolled <= 0f)
                    {
                        e.body.x = ClampX(e.body.x + e.facing * 9.4f * dt);
                        if (Reach(out var caught) && caught.Grip()) { held = caught; clock = 0f; e.timer = 1f; GameAudio.Action(GameAudio.Cue.HookBite, e.body.x, .8f); GameFeel.Quake(e.body.x, .2f, .15f); return false; }
                    }
                    if (e.timer > 0f) return false;
                    GameAudio.Action(GameAudio.Cue.CrocSnap, e.body.x, 1.15f);   // on nothing
                    Recover(1.3f);
                    return true;
                }
                e.timer = 1f; rolled += dt;
                float turn = rolled / .44f; int f = 4 + (int)(turn * 4f) % 4;
                if (rolled < .14f) f = 3;
                e.anim.Hold(clip, f);
                e.body.x = ClampX(e.body.x + e.facing * RollSpeed * dt);
                if ((int)(rolled / .22f) != (int)((rolled - dt) / .22f)) FxBurst.Play("boss-dust", Floor(e.body.x - e.facing * .6f, e.body.depth), e.body.SortingOrder - 1, left: e.facing > 0f, share: true, tint: new Color(.52f, .43f, .34f));
                if ((int)(turn) != (int)((rolled - dt) / .44f)) { GameAudio.Action(GameAudio.Cue.GroundSlam, e.body.x, 1.2f); GameFeel.Shake(.14f, .1f); }
                var p = f switch { 3 => new Vector2(237f, 228f), 4 => new Vector2(218f, 173f), 5 => new Vector2(218f, 186f), 6 => new Vector2(230f, 211f), _ => new Vector2(224f, 160f) };
                var at = OnBody((p.x - 128f) * ArtPixel, (252f - p.y) * ArtPixel);
                held.GripAt(at.x, Mathf.Max(DepthBody.MinDepth, e.body.depth - .05f), at.y - DepthBody.ScreenY(e.body.depth) - .75f, f is 4 or 5 ? e.facing : -e.facing);
                if (held.Struggles >= StrugglesToFree) { LetGo(.6f); GameAudio.Action(GameAudio.Cue.CrocSnap, e.body.x, 1.2f); Recover(1.3f); return true; }
                if (rolled < RollSeconds) return false;
                var hero = held; LetGo(0f);
                hero.TakeHit(dmg, e.body.x - e.facing * 3f, true, e);
                hero.TossUp(5f); hero.Fling(e.facing * 8f);
                GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .7f); GameFeel.Quake(e.body.x, .24f, .2f);
                Recover(1.15f);
                return true;
            }
            bool Reach(out PlayerController hero)
            {
                hero = null;
                bool In(PlayerController h) => LanWorld.Available(h) && !h.Invulnerable && !RhinoMachines.Aloft(h) && h.Body.height < AttackFootprint.ClearHeight && Mathf.Abs(h.Depth - e.body.depth) < .7f &&
                    (h.X - e.body.x) * e.facing > -.2f && (h.X - e.body.x) * e.facing < 3f;
                if (e.level) { foreach (var h in e.level.Heroes) if (h && In(h)) { hero = h; return true; } return false; }
                if (e.target && In(e.target)) hero = e.target;
                return hero;
            }
            void LetGo(float safe) { if (held) held.Ungrip(safe); held = null; }

            // -------------------------------------------------------------- 弹劾
            readonly int[] was = new int[64];
            const float RowEvery = .34f, RowWarn = .95f;
            bool ImpeachTick(float dt, int dmg)
            {
                // it rolls about the middle of the chamber meanwhile
                int cols = Mathf.Max(5, Mathf.RoundToInt((Right - Left) / 2.3f)); float step = (Right - Left) / cols;
                e.anim.Hold(e.assetsRef.Clip("speaker-biteroll"), 4 + (int)(clock / .12f) % 4);
                e.body.x = Mathf.MoveTowards(e.body.x, Middle + Mathf.Sin(clock * 1.7f) * 2.6f, 4.5f * dt);
                if (clock >= nextRow && rows < 2 * cols + 3)
                {
                    nextRow += RowEvery;
                    int pass = rows < cols ? 0 : 1, c = pass == 0 ? rows : rows - cols - 3;   // a breath between the two
                    rows++;
                    if (c >= 0 && c < cols)
                    {
                        if (pass == 0) { if (c % 3 == 2) gap = gap == 1 ? (Random.value < .5f ? 0 : 2) : 1; if (c < was.Length) was[c] = gap; }   // the open lane moves over by one
                        else if ((gap == 1) == (was[Mathf.Min(cols - 1 - c, was.Length - 1)] == 1)) gap = gap == 1 ? (Random.value < .5f ? 0 : 2) : 1;   // and on the way back it is not where it was: nobody stands through both
                        float x = pass == 0 ? Left + (c + .5f) * step : Right - (c + .5f) * step;
                        for (int lane = 0; lane < 3; lane++)
                            if (lane != gap) Drops(x + Random.Range(-.15f, .15f), LaneCentre(lane), step * .55f, .95f, RowWarn, dmg, Gavel, Broken, Splinters, GameAudio.Cue.GavelDrop, 1.6f, Random.Range(0f, .08f));
                    }
                }
                row = rows;
                if (rows < 2 * cols + 3 || Falling > 0) return false;
                Recover(1.4f);
                return true;
            }
            /// The lane the next row leaves open.
            internal int OpenLane => gap;
            internal int Rows => row;

            // -------------------------------------------------------------- 假投降
            void Surrender()
            {
                sly = true;
                if (Rule != House.None) Repeal();
                Fall("sly", 3, 4, .5f, SlySeconds, .85f, false, .3f);
            }
            protected override void Landed()
            {
                if (!sly) { base.Landed(); return; }
                GameAudio.Action(GameAudio.Cue.GroundSlam, e.body.x, 1.1f);   // no stars: it sat down by itself
            }
            protected override void Rising() { if (sly) GameAudio.Action(GameAudio.Cue.CrocGrowl, e.body.x, .85f); }
            protected override void Risen()
            {
                if (!sly) return;
                sly = false;
                e.StartBoss(Move("roll"), .5f);
            }

            internal override void EndMove() { LetGo(.3f); if (Rule == House.Recess && Doing("recess")) Repeal(); }
            internal override void End()
            {
                LetGo(.3f); Rule = House.None; sly = false;
                for (int i = 0; i < signs.Count; i++) Drop(ref signs[i].sr);
                signs.Clear(); over.Clear();
            }
        }
    }
}
