using System;
using UnityEngine;

namespace ScholayGame
{
    /// The meerkat's stall in co-op (主创: 联机时每人看自己的货架，卖了不补货): the shelves lie in each seat's own gear bag, so
    /// the host lays them out once a room (the sixth by that player's own camp level) and the snapshot brings every
    /// machine its own. A guest's E, or a piece it sells from the gear page, is a request the host checks and applies to
    /// that seat's bag, 经费 and hero.
    public static partial class LanProgress
    {
        [Serializable] sealed class StallRequest
        {
            public int epoch, character, deal, index;
            public string expect;   // what the guest saw there (StallTrade.Seen)
        }

        static readonly int[] seatCamp = { 1, 1, 1, 1 };
        /// A guest's camp level, which it tells with every room it loaded.
        internal static void SeatCampLevel(int seat, int level) => seatCamp[seat] = Mathf.Clamp(level, 1, CampLevels.Max);
        internal static int CampLevelOf(int seat) => seat == LanSession.LocalSeat ? CampLevels.Level : seatCamp[seat];

        /// The host: the shelves of every player here (or one that came back in), once a room.
        internal static void OpenStalls(int chapter)
        {
            if (!LanSession.IsHost || active == null || !active.campaign.UsesMaze) return;
            bool any = false;
            foreach (var m in Roster)
                if (Online(m) && SeatGear(m) is { } bag)
                    any |= StallTrade.Open(bag, StallTrade.RoomKey(active.campaign), CharacterDef.Roster[m.character].id, chapter, CampLevelOf(m.seat), m.seat);
            if (any) GearChanged();
        }

        /// This machine's player deals: at once on the host, a request from a guest.
        internal static bool TryStall(StallDeal deal, int index)
        {
            var m = LocalMember;
            var bag = LocalGear;
            if (!LanSession.InGame || m == null || bag == null) return false;
            var request = new StallRequest { epoch = LanSession.RoomEpoch, character = m.character, deal = (int)deal, index = index,
                expect = StallTrade.Seen(deal, index, bag) };
            if (request.expect == null) return false;
            if (LanSession.IsHost) return ApplyStall(m.seat, request);
            LanSession.SendHost("party-stall", JsonUtility.ToJson(request));
            return true;
        }

        static void ReceiveStallRequest(int seat, string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > 512) return;
            StallRequest request;
            try { request = JsonUtility.FromJson<StallRequest>(json); }
            catch (ArgumentException) { return; }
            ApplyStall(seat, request);
        }

        static bool ApplyStall(int seat, StallRequest request)
        {
            if (!LanSession.IsHost || !LanSession.InGame || blocked || request == null || request.epoch != LanSession.RoomEpoch ||
                !Enum.IsDefined(typeof(StallDeal), request.deal)) return false;
            var m = MemberAt(seat);
            if (m == null || !Online(m) || m.character != request.character || m.run == null) return false;
            var hero = m.run.Player;
            var level = LanWorld.Level;
            if (!hero || !hero.IsAlive || !level || !level.StallHere || LanWorld.Away(seat)) return false;
            var bag = GearForSeat(seat);
            var deal = (StallDeal)request.deal;
            if (bag == null || bag.stallRoom != StallTrade.RoomKey(active.campaign) || StallTrade.Seen(deal, request.index, bag) != (request.expect ?? "") ||
                !StallTrade.Near(deal, request.index, bag.stall.Count, new Vector2(hero.X, hero.Depth), seat == LanSession.LocalSeat ? 0f : .8f)) return false;
            string before = JsonUtility.ToJson(bag);
            int funds = m.run.Currency;
            if (!StallTrade.Do(deal, request.index, bag, m.run, hero, level.Node.chapter.number, seat)) return false;
            GearBag.Version++;
            if (Commit() || deal == StallDeal.Food || deal == StallDeal.Hookah) return true;   // a healed hero stays healed
            JsonUtility.FromJsonOverwrite(before, bag);   // the disk write failed: as it was
            m.run.AddCurrency(funds - m.run.Currency);
            GearBag.Version++;
            return false;
        }
    }
}
