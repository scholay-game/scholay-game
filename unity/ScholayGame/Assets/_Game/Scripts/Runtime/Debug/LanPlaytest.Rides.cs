#if DEVELOPMENT_BUILD || UNITY_EDITOR
using UnityEngine;

namespace ScholayGame
{
    // `--scenario campaign --rides`: the co-op playthrough with 牛犀犀 (the host, seat 0) on his vehicles. In every room he calls the
    // next of the three (扑翼机, 酸液飞弹车, 公交车) and gets in; the guest gets on the bus as well. In turn he then gets off and the
    // party leaves on foot, or he rides it to the door and through it (a vote, or alone into an open room), or he stays aboard until
    // it falls apart. In a boss's room he does the first before the boss is beaten. Every machine watches that the host's hero
    // stands there drawn in the next room. At the end each vehicle must have had all of it.
    public sealed partial class LanPlaytest
    {
        static readonly string[] RideCalls = { "rhino.fumbo.ride.a", "rhino.fumbo.ride.b", "rhino.fumbo.ride.ult" };
        bool rides;
        int rideEpoch = -1, rideWatched = -1, rideCount, rideKind, rideWay;   // way: 0 off again, 1 through the door, 2 to its end
        string ridePhase = "", rideCell;
        float rideAt, ridePressed, rideDoorAt;
        readonly int[] rideCalled = new int[3], rideBoarded = new int[3], rideGuest = new int[3], rideOff = new int[3], rideFell = new int[3], rideDoors = new int[3], rideAlone = new int[3], rideMissed = new int[3], rideBoss = new int[3];

        static int RideOut(PlayerController p) => p && p.TryGetComponent<RhinoMachines>(out var kit) ? System.Array.IndexOf(RideCalls, kit.VehicleId) : -1;

        /// Every machine: a second into a room, before anything is called there, the host's hero is drawn; on the host it also
        /// stands on the floor with no vehicle left.
        void RidesWatch(float now)
        {
            if (rideWatched == LanSession.RoomEpoch || now - roomAt < 1f || LanWorld.StoryVisible || !LanWorld.Ready) return;
            rideWatched = LanSession.RoomEpoch;
            if (now - roomAt > 3f) return;   // a story page kept the look away too long: he may be riding again
            var drawn = LanWorld.TestSeatDrawn(0);
            var p = ordinal == 0 ? LanWorld.ForSeat(0) : null;
            string wrong = drawn is { hero: false } ? " not drawn" : "";
            if (p && ridePhase != "call")
            {
                if (RhinoMachines.OnVehicle(p)) wrong += " still aboard";
                if (RideOut(p) >= 0) wrong += " the vehicle came along";
                if (p.Body.seatLift != 0f || p.Body.deckLift != 0f) wrong += $" lifted {p.Body.seatLift:0.00}/{p.Body.deckLift:0.00}";
            }
            if (wrong != "") Fail($"rides: room {LanWorld.RoomId}, last ridden {rideKind} way {rideWay}: the host's hero is{wrong}");
        }

        void RideInto(PlayerController p, RhinoMachines kit, float now)
        {
            if (p.State != PlayerState.Free || now < ridePressed) return;
            if (RhinoMachines.InteractionHint(p) == null) p.Teleport(kit.BoardingPosition.x, Mathf.Max(DepthBody.MinDepth, kit.BoardingPosition.y - .2f), 1f);
            if (RhinoMachines.TryInteract(p)) ridePressed = now + .7f;
        }

