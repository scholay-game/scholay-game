using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 猿骑士 (首领画像 第 11 位, 主创 12-21; the sabre and the specimen horse, 主创 12-22): a gibbon in a black coat on a horse of bones.
    /// - On the horse nothing reaches him: every blow is the horse's, which has a bar of its own (Second).
    ///   One thing in his hands at a time (主创 12-24): the sabre near a hero, the steam lance for one who is far; the other is
    ///   nowhere on him. He changes them out of the picture: he turns and rides out of it, nothing reaches him there (Away),
    ///   the lance hisses faster and faster from that side and steam and dust come in on the line he will take.
    ///   骑枪冲锋 (charge): in again from the side he left by, through the room and out at the other end, one to three times, on
    ///   another line each time, the head of the lance shooting out and coming back: only the thrust hurts, as far as its gust
    ///   goes. The last time he reins in inside the picture and lets the steam off: the opening. Then he rides out once more
    ///   (swap) and comes back at a trot with the sabre.
    ///   Never two charges in a row. 马上侧砍 (cut): from the walk, down on the near side. 马踩地 (stomp): the horse rears and comes down.
    /// - 冲锋号 (horn), once at HornAt of the horse: HornRuns runs in a row while the crane overhead drops what it carries.
    /// - The horse goes to pieces, the lance, if he has it, breaks in two, he is thrown behind it and lies there for DownSeconds: the one big opening.
    /// - He gets up with a sweep all round him (回旋斩): the sabre he leans on glows before it, for those who will not stop hitting.
    /// - On foot he works round to the hero's back. 架势 (guard): the blade comes up before his eyes and a light runs up it;
    ///   from the front blows ring off and 反击斩 (counter) answers them; from behind they go in, a heavy one breaks it. A blade
    ///   that comes up without the light is a feint. 跃斩 (leap): a crouch, then onto the hero; at once at a hero who jumps.
    /// - Below WildAt he guards no more: one stroke after another.
    /// Horse and rider are one picture (scripts/apeknight_art.py lays them together), so that he flashes, throws a shadow and
    /// reaches a co-op guest like every boss; only the horse that is left behind is a thing of its own.
    public partial class Enemy
    {
        internal sealed class ApeKnightKit : BossKit
        {
            internal const float MountShare = .35f, HornAt = .5f, DownSeconds = 3f;
            internal const int HornRuns = 5;
            internal const float WildAt = .35f;
            const float ArtPixel = .0181f, Speed = 14.5f, Wild = 19f, Skid = .34f, WildSkid = .2f, Aim = .5f, WildAim = .26f, SetFor = .27f, WildSetFor = .16f, DropEvery = .75f;
            // SetFor: his line is settled this long before he goes, with a puff of steam: the lance is there well before the horse
            const float Deep = .6f, StompAt = 2.1f, Past = 4.6f;   // Past: the last run ends this far beyond the hero, horse and lance inside the picture
            static readonly string[] PartClip = { "ape-part-gear", "ape-part-plate", "ape-part-hook" };

            float mount = 1f; bool horned, broke, lanced, armed;     // lanced: his last move was a charge; armed: the lance is in his hands
            internal bool Mounted => mount > 0f;
            internal override float Second => Mathf.Clamp01(mount);
            internal bool Horning => Doing("horn") && e.State is EnemyState.Windup or EnemyState.Strike;
            internal bool Thrown => Fallen;
            /// For checks: runs of the last charge, parts that came down, how many runs the next charge has, no horn by itself.
            internal int RunsDone { get; private set; }
            internal int PartsDown { get; private set; }
            internal int? ForceRuns; internal bool? ForceFeint; internal int Rang { get; private set; } internal bool Guarding => Doing("guard") && e.State == EnemyState.Strike && !feint && !answering;
            internal float HorseX => horseX;
            internal void Horned() { horned = true; }
            internal void Dismount() { if (Mounted) { Leave(false); Drop(ref horse); foreach (var h in halves) Drop(ref h.sr); halves.Clear(); e.anim.Play(e.idle, true, false, true); } }

            LayeredClip Clip(string id) => e.assetsRef.Clip("apeknight-" + id);
            float Px => ArtPixel * e.visualScale * DepthBody.Scale(e.body.depth);
            /// A point of the mounted picture (its own pixels) in the world now.
            Vector3 Art(float x, float y) => OnBody((x - 140f) * ArtPixel, (268f - y) * ArtPixel);
            static readonly Color Dust = new Color(.47f, .45f, .43f);
            void Puff(float x, float depth, int over, bool left) => FxBurst.Play("boss-dust", Floor(x, ClampD(depth)), DepthBody.Order(ClampD(depth)) + over, left: left, share: true, tint: Dust);

            // -------------------------------------------------------------- being hit
            internal override bool Untouchable => Horning || broke || Away;
            internal override bool OffStage => Away;
            internal override bool PastEnds => leg is Leg.Out or Leg.Gone or Leg.In || leg == Leg.Run && (standing ? leaves : ran < 9f || leaves);
            internal override int Hit(in HitInfo info)
            {
                if (!Mounted) return OnFoot(info);
                if (info.damage <= 0) return info.damage;
                if (info.damage >= e.maxHp * 2) { Leave(false); return info.damage; }   // the developer's clear and the test bots: no blow in play comes near
                mount = Mathf.Max(0f, mount - info.damage / (e.maxHp * MountShare));
                e.hitsTaken++;
                GameFeel.Shake(info.shake, .1f);
                bool slam = Fx.Impact(info.point, new Vector2(info.dirX, 0), info.big, e.body.SortingOrder + 5, info.meleeStyle, info.meleeFinisher || info.critical, info.chargePower, info.chargeAccent, info.rhinoCell, info.element, info.critical, boss: true, by: DamageNumbers.By(info.owner));
                DamageNumbers.Show(e, info, slam);
                if (mount <= 0f) broke = true;
                return -1;
            }

            /// Fire on the horse burns the horse.
            internal override int Burn(int damage)
            {
                if (!Mounted) return damage;
                if (Untouchable) return -1;
                mount = Mathf.Max(0f, mount - damage / (e.maxHp * MountShare)); if (mount <= 0f) broke = true;
                return 0;
            }

            // -------------------------------------------------------------- all the time
            internal override void Tick(float dt)
            {
                Lamps(dt); TickDrops(); TickParts(dt); TickHorse(dt); TickHalves(dt); TickBlade(dt); ringIn -= dt; leapIn -= dt;
                if (broke && !e.Held && InSight) Throw();
                if (Fallen && flight > 0f)
                {   // out of the saddle and over its tail
                    flight -= dt; float k = 1f - Mathf.Clamp01(flight / FlyFor);
                    e.body.x = Mathf.Lerp(flyFrom, flyTo, 1f - (1f - k) * (1f - k * .4f));
                }
            }
            internal override void Phases(float dt)
            {
                if (Fallen || !Free) return;
                if (!Mounted)
                {   // a hero in the air: he is up there too
                    if (leapIn <= 0f && !AiPaused && e.attackCd < 5f && Near(out var up) && up.Body.height > .55f && Mathf.Abs(up.X - e.body.x) is > 1.8f and < 8f) { leapIn = 4.5f; Quick("leap", .36f); }
                    return;
                }
                if (armed) { e.StartBoss(Move("swap"), .3f); return; }
                if (!horned && mount <= HornAt) { horned = true; e.BeginBossMove(Move("horn")); }
            }
            internal override bool May(BossMove m, float adx) => m.id switch
            {
                "charge" => Mounted && !lanced, "stomp" => Mounted, "cut" => Mounted, "guard" => !Mounted && !Low(WildAt), "spin" => !Mounted && Low(WildAt), _ => !Mounted
            };
            internal override bool Drift(float dt) => Near(out _) && (!Mounted ? Round(dt) : lanced ? Close(dt) : Keep(3.4f, 8f, 1.5f, dt));
            /// After a charge he comes up to the hero with the sabre.
            bool Close(float dt) { LineUp(e.target.Depth + NearSide, 1.8f, dt); return Keep(1.2f, 3f, 2.8f, dt); }
            internal override float Rest => e.bossMove.id switch { "charge" => 1f, "stomp" => .9f, "cut" => .5f, "horn" => 1.6f, "swap" => .15f, "guard" => broken ? 1.3f : feint ? .22f : .4f, "leap" => .95f, "spin" => .9f, _ => .7f };
            internal override float Wait => Mounted ? 1f : Low(WildAt) ? .45f : .85f;
            internal override float Weight(BossMove m, float adx) => m.id switch
            {
                "guard" => e.target && (e.target.X - e.body.x) * e.target.Facing < 0f ? 1.8f : .5f,   // a hero who faces him
                "counter" => e.target && (e.target.X - e.body.x) * e.target.Facing > 0f ? 2f : 1f,
                "cut" or "stomp" => m.id == e.LastBossMove ? .2f : 1f, _ => 1f                       // close by he has only these two: seldom the same one again
            };
            internal override bool Unseen(BossMove m) => m.id is not ("stomp" or "leap" or "spin");
            internal override bool Flashes(BossMove m) => m.id is not ("charge" or "horn" or "swap");   // these ride out first (主创 12-24): the flash is before a run that starts in the picture

            // -------------------------------------------------------------- winding up
            int run, runs; float ran, endX, dustAt, gap, nextDrop; bool aiming;
            readonly HashSet<PlayerController> hit = new(); readonly HashSet<Summon> hitS = new();
            AttackFootprint StompMark => new AttackFootprint(ClampX(e.body.x + e.facing * StompAt), e.body.depth, e.bossMove.radius, e.bossMove.depthHalf, SpriteFactory.Kind.ThreatEllipse);
            internal override void Start(BossMove m, float windup, int dmg)
            {
                float tx = e.target ? e.target.X : e.body.x + e.facing * 4f;
                Turn(tx - e.body.x, 0f); run = 0; RunsDone = 0; gap = 0f; aiming = false; dustAt = 0f; shot = 0f; vented = 0f; leg = Leg.None;
                if (Mounted) lanced = m.id is "charge" or "horn" or "swap";
                switch (m.id)
                {
                    case "charge":
                        runs = ForceRuns ?? Random.Range(1, 4); side = WayOut();
                        e.BeginWindup(GameAudio.Cue.WindupCharge, true); Snort();
                        break;
                    case "cut": e.BeginWindup(GameAudio.Cue.WindupHeavy, false); GameAudio.Action(GameAudio.Cue.Sabre, e.body.x, 1.1f); break;
                    case "stomp": e.ShowTele(StompMark, TeleOrange); e.BeginWindup(GameAudio.Cue.WindupHeavy, true); break;
                    case "horn":
                        runs = HornRuns; nextDrop = 1.4f; PartsDown = 0; side = WayOut();
                        e.BeginWindup(GameAudio.Cue.Bugle, true); Shade(new Color(.22f, .03f, .02f, .32f), windup + 12f);
                        break;
                    case "swap": side = WayOut(); Turn(side, 0f); break;                 // off at once, no look round first
                    case "guard":
                        feint = ForceFeint ?? Random.value < .3f; broken = answering = false; stand = Random.Range(.8f, 2f);
                        GameAudio.Action(GameAudio.Cue.Sabre, e.body.x, feint ? 1.25f : .95f);
                        break;
                    case "counter": e.BeginWindup(GameAudio.Cue.WindupHeavy, false); Glint("counter", windup * .3f, windup * .6f); break;
                    case "leap": e.BeginWindup(GameAudio.Cue.WindupHeavy, true); Glint("leap", windup * .3f, windup * .55f); Lock(); e.ShowTele(Mark, TeleRed); break;
                    case "spin": e.BeginWindup(GameAudio.Cue.WindupHeavy, true, 1.1f); Glint("spin", windup * .3f, windup * .55f); e.ShowTele(Round_, TeleOrange); break;
                }
            }
            internal override void Windup(float dt)
            {
                switch (e.bossMove.id)
                {
                    case "charge": case "swap":   // comes round and trots off
                        if (Done > .35f) { Turn(side, 0f); e.body.x += side * 4.5f * Done * dt; }
                        if (Doing("swap")) { if (Done > .35f) e.anim.Hold(Clip("crouch"), 0); else e.anim.Hold(Clip("aim"), (int)(clock / .11f) % 8); } else e.anim.Hold(Done > .35f ? e.move : e.idle, (int)(clock / .06f) % 7);
                        break;
                    case "horn": e.anim.Hold(e.moveClip, 1 + Mathf.Clamp((int)(clock / .1f), 0, 5) + (clock > .7f ? (int)(clock / .16f) % 2 : 0)); break;   // the sabre high, the bugle
                    case "cut":   // walks up to the hero, on the far side of him: the blade comes down on the near side
                        if (e.target && Done < .7f) { LineUp(e.target.Depth + NearSide, 1.6f, dt); if (Done < .5f) Turn(e.target.X - e.body.x, 0f); }
                        if (Ahead > 2.2f) e.body.x = ClampX(e.body.x + e.facing * 3.4f * dt);
                        e.anim.Hold(e.moveClip, Mathf.Min(4, (int)(Done * 5f)));
                        break;
                    case "stomp":
                        e.anim.Hold(e.moveClip, Done < .14f ? 1 : Done > .9f ? 4 : 2 + (int)(clock / .16f) % 2);
                        e.markedArea.Draw(e.tele, e.warningColor, Done);
                        if (Done > .2f && Done - dt / e.windupTotal <= .2f) Snort();
                        break;
                    case "guard": e.anim.Hold(e.moveClip, Mathf.Min(2, (int)(Done * 3f))); break;
                    case "counter": e.anim.Hold(e.moveClip, Done < .16f ? 0 : Done < .34f ? 1 : 2); break;
                    case "leap":
                        if (Done < .6f) { Lock(); Turn(toX - e.body.x, 0f); }
                        e.anim.Hold(e.moveClip, Done < .12f ? 0 : 1 + (int)(clock / .1f) % 2); e.markedArea = Mark; e.markedArea.Draw(e.tele, e.warningColor, Done * .6f);
                        break;
                    case "spin": e.anim.Hold(e.moveClip, Done < .15f ? 0 : 1); e.markedArea = Round_; e.markedArea.Draw(e.tele, e.warningColor, Done); break;
                }
            }
            void LineUp(float depth, float speed, float dt) => e.body.depth = Mathf.MoveTowards(e.body.depth, ClampD(depth), speed * dt);
            void Snort()
            {
                GameAudio.Action(GameAudio.Cue.Snort, e.body.x, 1.15f);
                FxBurst.Play("nose-steam", Art(248f, 124f), e.body.SortingOrder + 3, left: e.facing < 0f, share: true);
            }

            // -------------------------------------------------------------- doing it
            internal override void Strike(int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "charge": case "horn": case "swap": e.timer = 30f; Go(Leg.Out); break;
                    case "stomp": e.timer = .3f; e.HitMarkedArea(dmg, true); Stamp(); break;
                    case "cut":
                        e.timer = .3f; hit.Clear(); hitS.Clear(); GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, 1.05f); GameAudio.Action(GameAudio.Cue.Sabre, e.body.x, 1.35f);
                        FxClip.Play("slash-crescent", OnBody(2f, 1.1f), e.body.SortingOrder + 4, width: 2.9f * DepthBody.Scale(e.body.depth), angle: -48f * e.facing, flip: e.facing < 0f, tint: Steel, follow: e.transform, share: true);
                        break;
                    case "guard": e.timer = 9f; if (!feint) Glint("guard", 0f, .42f); break;
                    case "leap": e.timer = 9f; fromX = e.body.x; fromD = e.body.depth; GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .9f); Puff(e.body.x - e.facing * .5f, e.body.depth, -1, e.facing > 0f); break;
                    case "spin": e.timer = .46f; e.HideTele(); hit.Clear(); hitS.Clear(); GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .8f); GameAudio.Action(GameAudio.Cue.Sabre, e.body.x, 1.2f); Sweep(); break;
                    case "counter":
                        e.timer = .42f; GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, 1.2f); GameAudio.Action(GameAudio.Cue.Sabre, e.body.x, 1.4f);
                        FxClip.Play("slash-crescent", OnBody(2.35f, 1.15f), e.body.SortingOrder + 4, width: 2.9f * DepthBody.Scale(e.body.depth), angle: -14f * e.facing, flip: e.facing < 0f, tint: Steel, follow: e.transform, share: true);
                        endX = ClampX(e.body.x + e.facing * Mathf.Clamp(Ahead - 2.9f, .1f, 1.8f)); hit.Clear(); hitS.Clear();
                        break;
                }
            }
            void Stamp()
            {
                GameAudio.Action(GameAudio.Cue.GroundSlam, e.body.x, .9f); GameFeel.Quake(e.body.x, .34f, .26f); GameFeel.Blur(.07f);
                FxBurst.Play("stone-break", Art(222f, 266f), e.body.SortingOrder + 3, left: e.facing < 0f, share: true);
                float x = e.body.x + e.facing * StompAt;
                Puff(x + e.facing * 1.3f, e.body.depth - .25f, 2, e.facing < 0f); Puff(x - e.facing * .9f, e.body.depth + .35f, -1, e.facing > 0f); Puff(x + e.facing * .5f, e.body.depth - .6f, 3, e.facing < 0f);
            }
            // ---- out of the picture and in again
            /// Out: he rides away, whatever he has in his hands. Gone: out there. Run: a charge through the picture. In: back at a trot.
            enum Leg { None, Out, Gone, Run, In }
            Leg leg; float legT, goneFor; int side;                         // side: the one he leaves by and comes back from, -1 left, 1 right
            const float Tail = 3.3f, Lance = 1.5f;                          // so far beyond the rim nobody sees the horse's tail; the lance before him needs more
            const float FirstGone = .5f, NextGone = .4f, WildGone = .26f, LastGone = .4f;   // with the way in and out never more than .8 s unseen
            internal bool Away => leg == Leg.Gone;
            internal bool LanceInHand => Mounted && armed;
            bool InSight => leg == Leg.None || !Away && (!e.target || Mathf.Abs(e.body.x - e.target.X) < 8.5f);   // the horse breaks where it can be seen
            float Wall(int s) => s > 0 ? e.maxX : e.minX;
            /// How far to that side a hero's picture goes, whoever's goes farthest: the camera stops at the end of the room, and lets
            /// the hero walk `lag` off its middle before it follows. This machine's own is known; for the others the farthest it can be.
            float Rim(int s, float lag = 1.6f)
            {
                float far = float.NegativeInfinity; const float half = 9.6f;
                if (e.level) foreach (var h in e.level.Heroes) if (h && h.IsAlive && LanWorld.Available(h)) far = Mathf.Max(far, (h == e.level.Player && Camera.main ? Camera.main.transform.position.x : Mathf.Clamp(h.X + s * lag, LevelDirector.RoomMinX + half, LevelDirector.RoomMaxX - half)) * s + half);
                return float.IsNegativeInfinity(far) ? e.body.x : far * s;
            }
            float Outer(int s)
            {
                float far = float.NegativeInfinity;
                if (e.level) foreach (var h in e.level.Heroes) if (h && h.IsAlive && LanWorld.Available(h)) far = Mathf.Max(far, h.X * s);
                return float.IsNegativeInfinity(far) ? e.body.x : far * s;
            }
            bool Nobody { get { if (e.level) foreach (var h in e.level.Heroes) if (h && h.IsAlive && LanWorld.Available(h)) return false; return true; } }
            float RoomOn(int s) => (Wall(s) - Outer(s)) * s;
            bool Fits(int s) => RoomOn(s) >= 13f;
            float Edge(int s) => Rim(s) + s * Tail;                          // through the wall, if the picture ends there
            float at;                                                       // where he is: an enemy's own place is held inside the room
            /// The side he is on already if there is room for him there, else the wider one.
            int WayOut() { int near = e.target && e.target.X > e.body.x ? -1 : 1; return Fits(near) || RoomOn(near) >= RoomOn(-near) ? near : -near; }
            void Go(Leg to)
            {
                if (leg != Leg.Gone) at = e.body.x;
                leg = to; legT = 0f; dustAt = 0f;
                if (to == Leg.Gone) { bool wild = Doing("horn"); goneFor = Doing("swap") ? LastGone : run == 0 ? FirstGone : wild ? WildGone : NextGone; hissed = false; shot = 0f; ran = 0f; }
                if (to == Leg.Out) ran = 0f;
                if (to == Leg.In) Turn(-side, 0f);
            }
            /// Away with him: the way out, and while he is out there.
            void RideOut(float dt)
            {
                Turn(side, 0f); float edge = Edge(side), v = Mathf.Min(18f, 6f + legT * 24f);
                e.body.x = at = Mathf.MoveTowards(at, edge, v * dt); ran += v * dt;
                e.anim.Hold(Clip(!armed ? "ride" : ran < .95f ? "crouch" : "gallop"), (int)(ran / .95f + (armed ? 1f : 0f)) % 8); shot = 0f; Hooves(dt);
                if (Mathf.Abs(at - edge) < .05f) Go(Leg.Gone);
            }
            /// Out there he changes what he holds, picks his line, and it is heard and seen before he is.
            void OutThere(float dt)
            {
                float k = Mathf.Clamp01(legT / goneFor), seen = Rim(side, 0f) - side * .9f; bool sabre = Doing("swap");
                e.body.x = at = Edge(side) + side * Lance; Turn(-side, 0f);
                if (legT < goneFor * .5f && e.target) e.body.depth = ClampD(e.target.Depth + (sabre ? NearSide : 0f));
                armed = !sabre; e.idle = Clip(armed ? "aim" : "idle"); e.anim.Hold(sabre ? e.move : Clip("gallop"), 0);
                if (!hissed) { hissed = true; if (!sabre) GameAudio.Action(GameAudio.Cue.LanceSteam, seen, Mathf.Clamp(.72f / goneFor, 1f, 1.5f)); }
                if ((dustAt -= dt) <= 0f)
                {
                    dustAt = Mathf.Lerp(.14f, .05f, k); GameAudio.Action(GameAudio.Cue.Hoof, seen, .9f + .3f * k);
                    if (!sabre && legT > goneFor * .15f)
                    {   // a gust of steam and dust, on his line, at the rim of the picture
                        float x = seen - side * Random.Range(-.4f, .9f) , d = ClampD(e.body.depth + Random.Range(-.3f, .3f));
                        Puff(x, d, 1, side > 0); FxBurst.Play("nose-steam", Floor(x, d, Random.Range(.5f, 1.4f)), DepthBody.Order(d) + 2, left: side > 0, share: true);
                        FxClip.Play(Random.value < .6f ? "ape-lance-jet-up" : "ape-lance-jet-down", Floor(x + side * 1.2f, e.body.depth, Random.Range(.9f, 1.7f)), DepthBody.Order(d) + 2, width: 92f * Px * 1.5f, flip: side < 0, tint: Vapour, share: true);
                    }
                }
                if (legT < goneFor) return;
                if (sabre) Go(Leg.In); else NextRun();
            }
            void Hooves(float dt)
            {
                if ((dustAt -= dt) > 0f) return;
                dustAt = .14f; GameAudio.Action(GameAudio.Cue.Hoof, e.body.x, 1.2f);
                Puff(e.body.x - e.facing * 1.7f, e.body.depth, -1, e.facing > 0f);
            }
            bool TrotIn(float dt)
            {
                float to = e.target ? e.target.X + side * 6f : e.body.x; float v = Mathf.Max(5f, 12f - legT * 9f);
                e.body.x = at = Mathf.MoveTowards(at, to, v * dt); ran += v * dt;
                e.anim.Hold(v > 8f ? Clip("ride") : e.move, (int)(ran / (v > 8f ? .95f : .5f)) % (v > 8f ? 8 : 7)); Hooves(dt);
                if (Mathf.Abs(at - to) > .1f && legT < 3f) return false;
                e.body.x = ClampX(e.body.x); Recover(Rest); return true;
            }

            void NextRun()
            {
                bool wall = leg != Leg.Gone; Go(Leg.Run); standing = wall;
                run++; hit.Clear(); hitS.Clear(); ran = 0f; aiming = false; shot = 0f; if (!wall) Turn(-side, 0f);
                Through(); GameAudio.Action(GameAudio.Cue.SwingHeavy, e.body.x, .75f);
            }
            bool standing, leaves;                                          // from a stand at the wall; ends out of the picture
            /// Where this run ends: beyond the hero if it is the last, else out at the far end, or at the wall there if that is in the picture.
            void Through()
            {
                int way = (int)e.facing; float hero = e.target ? e.target.X : e.body.x; leaves = run < runs && Fits(way);
                endX = leaves ? Edge(way) : run < runs ? Wall(way) - way * 2.4f : Mathf.Clamp(hero + way * Past, e.minX + 2.4f, e.maxX - 2.4f);
            }
            /// One step of a run: low over its neck, the head of the lance going out and in.
            void Gallop(float speed, float dt, int dmg)
            {
                if (leaves || e.target && (e.target.X - e.body.x) * e.facing > 2f) Through();
                float was = at; e.body.x = at = Mathf.MoveTowards(was, endX, speed * dt); ran += Mathf.Abs(e.body.x - was);
                Shoot(dmg); Hooves(dt);
                float step = ran / .95f; e.anim.Hold(Clip(standing && step < 2f ? "crouch" : shot < .25f ? "gallop" : shot < .75f ? "gallop-mid" : "gallop-out"), (int)step % 8);
            }
            /// Out, and through the picture so many times. At a wall that is in it the horse digs its hooves in, comes round, and he points again.
            bool Runs(float dt, int dmg, bool wild)
            {
                e.timer = 1f; legT += dt;
                if ((!e.target || Nobody) && leg != Leg.Run) { Go(Leg.None); e.body.x = ClampX(e.body.x); Recover(Rest); return true; }
                if (leg == Leg.Out) { RideOut(dt); return false; }
                if (leg == Leg.Gone) { OutThere(dt); return false; }
                if (leg == Leg.In) return TrotIn(dt);
                if (gap > 0f)
                {
                    float wait = gap; gap -= dt; float skid = wild ? WildSkid : Skid;
                    if (!aiming)
                    {
                        e.anim.Hold(Clip("brake"), Mathf.Clamp((int)((1f - gap / skid) * 4f), 0, 3)); shot = 0f;
                        e.body.x = ClampX(e.body.x + e.facing * 6f * Mathf.Clamp01(gap / skid) * dt);
                        if (gap > 0f) return false;
                        if (run >= runs) { Recover(Rest); return true; }
                        aiming = true; gap = wild ? WildAim : Aim;
                        Turn(-e.facing, 0f); leak = .1f;
                        return false;
                    }
                    float set = wild ? WildSetFor : SetFor;
                    if (gap > set) { if (e.target) LineUp(e.target.Depth, wild ? 16f : 9f, dt); }
                    else if (gap + dt > set) { GameAudio.Action(GameAudio.Cue.Snort, e.body.x, wild ? 1.5f : 1.35f); Blast(true, .8f); Jet(false, 1.5f); }
                    float aimed = 1f - gap / (wild ? WildAim : Aim);
                    if (aimed < .4f) e.anim.Hold(Clip("brake"), aimed < .2f ? 5 : 6); else e.anim.Hold(Clip("aim"), (int)(clock / .11f) % 8);
                    Leak(Mathf.Lerp(.12f, .06f, aimed), dt);
                    if (wait > WindupFlashLead && gap <= WindupFlashLead) e.FlashNow(WindupFlashLead);
                    if (gap <= 0f) NextRun();
                    return false;
                }
                Gallop(wild ? Wild : Speed, dt, dmg);
                if (Mathf.Abs(at - endX) > .02f) return false;
                RunsDone = run;
                if (leaves) { side = (int)e.facing; Go(Leg.Gone); return false; }
                gap = wild ? WildSkid : Skid; aiming = false;
                GameAudio.Action(GameAudio.Cue.Hoof, e.body.x, .7f);
                Puff(e.body.x + e.facing * 2.1f, e.body.depth - .2f, 2, e.facing < 0f); Puff(e.body.x + e.facing * 1.1f, e.body.depth + .3f, -1, e.facing > 0f);
                return false;
            }
            internal override bool StrikeTick(float dt, int dmg)
            {
                switch (e.bossMove.id)
                {
                    case "charge": case "swap": return Runs(dt, dmg, false);
                    case "horn":
                        if ((nextDrop -= dt) <= 0f && run < runs) { nextDrop = DropEvery; Release(dmg); }
                        return Runs(dt, dmg, true);
                    case "stomp": e.anim.Hold(e.moveClip, clock < .16f ? 5 : 6); break;
                    case "cut":
                        e.anim.Hold(e.moveClip, clock < .05f ? 5 : clock < .16f ? 6 : 7);
                        if (clock < .16f) e.StrikeArea(CutMark, dmg, true, e.facing, hit, hitS);
                        break;
                    case "counter":
                        e.body.x = Mathf.MoveTowards(e.body.x, endX, 12f * dt); e.anim.Hold(e.moveClip, clock < .1f ? 3 : clock < .2f ? 4 : clock < .3f ? 5 : 6);
                        if (clock < .15f) e.StrikeArea(new AttackFootprint(e.body.x + e.facing * 2.2f, e.body.depth, 1.9f, .5f, SpriteFactory.Kind.ThreatBox, e.facing), dmg, true, e.facing, hit, hitS);
                        break;
                    case "guard": return Stand(dt);
                    case "leap": return Fly(dt, dmg);
                    case "spin":
                        e.anim.Hold(e.moveClip, 2 + Mathf.Min(4, (int)(clock / .075f)));
                        if (Ahead > 2.2f) e.body.x = ClampX(e.body.x + e.facing * 2.4f * dt);
                        if (clock < .34f) e.StrikeArea(Round_, dmg, true, 0f, hit, hitS);
                        break;
                }
                return false;
            }
            internal override void RecoverPose(float done)
            {
                switch (e.bossMove.id)
                {
                    case "charge": case "horn": Vent(done * e.recoverTotal, e.recoverTotal); break;
                    case "swap": e.anim.Hold(e.idle, 0); break;
                    case "stomp": e.anim.Hold(Clip("rein"), done < .3f ? 6 : done < .7f ? 7 : 8); break;
                    case "cut": e.anim.Hold(e.moveClip, 8 + Mathf.Min(2, (int)(done * 3f))); break;
                    case "guard": if (broken) e.anim.Hold(Clip("hurt"), Mathf.Min(4, (int)(done * 7f))); else e.anim.Hold(e.moveClip, 2 - Mathf.Min(2, (int)(done * 3f))); break;
                    case "leap": case "spin": e.anim.Hold(done < .75f ? e.moveClip : Clip("foot-idle"), done < .75f ? (done < .3f ? 7 : 8) : 0); break;
                    default: e.anim.Hold(e.moveClip, done < .5f ? 7 : 8); break;
                }
            }

            // -------------------------------------------------------------- sabre and lance
            const float NearSide = .45f;                                    // he rides that much further into the room than the hero he cuts at
            AttackFootprint CutMark => new AttackFootprint(e.body.x + e.facing * 1.6f, e.body.depth - NearSide, 1.45f, .8f, SpriteFactory.Kind.ThreatBox, e.facing);
            /// What the thrust hurts, from so far ahead of him to so far (主创 12-24: not tied to the picture of the lance). The gust
            /// "ape-lance-edge" is drawn from the one to the other: that is what shows how far it goes.
            const float HurtFrom = 2.6f, HurtTo = 5.6f;
            /// The lance (独角鲸长牙, 主创 12-24) is in the pictures of horse and rider: "gallop" with its head
            /// in, "gallop-mid" half out, "gallop-out" all the way. In pixels from the hand: its two steam ports, its point.
            const float Port = 102f, Tip = 154f;
            const float Beat = 4.6f, FirstAt = 1.2f;                        // the head goes out again after so much of a run
            float shot, leak, vented; bool hissed;                          // shot: how far it is out, 0–1
            static Vector3 V(float x, float y, float a) => new Vector3(x, y, a);
            /// Where the hand has it (picture pixels) and how it points (degrees, up is +), frame by frame: scripts/apeknight_art.py lance.
            static readonly Dictionary<string, Vector3[]> Hand = new()
            {
                ["aim"] = new[] { V(132, 151, -11), V(132, 151, -11), V(132, 153, -11), V(132, 153, -11), V(132, 151, -11), V(132, 151, -11), V(132, 153, -11), V(132, 153, -11) },
                ["gallop"] = new[] { V(139, 151, -13), V(139, 151, -13), V(138, 154, -8), V(137, 156, -6), V(137, 153, -7), V(138, 149, -12), V(139, 148, -14), V(139, 148, -15) },
                ["crouch"] = new[] { V(133, 151, -10), V(137, 153, -9) },
                ["brake"] = new[] { V(143, 162, -2), V(142, 161, 0), V(143, 163, 1), V(144, 163, 0), V(141, 159, -1), V(141, 159, -1), V(132, 151, -11), V(132, 151, -11) },
            };
            Vector3 Held { get { var v = e.view; return v.clip && Hand.TryGetValue(v.clip.id.StartsWith("apeknight-gallop", System.StringComparison.Ordinal) ? "gallop" : v.clip.id.Substring("apeknight-".Length), out var at) ? at[Mathf.Clamp(v.frame, 0, at.Length - 1)] : V(132, 151, -11); } }
            /// A point of the lance, so many pixels ahead of the hand and above its line, in the world.
            Vector3 OnLance(float along, float up = 0f)
            {
                var h = Held; float a = h.z * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
                return Art(h.x + c * along - s * up, h.y - s * along - c * up);
            }
            /// The opening after the last run: he sits up, the lance still level, and lets the steam off.
            void Vent(float t, float total)
            {
                shot = 0f;
                if (t < .35f) e.anim.Hold(Clip("brake"), 4 + Mathf.Min(3, (int)(t / .35f * 4f))); else e.anim.Hold(Clip("aim"), (int)(t / .11f) % 8);
                if (t < vented) return;
                if (vented <= 0f) { Blast(true, 1.5f); Blast(false, 1.7f); GameAudio.Action(GameAudio.Cue.LanceShot, e.body.x, .72f); }
                vented = t + Mathf.Lerp(.05f, .16f, t / total); Jet(true, Random.Range(.6f, 1.2f)); if (t < total * .7f) Jet(false, Random.Range(.8f, 1.6f));
            }
            /// Steam out of one of the two ports behind its head, backwards: a wisp; or a jet, the upper one the longer.
            /// While he runs the steam stays behind, and passes on the far side of the horse.
            int Behind(bool upper) => e.body.SortingOrder + (leg == Leg.Run && gap <= 0f ? -1 : upper ? 3 : 4);
            void Jet(bool upper, float along) => FxBurst.Play("nose-steam", OnLance(Port - 10f * along, upper ? 9f : -9f), Behind(upper), left: e.facing > 0f, share: true);
            void Blast(bool upper, float big) => FxClip.Play(upper ? "ape-lance-jet-up" : "ape-lance-jet-down", OnLance(Port, upper ? 9f : -9f), Behind(upper), width: 92f * Px * big, flip: e.facing < 0f, tint: Vapour, share: true);
            static readonly Color Vapour = new Color(.8f, .8f, .82f, .92f);
            void Leak(float every, float dt) { if ((leak -= dt) > 0f) return; leak = every; Jet(Random.value < .6f, Random.Range(.7f, 1.2f)); }
            /// Out at once, held, back slowly; by the way it has gone, so that nobody on its line is missed between two of them.
            void Shoot(int dmg)
            {
                float was = shot, on = ran < FirstAt ? 1f : Mathf.Repeat(ran - FirstAt, Beat) / Beat;
                shot = on < .08f ? on / .08f : on < .5f ? 1f : Mathf.Clamp01(1f - (on - .5f) / .4f);
                if (shot > was && was < .2f) { Blast(true, 1f); Blast(false, 1f); gustT = 0f; GameAudio.Action(GameAudio.Cue.LanceShot, e.body.x); }
                float k = DepthBody.Scale(e.body.depth);
                if (shot < .25f) return;
                e.StrikeArea(new AttackFootprint(e.body.x + e.facing * (HurtFrom + HurtTo) * .5f * k, e.body.depth, (HurtTo - HurtFrom) * .5f * k, Deep, SpriteFactory.Kind.ThreatArrow, e.facing), dmg, true, e.facing, hit, hitS, from: e.body.x);
            }
            /// His line is settled and he is about to go, or going.
            internal bool Set => (Doing("charge") || Doing("horn")) && e.State == EnemyState.Strike && (leg == Leg.Gone ? legT >= goneFor * .5f : leg == Leg.Run && (gap <= 0f || aiming && gap <= (Doing("horn") ? WildSetFor : SetFor)));
            /// On the picture of this very frame: at a gallop one frame late is half a step off what it hurts.
            internal override void Seat()
            {
                gustT += Time.deltaTime;
                var data = FxClip.Get("ape-lance-edge"); int f = (int)(gustT / .055f);
                if (data == null || !Mounted || f >= data.frames.Length || e.State != EnemyState.Strike) { Drop(ref gust); return; }
                if (!gust) gust = e.Piece("Ape knight's thrust", "ape-lance-edge", 0);
                float k = DepthBody.Scale(e.body.depth), size = (HurtTo - HurtFrom) * k / data.frames[1].bounds.size.x; var p = OnLance(Tip); float x = e.body.x + e.facing * HurtTo * k;
                gust.sprite = data.frames[f]; gust.transform.position = new Vector3(x, p.y + Mathf.Abs(x - p.x) * Mathf.Tan(Held.z * Mathf.Deg2Rad), 0f);
                gust.transform.rotation = Quaternion.Euler(0f, 0f, Held.z * e.facing); gust.transform.localScale = new Vector3(e.facing * size, size, 1f); gust.sortingOrder = e.body.SortingOrder + 5;
            }
            SpriteRenderer gust; float gustT = 9f;
            /// The lance after the fall: two halves turn over in the air, bounce and lie there; the boiler leaks, slower and slower, and is dead.
            sealed class Half { internal SpriteRenderer sr; internal float fromX, toX, up, t, drip; internal string clip; internal bool down; }
            readonly List<Half> halves = new();
            void Snap()
            {
                foreach (var h in halves) Drop(ref h.sr); halves.Clear();
                float k = Px / ArtPixel, way = e.facing, x = e.body.x;
                foreach (var (clip, to) in new[] { ("ape-lance-front", 3.3f), ("ape-lance-back", .5f) })
                    halves.Add(new Half { clip = clip, sr = e.Piece("Ape knight's broken lance", clip, 0), fromX = x + way * (to > 1f ? .9f : -.2f) * k, toX = ClampX(x + way * to * k), up = (to > 1f ? 2.1f : 1.8f) * k });
                TickHalves(0f);
            }
            void TickHalves(float dt)
            {
                const float Air = .46f, Hop = .2f;
                for (int i = 0; i < halves.Count; i++)
                {
                    var h = halves[i]; h.t += dt; var data = FxClip.Get(h.clip); if (data == null || !h.sr) continue;
                    float d = ClampD(horseD - (i == 0 ? .75f : 1.05f)), k = e.visualScale * DepthBody.Scale(d), a = Mathf.Clamp01(h.t / Air), b = Mathf.Clamp01((h.t - Air) / Hop);
                    float up = a < 1f ? h.up * (1f - a * a) + .9f * a * (1f - a) : .7f * b * (1f - b);
                    h.sr.sprite = data.frames[a < 1f ? Mathf.Min(2, (int)(a * 3f)) : b < 1f ? 3 : h.t < Air + Hop + .07f ? 4 : 5];
                    h.sr.transform.position = Floor(Mathf.Lerp(h.fromX, h.toX, h.t / (Air + Hop)), d, up); h.sr.transform.localScale = new Vector3(horseWay * k, k, 1f); h.sr.sortingOrder = DepthBody.Order(d) - 1;
                    if (!h.down && a >= 1f) { h.down = true; GameAudio.Action(GameAudio.Cue.Block, h.toX, i == 0 ? .7f : .82f); Puff(h.toX, d, -1, horseWay > 0f); }
                    if (i == 1 && h.down && h.t < 3.2f)
                    {   // out of the crack in the boiler, at the piece's front end as it lies
                        if ((h.drip -= dt) > 0f) continue;
                        h.drip = Mathf.Lerp(.1f, .5f, h.t / 3.2f); FxBurst.Play("nose-steam", Floor(h.toX + horseWay * .62f * k, d, .3f * k), h.sr.sortingOrder + 2, left: Random.value < .5f, share: true);
                    }
                }
            }

            // -------------------------------------------------------------- on foot
            static readonly Color Steel = new Color(.8f, .84f, .88f, .8f);
            bool feint, broken, answering; float stand, ringIn, leapIn, toX, toD, fromX, fromD;
            /// Round the hero to his back, off his line while passing him; there he stands, just out of a blade's reach.
            bool Round(float dt)
            {
                var t = e.target; float back = -Mathf.Sign(t.Facing), want = t.X + back * 3.3f;
                if (want < e.minX + e.Girth || want > e.maxX - e.Girth) want = t.X - back * 3.3f;   // his back is to the wall
                float pass = (e.body.x - t.X) * (want - t.X) < 0f ? (t.Depth > (DepthBody.MinDepth + DepthBody.MaxDepth) * .5f ? -1.7f : 1.7f) : 0f;
                float x = Mathf.Abs(want - e.body.x) > .3f ? want : e.body.x, d = ClampD(t.Depth + pass), speed = e.Stats.Get(Stat.MoveSpeed) * (Low(WildAt) ? 2.3f : 1.7f) * dt;
                bool go = Mathf.Abs(x - e.body.x) > .01f || Mathf.Abs(d - e.body.depth) > .15f;
                e.anim.Play(go ? e.move : e.idle);
                if (go) { e.body.x = Mathf.MoveTowards(e.body.x, x, speed); e.body.depth = Mathf.MoveTowards(e.body.depth, d, speed * .7f); }
                return true;
            }
            float Ahead => e.target ? Mathf.Max(0f, (e.target.X - e.body.x) * e.facing) : 4f;   // never onto the hero: the blade is long
            void Quick(string id, float windup) => e.StartBoss(Move(id), windup);
            /// The blade is up: what comes from the front rings off it, and is answered.
            int OnFoot(in HitInfo info)
            {
                if (!Guarding || info.tick || info.dirX == 0f || info.damage <= 0 || info.damage >= e.maxHp * 2) return info.damage;
                bool front = Mathf.Sign(info.dirX) != Mathf.Sign(e.facing), heavy = info.type != HitType.Light || info.meleeFinisher || info.chargePower >= .9f;
                if (front && !heavy)
                {
                    if (ringIn <= 0f)
                    {
                        ringIn = .1f; Rang++; GameAudio.Action(GameAudio.Cue.Block, e.body.x, Random.Range(1.05f, 1.2f)); GameFeel.Shake(.08f, .08f);
                        FxBurst.Play("metal-tick", OnBody(.95f, Random.Range(1.75f, 2.15f)), e.body.SortingOrder + 5, left: e.facing < 0f, share: true);
                    }
                    if (!answering) { answering = true; stand = clock + .12f; }
                    return -1;
                }
                broken = true; EndGlint();
                GameAudio.Action(GameAudio.Cue.ShieldBreak, e.body.x, 1.1f); GameFeel.Quake(e.body.x, .2f, .18f);
                Recover(Rest);
                return info.damage;
            }
            bool Stand(float dt)
            {
                e.anim.Hold(e.moveClip, 3 + (int)(clock / .12f) % 6);
                if (feint) { if (clock > .16f) { Recover(Rest); return true; } return false; }
                if (clock < stand) return false;
                if (answering) { Turn(e.target ? e.target.X - e.body.x : 0f, 0f); Quick("counter", .4f); return true; }
                Recover(Rest); return true;
            }
            AttackFootprint Mark => new AttackFootprint(toX, toD, Move("leap").radius, Move("leap").depthHalf, SpriteFactory.Kind.ThreatEllipse);
            AttackFootprint Round_ => new AttackFootprint(e.body.x, e.body.depth, Move("spin").radius, Move("spin").depthHalf, SpriteFactory.Kind.ThreatEllipse);
            void Lock() { if (!e.target) return; toX = ClampX(e.target.X); toD = ClampD(e.target.Depth); }
            const float LeapFor = .46f, Before = 2.6f;                    // he comes down that far short of it: the blade reaches it
            bool Fly(float dt, int dmg)
            {
                float k = Mathf.Clamp01(clock / LeapFor); bool down = clock >= LeapFor;
                if (!down)
                {
                    e.body.x = Mathf.Lerp(fromX, ClampX(toX - e.facing * Before), k); e.body.depth = Mathf.Lerp(fromD, toD, k); e.body.height = 4f * 1.5f * k * (1f - k);
                    e.anim.Hold(e.moveClip, k < .25f ? 3 : k < .6f ? 4 : 5); e.markedArea = Mark; e.markedArea.Draw(e.tele, e.warningColor, .6f + .4f * k);
                    return false;
                }
                e.body.height = 0f; e.hitHeroes.Clear(); e.hitSummons.Clear(); e.markedArea = Mark; e.HitMarkedArea(dmg, true); e.HideTele();
                e.anim.Hold(e.moveClip, 6);
                FxClip.Play("slash-crescent", OnBody(2.5f, 1f), e.body.SortingOrder + 4, seconds: .26f, width: 3.1f * DepthBody.Scale(e.body.depth), angle: -38f * e.facing, flip: e.facing < 0f, tint: Steel, share: true);
                GameAudio.Action(GameAudio.Cue.GroundSlam, e.body.x, 1.15f); GameAudio.Action(GameAudio.Cue.Sabre, e.body.x, .85f); GameFeel.Quake(e.body.x, .24f, .2f);
                Puff(toX + e.facing * .5f, toD - .15f, 2, e.facing < 0f); Puff(toX - e.facing * .8f, toD + .2f, -1, e.facing > 0f);
                if (Low(WildAt) && Random.value < .6f) { Quick("spin", .42f); return true; }
                Recover(Rest); return true;
            }
            void Sweep()
            {
                FxClip.Play("wind-sweep", OnBody(.1f, 1.45f), e.body.SortingOrder + 4, width: 5.4f * DepthBody.Scale(e.body.depth), flip: e.facing < 0f, tint: Steel, stopAt: 3, follow: e.transform, share: true);
                Puff(e.body.x + e.facing * 1.6f, e.body.depth - .3f, 2, e.facing < 0f); Puff(e.body.x - e.facing * 1.2f, e.body.depth + .3f, -1, e.facing > 0f);
            }

            // ---- light on the sabre: one that runs from the hand to the point, and the glow while he leans on it (scripts/apeknight_art.py)
            SpriteRenderer blade; string bladeClip; float bladeIn, bladeFor, bladeT;
            void Glint(string clip, float after, float seconds) { EndGlint(); bladeClip = "ape-glint-" + clip; bladeIn = after; bladeFor = seconds; bladeT = 0f; }
            void EndGlint() { bladeClip = null; Drop(ref blade); }
            void TickBlade(float dt)
            {
                if (bladeClip == null) return;
                if ((bladeIn -= dt) > 0f) return;
                var data = FxClip.Get(bladeClip); bladeT += dt;
                if (data == null || bladeT >= bladeFor) { EndGlint(); return; }
                if (!blade) blade = e.Piece("Ape knight's blade", bladeClip, 0);
                bool glow = bladeClip.EndsWith("kneel", System.StringComparison.Ordinal); int n = data.frames.Length;
                blade.sprite = data.frames[glow ? (int)((e.State == EnemyState.Down ? kneelT : bladeT) / .17f) % n : Mathf.Min(n - 1, (int)(bladeT / bladeFor * n))];
                float k = e.visualScale * DepthBody.Scale(e.body.depth); blade.transform.position = OnBody(0f, 0f); blade.transform.localScale = new Vector3(e.facing * k, k, 1f);
                blade.sortingOrder = e.body.SortingOrder + 3; blade.color = new Color(1f, 1f, 1f, glow ? Mathf.Clamp01(bladeT / .4f) * (.75f + .25f * Mathf.Sin(bladeT * 9f)) : 1f);
            }
            float kneelT;

            // -------------------------------------------------------------- what the crane lets go of
            sealed class Part { internal SpriteRenderer sr; internal float t; }
            readonly List<Part> parts = new(); int nextPart;
            void Release(int dmg)
            {
                if (!e.target) return;
                bool near = nextPart % 2 == 0; int kind = nextPart++ % 3;
                float x = ClampX(e.target.X + (near ? Random.Range(-.6f, .6f) : (Random.value < .5f ? -1f : 1f) * Random.Range(3f, 5.5f))), d = ClampD(e.target.Depth + (near ? 0f : Random.Range(-1.6f, 1.6f)));
                Drops(x, d, 1.05f, .55f, .95f, dmg, PartClip[kind], "", "metal-fly", GameAudio.Cue.CrateSmash, 1.9f, 0f, (rx, rd) =>
                {
                    PartsDown++; GameFeel.Shake(.16f, .14f); Puff(rx - .7f, rd - .1f, 2, true); Puff(rx + .9f, rd + .15f, -1, false);
                    var sr = e.Piece("Ape knight's part", PartClip[kind], 0); float k = DepthBody.Scale(rd); bool flip = Random.value < .5f;
                    sr.transform.position = Floor(rx, rd); sr.transform.localScale = new Vector3(flip ? -k : k, k, 1f); sr.sortingOrder = DepthBody.Order(rd);
                    parts.Add(new Part { sr = sr, t = 2.6f });
                });
            }
            void TickParts(float dt)
            {
                for (int i = parts.Count - 1; i >= 0; i--)
                {
                    var p = parts[i]; p.t -= dt; p.sr.color = new Color(1f, 1f, 1f, Mathf.Clamp01(p.t / .5f));
                    if (p.t <= 0f) { Drop(ref p.sr); parts.RemoveAt(i); }
                }
            }
            /// Alarm lamps on the rail: dark, and turning while the horn lasts.
            readonly List<SpriteRenderer> lamps = new(), beams = new(); float lampClock;
            void Lamps(float dt)
            {
                var data = FxClip.Get("ape-alarm"); if (data == null) return;
                if (lamps.Count == 0)
                    for (int i = 0; i < 6; i++)
                    {
                        var sr = e.Piece("Ape knight's alarm", "ape-alarm", 0); sr.sortingOrder = DepthBody.Order(DepthBody.MaxDepth) - 15;
                        sr.transform.position = new Vector3(Mathf.Lerp(e.minX, e.maxX, .07f + .17f * i + (i % 2 == 1 ? .025f : 0f)), 2.5f, 0f); lamps.Add(sr);
                        var lit = e.Piece("Ape knight's alarm light", "ape-alarm-lit", 0); lit.sortingOrder = sr.sortingOrder + 1; lit.transform.position = sr.transform.position; lit.enabled = false; beams.Add(lit);
                    }
                lampClock += dt; bool on = Horning;
                var beam = FxClip.Get("ape-alarm-lit");
                for (int i = 0; i < lamps.Count; i++)
                {
                    int side = (int)(lampClock / .19f + i * .7f) % 2;
                    lamps[i].sprite = data.frames[on ? 1 + side : 0]; beams[i].enabled = on && beam != null; if (beams[i].enabled) beams[i].sprite = beam.frames[side];
                }
            }

            // -------------------------------------------------------------- the horse goes, and he with it
            const float FlyFor = .5f, SeatPx = 76f, FarPx = 226f;
            SpriteRenderer horse; float horseX, horseD, horseWay, horseT, horseV, flyFrom, flyTo, flight;
            /// The horse is on its own from here: it stumbles on and comes apart. He wears his own pictures.
            void Leave(bool loud)
            {
                mount = 0f; broke = false; horseWay = e.facing; horseX = e.body.x; horseD = e.body.depth; horseT = 0f;
                horseV = Doing("charge") && e.State == EnemyState.Strike && gap <= 0f ? 7f : 2.2f;
                horse = e.Piece("Ape knight's horse", "ape-horse", 0); SeatHorse(); if (armed) Snap(); armed = false;
                e.idle = Clip("foot-idle"); e.move = Clip("foot-move");
                GameAudio.Action(GameAudio.Cue.HorseBreak, horseX);
                if (loud) { GameFeel.Quake(e.body.x, .4f, .3f); FxBurst.Play("stone-break", Art(150f, 190f), e.body.SortingOrder + 3, left: e.facing > 0f, share: true); }
            }
            void Throw()
            {
                float px = Px, way = e.facing;
                Leave(true);
                flyFrom = horseX - way * SeatPx * px; flyTo = horseX - way * FarPx * px; flight = FlyFor;
                float in_ = Mathf.Clamp(flyTo, e.minX + .6f, e.maxX - .6f), miss = Mathf.Abs(in_ - flyTo); flyTo = in_;
                if (miss > .01f) horseV = Mathf.Sqrt(horseV * horseV + 18f * miss);   // no room behind him: the horse slides on that much further (it slows by 9)
                e.body.x = flyFrom;
                Fall("fall", 5, 6, FlyFor, DownSeconds, .66f, false, .25f);
                e.anim.Hold(Clip("fall"), 0);
            }
            void SeatHorse()
            {
                float k = e.visualScale * DepthBody.Scale(horseD);
                horse.transform.position = Floor(horseX, horseD); horse.transform.localScale = new Vector3(horseWay * k, k, 1f); horse.sortingOrder = DepthBody.Order(horseD) - 1;
            }
            void TickHorse(float dt)
            {
                if (!horse) return;
                float was = horseT; horseT += dt; horseV = Mathf.MoveTowards(horseV, 0f, 9f * dt);
                horseX = Mathf.Clamp(horseX + horseWay * horseV * dt, e.minX + 1f, e.maxX - 1f);
                var data = FxClip.Get("ape-horse"); if (data != null) horse.sprite = data.frames[Mathf.Min(8, (int)(horseT / .085f))];
                SeatHorse();
                if (was < .45f && horseT >= .45f)
                {
                    GameAudio.Action(GameAudio.Cue.GroundSlam, horseX, 1.1f); GameFeel.Quake(e.body.x, .2f, .16f);
                    Puff(horseX + horseWay * 1.6f, horseD - .2f, 2, horseWay < 0f); Puff(horseX - horseWay * 1.9f, horseD + .1f, 1, horseWay > 0f); Puff(horseX + horseWay * .3f, horseD - .45f, 3, horseWay < 0f);
                }
            }
            protected override void Landed()
            {
                GameAudio.Action(GameAudio.Cue.BossLand, e.body.x, 1.1f); GameFeel.Quake(e.body.x, .2f, .15f);
                Puff(e.body.x - e.facing * .5f, e.body.depth - .15f, 2, e.facing > 0f); Puff(e.body.x + e.facing * 1.5f, e.body.depth + .15f, -1, e.facing < 0f);
                Stars(8f, 50f, .6f);
            }
            void Stars(float x, float y, float seconds) => FxClip.Play("stun-stars", OnBody(x * ArtPixel, y * ArtPixel), e.body.SortingOrder + 6, width: 1.3f, loop: true, duration: seconds, fade: .2f, follow: e.transform, share: true);
            protected override void Lying(float lying, float dt)
            {   // on his back, then on his knees over the sabre
                if (lying < .6f) return;
                if (lying - dt < 1f && lying >= 1f) Stars(70f, 100f, DownSeconds - 1.2f);
                float k = lying - .6f; kneelT = Mathf.Max(0f, k - .5f);
                if (lying - dt < DownSeconds - 1.1f && lying >= DownSeconds - 1.1f) Glint("kneel", 0f, 1.1f);
                e.anim.Hold(Clip("kneel"), k < .5f ? (int)(k / .125f) : 4 + (int)((k - .5f) / .17f) % 4);
            }
            protected override bool RisePose(float k) { e.anim.Hold(Clip("rise"), Mathf.Min(7, (int)(k * 8f))); return true; }
            protected override void Risen() { leapIn = 3f; if (!AiPaused && e.attackCd < 5f && Near(out _)) { Turn(e.target.X - e.body.x, 0f); Quick("spin", .4f); } }

            internal override void EndMove() { if (leg != Leg.None) { leg = Leg.None; e.body.x = ClampX(e.body.x); } EndGlint(); e.body.height = 0f; gap = 0f; aiming = false; shot = 0f; gustT = 9f; if (Doing("horn")) Shade(Color.clear, .01f); }
            internal override void End()
            {
                foreach (var p in parts) Drop(ref p.sr); parts.Clear();
                for (int i = 0; i < lamps.Count; i++) { var l = lamps[i]; Drop(ref l); l = beams[i]; Drop(ref l); } lamps.Clear(); beams.Clear();
                Drop(ref horse); EndGlint(); Drop(ref gust); foreach (var h in halves) Drop(ref h.sr); halves.Clear();
            }
        }
    }
}
