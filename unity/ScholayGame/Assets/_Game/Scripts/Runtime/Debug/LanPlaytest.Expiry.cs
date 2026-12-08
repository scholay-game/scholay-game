#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario expiry` (0.2.0 M3 step 4; 主创 12-06: no bar over a car or the partner, they flash by themselves): every
    // guest sees the rhino's 老爷车 flash orange in its last 2 s and his mechanical partner in its last 3, never before.
    // The host is the rhino (seat 0): he calls the 老爷车 and the partner, steps into the car (F) and holds J. Each guest
    // must also draw his charge bar where the host has it, the cockpit's lift counted. (He is the rider because a
    // passenger standing in the 老爷车 only taps J: PlayerController.KeepToVehicle.)
    public sealed partial class LanPlaytest
    {
        int expiryRider = -1;
        float expiryGoAt = -1f, expiryHeadY, expiryHeadAt = -1f, expirySampleAt, expiryLastGap = float.NaN;
        float carSeenAt = -1f, partnerSeenAt = -1f;
        int carEarly, carFlash, carPlain, partnerEarly, partnerFlash, partnerPlain;
        bool carDone, partnerDone, headDone;

        static bool Flashing(Color c) => c.b < .6f && c.r > .8f;   // RhinoMachines' WarningColor, against white

        void HandleExpiry(int sender, string kind, string payload)
        {
            float now = Time.realtimeSinceStartup;
            if (LanSession.IsHost)
            {
                if (kind.StartsWith("qa/expiry-", System.StringComparison.Ordinal)) Debug.Log($"[LanTest] seat {sender} {kind} {payload}");
                return;
            }
            if (sender != 0) return;
            if (kind == "qa/expiry-go" && int.TryParse(payload, out int rider)) { expiryRider = rider; expiryGoAt = now; }
            if (kind == "qa/expiry-head" && payload.Split('|') is { Length: 2 } head && int.TryParse(head[0], out int seat) &&
                float.TryParse(head[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
            { expiryRider = seat; expiryHeadY = y; expiryHeadAt = now; }
        }

        void ExpiryTick(float now)
        {
            if (ordinal == 0) { ExpiryHost(now); return; }
            if (sentProof || now < expirySampleAt) return;
            expirySampleAt = now + .03f;

            bool carSeen = false, carOn = false, partnerSeen = false, partnerOn = false;
            foreach (var r in FindObjectsByType<SpriteRenderer>())
            {
                if (!r.enabled || !r.sprite || r.forceRenderingOff) continue;
                string name = r.sprite.name;
                if (name.StartsWith("rhino-ride-roadster", System.StringComparison.Ordinal)) { carSeen = true; carOn |= Flashing(r.color); }
                // the partner is the PixelLab 电子牛 (RhinoRideArt.Cow)
                else if (name.StartsWith("rhino-ride-cow", System.StringComparison.Ordinal)) { partnerSeen = true; partnerOn |= Flashing(r.color); }
            }
            if (carSeen && carSeenAt < 0f) carSeenAt = now;
            if (partnerSeen && partnerSeenAt < 0f) partnerSeenAt = now;

            // the 老爷车 lives 5 s and flashes in its last 2; times on this screen run from when it first showed
            if (carSeenAt > 0f && !carDone)
            {
                float s = now - carSeenAt;
                if (s < 2.7f) { if (carOn) carEarly++; }
                else if (s > 3.2f && s < 4.8f) { if (carOn) carFlash++; else carPlain++; }
                else if (s > 5.6f)
                {
                    carDone = true;
                    string seen = $"frames flashing before {carEarly}; in the last 2 s {carFlash} flashing, {carPlain} plain";
                    if (carEarly > 0 || carFlash == 0 || carPlain == 0) { Fail("the 老爷车 does not flash only in its last 2 s here: " + seen); return; }
                    Debug.Log("[LanTest] the 老爷车 flashes orange only in its last 2 s: " + seen);
                    LanSession.SendHost("qa/expiry-car", seen);
                }
            }
            // the partner lives 30 s and flashes in its last 3
            if (partnerSeenAt > 0f && !partnerDone)
            {
                float s = now - partnerSeenAt;
                if (s < 26.7f) { if (partnerOn) partnerEarly++; }
                else if (s > 27.2f && s < 29.8f) { if (partnerOn) partnerFlash++; else partnerPlain++; }
                else if (s > 30.6f)
                {
                    partnerDone = true;
                    string seen = $"frames flashing before {partnerEarly}; in the last 3 s {partnerFlash} flashing, {partnerPlain} plain";
                    if (partnerEarly > 0 || partnerFlash == 0 || partnerPlain == 0) { Fail("the partner does not flash only in its last 3 s here: " + seen); return; }
                    Debug.Log("[LanTest] the partner flashes orange only in its last 3 s: " + seen);
                    LanSession.SendHost("qa/expiry-partner", seen);
                }
            }
            // the rider's charge bar stands where the host has it: over its feet, lifted with them in the cockpit
            if (expiryHeadAt > 0f && !headDone)
            {
                if (DamageNumbers.LampsShown(expiryRider) != null && DamageNumbers.MeterAnchorShown(expiryRider) is { } at)
                {
                    expiryLastGap = at.y - expiryHeadY;
                    if (Mathf.Abs(expiryLastGap) < .12f)
                    {
                        headDone = true;
                        string seen = $"seat {expiryRider}'s bar at y {at.y:0.00}, the host's {expiryHeadY:0.00}";
                        Debug.Log("[LanTest] the rider's charge bar stands over its head in the 老爷车 as on the host: " + seen);
                        LanSession.SendHost("qa/expiry-head", seen);
                    }
                }
                if (!headDone && now - expiryHeadAt > 3f)
                { Fail($"seat {expiryRider}'s charge bar is not where the host has it (last gap {expiryLastGap:0.00}, host y {expiryHeadY:0.00})"); return; }
            }
            if (carDone && partnerDone && headDone)
            {
                sentProof = true;
                LanSession.SendHost("qa/proof", "");
            }
        }

        void ExpiryHost(float now)
        {
            var level = FindAnyObjectByType<LevelDirector>();
            var rhino = level ? level.Player : null;
            // he holds J for a while once he stands in the car, then lets go
            if (expiryGoAt > 0f) LanWorld.TestInput(Vector2.zero, fire: now - expiryGoAt < 1.8f);
            if (stage == 0)
            {
                if (!rhino || !rhino.IsAlive) return;
                if (rhino.Def?.id != "rhino") { Fail("the host is not the rhino: " + rhino.Def?.id); return; }
                Enemy.AiPaused = true;
                level.ClearEnemies();
                rhino.Teleport(-5f, 1.2f, 1f);
                if (!RhinoMachines.Cast(rhino, "rhino.fumbo.ride.core") || !RhinoMachines.Cast(rhino, "rhino.fumbo.summon.core"))
                { Fail("the rhino could not bring out the 老爷车 and his partner"); return; }
                var at = rhino.GetComponent<RhinoMachines>().VehiclePosition;
                rhino.Teleport(at.x, at.y, 1f);
                if (!RhinoMachines.TryInteract(rhino)) { Fail("the rhino could not step into his 老爷车"); return; }
                expiryRider = 0;
                LanSession.Broadcast("qa/expiry-go", "0");
                Debug.Log("[LanTest] the 老爷车 and the partner are out; the rhino stands in the car and holds J");
                expiryGoAt = now;
                stage++;
            }
            else if (stage == 1 && now - expiryGoAt > .7f)
            {
                bool lamps = rhino && DamageNumbers.LampsShown(rhino.MeterSeat) != null;
                if (!rhino || rhino.Body.seatLift < 1f || !lamps)
                {
                    if (now - expiryGoAt > 2.5f)
                        Fail($"the rhino is not charging in the 老爷车 (lift {(rhino ? rhino.Body.seatLift : 0f):0.00}, lamps {lamps}, charging {(rhino && rhino.IsChargingRanged)})");
                    return;
                }
                float y = rhino.MeterAnchor.y;
                LanSession.Broadcast("qa/expiry-head", $"0|{y.ToString("0.0000", CultureInfo.InvariantCulture)}");
                Debug.Log($"[LanTest] his charge bar stands at y {y:0.00} here, feet lifted {rhino.Body.seatLift:0.00}");
                stage++;
            }
            else if (stage == 2 && proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .3f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (stage == 2 && finishAcks.Count == count - 1) Pass();
        }
    }
}
#endif
