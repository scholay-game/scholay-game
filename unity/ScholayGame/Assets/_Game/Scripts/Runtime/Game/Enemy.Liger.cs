using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 狮虎兽 (首领画像 第 5 章 兽栏, 主创 12-21): a hunter that leaves the picture.
    /// - 绕行侧扑 (prowl): backs out of sight, snarling; for no telling how long it pads about out there. A shadow goes by; now and
    ///   then it is on the wrong side. The steps stop, and it comes from where they stopped.
    /// - 扑杀 (pounce): the same leap from where it stands. 撕咬 (bite): two to four blows, a snarl before each that follows.
    /// - 咆哮 (roar): shoves everyone away and hurts nobody.
    /// - The collar: every CalmFor seconds it turns red, and the beast is wilder and takes more. The first time it hunts (hunt):
    ///   HuntLeast to HuntMost leaps through the picture from both sides. Hit hard while it is red, the collar shorts: down for
    ///   ShortSeconds, twice a fight at most; the leak spreads just before it gets up.
    /// - Below StayAt it does not leave any more.
    public partial class Enemy
    {
        internal sealed class LigerKit : BossKit
        {
            internal const float CalmFor = 11f, RedFor = 6f, ShortSeconds = 2.5f, ShortShare = .012f, StayAt = .25f;
            internal const int HuntLeast = 5, HuntMost = 7, MostShorts = 2;
            const float Out = 13f, Flight = .46f, LeapHalf = 1.5f, LeapDeep = .75f, RoarReach = 9f;

            enum Prowl { Back, About, Still, Fly, Down }
            Prowl step; float stepClock;
            internal bool Red => red > 0f;
            internal bool Away { get; private set; }                    // out of the picture
            internal int Side { get; private set; }                     // the side it is on, or comes from: -1 left, 1 right
            internal bool Decoy { get; private set; }
            internal int Shorts { get; private set; }
            internal int Leaps { get; private set; }
            internal int Passes => passes;
            internal int Blows { get; private set; }
            internal override bool MoreBlows => Doing("bite") && Blows < wants;
            internal bool Hunting => Doing("hunt") && e.State is EnemyState.Windup or EnemyState.Strike;
            /// For checks: the next prowl's shadow lies (true) or not (false); the collar's next change now.
            internal bool? ForceDecoy; internal int? ForceBlows;
            internal void Calm(float seconds) { red = 0f; e.Stats.RemoveSource(this); calm = seconds; }
            internal void Hunted() { hunted = true; }

            internal override bool Unseen(BossMove m) => m.id == "bite";
            float red, calm = 8f, taken, shadowIn, aboutFor, pawAt; bool hunted, shorting;
            float fromX, fromD, toX, toD, flown; bool landed; int passes, wants;
            readonly HashSet<PlayerController> hit = new(); readonly HashSet<Summon> hitS = new();
            SpriteRenderer lamp, shadow, leak; float shadowClock, shadowFrom, shadowTo; bool shadowOn;

            LayeredClip Clip(string id) => e.assetsRef.Clip("liger-" + id);
            internal override bool Untouchable => Away;
            internal override float Wait => Red ? .55f : 1f;
            internal override float Rest => e.bossMove.id switch { "prowl" => .9f, "hunt" => 1.5f, "bite" => .75f, "roar" => .45f, _ => .8f };
            internal override bool Glow(out float glow, out Color colour) { glow = Red ? .018f : 0f;   // the lamp says it, not the coat
                 colour = new Color(1f, .2f, .1f); return Red; }
            internal override bool Rage() { Dust(3); return true; }
            void Dust(int n)
            {
                for (int i = 0; i < n; i++)
                {
                    float s = i % 2 == 0 ? 1f : -1f;
                    FxBurst.Play("boss-dust", Floor(e.body.x + s * (.9f + .55f * i), ClampD(e.body.depth + (i - 1) * .3f)), e.body.SortingOrder + (i == 1 ? -1 : 2), left: s < 0f, share: true, tint: new Color(.52f, .43f, .34f));
                }
            }

            // -------------------------------------------------------------- the collar
            internal override void Seat() => TickLamp();                            // after its body has moved, so the lamp never trails a frame behind
            internal override void Tick(float dt)
            {
                TickShadow(dt); TickLeak(dt);
                if (shorting && e.body.height < .3f && !Away && !Fallen) Short();
                if (Fallen || !e.Alive || e.hp <= 0) return;
                if (Red)
                {
                    if (!hunted || Hunting) return;                                // the hunt is on top of it
                    if ((red -= dt) <= 0f) { calm = CalmFor; taken = 0f; e.Stats.RemoveSource(this); GameAudio.Action(GameAudio.Cue.Collar, e.body.x, .7f); }
                    return;
                }
                if (Away || (calm -= dt) > 0f) return;
                red = RedFor; taken = 0f; shorting = false;
                e.Stats.Add(new[] { StatMod.Pct(Stat.DamageTaken, .25f), StatMod.Pct(Stat.MoveSpeed, .3f) }, this);
                GameAudio.Action(GameAudio.Cue.Collar, e.body.x); GameAudio.Action(GameAudio.Cue.LigerSnarl, e.body.x, .8f);
            }
            [System.Serializable] class LampFile { public LampClip[] clips; }
            [System.Serializable] class LampClip { public string id; public float[] x, y; }
            static Dictionary<string, LampClip> lamps;
            /// The lamp on its collar sits where the picture has it (Resources/LigerCollar.json, measured off the sheets).
            void TickLamp()
            {
                if (lamps == null)
                {
                    lamps = new Dictionary<string, LampClip>(); var t = Resources.Load<TextAsset>("LigerCollar");
                    if (t) foreach (var c in JsonUtility.FromJson<LampFile>(t.text).clips) lamps[c.id] = c;
                }
                var view = e.view; bool on = Red && view && view.clip && lamps.TryGetValue(view.clip.id, out _);
                if (!on) { if (lamp) lamp.enabled = false; return; }
                var at = lamps[view.clip.id]; int f = Mathf.Clamp(view.frame, 0, at.x.Length - 1);
                if (!lamp) { lamp = WorldUtil.Rect(e.transform.parent, "Liger's collar", Vector3.zero, Vector2.one, Color.white, 0); var d = FxClip.Get("lg-lamp"); if (d != null) lamp.sprite = d.frames[0]; LanVisual.Track(lamp); }
                lamp.enabled = at.x[f] >= 0f;
                float k = e.visualScale * DepthBody.Scale(e.body.depth);
                lamp.transform.position = OnBody(at.x[f], at.y[f]); lamp.transform.localScale = new Vector3(k * 1.7f, k * 1.7f, 1f);
                lamp.color = new Color(1f, 1f, 1f, .7f + .3f * Mathf.Sin(Time.time * 17f)); lamp.sortingOrder = e.body.SortingOrder + 1;
            }
            internal override void Hurt(in HitInfo info)
            {
                if (!Red || !hunted || Fallen || shorting || info.tick || Shorts >= MostShorts) return;
                taken += info.damage;
                if (taken < e.maxHp * ShortShare) return;
                shorting = true;                                        // in the air it goes on to where it lands
            }
            void Short()
            {
                shorting = false; Shorts++; red = 0f; calm = CalmFor; e.Stats.RemoveSource(this);
                GameAudio.Action(GameAudio.Cue.Collar, e.body.x, 1.3f);
                Spark(OnBody(1.2f, 2.3f), 3);
                Fall("shock", 3, 6, .3f, ShortSeconds, .45f, true, .15f);
            }
            void Spark(Vector3 at, int over) => FxClip.Play("eel-spark", at, e.body.SortingOrder + over, width: Random.Range(.9f, 1.5f), flip: Random.value < .5f, share: true);
            float leakOut;
            protected override void Lying(float lying, float dt)
            {
                leakOut = lying < ShortSeconds - .5f ? 1.25f : Mathf.Lerp(1.25f, LeakHalf, (lying - ShortSeconds + .5f) / .3f);
                if ((int)(lying / .5f) != (int)((lying - dt) / .5f)) Spark(OnBody(Random.Range(.6f, 1.6f), Random.Range(.5f, 1.2f)), 3);
                if (lying >= ShortSeconds - .6f && lying - dt < ShortSeconds - .6f)
                {   // it spreads: whoever is still at it had better go
                    GameAudio.Action(GameAudio.Cue.Collar, e.body.x, 1.6f);
                    var h = Hazard.On(e, new AttackFootprint(e.body.x, e.body.depth, LeakHalf, LeakDeep, SpriteFactory.Kind.ThreatEllipse), .6f, e.attackDamage, TeleOrange, 0f);
                    h.Blast = ""; h.LandCue = GameAudio.Cue.Collar;
                }
            }
            protected override void Rising() { leakOut = 0f; for (int i = 0; i < 3; i++) Spark(Floor(e.body.x + (i - 1.2f) * 1.5f, ClampD(e.body.depth + (i % 2 - .5f)), .2f), 2); }
            const float LeakHalf = 2.7f, LeakDeep = 1.25f;
            void TickLeak(float dt)
            {   // cracks of light on the floor under it
                if (!Fallen || leakOut <= 0f) { Drop(ref leak); return; }
                if (!leak) { leak = e.Piece("Liger's leak", "lg-leak", 0); leak.sortingOrder = 3; }
                float k = leakOut / 1.28f, flat = LeakDeep / LeakHalf * DepthBody.ScreenPerDepth(e.body.depth);
                leak.transform.position = Floor(e.body.x, e.body.depth); leak.transform.localScale = new Vector3(k, k * flat, 1f);
                leak.color = new Color(1f, 1f, 1f, .55f + .3f * Mathf.PerlinNoise(Time.time * 9f, 0f));
            }

            // -------------------------------------------------------------- the shadow that goes by
            void Pass(float from, float to) { shadowOn = true; shadowClock = 0f; shadowFrom = from; shadowTo = to; }
            void TickShadow(float dt)
            {
                if (!shadowOn) { Drop(ref shadow); return; }
                shadowClock += dt; const float Whole = 1.05f;
                var hero = e.target; if (shadowClock >= Whole || !hero) { shadowOn = false; Drop(ref shadow); return; }
                if (!shadow) { shadow = e.Piece("Liger's shadow", "lg-shadow", 0); shadow.sortingOrder = 1600; }
                var d = FxClip.Get("lg-shadow"); if (d != null) shadow.sprite = d.frames[(int)(shadowClock / .09f) % d.frames.Length];
                float k = shadowClock / Whole, x = shadowTo * shadowFrom < 0f ? Mathf.Lerp(shadowFrom, shadowTo, k) : Mathf.Lerp(shadowFrom, shadowTo, Mathf.Sin(k * Mathf.PI));
                shadow.transform.position = new Vector3(hero.X + x, RoomSpace.Bottom - .5f, 0f);
                shadow.transform.localScale = new Vector3((shadowTo > shadowFrom ? 1f : -1f) * 2.3f, 2.3f, 1f);
                shadow.color = new Color(1f, 1f, 1f, .72f * Mathf.Clamp01(Mathf.Min(k, 1f - k) * 6f));
            }

            // -------------------------------------------------------------- choosing
            internal override void Phases(float dt)
            {
                if (Fallen || !Free) return;
                if (Red && !hunted) { hunted = true; e.BeginBossMove(Move("hunt")); }
            }
            internal override bool May(BossMove m, float adx) => m.id switch { "prowl" => !Low(StayAt), "pounce" => adx > 3.4f, _ => true };
            internal override float Weight(BossMove m, float adx) => m.id switch { "prowl" => 1.6f, "bite" => Low(StayAt) ? 2.4f : 1.4f, "roar" => adx < 3.5f ? .8f : .3f, _ => 1f };

            // -------------------------------------------------------------- winding up
            internal override void Start(BossMove m, float windup, int dmg)
            {
                Turn(e.target ? e.target.X - e.body.x : e.facing, 0f);
                hit.Clear(); hitS.Clear(); landed = false; Away = false;
                switch (m.id)
                {
                    case "bite": wants = ForceBlows ?? Random.Range(2, 5); Blows = 0; Reach(); e.BeginWindup(GameAudio.Cue.WindupPounce, true); break;
                    case "roar": e.BeginWindup(GameAudio.Cue.WindupPounce, true); break;
                    case "pounce": e.BeginWindup(GameAudio.Cue.WindupPounce, true); break;
                    case "prowl": GameAudio.Action(GameAudio.Cue.LigerSnarl, e.body.x); break;
                    case "hunt": passes = 0; wants = Random.Range(HuntLeast, HuntMost + 1); GameAudio.Action(GameAudio.Cue.LigerRoar, e.body.x); e.BeginWindup(null, true); Shade(new Color(.16f, .02f, .02f, .34f), windup + wants * 1.05f + 1.5f); break;
                }
            }
            AttackFootprint Claws => new AttackFootprint(ClampX(e.body.x + e.facing * 2.1f), e.body.depth, 1.7f, .62f, SpriteFactory.Kind.ThreatEllipse);
            void Reach() => e.ShowTele(Claws, TeleRed);
            internal override void Windup(float dt)
            {
                switch (e.bossMove.id)
                {
                    case "bite": if (e.target && Done < .6f) { e.body.depth = Mathf.MoveTowards(e.body.depth, e.target.Depth, 1.6f * dt); Reach(); } Raise(Done); break;
                    case "roar": e.anim.Hold(e.moveClip, Mathf.Min(3, (int)(Done * 4f))); break;
                    case "pounce":
                        e.anim.Hold(Clip("attack-pounce"), 1 + Mathf.Min(4, (int)(Done * 5f)));
                        if (e.target && Done < .72f) { Aim(e.target.X, e.target.Depth); Turn(toX - e.body.x, 0f); }
                        Show(Done * .7f);
                        break;
                    case "prowl": e.anim.Hold(e.moveClip, Mathf.Min(1, (int)(Done * 2f))); break;
                    case "hunt": e.anim.Hold(Clip("roar"), Mathf.Min(8, (int)(Done * 9f))); if (Done > .45f && Done - dt / e.windupTotal <= .45f) { GameFeel.Quake(e.body.x, .3f, .5f); Dust(4); } break;
                }
            }
            /// The claw goes up, or both forepaws: the two blows it has.
            void Raise(float k) { bool claw = Blows % 2 == 0; e.anim.Hold(Clip(claw ? "swipe" : "attack"), claw ? 1 + Mathf.Min(2, (int)(k * 3f)) : Mathf.Min(4, (int)(k * 5f))); }
            AttackFootprint Mark => new AttackFootprint(toX, toD, LeapHalf, LeapDeep, SpriteFactory.Kind.ThreatEllipse);
            void Show(float k) { e.ShowTele(Mark, TeleRed); e.markedArea.Draw(e.tele, e.warningColor, k); }
            void Aim(float x, float depth) { toX = ClampX(x); toD = ClampD(depth); }

            // -------------------------------------------------------------- doing it
            internal override void Strike(int dmg)
            {
                e.timer = 30f;
                switch (e.bossMove.id)
                {
                    case "bite": Swing(dmg); break;
                    case "roar":
                        e.timer = 1f; GameAudio.Action(GameAudio.Cue.LigerRoar, e.body.x); GameFeel.Quake(e.body.x, .34f, .6f); GameFeel.Blur(.12f);
                        break;
                    case "pounce": Leap(e.body.x, e.body.depth); break;
                    case "prowl": Go(Prowl.Back); Side = e.target && e.target.X > e.body.x ? -1 : 1; break;
                    case "hunt": Side = e.facing > 0f ? 1 : -1; Leap(e.body.x, e.body.depth, true); break;   // straight out over the hero's head
                }
            }
            void Go(Prowl to) { step = to; stepClock = 0f; }
            float swing;
            void Swing(int dmg)
            {
                swing = 0f; e.hitHeroes.Clear(); e.hitSummons.Clear();
                e.ShowTele(Claws, TeleRed); e.HitMarkedArea(dmg, true, fist: Blows + 1 >= wants); e.HideTele(); Blows++;
                GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, (Blows % 2 == 1 ? .82f : .98f) + Random.Range(-.04f, .04f)); GameFeel.Shake(.16f, .12f);
            }
            internal override bool StrikeTick(float dt, int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "bite": return BiteTick(dt, dmg);
                    case "roar":
                        e.anim.Hold(e.moveClip, 4 + (int)(clock / .09f) % 4); e.timer = 1f - clock;
                        Shove(dt);
                        break;
                    case "pounce":
                        if (!Fly(dt, dmg)) break;
                        if (Random.value < (Red ? .7f : .4f)) { e.StartBoss(Move("bite"), .5f); return true; }
                        Recover(Rest); return true;
                    case "prowl": return ProwlTick(dt, dmg);
                    case "hunt": return HuntTick(dt, dmg);
                }
                return false;
            }
            bool BiteTick(float dt, int dmg)
            {
                // it follows through, then, if there is another, snarls and is on the hero again
                swing += dt; bool claw = Blows % 2 == 1; const float Through = .2f, Again = .46f;
                if (swing < Through) { e.anim.Hold(Clip(claw ? "swipe" : "attack"), (claw ? 4 : 5) + Mathf.Min(2, (int)(swing / .07f))); return false; }
                if (Blows >= wants) { Recover(Rest); return true; }
                if (swing - dt < Through) { GameAudio.Action(GameAudio.Cue.LigerSnarl, e.body.x, 1f + Blows * .08f); if (e.target) Turn(e.target.X - e.body.x, 0f); }
                float k = (swing - Through) / Again;
                if (e.target && k < .6f)
                {
                    float gap = Mathf.Abs(e.target.X - e.body.x); if (gap > 2f) e.body.x = ClampX(e.body.x + e.facing * Mathf.Min(6f * dt, gap - 2f));
                    e.body.depth = Mathf.MoveTowards(e.body.depth, e.target.Depth, 1.6f * dt);
                }
                Raise(k); Reach();
                if (k >= 1f) Swing(dmg);
                return false;
            }
            void Shove(float dt)
            {
                if (e.level) foreach (var h in e.level.Heroes)
                {
                    if (!h || !h.IsAlive || h.Gripped || h.Invulnerable) continue;
                    float dx = h.X - e.body.x, a = Mathf.Abs(dx); if (a > RoarReach) continue;
                    float push = 9f * (1f - a / (RoarReach + 3f)) * Mathf.Clamp01(1.15f - clock);
                    h.Body.x = Mathf.Clamp(h.X + (dx >= 0f ? 1f : -1f) * push * dt, LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX);
                }
                if ((int)(clock / .14f) == (int)((clock - dt) / .14f)) return;
                var at = Floor(e.body.x + e.facing * Random.Range(1.6f, 4.6f), ClampD(e.body.depth + Random.Range(-1.3f, 1.3f)), .1f);
                FxBurst.Play("boss-dust", at, DepthBody.Order(DepthBody.DepthAt(at.y)) + 2, left: e.facing < 0f, share: true, tint: new Color(.52f, .43f, .34f));
            }

            // -------------------------------------------------------------- a leap
            void Leap(float x, float depth, bool over = false)
            {
                fromX = x; fromD = depth; flown = 0f; landed = false; hit.Clear(); hitS.Clear(); this.over = over;
                e.body.x = x; e.body.depth = depth; Away = false; Leaps++;
                e.facing = Mathf.Sign(over ? Side : toX - fromX);
                GameAudio.Action(GameAudio.Cue.Jump, over ? x : toX - e.facing * 5f, .7f);
            }
            bool over;
            /// True once it has landed (or, on its way out, is gone).
            bool Fly(float dt, int dmg)
            {
                flown += dt; float k = Mathf.Clamp01(flown / Flight);
                float x1 = over ? (e.target ? e.target.X : e.body.x) + Side * Out : toX;
                e.body.x = Mathf.Lerp(fromX, x1, k); e.body.depth = Mathf.Lerp(fromD, over ? fromD : toD, k);
                e.body.height = 4f * (over ? 2.2f : 1.9f) * k * (1f - k);
                e.anim.Hold(Clip("attack-pounce"), k < .12f ? 6 : k < .55f ? 7 : 8);
                if (!over) Show(.7f + .3f * k);
                if (k < 1f) return false;
                e.body.height = 0f;
                if (over) { Away = true; return true; }
                if (!landed)
                {
                    landed = true; e.hitHeroes.Clear(); e.hitSummons.Clear(); e.ShowTele(Mark, TeleRed); e.HitMarkedArea(dmg, true); e.HideTele();
                    GameAudio.Action(GameAudio.Cue.GroundSlam, e.body.x, 1f); GameFeel.Quake(e.body.x, .26f, .2f); Dust(3);
                }
                return true;
            }

            // -------------------------------------------------------------- 绕行
            void Steps(float dt, float quick)
            {
                if ((pawAt -= dt) > 0f) return;
                pawAt = quick; GameAudio.Action(GameAudio.Cue.Paws, e.target.X + Side * 8.5f, Random.Range(.9f, 1.1f));
            }
            bool ProwlTick(float dt, int dmg)
            {
                stepClock += dt;
                if (!e.target) { Away = false; e.body.x = ClampX(e.body.x); Recover(Rest); return true; }
                float edge = e.target.X + Side * Out;
                switch (step)
                {
                    case Prowl.Back:
                        // backwards, its eyes on the hero, faster the farther
                        e.facing = -Side; e.anim.Hold(e.moveClip, 1 + (int)(stepClock / .085f) % 7);
                        e.body.x = Mathf.MoveTowards(e.body.x, edge, Mathf.Min(13f, 4f + stepClock * 9f) * dt);
                        if (Mathf.Abs(e.body.x - edge) > .1f) break;
                        Go(Prowl.About); Away = true; aboutFor = Random.Range(1f, 3f); pawAt = .1f;
                        {
                            int now = Side; Decoy = ForceDecoy ?? Random.value < .35f;
                            Side = Random.value < .7f ? -(int)Mathf.Sign(e.target.Facing) : (int)Mathf.Sign(e.target.Facing);   // more often at the hero's back
                            shadowIn = Random.Range(.15f, .4f); shadowSide = Decoy ? -Side : Side; came = now;
                        }
                        break;
                    case Prowl.About:
                        e.body.x = edge; e.body.depth = ClampD(e.target.Depth); Steps(dt, .27f);
                        if (shadowIn > 0f && (shadowIn -= dt) <= 0f)
                        {   // across the front if it went round that way, or a head put in at the edge
                            if (shadowSide != came) Pass(came * 13f, shadowSide * 13f); else Pass(shadowSide * 13f, shadowSide * 7.2f);
                        }
                        if (stepClock < aboutFor) break;
                        Go(Prowl.Still); Aim(e.target.X, e.target.Depth); GameAudio.Action(GameAudio.Cue.LigerSnarl, e.target.X + Side * 8.5f, 1.1f);
                        FxBurst.Play("boss-dust", Floor(e.target.X + Side * 9f, e.target.Depth), DepthBody.Order(e.target.Depth) + 2, left: Side > 0, share: true, tint: new Color(.52f, .43f, .34f));
                        break;
                    case Prowl.Still:
                        // no more steps; where it will come down shows
                        e.body.x = edge; if (stepClock < .3f) Aim(e.target.X, e.target.Depth);
                        Show(stepClock / .5f * .7f);
                        if (stepClock < .5f) break;
                        Go(Prowl.Fly); Leap(toX + Side * Out * .8f, toD);
                        break;
                    case Prowl.Fly:
                        if (!Fly(dt, dmg)) break;
                        if (Random.value < (Red ? .7f : .45f)) { e.StartBoss(Move("bite"), .5f); return true; }
                        Recover(Rest); return true;
                }
                return false;
            }
            int shadowSide, came;

            // -------------------------------------------------------------- 围猎
            bool HuntTick(float dt, int dmg)
            {
                stepClock += dt;
                if (!e.target) { Away = false; e.body.x = ClampX(e.body.x); Recover(Rest); return true; }
                if (Away)
                {   // out there: the mark, half a second, and through again
                    e.body.x = e.target.X + Side * Out;
                    if (stepClock < .22f) Aim(e.target.X, e.target.Depth);
                    Show(stepClock / .46f * .7f);
                    if (stepClock < .46f) return false;
                    passes++; Leap(toX + Side * Out * .8f, toD);
                    return false;
                }
                if (!Fly(dt, dmg)) return false;
                if (over) { stepClock = 0f; GameAudio.Action(GameAudio.Cue.Paws, e.target.X + Side * 8.5f, 1.2f); return false; }
                if (passes >= wants) { Recover(Rest); return true; }
                // on through to the other side
                Side = -Side; Leap(e.body.x, e.body.depth, true);
                return false;
            }

            internal override void RecoverPose(float done)
            {
                if (e.bossMove.id is "prowl" or "pounce" or "hunt") { e.anim.Hold(done < .3f ? Clip("attack-pounce") : e.idle, done < .3f ? 8 : (int)(done * 9f) % 9); return; }
                if (e.bossMove.id == "bite") { bool claw = Blows % 2 == 1; e.anim.Hold(Clip(claw ? "swipe" : "attack"), claw ? 6 + Mathf.Min(2, (int)(done * 3f)) : 7 + Mathf.Min(1, (int)(done * 2f))); return; }
                base.RecoverPose(done);
            }
            internal override void EndMove() { if (Away) { Away = false; e.body.x = ClampX(e.body.x); } e.body.height = 0f; }
            internal override void End()
            {
                Drop(ref lamp); Drop(ref shadow); Drop(ref leak); shadowOn = false; red = 0f; e.Stats.RemoveSource(this);
            }
        }
    }
}
