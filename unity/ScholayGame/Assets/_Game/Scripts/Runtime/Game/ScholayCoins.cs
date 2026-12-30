using UnityEngine;

namespace ScholayGame
{
    /// 肖莱币 (第三张清单第 8 条; 肖莱币推演): paid into this machine's camp.json as a run goes, spent at the old meerkat chief.
    /// Reaching chapter c pays coinPerChapter × c, a chapter's lord beaten pays coinBoss, and coinFirstKill more the
    /// first time this machine beats that lord (gear.json sim: 6 / 15 / 30). Each machine watches the campaign it sees
    /// (the host's in co-op), so every player is paid in their own save and nothing travels between machines. A run is
    /// paid once: loading the same run again pays nothing more.
    internal static class ScholayCoins
    {
        internal static int Balance => CampSave.Current.coins;

        static int Per => Mathf.RoundToInt((float)DesignData.Current.gear.Sim("coinPerChapter", 6));
        static int Lord => Mathf.RoundToInt((float)DesignData.Current.gear.Sim("coinBoss", 15));
        static int FirstKill => Mathf.RoundToInt((float)DesignData.Current.gear.Sim("coinFirstKill", 30));

        /// Spend `price` if there is that much. False (nothing spent) when there is not.
        internal static bool Spend(int price)
        {
            var c = CampSave.Current;
            if (price < 0 || c.coins < price) return false;
            c.coins -= price;
            CampSave.Save();
            return true;
        }

        /// Developer panel and checks.
        internal static void Set(int coins) { CampSave.Current.coins = Mathf.Max(0, coins); CampSave.Save(); }

        /// Look at the campaign and pay what the run has earned since the last look (LevelDirector.Update, every machine).
        internal static void Watch(CampaignState s)
        {
            if (s == null || s == LanMenu.CampPractice || !s.CarriesGear || s.mazeSeed == 0) return;
            var c = CampSave.Current;
            bool dirty = false;
            if (c.runSeed != s.mazeSeed || c.runPlaythrough != s.playthrough)
            {   // a new run
                c.runSeed = s.mazeSeed; c.runPlaythrough = s.playthrough;
                c.runChapter = 0; c.runLords = 0; c.runLordIds.Clear();
                dirty = true;
            }
            int chapter = Mathf.Clamp(s.chapter, 0, Campaign.Chapters.Length);
            while (c.runLordIds.Count < chapter) c.runLordIds.Add("");
            if (chapter >= 1 && !string.IsNullOrEmpty(s.bossPick) && c.runLordIds[chapter - 1] != s.bossPick)
            {
                c.runLordIds[chapter - 1] = s.bossPick;
                dirty = true;
            }
            for (int ch = c.runChapter + 1; ch <= chapter; ch++)
            {
                Pay(c, Per * ch, $"reached chapter {ch}");
                c.runChapter = ch; dirty = true;
            }
            // a chapter's lord is down once its interlude shows, or once a later chapter does
            // (the sixth has no interlude: the final after it does)
            int lordsDown = s.mazeInterlude || s.chapter > Campaign.Chapters.Length ? chapter : chapter - 1;
            for (int ch = c.runLords + 1; ch <= lordsDown; ch++)
            {
                string id = ch - 1 < c.runLordIds.Count && c.runLordIds[ch - 1] != "" ? c.runLordIds[ch - 1] : "c" + ch;
                bool first = !c.firstKills.Contains(id);
                if (first) c.firstKills.Add(id);
                Pay(c, Lord + (first ? FirstKill : 0), $"beat chapter {ch}'s lord {id}{(first ? " for the first time" : "")}");
                c.runLords = ch; dirty = true;
            }
            if (dirty) CampSave.Save();
        }

        static void Pay(CampSave c, int coins, string why)
        {
            c.coins += coins;
            Debug.Log($"[Coins] +{coins} ({why}): {c.coins}");
        }
    }
}
