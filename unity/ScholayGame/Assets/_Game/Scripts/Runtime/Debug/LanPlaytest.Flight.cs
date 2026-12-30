#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    // `--scenario flight` (登机, 主创 12-20): the party leaves the camp by the ornithopter. All but the last seat press to skip;
    // it must play to its end all the same, on every machine, the same four in the same seats, and nobody's pause page may
    // open. `--scenario flight-skip`: everyone presses, and the party leaves early. Then, in chapter 1's first room and once
    // it is won, every machine must see the plane pass over before the crates.
    public sealed partial class LanPlaytest
    {
        bool flightPressed, flightShot, flightPlaneShot, flightTold;
        float flightClearedAt;
        readonly Dictionary<int, string> flightTellings = new();

        bool FlightSkips => scenario == "flight-skip";

        void HandleFlight(int sender, string kind, string payload)
        {
            if (kind == "qa/flight" && LanSession.IsHost) flightTellings[sender] = payload;
        }

        IEnumerator FlightPress()
        {
            LanWorld.TestDevicesOnly();
            using var devices = new TestDevices("flight");
            yield return new WaitForSecondsRealtime(.5f + .1f * ordinal);
            yield return Press(devices, ordinal % 2 == 0 ? UnityEngine.InputSystem.Key.Escape : UnityEngine.InputSystem.Key.Enter);   // both ways in: the pause key and an ordinary one
            yield return null;
            if (LanMenu.BlocksInput) Fail("flight: the key opened a page over the take-off");
        }

        void FlightTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (CampFlight.Running)
            {
                if (!flightPressed && (FlightSkips || ordinal != count - 1)) { flightPressed = true; StartCoroutine(FlightPress()); }
                if (!flightShot && shots != null && CampFlight.TestTime > 2.3f) { flightShot = true; SaveScreen($"flight-seat{ordinal}.png", CampFlight.Look.Value.x); }
                return;
            }
            if (PlanePass.Running && !flightPlaneShot && shots != null && PlanePass.TestTime > 1f) { flightPlaneShot = true; SaveScreen($"plane-seat{ordinal}.png", LevelDirector.MidX); }
            if (Camp.Here)
            {
                if (ordinal != 0 || now - roomAt < 2f) return;
                foreach (var slot in LanSession.Slots)
                    if (slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } a) LevelDirector.StandAtExit(a);
                return;
            }
            if (ordinal == 0)
            {
                if (!level.Cleared) { LiftClear(level); return; }
                if (flightClearedAt == 0f) flightClearedAt = now;
            }
            if (!flightTold && PlanePass.TestPasses >= 1 && !PlanePass.Running)
            {
                flightTold = true;
                string told = $"{CampFlight.TestTold}; the plane as {PlanePass.TestSeen}";
                if (PlanePass.TestSeen != (RoomSpace.Outdoor ? "hull" : "shadow")) { Fail($"flight: the plane showed as {PlanePass.TestSeen} in {level.CurrentRoom}"); return; }
                Debug.Log($"[LanTest] flight: {told}; {CampFlight.TestSeconds:0.00} s; the plane passed {PlanePass.TestPasses} times");
                bool longEnough = CampFlight.TestSeconds >= CampFlight.Seconds - .9f, early = CampFlight.TestSeconds is > .3f and < 2.6f;
                if (FlightSkips ? !early : !longEnough) { Fail($"flight: it played {CampFlight.TestSeconds:0.00} s"); return; }
                if (ordinal == 0) flightTellings[0] = told; else LanSession.SendHost("qa/flight", told);
            }
            if (ordinal != 0) { if (LanProgress.Campaign != null && flightTold && now - roomAt > 14f) Pass(); return; }
            if (flightTellings.Count == count)
            {
                if (flightTellings.Values.Distinct().Count() != 1) { Fail("flight: not the same everywhere: " + string.Join(" | ", flightTellings.OrderBy(p => p.Key).Select(p => p.Value))); return; }
                if (now - roomAt > 16f) Pass();
            }
            else if (flightClearedAt > 0f && now - flightClearedAt > 25f) Fail($"flight: told by seats {string.Join(" ", flightTellings.Keys)} only; here the plane passed {PlanePass.TestPasses} times");
        }
    }
}
#endif
