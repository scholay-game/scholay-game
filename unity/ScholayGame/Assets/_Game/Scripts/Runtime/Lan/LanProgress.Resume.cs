using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 联机的中途退出和续玩 (主创 2026-12-20: 「多人的话有人中途退出，第一个算失败，剩下的人动态调整游戏难度可以继续」). The voyage is the
    /// host's: its file also keeps the party as it came into the current room (or won it), and opening it again goes back to
    /// that, as in solo (CampaignState.Resume). Nobody fails when the host closes the room. A guest who leaves by its own
    /// choice loses this run (Member.left): gear, learned skills and 经费 are gone, what it keeps for good stays, and its seat
    /// waits until the party is back at camp. A dropped connection is no leaving: that seat comes back as it was.
    public static partial class LanProgress
    {
        /// The voyage as JSON at the start of its room, or when the room was won; null = the live voyage is it.
        static string roomStart;

        /// The run stands in a chapter: leaving it now loses it.
        static bool InRun => active != null && active.campaign.HasRun;
        internal static bool InRunNow => InRun;

        static string TakeRoomStart()
        {
            if (!InRun) { active.campaign.roomWon = false; return null; }
            foreach (var m in Roster) m.Capture();
            return JsonUtility.ToJson(active);
        }

        /// RoomCleared, before the prizes: this is what the save comes back to from now on.
        static void MarkRoomWon()
        {
            if (!InRun || active.campaign.roomWon) return;
            active.campaign.roomWon = true;
            roomStart = TakeRoomStart();
        }

        /// 首领宝箱 (LevelDirector.KeepSpoils): what has come down, was opened or taken since the room was won is saved with it.
        internal static void MarkWonRoomAgain()
        {
            if (!LanSession.IsHost || !InRun) return;
            if (active.campaign.roomWon) roomStart = TakeRoomStart();
            GearChanged();
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        /// What the voyage would come back to now: its crates and what was given (LanPlaytest.BossChest).
        internal static string TestComeBack()
        {
            var c = AtRoomStart(JsonUtility.FromJson<Voyage>(JsonUtility.ToJson(active)), roomStart).campaign;
            return $"{c.mazeFloorGear.FindAll(k => k.crate > 0 && k.cell == c.mazeCell).Count} shut, given {c.Performance.chests}/{c.Performance.crates}";
        }
#endif

        /// 表现: the party's clock, now and then.
        internal static void SavePerformance() { if (LanSession.IsHost && InRun) Commit(); }

        static Voyage AtRoomStart(Voyage live, string saved)
        {
            Voyage back = null;
            if (live.campaign.HasRun && !string.IsNullOrEmpty(saved))
                try
                {
                    back = JsonUtility.FromJson<Voyage>(saved);
                    if (!Valid(back) || back.slot != live.slot) back = null;
                }
                catch (ArgumentException e) { Debug.LogWarning("[LAN save] the room's start is unreadable, going on from the live state: " + e.Message); }
            if (back == null)
            {   // a save from before this: the room's prizes may have been paid already, then its fight is not fought again
                back = live;
                if (live.campaign.HasRun && live.rewardFinalized) live.campaign.roomWon = true;
            }
            else
            {
                back.campaign.KeepFrom(live.campaign);
                foreach (var m in back.members)
                {
                    var now = Array.Find(live.members, x => x.seat == m.seat && x.playerId == m.playerId);
                    if (now == null) continue;
                    m.name = now.name;
                    if (now.character == m.character)
                    {
                        foreach (var receipt in now.receipts) if (!m.receipts.Contains(receipt)) m.receipts.Add(receipt);
                        m.studyCredit = now.studyCredit; m.chainRoll = now.chainRoll;
                    }
                    if (now.left && !m.left) LoseRun(m);
                }
            }
            back.campaign.restingAtCamp = false;
            return back;
        }

        /// This seat's run is lost: gear, what it learned from it, 经费, health. Receipts and unlocks for good stay.
        static void LoseRun(Member m)
        {
            m.left = true;
            if (m.run != null) { m.run.ReturnToCamp(); m.Capture(); }
            else { m.deaths++; m.lastLost = m.currency; m.lostTotal += m.currency; m.currency = 0; }
            m.gear ??= new GearBag();
            m.gear.Clear();
            if (m.growth != null) { m.growth.bag = m.gear; m.growth.Trim(); }
            m.hp = -1;
        }

        /// The host: a guest left by its own choice. At camp there is no run to lose.
        public static void SeatLeft(int seat)
        {
            var m = MemberAt(seat);
            if (!LanSession.IsHost || m == null || m.left || !InRun) return;
            LoseRun(m);
            m.run?.Dispose(); m.run = null;
            Commit();
        }

        /// This player left the run that is going on: no way back in until the party is at camp.
        public static bool HasLeft(string playerId) => InRun && Array.Exists(Roster, m => m.left && m.playerId == playerId);
        public static bool HasLeft(int seat) => InRun && MemberAt(seat)?.left == true;

        /// Back at camp: whoever left may come in again.
        static void WelcomeBack() { if (!InRun) foreach (var m in Roster) m.left = false; }

        /// A save as the list shows it: where the party stands, and with whom. Null for an unreadable file.
        internal static (string where, string with)? SaveLine(string slot)
        {
            if (!ValidName(slot)) return null;
            try
            {
                var v = Read<Voyage>(VoyagePath(slot), Valid);
                if (v == null) return null;
                var names = new List<string>();
                foreach (var m in v.members) if (m.playerId != LanSession.LocalPlayerId) names.Add(m.name);
                int at = v.campaign.HasRun ? v.campaign.chapter : 0;
                return (at == 0 ? "营地" : at <= ScholayGame.Campaign.Chapters.Length ? $"第 {at} 章" : at == 8 ? "隐藏战" : "终战", string.Join("、", names));
            }
            catch (Exception e) { Debug.LogWarning("[LAN save] " + e.Message); return null; }
        }

        internal static DateTime SavedAt(string slot) => System.IO.File.GetLastWriteTime(VoyagePath(slot));

        /// One line for the save page: where the party stands; null without an unfinished run (or an unreadable file).
        public static string UnfinishedRun(string slot)
        {
            if (!ValidName(slot)) return null;
            try
            {
                var v = Read<Voyage>(VoyagePath(slot), Valid);
                if (v == null || !v.campaign.HasRun) return null;
                v.campaign.restingAtCamp = false;
                var names = new List<string>();
                foreach (var m in v.members) names.Add(CharacterDef.Roster[m.character].displayName);
                return string.Join("、", names) + " · " + v.campaign.RunSummary();
            }
            catch (Exception e) { Debug.LogWarning("[LAN save] " + e.Message); return null; }
        }

        /// 联机「重新开始」: the run in this save is lost for everyone, as when the whole party falls: camp, then chapter 1.
        public static bool GiveUpRun(string slot)
        {
            if (LanSession.Active || !ValidName(slot)) return false;
            try
            {
                var v = Read<Voyage>(VoyagePath(slot), Valid);
                if (v == null || v.slot != slot) return false;
                foreach (var m in v.members) { LoseRun(m); m.left = false; }
                v.drops.Clear(); v.rewardFinalized = false; v.roomStart = "";
                v.campaign.Fall();
                SaveAtomic(VoyagePath(slot), v);
                return true;
            }
            catch (Exception e) { LastError = e.Message; Debug.LogWarning("[LAN save] " + e); return false; }
        }
    }
}
