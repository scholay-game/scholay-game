using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 誓约圣像 (首领画像 第 6 章, 主创 12-21): a stone body with two heads. It never walks and never turns.
    /// - 双头轮值: one head is awake at a time, its side of the body is the one that can be hurt; blows from the sleeper's side ring off
    ///   the stone. They change every SwapEvery seconds, sooner when one has lost SwapHurt within SwapHurtIn. Now and then both only stir.
    /// - The ox (its front) holds: 圣光分线 (lines on the floor catch light, one stays dark), 圣盾 (three slabs of stone stand up, each
    ///   takes one blow and breaks). The wolf (its back) strikes: 石臂横扫 (the arm drawn back, grinding; low over the floor: jump), 狼嚎召集.
    /// - 崩塌, once at CollapseAt: both awake, blocks fall and leave rubble in the way, two rounds of light meanwhile.
    /// - From then on three cracks in the stone glow and break under blows from their side (awake or not). All three: it stands stiff
    ///   for StiffSeconds, both heads open. Then they light again and both arms come down on whoever stayed in front of it.
    public partial class Enemy
    {
        internal sealed class OathIdolKit : BossKit
        {
            internal const float SwapEvery = 12f, SwapFaster = 8f, SwapHurt = .08f, SwapHurtIn = 6f, CollapseAt = .4f, StiffSeconds = 3f, CrackShare = .03f, FeintChance = .3f, RubbleSeconds = 6f;
            internal const int Slabs = 3;
            const float BlockGap = .3f, Reach = 12.5f, ArmHalf = 4.9f, ArmDeep = 1.7f, FloorLight = .4f;

            internal enum Head { Ox, Wolf, Both }
            internal Head Awake { get; private set; } = Head.Ox;
            internal float Watch { get; private set; }                 // since the last change
            internal int Changes { get; private set; }
            internal int Feints { get; private set; }
            internal int Shields => slabs.Count;
            internal int CracksLeft { get { int n = 0; foreach (var c in crack) if (c > 0f) n++; return n; } }
            internal bool Cracked { get; private set; }                 // the second half of the fight: the cracks are out
            internal bool Stiff => Fallen;
            internal int DarkLane { get; private set; }
            internal int RubbleOut => rubble.Count;
            /// For checks.
            internal bool Still;                                        // the watch does not run
            internal void Collapsed() { collapsed = true; }
            internal void Hurry() { Watch = 99f; }
            internal void Wake(Head head) { Awake = head; Watch = 0f; Pose(); }
            internal void Crack() { Cracked = true; for (int i = 0; i < 3; i++) crack[i] = 1f; }

            sealed class Slab { internal SpriteRenderer sr; internal float x, depth, t; }
            readonly List<Slab> slabs = new(); float blockWait;
            sealed class Heap { internal SpriteRenderer sr; internal float x, depth, t; }
            readonly List<Heap> rubble = new();
            readonly Queue<(float at, int hp)> lost = new(); int hpWas;
            readonly float[] crack = new float[3]; readonly SpriteRenderer[] crackSr = new SpriteRenderer[3];
            static readonly Vector2[] CrackAt = { new(-.52f, 2.5f), new(-.02f, 1.72f), new(.56f, 2.28f) };   // its back shoulder, belly, front shoulder
            bool collapsed, collapsing, feint; float tick; int round; float nextRock;
            LayeredClip plain;

            LayeredClip Clip(string id) => e.assetsRef.Clip("oathidol-" + id);
            bool OxUp => Awake != Head.Wolf; bool WolfUp => Awake != Head.Ox;
            /// Which side of it a blow came from: 1 its front (the ox), -1 its back (the wolf).
            float SideOf(in HitInfo info) => -Mathf.Sign(info.dirX) * e.facing;
            float SideOf(float x) => (x - e.body.x) * e.facing >= 0f ? 1f : -1f;
            bool Open(float side) => Fallen || Awake == Head.Both || (side > 0f ? Awake == Head.Ox : Awake == Head.Wolf);
            void Pose() { plain ??= e.idle; e.idle = Awake == Head.Ox ? Clip("oxidle") : Awake == Head.Wolf ? Clip("wolfidle") : plain; }

            internal override void Turn(float dx, float dt) { }
            internal override float Rest => e.bossMove.id switch { "change" => .1f, "shield" => .3f, "clap" => 1.2f, "collapse" => .8f, _ => .6f };
            /// Whoever stands on the side of the head that is awake sees more of it.
            internal override float Wait => (e.target && Open(SideOf(e.target.X)) ? .75f : 1.2f) * (Cracked ? .85f : 1f);

            // -------------------------------------------------------------- being hit
            internal override int Hit(in HitInfo info)
            {
                if (info.dirX == 0f || info.damage <= 0) return info.damage;
                float side = SideOf(info);
                if (slabs.Count > 0 && !Fallen) { Block(side); return -1; }
                bool open = Open(side);
                if (Cracked && !Fallen && !collapsing) Chip(side, info.damage);
                if (Fallen || open) return info.damage;
                if (tick <= 0f)
                {
                    tick = .12f; GameAudio.Action(GameAudio.Cue.StoneTick, e.body.x);
                    FxBurst.Play("stone-tick", OnBody(side * Random.Range(.7f, 1.3f), Random.Range(2.2f, 3.1f)), e.body.SortingOrder + 5, left: side * e.facing < 0f, share: true);
                }
                return -1;
            }
            void Block(float side)
            {
                if (blockWait > 0f) return;
                blockWait = BlockGap;
                int at = 0; float near = 99f;
                for (int i = 0; i < slabs.Count; i++) { float far = Mathf.Abs(slabs[i].x - (e.body.x + side * e.facing * 2.4f)); if (far < near) { near = far; at = i; } }
                var s = slabs[at]; slabs.RemoveAt(at);
                Drop(ref s.sr);
                float k = DepthBody.Scale(s.depth);
                FxClip.Play("idol-slab", Floor(s.x, s.depth), DepthBody.Order(s.depth) + 1, width: 3.84f * SlabSize * k, flip: s.x < e.body.x, first: 1, fade: .2f, share: true);
                FxBurst.Play("stone-break", Floor(s.x, s.depth, 1.1f), DepthBody.Order(s.depth) + 2, left: s.x < e.body.x, share: true);
                GameAudio.Action(GameAudio.Cue.Slab, s.x, 1.15f); GameFeel.Shake(.1f, .1f);
            }
            void Chip(float side, int damage)
            {
                int i = side > 0f ? 2 : 0;
                if (crack[i] <= 0f) i = crack[1] > 0f ? 1 : -1;
                if (i < 0) return;
                crack[i] -= damage / (e.maxHp * CrackShare);
                if (crack[i] > 0f) return;
                crack[i] = 0f;
                FxBurst.Play("stone-break", OnBody(CrackAt[i].x, CrackAt[i].y), e.body.SortingOrder + 6, left: i == 0 == e.facing > 0f, share: true);
                GameAudio.Action(GameAudio.Cue.Slab, e.body.x, .8f); GameFeel.Quake(e.body.x, .2f, .16f);
            }

            // -------------------------------------------------------------- all the time
            internal override void Tick(float dt)
            {
                TickDrops();
                blockWait -= dt; tick -= dt;
                for (int i = slabs.Count - 1; i >= 0; i--)
                {   // stone pushed up out of the floor
                    var s = slabs[i]; s.t += dt;
                    float up = Mathf.Clamp01(s.t / .32f), k = DepthBody.Scale(s.depth) * SlabSize;
                    s.sr.transform.position = Floor(s.x, s.depth);
                    s.sr.transform.localScale = new Vector3(s.x < e.body.x ? -k : k, k * (up < 1f ? Mathf.SmoothStep(.05f, 1.06f, up) : 1f), 1f);
                    s.sr.sortingOrder = DepthBody.Order(s.depth);
                }
                for (int i = rubble.Count - 1; i >= 0; i--)
                {
                    var r = rubble[i]; r.t -= dt;
                    var c = r.sr.color; c.a = Mathf.Clamp01(r.t / .5f); r.sr.color = c;
                    if (r.t <= 0f) { Drop(ref r.sr); rubble.RemoveAt(i); continue; }
                    if (e.level) foreach (var h in e.level.Heroes) if (h) KeepOff(r, h);
                }
            }
            /// A heap is in the way on the ground: round it, or over it.
            static void KeepOff(Heap r, PlayerController h)
            {
                const float wide = .95f, deep = .42f;
                if (!h.IsAlive || h.Body.height > .45f) return;
                float u = (h.X - r.x) / wide, v = (h.Depth - r.depth) / deep, m = Mathf.Sqrt(u * u + v * v);
                if (m >= 1f) return;
                if (m < .05f) { u = h.X < r.x ? -1f : 1f; v = 0f; m = 1f; }
                h.Body.x = r.x + u / m * wide; h.Body.depth = Mathf.Clamp(r.depth + v / m * deep, DepthBody.MinDepth, DepthBody.MaxDepth);
            }

            internal override void Phases(float dt)
            {
                Pose();
                // how much it has lost lately
                if (hpWas == 0) hpWas = e.hp;
                if (e.hp < hpWas) lost.Enqueue((Time.time, hpWas - e.hp));
                hpWas = e.hp;
                while (lost.Count > 0 && Time.time - lost.Peek().at > SwapHurtIn) lost.Dequeue();
                if (Fallen) return;
                if (!Still && Awake != Head.Both) Watch += dt;
                if (!Free) return;
                if (!collapsed && Low(CollapseAt)) { collapsed = true; Raze(); e.BeginBossMove(Move("collapse")); return; }
                if (Cracked && CracksLeft == 0) { Raze(); Fall("weak", 5, 8, .5f, StiffSeconds, .5f, true, .2f); return; }
                if (Awake == Head.Both) { feint = false; e.BeginBossMove(Move("change")); return; }
                int sum = 0; foreach (var l in lost) sum += l.hp;
                bool hurt = !Still && sum >= e.maxHp * SwapHurt;
                if (!hurt && Watch < (Cracked ? SwapFaster : SwapEvery)) return;
                feint = !hurt && Random.value < FeintChance;
                e.BeginBossMove(Move("change"));
            }
            void Raze() { while (slabs.Count > 0) { var s = slabs[^1]; slabs.RemoveAt(slabs.Count - 1); FxClip.Play("idol-slab", Floor(s.x, s.depth), DepthBody.Order(s.depth) + 1, width: 3.84f * SlabSize * DepthBody.Scale(s.depth), flip: s.x < e.body.x, first: 1, fade: .2f, share: true); Drop(ref s.sr); } }

            // -------------------------------------------------------------- choosing
            internal override bool May(BossMove m, float adx) => m.id switch
            {
                "light" => OxUp && Circles == 0,
                "shield" => OxUp && slabs.Count == 0,
                "arm" => WolfUp && adx < 5.4f,
                "howl" => WolfUp && Calls < 3,
                _ => true
            };
            internal override float Weight(BossMove m, float adx) => m.id switch { "arm" => 2.2f, "light" => 1.7f, _ => 1f };
            int Circles { get { int n = 0; foreach (var h in Hazard.All) if (h.Owner == e) n++; return n; } }
            readonly List<Enemy> flock = new();
            int Calls { get { flock.RemoveAll(m => !m || !m.Living); return flock.Count; } }

            // -------------------------------------------------------------- winding up
            const float SlabSize = .82f;
            internal override void Start(BossMove m, float windup, int dmg)
            {
                switch (m.id)
                {
                    case "change":
                        GameAudio.Action(GameAudio.Cue.IdolTurn, e.body.x, feint ? .72f : 1f);
                        break;
                    case "light":
                        Light(windup, dmg);
                        break;
                    case "shield": e.BeginWindupSound(GameAudio.Cue.StoneArm, 1.2f); break;
                    case "arm":
                        // its fist drags over the stone: grit comes up as far as it will reach
                        var arm = Hazard.On(e, new AttackFootprint(e.body.x + e.facing * .5f, Mathf.Clamp(e.body.depth - .5f, ArmDeep * .6f, DepthBody.MaxDepth), ArmHalf, ArmDeep, SpriteFactory.Kind.ThreatPlaster), windup, dmg, new Color(0f, 1f, 1f), 0f, true);
                        arm.Blast = ""; arm.Fist = true;
                        e.BeginWindup(GameAudio.Cue.StoneArm, true);
                        break;
                    case "howl": e.BeginWindupSound(GameAudio.Cue.IdolHowl); break;
                    case "clap":
                        Hazard.On(e, new AttackFootprint(e.body.x + e.facing * 1.6f, Mathf.Clamp(e.body.depth - .7f, 1.6f, DepthBody.MaxDepth), 4.6f, 2.3f, SpriteFactory.Kind.ThreatPlaster), windup, dmg, new Color(.0f, 1f, 1f), 0f, true).Blast = "";
                        for (int i = 0; i < 3; i++) if (crack[i] <= 0f) crack[i] = 1f;       // they light again
                        e.BeginWindup(GameAudio.Cue.IdolLight, true, .7f);
                        break;
                    case "collapse":
                        Awake = Head.Both; Pose(); collapsing = true; round = 0; nextRock = .1f;
                        Shade(new Color(.05f, .035f, .02f, .42f), windup + 7f);
                        e.BeginWindupSound(GameAudio.Cue.BossEnrage, .8f);
                        GameAudio.Action(GameAudio.Cue.IdolTurn, e.body.x, .8f);
                        break;
                }
            }
            /// Two of the three lines catch light, the third stays dark.
            void Light(float after, int dmg)
            {
                int was = DarkLane; DarkLane = (was + 1 + Random.Range(0, 2)) % 3;
                float a = Mathf.Max(e.minX - .6f, e.body.x - Reach), b = Mathf.Min(e.maxX + .6f, e.body.x + Reach);
                for (int i = 0; i < 3; i++)
                    if (i != DarkLane) Hazard.On(e, new AttackFootprint((a + b) * .5f, LaneCentre(i), (b - a) * .5f, LaneWidth * .5f - .16f, SpriteFactory.Kind.ThreatHoly), after, dmg, Color.white, FloorLight, true);
                GameAudio.Action(GameAudio.Cue.IdolLight, e.body.x);
            }
            internal override void Windup(float dt)
            {
                switch (e.bossMove.id)
                {
                    case "change":
                    {   // feint: it stirs and sinks back
                        var clip = Clip(Awake == Head.Wolf ? "oxwake" : Awake == Head.Ox ? "wolfwake" : "oxwake");
                        e.anim.Hold(feint ? e.idle : clip, feint ? 0 : Mathf.Min(3, (int)(Done * 4f)));
                        break;
                    }
                    case "light": e.anim.Hold(e.moveClip, Done < .3f ? 1 + (int)(Done / .16f) : 3 + (int)(clock / .13f) % 4); break;
                    case "shield": e.anim.Hold(e.moveClip, Mathf.Min(2, (int)(Done * 3f))); break;
                    case "arm": e.anim.Hold(e.moveClip, Done < .2f ? 1 : 2 + (int)(clock / .11f) % 2); break;
                    case "howl": e.anim.Hold(e.moveClip, Mathf.Min(2, (int)(Done * 3f))); break;
                    case "clap": e.anim.Hold(e.moveClip, Done < .25f ? 1 : Done < .88f ? 2 : 3); break;
                    case "collapse": e.anim.Hold(Clip("attack-palm"), Mathf.Min(4, (int)(Done * 5f))); break;
                }
            }

            // -------------------------------------------------------------- doing it
            internal override void Strike(int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "change": e.timer = feint ? .35f : .55f; if (feint) { Feints++; Watch = (Cracked ? SwapFaster : SwapEvery) - 4f; GameAudio.Action(GameAudio.Cue.GroundSlam, e.body.x, .6f); } break;
                    case "light": e.timer = FloorLight; GameFeel.Shake(.14f, .2f); GameAudio.Action(GameAudio.Cue.IdolLight, e.body.x, .7f); break;
                    case "shield":
                        e.timer = .5f; GameAudio.Action(GameAudio.Cue.Slab, e.body.x, .85f); GameFeel.Shake(.16f, .2f);
                        for (int i = 0; i < Slabs; i++)
                        {
                            var sr = e.Piece("Idol's slab", "idol-slab", 0);
                            var s = new Slab { sr = sr, x = e.body.x + new[] { -2.75f, .55f, 2.95f }[i] * e.facing, depth = ClampD(e.body.depth - new[] { .35f, 1.35f, .15f }[i]), t = -i * .07f };
                            sr.transform.localScale = Vector3.zero; slabs.Add(s);
                            FxBurst.Play("boss-dust", Floor(s.x, s.depth), DepthBody.Order(s.depth) + 2, left: i == 0, share: true, tint: new Color(.52f, .43f, .34f));
                        }
                        break;
                    case "arm":
                        e.timer = .3f; GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .6f); GameFeel.Quake(e.body.x, .24f, .2f);
                        FxClip.Play("idol-sweep", Floor(e.body.x + e.facing * .6f, Mathf.Max(0f, e.body.depth - 1.2f), .75f), DepthBody.Order(Mathf.Max(0f, e.body.depth - 1.2f)) + 4, width: ArmHalf * 2f, flip: e.facing < 0f, share: true);
                        break;
                    case "howl":
                        e.timer = .75f;
                        for (int i = 0, n = 3 - Calls; i < n && i < (Cracked ? 3 : 2); i++)
                        {
                            float side = i % 2 == 0 ? 1f : -1f;
                            var m = e.level ? e.level.SpawnMinion(ClampX(e.body.x + side * Random.Range(4.6f, 7.5f)), Random.Range(DepthBody.MinDepth + .5f, DepthBody.MaxDepth - .5f)) : null;
                            if (m) { flock.Add(m); FxBurst.Play("boss-dust", Floor(m.X, m.Depth), DepthBody.Order(m.Depth) + 1, share: true, tint: new Color(.52f, .43f, .34f)); }
                        }
                        break;
                    case "clap":
                        e.timer = .4f; GameAudio.Action(GameAudio.Cue.GroundSlam, e.body.x, .7f); GameAudio.Action(GameAudio.Cue.Slab, e.body.x, .7f);
                        GameFeel.Quake(e.body.x, .42f, .34f); GameFeel.Blur(.1f);
                        for (int i = 0; i < 4; i++)
                        {
                            float x = e.body.x + e.facing * new[] { -.9f, 1.3f, 3.4f, 5f }[i], d = ClampD(e.body.depth - new[] { .6f, .9f, .4f, 1.6f }[i]);
                            FxBurst.Play(i < 2 ? "stone-break" : "boss-dust", Floor(x, d), DepthBody.Order(d) + 5, left: i == 0 == e.facing > 0f, share: true, tint: i < 2 ? null : new Color(.52f, .43f, .34f));
                        }
                        break;
                    case "collapse": e.timer = 30f; GameFeel.Quake(e.body.x, .3f, .5f); break;
                }
            }
            internal override bool StrikeTick(float dt, int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "change":
                        if (feint) { e.anim.Hold(e.idle, (int)(clock / .06f) % 2 == 0 ? 0 : 1); break; }
                        e.anim.Hold(Clip(Awake == Head.Wolf || Awake == Head.Both ? "oxwake" : "wolfwake"), Mathf.Min(8, 4 + (int)(clock / .11f)));
                        if (e.timer > 0f) return false;
                        Awake = Awake == Head.Ox ? Head.Wolf : Head.Ox; Watch = 0f; Changes++; lost.Clear(); Pose();
                        Recover(.1f);
                        return true;
                    case "light": e.anim.Hold(e.moveClip, 5 + (int)(clock / .1f) % 3); break;
                    case "shield": e.anim.Hold(e.moveClip, 2); break;
                    case "arm": e.anim.Hold(e.moveClip, clock < .1f ? 4 : 5); break;
                    case "howl": e.anim.Hold(e.moveClip, 3 + (int)(clock / .1f) % 5); break;
                    case "clap": e.anim.Hold(e.moveClip, 4 + Mathf.Min(3, (int)(clock / .1f))); break;
                    case "collapse": return CollapseTick(dt, dmg);
                }
                return false;
            }
            internal override void RecoverPose(float done)
            {
                switch (e.bossMove.id)
                {
                    case "change": e.anim.Hold(e.idle, 0); break;
                    case "light": e.anim.Hold(e.moveClip, done < .4f ? 7 : 8); break;
                    case "shield": e.anim.Hold(e.moveClip, done < .5f ? 1 : 8); break;
                    case "arm": e.anim.Hold(e.moveClip, done < .5f ? 6 : 7); break;
                    case "howl": e.anim.Hold(e.moveClip, 8); break;
                    case "clap": e.anim.Hold(done < .75f ? e.moveClip : e.idle, done < .55f ? 7 : done < .75f ? 8 : 0); break;
                    case "collapse": e.anim.Hold(Clip("attack-palm"), done < .6f ? 7 : 8); break;
                }
            }

            // -------------------------------------------------------------- 崩塌
            bool CollapseTick(float dt, int dmg)
            {
                e.anim.Hold(Clip("attack-palm"), 3 + (int)(clock / .16f) % 2);
                if (clock > nextRock && clock < 4.6f)
                {   // near the heroes, and here and there
                    nextRock = clock + .5f;
                    var h = e.target; float x = h && Random.value < .55f ? h.X + Random.Range(-1f, 1f) : e.body.x + Random.Range(-8.5f, 8.5f), d = h && Random.value < .5f ? h.Depth : Random.Range(.6f, DepthBody.MaxDepth - .5f);
                    if (Mathf.Abs(x - e.body.x) < 2.2f && Mathf.Abs(d - e.body.depth) < 1.1f) x = e.body.x + (x < e.body.x ? -3.2f : 3.2f);
                    int k = Random.Range(0, 3);
                    Drops(x, d, 1.35f, .55f, .95f, dmg, "idol-rock-" + "abc"[k], "", "stone-break", GameAudio.Cue.BossLand, 1.35f, 0f, (rx, rd) => Heaps(rx, rd, k));
                }
                if (round < 2 && clock > .7f + round * 2.4f) { round++; Light(1.15f, dmg); }
                if (clock < 5.8f) return false;
                collapsing = false; Crack();
                Recover(.8f);
                return true;
            }
            void Heaps(float x, float depth, int k)
            {
                var sr = e.Piece("Idol's rubble", "idol-rubble", k);
                float s = DepthBody.Scale(depth) * 1.35f; sr.transform.position = Floor(x, depth, -.08f); sr.transform.localScale = new Vector3(Random.value < .5f ? -s : s, s, 1f); sr.sortingOrder = DepthBody.Order(depth);
                rubble.Add(new Heap { sr = sr, x = x, depth = depth, t = RubbleSeconds });
                GameFeel.Shake(.16f, .12f);
            }

            // -------------------------------------------------------------- the cracks
            protected override void Rising() { for (int i = 0; i < 3; i++) crack[i] = 1f; GameAudio.Action(GameAudio.Cue.IdolLight, e.body.x, .8f); }
            protected override void Risen() => e.BeginBossMove(Move("clap"));
            internal override void Seat()
            {
                bool shows = Cracked && e.hp > 0 && e.State != EnemyState.Dead && !Fallen && !Doing("clap") && !Doing("collapse") && !(Doing("arm") && e.State != EnemyState.Windup) && !(Doing("arm"));
                for (int i = 0; i < 3; i++)
                {
                    if (!shows) { if (crackSr[i]) crackSr[i].enabled = false; continue; }
                    if (!crackSr[i]) crackSr[i] = e.Piece("Idol's crack", "idol-crack", 0);
                    var sr = crackSr[i]; sr.enabled = true;
                    var data = FxClip.Get("idol-crack"); if (data != null) sr.sprite = data.frames[crack[i] > 0f ? 0 : 1];
                    float k = e.visualScale * DepthBody.Scale(e.body.depth) * .8f;
                    sr.transform.position = OnBody(CrackAt[i].x, CrackAt[i].y);
                    sr.transform.localScale = new Vector3(i == 1 ? -k : k, k * (i == 2 ? .85f : 1f), 1f); sr.transform.rotation = Quaternion.Euler(0f, 0f, i * 37f - 20f);
                    sr.sortingOrder = e.body.SortingOrder + 1;
                }
            }

            internal override void EndMove() { if (collapsing) { collapsing = false; Crack(); } }
            internal override void End()
            {
                collapsing = false; Cracked = false;
                foreach (var s in slabs) Drop(ref s.sr); slabs.Clear();
                foreach (var r in rubble) Drop(ref r.sr); rubble.Clear();
                for (int i = 0; i < 3; i++) Drop(ref crackSr[i]);
            }
        }
    }
}
