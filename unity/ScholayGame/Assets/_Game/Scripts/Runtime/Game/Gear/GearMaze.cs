using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The pieces that work on the maze and its scope (gear.json): 空白支票, once a chapter: the wearer picks a room beside
    /// the one the party stands in that no corridor leads to, and a door opens toward it there and then (迷宫变化, 第一百五十五段:
    /// 和别的由头一套做法). What one changes is asked of the host and noted in the wearer's bag there.
    internal static class GearMaze
    {
        internal const string Cheque = "devil.5";
        const string Cashed = "devil.5.chapter", ChequeKind = MazeShifts.Open + ":at=";

        /// This machine's run gear (null outside a maze run or in camp practice).
        internal static GearBag Mine
        {
            get
            {
                if (LanSession.Active) return LanProgress.LocalGear;
                if (LanMenu.CampPractice != null) return null;
                return CampaignState.Current?.RunGear;
            }
        }
        /// What of the gear the scope draws by, as one string, for it to notice a change (nothing since the cheque's own
        /// warning went with the waiting changes, 12-22).
        internal static string ViewKey(CampaignState s) => "";

        // ---------------------------------------------------------------- what the scope can do

        /// 空白支票: not written in this chapter yet.
        internal static bool CanWrite(CampaignState s) => CanWrite(Mine, s);
        static bool CanWrite(GearBag b, CampaignState s) =>
            b != null && s != null && s.UsesMaze && !s.mazeInterlude && b.IsWorn(Cheque) && b.RunNum(Cashed) < s.chapter;

        /// The rooms a cheque can be written for: those beside the party's room that a door could open toward now.
        internal static List<string> ChequeRooms(CampaignState s)
        {
            var l = new List<string>();
            if (s == null || !s.UsesMaze || s.Layout.pending != "") return l;
            var (r, c) = MazeDeal.Parse(s.MazeCell);
            foreach (var (dr, dc) in new[] { (-1, 0), (0, 1), (1, 0), (0, -1) })
            {
                var cell = MazeDeal.Key(r + dr, c + dc);
                if (MazeShifts.Can(s, ChequeKind + cell)) l.Add(cell);
            }
            l.Sort(string.CompareOrdinal);
            return l;
        }

        [Serializable] sealed class Ask { public int epoch; public string cell = ""; }

        /// This player writes the cheque for `cell`.
        internal static void Act(string cell)
        {
            if (!LanSession.Active) { Apply(Mine, CampaignState.Current, cell); return; }
            if (LanSession.IsHost) Apply(Mine, LanProgress.Campaign, cell);
            else LanSession.SendHost("maze.gear", JsonUtility.ToJson(new Ask { epoch = LanSession.RoomEpoch, cell = cell }));
        }

        /// The host: a guest's ask.
        internal static void Receive(int seat, string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > 128) return;
            Ask ask;
            try { ask = JsonUtility.FromJson<Ask>(json); } catch (ArgumentException) { return; }
            if (ask == null || ask.epoch != LanSession.RoomEpoch) return;
            Apply(LanProgress.GearForSeat(seat), LanProgress.Campaign, ask.cell);
        }

        internal static bool Apply(GearBag bag, CampaignState s, string cell)
        {
            if (!CanWrite(bag, s) || !ChequeRooms(s).Contains(cell)) return false;
            // no door to open toward it, or another change waits here: nothing is spent
            if (!s.MazeDecide(ChequeKind + cell)) return false;
            bag.SetRunNum(Cashed, s.chapter);
            Debug.Log($"[Gear] cheque written toward {cell}: the door opens as soon as the room is clear");
            GearBag.Version++;
            if (LanSession.Active) LanProgress.MazeChanged(); else s.Save();
            return true;
        }

    }

}
