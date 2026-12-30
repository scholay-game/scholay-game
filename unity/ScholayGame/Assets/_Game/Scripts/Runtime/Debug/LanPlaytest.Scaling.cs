#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario scaling` and `--scenario scaling-lab` (co-op scaling, 主创 2026-12-06, CoopScaling): 2, 3 or 4 players
    // go from the camp through the school chapter's boss. `scaling` takes the elite room after the practice room,
    // `scaling-lab` the physics laboratory. `scaling-cycle2` is `scaling` in the second playthrough (0.2.0 M5), whose
    // elite room puts two elites in its second wave (CycleBalance.Elites): four players meet them and ten mobs, the
    // twelve-enemy cap, on the wave's twelve spawn spots.
    // The host counts every wave as it arrives: how many mobs (the one-player wave plus CoopScaling.MobsAdded, at most
    // CoopScaling.WaveCap enemies; the practice room, the laboratory and the boss room field what one player meets), every enemy's
    // full health (its one-player health times CoopScaling.Health for its tier), the boss's poise meter (160 times
    // CoopScaling.BossPoise), and that the wave's enemies carry the one-player wave's 经费 and drop worth between them.
    // It holds the wave until every guest's screen shows the same: the wave number and the count on its HUD, each
    // living enemy's full health, and the boss bar before and after one measured blow.
    // When a room is clear every player must have earned what that room pays one player alone.
    // While a wave stands the host times its own frames, and reads from the guests their frame rate and how far behind
    // their snapshots run: the waves a party adds to (more than six enemies) must keep pace with the small ones.
    public sealed partial class LanPlaytest
    {
        const float ScalingHold = 2.5f, ScalingPatience = 12f;
        int scalingEpoch = -1, scalingWave, scalingRound, scalingParty, scalingBlow, scalingFrames, scalingLag;
        bool scalingAsking, scalingPaid;
        float scalingSince, scalingHoldUntil, scalingAskAt, scalingSpan, scalingSlowest;
        // each seat's 经费 and drop worth when the room began, and what the room has paid one player so far
        readonly int[] scalingPurse = new int[4];
        readonly float[] scalingWorth = new float[4];
        int scalingPay;
        float scalingDrops;
        readonly HashSet<int> scalingSeen = new HashSet<int>();
        readonly Dictionary<int, string> scalingReports = new Dictionary<int, string>(), scalingLast = new Dictionary<int, string>();
        float scalingFrame = 1f / 35f;   // a guest's own frame time, smoothed
        // pace with up to six enemies standing (index 0) and with more (index 1): host frames per second, the slowest
        // guest's, and the snapshots a guest was behind
        readonly float[] scalingHostFps = { 0f, float.MaxValue }, scalingGuestFps = { 0f, float.MaxValue };
        readonly int[] scalingBehind = { int.MaxValue, 0 }, scalingCrowd = { 0, 0 };

        struct ScalingView
        {
            public int wave, hud, hp, maxHp;
            public string health, boss;
            public float poise;
            public override string ToString() => $"wave {wave}, {hud} enemies, full health {health}" +
                (string.IsNullOrEmpty(boss) ? "" : $", {boss} {hp}/{maxHp} with {poise * 100f:0}% of its poise");
        }

        void HandleScaling(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/scaling-seen") scalingReports[sender] = payload;
                return;
            }
            if (kind != "qa/scaling-ask" || sender != 0 || !LanWorld.Ready) return;
            var ask = payload.Split('|');
            if (ask.Length != 2 || ask[0] != LanSession.RoomEpoch.ToString(CultureInfo.InvariantCulture)) return;
            LanSession.SendHost("qa/scaling-seen", ask[1] + "|" + LanWorld.TestEnemiesShown() + "|" +
                (1f / Mathf.Max(scalingFrame, 1e-4f)).ToString("0.0", CultureInfo.InvariantCulture));
            sentProof = true;
        }

        void ScalingTick(float now)
        {
            // the practice room's upper exit is entered by a guest (DriveSchoolExit)
            LanWorld.TestInput(guestWalkEpoch == LanSession.RoomEpoch && ordinal == 1 ? Vector2.up : Vector2.zero);
            if (ordinal != 0)
            {   // a guest only answers the host (HandleScaling)
                scalingFrame = Mathf.Lerp(scalingFrame, Time.unscaledDeltaTime, .05f);
                return;
            }
            var director = FindAnyObjectByType<LevelDirector>();
            if (!director) return;
            var kind = director.Node.kind;
            if (scalingEpoch != LanSession.RoomEpoch)
            {
                scalingEpoch = LanSession.RoomEpoch; scalingWave = 0; scalingAsking = false; scalingPaid = false;
                scalingPay = 0; scalingDrops = 0f;
                scalingParty = LanWorld.Current.PartySize;
                Dev.God = true;                                     // nobody is hurt while a wave stands to be counted
                if (kind == NodeKind.Boss) Enemy.AiPaused = true;   // the boss waits: its bar is read before and after one blow
                foreach (var m in LanProgress.Roster)
                {
                    scalingPurse[m.seat] = m.run != null ? m.run.Currency : 0;
                    scalingWorth[m.seat] = ScalingWorth(m);
                }
                if (scalingParty != count) { Fail($"the room counts {scalingParty} players, {count} are playing"); return; }
            }
            if (now - roomAt < (kind == NodeKind.Hub ? 2f : 1.1f)) return;
            if (kind == NodeKind.Hub || kind == NodeKind.Interlude) { ScalingLeave(); return; }

            if (!director.Cleared)
            {
                if (director.Wave <= scalingWave || director.EnemiesAlive == 0) return;   // the next wave is on its way
                if (director.StillSpawning) return;   // a locked room's wave comes out a few at a time (LevelDirector.Arena)
                var wave = Enemy.All.Where(e => e && e.Alive).ToList();
                if (!scalingAsking)
                {
                    if (!ScalingCount(director, wave)) return;
                    scalingAsking = true; scalingRound++; scalingBlow = 0;
                    scalingSince = now; scalingHoldUntil = now + ScalingHold; scalingAskAt = 0f;
                    scalingSeen.Clear(); scalingFrames = 0; scalingSpan = scalingSlowest = 0f; scalingLag = 0;
                }
                scalingFrames++; scalingSpan += Time.unscaledDeltaTime; scalingSlowest = Mathf.Max(scalingSlowest, Time.unscaledDeltaTime);
                if (now >= scalingAskAt)
                {
                    scalingAskAt = now + .3f;
                    LanSession.Broadcast("qa/scaling-ask", LanSession.RoomEpoch.ToString(CultureInfo.InvariantCulture) + "|" + scalingRound);
                }
                var here = ScalingHere(director, wave);
                ScalingCompare(here);
                if (scalingSeen.Count < count - 1 || now < scalingHoldUntil)
                {
                    if (now - scalingSince > ScalingPatience)
                        Fail($"{scalingSeen.Count} of {count - 1} guests show the host's {here}; they last reported " +
                            string.Join("; ", scalingLast.Select(r => $"seat {r.Key}: {r.Value}")));
                    return;
                }
                var boss = wave.FirstOrDefault(e => e.isBoss);
                if (boss && scalingBlow == 0)
                {   // a blow of a known size: every guest's bar must then show the health and the poise the host has left
                    int hp = boss.hp, poise = boss.Poise;
                    var hero = LanWorld.ForSeat(0);
                    DamageSystem.Deal(new DamagePacket { attacker = hero, owner = hero, min = 100, max = 100, noCrit = true,
                        reaction = new HitInfo { type = HitType.Light } }, boss);
                    int dealt = hp - boss.hp;
                    if (dealt <= 0 || !boss.Alive || boss.State == EnemyState.Down || boss.Poise != (Enemy.BossBaseline ? poise : poise - dealt))   // 12-21: no poise breaks
                    { Fail($"a blow of {dealt} left the boss's poise at {boss.Poise}/{boss.poiseMax} (it was {poise})"); return; }
                    Debug.Log($"[LanTest] scaling: a blow of {dealt} leaves the boss's poise at {boss.Poise}/{boss.poiseMax}; " +
                        $"one player's boss would be at {Mathf.Max(0, 160 - dealt)}/160");
                    scalingBlow = 1; scalingRound++; scalingSeen.Clear(); scalingSince = scalingHoldUntil = now;
                    return;
                }
                ScalingPace(here);
                foreach (var enemy in wave)
                    DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                        min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                scalingWave = director.Wave; scalingAsking = false;
                return;
            }

            if (scalingWave < director.TotalWaves) { Fail($"the {kind} room was clear after {scalingWave} of {director.TotalWaves} waves were counted"); return; }
            if (!scalingPaid)
            {
                foreach (var m in LanProgress.Roster)
                {
                    int earned = (m.run != null ? m.run.Currency : 0) - scalingPurse[m.seat];
                    float drops = ScalingWorth(m) - scalingWorth[m.seat];
                    if (earned != scalingPay || Mathf.Abs(drops - scalingDrops) > 1e-3f)
                    {
                        Fail($"seat {m.seat} earned {earned} 经费 and {drops:0.000} of drops in the {ScalingRoom(director)} room; " +
                            $"one player earns {scalingPay} and {scalingDrops:0.000}");
                        return;
                    }
                }
                scalingPaid = true;
                Debug.Log($"[LanTest] scaling: {scalingParty} players, {ScalingRoom(director)} room clear: each of them earned {scalingPay} 经费 " +
                    $"and {scalingDrops:0.0} of drops, what the room pays one player");
            }
            if (kind == NodeKind.Boss)
            {
                if (!ScalingKeptPace()) return;
                if (finishAcks.Count == count - 1) { Pass(); return; }
                if (LanProgress.CanAdvance && now >= nextAdvance)
                {
                    nextAdvance = now + .4f;
                    LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                }
                return;
            }
            if (LanProgress.Campaign.FirstChapterPracticeRoom)
            {
                DriveSchoolExit(now);
                // this exit draws the next room unless one is already chosen (CampaignState.Advance): choose it once
                // the party has stood at the exit without being told
                if (exitStage >= 3 && !LanProgress.Campaign.ChosenSchoolBranch.HasValue)
                    LanProgress.Campaign.schoolPath = scenario == "scaling-lab" ? CampaignState.SchoolPath.Laboratory : CampaignState.SchoolPath.Elite;
                return;
            }
            ScalingLeave();
        }

        static string ScalingRoom(LevelDirector director) =>
            director.Node.kind == NodeKind.Normal && LanProgress.Campaign.FirstChapterPracticeRoom ? "practice" : director.Node.kind.ToString();

        void ScalingLeave()
        {
            if (!LanProgress.CanAdvance) return;
            var s = LanProgress.Campaign;
            if (s.UsesMaze && !s.restingAtCamp) { ScalingMazeDoor(s, FindAnyObjectByType<LevelDirector>()); return; }
            foreach (var slot in LanSession.Slots)
            {
                var actor = LanWorld.ForSeat(slot.seat);
                if (slot.online && actor && actor.IsAlive) LevelDirector.StandAtExit(actor);
            }
        }

        // A maze room is left by a door, not by the right edge (ExitX moves nobody on). The goal is the chapter's 挑战房 while
        // it is not yet cleared, then the boss's room. The host takes the door one step nearer: into a room not yet open it is
        // a vote that takes the whole party; into a cleared room the host walks there alone (LanWorld.TickMazeVote) and takes
        // the next door from that room, until a vote moves the party.
        string scalingDoorAt;
        float scalingDoorSince;
        void ScalingMazeDoor(CampaignState s, LevelDirector director)
        {
            string here = LanWorld.Current ? LanWorld.Current.LocalCell : null;
            if (string.IsNullOrEmpty(here)) here = s.MazeCell;
            string key = LanSession.RoomEpoch + "|" + here;
            // once a room; again if nothing came of it in 5 s (a hero just come in by a ladder is still held)
            if (scalingDoorAt == key && Time.unscaledTime - scalingDoorSince < 5f) return;
            var adj = s.MazeAdjacency();
            bool Done(string cell) => s.MazeIsCleared(cell) || (cell == s.MazeCell && director.Cleared);
            string goal = null;
            foreach (var cell in adj.Keys) if (s.MazeCode(cell) == "挑" && !Done(cell)) { goal = cell; break; }
            if (goal == null) foreach (var cell in adj.Keys) if (s.MazeCode(cell) == "王") { goal = cell; break; }
            if (goal == null) { Fail("no 挑战房 or boss room in the maze of chapter " + s.chapter); return; }
            var dist = MazeDeal.Distances(adj, goal);
            var doors = s.MazeDoors(here).FindAll(d => s.MazeCode(d.to) != "王" || d.to == goal);
            if (doors.Count == 0) { Fail("no door out of " + here + " toward " + goal); return; }
            int Far((CampaignState.MazeSide side, string to) d) => dist.TryGetValue(d.to, out var v) ? v : 999;
            doors.Sort((x, y) => Far(x).CompareTo(Far(y)));
            var door = doors[0];
            bool vote = !s.MazeCanWalkInto(door.to);
            if (vote && here == s.MazeCell) Gather();
            var spot = LevelDirector.MazeDoorSpot(door.side);
            LanWorld.ForSeat(0).Teleport(spot.x, spot.y, 1f);
            scalingDoorAt = key; scalingDoorSince = Time.unscaledTime;
            Debug.Log($"[LanTest] scaling: maze door {here} → {door.to} ({s.MazeCode(door.to)}, {(vote ? "a vote" : "alone")}), " +
                $"on the way to {goal} ({s.MazeCode(goal)})");
        }

        // What a seat has had out of its kills: 数据 and 样本 on the floor for it, in its backpack and in its drop meters.
        static float ScalingWorth(LanProgress.Member m)
        {
            float worth = 0f;
            foreach (var pile in LanProgress.TestDropsFor(m.seat)) if (pile.resource != StudyResource.Texts) worth += pile.amount;
            if (m.growth == null) return worth;
            for (int r = 0; r < StudyResource.Count; r++)
                if (r != StudyResource.Texts) worth += m.growth.Held(r) + (m.growth.meters != null ? m.growth.meters[r] : 0f);
            return worth;
        }

        // Host: the wave that has just arrived is the one-player wave made up for this party. The one-player numbers are
        // LevelDirector's (SpawnCampaignEnemy, CampaignWave, FirstChapterPracticeWave, SpawnLabCombat).
        bool ScalingCount(LevelDirector director, List<Enemy> wave)
        {
            var node = director.Node;
            var campaign = LanProgress.Campaign;
            int ch = node.chapter != null ? node.chapter.number : 6, n = director.Wave, party = scalingParty;
            float scale = (1f + 0.18f * (ch - 1)) * CycleBalance.StrengthOf(campaign.playthrough);
            // what one kill pays, as SpawnCampaignEnemy rounds it (LevelDirector.BountyScale, tuning key bounty.scale)
            int Pay(int bounty) => LevelDirector.BountyScale != 1f ? Mathf.Max(0, Mathf.FloorToInt(bounty * LevelDirector.BountyScale + .5f)) : bounty;
            int mobPay = Pay(Enemy.TunedBounty + 2 * ch), elitePay = Pay(Enemy.TunedBounty * 4 + 5 * ch), bossPay = Pay(200 + 40 * ch);
            // the one-player wave; `crowd`: a party adds mobs to it; `paidMobs`: what its mobs pay, counted in mobs
            int soloMobs = 0, paidMobs = -1, elites = 0, bosses = 0;
            bool crowd = false;
            switch (node.kind)
            {
                case NodeKind.Normal when campaign.FirstChapterPracticeRoom: soloMobs = n == 1 ? 2 : 4; break;
                case NodeKind.Normal:
                    soloMobs = n == 1 ? LevelDirector.SoloWave1 : LevelDirector.SoloWave2;
                    paidMobs = Mathf.Min(soloMobs, n == 1 ? LevelDirector.PaidWave1 : LevelDirector.PaidWave2);
                    crowd = true;
                    break;
                case NodeKind.Elite:
                    crowd = true;
                    if (n == 1) { soloMobs = LevelDirector.SoloWave1; paidMobs = Mathf.Min(soloMobs, LevelDirector.PaidWave1); }
                    else if (n < director.TotalWaves)
                    {   // 撑过三波 (ChallengeRoom): a second wave of mobs before the elites
                        soloMobs = LevelDirector.SoloWave2; paidMobs = Mathf.Min(soloMobs, LevelDirector.PaidWave2);
                    }
                    else
                    {
                        elites = Mathf.Clamp(CycleBalance.ElitesOf(campaign.playthrough), 0, 6);
                        soloMobs = LevelDirector.EliteRoomSoloMobs(elites);
                        paidMobs = LevelDirector.EliteRoomPaidMobs(elites);
                    }
                    break;
                case NodeKind.Fun: soloMobs = 5; break;
                default: bosses = 1; break;
            }
            int added = party switch { 2 => CoopScaling.Mobs2, 3 => CoopScaling.Mobs3, 4 => CoopScaling.Mobs4, _ => 0 };
            int cap = Mathf.Min(CoopScaling.WaveCap, CoopScaling.MaxWaveCap);
            int mobs = crowd ? Mathf.Max(soloMobs, Mathf.Min(soloMobs + added, cap - elites)) : soloMobs;

            int seenMobs = 0, seenElites = 0, seenBosses = 0, pay = 0;
            float worth = 0f;
            var health = new List<string>();
            foreach (var e in wave)
            {
                var def = e.isBoss ? node.boss : node.chapter == null ? null
                    : e.clipPrefix == node.chapter.elite.prefix ? node.chapter.elite
                    : System.Array.Find(node.chapter.mobs, m => m.prefix == e.clipPrefix);
                if (def == null) { Fail($"wave {n} of the {ScalingRoom(director)} room fields an enemy this chapter does not have: {e.clipPrefix}"); return false; }
                int solo = def.tier switch
                {
                    EnemyTier.Mob => Mathf.RoundToInt(Enemy.TunedHp * scale * def.hpMult),
                    EnemyTier.Elite => Mathf.RoundToInt(Enemy.TunedHp * 3.2f * scale * def.hpMult),
                    _ => Mathf.RoundToInt(LevelDirector.BossHp * scale * def.hpMult * (node.kind == NodeKind.Final ? 1.5f : 1f)),
                };
                int want = Mathf.RoundToInt(solo * CoopScaling.Health(def.tier, party));
                if (node.kind == NodeKind.Fun)
                {   // the laboratory's five are lighter than the chapter's (SpawnLabCombat)
                    solo = Mathf.Max(1, Mathf.RoundToInt(solo * .7f));
                    want = Mathf.Max(1, Mathf.RoundToInt(want * .7f));
                }
                if (e.maxHp != want)
                {
                    Fail($"{def.name} in wave {n} of the {ScalingRoom(director)} room has {e.maxHp} health for {party} players; " +
                        $"one player's has {solo}, times {CoopScaling.Health(def.tier, party)} is {want}");
                    return false;
                }
                if (e.isBoss)
                {
                    int poise = Mathf.RoundToInt(160 * CoopScaling.BossPoise(party));
                    if (e.poiseMax != poise || e.Poise != poise)
                    { Fail($"the boss's poise is {e.Poise}/{e.poiseMax} for {party} players; 160 times {CoopScaling.BossPoise(party)} is {poise}"); return false; }
                    health.Add($"{def.name} {e.maxHp} (one player: {solo}), poise {e.poiseMax} (one player: 160)");
                }
                else if (!health.Contains($"{def.name} {e.maxHp} (one player: {solo})")) health.Add($"{def.name} {e.maxHp} (one player: {solo})");
                if (def.tier == EnemyTier.Mob) seenMobs++; else if (def.tier == EnemyTier.Elite) seenElites++; else seenBosses++;
                pay += e.bounty; worth += e.studyWorth;
            }
            if (seenMobs != mobs || seenElites != elites || seenBosses != bosses)
            {
                Fail($"wave {n} of the {ScalingRoom(director)} room fields {seenMobs} mobs, {seenElites} elites and {seenBosses} bosses for {party} players; " +
                    $"it should field {mobs}, {elites} and {bosses} (one player meets {soloMobs} mobs)");
                return false;
            }
            if (paidMobs < 0) paidMobs = soloMobs;   // the staged rooms pay mob by mob
            int soloPay = paidMobs * mobPay + elites * elitePay + bosses * bossPay;
            float soloWorth = paidMobs * StudyDrops.WorthOf(EnemyTier.Mob) + elites * StudyDrops.WorthOf(EnemyTier.Elite) + bosses * StudyDrops.WorthOf(EnemyTier.Boss);
            if (pay != soloPay || Mathf.Abs(worth - soloWorth) > 1e-3f)
            {
                Fail($"wave {n} of the {ScalingRoom(director)} room carries {pay} 经费 and {worth:0.000} of drops for each of {party} players; " +
                    $"one player's wave carries {soloPay} and {soloWorth:0.000}");
                return false;
            }
            scalingPay += soloPay; if (!LanProgress.Occupies) scalingDrops += soloWorth;   // a maze run drops nothing (学招改占用)
            Debug.Log($"[LanTest] scaling: {party} players, {ScalingRoom(director)} room wave {n}: {mobs} mobs (one player: {soloMobs})" +
                (elites > 0 ? $", {elites} elite" : "") + (bosses > 0 ? ", the boss" : "") + "; " + string.Join(", ", health) +
                $"; the wave carries {pay} 经费 and {worth:0.0} of drops for each player, as it does for one");
            return true;
        }

        // Host: what its own screen would show of the wave, in the terms a guest reports (LanWorld.TestEnemiesShown).
        static ScalingView ScalingHere(LevelDirector director, List<Enemy> wave)
        {
            var living = wave.Where(e => e && e.Alive).ToList();
            var view = new ScalingView { wave = director.Wave, hud = director.EnemiesAlive,
                health = string.Join(",", living.Select(e => e.maxHp).OrderBy(h => h)), boss = "", poise = 1f };
            var boss = living.FirstOrDefault(e => e.isBoss);
            if (boss)
            {
                view.boss = boss.Name; view.hp = boss.hp; view.maxHp = boss.maxHp;
                view.poise = Mathf.Clamp01(boss.Poise / (float)Mathf.Max(1, boss.poiseMax));
            }
            return view;
        }

        // Host: take every guest's answer to the current question; a guest whose screen agrees is counted.
        void ScalingCompare(ScalingView here)
        {
            foreach (var report in scalingReports.ToArray())
            {
                scalingReports.Remove(report.Key);
                // round | wave | HUD count | full health of each living enemy | boss name | health | full health | poise | snapshot | frames per second
                var f = report.Value.Split('|');
                if (f.Length != 10 || !int.TryParse(f[0], out int round) || round != scalingRound) continue;
                scalingLast[report.Key] = report.Value;
                if (!int.TryParse(f[1], out int wave) || !int.TryParse(f[2], out int hud) || !int.TryParse(f[5], out int hp) ||
                    !int.TryParse(f[6], out int maxHp) || !float.TryParse(f[7], NumberStyles.Float, CultureInfo.InvariantCulture, out float poise) ||
                    !int.TryParse(f[8], out int tick)) continue;
                bool same = wave == here.wave && hud == here.hud && f[3] == here.health && f[4] == here.boss &&
                    (here.boss == "" || (hp == here.hp && maxHp == here.maxHp && Mathf.Abs(poise - here.poise) < .002f));
                if (!same) continue;
                scalingSeen.Add(report.Key);
                scalingLag = Mathf.Max(scalingLag, LanWorld.TestSnapshotTick - tick);
            }
        }

        // Host, as a wave is about to be cleared: every guest showed it; note the pace kept while it stood.
        void ScalingPace(ScalingView here)
        {
            float host = scalingFrames / Mathf.Max(scalingSpan, 1e-3f), guests = float.MaxValue;
            foreach (var last in scalingLast.Values)
            {
                var f = last.Split('|');
                if (f.Length == 10 && float.TryParse(f[9], NumberStyles.Float, CultureInfo.InvariantCulture, out float fps)) guests = Mathf.Min(guests, fps);
            }
            int big = here.hud > 6 ? 1 : 0;
            if (big == 1)
            {
                scalingHostFps[1] = Mathf.Min(scalingHostFps[1], host); scalingGuestFps[1] = Mathf.Min(scalingGuestFps[1], guests);
                scalingBehind[1] = Mathf.Max(scalingBehind[1], scalingLag);
            }
            else
            {
                scalingHostFps[0] = Mathf.Max(scalingHostFps[0], host); scalingGuestFps[0] = Mathf.Max(scalingGuestFps[0], guests);
                scalingBehind[0] = Mathf.Min(scalingBehind[0], scalingLag);
            }
            scalingCrowd[big] = Mathf.Max(scalingCrowd[big], here.hud);
            Debug.Log($"[LanTest] scaling: every guest shows {here}; with it standing {scalingSpan:0.0} s the host ran at {host:0.0} fps " +
                $"(slowest frame {scalingSlowest * 1000f:0} ms), the slowest guest at {guests:0.0} fps, snapshots at most {scalingLag} behind");
        }

        // Host, at the end: the waves a party adds to kept pace with the small ones (the worst of the big against the
        // best of the small; every process aims at 35 frames a second and a snapshot every 67 ms).
        bool ScalingKeptPace()
        {
            if (scalingCrowd[0] == 0 || scalingCrowd[1] == 0) return true;
            if (scalingHostFps[1] < .8f * scalingHostFps[0] || scalingGuestFps[1] < .8f * scalingGuestFps[0] || scalingBehind[1] > scalingBehind[0] + 5)
            {
                Fail($"waves of up to {scalingCrowd[1]} enemies fell behind: host {scalingHostFps[1]:0.0} fps, slowest guest {scalingGuestFps[1]:0.0} fps, " +
                    $"snapshots {scalingBehind[1]} behind; waves of up to {scalingCrowd[0]}: {scalingHostFps[0]:0.0} fps, {scalingGuestFps[0]:0.0} fps, {scalingBehind[0]} behind");
                return false;
            }
            Debug.Log($"[LanTest] scaling: {scalingParty} players kept pace: waves of up to {scalingCrowd[1]} enemies ran at {scalingHostFps[1]:0.0} fps on the host and " +
                $"{scalingGuestFps[1]:0.0} fps on the slowest guest with snapshots at most {scalingBehind[1]} behind; waves of up to {scalingCrowd[0]} enemies at " +
                $"{scalingHostFps[0]:0.0} fps, {scalingGuestFps[0]:0.0} fps and {scalingBehind[0]} behind");
            scalingCrowd[1] = 0;   // said once
            return true;
        }
    }

    public sealed partial class LanWorld
    {
        /// LAN acceptance (scaling), on a guest: the wave and the enemy count its HUD shows, the full health of every
        /// living enemy it draws (ascending), its boss bar (name, health, full health, poise) and the newest snapshot
        /// any of its actors was drawn from (the room state comes less often: every 0.45 s).
        internal static string TestEnemiesShown()
        {
            if (!Current || Current.remote == null) return "0|0|||0|0|1|0";
            var health = new List<int>();
            int newest = 0;
            foreach (var replica in Current.replicas.Values)
            {
                var f = replica.actor;
                if (f == null) continue;
                newest = Mathf.Max(newest, f.tick);
                if (f.seat < 0 && f.maxHp > 0 && f.hp > 0) health.Add(f.maxHp);
            }
            health.Sort();
            ReplicaBoss(out string name, out int hp, out int maxHp, out float poise, out _, out _, out _);
            return Current.level.Wave + "|" + Current.ReplicaEnemyCount + "|" + string.Join(",", health) + "|" + name + "|" + hp + "|" + maxHp + "|" +
                poise.ToString("0.0000", CultureInfo.InvariantCulture) + "|" + newest;
        }

        /// On the host: the snapshot it last sent.
        internal static int TestSnapshotTick => Current ? Current.snapshotTick : 0;
    }
}
#endif
