#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario gear` (地牢计划 装备联机): each seat's own gear in the co-op maze. The party leaves camp into chapter 1;
    // the host clears rooms (walking on through a door vote when a room gives no crates) until a cleared room drops one
    // crate per seat, each with that seat's flag. Seat 1's hero stands on the host's crate first, which must stay shut;
    // then every hero opens its own and takes what spills out, into its own bag (LanProgress.GearForSeat). The host
    // checks every seat's bag got something; every guest waits until its own copy of its bag (the progress snapshot)
    // shows it, takes the first worn piece off from its gear page's path (a request the host applies), and checks the
    // piece came back in its backpack. Last, 祝圣 (GearHoly): the host puts a 传奇 on every
    // seat and blesses it as the trolley's branch would; every guest's own copy of its bag must show it 圣堂, and its
    // seat must get the 祝圣 chime (a signal on its notice, no words since 12-18).
    public sealed partial class LanPlaytest
    {
        int gearStage;
        int gearCrates = 1;   // a seat's crates in the room being checked
        float gearStageAt;
        bool gearGo, gearAsked;
        float gearPressAt;      // 按 E 捡: when every machine pressed E last
        bool gearLooked;        // seat 1 pressed E at the host's piece
        int gearLook;           // 0 not yet, 1 seat 1 stands there, 2 it was told to press
        int gearWornBefore = -1;
        string gearOff;
        /// 装备格重排 (12-22): after the take-off the guest asks for the other outfit; the snapshot must bring it back on.
        int swapStage, swapActive, swapWear;
        string swapSeen;
        readonly HashSet<int> gearRooms = new HashSet<int>();
        // A room boost (GearBag.RoomBoost, no piece gives one now) on a guest's study board (#157): the host lends every seat Boost, the guest's board must count it
        static readonly GearAttrs Boost = new GearAttrs { i = 7, t = 8, p = 9 };
        bool boostGo, boostDone;
        float boostAt;
        readonly HashSet<int> boostAcks = new HashSet<int>();
        const string HolyItem = "devil.1";   // 能量饮料, a 传奇 that ascends to 圣堂
        bool holyGo, holyDone;
        float holyAt;
        readonly HashSet<int> holyAcks = new HashSet<int>();

        void HandleGear(int sender, string kind, string payload)
        {
            if (kind == "qa/gear-go" && sender == 0 && !LanSession.IsHost) gearGo = true;
            else if (kind == "qa/gear-e" && sender == 0 && !LanSession.IsHost && (payload != "look" || LanSession.LocalSeat == 1)) StartCoroutine(GearPressE(payload == "look"));
            else if (kind == "qa/gear-f" && sender == 0 && !LanSession.IsHost && (payload == "" || payload == LanSession.LocalSeat.ToString())) StartCoroutine(GearPressF(payload != ""));
            else if (kind == "qa/gear" && LanSession.IsHost) Debug.Log($"[LanTest] seat {sender}: {payload}");
            else if (kind == "qa/boost-go" && sender == 0 && !LanSession.IsHost) { boostGo = true; boostAt = Time.unscaledTime; }
            else if (kind == "qa/boost-ok" && LanSession.IsHost) { boostAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
            else if (kind == "qa/holy-go" && sender == 0 && !LanSession.IsHost) { holyGo = true; holyAt = Time.unscaledTime; }
            else if (kind == "qa/holy-ok" && LanSession.IsHost) { holyAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
        }

        int gearHostHad, gearOneHad, gearTried, gearOwnShut;
        GearOwned gearTestPiece;

        /// This machine presses F at a crate (主创 12-22); `others`: at the host's, where no key may be offered to it.
        IEnumerator GearPressF(bool others)
        {
            string offered = LanWorld.LocalVehicleHint;
            using (var devices = new TestDevices("gear-f")) yield return Press(devices, UnityEngine.InputSystem.Key.F);
            if (!others) yield break;
            if (offered == "F") Fail("the host's crate offered seat 1 an F"); else LanSession.SendHost("qa/gear", "ok: pressed F at the host's crate, none was offered");
        }

        /// This machine presses E (a test keyboard, as a player would); `look`: seat 1 at the host's piece reports its plate.
        IEnumerator GearPressE(bool look)
        {
            using (var devices = new TestDevices("gear-e")) yield return PressE(devices);
            if (!look) yield break;
            yield return new WaitForSecondsRealtime(.3f);
            var piece = NpcConversation.FloorPiece;
            string said = $"at the host's piece: plate {(piece != null ? piece.item.name : "none")}, own {NpcConversation.FloorPieceMine}, key {NpcConversation.FloorPieceMine && NpcConversation.FloorPieceRoom}";
            if (piece == null || NpcConversation.FloorPieceMine) Fail(said); else LanSession.SendHost("qa/gear", "ok: " + said);
        }

        void GearTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            var s = LanProgress.Campaign;
            if (ordinal == 0) GearHost(now, level, s);
            else GearGuest(now, s);
        }

        IEnumerable<int> OnlineSeats() => LanSession.Slots.Where(x => x != null && x.online && LanWorld.ForSeat(x.seat)).Select(x => x.seat);

        void GearHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f) return;   // the ladder still holds the heroes
            if (!s.UsesMaze)
            {   // camp: everyone walks out to the right
                if (!level.Cleared || !LanProgress.CanAdvance) return;
                foreach (int seat in OnlineSeats()) { var a = LanWorld.ForSeat(seat); if (a.IsAlive) LevelDirector.StandAtExit(a); }
                return;
            }
            if (!level.Cleared)
            {
                foreach (var enemy in Enemy.All.ToArray())
                    if (enemy && enemy.Alive)
                        DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                            min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                gearStageAt = now;
                return;
            }
            var field = level.GearFloor;
            var seats = OnlineSeats().ToList();
            if (gearStage > 0 && BringBack(seats, s)) return;
            if (gearStage == 0)
            {   // a cleared room: wait for the crates to land; none (or all opened), walk on through a door
                if (now - gearStageAt < 1.5f) return;
                // the maze's first room also has everybody's start crate (LevelDirector.DropStartCrate)
                gearCrates = s.MazeCell == s.MazeEntry && s.chapter == 1 ? 2 : 1;
                if (field && seats.All(x => field.CratesOf(x) == gearCrates) && gearRooms.Add(-LanSession.RoomEpoch))
                {
                    Debug.Log($"[LanTest] gear: {s.MazeCell} ({s.MazeCode(s.MazeCell)}) dropped {gearCrates} crate(s) for each of seats {string.Join(",", seats)}");
                    gearStage = 1; gearStageAt = now;
                    return;
                }
                if (field && field.CratesLeft > 0) { Fail($"{s.MazeCell} dropped crates, but not {gearCrates} a seat ({field.CratesLeft} for {seats.Count} seats)"); return; }
                if (LanWorld.Away(0))
                {   // a dead end (the shop): the host walked back alone into an open room and votes from there for the next one
                    var next = s.MazeVoteTargets().FirstOrDefault(c => s.MazeCode(c) != "王");
                    if (next == null) { Fail("no room left to vote for out of " + s.MazeCell); return; }
                    if (LanWorld.ScopeVote != next) { LanWorld.SetScopeVote(next); Debug.Log($"[LanTest] gear: {s.MazeCell} is a dead end; the host votes for {next} from {level.ViewCell}"); }
                    return;
                }
                if (!LanProgress.CanAdvance || !gearRooms.Add(LanSession.RoomEpoch)) return;
                if (gearRooms.Count(r => r > 0) > 6) { Fail("six cleared rooms and not every seat got a piece to wear"); return; }
                var door = s.MazeDoors(s.MazeCell).Find(d => s.MazeCode(d.to) != "王" && !s.MazeIsCleared(d.to));
                if (door.to == null) door = s.MazeDoors(s.MazeCell).Find(d => s.MazeCode(d.to) != "王");
                if (door.to == null) { Fail(s.MazeCell + " has no door to walk on through"); return; }
                Gather();
                var spot = LevelDirector.MazeDoorSpot(door.side);
                LanWorld.ForSeat(0).Teleport(spot.x, spot.y, 1f);
                Debug.Log($"[LanTest] gear: {s.MazeCell} ({s.MazeCode(s.MazeCell)}) gave no crates; on to {door.to}");
            }
            else if (gearStage == 1)
            {   // seat 1 on the host's crate: it stays shut
                var mine = field.NextOf(0);
                var other = LanWorld.ForSeat(1);
                if (mine == null || !other) { Fail("no crate for the host or no hero at seat 1"); return; }
                other.Teleport(mine.Value.x, mine.Value.y, 1f);
                gearStage = 2; gearStageAt = now; gearTried = 0;
            }
            else if (gearStage == 2)
            {   // it stands there, presses F on its own machine, then swings K twice
                float t = now - gearStageAt;
                if (field.CratesOf(0) != gearCrates) { Fail("seat 1's hero opened the host's crate"); return; }
                if (gearTried == 0 && t > .8f) { gearTried = 1; LanSession.Broadcast("qa/gear-f", "1"); }
                if (gearTried == 1 && t > 2f || gearTried == 2 && t > 3f) { gearTried++; LanWorld.ForSeat(1).autoMeleePress = true; }
                if (t < 4.2f) return;
                Debug.Log("[LanTest] gear: seat 1 stood on the host's crate, pressed F and swung K twice, and it stayed shut");
                Gather();
                gearStage = 3; gearStageAt = now; gearTried = 0; gearPressAt = now; gearOwnShut = field.CratesLeft;
            }
            else if (gearStage == 3)
            {   // every hero walks onto its own crate and stands there: it stays shut; then the host strikes its own with K and the
                // guests press F, each on its machine (主创 12-22); then onto each piece of its own and presses E there (按 E 捡); once the
                // crates are open, seat 1 first presses E at the host's piece: it stays, and seat 1's plate shows no key
                bool left = false, opened = seats.All(x => field.CratesOf(x) == 0);
                if (opened && !gearLooked && field.PiecesOf(0) > 0)
                {
                    int hostHas = field.PiecesOf(0), oneCarries = LanProgress.GearForSeat(1) is { } b1 ? b1.worn.Count + b1.pack.Count : -1;
                    if (gearLook == 0)
                    {   // the host lays a piece of its own where nothing else lies, and seat 1 stands right on it (next to a piece of
                        // its own, E would take that one first, as it should: the spilled pieces may lie close together)
                        var spots = field.Spots.ToList();
                        Vector2? pick = null;
                        for (float x = LevelDirector.PlayerMinX + 1.5f; x < LevelDirector.ExitX - 1.5f && pick == null; x += .5f)
                            foreach (float d in new[] { DepthBody.Stretch(.3f), DepthBody.Stretch(.7f) })
                                if (!spots.Any(o => Mathf.Abs(o.at.x - x) < 1.6f && Mathf.Abs(o.at.y - d) < 1.2f)) { pick = new Vector2(x, d); break; }
                        if (pick == null) { Fail("no clear spot on the floor for the host's test piece"); return; }
                        var lay = new GearOwned(DesignData.Current.Item("filler.1.head"), "检查");
                        field.Lay(new List<GearOwned> { lay }, pick.Value.x, pick.Value.y, 0);
                        gearTestPiece = lay;
                        Gather();
                        var hp = field.Where(lay) ?? pick.Value;
                        LanWorld.ForSeat(0).Teleport(LevelDirector.MidX, DepthBody.Stretch(.2f), 1f);
                        foreach (int other in seats) if (other > 1) LanWorld.ForSeat(other).Teleport(LevelDirector.MidX + 2f, DepthBody.Stretch(.2f), 1f);
                        LanWorld.ForSeat(1).Teleport(hp.x, hp.y, 1f);
                        gearHostHad = hostHas; gearOneHad = oneCarries;
                        gearPressAt = now; gearLook = 1;
                        return;
                    }
                    if (now - gearPressAt < .6f) return;
                    if (gearLook == 1) { LanSession.Broadcast("qa/gear-e", "look"); gearPressAt = now; gearLook = 2; return; }
                    if (now - gearPressAt < 2.5f) return;
                    if (hostHas != gearHostHad + 1 || oneCarries != gearOneHad || field.Where(gearTestPiece) == null) { Fail($"seat 1 took the host's piece with E (host pieces {gearHostHad} → {hostHas}, seat 1 carries {gearOneHad} → {oneCarries})"); return; }
                    Debug.Log("[LanTest] gear: seat 1 pressed E at the host's piece on the floor and it stayed there");
                    gearLooked = true; gearPressAt = 0f;
                    return;
                }
                if (!opened && now - gearPressAt > 1.6f)
                {
                    if (gearTried == 0)
                    {
                        if (field.CratesLeft != gearOwnShut) { Fail("a crate opened to a hero walking up"); return; }
                        Debug.Log($"[LanTest] gear: every hero stood on its own crate for 1.6 s and {field.CratesLeft} stayed shut");
                    }
                    else Debug.Log($"[LanTest] gear: after press {gearTried}, closed by seat {string.Join(",", seats.Select(x => field.CratesOf(x)))}");
                    gearTried++; gearPressAt = now;
                    if (field.CratesOf(0) > 0) LanWorld.ForSeat(0).autoMeleePress = true;
                    LanSession.Broadcast("qa/gear-f", "");
                }
                foreach (int seat in seats)
                {
                    var at = field.NextOf(seat);
                    if (at == null) continue;
                    left = true;
                    var hero = LanWorld.ForSeat(seat);
                    // what lies in a side door's reach is taken from the step before it (the door would lead the hero off alone)
                    // at a crate once and left alone there: a hero set down every frame could not swing
                    if (field.CratesOf(seat) > 0 && hero && Mathf.Abs(hero.X - at.Value.x) < 1.1f && Mathf.Abs(hero.Depth - at.Value.y) < .5f) continue;
                    if (hero && hero.IsAlive) hero.Teleport(Mathf.Clamp(at.Value.x, LevelDirector.PlayerMinX + 1.1f, LevelDirector.ExitX - 1.1f), at.Value.y, 1f);
                }
                if (left && opened && now - gearPressAt > 1.2f)
                {   // every machine presses E, its own hero at its own piece
                    gearPressAt = now;
                    LanSession.Broadcast("qa/gear-e", "");
                    StartCoroutine(GearPressE(false));
                }
                if (left) { if (now - gearStageAt > 40f) Fail($"the heroes could not open and take all of their own gear (closed: {string.Join(",", seats.Select(x => field.CratesOf(x)))}, lying: {string.Join(",", seats.Select(x => field.PiecesOf(x)))} by seat)"); return; }
                if (seats.Any(x => LanProgress.GearForSeat(x) == null)) { Fail("a seat has no bag in the maze run"); return; }
                if (seats.Any(x => LanProgress.GearForSeat(x).worn.Count == 0))
                {   // a white crate holds only 经费 (and sometimes nothing to wear): the next room
                    Debug.Log($"[LanTest] gear: opened; not every seat got a piece to wear in {s.MazeCell}, on to the next room");
                    gearStage = 0; gearStageAt = now;
                    return;
                }
                foreach (int seat in seats)
                {
                    var bag = LanProgress.GearForSeat(seat);
                    Debug.Log($"[LanTest] gear: seat {seat} wears {bag.worn.Count} and carries {bag.pack.Count}: " +
                              string.Join(" ", bag.worn.Select(p => p.id)));
                }
                LanSession.Broadcast("qa/gear-go", "");
                gearStage = 4; gearStageAt = now;
            }
            else if (gearStage == 4)
            {
                if (proofs.Count < count - 1) { if (now - gearStageAt > 20f) Fail("not every guest took a piece off through the host"); return; }
                foreach (int seat in seats) if (seat != 0)
                {
                    var bag = LanProgress.GearForSeat(seat);
                    Debug.Log($"[LanTest] gear: on the host seat {seat} now wears {bag.worn.Count} and carries {bag.pack.Count}");
                }
                foreach (int seat in seats) LanProgress.GearForSeat(seat).RoomBoost = Boost;
                LanProgress.GearChanged();
                LanSession.Broadcast("qa/boost-go", "");
                gearStage = 7; gearStageAt = now;
            }
            else if (gearStage == 7)
            {
                if (boostAcks.Count < count - 1) { if (now - gearStageAt > 20f) Fail("not every guest's study board counted the room boost"); return; }
                foreach (int seat in seats) LanProgress.GearForSeat(seat).RoomBoost = default;
                LanProgress.GearChanged();
                // 祝圣: a 传奇 on every seat, blessed where the bag is kept; only the bag's version moves here, so the guests
                // see 圣堂 only if the blessing itself sends the bag out (PlayerController.GearBlessed)
                var item = DesignData.Current.Item(HolyItem);
                foreach (int seat in seats)
                {
                    var bag = LanProgress.GearForSeat(seat);
                    bag.worn.RemoveAll(x => x.slot == item.slot);
                    bag.given.Remove(GearHoly.Used);
                    if (!bag.Add(item, LanWorld.ForSeat(seat).Def.id, "测试")) { Fail($"seat {seat} could not wear {HolyItem}"); return; }
                    GearHoly.After(bag, "trolley", "branch");
                }
                GearBag.Version++;
                LanSession.Broadcast("qa/holy-go", "");
                gearStage = 9; gearStageAt = now;
            }
            else if (gearStage == 9)
            {
                if (holyAcks.Count < count - 1) { if (now - gearStageAt > 20f) Fail("not every guest saw its 传奇 turn 圣堂"); return; }
                foreach (int seat in seats)
                {
                    var piece = LanProgress.GearForSeat(seat).worn.Find(x => x.id == HolyItem);
                    if (piece?.q != "holy") { Fail($"seat {seat}'s {HolyItem} is {piece?.q ?? "gone"} on the host"); return; }
                }
                Debug.Log($"[LanTest] gear: every seat's {HolyItem} is 圣堂 on the host and on its own machine");
                gearStage = 8;
            }
            else if (gearStage == 8)
            {
                if (now >= nextAdvance)
                {
                    nextAdvance = now + .4f;
                    LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                }
                if (finishAcks.Count == count - 1) Pass();
            }
        }

        /// A hero set down in a door to an open room walked off alone (分头行动): back through the door it came by.
        bool BringBack(List<int> seats, CampaignState s)
        {
            bool any = false;
            foreach (int seat in seats)
            {
                if (!LanWorld.Away(seat)) continue;
                string cell = LanWorld.Current.CellOfSeat(seat);
                var door = s.MazeDoors(cell).Find(d => d.to == s.MazeCell);
                var hero = LanWorld.ForSeat(seat);
                if (door.to == null || !hero || SkyLift.Holding(hero)) { any = true; continue; }
                var spot = LevelDirector.MazeDoorSpot(door.side);
                hero.Teleport(spot.x, spot.y, 1f);
                Debug.Log($"[LanTest] gear: seat {seat} had walked into {cell} alone; back to {s.MazeCell}");
                any = true;
            }
            return any;
        }

        void GearGuest(float now, CampaignState s)
        {
            if (boostGo && !boostDone) { BoostGuest(now); return; }
            if (holyGo && !holyDone) { HolyGuest(now); return; }
            if (!gearGo || sentProof || !s.UsesMaze) return;
            var bag = LanProgress.LocalGear;
            if (bag == null) return;
            if (swapStage < 3 && !SwapThereAndBack(now, bag)) return;
            if (!gearAsked)
            {   // the snapshot brought this seat's bag: take the first worn piece off
                if (bag.worn.Count == 0) return;
                gearWornBefore = bag.worn.Count;
                gearOff = bag.worn[0].id;
                if (!LanProgress.TryLocalGear(LanProgress.GearAction.TakeOff, 0)) { Fail("the take-off request was not sent"); return; }
                gearAsked = true; gearStageAt = now;
                return;
            }
            if (bag.worn.Count != gearWornBefore - 1 || !bag.pack.Exists(p => p.id == gearOff))
            {
                if (now - gearStageAt > 10f) Fail($"the host did not take {gearOff} off (worn {bag.worn.Count}, was {gearWornBefore})");
                return;
            }
            string seen = $"own bag arrived; {swapSeen}; took {gearOff} off through the host, now worn {bag.worn.Count}, carried {bag.pack.Count}";
            Debug.Log("[LanTest] gear: " + seen);
            LanSession.SendHost("qa/gear", seen);
            sentProof = true;
            LanSession.SendHost("qa/proof", "");
        }

        /// The room is cleared, so the other outfit may go on: swap to B (the wear pieces move to the spare row) and back to A
        /// (they come back), each through the host. True once both swaps arrived in the snapshot.
        bool SwapThereAndBack(float now, GearBag bag)
        {
            int Wear(List<GearPiece> l) => l.FindAll(p => GearMath.IsWear(p.slot)).Count;
            if (swapStage == 0)
            {
                if (Wear(bag.worn) == 0) return false;
                swapActive = bag.active; swapWear = Wear(bag.worn);
                if (!LanProgress.TryLocalGear(LanProgress.GearAction.Swap, 0)) { Fail("the swap request was not sent"); return false; }
                swapStage = 1; gearStageAt = now;
                return false;
            }
            bool there = bag.active != swapActive && Wear(bag.spare) == swapWear && Wear(bag.worn) == 0;
            bool back = bag.active == swapActive && Wear(bag.worn) == swapWear && Wear(bag.spare) == 0;
            if (swapStage == 1)
            {
                if (!there) { if (now - gearStageAt > 10f) Fail($"the host did not swap to the other outfit (active {bag.active}, spare {Wear(bag.spare)}, worn {Wear(bag.worn)}, was wearing {swapWear})"); return false; }
                if (!LanProgress.TryLocalGear(LanProgress.GearAction.Swap, 0)) { Fail("the swap-back request was not sent"); return false; }
                swapStage = 2; gearStageAt = now;
                return false;
            }
            if (!back) { if (now - gearStageAt > 10f) Fail($"the host did not swap back (active {bag.active}, spare {Wear(bag.spare)}, worn {Wear(bag.worn)})"); return false; }
            swapSeen = $"swapped to outfit {(swapActive == 0 ? "B" : "A")} ({swapWear} wear piece(s) went spare) and back through the host";
            swapStage = 3;
            return true;
        }

        // The snapshot carries the boost in the seat's bag; the study board reads the growth with that bag hung on.
        void BoostGuest(float now)
        {
            var bag = LanProgress.LocalGear;
            var growth = LanProgress.LocalGrowth;
            if (bag == null || growth == null || growth.bag != bag || bag.RoomBoost.i != Boost.i || bag.RoomBoost.t != Boost.t || bag.RoomBoost.p != Boost.p)
            {
                if (now - boostAt > 10f) Fail($"the room boost never reached this seat's study board (boost {(bag != null ? bag.RoomBoost.ToString() : "no bag")})");
                return;
            }
            var with = growth.bag.Attrs();
            var gear = growth.bag.Attrs();
            for (int k = 0; k < 3; k++) gear[k] -= Boost[k];
            boostDone = true;
            string seen = $"study board counts the room boost: attributes {with} = gear {gear} + boost {Boost}";
            Debug.Log("[LanTest] gear: " + seen);
            LanSession.SendHost("qa/boost-ok", seen);
        }

        // The snapshot carries the piece's quality; the seat's notice carries the host's line.
        void HolyGuest(float now)
        {
            var piece = LanProgress.LocalGear?.worn.Find(x => x.id == HolyItem);
            string notice = LanWorld.LocalSeatHud?.notice;
            if (piece?.q != "holy" || !PlayerController.ReadSignal(notice, out char signal, out _) || signal != 'h')
            {
                if (now - holyAt > 10f) Fail($"this seat's {HolyItem} is {piece?.q ?? "not worn"}, notice 「{notice}」: 祝圣 never reached this machine");
                return;
            }
            holyDone = true;
            string seen = $"祝圣: its {HolyItem} is {piece.q} in its own bag, and it read 「{notice}」";
            Debug.Log("[LanTest] gear: " + seen);
            LanSession.SendHost("qa/holy-ok", seen);
        }
    }
}
#endif
