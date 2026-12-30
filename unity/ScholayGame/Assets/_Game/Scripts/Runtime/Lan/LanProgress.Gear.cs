using System;
using UnityEngine;

namespace ScholayGame
{
    /// Co-op gear (地牢计划第 3 阶段 in LAN): every seat has its own run gear on its roster member (Member.gear), saved
    /// with the voyage and sent to every machine in the progress snapshot, so a guest's gear page reads its own bag.
    /// The host's heroes wear their seat's bag (PlayerController.Gear); a guest's clicks on its gear page are requests
    /// the host checks and applies, as with study (LanProgress.Growth). A bag empties itself when the run's gear does
    /// (CampaignState.gearRun: a chapter-1 start, a fall).
    public static partial class LanProgress
    {
        internal enum GearAction { PutOn, TakeOff, Discard, Swap }

        /// Whether the other outfit may go on now (主创 12-22): in the camp, out of a campaign, and in a room with no fight
        /// left (a cleared one: the doors are open). Never in a fight. The host asks it again for a guest's request.
        internal static bool OutfitSwapOpen()
        {
            if (Camp.Here) return true;
            var level = UnityEngine.Object.FindAnyObjectByType<LevelDirector>();
            return level == null || !level.CampaignMode || level.Cleared;
        }

        [Serializable] sealed class GearRequest
        {
            public int epoch, character, action, index, replace = -1;
            /// The piece the guest clicked (its id), so a request for a list that changed meanwhile is refused.
            public string expect;
        }

        /// The seat's run gear on the host, or null when the voyage has no run going (CampaignState.CarriesGear).
        internal static GearBag GearForSeat(int seat)
        {
            if (active == null || !active.campaign.CarriesGear) return null;
            var m = MemberAt(seat);
            return m == null ? null : SeatGear(m);
        }

        /// This machine's own seat's bag (a copy from the last snapshot on a guest), for its gear page.
        internal static GearBag LocalGear => active != null && active.campaign.CarriesGear && LocalMember != null ? SeatGear(LocalMember) : null;

        /// 学招改占用 in co-op (清单第 24 条, 12-18): in a run each seat learns from its own gear's attributes, and no
        /// 文献 / 数据 / 样本 drop or trade, as solo.
        internal static bool Occupies => active != null && active.campaign.CarriesGear && !DeveloperSkillAccess.LocalStudy;

        /// The bag a seat's learning takes (null outside a run).
        static GearBag LearnBag(Member m) => Occupies ? SeatGear(m) : null;

        /// This machine's seat's growth with its bag hung on (the study board and the HUD read the attributes through it).
        internal static RunSkillGrowth LocalGrowth
        {
            get
            {
                var m = LocalMember;
                if (m?.growth == null) return null;
                m.growth.bag = LearnBag(m);
                return m.growth;
            }
        }

        /// The host took learned levels back from a seat whose gear no longer pays for them: save and send it out.
        internal static void GrowthTrimmed()
        {
            if (LanSession.IsHost) Commit();
        }

        static GearBag SeatGear(Member m)
        {
            m.gear ??= new GearBag();
            if (m.gearRun != active.campaign.gearRun)
            {   // the run's gear was emptied since this bag was last read
                m.gear.Clear();
                var slot = System.Array.Find(LanSession.Slots, s => s.seat == m.seat);
                m.gear.trinketCap = CampLevels.Trinkets(m.seat == 0 ? CampLevels.Level : slot?.camp ?? 1);
                m.gearRun = active.campaign.gearRun;
                dirty = true;
            }
            if (m.gear.RenameOld()) dirty = true;
            return m.gear;
        }

        /// The host changed a seat's gear in play (a pickup, a crate's 经费, food): save the voyage and send it out.
        internal static void GearChanged()
        {
            GearBag.Version++;
            if (LanSession.IsHost) Commit();
        }

        static string PieceId(GearBag bag, GearAction action, int index)
        {
            if (action == GearAction.Swap) return "swap";
            var list = action == GearAction.TakeOff ? bag.worn : bag.pack;
            return index >= 0 && index < list.Count ? list[index].id : null;
        }

        /// The gear page's click on this machine: applied at once on the host, sent as a request from a guest.
        internal static bool TryLocalGear(GearAction action, int index, int replace = -1)
        {
            var m = LocalMember;
            var bag = LocalGear;
            if (!LanSession.InGame || m == null || bag == null) return false;
            var request = new GearRequest { epoch = LanSession.RoomEpoch, character = m.character, action = (int)action, index = index,
                replace = replace, expect = PieceId(bag, action, index) };
            if (request.expect == null) return false;
            if (LanSession.IsHost) return ApplyGear(m.seat, request);
            LanSession.SendHost("party-gear", JsonUtility.ToJson(request));
            return true;
        }

        static void ReceiveGearRequest(int seat, string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > 512) return;
            GearRequest request;
            try { request = JsonUtility.FromJson<GearRequest>(json); }
            catch (ArgumentException) { return; }
            ApplyGear(seat, request);
        }

        static bool ApplyGear(int seat, GearRequest request)
        {
            if (!LanSession.IsHost || !LanSession.InGame || blocked || request == null || request.epoch != LanSession.RoomEpoch) return false;
            var m = MemberAt(seat);
            if (m == null || !Online(m) || m.character != request.character) return false;
            var bag = GearForSeat(seat);
            var action = (GearAction)request.action;
            if (bag == null || PieceId(bag, action, request.index) != request.expect) return false;
            string hero = CharacterDef.Roster[m.character].id;
            string before = JsonUtility.ToJson(bag);
            bool ok = action switch
            {
                GearAction.PutOn => bag.PutOn(request.index, hero, request.replace),
                GearAction.TakeOff => bag.TakeOff(request.index),
                GearAction.Discard => LevelDirector.DropFromPack(LanWorld.ForSeat(seat), bag, request.index),   // 12-21: lands in front of that hero, anyone's
                GearAction.Swap => OutfitSwapOpen() && Swapped(bag),
                _ => false,
            };
            if (!ok) return false;
            GearBag.Version++;
            if (Commit()) return true;
            JsonUtility.FromJsonOverwrite(before, bag);   // the disk write failed: as it was
            GearBag.Version++;
            return false;
        }

        static bool Swapped(GearBag bag) { bag.Swap(); return true; }

        /// A snapshot came in on a guest: the gear page redraws when this seat's bag changed.
        static void NoticeGearSnapshot(string before)
        {
            var bag = LocalGear;
            if ((bag != null ? JsonUtility.ToJson(bag) : "") != before) GearBag.Version++;
        }
    }
}
