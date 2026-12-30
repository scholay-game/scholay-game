#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using System.Globalization;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario carclaw` (two players; pictures with --shots <dir>): 讲解员机甲's 长臂擒拿 (Enemy.Concierge.cs) at heroes in 牛犀犀's
    // vehicles: the host in his 酸液飞弹车, on the deck of his 公交车 and up in his 扑翼机 (there it must miss), the guest at the
    // wheel of the bus and in the 老爷车. Whoever is caught comes out of the vehicle, hangs, is thrown, lands on the floor and
    // walks again; the guest's machine must draw all of it where the host has it.
    public sealed partial class LanPlaytest
    {
        Coroutine clawStage;
        string clawName;
        int clawSeat = -1, clawDrawn, clawBad;
        float clawPeak, clawHung, clawWalkUntil;
        bool clawDone;

        static string ClawNumbers(params float[] values) => string.Join("|", System.Array.ConvertAll(values, v => v.ToString("F3", CultureInfo.InvariantCulture)));

        void HandleCarClaw(int sender, string kind, string payload)
        {
            if (LanSession.IsHost) { if (kind == "qa/claw") Debug.Log($"[LanTest] carclaw: seat {sender} {payload}"); return; }
            if (sender != 0) return;
            var part = payload.Split('|');
            float N(int i) => float.Parse(part[i], CultureInfo.InvariantCulture);
            if (kind == "qa/claw-watch") { clawName = part[0]; clawSeat = (int)N(1); clawPeak = -99f; clawHung = 0f; clawDrawn = 0; }
            else if (kind == "qa/claw-shot") { if (shots != null) SaveScreen($"carclaw-{part[0]}-seat{ordinal}.png", N(1), N(2)); }
            else if (kind == "qa/claw-walk") clawWalkUntil = Time.realtimeSinceStartup + .7f;
            else if (kind == "qa/claw-end")
            {   // the host's: highest, seconds hanging, where it stands
                var here = LanWorld.TestSeatPoint(clawSeat) ?? new Vector2(-99f, -99f);
                var there = new Vector2(N(3), N(4));
                bool good = clawDrawn > 20 && Mathf.Abs(clawPeak - N(1)) < .45f && Mathf.Abs(clawHung - N(2)) < .35f && (here - there).magnitude < .15f;
                string said = $"{part[0]}: highest {clawPeak:0.00} (host {N(1):0.00}), hung {clawHung:0.00} s (host {N(2):0.00}), stands {(here - there).magnitude:0.00} from the host's place, {clawDrawn} frames";
                Debug.Log("[LanTest] carclaw: " + (good ? "as on the host, " : "NOT AS ON THE HOST, ") + said);
                LanSession.SendHost("qa/claw", said);
                if (!good) clawBad++;
                clawSeat = -1;
            }
            else if (kind == "qa/claw-done")
            {
                WriteShots();
                if (clawBad > 0) { Fail($"carclaw: {clawBad} of the grabs were drawn otherwise than on the host"); return; }
                sentProof = true; LanSession.SendHost("qa/proof", "");
            }
        }

        /// Both machines, every frame: the highest its feet are drawn, and how long it hangs in the claw.
        void WatchClaw()
        {
            if (clawSeat < 0 || LanWorld.TestSeatPoint(clawSeat) is not { } at) return;
            clawDrawn++;
            string clip = LanWorld.TestSeatClip(clawSeat);
            if (clip == null || !clip.Contains(PlayerController.ClawHang)) { if (clawHung > 0f) clawPeak = Mathf.Max(clawPeak, at.y); return; }
            clawHung += Time.deltaTime; clawPeak = Mathf.Max(clawPeak, at.y);
        }

        /// Both machines take the same stretch of the room, whoever their own cameras follow.
        void ClawPicture(string name, PlayerController who)
        {
            float y = Floor.Point(who.X, who.Depth, 0f).y + 1.8f;
            LanSession.Broadcast("qa/claw-shot", $"{name}|{ClawNumbers(who.X, y)}");
            if (shots != null) SaveScreen($"carclaw-{name}-seat0.png", who.X, y);
        }

        void CarClawTick(float now)
        {
            WatchClaw();
            if (LanWorld.Ready) LanWorld.TestInput(now < clawWalkUntil ? Vector2.right : Vector2.zero);
            if (ordinal != 0) return;
            var level = FindAnyObjectByType<LevelDirector>();
            if (clawStage == null)
            {
                if (!level || !level.Player || !LanWorld.ForSeat(1) || !LanWorld.Ready || now - roomAt < 1.5f) return;
                clawStage = StartCoroutine(StageCarClaw(level));
            }
            if (!clawDone) return;
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .3f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        IEnumerator StageCarClaw(LevelDirector level)
        {
            var host = level.Player; var guest = LanWorld.ForSeat(1);
            bool god = Dev.God; Dev.SetGod(false); Enemy.AiPaused = true;
            foreach (var h in new[] { host, guest }) { h.maxHp = 100000; h.Heal(); h.ClearFollowers(); }
            float centre = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f, mid = Enemy.LaneCentre(1);
            IEnumerator Until(System.Func<bool> done, float seconds) { for (float t = 0f; t < seconds && !done(); t += Time.deltaTime) yield return null; }

            IEnumerator Case(string name, string ride, bool guestRides, bool caughtThere)
            {
                level.ClearEnemies();
                RhinoMachines.LeaveSeat(guest); RhinoMachines.LeaveRoom(host);
                yield return new WaitForSeconds(.4f);
                var who = guestRides ? guest : host; var other = guestRides ? host : guest;
                host.Teleport(centre, mid, 1f); host.Heal(); guest.Heal();
                guest.Teleport(centre - 7f, DepthBody.MinDepth + .3f, 1f);
                yield return null;
                if (!RhinoMachines.Cast(host, ride)) { Fail($"carclaw {name}: the vehicle did not come"); yield break; }
                var kit = host.GetComponent<RhinoMachines>();
                yield return new WaitForSeconds(ride.EndsWith("core") ? .3f : 1.4f);
                if (ride.EndsWith("ult")) { host.Teleport(kit.VehiclePosition.x - 5.5f, DepthBody.MinDepth + .3f, 1f); who.Teleport(kit.VehiclePosition.x + (guestRides ? 3f : .5f), kit.VehiclePosition.y - .6f, 1f); }
                else if (guestRides) { host.Teleport(centre - 5f, DepthBody.MinDepth + .3f, 1f); guest.Teleport(kit.VehiclePosition.x, kit.VehiclePosition.y, 1f); }
                yield return null;
                if (!RhinoMachines.TryInteract(who)) { Fail($"carclaw {name}: F did not get in"); yield break; }
                yield return new WaitForSeconds(.55f);
                if (name == "bus-wheel" && (!RhinoMachines.TryInteract(who) || kit.BusNow is not { driven: true })) { Fail("carclaw: F did not take the wheel of the bus"); yield break; }
                if (!caughtThere)
                {
                    who.autoHolds = 1 << RhinoMachines.JumpControl; yield return Until(() => kit.ThopterNow is { aloft: true }, 1.5f); who.autoHolds = 0;
                    yield return Until(() => RhinoMachines.Aloft(who), 1.5f);
                    if (!RhinoMachines.Aloft(who)) { Fail("carclaw: the 扑翼机 did not rise"); yield break; }
                }
                if (!RhinoMachines.OnVehicle(who)) { Fail($"carclaw {name}: not aboard"); yield break; }
                var boss = level.SpawnBoss(who.X + 2.6f, Mathf.Clamp(who.Depth, DepthBody.MinDepth, DepthBody.MaxDepth), "concierge");
                boss.maxHp = boss.hp = 1000000;
                yield return null; yield return null;
                boss.Teleport(who.X + 2.6f, who.Depth); boss.HoldAttacksOf(60f);
                var claw = boss.Kit<Enemy.ConciergeKit>();
                clawName = name; clawSeat = guestRides ? 1 : 0; clawPeak = -99f; clawHung = 0f; clawDrawn = 0;
                LanSession.Broadcast("qa/claw-watch", $"{name}|{clawSeat}");
                int was = who.HitsTaken; float from = who.X;
                boss.BeginBossMove(System.Array.Find(boss.bossDef.moves, m => m.id == "grab"));
                yield return Until(() => claw.Holding, 2.2f);
                bool held = claw.Holding;
                if (!caughtThere)
                {
                    bool still = RhinoMachines.OnVehicle(who) && RhinoMachines.Aloft(who);
                    if (held || !still) Fail($"carclaw {name}: up in the air the claw got him ({held}), aboard {still}");
                    else Debug.Log($"[LanTest] carclaw: {name}: the claw passes under him");
                    clawSeat = -1; yield break;
                }
                if (!held) { Fail($"carclaw {name}: the claw did not close"); yield break; }
                yield return new WaitForSeconds(.45f);
                bool aboard = RhinoMachines.OnVehicle(who); float seat = who.Body.seatLift, hung = who.Body.height;
                ClawPicture(name + "-held", who);
                yield return Until(() => !claw.Holding, 3f);
                yield return new WaitForSeconds(.2f);
                ClawPicture(name + "-thrown", who);
                yield return Until(() => who.State == PlayerState.Free && who.Body.height < .01f, 5f);
                yield return new WaitForSeconds(.5f);
                float thrown = who.X - from; int hits = who.HitsTaken - was;
                bool down = who.State == PlayerState.Free && who.Body.height < .01f && who.Body.seatLift == 0f && who.Body.deckLift == 0f && !RhinoMachines.OnVehicle(who);
                var at = LanWorld.TestSeatPoint(clawSeat) ?? default;
                string car = kit.VehicleId == null ? "gone" : kit.BusNow is { } bus ? $"driven {bus.driven}, aboard {bus.aboard}" : kit.Driving ? "still driven" : "empty";
                Debug.Log($"[LanTest] carclaw: {name}: held {hung:0.00} up (aboard {aboard}, lift {seat:0.00}), {hits} blow, thrown {thrown:0.0}, stands {down}; the vehicle: {car}");
                if (aboard || seat != 0f || hung < .8f || hits != 1 || Mathf.Abs(thrown) < 1.5f || !down || car.StartsWith("driven True") || car == "still driven") { Fail($"carclaw {name}: see the line above"); yield break; }
                LanSession.Broadcast("qa/claw-end", $"{name}|{ClawNumbers(clawPeak, clawHung, at.x, at.y)}");
                clawSeat = -1;
                level.ClearEnemies();
                yield return new WaitForSeconds(.3f);
                float walks = who.X;
                if (guestRides) LanSession.Broadcast("qa/claw-walk", ""); else clawWalkUntil = Time.realtimeSinceStartup + .7f;
                yield return new WaitForSeconds(1f);
                if (who.X - walks < 1f && who.X < who.maxX - .3f) { Fail($"carclaw {name}: does not walk afterwards ({who.X - walks:0.00})"); yield break; }
            }
            yield return Case("truck", "rhino.fumbo.ride.b", false, true);
            if (finishing) yield break;
            yield return Case("bus-deck", "rhino.fumbo.ride.ult", false, true);
            if (finishing) yield break;
            yield return Case("bus-wheel", "rhino.fumbo.ride.ult", true, true);
            if (finishing) yield break;
            yield return Case("roadster", "rhino.fumbo.ride.core", true, true);
            if (finishing) yield break;
            yield return Case("thopter", "rhino.fumbo.ride.a", false, false);
            if (finishing) yield break;
            level.ClearEnemies(); RhinoMachines.LeaveRoom(host); Dev.SetGod(god);
            WriteShots();
            LanSession.Broadcast("qa/claw-done", "");
            clawDone = true;
        }
    }
}
#endif
