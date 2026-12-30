using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 中途退出和续玩 (主创 2026-12-20: 「中途退出如果是存档（单人模式），那可以下次继续…… 存档的话下次要么选择继续游戏，要么选择
    /// 重新开始」). The save keeps the run as it stood when the party came into its current room (`roomStart`), beside the live
    /// state. Leaving, a crash or a killed process all come back to that: the room's fight starts over, and health, gear,
    /// skills and 经费 are what they were at its door; what was picked up in the room does not count. Once the room is won
    /// the save moves on to that moment (`roomWon`): the room stays won and gives its prizes again, by the same dice.
    /// Co-op keeps the same two copies on the host's voyage (LanProgress.Resume).
    public partial class CampaignState
    {
        /// This state as JSON when the party came into the room, or won it; "" between rooms and at camp (the live state is
        /// then the one to come back to).
        public string roomStart = "";
        /// The room's fight is over and its prizes have not been taken yet (only read from a state come back to).
        public bool roomWon;
        /// Who missed the rule of the 挑战房 being fought (a bit a seat, ChallengeRoom.PartyBit the whole party): a won room
        /// come back to gives them the same lower crate.
        public int challengeMissed;
        /// The solo run's 经费 and items, taken along with every save.
        public RunWallet wallet = new RunWallet();

        /// A run stands in this save: 继续游戏 / 重新开始. At camp before a departure there is none.
        public bool HasRun => chapter > 0;

        /// Solo: what RunData holds goes into the save (only while a hero is in play; the lobby must not write an old purse).
        internal void TakeWallet()
        {
            var run = RunState.Current;
            if (run != null && run.Player) wallet = RunWallet.Of(run.Data);
        }

        internal void ForgetRoomStart() { roomStart = ""; roomWon = false; }

        /// Solo, as a room begins (`won` false) or its fight is won: this is what the save comes back to.
        internal void MarkRoom(bool won)
        {
            if (LanSession.Active || this == LanMenu.CampPractice) return;
            if (!HasRun || restingAtCamp) { ForgetRoomStart(); Save(); return; }
            TakeWallet();
            roomWon = won;
            roomStart = "";
            roomStart = JsonUtility.ToJson(this);
            Save();
        }

        /// The state to come back to. What a machine keeps for good (story seen, boss pieces in the pool, the hidden fight) stays.
        internal CampaignState AtRoomStart()
        {
            CampaignState back = null;
            if (!string.IsNullOrEmpty(roomStart))
                try { back = JsonUtility.FromJson<CampaignState>(roomStart); }
                catch (Exception e) { Debug.LogWarning("[Campaign] the room's start is unreadable, going on from the live state: " + e.Message); }
            if (back == null) back = this;
            else { back.UpgradeStory(); back.UpgradeSave(); back.KeepFrom(this); back.roomStart = roomStart; }
            back.restingAtCamp = false;
            return back;
        }

        internal void KeepFrom(CampaignState live)
        {
            seenBeats ??= new List<string>(); gearUnlocked ??= new List<string>();
            foreach (var key in live.seenBeats) if (!seenBeats.Contains(key)) seenBeats.Add(key);
            if (live.gearUnlocked != null)
                foreach (var id in live.gearUnlocked) if (!gearUnlocked.Contains(id)) gearUnlocked.Add(id);
            hiddenCleared |= live.hiddenCleared;
            KeepPerformance(live.chapterRun);
        }

        /// 单人「继续游戏」: the run as it stood at its room's door. The caller loads the room.
        internal static void ContinueSolo()
        {
            if (LanSession.Active || LanMenu.CampPractice != null) return;
            current = Current.AtRoomStart();
            RunData.Load(current.wallet);
            current.Write();
        }

        /// 单人「重新开始」: this run is lost, as after a fall: back at camp, chapter 1 next. Playthrough, recruits, story seen,
        /// camp.json (肖莱币, levels) and the field guide stay.
        internal static void GiveUpRun()
        {
            if (LanSession.Active || LanMenu.CampPractice != null) return;
            var s = Current;
            PlayRecorder.Ended("gave-up");
            s.wallet ??= new RunWallet();
            s.wallet.Lose();
            s.Fall();
            RunData.Load(s.wallet);
            s.Write();
        }
    }

    /// RunData as the save keeps it.
    [Serializable]
    public sealed class RunWallet
    {
        public int currency, selected, deaths, lostTotal, lastLost;
        public List<string> treasures = new List<string>();
        public string[] reagents = new string[RunState.ReagentSlots];
        public int[] counts = new int[RunState.ReagentSlots];

        internal static RunWallet Of(RunData data)
        {
            var w = new RunWallet { currency = data.Currency, selected = data.SelectedReagent, deaths = data.Deaths,
                lostTotal = data.LostTotal, lastLost = data.LastLost, treasures = data.Treasures.ConvertAll(t => t.id) };
            for (int i = 0; i < w.reagents.Length; i++) { w.reagents[i] = data.Reagents[i].def?.id; w.counts[i] = data.Reagents[i].count; }
            return w;
        }

        /// The run is lost: its 经费 goes (RunState.ReturnToCamp).
        internal void Lose() { deaths++; lastLost = currency; lostTotal += currency; currency = 0; }
    }
}
