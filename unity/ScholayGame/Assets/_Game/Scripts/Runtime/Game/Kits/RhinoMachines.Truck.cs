using UnityEngine;

namespace ScholayGame
{
    /// 酸液飞弹车 (主创 12-23, in place of 化学自爆卡车, kind 2): 牛犀犀 stands in the open cab and drives it any of four ways.
    /// The car keeps the side it came with and backs up; only he and the launcher turn. J throws acid from the launcher:
    /// four tubes, one shot empties one, a tube fills again in TubeSeconds. It rams like the old one and no longer drives off
    /// to blow up; at the end of its 30 s it falls apart and explodes.
    internal sealed partial class RhinoMachines
    {
        const int Truck = 2, Tubes = 4;
        const float TruckRun = 1.25f, TruckDepthRun = 1.35f;   // times his own run and depth speed
        const float TruckGetUp = .28f, TruckStop = .16f;       // seconds to full speed and from it to standing
        const float TubeSeconds = .6f, ShotGap = .32f, PressKept = .55f;
        const float TruckBreakSeconds = .72f, TruckGone = .13f, TruckHop = .36f, TruckHopArc = .85f, CabReach = 1.9f, TruckOver = .55f;
        Vector2 steer, truckSpeed;
        float acid = Tubes, acidShotAt, triggerAt = -10f;
        bool trigger;
        internal float AcidLeft => acid;

        const float ThopterHopTime = TruckHop;
        /// How long the car's rider hops in, and how high (the cabs of these two are higher than the 老爷车's).
        static float HopTime(int kind) => kind is Truck or Thopter ? TruckHop : HopSeconds;
        static float HopHeight(int kind) => kind is Truck or Thopter ? TruckHopArc : HopArc;
        /// Boarded at the cab, not anywhere along the car.
        static bool HasCab(int kind) => kind is Truck or Thopter;
        bool StandsReady => vehicle.Kind == Truck ? vehicle.Truck.Landed : vehicle.Kind == BusKind ? busDrop <= 0f && !vehicle.Breaking : vehicle.Kind != Thopter || flown <= 0f && !vehicle.Breaking;

        static bool DrivesTruck(PlayerController actor, out RhinoMachines kit) =>
            actor.TryGetComponent(out kit) && kit.driving && kit.vehicle is { Kind: Truck };

        /// The stick while he stands in the truck or the 扑翼机 (PlayerController.KeepToVehicle).
        internal static void Steer(PlayerController actor, Vector2 move)
        {
            var bus = DeckUnder(actor);
            if (bus ? bus.pilot == actor : actor.TryGetComponent(out bus) && bus.driving && bus.vehicle != null && HasCab(bus.vehicle.Kind)) bus.steer = Vector2.ClampMagnitude(move, 1f);
        }

        /// In the truck's cab blows cost him health only: no stagger, not knocked down or out of it (主创 12-24).
        internal static bool Braced(PlayerController actor) => DrivesTruck(actor, out _);

        /// J while he stands in the truck: the launcher's, not his own shot. Held, it goes on firing.
        internal static bool TruckTrigger(PlayerController actor, bool pressed)
        {
            if (!DrivesTruck(actor, out var kit)) return false;
            kit.trigger = pressed;
            if (pressed) kit.triggerAt = Time.time;
            return true;
        }

        /// Its driver holds it against the room's left (-1) or right (1) end; 0 when not. Its own length keeps him from ever
        /// reaching the end himself, where a walking hero is drawn into the side door (LevelDirector.EdgeDoor).
        internal static int PushesEnd(PlayerController actor, float way)
        {
            if (Mathf.Abs(way) < .5f) return 0;
            var bus = DeckUnder(actor);
            if (bus ? bus.pilot != actor : !(actor.TryGetComponent(out bus) && bus.driving && bus.vehicle != null && HasCab(bus.vehicle.Kind))) return 0;
            var v = bus.vehicle;
            if (v == null || v.Breaking) return 0;
            int end = way < 0f ? -1 : 1;
            return Mathf.Abs(bus.TruckHold(v.Kind, v.Position + new Vector2(end, 0f)).x - v.Position.x) < .06f ? end : 0;
        }

        /// The cab's place on the floor.
        Vector2 Cab(Machine v) => new(v.Position.x + RhinoRideArt.StandX(v.Kind) * DepthBody.Scale(v.Position.y) * v.Face, v.Position.y);

        /// It comes down behind him with its cab at his back, so that F takes him straight in.
        Vector2 TruckSpot(int kind, float face)
        {
            float depth = Mathf.Min(owner.Depth + .5f, DepthBody.MaxDepth);
            return TruckHold(kind, new Vector2(owner.X - RhinoRideArt.StandX(kind) * DepthBody.Scale(depth) * face, depth));
        }

