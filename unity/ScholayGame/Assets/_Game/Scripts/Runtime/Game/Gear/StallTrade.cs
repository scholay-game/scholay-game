using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal enum StallDeal { Buy, Swap, Food, Hookah, Sell }

    /// The rules of the meerkat's stall apart from its drawing (GearStall): what lies on a hero's shelves, where each
    /// thing stands, what it costs and what a deal does. One set for solo and co-op: alone the stall deals at once, in
    /// co-op the host deals on the seat's own bag, 经费 and hero (LanProgress.Stall).
    internal static class StallTrade
    {
        internal const float ShelfStep = 1.7f, Reach = .75f, DepthReach = 1.3f, ShelfDepth = 4.2f, FirstShelfX = 1.5f;

        static GearDesign G => DesignData.Current.gear;

        internal static string RoomKey(CampaignState s) => s.chapter + ":" + s.mazeCell;

        /// 营地 2 级: one more, by the level of the hero's own camp.
        internal static int Shelves(int campLevel) => (int)G.Sim("shelf", 5) + (campLevel >= CampLevels.Shelf ? 1 : 0);

        /// A bag's shelves for this room, laid out on the first visit only (卖了不补货). True when they were laid out now.
        internal static bool Open(GearBag bag, string room, string hero, int chapter, int campLevel, int seat)
        {
            if (bag.stallRoom == room && bag.stall != null && bag.stall.Count > 0) return false;
            bag.stallRoom = room;
            bag.stallSwaps = 0;
            bag.stall = new List<GearShelf>();
            for (int i = Shelves(campLevel); i > 0; i--) bag.stall.Add(new GearShelf());
            Stock(bag, hero, chapter, seat);
            return true;
        }

        /// Fill the shelves not sold yet from the bag's drop dice, as the desk's shop does.
        static void Stock(GearBag bag, string hero, int chapter, int seat)
        {
            var s = CampaignState.Current;
            var d = bag.Dropper(hero, s.playthrough, s.mazeSeed * 2654435761u + 0x9E37u + (uint)Mathf.Max(0, seat) * 0x9E3779B9u);
            int n = bag.stall.Count;
            for (int i = 0; i < n; i++)
            {
                if (bag.stall[i].sold) continue;
                var o = d.General(chapter, true, "商店", i < n / 2.0 ? "gap" : "plain");
                bag.stall[i] = o != null ? new GearShelf { id = o.item.id, q = o.q } : new GearShelf { sold = true };
            }
            bag.Keep(d);
        }

        // ------------------------------------------------------------------ where things stand, for `shelves` shelves
        internal static float SwapX(int shelves) => FirstShelfX + shelves * ShelfStep - .3f;
        internal static float FoodX(int shelves, int tier) => FirstShelfX + shelves * ShelfStep + .9f + tier * ShelfStep;
        internal static float HookahX(int shelves) => FoodX(shelves, 3);

        /// Near enough to deal. `slack`: the host's hero may stand a step from where its guest saw itself.
        internal static bool Near(StallDeal deal, int index, int shelves, Vector2 at, float slack)
        {
            float x = deal switch
            {
                StallDeal.Buy => FirstShelfX + index * ShelfStep,
                StallDeal.Swap => SwapX(shelves),
                StallDeal.Food => FoodX(shelves, index),
                StallDeal.Hookah => HookahX(shelves),
                _ => at.x,   // selling goes through the gear page, anywhere in the room
            };
            return Mathf.Abs(x - at.x) <= Reach + slack && Mathf.Abs(ShelfDepth - at.y) <= DepthReach + slack;
        }

        // ------------------------------------------------------------------ prices
        internal static int SwapPrice(GearBag bag) => (int)(G.Sim("refresh", 10) + 5 * bag.stallSwaps);
        internal static int FoodPrice(int tier) => Mathf.RoundToInt(GearField.FoodShare(tier) * 10f * (float)DesignData.Current.economy.Food("food.price10", 2));
        internal static int HookahPrice(int hp, int maxHp) => maxHp <= 0 ? 0 :
            Mathf.CeilToInt((maxHp - hp) * 10f / maxHp * (float)DesignData.Current.economy.Food("food.hookahPrice10", 1));
        static float HookahSeconds => (float)DesignData.Current.economy.Food("food.hookahSeconds", 120);
        static float HookahExtra => (float)DesignData.Current.economy.Food("food.hookahExtra", .1);

        // ------------------------------------------------------------------ a deal
        /// What the buyer saw there, so a late request for a shelf that changed meanwhile is refused; null: nothing to deal.
        internal static string Seen(StallDeal deal, int index, GearBag bag)
        {
            switch (deal)
            {
                case StallDeal.Buy:
                    var shelf = index >= 0 && index < bag.stall.Count ? bag.stall[index] : null;
                    return shelf == null || shelf.sold ? null : shelf.id + "/" + shelf.q;
                case StallDeal.Sell: return index >= 0 && index < bag.pack.Count ? bag.pack[index].id : null;
                case StallDeal.Swap: return bag.stallSwaps.ToString();
                case StallDeal.Food: return index >= 0 && index < 3 ? "" : null;
                default: return "";
            }
        }

        /// Pay and take: `bag`, `run` and `buyer` of one hero. False: nothing happened. Saving is the caller's.
        internal static bool Do(StallDeal deal, int index, GearBag bag, RunState run, PlayerController buyer, int chapter, int seat)
        {
            if (bag == null || run == null || !buyer || Seen(deal, index, bag) == null) return false;
            string hero = buyer.Def.id;
            switch (deal)
            {
                case StallDeal.Buy:
                {
                    var shelf = bag.stall[index];
                    var item = DesignData.Current.Item(shelf.id);
                    if (item == null || !bag.HasRoomFor(item, hero) || !run.Spend(GearStall.PriceOf(G, shelf.q))) return false;   // a full backpack buys nothing
                    shelf.sold = true;
                    PlayRecorder.Deal(buyer, "buy", shelf.id);
                    bool worn = bag.Add(item, hero, "商店", shelf.q);
                    GameAudio.Pickup(buyer);
                    GearSign.Fly(item.icon, new Vector3(FirstShelfX + index * ShelfStep, DepthBody.ScreenY(ShelfDepth) + .6f, 0f), buyer, intoBag: !worn, quality: shelf.q);
                    return true;
                }
                case StallDeal.Swap:
                    if (!run.Spend(SwapPrice(bag))) return false;
                    bag.stallSwaps++;
                    PlayRecorder.Deal(buyer, "swap", null);
                    Stock(bag, hero, chapter, seat);
                    GameAudio.Pickup(buyer);
                    return true;
                case StallDeal.Food:
                    if (!buyer.IsAlive || buyer.Hp >= buyer.maxHp || !run.Spend(FoodPrice(index))) return false;
                    buyer.HealFraction(GearField.FoodShare(index));
                    PlayRecorder.Deal(buyer, "food", null);
                    GameAudio.Pickup(buyer);
                    return true;
                case StallDeal.Hookah:
                {
                    int price = HookahPrice(buyer.Hp, buyer.maxHp);
                    if (!buyer.IsAlive || price <= 0 || !run.Spend(price)) return false;
                    PlayRecorder.Deal(buyer, "hookah", null);
                    buyer.SmokeHookah(HookahSeconds, HookahExtra);   // the health bar shows what will be taken back
                    if (LanSession.Active) GameAudio.Pickup(buyer);   // only its own machine hears it
                    else GameAudio.At(GameAudio.Cue.Potion, buyer.Body.x);
                    return true;
                }
                default:
                {
                    int got = GearStall.SellPrice(bag.pack[index]);
                    string sold = bag.pack[index].id;
                    if (!bag.Discard(index)) return false;
                    PlayRecorder.Deal(buyer, "sell", sold);
                    run.AddCurrency(got);
                    return true;
                }
            }
        }
    }
}