        /// Host: this room's ride. False once it is over (or once he waits aboard for the door).
        bool RidesHold(LevelDirector director, float now)
        {
            // the epoch counts up while the old room still stands: a machine called there goes with it (party-2-rides, 12-27)
            if (!LanWorld.Ready) return true;
            var p = LanWorld.ForSeat(0);
            if (!p || !p.IsAlive || p.Def.id != "rhino") return false;
            if (LanWorld.Away(0))
            {
                if (rideEpoch == LanSession.RoomEpoch && ridePhase is ("ride" or "off")) RideAloneIn(p);   // the drill drove into an open door
                return false;
            }
            bool boss = !director.Cleared;
            if (rideEpoch != LanSession.RoomEpoch)
            {
                rideEpoch = LanSession.RoomEpoch; rideKind = rideCount % 3; rideWay = boss ? 0 : rideCount / 3 % 3; rideCount++;
                ridePhase = "call"; rideAt = now; ridePressed = 0f; rideDoorAt = -1f; rideCell = null;
                Gather();
            }
            if (ridePhase is "done" or "door") return false;
            p.autoHolds = 0;
            p.TryGetComponent<RhinoMachines>(out var kit);
            if (ridePhase == "call")
            {
                if (now - rideAt < .4f) return true;
                if (!RhinoMachines.Cast(p, RideCalls[rideKind])) { if (now - rideAt < 4f) return true; Fail($"rides: {RideCalls[rideKind]} would not come in {LanWorld.RoomId}"); return true; }
                rideCalled[rideKind]++; if (boss) rideBoss[rideKind]++;
                ridePhase = "board"; rideAt = now;
                return true;
            }
            bool gone = RideOut(p) < 0, on = !gone && RhinoMachines.OnVehicle(p);
            if (ridePhase == "board")
            {
                if (gone || now - rideAt > 6f) { Fail($"rides: could not get into {RideCalls[rideKind]} in {LanWorld.RoomId}: {p.State} at {p.X:0.0},{p.Depth:0.0}, it is at {(kit ? kit.VehiclePosition.ToString("0.0") : "-")}"); return true; }
                if (!on) { RideInto(p, kit, now); return true; }
                rideBoarded[rideKind]++; ridePhase = "ride"; rideAt = now; ridePressed = 0f;
                return true;
            }
            float t = now - rideAt;
            if (ridePhase == "ride")
            {
                var guest = LanWorld.ForSeat(1);
                if (rideKind == 2 && guest && guest.IsAlive && !gone && !RhinoMachines.OnVehicle(guest) && kit.VehicleSecondsLeft > 1f && t < 6f) { RideInto(guest, kit, now); if (RhinoMachines.OnVehicle(guest)) { rideGuest[2]++; ridePressed = 0f; } }
                Vector2 way = new(t % 1.6f < .8f ? 1f : -1f, t % 2.4f < .5f ? 1f : t % 2.4f is > 1.2f and < 1.7f ? -1f : 0f);
                if (rideWay == 2)
                {
                    if (gone) { rideFell[rideKind]++; ridePhase = "done"; return false; }
                    if (t > 40f) { Fail("rides: it never falls apart"); return true; }
                }
                else if (gone) { Fail("rides: it went away by itself after " + t); return true; }
                else if (t > 3f)
                {
                    if (rideWay == 1) { ridePhase = "door"; rideDoorAt = now; rideCell = null; return false; }
                    ridePhase = "off"; rideAt = now; return true;
                }
                RideSteer(p, kit, way, fire: true);
                return true;
            }
            // off again: F (at the bus's wheel it only lets go of it, so there he walks off its near edge)
            if (!on) { rideOff[rideKind]++; ridePhase = "done"; return false; }
            if (t > 6f) { Fail($"rides: could not get off {RideCalls[rideKind]} in {LanWorld.RoomId}"); return true; }
            if (rideKind == 2 && !(kit.BusNow is { driven: true })) LanWorld.TestInput(new Vector2(0f, -1f));
            else if (kit.ThopterNow is { height: > 0f }) p.autoHolds = t % 1f < .6f && kit.ThopterNow is { aloft: true } ? 1 << RhinoMachines.JumpControl : 0;
            else if (now >= ridePressed && RhinoMachines.TryInteract(p)) ridePressed = now + .7f;
            return true;
        }

        void RideAloneIn(PlayerController p)
        {
            rideAlone[rideKind]++; ridePhase = "done"; p.autoHolds = 0;
            if (RideOut(p) >= 0 || RhinoMachines.OnVehicle(p) || p.Body.seatLift != 0f && !SkyLift.Holding(p)) Fail($"rides: he rode {RideCalls[rideKind]} into another room alone, and {(RideOut(p) >= 0 ? "it stayed" : "he is still lifted")}");
        }