        /// Inside the room: its ends may stand a little over the hero's own limits.
        Vector2 TruckHold(int kind, Vector2 at)
        {
            float half = Mathf.Min(RhinoRideArt.Width(kind) * .5f * DepthBody.Scale(at.y) - TruckOver, (owner.maxX - owner.minX) * .5f);
            bool bus = kind == BusKind;   // it leaves room before it to get down, and its driver is still near enough to go out by the door there (LevelDirector.MazeDoorAt)
            return new Vector2(Mathf.Clamp(at.x, owner.minX + half, owner.maxX - half),
                Mathf.Clamp(at.y, DepthBody.MinDepth + (bus ? NearestIn : 0f), DepthBody.MaxDepth - (bus ? RhinoBus.DeckFar : 0f)));
        }

        void NewTruck()
        {
            acid = Tubes; acidShotAt = 0f; triggerAt = -10f; trigger = false;
            steer = truckSpeed = Vector2.zero;
        }

        void TickTruck(Machine v, float dt)
        {
            var rider = driving ? owner : null;
            if (rider && (!rider.IsAlive || rider.State == PlayerState.Down)) { Dismount(); rider = null; }   // fallen: the truck stays where it is
            if (!v.Breaking && acid < Tubes) acid = Mathf.Min(Tubes, acid + dt / TubeSeconds);

            Vector2 want = Vector2.zero;
            Enemy target = null;
            float side = v.Truck.Side;
            if (rider)
            {
                want = steer; side = rider.Facing;
                target = AcidTarget(v, side);
            }
            steer = Vector2.zero;
            if (v.Breaking || !v.Truck.Landed) want = Vector2.zero;

            float power = owner.Stats.Get(Stat.MoveSpeed);
            var full = new Vector2(owner.Def.runSpeed * TruckRun, owner.Def.depthSpeed * TruckDepthRun) * power;
            var before = truckSpeed;
            var moved = Roll(v, want, full, TruckGetUp, TruckStop, dt);

            if (rider && v.Truck.AimAt(side)) GameAudio.Action(GameAudio.Cue.LauncherSwing, v.Position.x);
            if (v.Truck.Place(v.Position, v.Face, moved, (truckSpeed.x - before.x) / dt, acid, v.Body.color, dt)) TruckLands(v);

            if (!rider) return;
            TruckRams(v, moved, dt);
            bool fire = trigger || Time.time - triggerAt < PressKept;
            if (fire && acid >= 1f && v.Truck.Aimed && v.Truck.Landed && !v.Breaking && Time.time >= acidShotAt) { ThrowAcid(v, side, target); RhinoSeatRider.Pull(rider); }
            Carry(rider, v);
        }

        /// One step the way it is steered, inside the room and round what stands in it; how far it came.
        Vector2 Roll(Machine v, Vector2 want, Vector2 full, float getUp, float stop, float dt)
        {
            truckSpeed = new Vector2(Approach(truckSpeed.x, want.x * full.x, full.x, getUp, stop, dt), Approach(truckSpeed.y, want.y * full.y, full.y, getUp, stop, dt));
            var was = v.Position;
            var to = TruckHold(v.Kind, was + truckSpeed * dt);
            if (RoomSpace.Walk != null) to = RoomSpace.Walk.Free(was.x, was.y) ? RoomSpace.Walk.Slide(was, to) : RoomSpace.Walk.Nearest(to);
            v.Position = to;
            var moved = to - was;
            if (Mathf.Abs(moved.x) < Mathf.Abs(truckSpeed.x) * dt * .3f) truckSpeed.x = 0f;   // against a wall
            if (Mathf.Abs(moved.y) < Mathf.Abs(truckSpeed.y) * dt * .3f) truckSpeed.y = 0f;
            return moved;
        }

        static float Approach(float speed, float want, float full, float getUp, float stop, float dt)
        {
            bool slowing = Mathf.Abs(want) < Mathf.Abs(speed) || want * speed < 0f;
            return Mathf.MoveTowards(speed, want, full * dt / (slowing ? stop : getUp));
        }

        void TruckLands(Machine v)
        {
            GameAudio.Action(GameAudio.Cue.BossLand, v.Position.x);
            GameFeel.Shake(.16f, .16f);
        }

