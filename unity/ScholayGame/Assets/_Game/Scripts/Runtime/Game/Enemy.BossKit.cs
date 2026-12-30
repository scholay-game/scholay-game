using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// What a boss does that no other does (首领画像, 主创 12-21), from 狄罚 on: one BossKit of its own per boss, in a file of
    /// its own (Enemy.Difa.cs, ...), so that Enemy asks the kit at one set of places instead of knowing every boss.
    /// 王子 and the two pupas came before it and keep their own hooks.
    /// A move of BossMoveKind.Own is the kit's from its wind-up to its recovery (Start, Windup, StrikeTick, RecoverPose);
    /// the shared kinds (Bite, Charge, Slam, ...) in its list run as for every boss.
    public partial class Enemy
    {
        BossKit kit;

        /// For checks: what this boss's kit is, as its own type.
        internal T Kit<T>() where T : class => kit as T;
        /// Its head, or that of something of it, stands behind this part of the screen (LevelHud's boss bar).
        internal bool HeadBehind(Rect at) => view && view.Head(out var head) && head.Overlaps(at) || kit != null && kit.HeadBehind(at);
        /// The bar under a boss's own (LevelHud, and co-op guests through LanWorldView).
        internal float SecondBar => kit != null && hp > 0 ? kit.Second : 0f;
        internal void HoldAttacksOf(float seconds) => attackCd = seconds;

        static BossKit KitFor(string prefix) => prefix switch
        {
            "difa" => new DifaKit(),
            "eelbattery" => new EelKit(),
            "concierge" => new ConciergeKit(),
            "speaker" => new SpeakerKit(),
            "oathidol" => new OathIdolKit(),
            "baizhou" => new BaizhouKit(),
            "liger" => new LigerKit(),
            "mandrill" => new MandrillKit(),
            "tapirmech" => new TapirKit(),
            "apeknight" => new ApeKnightKit(),
            _ => null
        };

        internal abstract class BossKit
        {
            internal Enemy e;
            protected float clock;          // since the wind-up, then the strike, of the move going on began
            protected BossMove Move(string id) => System.Array.Find(e.bossDef.moves, m => m.id == id);
            protected bool Doing(string id) => e.bossMove != null && e.bossMove.id == id && e.State is EnemyState.Windup or EnemyState.Strike or EnemyState.Recover;
            protected bool Low(float share) => e.hp <= e.maxHp * share;
            protected float Done => e.windupTotal > 0f ? Mathf.Clamp01(1f - e.timer / e.windupTotal) : 1f;
            protected bool Free => e.State == EnemyState.Chase && e.body.height <= 0f && !e.Held;

            // ---- being hit
            internal virtual bool Untouchable => false;
            internal virtual bool OffStage => false;                    // out of everybody's picture: not drawn, no target for anything (Enemy.Vanished)
            internal virtual int Burn(int damage) => damage;            // a burn or a detonation: what of it is taken from its body; less than nothing: it did not reach it
            internal virtual bool PastEnds => false;                    // on his way out of the room or in again: the road barriers at its end do not hold him
            internal virtual int Hit(in HitInfo info) => info.damage;   // what of a blow reaches its body; below 0: nothing, it rings off
            internal virtual void Hurt(in HitInfo info) { }             // after it has
            // ---- all the time
            internal virtual void Tick(float dt) { }                    // also while a story card holds the fight
            internal virtual void Phases(float dt) { }                  // in place of the shared pressure phases
            internal virtual void Seat() { }                            // after its picture is set: what rides on it
            internal virtual bool Glow(out float glow, out Color colour) { glow = 0f; colour = Color.white; return false; }
            /// Enraged or changing its face: true if it shows that with something of its own.
            internal virtual bool Rage() => false;
            /// What it brings with it as it comes in (Enemy.ArriveFx); the same as Rage unless it says otherwise.
            internal virtual bool Arrive() => Rage();
            /// Something of it that has a head (讲解员's holograms) stands behind this part of the screen (world units).
            internal virtual bool HeadBehind(Rect at) => false;
            /// A second bar under its own (猿骑士's horse), 0–1; 0: it has none, or it is used up.
            internal virtual float Second => 0f;
            // ---- choosing and walking
            internal virtual float Wait => 1f;                          // the pause after a move, times this
            internal virtual int Pick(float adx) => -1;                 // this move and no other; -1: the usual weighted chance
            internal virtual bool May(BossMove m, float adx) => true;
            internal virtual float Weight(BossMove m, float adx) => 1f;
            internal virtual void Turn(float dx, float dt) { if (Mathf.Abs(dx) > .05f) e.facing = Mathf.Sign(dx); }
            internal virtual bool Drift(float dt) => false;             // true: it has moved in its own way
            // ---- a move of its own
            internal virtual bool Unseen(BossMove m) => true;           // its forward warning (WarnForward) is not drawn on the floor
            internal virtual bool Flashes(BossMove m) => true;          // the body flashes just before its wind-up ends; else the kit does it in the strike (FlashNow)
            internal virtual void Start(BossMove m, float windup, int dmg) { }
            internal virtual void Windup(float dt) { }
            internal virtual void Strike(int dmg) { }
            internal virtual bool StrikeTick(float dt, int dmg) => false;   // true: it has gone on to something else by itself
            internal virtual void RecoverPose(float done) => e.anim.Hold(e.moveClip, RecoverFrame(e.moveClip, done));
            internal virtual float Rest => .6f;
            internal virtual bool MoreBlows => false;                   // in the strike of a run of blows, with some still to come
            internal virtual void EndMove() { }                         // cut short or over: what the move had going
            internal virtual void End() { }                             // beaten or gone: everything of it

            internal void Begin(BossMove m, float windup, int dmg) { clock = 0f; Start(m, windup, dmg); }
            internal void WindupTick(float dt)
            {
                clock += dt; e.timer -= dt;
                Windup(dt);
                if (e.State != EnemyState.Windup || e.timer > 0f) return;
                e.BossMoves++; e.vx = 0f;
                e.State = EnemyState.Strike; clock = 0f;
                Strike(e.attackDamage + e.bossMove.bonus);
            }
            internal bool StrikeStep(float dt, int dmg) { clock += dt; return StrikeTick(dt, dmg); }

            protected void Recover(float seconds) { e.HideTele(); e.State = EnemyState.Recover; e.timer = e.recoverTotal = seconds; }

            // ---- the big opening: it falls in a clip of its own, lies open, gets up
            string fallClip; float fallClock, fallIn, lieFor, riseIn, beat; int lieFrom, lieTo; bool riseBack;
            internal bool Fallen { get; private set; }
            /// frames 0..lieFrom-1 of the clip take it down in `down` seconds, lieFrom..lieTo loop for `lie`, and it gets up
            /// in `up` (the same frames back, or the rest of the clip).
            protected void Fall(string clip, int lieFrom, int lieTo, float down, float lie, float up, bool back = true, float beat = .16f)
            {
                e.CancelAttack();
                fallClip = clip; this.lieFrom = lieFrom; this.lieTo = lieTo; fallIn = down; lieFor = lie; riseIn = up; riseBack = back; this.beat = beat;
                Fallen = true; fallClock = 0f; e.PoiseBreaks++;
                e.openingLeft = down + lie + .05f;
                e.Stats.Add(new[] { StatMod.Pct(Stat.DamageTaken, OpeningTaken - 1f) }, e.openingToken);
                e.State = EnemyState.Down; e.timer = 1f; e.vx = 0f; e.body.height = 0f;
                GameFeel.Blur(.15f); GameFeel.Quake(e.body.x, .3f, .25f);
                GameAudio.Action(GameAudio.Cue.BossBreak, e.body.x);
            }
            internal void FallTick(float dt)
            {
                float was = fallClock; fallClock += dt;
                var clip = e.assetsRef.Clip(e.clipPrefix + "-" + fallClip) ?? e.weak;
                if (fallClock < fallIn) { e.anim.Hold(clip, Mathf.Min(lieFrom - 1, (int)(fallClock / fallIn * lieFrom))); return; }
                if (was < fallIn) Landed();
                float lying = fallClock - fallIn;
                if (lying < lieFor) { e.anim.Hold(clip, lieFrom + (int)(lying / beat) % (lieTo - lieFrom + 1)); Lying(lying, dt); return; }
                if (lying - dt < lieFor) Rising();
                float k = (lying - lieFor) / riseIn;
                int last = clip ? clip.FrameCount - 1 : 0;
                if (!RisePose(Mathf.Min(k, .999f))) e.anim.Hold(clip, riseBack ? Mathf.Max(0, lieFrom - 1 - (int)(k * lieFrom)) : Mathf.Min(last, lieTo + 1 + (int)(k * (last - lieTo))));
                if (k < 1f) return;
                Fallen = false;
                e.State = EnemyState.Chase; e.attackCd = .7f;
                e.anim.Play(e.idle, true, false, true);
                Risen();
            }
            protected virtual void Landed()
            {
                GameAudio.Action(GameAudio.Cue.GroundSlam, e.body.x, .85f);
                FxClip.Play("land-dust", e.body.GroundPoint, e.body.SortingOrder + 1, width: 2f * e.visualScale, share: true);
                FxClip.Play("stun-stars", e.body.GroundPoint + Vector3.up * e.bodyHeight * .8f, e.body.SortingOrder + 6, width: 1.4f, loop: true, duration: lieFor, fade: .25f, follow: e.transform, share: true);
            }
            protected virtual void Lying(float lying, float dt) { }
            protected virtual void Rising() { }
            protected virtual bool RisePose(float k) => false;          // true: it gets up in a clip of its own
            protected virtual void Risen() { }

            // ---- the room's light sinks to a colour and comes back
            SpriteRenderer shade; float shadeLeft, shadeFor; Color shadeOf;
            protected void Shade(Color colour, float seconds) { shadeOf = colour; shadeLeft = shadeFor = seconds; }
            internal void ShadeTick(float dt)
            {
                if (shadeLeft <= 0f) return;
                if ((shadeLeft -= dt) <= 0f) { Drop(ref shade); return; }
                if (!shade)
                {
                    shade = WorldUtil.Rect(e.transform.parent, "Room dims", new Vector3(e.body.x, 0f, 0f), new Vector2(70f, 24f), Color.clear, DepthBody.Order(DepthBody.MaxDepth) - 20);
                    LanVisual.Track(shade);
                }
                var c = shadeOf; c.a *= Mathf.Clamp01(Mathf.Min((shadeFor - shadeLeft) / .2f, shadeLeft / .5f));
                shade.color = c;
            }
            internal void Close() { EndMove(); End(); heavies.Clear(); Fallen = false; shadeLeft = 0f; Drop(ref shade); }

            // ---- something heavy comes down on a place: plaster sifts onto the floor as wide as it will hit, then it falls
            protected const float FallFor = .4f;
            sealed class Heavy { internal Hazard mark; internal string clip, burst; internal float width; internal bool thrown; internal float x, depth; internal System.Action<float, float> lands; }
            readonly List<Heavy> heavies = new();
            protected int Falling => heavies.Count;
            /// `clip` falls onto it and goes to pieces as `breaks` (a clip as wide as the place), throwing off `burst`.
            protected Hazard Drops(float x, float depth, float half, float deep, float delay, int dmg, string clip, string breaks, string burst, GameAudio.Cue cue,
                                   float width, float startAfter = 0f, System.Action<float, float> lands = null)
            {
                var h = Hazard.On(e, new AttackFootprint(ClampX(x), ClampD(depth), half, deep, SpriteFactory.Kind.ThreatPlaster), delay, dmg, new Color(Random.value, 1f, 1f), 0f, true, startAfter);
                h.Blast = breaks; h.BlastLift = 0f; h.LandCue = cue;
                heavies.Add(new Heavy { mark = h, clip = clip, burst = burst, width = width, lands = lands, x = h.X, depth = h.Depth });
                return h;
            }
            protected void TickDrops()
            {
                for (int i = heavies.Count - 1; i >= 0; i--)
                {
                    var f = heavies[i];
                    if (f.mark && !f.mark.WentOff)
                    {
                        f.x = f.mark.X; f.depth = f.mark.Depth;
                        if (!f.thrown && f.mark.Warns(out _, out float left, out _) && left <= FallFor)
                        {
                            f.thrown = true;
                            var to = Floor(f.x, f.depth, .1f);
                            EnemyLob.Throw(e.transform.parent, to + new Vector3(Random.Range(-.5f, .5f), 10f, 0f), to, left, 0f, DepthBody.Order(f.depth) + 7, f.clip, f.width * DepthBody.Scale(f.depth), false);
                        }
                        continue;
                    }
                    heavies.RemoveAt(i);
                    if (!f.thrown || !e.Living) continue;
                    if (f.burst != null) FxBurst.Play(f.burst, Floor(f.x, f.depth, .15f), DepthBody.Order(f.depth) + 8, left: Random.value < .5f, share: true);
                    f.lands?.Invoke(f.x, f.depth);
                }
            }

            // ---- places
            protected float ClampX(float x) => Mathf.Clamp(x, e.minX, e.maxX);
            protected static float ClampD(float d) => Mathf.Clamp(d, DepthBody.MinDepth, DepthBody.MaxDepth);
            protected static Vector3 Floor(float x, float depth, float up = 0f) => new Vector3(x, DepthBody.ScreenY(depth) + up, 0f);
            /// A point of its picture (from its feet, facing right, in units of its idle clip) where it is now.
            protected Vector3 OnBody(float x, float y)
            {
                float k = e.visualScale * DepthBody.Scale(e.body.depth);
                return new Vector3(e.body.x + e.facing * x * k, DepthBody.ScreenY(e.body.depth) + e.body.height + y * k, 0f);
            }
            protected bool Near(out PlayerController hero)
            {
                hero = e.target;
                return hero && hero.IsAlive;
            }
            /// Keeps between `near` and `far` of the hero along the room; inside that it stands still.
            protected bool Keep(float near, float far, float speed, float dt)
            {
                var t = e.target; float dx = t.X - e.body.x, adx = Mathf.Abs(dx), side = dx >= 0f ? -1f : 1f;
                float want = adx < near ? t.X + side * (near + .4f) : adx > far ? t.X + side * (far - .4f) : e.body.x;
                want = Mathf.Clamp(want, e.minX + e.Girth, e.maxX - e.Girth);
                bool go = Mathf.Abs(want - e.body.x) > .15f;
                e.anim.Play(go ? e.move : e.idle);
                if (go) e.body.x = Mathf.MoveTowards(e.body.x, want, e.Stats.Get(Stat.MoveSpeed) * speed * dt);
                return true;
            }
        }

        /// A thing of a boss's own that is struck instead of it (狄罚's die in the air, ...): an unseen target that follows it.
        sealed class BossPart : IBlowTarget
        {
            Enemy target;
            readonly System.Func<ICombatant, HitInfo, bool> struck;
            readonly bool stops;
            internal BossPart(Enemy owner, float x, float depth, float halfWidth, float height, string label, System.Func<ICombatant, HitInfo, bool> struck, bool stops = false)
            {
                this.struck = struck; this.stops = stops;
                var go = new GameObject("Boss part");
                go.SetActive(false);
                go.transform.SetParent(owner.transform.parent, false);
                target = go.AddComponent<Enemy>();
                target.InitCage(this, x, depth, halfWidth, height, label);
                go.SetActive(true);
            }
            public bool Struck(ICombatant owner, in HitInfo info) => target && !info.tick && struck(owner, info);
            public bool LetsPast => !stops;
            internal Enemy Target => target;
            internal void At(float x, float depth, float height = 0f) { if (!target) return; target.body.x = x; target.body.depth = depth; target.body.height = height; target.body.Sync(); }
            internal void Gone() { if (target) Destroy(target.gameObject); target = null; }
        }
    }
}