        void RideSteer(PlayerController p, RhinoMachines kit, Vector2 way, bool fire)
        {
            if (kit.ThopterNow is { aloft: false }) p.autoHolds = 1 << RhinoMachines.JumpControl;
            if (kit.BusNow is { driven: false, on: true } bus)
            {   // to the wheel first, at the end it is to go towards
                float end = way.x < 0f ? -1f : 1f;
                if (Mathf.Abs(bus.spot.x) > 2.4f) { if (Time.realtimeSinceStartup >= ridePressed && RhinoMachines.TryInteract(p)) ridePressed = Time.realtimeSinceStartup + .7f; way = Vector2.zero; }
                else way = new Vector2(Mathf.Abs(bus.spot.x) > .5f ? Mathf.Sign(bus.spot.x) : end, 0f);
            }
            LanWorld.TestInput(way, fireTap: fire && Time.frameCount % 6 == 0);
        }

        /// Host, on his way to the door he takes: aboard, until the room changes or he has tried for long enough.
        bool RideToDoor(Vector2 spot, bool open)
        {
            var p = LanWorld.ForSeat(0);
            if (ridePhase != "door" || !p) return false;
            float now = Time.realtimeSinceStartup;
            p.autoHolds = 0;
            string cell = LanWorld.Current ? LanWorld.Current.LocalCell : null;
            if (rideCell == null)
            {
                rideCell = cell ?? "home";
                foreach (var slot in LanSession.Slots)   // the others go first where everybody walks in alone
                    if (open && slot.seat > 0 && slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } other) { RhinoMachines.LeaveSeat(other); other.Teleport(spot.x, spot.y, 1f); }
            }
            if (rideCell != (cell ?? "home"))
            {   // in, alone
                RideAloneIn(p);
                return false;
            }
            bool on = RhinoMachines.OnVehicle(p);
            if (!on && Mathf.Abs(p.X - spot.x) < .8f && Mathf.Abs(p.Depth - spot.y) < .8f && now - rideDoorAt < 24f) { rideDoorEpoch = LanSession.RoomEpoch; return true; }   // drawn up out of it to stand in the door (LanWorld.TickDoors): the vote runs
            if (RideOut(p) < 0 || !on || now - rideDoorAt > 16f)
            {
                rideMissed[rideKind]++; ridePhase = "done";
                Debug.Log($"[LanTest] rides: {RideCalls[rideKind]} did not get to the door at {spot.x:0.0},{spot.y:0.0}: he is at {p.X:0.0},{p.Depth:0.0}{(on ? "" : ", not aboard")}");
                RhinoMachines.LeaveSeat(p);
                return false;
            }
            rideDoorEpoch = LanSession.RoomEpoch;
            float dx = Mathf.Abs(spot.x - LevelDirector.MidX) > 2f ? Mathf.Sign(spot.x - LevelDirector.MidX) : spot.x - p.X, dy = (Mathf.Abs(spot.x - LevelDirector.MidX) > 2f || Mathf.Abs(dx) > 1f ? DepthBody.MaxDepth * .45f : spot.y) - p.Depth;   // clear of the other doors on the way
            RideSteer(p, p.GetComponent<RhinoMachines>(), new Vector2(Mathf.Abs(dx) > .12f ? Mathf.Clamp(dx, -1f, 1f) : 0f, Mathf.Abs(dy) > .08f ? Mathf.Clamp(dy * 2f, -1f, 1f) : 0f), false);
            return true;
        }
        int rideDoorEpoch = -1;

        /// Host, in a new room: it was the door he rode to that brought the party here.
        void RideArrived()
        {
            if (!rides || rideDoorEpoch < 0 || ridePhase != "door" || rideDoorEpoch == LanSession.RoomEpoch) return;
            rideDoors[rideKind]++; rideDoorEpoch = -1; ridePhase = "done";
        }

        bool RidesDone()
        {
            bool good = true;
            for (int i = 0; i < 3; i++)
            {
                Debug.Log($"[LanTest] rides: {RideCalls[i]} called {rideCalled[i]}, boarded {rideBoarded[i]}, guest aboard {rideGuest[i]}, off again {rideOff[i]}, fell apart under him {rideFell[i]}, " +
                          $"through a door by vote {rideDoors[i]}, alone {rideAlone[i]} (not reached {rideMissed[i]}), in a boss's room {rideBoss[i]}");
                good &= rideOff[i] > 0 && rideFell[i] > 0 && rideDoors[i] + rideAlone[i] > 0 && (i < 2 || rideGuest[2] > 0);
            }
            good &= rideBoss[0] + rideBoss[1] + rideBoss[2] > 0;
            if (!good) Fail("rides: something was never done with one of them");
            return good;
        }
    }
}
#endif
