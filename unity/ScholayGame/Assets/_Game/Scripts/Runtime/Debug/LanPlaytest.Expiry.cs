#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario expiry` (0.2.0 M3 step 4; 主创 12-06: no bar over a car or the partner, the car flashes by itself): every
    // guest sees the rhino's 老爷车 flash orange in its last 2 s, never before, and his partner never: it jumps out of the picture at its time.
    // The host is the rhino (seat 0): he calls the 老爷车 and the partner, steps into the car (F) and holds J. Each guest
    // must also draw his charge bar where the host has it, the cockpit's lift counted. (He is the rider because a
    // passenger standing in the 老爷车 only taps J: PlayerController.KeepToVehicle.)
    // Once the car is gone the host calls 巴克's 装弹手 (seat 1), and 巴克's own machine taps J: every guest must see him hold
    // out a gun and then load the next one, head down.
    public sealed partial class LanPlaytest
    {
        int expiryRider = -1;
        float expiryGoAt = -1f, expiryHeadY, expiryHeadAt = -1f, expirySampleAt, expiryLastGap = float.NaN;
        float carSeenAt = -1f, partnerSeenAt = -1f;
        int carEarly, carFlash, carPlain, partnerFlash, partnerPlain;
        bool carDone, partnerDone, partnerLeftEarly, partnerLeft, headDone, loaderDone, loaderCalled;
        const float LoaderAt = 7f;   // after the go, in seconds; the car lives 5
        float loaderTapAt;
        readonly System.Collections.Generic.HashSet<string> loaderHands = new(), loaderLoads = new(),
            loaderThrows = new(), gunsUp = new(), buckSwaps = new();
        bool HandedOver => loaderHands.Count >= 4 && loaderLoads.Count >= 5 && buckSwaps.Count >= 4;   // on the ground; then he jumps
        float loaderDoneAt = -1f;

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
            if (LanSession.LocalSeat == 1 && expiryGoAt > 0f)
            {
                // a little on after his own machine has seen it all: the others may be a gun behind
                bool on = (!loaderDone || now - loaderDoneAt < 4f) && now - expiryGoAt > LoaderAt + 1.5f, tap = on && now >= loaderTapAt;
                if (tap) loaderTapAt = now + .12f;
                LanWorld.TestInput(Vector2.zero, fireTap: tap, jump: on && HandedOver && Mathf.Repeat(now, 1.1f) < .1f);
            }
            if (sentProof || now < expirySampleAt) return;
            expirySampleAt = now + .03f;

            bool carSeen = false, carOn = false, partnerSeen = false, partnerOn = false, leaving = false;
            foreach (var r in FindObjectsByType<SpriteRenderer>())
            {
                if (!r.enabled || !r.sprite || r.forceRenderingOff) continue;
                string name = r.sprite.name;
                if (name.StartsWith("rhino-ride-roadster", System.StringComparison.Ordinal)) { carSeen = true; carOn |= Flashing(r.color); }
                // the partner is 电子寄居蟹 (RhinoMachines.Crab)
                else if (name.StartsWith("summon-rhino-hermit-crab", System.StringComparison.Ordinal)) 
                { partnerSeen = true; partnerOn |= Flashing(r.color); leaving |= name.Contains("-leave"); }
                else if (name.StartsWith("summon-buck-loader-attack", System.StringComparison.Ordinal) || name.StartsWith("summon-buck-loader-run-give", System.StringComparison.Ordinal)) loaderHands.Add(name);
                else if (name.StartsWith("summon-buck-loader-toss", System.StringComparison.Ordinal)) loaderThrows.Add(name);
                else if (name.StartsWith("buck-gun-flying", System.StringComparison.Ordinal)) gunsUp.Add(name);
                else if (name.StartsWith("gorilla-shotgun-basic-swap", System.StringComparison.Ordinal)) buckSwaps.Add(name);
                else if ((name.StartsWith("summon-buck-loader-load", System.StringComparison.Ordinal) || name.StartsWith("summon-buck-loader-run-load", System.StringComparison.Ordinal)) && loaderHands.Count > 0) loaderLoads.Add(name);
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
            // the partner lives RhinoMachines.SummonLifetime (15 s, 主创 12-21) , then plays its way out
            if (partnerSeenAt > 0f && !partnerDone)
            {
                float s = now - partnerSeenAt, life = RhinoMachines.SummonLifetime;
                if (partnerSeen) { if (partnerOn) partnerFlash++; else partnerPlain++; }
                if (leaving) { if (s < life - .5f) partnerLeftEarly = true; else partnerLeft = true; }
                if (s > life + 1.2f)
                {
                    partnerDone = true;
                    string seen = $"{partnerFlash} frames flashing, {partnerPlain} plain; its way out {(partnerLeft ? "seen" : "not seen")}{(partnerLeftEarly ? ", too early" : "")}";
                    if (partnerFlash > 0 || partnerPlain == 0 || partnerLeftEarly || !partnerLeft) { Fail("the partner should never flash and jump away at its time: " + seen); return; }
                    Debug.Log("[LanTest] the partner never flashes and jumps away at its time: " + seen);
                    LanSession.SendHost("qa/expiry-partner", seen);
                }
            }
            if (expiryGoAt > 0f && !loaderDone)
            {
                string seen = $"{loaderHands.Count} pictures of him handing a gun over, then {loaderLoads.Count} of him loading the next; {loaderThrows.Count} of him throwing, {gunsUp.Count(n => Gun(n) < 8)} of the full gun in the air and {gunsUp.Count(n => Gun(n) >= 8)} of the empty one, {buckSwaps.Count} of 巴克 changing guns ({buckSwaps.Count(n => n.Contains("-air"))} in the air)";
                static int Gun(string n) => int.Parse(n.Substring(n.LastIndexOf('_') + 1));
                if (HandedOver && loaderThrows.Count >= 3 && gunsUp.Count(n => Gun(n) < 8) >= 3 && gunsUp.Count(n => Gun(n) >= 8) >= 3 && buckSwaps.Count(n => n.Contains("-air")) >= 3)
                {
                    loaderDone = true;
                    loaderDoneAt = now;
                    Debug.Log("[LanTest] 巴克's 装弹手 hands a gun over and loads the next here: " + seen);
                    LanSession.SendHost("qa/expiry-loader", seen);
                }
                else if (now - expiryGoAt > LoaderAt + 25f) { Fail("巴克's 装弹手 is not seen handing and loading here: " + seen); return; }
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
            if (carDone && partnerDone && headDone && loaderDone)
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
            else if (stage == 2 && !loaderCalled && now - expiryGoAt > LoaderAt)
            {
                loaderCalled = true;
                var buck = LanWorld.ForSeat(1);
                if (!buck || buck.Def.id != "gorilla") { Fail("seat 1 is not 巴克: " + (buck ? buck.Def.id : "nobody")); return; }
                buck.Teleport(-2f, 2.4f, 1f);
                if (!CastForm(buck, "gorilla.fumbo.summon.a")) Fail($"巴克 could not call his 装弹手 (state {buck.State})");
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
