#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario guard` (12-24), two players: 巴克's 越狱猩猩 (seat 1's) holds his door against a turret's shots, then a grunt's charge.
    // First 巴克 walks to and fro before somebody who stands on one side of him, then on the other: 越狱猩猩's feet are measured on both
    // machines as in `summonfeet`, walking backwards, changing sides and coming back from being thrown too.
    // The guest must see the sparks on the door, and him braced and thrown back as far as on the host. A boss's claw from in front of
    // the door ends on it too (12-25). Then 巴克 stands in the
    // host's 老爷车 and empties his gun: 装弹手 throws him the full one up to where he stands, and the guest sees both guns fly.
    public sealed partial class LanPlaytest
    {
        const float GuardWalk = 12f;
        int guardStep = -1;      // the guest's: 0 shots, 1 the charge, 2 the car, 4 walking about, 5 a boss's claw
        float guardAt, guardTapAt, guardThrown, guardLast = float.NaN;
        int guardStopped, guardShoved, guardGuns;
        bool guardRode, guardWalked;
        int guardSides;
        int guardHits, guardOwnHits = -1, guardOwnHit;
        Enemy guardBoss;
        string guardDoor;
        readonly HashSet<string> guardClaw = new(), guardSparks = new(), guardBraced = new(), guardFlying = new();

        void HandleGuard(int sender, string kind, string payload)
        {
            if (LanSession.IsHost && kind == "qa/guard-seen") Debug.Log($"[LanTest] seat {sender} guard: {payload}");
            if (sender == 0 && kind == "qa/guard" && int.TryParse(payload, out int step)) { guardStep = step; guardAt = Time.realtimeSinceStartup; guardLast = float.NaN; }
        }

        void GuardTick(float now)
        {
            feetByStep = LanSession.IsHost ? stage is >= 2 and <= 5 or 10 : guardStep is 0 or 1 or 4;
            if (!TryGetComponent<SummonFeetProbe>(out _)) gameObject.AddComponent<SummonFeetProbe>().check = this;
            if (LanSession.IsHost) { GuardHost(now); return; }
            if (guardStep < 0) return;
            bool tap = guardStep == 2 && now - guardAt > 1.2f && now >= guardTapAt;
            if (tap) guardTapAt = now + .15f;
            // out and back, slowly the first two times and then at full pace
            float walked = now - guardAt;
            var way = guardStep != 4 || walked > GuardWalk - 1f ? 0f : (Mathf.Repeat(walked, 4f) < 2f ? -1f : 1f) * (Mathf.Repeat(walked, 8f) < 4f ? .5f : 1f);
            LanWorld.TestInput(new Vector2(way, 0f), fireTap: tap);
            foreach (var r in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.sprite || r.forceRenderingOff) continue;
                string name = r.sprite.name;
                if (name.Contains("iron-spark")) (guardStep == 5 ? guardClaw : guardSparks).Add(name);
                else if (name.StartsWith("summon-buck-jailbreaker-brace", System.StringComparison.Ordinal))
                {
                    guardBraced.Add(name);
                    if (guardStep != 1) continue;
                    if (float.IsNaN(guardLast)) guardLast = r.transform.position.x;
                    guardThrown = Mathf.Max(guardThrown, Mathf.Abs(r.transform.position.x - guardLast));
                }
                else if (guardStep == 2 && name.StartsWith("buck-gun-flying", System.StringComparison.Ordinal)) guardFlying.Add(name);
            }
            if (guardStep == 5 && LanWorld.ForSeat(1) is { } me)
            {   // his own hero, on his own machine
                if (guardOwnHits < 0) guardOwnHits = me.Hp;
                guardOwnHit = Mathf.Max(guardOwnHit, guardOwnHits - me.Hp);
            }
            if (guardStep != 3 || sentProof) return;
            string seen = $"{guardSparks.Count} pictures of sparks on the door, {guardBraced.Count} of him braced, thrown {guardThrown:0.0}; {guardFlying.Count} of guns in the air by the car; {guardClaw.Count} of sparks under a boss's claw, {guardOwnHit} health lost to it";
            Debug.Log("[LanTest] guard: " + seen);
            string feet = GuardFeet(out string slid);
            if (slid != null) { Fail($"his feet slide here ({slid}): {feet}"); return; }
            if (guardSparks.Count < 3 || guardBraced.Count < 6 || guardThrown < 1.6f || guardFlying.Count < 4 || guardClaw.Count < 2 || guardOwnHit > 0) { Fail("the door is not seen here as on the host: " + seen); return; }
            sentProof = true;
            LanSession.SendHost("qa/guard-seen", seen);
            LanSession.SendHost("qa/proof", "");
        }

        /// How 越狱猩猩's feet came down, by how he went; and which way of going slid.
        string GuardFeet(out string slid)
        {
            slid = null;
            var all = new List<float>();
            string seen = "";
            foreach (var (how, misses) in feetMissed.Where(m => m.Key.StartsWith("buck-jailbreaker", System.StringComparison.Ordinal)).OrderBy(m => m.Key))
            {
                misses.Sort(); all.AddRange(misses);
                seen += $"; {how["buck-jailbreaker".Length..].Trim()} {misses.Count} steps, {misses.Count(m => m > FeetMost)} off, most {misses[^1]:0.0}";
            }
            all.Sort();
            float most = all.Count == 0 ? 0f : all[(int)(all.Count * .95f)];
            if (most > FeetMost || all.Count < 30) slid = $"95% of {all.Count} within {most:0.0}";
            seen = $"{all.Count} steps, 95% within {most:0.0}{seen}";
            Debug.Log("[LanTest] guard feet: " + seen);
            return seen;
        }

        void GuardHost(float now)
        {
            var level = FindAnyObjectByType<LevelDirector>();
            var buck = LanWorld.ForSeat(1); var rhino = LanWorld.ForSeat(0);
            if (!level || !buck || !rhino || !buck.IsAlive || !rhino.IsAlive) return;
            void Next(int step) { stage++; guardAt = now; LanSession.Broadcast("qa/guard", step.ToString()); }
            Enemy Put(string prefix, float x)
            {
                level.ClearEnemies();
                var e = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == prefix), x, 2.4f, moves: 1);
                e.maxHp = e.hp = 10000000;
                return e;
            }
            float t = now - guardAt;
            var door = BuckFumboCompanion.AtTheDoor;
            switch (stage)
            {
                case 0:
                    if (buck.Def.id != "gorilla") { Fail("seat 1 is not 巴克: " + buck.Def.id); return; }
                    level.ClearEnemies();
                    buck.Teleport(LevelDirector.MidX - 2f, 2.4f, 1f); rhino.Teleport(LevelDirector.MidX - 3f, 4f, 1f);
                    if (!CastForm(buck, "gorilla.fumbo.summon.b")) { Fail($"巴克 could not blow his leaf flute (state {buck.State})"); return; }
                    Next(-1);
                    return;
                case 1:
                    if (!door || !door.DoorStands) { if (t > 6f) Fail("越狱猩猩 does not stand at his door"); return; }
                    if (!guardWalked)
                    {
                        guardWalked = true;
                        Enemy.AiPaused = true;
                        Put("rusher", buck.X + 5f);
                        stage = 9; Next(4);
                        return;
                    }
                    Put("armturret", buck.X + 6.5f);
                    guardStopped = BuckFumboCompanion.DoorStopped; guardShoved = BuckFumboCompanion.DoorShoved;
                    Next(0);
                    return;
                case 2:
                    if (BuckFumboCompanion.DoorStopped - guardStopped < 2) { if (t > 9f) Fail("no shots on the door"); return; }
                    Put("rusher", buck.X + 5.6f);
                    Next(1);
                    return;
                case 3:
                    if (BuckFumboCompanion.DoorShoved == guardShoved)
                    {
                        foreach (var e in Enemy.All) if (e) e.DashSoon();
                        if (t > 6f) Fail("no charge ended on the door");
                        return;
                    }
                    level.ClearEnemies();
                    stage = 20; guardAt = now;
                    return;
                case 20:   // up again: a boss's claw from in front of him
                    if (!door || !door.DoorStands || t < 2f) { if (t > 8f) Fail("he does not stand at his door again"); return; }
                    guardBoss = Put("tapirmech", buck.X + 6f);
                    Enemy.AiPaused = true;
                    guardStopped = BuckFumboCompanion.DoorStopped; guardHits = buck.HitsTaken;
                    Next(5); stage = 21;
                    return;
                case 21:
                    if (!door || !door.DoorStands || door.DoorX < buck.X + 1.6f) { if (t > 8f) Fail("he does not walk up before 巴克"); return; }
                    guardBoss.Teleport(door.DoorX + 1.2f, door.Depth);
                    guardBoss.BeginBossMove(guardBoss.bossDef.moves.First(m => m.id == "claw"));
                    stage = 22; guardAt = now;
                    return;
                case 22:
                    string stands = !door ? "gone" : door.DoorStands ? "up" : "not up";
                    if (stands != guardDoor)
                    {
                        guardDoor = stands;
                        Debug.Log(System.FormattableString.Invariant($"[LanTest] guard: {t:0.00} s after its start the door is {stands}{(door ? $" at {door.DoorX:0.0} facing {door.Facing}, depth {door.Depth:0.0}" : "")}; {guardBoss.State} at {guardBoss.X:0.0}, {guardBoss.Depth:0.0}; 巴克 {buck.X:0.0}, {buck.Depth:0.0}"));
                    }
                    if (t < 2f) return;
                    Debug.Log($"[LanTest] guard: a boss's claw before the door: {BuckFumboCompanion.DoorStopped - guardStopped} on the door, {buck.HitsTaken - guardHits} on 巴克");
                    if (BuckFumboCompanion.DoorStopped == guardStopped || buck.HitsTaken > guardHits) { Fail("the door did not stop a boss's claw"); return; }
                    Enemy.AiPaused = false;
                    level.ClearEnemies();
                    stage = 4; guardAt = now;
                    return;
                case 4:
                    if (t < 1.5f) return;
                    level.ClearEnemies();
                    if (!CastForm(buck, "gorilla.fumbo.summon.a")) { if (t > 9f) Fail($"巴克 could not call his 装弹手 (state {buck.State})"); return; }
                    stage++; guardAt = now;
                    return;
                case 5:
                    if (t < 3f) return;
                    if (!RhinoMachines.Cast(rhino, "rhino.fumbo.ride.core")) { if (t > 9f) Fail("no 老爷车"); return; }
                    guardGuns = buck.GetComponent<BuckSkillCombat>().GunsThrown;
                    Next(2);
                    return;
                case 6:
                    var kit = rhino.GetComponent<RhinoMachines>();
                    if (buck.Body.seatLift <= 0f && !guardRode)
                    {
                        if (t > 4f) { Fail("巴克 could not get into the 老爷车"); return; }
                        if (buck.State == PlayerState.Free && RhinoMachines.InteractionHint(buck) == null) buck.Teleport(kit.VehiclePosition.x, kit.VehiclePosition.y, 1f);
                        if (RhinoMachines.TryInteract(buck)) guardRode = true;
                        return;
                    }
                    int thrown = buck.GetComponent<BuckSkillCombat>().GunsThrown - guardGuns;
                    if (thrown > 0)
                    {
                        Debug.Log($"[LanTest] guard: a full gun thrown up to 巴克 in the 老爷车 (lifted {buck.Body.seatLift:0.00}, ammo {buck.Ammo})");
                        if (buck.Body.seatLift <= 0f) { Fail("he was not in the car any more"); return; }
                        stage++; guardAt = now;
                    }
                    else if (t > 7f) Fail($"no gun thrown up to him in the car (lifted {buck.Body.seatLift:0.00}, ammo {buck.Ammo})");
                    return;
                case 7:
                    if (t < .8f) return;
                    GuardFeet(out _);
                    Next(3);
                    return;
                case 10:
                    // whoever stands there goes over to the other side every three seconds
                    if ((int)(t / 3f) != guardSides) { guardSides = (int)(t / 3f); Put("rusher", buck.X + (guardSides % 2 == 0 ? 5f : -5f)); }
                    if (t < GuardWalk) return;
                    Enemy.AiPaused = false;
                    level.ClearEnemies();
                    buck.Teleport(LevelDirector.MidX - 2f, 2.4f, 1f);
                    if (!CastForm(buck, "gorilla.fumbo.summon.b")) { if (t > GuardWalk + 14f) Fail($"巴克 could not call him again (state {buck.State})"); return; }
                    stage = 1; guardAt = now;
                    return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .3f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }
    }
}
#endif
