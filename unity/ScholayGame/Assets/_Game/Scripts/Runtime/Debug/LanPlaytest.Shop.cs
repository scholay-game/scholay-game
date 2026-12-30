#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario shop` (商店货架联机): the camp levels differ (host 1, seat 1 at 2, seat 2 at 1, seat 3 at 6). The door votes
    // take the party into chapter 1's dealt merchant room. Every seat has its own shelves there (five, six from camp level
    // 2) in its own bag, and every machine draws only its own. Then all seats at once, each with E on its own machine, buy
    // a piece, press E at the empty shelf, swap the rest (10, the sold one stays empty), eat, smoke, swap
    // again (15), sell a piece from the pack, and try to buy with no 经费. After each step the host checks every seat's
    // bag, 经费 and health, and every machine that its stall shows the same. Last, seat 1 walks off alone (no stall there)
    // and back (its shelves as it left them).
    public sealed partial class LanPlaytest
    {
        static readonly int[] ShopCamp = { 1, 2, 1, 6 };
        [Serializable] sealed class ShopState { public int seat, funds; public string shelves = ""; public int swaps; }
        [Serializable] sealed class ShopAsk { public int step, deal, index; public bool nothing; public List<ShopState> seats = new(); }

        static readonly (StallDeal deal, int index, string what)[] ShopSteps =
        {
            (StallDeal.Buy, 1, "buy the second shelf"), (StallDeal.Buy, 1, "E at the empty shelf"), (StallDeal.Swap, 0, "swap the rest"),
            (StallDeal.Food, 0, "eat a skewer"), (StallDeal.Hookah, 0, "smoke the hookah"),
            (StallDeal.Swap, 0, "swap again"), (StallDeal.Sell, 0, "sell a piece"), (StallDeal.Buy, 2, "buy without 经费"),
        };

        int shopStage, shopStep;
        float shopAt;
        bool shopSet;
        string shopFrom;
        CampaignState.MazeSide shopSide;
        readonly HashSet<int> shopAcks = new();
        readonly Dictionary<int, (int funds, int hp, string shelves, int pack)> shopBefore = new();

        void HandleShop(int sender, string kind, string payload)
        {
            if (kind == "qa/shop-do" && sender == 0 && !LanSession.IsHost) StartCoroutine(ShopPress(JsonUtility.FromJson<ShopAsk>(payload)));
            else if (kind == "qa/shop-see" && sender == 0 && !LanSession.IsHost) StartCoroutine(ShopSee(JsonUtility.FromJson<ShopAsk>(payload)));
            else if (kind == "qa/shop-away" && sender == 0 && !LanSession.IsHost) StartCoroutine(ShopAway(payload == "away"));
            else if (kind == "qa/shop-ok" && LanSession.IsHost) ShopAck(sender, payload);
        }

        void ShopAck(int seat, string what)
        {
            Debug.Log($"[LanTest] shop: seat {seat}: {what}");
            if (!what.StartsWith("ok", StringComparison.Ordinal)) Fail($"shop on seat {seat}: {what}");
            else shopAcks.Add(seat);
        }

        void ShopReport(string what) { if (LanSession.IsHost) ShopAck(0, what); else LanSession.SendHost("qa/shop-ok", what); }

        static string Shelves(GearBag bag) => string.Join(" ", bag.stall.Select(x => x.sold ? "-" : x.id + "/" + x.q));

        static Vector2 ShopSpot(StallDeal deal, int index, int shelves) => new(deal switch
        {
            StallDeal.Buy => StallTrade.FirstShelfX + index * StallTrade.ShelfStep,
            StallDeal.Swap => StallTrade.SwapX(shelves),
            StallDeal.Food => StallTrade.FoodX(shelves, index),
            StallDeal.Hookah => StallTrade.HookahX(shelves),
            _ => StallTrade.FirstShelfX,
        }, StallTrade.ShelfDepth - .5f);

        void ShopTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (!shopSet)
            {
                shopSet = true;
                CampLevels.Level = ShopCamp[LanSession.LocalSeat];
                if (ordinal != 0) { LanSession.SendHost("qa/shop-ok", $"ok: camp level {CampLevels.Level}"); sentProof = true; LanSession.SendHost("qa/proof", ""); }
            }
            if (ordinal == 0) ShopHost(now, level, LanProgress.Campaign);
        }

        void ShopHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f) return;
            var seats = OnlineSeats().ToList();
            switch (shopStage)
            {
                case 0:
                    if (shopAcks.Count < count - 1) return;
                    shopAcks.Clear(); shopStage = 1;
                    return;
                case 1:   // camp, then the door votes into the shop
                {
                    if (!s.UsesMaze)
                    {
                        if (!level.Cleared || !LanProgress.CanAdvance) return;
                        foreach (int seat in seats) { var a = LanWorld.ForSeat(seat); if (a.IsAlive) LevelDirector.StandAtExit(a); }
                        return;
                    }
                    string shop = s.Dealt.types.FirstOrDefault(kv => kv.Value == "商").Key;
                    if (shop == null) { Fail($"shop: chapter {s.chapter} dealt no shop"); return; }
                    if (s.MazeCell == shop) { shopStage = 2; return; }
                    if (!level.Cleared) { KillAll(); return; }
                    if (!LanProgress.CanAdvance || shopFrom == s.MazeCell) { if (shopFrom == s.MazeCell && now - shopAt > 25f) Fail($"shop: the door vote did not leave {shopFrom}"); return; }
                    // still on the ladder: it would put a hero moved to a door back at its foot, and the vote would never come
                    if (seats.Any(x => SkyLift.Holding(LanWorld.ForSeat(x)))) return;
                    var side = StepToward(s, shop);
                    if (side == null) { Fail($"shop: no way from {s.MazeCell} to {shop}"); return; }
                    shopFrom = s.MazeCell; shopSide = side.Value; shopAt = now;
                    HoldInDoor(side.Value);
                    return;
                }
                case 2:
                {
                    if (level.Node.kind != NodeKind.Shop || !level.GearStall) { Fail($"shop: {s.MazeCell} is a {level.Node.kind}, stall {(bool)level.GearStall}"); return; }
                    var all = new List<string>();
                    foreach (int seat in seats)
                    {
                        var bag = LanProgress.GearForSeat(seat);
                        int want = ShopCamp[seat] >= 2 ? 6 : 5;
                        if (bag.stall.Count != want || bag.stall.Any(x => x.sold)) { Fail($"seat {seat} (camp level {ShopCamp[seat]}) has the shelves {Shelves(bag)}, want {want} full"); return; }
                        all.Add(Shelves(bag));
                        Debug.Log($"[LanTest] shop: seat {seat}, camp level {ShopCamp[seat]}: {all.Last()}");
                        RunState.For(LanWorld.ForSeat(seat)).AddCurrency(400);
                    }
                    if (all.Distinct().Count() != all.Count) { Fail("two seats have the same shelves"); return; }
                    LanProgress.GearChanged();
                    ShopShow(seats, -1);
                    shopStep = -1; shopStage = 4; shopAt = now;
                    return;
                }
                case 3:   // each seat at its own spot, its E from its own machine
                {
                    var (deal, index, what) = ShopSteps[shopStep];
                    foreach (int seat in seats)
                    {
                        var h = LanWorld.ForSeat(seat); var at = ShopSpot(deal, index, LanProgress.GearForSeat(seat).stall.Count);
                        h.Body.x = at.x; h.Body.depth = at.y;
                    }
                    foreach (int seat in seats)
                        if (LanProgress.GearForSeat(seat).stall.FirstOrDefault(x => DesignData.Current.Item(x.id)?.Withheld == true) is { } held)
                        { Fail($"shop: seat {seat}'s shelves have {held.id}, which the lead holds back (gear.json hold)"); return; }
                    string wrong = null;
                    bool idle = shopStep is 1 or 7;
                    if (idle && shopAcks.Count < count) { if (now - shopAt > 20f) Fail($"shop: {what}: only seats {string.Join(",", shopAcks)} answered"); return; }
                    foreach (int seat in seats) wrong ??= ShopWrong(shopStep, seat);
                    if (wrong != null || shopAcks.Count < count)
                    {
                        if (now - shopAt > (idle ? 0f : 20f)) Fail($"shop: {what}: {wrong ?? "a machine never answered"}");
                        return;
                    }
                    Debug.Log($"[LanTest] shop: {what}: right for seats {string.Join(",", seats)}, 经费 {string.Join(",", seats.Select(x => RunState.For(LanWorld.ForSeat(x)).Currency))}");
                    ShopShow(seats, shopStep);
                    shopStage = 4; shopAt = now;
                    return;
                }
                case 4:   // every machine's stall shows its own bag
                    if (shopAcks.Count < count) { if (now - shopAt > 12f) Fail($"shop: after step {shopStep} only seats {string.Join(",", shopAcks)} saw their stall"); return; }
                    shopAcks.Clear(); shopAt = now;
                    if (++shopStep >= ShopSteps.Length) { shopStage = 5; return; }
                    ShopBegin(seats);
                    shopStage = 3;
                    return;
                case 5:
                {   // seat 1 alone through the door the party came from
                    var back = CampaignState.Opposite(shopSide);
                    var spot = LevelDirector.MazeDoorSpot(back);
                    if (!LanWorld.Away(1)) { LanWorld.ForSeat(1).Teleport(spot.x, spot.y, 1f); if (now - shopAt > 12f) Fail("shop: seat 1 did not walk off alone"); return; }
                    LanSession.Broadcast("qa/shop-away", "away");
                    shopStage = 6; shopAt = now;
                    return;
                }
                case 6:
                {
                    if (!shopAcks.Contains(1)) { if (now - shopAt > 12f) Fail("shop: seat 1 never said what it sees away"); return; }
                    var spot = LevelDirector.MazeDoorSpot(shopSide);
                    if (LanWorld.Away(1)) { LanWorld.ForSeat(1).Teleport(spot.x, spot.y, 1f); if (now - shopAt > 24f) Fail("shop: seat 1 did not come back"); return; }
                    shopAcks.Clear();
                    LanSession.Broadcast("qa/shop-away", "back");
                    shopStage = 7; shopAt = now;
                    return;
                }
                case 7:
                    if (!shopAcks.Contains(1)) { if (now - shopAt > 12f) Fail("shop: seat 1 never saw its stall again"); return; }
                    shopAcks.Clear();
                    ShopShow(seats, 99);
                    shopStage = 8; shopAt = now;
                    return;
                case 8:
                    if (shopAcks.Count < count) { if (now - shopAt > 12f) Fail("shop: the shelves changed while seat 1 was away"); return; }
                    shopStage = 9;
                    return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        void ShopBegin(List<int> seats)
        {
            var (deal, index, _) = ShopSteps[shopStep];
            shopBefore.Clear();
            foreach (int seat in seats)
            {
                var h = LanWorld.ForSeat(seat); var bag = LanProgress.GearForSeat(seat); var run = RunState.For(h);
                if (deal is StallDeal.Food or StallDeal.Hookah) h.SetFormHealth(h.maxHp / 2);
                if (deal == StallDeal.Sell) { bag.pack.Insert(0, new GearPiece { id = "devil.1", q = "elite", slot = "", from = "测试" }); LanProgress.GearChanged(); }
                if (shopStep == 7) run.Spend(run.Currency);
                shopBefore[seat] = (run.Currency, h.Hp, Shelves(bag), bag.pack.Count);
            }
            if (shopStep == 7) LanProgress.GearChanged();
            var ask = new ShopAsk { step = shopStep, deal = (int)deal, index = index, nothing = shopStep is 1 or 7 };
            LanSession.Broadcast("qa/shop-do", JsonUtility.ToJson(ask));
            StartCoroutine(ShopPress(ask));
        }

        /// What is still wrong on the host for one seat after a step, or null.
        string ShopWrong(int step, int seat)
        {
            var h = LanWorld.ForSeat(seat); var bag = LanProgress.GearForSeat(seat);
            var was = shopBefore[seat];
            int paid = was.funds - RunState.For(h).Currency;
            string now = Shelves(bag);
            string[] a = was.shelves.Split(' '), b = now.Split(' ');
            string Say(string what) => $"seat {seat}: {what} (paid {paid}, health {was.hp} → {h.Hp}, shelves {was.shelves} → {now}, pack {was.pack} → {bag.pack.Count})";
            switch (step)
            {
                case 0:
                {
                    string[] got = a[1].Split('/');
                    bool has = bag.worn.Concat(bag.pack).Any(x => x.id == got[0]);
                    return b[1] == "-" && has && paid == GearStall.PriceOf(DesignData.Current.gear, got[1]) && !a.Where((x, i) => i != 1 && b[i] != x).Any() ? null : Say("not bought");
                }
                case 1: case 7: return paid == 0 && now == was.shelves && bag.pack.Count == was.pack ? null : Say("something happened");
                case 2: case 5:
                    return paid == (step == 2 ? 10 : 15) && b.Length == a.Length && b[1] == "-" && now != was.shelves && b.Count(x => x == "-") == 1 ? null : Say("not swapped");
                case 3: return paid == StallTrade.FoodPrice(0) && h.Hp > was.hp ? null : Say("not eaten");
                case 4: return paid == StallTrade.HookahPrice(was.hp, h.maxHp) && h.Hp > was.hp && bag.hookahDebt > 0 ? null : Say("not smoked");
                default: return -paid == GearStall.PriceOf(DesignData.Current.gear, "elite") / 2 && bag.pack.Count == was.pack - 1 ? null : Say("not sold");
            }
        }

        void ShopShow(List<int> seats, int step)
        {
            shopAcks.Clear();
            var ask = new ShopAsk { step = step };
            foreach (int seat in seats)
            {
                var bag = LanProgress.GearForSeat(seat);
                ask.seats.Add(new ShopState { seat = seat, funds = RunState.For(LanWorld.ForSeat(seat)).Currency, shelves = Shelves(bag), swaps = bag.stallSwaps });
            }
            LanSession.Broadcast("qa/shop-see", JsonUtility.ToJson(ask));
            StartCoroutine(ShopSee(ask));
        }

        // ---------------------------------------------------------------- every machine
        IEnumerator ShopPress(ShopAsk ask)
        {
            int me = LanSession.LocalSeat;
            var level = FindFirstObjectByType<LevelDirector>();
            var deal = (StallDeal)ask.deal;
            var want = ShopSpot(deal, ask.index, LanProgress.LocalGear.stall.Count);
            float until = Time.unscaledTime + 8f;
            bool there = false;
            string hint = null;
            while (Time.unscaledTime < until && !there)
            {
                there = LanWorld.TrySeatState(me, out var p, out _, out _) && (new Vector2(p.x, p.y) - want).magnitude < .4f;
                yield return null;
            }
            yield return new WaitForSecondsRealtime(.6f);   // the host's preparations (health, 经费, the piece to sell) are here
            var stall = level.GearStall;
            if (!there || !stall) { ShopReport($"wrong: at the spot {there}, a stall {(bool)stall}"); yield break; }
            if (deal == StallDeal.Sell)
            {
                int got = stall.Sell(ask.index);
                ShopReport(got > 0 ? $"ok: sold for {got}" : $"wrong: sold for {got}");
                yield break;
            }
            hint = stall.Hint(want);
            if (shots != null && ask.step is 0 or 3) SaveScreen($"shop-step{ask.step}-seat{me}.png");
            using (var devices = new TestDevices("shop")) { yield return PressE(devices); yield return new WaitForSecondsRealtime(.3f); }
            bool right = ask.nothing ? hint == null || !hint.StartsWith("E ") : hint != null && hint.StartsWith("E ");
            if (ask.nothing) yield return new WaitForSecondsRealtime(1f);
            ShopReport($"{(right ? "ok" : "wrong")}: {ShopSteps[ask.step].what}, prompt 「{PromptArt.Plain(hint)}」");
        }

        IEnumerator ShopSee(ShopAsk ask)
        {
            int me = LanSession.LocalSeat;
            var want = ask.seats.Find(x => x.seat == me);
            var level = FindFirstObjectByType<LevelDirector>();
            float until = Time.unscaledTime + 6f;
            string seen;
            do
            {
                yield return null;
                yield return null;   // the stall repaints in its Update
                var stall = level.GearStall; var bag = LanProgress.LocalGear;
                string drawn = stall ? stall.Drawn : "no stall";
                seen = $"shelves {Shelves(bag)}, drawn {drawn}, swaps {bag.stallSwaps}, 经费 {LevelHud.LocalCurrency}";
                string look = string.Join(" ", bag.stall.Select(x => x.sold ? "-" : GearStall.PriceOf(DesignData.Current.gear, x.q).ToString()));
                if (Shelves(bag) == want.shelves && bag.stallSwaps == want.swaps && LevelHud.LocalCurrency == want.funds && drawn == look)
                { ShopReport("ok: " + seen); yield break; }
            } while (Time.unscaledTime < until);
            ShopReport($"wrong: {seen}; the host has {want.shelves}, swaps {want.swaps}, 经费 {want.funds}");
        }

        IEnumerator ShopAway(bool away)
        {
            if (LanSession.LocalSeat != 1) yield break;
            var level = FindFirstObjectByType<LevelDirector>();
            float until = Time.unscaledTime + 8f;
            string seen;
            do
            {
                yield return null;
                var root = GameObject.Find("Gear stall");
                int lit = root ? root.GetComponentsInChildren<Renderer>().Count(r => r.enabled) : -1;
                seen = $"away {LanWorld.Away(1)}, a stall to use {(bool)level.GearStall}, {lit} parts drawn";
                if (LanWorld.Away(1) == away && (bool)level.GearStall != away && (away ? lit == 0 : lit > 10))
                { if (away && LanProgress.TryStall(StallDeal.Swap, 0)) yield return new WaitForSecondsRealtime(1f); ShopReport("ok: " + seen); yield break; }
            } while (Time.unscaledTime < until);
            ShopReport("wrong: " + seen);
        }
    }
}
#endif
