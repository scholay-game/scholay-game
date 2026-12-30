#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario fun` (第 7 阶段房间线 7f 趣味房): in the first maze room every machine lays the same 趣味房 in turn
    // (DevFun, the seed's dice), and every guest seat plays it from its own machine, the host judging and paying
    // (联机时每人拿自己的: what a play costs and gives touches that seat's purse alone, a gift is laid for it alone).
    // 钓鱼: the guest casts by E, and pulls by E once the host has its float under; every guest sees that seat's cast used,
    // its catch and the words over it. 斯金纳箱: the guest stands in a booth and hits the pad by K: one go, then one that
    // pays (the host's dev hand on the booth); every guest sees the booth's goes. 三门牌桌: the guest bets by E, the host's
    // dealer turns a blank (every guest sees it, and not the star), the guest changes by E; every guest sees the card
    // kept and the star; a win lays a piece for that seat alone; then that seat may not play again. 孟德尔锻台 (7f-b):
    // the guest puts two pieces of its backpack on the clamps by E (every guest sees that seat's clamps, the others'
    // empty) and crosses them by E at the furnace: 10 经费 from its purse alone, both pieces gone from its backpack, the
    // child laid for it alone. D.B. 柜台: the guest pays twice by E at the vial (its HP alone falls, its tier alone
    // rises; every guest sees the tiers) and signs by E: a piece laid for it alone. 电车难题: seat 1 throws the lever
    // by E (every guest sees it), the trolley runs the branch and every seat gets the five small things (its own 经费
    // and plates); a second trolley left straight on lays the piece for every seat, one each.
    public sealed partial class LanPlaytest
    {
        int funStage, funSeat, funBooth, funPulls, funPaid, funTo, funLaid, funFood, funPack;
        int[] funPurses, funHp;
        readonly string[] funParents = new string[2];
        string funMade;                          // guest: the room it laid for the host's ask
        int funKeySeat = -1;                     // host: the seat whose K is coming in
        Vector2 funKeySpot;
        float funKeyAt;
        bool funKeyNow;                          // guest: its K to send this frame

        void HandleFun(int sender, string kind, string payload)
        {
            HandleChest(sender, kind, payload);   // qa/rooms, qa/rooms-ok and qa/chest-press (E from a guest's machine)
            if (kind == "qa/fun-k" && sender == 0 && int.TryParse(payload, out int seat) && seat == LanSession.LocalSeat)
                funKeyNow = true;
        }

        void FunTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (ordinal == 0) FunHost(now, level, LanProgress.Campaign);
            else FunGuest(now, level);
        }

        // ---------------------------------------------------------------- the host
        static int Purse(int seat)
        {
            var p = LanWorld.ForSeat(seat);
            var run = p ? RunState.For(p) : null;
            return run != null ? run.Currency : -1;
        }

        int[] Purses() => Enumerable.Range(0, count).Select(Purse).ToArray();

        /// Only seat `seat`'s purse changed since `before`, by min..max; fails otherwise.
        bool OnlyPurse(int[] before, int seat, int min, int max, string what)
        {
            var now = Purses();
            for (int k = 0; k < count; k++)
            {
                int d = now[k] - before[k];
                if (k == seat ? d < min || d > max : d != 0)
                {
                    Fail($"fun: {what}: seat {k}'s purse {before[k]} → {now[k]} (seat {seat} played, {min}..{max} wanted for it)");
                    return false;
                }
            }
            Debug.Log($"[LanTest] fun: {what}: seat {seat}'s purse {before[seat]} → {now[seat]}, the others' unchanged");
            return true;
        }

        /// Seat `seat` into its booth and its K from its own machine: one go must follow within 12 s.
        void Key(int seat, Vector2 spot, string what)
        {
            var p = LanWorld.ForSeat(seat);
            if (!p) { Fail($"fun: no hero for seat {seat}"); return; }
            p.Teleport(spot.x, spot.y, 1f);
            funKeySeat = seat; funKeySpot = spot; funKeyAt = Time.realtimeSinceStartup; chestWhat = what;
            LanSession.Broadcast("qa/fun-k", seat.ToString());
            Debug.Log($"[LanTest] fun: seat {seat} presses K at {spot.x:0.0},{spot.y:0.0}: {what}");
        }

        /// A K still coming in (holds the hero in its booth; fails after 12 s).
        bool Keying(float now, FunSkinner sk)
        {
            if (funKeySeat < 0) return false;
            if (sk && sk.PullsOf(funBooth) > funPulls) { funKeySeat = -1; return false; }
            var p = LanWorld.ForSeat(funKeySeat);
            if (p) { p.Body.x = funKeySpot.x; p.Body.depth = funKeySpot.y; }
            if (now - funKeyAt > 12f)
            {
                string hint = sk && p ? sk.Hint(funBooth, new Vector2(p.X, p.Depth)) : null;
                Fail($"fun: seat {funKeySeat} pressed K for '{chestWhat}', but the host saw no go (the hero at " +
                     $"{(p ? $"{p.X:0.00},{p.Depth:0.00} {p.State} alive {p.IsAlive}" : "none")}, the booth's prompt 「{hint}」, " +
                     $"booth state {(sk ? sk.StateOf(funBooth) : -1)})");
            }
            return true;
        }

        void FunHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f) return;   // the ladder still holds the heroes
            if (!s.UsesMaze)
            {   // camp: everyone walks out to the right
                if (!level.Cleared || !LanProgress.CanAdvance) return;
                foreach (var slot in LanSession.Slots)
                {
                    var actor = LanWorld.ForSeat(slot.seat);
                    if (slot.online && actor && actor.IsAlive) LevelDirector.StandAtExit(actor);
                }
                return;
            }
            if (Waiting(now) || Pressing(now) || Keying(now, level.Fun as FunSkinner)) return;
            if (!level.Cleared) { KillAll(); return; }
            int guests = count - 1;
            switch (funStage)
            {
                // ------------------------------------------------ 钓鱼
                case 0:
                {   // small fish for everyone, no 宝物, so that what each gets is known
                    var made = level.DevFun(FunKind.Fish) as FunFishing;
                    if (!made) { Fail($"fun: no fishing in {s.MazeCell}"); return; }
                    for (int k = 0; k < count; k++) { var p = LanWorld.ForSeat(k); if (p) RunState.For(p)?.AddCurrency(60); }
                    FunFishing.DevNext.Clear();
                    for (int k = 0; k < count * 2; k++) FunFishing.DevNext.Enqueue(new FunFishing.Forced { track = "small.a" });
                    Debug.Log($"[LanTest] fun: 钓鱼 in {s.MazeCell} ({FunRooms.Name(FunKind.Fish, made.Chapter)}), the pool at {made.EdgeSpot.x:0.0},{made.EdgeSpot.y:0.0}");
                    Ask("make", "fish");
                    funStage = 60; funSeat = 1;
                    return;
                }
                case 60: Ask("angler", "1"); funStage = 61; return;
                case 61:
                {   // everyone casts by E, one after the other, and goes on fishing by K on its own machine
                    var f = (FunFishing)level.Fun;
                    int seat = funSeat;
                    if (seat == 1 && funPurses == null) funPurses = Purses();
                    if (seat <= guests) { Press(seat, f.EdgeSpot, "a cast", () => f.StanceOf(seat) != FunFishing.Stance.Off); funSeat++; return; }
                    var me = LanWorld.ForSeat(0);
                    me.Teleport(f.EdgeSpot.x, f.EdgeSpot.y, 1f);
                    OwnAngler(1);
                    if (!RoomProp.Interact(me)) { Fail("fun: the host's own E did not cast"); return; }
                    funStage = 62;
                    return;
                }
                case 62:
                {   // all at once at the water, each at a stand of its own; two casts each, a fish each time
                    var f = (FunFishing)level.Fun;
                    for (int k = 0; k < count; k++) if (f.StanceOf(k) == FunFishing.Stance.Off) { Fail($"fun: seat {k} no longer fishes (cast {f.casts[k]}, last {(FunFishing.Word)f.last[k]})"); return; }
                    for (int k = 0; k < count; k++) if (f.casts[k] < 2 || f.StanceOf(k) != FunFishing.Stance.Ready) return;
                    var xs = Enumerable.Range(0, count).Select(k => LanWorld.ForSeat(k).X).OrderBy(x => x).ToArray();
                    for (int k = 1; k < count; k++) if (xs[k] - xs[k - 1] < .7f) { Fail($"fun: they stand too close: {string.Join(" ", xs.Select(x => x.ToString("0.0")))}"); return; }
                    var now2 = Purses();
                    for (int k = 0; k < count; k++)
                    {
                        if (now2[k] - funPurses[k] != -FunFishing.Price * 2) { Fail($"fun: two casts took {funPurses[k] - now2[k]} from seat {k}"); return; }
                        if (!f.lying.Any(c => c.seat == k)) { Fail($"fun: seat {k} landed nothing in two casts of small fish"); return; }
                    }
                    Debug.Log($"[LanTest] fun: {count} fished at once at {string.Join(" ", xs.Select(x => x.ToString("0.0")))}, {f.lying.Count} of {count * 2} landed, nothing paid for them yet");
                    Ask("lying", Lying(f));
                    funStage = 63;
                    return;
                }
                case 63: OwnAngler(-1); Ask("leave", ""); funStage = 64; return;
                case 64:
                {
                    var f = (FunFishing)level.Fun;
                    for (int k = 0; k < count; k++) if (f.StanceOf(k) != FunFishing.Stance.Off) return;
                    funStage = 65;
                    return;
                }
                case 65:
                {   // another hero on a catch: it stays
                    var f = (FunFishing)level.Fun;
                    for (int k = 0; k < count; k++) LanWorld.ForSeat(k).Teleport(f.EdgeSpot.x + k, f.EdgeSpot.y, 1f);
                    if (f.lying.Count == 0) { Ask("lying", ""); funStage = 600; return; }
                    var c = f.lying[0];
                    funPurses = Purses(); funBooth = c.id; funPaid = c.funds; funTo = c.seat;
                    LanWorld.ForSeat((c.seat + 1) % count).Teleport(c.x, c.depth, 1f);
                    funKeyAt = now; funStage = 66;
                    return;
                }
                case 66:
                {
                    if (now - funKeyAt < .6f) return;
                    var f = (FunFishing)level.Fun;
                    var c = f.lying.FirstOrDefault(x => x.id == funBooth);
                    if (c == null || Purses().Where((v, k) => v != funPurses[k]).Any()) { Fail($"fun: seat {(funTo + 1) % count} took seat {funTo}'s fish"); return; }
                    LanWorld.ForSeat(funTo).Teleport(c.x, c.depth, 1f);
                    funKeyAt = now; funStage = 67;
                    return;
                }
                case 67:
                {   // its own angler: it is paid, for that seat alone
                    var f = (FunFishing)level.Fun;
                    if (f.lying.Any(x => x.id == funBooth)) { if (now - funKeyAt > 4f) Fail($"fun: seat {funTo} stands on its fish and does not get it"); return; }
                    if (!OnlyPurse(funPurses, funTo, funPaid, funPaid, $"seat {funTo}'s fish")) return;
                    funStage = 65;
                    return;
                }
                case 600:
                {   // a 鱼王 for each seat, each another one: every machine draws it as itself
                    var f = (FunFishing)level.Fun;
                    for (int k = 0; k < count; k++)
                    {
                        LanWorld.ForSeat(k).Teleport(f.EdgeSpot.x + k, f.EdgeSpot.y, 1f);
                        int t = System.Array.FindIndex(FunFishing.Tracks, x => x.id == FunKings[k]);
                        f.lying.Add(new FishCatch.Lying { id = 9000 + k, seat = k, kind = (int)FishTier.King, funds = 150, track = t, x = f.EdgeSpot.x - 3f + k * 2f, depth = f.EdgeSpot.y - 2f, fromX = f.EdgeSpot.x, overX = f.EdgeSpot.x, overY = DepthBody.ScreenY(f.EdgeSpot.y) });
                    }
                    Ask("kings", Kings(f, false));
                    funSeat = 0; funStage = 601;
                    return;
                }
                case 601:
                {
                    var f = (FunFishing)level.Fun;
                    if (funSeat >= count) { Ask("lying", ""); funStage = 68; return; }
                    funPurses = Purses(); funLaid = level.FunLaidCount;
                    var c = f.lying.First(x => x.id == 9000 + funSeat);
                    LanWorld.ForSeat(funSeat).Teleport(c.x, c.depth, 1f);
                    funKeyAt = now; funStage = 602;
                    return;
                }
                case 602:
                {   // its own prize, for that seat alone
                    var f = (FunFishing)level.Fun;
                    if (f.lying.Any(x => x.id == 9000 + funSeat)) { if (now - funKeyAt > 4f) Fail($"fun: seat {funSeat} stands on its 鱼王 and does not get it"); return; }
                    if (!OnlyPurse(funPurses, funSeat, 150, 150, $"seat {funSeat}'s 鱼王")) return;
                    var king = FunFishing.Tracks.First(x => x.id == FunKings[funSeat]);
                    int want = string.IsNullOrEmpty(king.piece) ? king.prizes.Length : 1;
                    if (level.FunLaidCount - funLaid != want || level.FunLaidSeat != funSeat) { Fail($"fun: seat {funSeat}'s {king.name}: {level.FunLaidCount - funLaid} pieces laid (want {want}), the last for seat {level.FunLaidSeat}"); return; }
                    Debug.Log($"[LanTest] fun: seat {funSeat} took {king.name}: 150 经费 and {want} pieces, for it alone");
                    LanWorld.ForSeat(funSeat).Teleport(f.EdgeSpot.x + funSeat, f.EdgeSpot.y, 1f);
                    funSeat++; funStage = 601;
                    return;
                }
                case 68:
                {   // walks away with the line out: the cast is gone, the others untouched
                    var f = (FunFishing)level.Fun;
                    funPurses = Purses();
                    Press(1, f.EdgeSpot, "a cast to leave", () => f.StanceOf(1) == FunFishing.Stance.Out);
                    funStage = 69;
                    return;
                }
                case 69: Ask("leave", ""); funStage = 70; return;
                case 70:
                {
                    var f = (FunFishing)level.Fun;
                    if (f.StanceOf(1) != FunFishing.Stance.Off) return;
                    if (!OnlyPurse(funPurses, 1, -FunFishing.Price, -FunFishing.Price, "seat 1's cast it left")) return;
                    funStage = 4;
                    return;
                }
                // ------------------------------------------------ 斯金纳箱
                case 4:
                {   // junk only, and a junk payout big enough to see in the purse
                    FunSkinner.GoodChance = 0f; FunSkinner.JunkPiece = 0f; FunSkinner.JunkFundsMin = FunSkinner.JunkFundsMax = 5;
                    var made = level.DevFun(FunKind.Skinner) as FunSkinner;
                    if (!made) { Fail($"fun: no booths in {s.MazeCell}"); return; }
                    string plans = string.Join(",", Enumerable.Range(0, made.Count).Select(i => (int)made.PlanOf(i)));
                    Debug.Log($"[LanTest] fun: 斯金纳箱, {made.Count} booths ({string.Join(", ", Enumerable.Range(0, made.Count).Select(i => FunSkinner.PlanName(made.PlanOf(i))))})");
                    Ask("make", $"skinner|{made.Count}|{plans}");
                    funStage = 5; funSeat = 1;
                    return;
                }
                case 5:
                {   // a guest in its own booth: K
                    if (funSeat > guests) { funStage = 8; return; }
                    var sk = (FunSkinner)level.Fun;
                    funBooth = (funSeat - 1) % sk.Count;
                    funPulls = sk.PullsOf(funBooth);
                    funPurses = Purses();
                    Key(funSeat, sk.InsideSpot(funBooth), $"a go at booth {funBooth} ({FunSkinner.PlanName(sk.PlanOf(funBooth))})");
                    funStage = 6;
                    return;
                }
                case 6:
                {   // one go, 1 经费 from that seat alone (and its payout, if the booth's plan paid it); K again, a paying go
                    var sk = (FunSkinner)level.Fun;
                    if (sk.StateOf(funBooth) != FunSkinner.Ready) return;
                    if (sk.PullsOf(funBooth) != funPulls + 1) { Fail($"fun: seat {funSeat}'s K made {sk.PullsOf(funBooth) - funPulls} goes"); return; }
                    if (!OnlyPurse(funPurses, funSeat, -FunSkinner.Cost, FunSkinner.JunkFundsMax - FunSkinner.Cost, $"seat {funSeat}'s go")) return;
                    funPurses = Purses(); funPulls = sk.PullsOf(funBooth); funPaid = sk.PaidOf(funBooth);
                    sk.DevPay(funBooth);
                    Key(funSeat, sk.InsideSpot(funBooth), $"a paying go at booth {funBooth}");
                    funStage = 7;
                    return;
                }
                case 7:
                {
                    var sk = (FunSkinner)level.Fun;
                    if (sk.StateOf(funBooth) != FunSkinner.Ready) return;
                    if (sk.PaidOf(funBooth) != funPaid + 1) { Fail($"fun: seat {funSeat}'s paying go paid {sk.PaidOf(funBooth) - funPaid}"); return; }
                    if (!OnlyPurse(funPurses, funSeat, FunSkinner.JunkFundsMax - FunSkinner.Cost, FunSkinner.JunkFundsMax - FunSkinner.Cost, $"seat {funSeat}'s payout")) return;
                    Ask("booth", $"{funBooth}|{sk.PullsOf(funBooth)}");
                    funSeat++; funStage = 5;
                    return;
                }
                // ------------------------------------------------ 三门牌桌
                case 8:
                {
                    FunTable.LeftSeconds = 60f; FunTable.ShowSeconds = 4f;
                    var made = level.DevFun(FunKind.Table) as FunTable;
                    if (!made) { Fail($"fun: no table in {s.MazeCell}"); return; }
                    Ask("make", "table");
                    funStage = 9; funSeat = 1;
                    return;
                }
                case 9:
                {   // a guest bets on the first card
                    if (funSeat > guests) { funStage = 20; return; }
                    var t = (FunTable)level.Fun;
                    if (t.State != FunTable.Open) return;
                    int seat = funSeat;
                    funPurses = Purses();
                    Press(seat, t.CardSpot(0), "a bet", () => t.State == FunTable.Choosing && t.Player == seat);
                    funStage = 10;
                    return;
                }
                case 10:
                {   // 10 经费 from that seat alone; the dealer turned a blank that is not the card held
                    var t = (FunTable)level.Fun;
                    if (!OnlyPurse(funPurses, funSeat, -FunTable.Bet, -FunTable.Bet, $"seat {funSeat}'s bet")) return;
                    if (t.Pick != 0 || t.Turned == t.Pick || t.Turned == t.DevStar || t.Turned < 0)
                    { Fail($"fun: seat {funSeat} holds {t.Pick}, the dealer turned {t.Turned}, the star {t.DevStar}"); return; }
                    funTo = 3 - t.Pick - t.Turned;
                    Ask("turned", $"{funSeat}|{t.Pick}|{t.Turned}");
                    funStage = 11;
                    return;
                }
                case 11:
                {   // the guest changes to the other card
                    var t = (FunTable)level.Fun;
                    int to = funTo;
                    funLaid = level.FunLaidCount;
                    Press(funSeat, t.CardSpot(to), "a change", () => t.State == FunTable.Shown && t.Final == to);
                    funStage = 12;
                    return;
                }
                case 12:
                {   // changing wins exactly when the first card was blank; a win lays something for that seat alone
                    var t = (FunTable)level.Fun;
                    if (t.State != FunTable.Shown) { Fail($"fun: seat {funSeat}'s round closed before it was judged (state {t.State})"); return; }
                    bool won = t.Final == t.Star;
                    if (won != (t.Pick != t.Star)) { Fail($"fun: changed from {t.Pick} to {t.Final}, the star under {t.Star}, won {won}"); return; }
                    int laid = level.FunLaidCount - funLaid;
                    if (won ? laid != 1 || level.FunLaidSeat != funSeat : laid != 0)
                    { Fail($"fun: seat {funSeat} {(won ? "won" : "lost")}: {laid} gifts laid, the last for seat {level.FunLaidSeat}"); return; }
                    Debug.Log($"[LanTest] fun: seat {funSeat} changed to card {t.Final}, the star under {t.Star}: {(won ? "won, a piece laid for it alone" : "lost, nothing laid")}");
                    Ask("shown", $"{funSeat}|{t.Final}|{t.Star}");
                    funStage = 13;
                    return;
                }
                case 13:
                {   // the table open again: that seat had its round
                    var t = (FunTable)level.Fun;
                    if (t.State != FunTable.Open) return;
                    var p = LanWorld.ForSeat(funSeat);
                    string again = t.Hint(0, p);
                    if (again != null) { Fail($"fun: after its round seat {funSeat} is still offered 「{again}」"); return; }
                    Debug.Log($"[LanTest] fun: seat {funSeat} may not play again (no prompt)");
                    funSeat++; funStage = 9;
                    return;
                }
                // ------------------------------------------------ 孟德尔锻台
                case 20:
                {   // two pieces in every guest seat's backpack that fit the clamps (two slots, two attributes)
                    var made = level.DevFun(FunKind.Mendel) as FunMendel;
                    if (!made) { Fail($"fun: no bench in {s.MazeCell}"); return; }
                    for (int seat = 1; seat <= guests; seat++)
                    {
                        var bag = LanProgress.GearForSeat(seat);
                        var hero = LanWorld.ForSeat(seat);
                        if (bag == null || !hero) { Fail($"fun: seat {seat} has no bag or hero"); return; }
                        bool Mine(GearItem it) => FunMendel.Fits(it) && it.type == "set" && it.general && (string.IsNullOrEmpty(it.hero) || it.hero == hero.Def.id) && !bag.IsWorn(it.id);
                        var a = DesignData.Current.gear.items.FirstOrDefault(Mine);
                        var b = a == null ? null : DesignData.Current.gear.items.FirstOrDefault(it => Mine(it) && it.slot != a.slot && it.attr != a.attr);
                        if (b == null) { Fail($"fun: no two pieces to cross for seat {seat}"); return; }
                        bag.pack.Clear();
                        bag.pack.Add(new GearPiece { id = a.id, q = "elite", slot = a.slot, from = "联机测试" });
                        bag.pack.Add(new GearPiece { id = b.id, q = "elite", slot = b.slot, from = "联机测试" });
                        RunState.For(hero)?.AddCurrency(30);
                    }
                    GearBag.Version++;
                    LanProgress.GearChanged();
                    Ask("make", "mendel");
                    funStage = 21; funSeat = 1;
                    return;
                }
                case 21:
                {   // a guest puts the first piece on the left clamp
                    if (funSeat > guests) { funStage = 30; return; }
                    var m = (FunMendel)level.Fun;
                    int seat = funSeat;
                    Press(seat, m.Spot(1), "the left clamp", () => m.OnClamp(seat, 0) != null);
                    funStage = 22;
                    return;
                }
                case 22:
                {   // then the other piece on the right clamp
                    var m = (FunMendel)level.Fun;
                    int seat = funSeat;
                    Press(seat, m.Spot(2), "the right clamp", () => m.OnClamp(seat, 1) != null);
                    funStage = 23;
                    return;
                }
                case 23:
                {   // its two pieces on its clamps, nobody else's
                    var m = (FunMendel)level.Fun;
                    var bag = LanProgress.GearForSeat(funSeat);
                    funParents[0] = m.OnClamp(funSeat, 0); funParents[1] = m.OnClamp(funSeat, 1);
                    if (funParents[0] != bag.pack[0].id || funParents[1] != bag.pack[1].id) { Fail($"fun: seat {funSeat}'s clamps hold {funParents[0]} and {funParents[1]}"); return; }
                    for (int k = 0; k < count; k++)
                        if (k != funSeat && (m.OnClamp(k, 0) != null || m.OnClamp(k, 1) != null)) { Fail($"fun: seat {k}'s clamps filled by seat {funSeat}'s E"); return; }
                    Ask("clamps", $"{funSeat}|{funParents[0]}|{funParents[1]}");
                    funStage = 24;
                    return;
                }
                case 24:
                {   // E at the furnace
                    var m = (FunMendel)level.Fun;
                    int seat = funSeat, crossed = m.Crossed;
                    funPurses = Purses(); funLaid = level.FunLaidCount; funPack = LanProgress.GearForSeat(seat).pack.Count;
                    Press(seat, m.Spot(0), "the furnace", () => m.Crossed > crossed);
                    funStage = 25;
                    return;
                }
                case 25:
                {   // 10 经费 from that seat alone, both parents gone from its backpack, the child laid for it alone
                    var m = (FunMendel)level.Fun;
                    var bag = LanProgress.GearForSeat(funSeat);
                    if (!OnlyPurse(funPurses, funSeat, -FunMendel.Cost, -FunMendel.Cost, $"seat {funSeat}'s cross")) return;
                    if (bag.pack.Count != funPack - 2 || bag.pack.Any(x => x.id == funParents[0] || x.id == funParents[1]))
                    { Fail($"fun: seat {funSeat}'s backpack after the cross: {string.Join(", ", bag.pack.Select(x => x.id))}"); return; }
                    if (level.FunLaidCount != funLaid + 1 || level.FunLaidSeat != funSeat) { Fail($"fun: seat {funSeat}'s child laid {level.FunLaidCount - funLaid} times, the last for seat {level.FunLaidSeat}"); return; }
                    Debug.Log($"[LanTest] fun: seat {funSeat} crossed {funParents[0]} × {funParents[1]}: 10 经费 from it alone, the child laid for it alone");
                    Ask("crossed", $"{funSeat}|{m.Crossed}");
                    funSeat++; funStage = 21;
                    return;
                }
                // ------------------------------------------------ D.B. 柜台
                case 30:
                {
                    var made = level.DevFun(FunKind.Counter) as FunCounter;
                    if (!made) { Fail($"fun: no counter in {s.MazeCell}"); return; }
                    for (int k = 0; k < count; k++) { var p = LanWorld.ForSeat(k); if (p) p.CarryHealth(p.maxHp); }
                    Ask("make", "db");
                    funStage = 31; funSeat = 1;
                    return;
                }
                case 31:
                {   // a guest pays at the vial
                    if (funSeat > guests) { funStage = 40; return; }
                    var c = (FunCounter)level.Fun;
                    int seat = funSeat;
                    funHp = Enumerable.Range(0, count).Select(k => LanWorld.ForSeat(k) ? LanWorld.ForSeat(k).Hp : -1).ToArray();
                    Press(seat, c.PaySpot, "a payment", () => c.TierOf(seat) == 1);
                    funStage = 32;
                    return;
                }
                case 32:
                {   // its HP alone fell; it pays again
                    var c = (FunCounter)level.Fun;
                    int seat = funSeat;
                    for (int k = 0; k < count; k++)
                    {
                        var p = LanWorld.ForSeat(k);
                        int hp = p ? p.Hp : -1;
                        if (k == seat ? hp >= funHp[k] : hp < funHp[k]) { Fail($"fun: seat {seat} paid at the counter: seat {k}'s HP {funHp[k]} → {hp}"); return; }
                        if (k != seat && c.TierOf(k) != (k >= 1 && k < seat ? 2 : 0)) { Fail($"fun: seat {seat} paid: seat {k}'s tier is {c.TierOf(k)}"); return; }
                    }
                    Debug.Log($"[LanTest] fun: seat {seat} paid HP {funHp[seat]} → {LanWorld.ForSeat(seat).Hp}, the others' HP not taken, their tiers unchanged");
                    Press(seat, c.PaySpot, "a second payment", () => c.TierOf(seat) == 2);
                    funStage = 33;
                    return;
                }
                case 33:
                    Ask("tier", $"{funSeat}|2");
                    funStage = 34;
                    return;
                case 34:
                {   // it signs: a piece laid for it alone
                    var c = (FunCounter)level.Fun;
                    int seat = funSeat;
                    funLaid = level.FunLaidCount;
                    Press(seat, c.SignSpot, "signing", () => (c.Took & (1 << seat)) != 0);
                    funStage = 35;
                    return;
                }
                case 35:
                {
                    if (level.FunLaidCount != funLaid + 1 || level.FunLaidSeat != funSeat) { Fail($"fun: seat {funSeat} signed: {level.FunLaidCount - funLaid} laid, the last for seat {level.FunLaidSeat}"); return; }
                    Debug.Log($"[LanTest] fun: seat {funSeat} signed at tier 2: a piece laid for it alone");
                    Ask("signed", funSeat.ToString());
                    funSeat++; funStage = 31;
                    return;
                }
                // ------------------------------------------------ 电车难题
                case 40:
                {
                    var made = level.DevFun(FunKind.Trolley) as FunTrolley;
                    if (!made) { Fail($"fun: no trolley in {s.MazeCell}"); return; }
                    Ask("make", "trolley");
                    funStage = 41;
                    return;
                }
                case 41:
                {   // seat 1 throws the lever from its machine
                    var t = (FunTrolley)level.Fun;
                    Press(1, t.LeverSpot, "the lever", () => t.Lever == FunTrolley.Branch);
                    funStage = 42;
                    return;
                }
                case 42:
                    Ask("lever", $"{FunTrolley.Branch}");
                    funStage = 43;
                    return;
                case 43:
                {   // it leaves now, and is past everything at once (the heroes off the tracks, clear of the plates)
                    var t = (FunTrolley)level.Fun;
                    for (int k = 0; k < count; k++) { var p = LanWorld.ForSeat(k); if (p) p.Teleport(LevelDirector.MidX + 8f + 1.5f * k, DepthBody.MaxDepth - .8f, 1f); }
                    funPurses = Purses(); funFood = level.GearFloorNow().FoodLeft;
                    t.DevLeave();
                    funStage = 44;
                    return;
                }
                case 44:
                {   // on the branch: every seat its own five small things (经费 into each purse, plates for each)
                    var t = (FunTrolley)level.Fun;
                    if (t.Phase == FunTrolley.Running && !t.Given) { t.DevPast(); return; }
                    if (!t.Given) return;
                    int funds = FunTrolley.CoinPiles * FunTrolley.Funds, food = level.GearFloorNow().FoodLeft - funFood;
                    var now2 = Purses();
                    for (int k = 0; k < count; k++)
                        if (now2[k] - funPurses[k] != funds) { Fail($"fun: the branch run: seat {k}'s purse {funPurses[k]} → {now2[k]} (+{funds} wanted for every seat)"); return; }
                    if (t.Route != FunTrolley.Branch || food != FunTrolley.Plates * count) { Fail($"fun: the branch run: route {t.Route}, {food} plates (want {FunTrolley.Plates * count})"); return; }
                    Debug.Log($"[LanTest] fun: the trolley ran the branch: +{funds} 经费 for each of {count} seats, {food} plates, crushed {t.Crushed}");
                    Ask("trolley", $"{FunTrolley.Branch}|{t.Crushed}");
                    funStage = 45;
                    return;
                }
                case 45:
                {   // a second trolley, left straight on
                    var made = level.DevFun(FunKind.Trolley) as FunTrolley;
                    if (!made) { Fail("fun: no second trolley"); return; }
                    funLaid = level.FunLaidCount;
                    Ask("make", "trolley|again");
                    funStage = 46;
                    return;
                }
                case 46:
                    ((FunTrolley)level.Fun).DevLeave();
                    funStage = 47;
                    return;
                case 47:
                {   // straight on: the piece for every seat, one each
                    var t = (FunTrolley)level.Fun;
                    if (t.Phase == FunTrolley.Running && !t.Given) { t.DevPast(); return; }
                    if (!t.Given) return;
                    if (t.Route != FunTrolley.Straight || level.FunLaidCount - funLaid != count) { Fail($"fun: the straight run: route {t.Route}, {level.FunLaidCount - funLaid} pieces laid (want {count})"); return; }
                    Debug.Log($"[LanTest] fun: the trolley ran straight on: one piece laid for each of {count} seats, crushed {t.Crushed}");
                    Ask("trolley", $"{FunTrolley.Straight}|{t.Crushed}");
                    funStage = 50;
                    return;
                }
                case 50:
                    Ask("done", "");
                    funStage = 51;
                    return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        static string Lying(FunFishing f) => string.Join(";", f.lying.Select(c => $"{c.id}:{c.seat}:{c.kind}:{c.x:0.00}:{c.depth:0.00}"));

        static readonly string[] FunKings = { "king.2", "king.5", "king.1", "king.7" };
        /// The kings on the floor by the picture each is to have, or (`drawn`) by the one it has on this machine.
        static string Kings(FunFishing f, bool drawn) => string.Join(";", f.lying.Where(c => c.kind == (int)FishTier.King).Select(c =>
        {
            string art = FunFishing.Tracks[c.track].art + "-flop";
            var body = drawn && f.Field ? f.Field.transform.Find("Catch " + c.id)?.GetComponentInChildren<SpriteRenderer>() : null;
            return $"{c.id}:{(!drawn ? art : body && body.sprite && body.sprite.name.StartsWith("fxlib-fish-" + art) ? art : body && body.sprite ? body.sprite.name : "none")}";
        }));

        /// An angler by rule at this machine's own seat: `again` more casts after the first; -1 takes it away and lets go.
        FishAuto ownAngler;
        void OwnAngler(int again)
        {
            if (ownAngler) { Destroy(ownAngler); ownAngler = null; }
            if (again < 0) { (FunPlay.Current as FunFishing)?.Tell(FunFishing.Word.Leave); return; }
            ownAngler = gameObject.AddComponent<FishAuto>();
            ownAngler.again = again; ownAngler.sharp = .4f;
        }

        // ---------------------------------------------------------------- a guest
        void FunGuest(float now, LevelDirector level)
        {
            if (chestPressUntil > 0f)
            {   // E held for half a second: the first frame sends the press
                bool down = now >= chestPressFrom && now < chestPressUntil;
                if (down && !chestPressing)
                {
                    LanWorld.TryShownSeat(LanSession.LocalSeat, out var at);
                    RoomProp.At(at, null, out string words);
                    Debug.Log($"[LanTest] fun: E down here at {at.x:0.00},{at.y:0.00}, the prompt 「{words}」");
                }
                chestPressing = down;
                LanWorld.TestInput(Vector2.zero, help: down);
                if (now >= chestPressUntil) chestPressUntil = 0f;
            }
            else if (funKeyNow)
            {   // K: one press (the input frame drops it after it is sent)
                funKeyNow = false;
                LanWorld.TestInput(Vector2.zero, melee: true);
                LanWorld.TryShownSeat(LanSession.LocalSeat, out var at);
                Debug.Log($"[LanTest] fun: K down here at {at.x:0.00},{at.y:0.00}");
            }
            if (roomsAsk == null || roomsAnswered) return;
            string[] a = roomsAskArgs.Split('|');
            var fun = FunPlay.Current;
            string seen = null, wrong;
            switch (roomsAsk)
            {
                case "make":
                {
                    string key = roomsAsk + "|" + roomsAskArgs;
                    var kind = FunRooms.Parse(a[0]);
                    if (funMade != key && kind != null) { funMade = key; level.DevFun(kind.Value); fun = FunPlay.Current; }
                    wrong = $"the room here: {(fun ? FunRooms.Key(fun.Kind) : "none")}";
                    if (fun && kind != null && fun.Kind == kind.Value)
                    {
                        if (fun is FunSkinner sk)
                        {
                            string plans = string.Join(",", Enumerable.Range(0, sk.Count).Select(i => (int)sk.PlanOf(i)));
                            wrong += $", {sk.Count} booths {plans}";
                            if (sk.Count.ToString() == a[1] && plans == a[2]) seen = $"{sk.Count} booths, their plans as the host's dice ({plans})";
                        }
                        else seen = $"{FunRooms.Name(fun.Kind, fun.Chapter)} laid";
                    }
                    break;
                }
                case "angler": OwnAngler(int.Parse(a[0])); seen = "an angler by rule sits here"; wrong = null; break;
                case "leave": OwnAngler(-1); seen = "let go of the rod"; wrong = null; break;
                case "lying":
                {
                    var f = fun as FunFishing;
                    string here = f ? Lying(f) : "no fishing here";
                    wrong = here;
                    if (f && here == roomsAskArgs) seen = $"{f.lying.Count} catches where the host has them";
                    break;
                }
                case "kings":
                {
                    var f = fun as FunFishing;
                    string here = f ? Kings(f, true) : "no fishing here";
                    wrong = here;
                    if (f && here == roomsAskArgs) seen = $"each 鱼王 drawn as itself ({here})";
                    break;
                }
                case "booth":
                {
                    int b = int.Parse(a[0]), pulls = int.Parse(a[1]);
                    var sk = fun as FunSkinner;
                    wrong = sk ? $"booth {b}: {sk.PullsOf(b)} goes, state {sk.StateOf(b)}" : "no booths here";
                    if (sk && sk.PullsOf(b) == pulls) seen = $"booth {b} went {pulls} times";
                    break;
                }
                case "turned":
                {
                    int seat = int.Parse(a[0]), pick = int.Parse(a[1]), turned = int.Parse(a[2]);
                    var t = fun as FunTable;
                    wrong = t ? $"state {t.State}, player {t.Player}, held {t.Pick}, turned {t.Turned}, star {t.Star}" : "no table here";
                    if (t && t.State == FunTable.Choosing && t.Player == seat && t.Pick == pick && t.Turned == turned && t.Star < 0)
                        seen = $"seat {seat} holds card {pick}, the dealer turned {turned}, the star still hidden";
                    break;
                }
                case "shown":
                {
                    int seat = int.Parse(a[0]), final = int.Parse(a[1]), star = int.Parse(a[2]);
                    var t = fun as FunTable;
                    wrong = t ? $"state {t.State}, kept {t.Final}, star {t.Star}, played {t.Played}" : "no table here";
                    if (t && t.State == FunTable.Shown && t.Final == final && t.Star == star && (t.Played & (1 << seat)) != 0)
                        seen = $"seat {seat} kept card {final}, the star under {star}";
                    break;
                }
                case "clamps":
                {
                    int seat = int.Parse(a[0]);
                    var m = fun as FunMendel;
                    wrong = m ? $"seat {seat}'s clamps {m.OnClamp(seat, 0)} and {m.OnClamp(seat, 1)}" : "no bench here";
                    bool others = m && Enumerable.Range(0, FunPlay.Seats).All(k => k == seat || (m.OnClamp(k, 0) == null && m.OnClamp(k, 1) == null));
                    if (m && m.OnClamp(seat, 0) == a[1] && m.OnClamp(seat, 1) == a[2] && others) seen = $"seat {seat}'s clamps hold {a[1]} and {a[2]}, nobody else's";
                    break;
                }
                case "crossed":
                {
                    int seat = int.Parse(a[0]), n = int.Parse(a[1]);
                    var m = fun as FunMendel;
                    var said = m ? m.SaidTo(seat) : FunPlay.Outcome.None;
                    wrong = m ? $"crossed {m.Crossed}, seat {seat}'s clamps {m.OnClamp(seat, 0)} {m.OnClamp(seat, 1)}, shown {said}" : "no bench here";
                    if (m && m.Crossed == n && m.OnClamp(seat, 0) == null && m.OnClamp(seat, 1) == null && said == FunPlay.Outcome.Piece)
                        seen = $"seat {seat}'s cross: {said}";
                    break;
                }
                case "tier":
                {
                    int seat = int.Parse(a[0]), t = int.Parse(a[1]);
                    var c = fun as FunCounter;
                    wrong = c ? string.Join(" ", Enumerable.Range(0, FunPlay.Seats).Select(k => $"seat {k} tier {c.TierOf(k)}")) : "no counter here";
                    if (c && c.TierOf(seat) == t) seen = $"seat {seat} at tier {t}";
                    break;
                }
                case "signed":
                {
                    int seat = int.Parse(a[0]);
                    var c = fun as FunCounter;
                    var said = c ? c.SaidTo(seat) : FunPlay.Outcome.None;
                    wrong = c ? $"signed {c.Took}, shown {said}" : "no counter here";
                    if (c && (c.Took & (1 << seat)) != 0 && said == FunPlay.Outcome.Piece) seen = $"seat {seat} signed: {said} (tier {c.SaidN(seat)})";
                    break;
                }
                case "lever":
                {
                    var t = fun as FunTrolley;
                    wrong = t ? $"lever {t.Lever}, phase {t.Phase}" : "no trolley here";
                    if (t && t.Lever.ToString() == a[0] && t.Phase != FunTrolley.Waiting) seen = $"the lever thrown to the branch, the countdown on (phase {t.Phase})";
                    break;
                }
                case "trolley":
                {
                    int route = int.Parse(a[0]), crushed = int.Parse(a[1]);
                    var t = fun as FunTrolley;
                    wrong = t ? $"route {t.Route}, given {t.Given}, crushed {t.Crushed}, phase {t.Phase}" : "no trolley here";
                    if (t && t.Route == route && t.Given && (t.Crushed & crushed) == crushed) seen = $"the trolley ran {(route == FunTrolley.Branch ? "the branch" : "straight on")}, the same things run over ({t.Crushed})";
                    break;
                }
                case "done":
                    wrong = "";
                    seen = "the end";
                    break;
                default:
                    wrong = "an ask it does not know";
                    break;
            }
            if (seen == null)
            {
                if (now - roomsAskAt > 15f) Fail($"fun: {roomsAsk} {roomsAskArgs} not as on the host: {wrong}");
                return;
            }
            roomsAnswered = true;
            Debug.Log($"[LanTest] fun: {roomsAsk}: {seen}");
            LanSession.SendHost("qa/rooms-ok", roomsAsk + "|" + seen);
            if (roomsAsk == "done" && !sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }
    }
}
#endif
