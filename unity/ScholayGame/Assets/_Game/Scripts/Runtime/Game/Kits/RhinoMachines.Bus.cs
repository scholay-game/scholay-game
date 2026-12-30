using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 犀牛公交车 (主创 12-23, kind 3): a floating iron deck. Whoever jumps onto it or presses F beside it is up there with all his
    /// usual moves, carried along (Rider); he walks off an edge and falls. At either end one of them may take the wheel (F, and F
    /// again to let go) and drives it any of four ways; nobody driving, it goes to and fro by itself. The gun on its rail and the
    /// 狐獴长矛手, five less one for every teammate in a LAN game, go for the nearest enemy by themselves. Its jets burn whoever
    /// is under it. Cast again once he is off it, it runs out the way he faces and blows up; at the end of its 30 s it falls.
    /// The solo companions neither ride nor count.
    internal sealed partial class RhinoMachines
    {
        const int BusKind = 3;
        const float BusFrom = 3.4f, BusArrives = .55f, BusBreakSeconds = .95f;
        const float BusRunSpeed = 1.1f, BusGetUp = .4f, BusStop = .28f;   // driven: times his run; by itself: BusStroll, BusPatrol either side
        const float BusStroll = 1.6f, BusPatrol = 5f, BusWaits = 3f, BusTurns = .9f, BusRush = 8.5f;
        const float DeckReach = 4.3f, DeckDeep = 1.3f, OffDeck = .8f, NearestIn = .5f, JumpsOnFrom = .5f, HopsUp = .32f, WheelFrom = 2.3f;
        const float EndPush = .26f, EdgePush = .2f;   // seconds of walking against an edge before he is over it
        const float ShotReach = 10f, SpearEvery = 2.4f, SpearLetGo = RhinoBus.LetsGo, SpearShown = RhinoBus.Thrown, SpearGap = SpearEvery / RhinoBus.Seats, BurstEvery = 1.4f, SlugEvery = .075f;
        const int SpearDamage = 12, SlugDamage = 4, Burst = 4, JetDamage = 10;
        const float JetEvery = 3f, JetDeep = .32f;

        /// One of them on the deck. add, sag: what is left of the way from where he came on to where he stands.
        sealed class Rider
        {
            internal PlayerController actor;
            internal Vector2 add;
            internal float sag, push, since, hopAt = -10f, side = 1f;
            internal Vector3 hopFrom;
            internal Vector2 spot;   // along and across the deck, where a hop or the wheel puts him
            internal bool hopping;
        }
        readonly Dictionary<PlayerController, Rider> deck = new();
        /// Going down off its near or far edge: how much floor depth is still to go, and how fast. Dead: he falls like a stone.
        sealed class Faller { internal PlayerController actor; internal float depth, speed, drop; internal bool dead; }
        readonly List<Faller> fallers = new();
        static readonly Dictionary<PlayerController, RhinoMachines> decks = new();

        PlayerController pilot;
        float busDrop, busFall, busBelow, bornAt, home, dwell, strollWay, hoverAt, gunNext, slugNext, spearGap, dustAt;
        int slugsLeft, slugsFired;
        bool strolling;
        Enemy gunTarget;
        readonly float[] manNext = new float[RhinoBus.Seats], manThrows = new float[RhinoBus.Seats];
        readonly Enemy[] manTarget = new Enemy[RhinoBus.Seats];
        readonly Dictionary<Enemy, float> burned = new();

        /// The bus he is standing on (anyone's), or null.
        internal static RhinoMachines DeckUnder(PlayerController actor) =>
            actor && decks.TryGetValue(actor, out var kit) && kit && kit.deck.ContainsKey(actor) ? kit : null;
        Rider OnDeck(PlayerController actor) => actor && deck.TryGetValue(actor, out var rider) ? rider : null;
        /// Where that bus is, for a guest that draws its own hero walking about on it (LanSmoothing); null off it or while it carries him.
        internal static Vector2? DeckAt(PlayerController actor) => DeckUnder(actor) is { } kit && kit.vehicle != null && !kit.deck[actor].hopping ? kit.vehicle.Position : null;

        /// A place on a bus at `bus`, kept between its edges: what the host does with one who walks about on it (CarryDeck).
        internal static Vector2 HoldOnDeck(Vector2 at, Vector2 bus)
        {
            float half = RhinoBus.HalfDeck * DepthBody.Scale(bus.y);
            return new Vector2(Mathf.Clamp(at.x, bus.x - half, bus.x + half), Mathf.Clamp(at.y, bus.y + RhinoBus.Front, bus.y + RhinoBus.Back));
        }

        void NewBus(bool falls)
        {
            busDrop = falls ? 1f : 0f; busFall = busBelow = 0f; bornAt = Time.time; home = vehicle.Position.x;
            strolling = false; dwell = 0f; strollWay = owner.Facing < 0f ? -1f : 1f; hoverAt = dustAt = 0f;
            pilot = null; gunTarget = null; slugsLeft = 0; gunNext = Time.time + .9f; burned.Clear();
            for (int i = 0; i < manNext.Length; i++) { manNext[i] = Time.time + 1f + SpearEvery / RhinoBus.Seats * i; manThrows[i] = 0f; manTarget[i] = null; }
            GameAudio.Action(GameAudio.Cue.BusHover, vehicle.Position.x);
        }

        /// Five straps are taken in a solo game; every teammate in a LAN game takes one.
        int Spearmen()
        {
            if (!LanSession.InGame || !owner.Level) return RhinoBus.Seats;
            int heroes = 0;
            foreach (var hero in owner.Level.Heroes) if (hero && hero.LanSeat >= 0 && hero.Companion == null) heroes++;
            return Mathf.Clamp(RhinoBus.Seats + 1 - heroes, 2, RhinoBus.Seats);
        }

        void TickBus(Machine v, float dt)
        {
            var was = v.Position; float scaleWas = DepthBody.Scale(was.y), speedWas = truckSpeed.x;
            if (pilot && (!pilot.IsAlive || pilot.State == PlayerState.Down || !deck.ContainsKey(pilot))) LetGo();
            float going = 0f, jets = 1f;
            if (v.Breaking)
            {
                jets = 0f; truckSpeed = Vector2.zero;
                if (busBelow < RhinoBus.Fallen)
                {
                    busFall += 26f * dt; busBelow = Mathf.Min(RhinoBus.Fallen, busBelow + busFall * dt);
                    if (busBelow >= RhinoBus.Fallen) { GameAudio.Action(GameAudio.Cue.BossLand, v.Position.x); GameFeel.Shake(.24f, .22f); v.Bus.Touch(1.2f); }
                }
            }
            else if (busSeeking)
            {
                v.MoveTo(detonationPoint, BusRush, dt, owner);
                bool arrived = (v.Position - detonationPoint).sqrMagnitude < .00001f;
                if (arrived || BusRams(v) || (v.Position - was).sqrMagnitude < .000001f)
                {
                    v.Bus.Bury();
                    Explode(v, BlastRadii(BusKind).x, 65, Bus);
                    ClearVehicle();
                    return;
                }
                going = v.Face; jets = 1.7f;
            }
            else if (busDrop > 0f)
            {
                busDrop = Mathf.Max(0f, busDrop - dt / BusArrives);
                jets = Mathf.Lerp(1.6f, .4f, busDrop);
                if (busDrop <= 0f) { v.Bus.Touch(2.2f); GameFeel.Shake(.14f, .16f); Dust(v, 5); }
            }
            else
            {
                Vector2 want, full;
                if (pilot)
                {
                    want = steer;
                    full = new Vector2(pilot.Def.runSpeed, pilot.Def.depthSpeed) * (BusRunSpeed * pilot.Stats.Get(Stat.MoveSpeed));
                }
                else { want = new Vector2(Stroll(v, dt), 0f); full = new Vector2(BusStroll, 1f); }
                Roll(v, want, full, BusGetUp, BusStop, dt);
                if (!pilot && strolling && want.x != 0f && Mathf.Abs(v.Position.x - was.x) < BusStroll * dt * .05f && Mathf.Abs(speedWas) > .3f) Turn();   // the room ends here
                going = Mathf.Clamp(truckSpeed.x / (pilot ? full.x : 4f), -1f, 1f);
            }
            steer = Vector2.zero;
            int heading = Mathf.Abs(truckSpeed.x) > .25f || busSeeking ? (busSeeking ? v.Face : truckSpeed.x) > 0f ? 1 : -1 : 0;
            v.Bus.SetMen(Spearmen());
            v.Bus.Place(v.Position, busDrop * busDrop * BusFrom - busBelow, going, busSeeking || dt <= 0f ? 0f : (truckSpeed.x - speedWas) / dt, jets, heading, v.Body.color, dt);

            CarryDeck(v, was, scaleWas, dt);
            if (v.Breaking) return;
            if (Time.time >= hoverAt) { hoverAt = Time.time + 1.2f; GameAudio.Action(GameAudio.Cue.BusHover, v.Position.x, busSeeking ? 1.25f : 1f + .1f * Mathf.Abs(going)); }
            if (busSeeking || busDrop > 0f) return;
            JumpsOn(v);
            Jets(v);
            Gun(v, dt);
            Spears(v);
        }

        /// To and fro about where it was left: it waits for the first of them, or a while.
        float Stroll(Machine v, float dt)
        {
            if (!strolling)
            {
                if (deck.Count == 0 && Time.time < bornAt + BusWaits) return 0f;
                strolling = true; home = v.Position.x; dwell = .4f;
            }
            if ((dwell -= dt) > 0f) return 0f;
            if ((v.Position.x - home) * strollWay > BusPatrol) { Turn(); return 0f; }
            return strollWay;
        }
        void Turn() { strollWay = -strollWay; dwell = BusTurns; }

        void LetGo()
        {
            var who = pilot; pilot = null;
            if (!who) return;
            RhinoSeatRider.Stand(who, this, false);
            strolling = true; home = vehicle?.Position.x ?? 0f; dwell = 1.2f;
        }

        // ------------------------------------------------------------------ on the deck

        /// They keep their place on it while it moves; what they walked since the last frame is theirs.
        void CarryDeck(Machine v, Vector2 was, float scaleWas, float dt)
        {
            if (deck.Count == 0) return;
            float scale = DepthBody.Scale(v.Position.y);
            foreach (var rider in new List<Rider>(deck.Values))
            {
                var actor = rider.actor;
                if (!actor || !actor.gameObject.activeInHierarchy) { Off(rider); continue; }
                var body = actor.Body;
                if (!actor.IsAlive) { FallDead(rider, v); continue; }
                if (rider.hopping)
                {
                    float t = Mathf.Clamp01((Time.time - rider.hopAt) / HopsUp);
                    var to = new Vector3(v.Position.x + rider.spot.x * scale, v.Position.y + rider.spot.y, v.Bus.DeckLift(rider.spot.x));
                    var on = Vector3.Lerp(rider.hopFrom, to, Mathf.SmoothStep(0f, 1f, t));
                    body.x = on.x; body.depth = on.y; body.height = 0f; body.deckLift = 0f;
                    body.seatLift = Mathf.Lerp(rider.hopFrom.z, to.z, t) + 4f * t * (1f - t) * .75f;
                    body.Sync();
                    if (t >= 1f) { rider.hopping = false; if (pilot != actor) RhinoSeatRider.Stand(actor, this, false); }
                    continue;
                }
                var at = new Vector2((body.x - rider.add.x - was.x) / scaleWas, body.depth - rider.add.y - was.y);
                if (pilot == actor) at = rider.spot = Vector2.MoveTowards(rider.spot, new Vector2(rider.side * RhinoBus.Wheel, -.03f), 4f * dt);
                else
                {
                    if (Mathf.Abs(at.x) > RhinoBus.HalfDeck + 2.4f || Mathf.Abs(at.y) > 1.6f) { Off(rider); body.Sync(); continue; }   // put somewhere else altogether
                    bool up = body.height > .02f;
                    float endways = Mathf.Abs(at.x) - RhinoBus.HalfDeck;
                    if (up && endways > 1.35f) { LeaveDeck(rider, 0f, 0f, 0f); continue; }   // jumped clear over the head
                    bool near = at.y < RhinoBus.Front - .001f, far = at.y > RhinoBus.Back + .001f;
                    if (!up && endways > .001f)
                    {
                        rider.push += dt;
                        if (rider.push > EndPush && OverEnd(rider, v, Mathf.Sign(at.x), scale)) continue;
                    }
                    else if (!up && (near || far))
                    {
                        rider.push += dt;
                        if (rider.push > EdgePush && OverEdge(rider, v, near)) continue;
                    }
                    else rider.push = Mathf.Max(0f, rider.push - dt);
                    if (!up) at.x = Mathf.Clamp(at.x, -RhinoBus.HalfDeck, RhinoBus.HalfDeck);
                    at.y = Mathf.Clamp(at.y, RhinoBus.Front, RhinoBus.Back);
                    rider.spot = at;
                }
                rider.add *= Mathf.Exp(-dt / .05f);
                rider.sag = Mathf.MoveTowards(rider.sag, 0f, 7f * dt);
                body.x = v.Position.x + at.x * scale + rider.add.x;
                body.depth = v.Position.y + at.y + rider.add.y;
                body.deckLift = v.Bus.DeckLift(at.x);
                body.seatLift = body.deckLift - rider.sag;
                body.Sync();
            }
        }

        /// Jumped up beside it or over it and coming down: the deck catches him.
        void JumpsOn(Machine v)
        {
            if (!owner.Level) return;
            float scale = DepthBody.Scale(v.Position.y);
            foreach (var hero in owner.Level.Heroes)
            {
                if (!hero || !hero.IsAlive || hero.Companion != null || !hero.FallingFree || deck.ContainsKey(hero) || hero.Body.seatLift > .05f || OnVehicle(hero) || fallers.Exists(f => f.actor == hero)) continue;   // nobody who is just falling off it
                var at = new Vector2((hero.X - v.Position.x) / scale, hero.Depth - v.Position.y);
                float lift = v.Bus.DeckLift(at.x), high = hero.Body.height;
                if (Mathf.Abs(at.x) > RhinoBus.HalfDeck + .45f || Mathf.Abs(at.y) > .55f || high > lift + .15f || high < lift - JumpsOnFrom) continue;
                ComesOn(hero, at, high, lift);
                hero.Body.height = Mathf.Max(0f, high - lift);
                hero.Body.seatLift = Mathf.Min(high, lift); hero.Body.deckLift = lift;
                hero.Body.Sync();
            }
        }

        Rider ComesOn(PlayerController hero, Vector2 at, float high, float lift)
        {
            float scale = DepthBody.Scale(vehicle.Position.y);
            var on = new Vector2(Mathf.Clamp(at.x, -RhinoBus.HalfDeck + .05f, RhinoBus.HalfDeck - .05f), Mathf.Clamp(at.y, RhinoBus.Front + .02f, RhinoBus.Back - .02f));
            var rider = new Rider { actor = hero, spot = on, add = new Vector2((at.x - on.x) * scale, at.y - on.y), sag = Mathf.Max(0f, lift - high), since = Time.time };
            deck[hero] = rider; decks[hero] = this;
            fallers.RemoveAll(f => f.actor == hero);
            if (hero == owner) ownerExited = false;
            return rider;
        }

        /// 空格+L: it comes down under him and he lands on it from where he was in the air.
        void BoardFrom(PlayerController hero, float high)
        {
            var v = vehicle; float scale = DepthBody.Scale(v.Position.y);
            var at = new Vector2((hero.X - v.Position.x) / scale, hero.Depth - v.Position.y);
            float lift = v.Bus.DeckLift(at.x);
            ComesOn(hero, at, high, lift);
            hero.Body.seatLift = Mathf.Min(high, lift); hero.Body.deckLift = lift;
            hero.Body.Sync();
            v.Bus.Touch(1.6f);
        }

        /// F: up from the floor beside it, to the wheel at one of its ends, and away from the wheel again.
        bool DeckInteract(PlayerController actor)
        {
            var v = vehicle; var rider = OnDeck(actor);
            if (rider == null)
            {
                float scale = DepthBody.Scale(v.Position.y);
                var from = new Vector3(actor.X, actor.Depth, actor.Body.height);
                rider = ComesOn(actor, new Vector2((actor.X - v.Position.x) / scale, -.04f), 0f, 0f);
                rider.spot = new Vector2(Mathf.Clamp(rider.spot.x, -RhinoBus.Wheel, RhinoBus.Wheel), -.04f);
                rider.add = Vector2.zero; rider.hopFrom = from; rider.hopAt = Time.time; rider.hopping = true;
                RhinoSeatRider.Stand(actor, this, true);
            }
            else if (pilot == actor) LetGo();
            else if (AtWheel(rider))
            {
                pilot = actor; rider.since = Time.time; rider.side = Mathf.Sign(rider.spot.x);
                truckSpeed *= .5f;
                actor.Face(rider.side);
                RhinoSeatRider.Stand(actor, this, true, shade: true);
            }
            else return false;
            GameAudio.Action(GameAudio.Cue.Jump, actor.X);
            return true;
        }

        bool AtWheel(Rider rider) => !pilot && !rider.hopping && Mathf.Abs(rider.spot.x) >= WheelFrom && rider.actor.Body.height <= .02f && rider.actor.State == PlayerState.Free;

        /// What F would do for someone up there: the cap at a free wheel, for a moment once he drives, nothing in between.
        string DeckHint(PlayerController actor)
        {
            var rider = OnDeck(actor);
            if (pilot == actor) return Time.time - rider.since > CapSeconds ? QuietHint : "F ";
            return AtWheel(rider) ? "F " : null;
        }

        /// Off it and into the air: his own fall takes over from the height he stood at.
        void LeaveDeck(Rider rider, float along, float across, float hop)
        {
            var actor = rider.actor; float lift = actor.Body.seatLift;
            Off(rider);
            actor.FallFrom(lift, along, hop);
            if (along == 0f && across == 0f) return;
            float seconds = (hop + Mathf.Sqrt(hop * hop + 64f * lift)) / 32f;
            fallers.Add(new Faller { actor = actor, depth = across, speed = Mathf.Abs(across) / Mathf.Max(.15f, seconds * .8f) });
        }

        /// Off the list, standing where he is.
        void Off(Rider rider)
        {
            var actor = rider.actor;
            deck.Remove(actor);
            if (decks.TryGetValue(actor, out var kit) && kit == this) decks.Remove(actor);
            if (pilot == actor) { RhinoSeatRider.Stand(actor, this, false); pilot = null; strolling = true; home = vehicle?.Position.x ?? 0f; dwell = 1.2f; }
            if (!actor) return;
            if (rider.hopping) RhinoSeatRider.Stand(actor, this, false);
            actor.Body.seatLift = actor.Body.deckLift = 0f;
            if (actor == owner) ownerExited = true;
        }

        /// Past one of the heads. False where the room ends: it holds him.
        bool OverEnd(Rider rider, Machine v, float way, float scale)
        {
            float to = v.Position.x + way * (v.Width * .5f + .35f) * scale;
            if (to < owner.minX || to > owner.maxX || RoomSpace.Walk != null && !RoomSpace.Walk.Free(to, rider.actor.Depth)) return false;
            const float hop = 4.6f;   // over the horn
            float lift = rider.actor.Body.seatLift, seconds = (hop + Mathf.Sqrt(hop * hop + 64f * lift)) / 32f;
            LeaveDeck(rider, (to - rider.actor.X) / seconds, 0f, hop);
            return true;
        }

        bool OverEdge(Rider rider, Machine v, bool near)
        {
            float to = v.Position.y + (near ? -OffDeck : .72f);
            if (to < DepthBody.MinDepth - .01f || to > DepthBody.MaxDepth || RoomSpace.Walk != null && !RoomSpace.Walk.Free(rider.actor.X, to)) return false;
            LeaveDeck(rider, 0f, to - rider.actor.Depth, near ? 1.5f : 3.5f);
            return true;
        }

        void FallDead(Rider rider, Machine v)
        {
            var actor = rider.actor; float lift = actor.Body.seatLift;
            Off(rider);
            actor.Body.seatLift = lift;
            float to = Mathf.Max(DepthBody.MinDepth, v.Position.y - OffDeck);
            fallers.Add(new Faller { actor = actor, dead = true, depth = to - actor.Depth, speed = 2f });
        }

        void TickFallers(float dt)
        {
            for (int i = fallers.Count - 1; i >= 0; i--)
            {
                var f = fallers[i]; var actor = f.actor;
                if (!actor || !actor.gameObject.activeInHierarchy) { fallers.RemoveAt(i); continue; }
                var body = actor.Body;
                float step = Mathf.MoveTowards(0f, f.depth, f.speed * dt);
                f.depth -= step; body.depth += step;
                if (f.dead) { f.drop += 26f * dt; body.seatLift = Mathf.Max(0f, body.seatLift - f.drop * dt); }
                body.Sync();
                if (f.dead ? body.seatLift <= 0f : body.height <= 0f && actor.State != PlayerState.Air) fallers.RemoveAt(i);
            }
        }

        /// Everybody jumps clear: it is about to run off or to blow up.
        void AllOff()
        {
            var v = vehicle; float scale = DepthBody.Scale(v.Position.y);
            foreach (var rider in new List<Rider>(deck.Values))
            {
                if (!rider.actor) { Off(rider); continue; }
                float way = Mathf.Sign(rider.spot.x);
                if (Mathf.Abs(rider.spot.x) > 2f && OverEnd(rider, v, way, scale)) continue;
                LeaveDeck(rider, 0f, Mathf.Max(DepthBody.MinDepth, v.Position.y - OffDeck) - rider.actor.Depth, 3.2f);
            }
            pilot = null;
        }

        /// It is gone without a word (the room changes, he is switched out): they stand on the floor under it.
        void ClearDeck()
        {
            foreach (var rider in new List<Rider>(deck.Values)) { var actor = rider.actor; Off(rider); if (actor) actor.Body.Sync(); }
            deck.Clear(); pilot = null; busDrop = 0f;
        }
        void LandFallers()
        {
            foreach (var f in fallers) if (f.actor && f.dead) { f.actor.Body.seatLift = 0f; f.actor.Body.Sync(); }
            fallers.Clear();
        }
        static void OffDeckNow(PlayerController actor)
        {
            if (DeckUnder(actor) is { } kit) { kit.Off(kit.deck[actor]); actor.Body.Sync(); }
        }

        // ------------------------------------------------------------------ what it does to them

        /// Its flames on whoever is under it.
        void Jets(Machine v)
        {
            float half = v.Width * .5f * DepthBody.Scale(v.Position.y) - .7f;
            foreach (var e in Enemy.AttackTargets.ToArray())
            {
                if (!e || !e.Alive || e.Cage || Mathf.Abs(e.X - v.Position.x) > half || Mathf.Abs(e.Depth - v.Position.y) > JetDeep) continue;
                if (burned.TryGetValue(e, out float again) && Time.time < again) continue;
                burned[e] = Time.time + JetEvery;
                float way = e.X >= v.Position.x ? 1f : -1f;
                Deal(e, Scaled(JetDamage, v.Power), HitType.Down, Element.Fire, way, 5f, false, .3f);
            }
            if (Time.time < dustAt) return;
            dustAt = Time.time + Random.Range(.16f, .34f);
            Dust(v, 1);
        }

        void Dust(Machine v, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float at = Random.Range(-3.4f, 3.4f);
                FxBurst.Play("thopter-draft", Floor.Point(v.Position.x + at * DepthBody.Scale(v.Position.y), v.Position.y - .06f, .04f), Floor.Order(v.Position.y) + 44, left: at < 0f, share: true);
            }
        }

        internal void Deal(Enemy e, int damage, HitType type, Element element, float way, float knock, bool light, float proc)
        {
            var result = DamageSystem.Deal(new DamagePacket {
                attacker = owner, owner = owner, source = DamageSource.Skill, min = damage, max = damage, procCoef = proc, element = element, move = "rhino.fumbo.ride.ult",
                reaction = new HitInfo { type = type, dirX = way, knock = knock, point = e.Center, shake = type == HitType.Down ? .08f : 0f, tick = light }
            }, e);
            if (result.damage > 0) MachineHits++;
        }

        static bool InReach(Enemy e, Machine v) => e && e.Alive && Mathf.Abs(e.X - v.Position.x) <= ShotReach + 1f;

        void Gun(Machine v, float dt)
        {
            if (slugsLeft <= 0 || !InReach(gunTarget, v)) gunTarget = Closest(v.Position, ShotReach);
            bool aimed = v.Bus.Aim(gunTarget ? gunTarget.Center : (Vector3?)null, dt);
            if (!gunTarget) { slugsLeft = 0; return; }
            if (slugsLeft <= 0)
            {
                if (!aimed || Time.time < gunNext) return;
                gunNext = Time.time + BurstEvery; slugsLeft = Burst; slugNext = 0f;
                GameAudio.Action(GameAudio.Cue.BusGun, v.Position.x);
            }
            if (Time.time < slugNext) return;
            slugNext = Time.time + SlugEvery; slugsLeft--; slugsFired++;
            var mouth = v.Bus.GunMouth(slugsFired);
            Fx.MuzzleFlash(mouth, v.Bus.GunAngle, Floor.Order(v.Position.y) + 2, .8f, share: true);
            v.Bus.Kick();
            DeckShot.Launch(this, RhinoRigArt.BusSlug, mouth, v.Position.y, gunTarget, Scaled(SlugDamage, v.Power), 24f, 0f, true);
            MissilesFired++;
        }

        /// Each on his own count, one after another.
        void Spears(Machine v)
        {
            for (int i = 0; i < RhinoBus.Seats; i++)
            {
                if (!v.Bus.HasMan(i)) { manThrows[i] = 0f; continue; }
                if (manThrows[i] > 0f)
                {
                    float t = Time.time - manThrows[i];
                    if (manTarget[i] != null && t >= SpearLetGo)
                    {
                        var foe = InReach(manTarget[i], v) ? manTarget[i] : Closest(v.Position, ShotReach);
                        manTarget[i] = null;
                        if (foe)
                        {
                            DeckShot.Launch(this, RhinoRigArt.Spear, v.Bus.Hand(i), v.Position.y + RhinoBus.DeckFar, foe, Scaled(SpearDamage, v.Power), 17f, .35f, false);
                            GameAudio.Action(GameAudio.Cue.BusSpear, v.Position.x);
                            MissilesFired++;
                        }
                    }
                    if (t >= SpearShown) { manThrows[i] = 0f; v.Bus.Pose(i, false, 0f); }
                    continue;
                }
                if (Time.time < manNext[i] || Time.time < spearGap) continue;
                var target = Closest(v.Position, ShotReach);
                if (!target) { spearGap = Time.time + SpearGap; continue; }   // nobody about: when somebody comes they still begin one after another
                manNext[i] = Time.time + SpearEvery;
                manThrows[i] = Time.time; manTarget[i] = target; spearGap = Time.time + SpearGap;
                v.Bus.Pose(i, true, target.X >= v.Position.x ? 1f : -1f);
            }
        }

        /// 30 s are up: they jump clear, the jets go out, it drops, comes apart, then blows up along its length.
        void EndBus()
        {
            var v = vehicle;
            if (!v.Breaking)
            {
                AllOff();
                v.Breaking = true; busSeeking = false;
                v.Body.color = Color.white;
                v.Bus.Break();
                evacuating = true;
                evacuationEnds = Time.time + BusBreakSeconds;
                GameAudio.Action(GameAudio.Cue.MetalDeath, v.Position.x);
            }
            if (Time.time < evacuationEnds) return;
            v.Bus.Bury();
            Explode(v, BlastRadii(BusKind).x, 65, Bus);
            ClearVehicle();
        }
    }

    /// A spear or a round from the 公交车, on its way to one enemy: it hits whom it was meant for, wherever he has gone.
    internal sealed class DeckShot : MonoBehaviour
    {
        RhinoMachines machines;
        Enemy target;
        SpriteRenderer art;
        Vector3 from, goal;
        float depth, goalDepth, seconds, lived, arc;
        int damage;
        bool light;

        internal static void Launch(RhinoMachines owner, string part, Vector3 at, float depth, Enemy target, int damage, float speed, float arc, bool light)
        {
            var art = RhinoRigArt.Layer(null, part, "Deck shot");
            var shot = art.gameObject.AddComponent<DeckShot>();
            shot.machines = owner; shot.art = art; shot.target = target; shot.from = at; shot.goal = target.Center;
            shot.depth = depth; shot.goalDepth = target.Depth; shot.damage = damage; shot.arc = arc; shot.light = light;
            shot.seconds = Mathf.Max(.06f, (shot.goal - at).magnitude / speed);
            shot.Place(0f);
            LanVisual.Track(shot);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || LanMenu.SoloPaused) return;
            if (!machines) { Destroy(gameObject); return; }
            lived += dt;
            bool there = target && target.Alive;
            if (there) { goal = target.Center; goalDepth = target.Depth; }
            if (lived < seconds) { Place(lived / seconds); return; }
            if (there) machines.Deal(target, damage, HitType.Light, Element.None, goal.x >= from.x ? 1f : -1f, light ? 0f : 2f, light, light ? .1f : .45f);
            Destroy(gameObject);
        }

        void Place(float t)
        {
            Vector3 At(float k) => Vector3.Lerp(from, goal, k) + Vector3.up * (4f * k * (1f - k) * arc);
            transform.position = At(t);
            var way = At(Mathf.Min(1f, t + .05f)) - At(Mathf.Max(0f, t - .01f));
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
            float at = Mathf.Lerp(depth, goalDepth, t), scale = DepthBody.Scale(at);
            transform.localScale = new Vector3(scale, scale, 1f);
            art.sortingOrder = Floor.Order(at) + 14;
        }
    }
}

namespace ScholayGame
{
    internal sealed partial class RhinoMachines
    {
        /// The 公交车 as it stands now, for the film's checks and the campaign bot (which the release player compiles too): aboard counts the heroes on the deck, spot is this rhino's place on it.
        internal (Vector2 at, bool ready, bool breaking, bool driven, int aboard, bool on, Vector2 spot, int men)? BusNow =>
            vehicle is { Kind: BusKind } v ? (v.Position, StandsReady, v.Breaking, pilot, deck.Count, OnDeck(owner) != null, OnDeck(owner)?.spot ?? default, Spearmen()) : null;
    }
}