        /// The nearest enemy on that side within reach of the launcher.
        static Enemy AcidTarget(Machine v, float side)
        {
            Enemy best = null; float least = float.PositiveInfinity;
            foreach (var e in Enemy.AttackTargets)
            {
                if (!e || !e.Alive || e.Cage) continue;
                float dx = (e.X - v.Position.x) * side, dd = Mathf.Abs(e.Depth - v.Position.y);
                if (dx < .3f || dx > AcidShell.Range) continue;
                float far = dx + dd * 1.6f;
                if (far < least) { least = far; best = e; }
            }
            return best;
        }

        void ThrowAcid(Machine v, float side, Enemy target)
        {
            int tube = Mathf.Clamp(Tubes - Mathf.FloorToInt(acid + .001f), 0, Tubes - 1);
            acid -= 1f;
            acidShotAt = Time.time + ShotGap;
            triggerAt = -10f;
            var mouth = v.Truck.Fire(tube, v.Face);
            var goal = target ? At(target) : Offset(v.Position, side * 6.2f, 0f);
            AcidShell.Launch(this, mouth, v.Position.y, goal, target, v.Power);
            MissilesFired++;
            GameAudio.Action(GameAudio.Cue.AcidShot, mouth.x);
            GameFeel.Shake(.05f, .07f);
        }

        /// Whatever it drives into, at the end it drives with or along its whole side: the old car's blow.
        void TruckRams(Machine v, Vector2 moved, float dt)
        {
            cooldown -= dt;
            if (cooldown > 0f || moved.magnitude < 2f * dt) return;
            float scale = DepthBody.Scale(v.Position.y), half = v.Width * .5f * scale;
            bool deep = Mathf.Abs(moved.y) > Mathf.Abs(moved.x);
            var at = deep ? new Vector2(v.Position.x, v.Position.y + Mathf.Sign(moved.y) * .25f)
                          : new Vector2(v.Position.x + Mathf.Sign(moved.x) * (half - .45f), v.Position.y);
            float width = deep ? half : .85f, depth = deep ? .35f : .55f;
            bool any = false;
            foreach (var e in Enemy.AttackTargets)
                if (e && e.Alive && !e.Cage && Mathf.Abs(e.X - at.x) <= width && Mathf.Abs(e.Depth - at.y) <= depth) { any = true; break; }
            if (!any) return;
            Strike(at, width, depth, Scaled(20, v.Power), HitType.Heavy, Element.None);
            cooldown = .62f;
        }

        /// The pool eats at whoever stands in it: health only, no stagger.
        internal void AcidBite(Vector2 at, float width, float depth, int damage)
        {
            foreach (var e in Enemy.AttackTargets.ToArray())
            {
                if (!e || !e.Alive || new Vector2((e.X - at.x) / width, (e.Depth - at.y) / depth).sqrMagnitude > 1f) continue;
                var result = DamageSystem.Deal(new DamagePacket {
                    attacker = owner, owner = owner, source = DamageSource.Skill, min = damage, max = damage + 1, procCoef = 0f, element = Element.Life, move = "rhino.fumbo.ride.b",
                    reaction = new HitInfo { type = HitType.Light, dirX = 1f, point = e.Center, tick = true }
                }, e);
                if (result.damage > 0) MachineHits++;
            }
        }

        /// Where he gets out: down in front of the cab, or past the bonnet when the car stands at the room's front edge. Falling
        /// apart, he jumps clear of the blast.
        Vector2 TruckExit()
        {
            var v = vehicle;
            var cab = Cab(v);
            if (v.Breaking || v.Position.y - .5f < DepthBody.MinDepth)
                return Beside(v.Position, v.Face * (v.Width * .5f + (v.Breaking ? .9f : .4f)));
            return Offset(cab, 0f, -.5f);
        }

        /// 30 s are up: he jumps clear, the car falls apart, then it blows up (RoadsterBlast).
        void EndTruck()
        {
            var v = vehicle;
            if (!v.Breaking)
            {
                v.Breaking = true;
                v.Body.color = Color.white;
                v.Truck.Break();
                if (driving) Dismount(true);
                evacuating = true;
                evacuationEnds = Time.time + TruckBreakSeconds;
                GameAudio.Action(GameAudio.Cue.MetalDeath, v.Position.x);
            }
            if (Time.time < evacuationEnds) return;
            Explode(v, BlastRadii(Truck).x, 58, Chem);
            ClearVehicle();
        }
    }
}

namespace ScholayGame
{
    internal sealed partial class RhinoMachines
    {
        /// The truck as it stands now, for the film's checks and the campaign bot (which the release player compiles too).
        internal (Vector2 at, float face, float side, float acid, bool riding, bool breaking)? TruckNow =>
            vehicle is { Kind: Truck } v ? (v.Position, v.Face, v.Truck.Side, acid, driving, v.Breaking) : null;
    }
}
