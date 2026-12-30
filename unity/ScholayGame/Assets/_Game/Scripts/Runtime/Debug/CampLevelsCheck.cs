#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 营地等级 without a scene change (?a=camplevels, and the co-op scenario's start): an old camp.json reads as level 1 with
    /// what it had, the prices and the areas are the table's, the start crate's colour, the marked room is a reward room and the
    /// same for the same run. This machine's own camp.json is put back.
    internal static class CampLevelsCheck
    {
        const string Old = "{\"version\":1,\"scopeLevel\":1,\"coins\":193,\"runSeed\":3606732967,\"runPlaythrough\":2,\"runChapter\":1,\"runLords\":0,\"runLordIds\":[\"\"],\"firstKills\":[\"c1\",\"prince\"]}";

        internal static string Run()
        {
            var bad = new List<string>();
            void Check(bool ok, string what) { if (!ok) bad.Add(what); Debug.Log($"[CampLevels] {(ok ? "ok" : "FAIL")} {what}"); }

            string kept = System.IO.File.Exists(CampSave.Path) ? System.IO.File.ReadAllText(CampSave.Path) : null;
            try
            {
                System.IO.File.WriteAllText(CampSave.Path, Old);
                CampSave.Forget();
                var c = CampSave.Current;
                Check(CampLevels.Level == 1 && c.coins == 193 && ScopeUpgrade.Bought == 1 && c.firstKills.Count == 2 && c.gearSeen.Count == 0, "an old camp.json reads as level 1 with its coins, scope and first kills");
                string opened = "";
                for (int n = 1; n <= CampLevels.Max; n++)
                {
                    CampLevels.Level = n;
                    opened += $"{n}:" + (CampLevels.Open("I") ? "I" : "") + (CampLevels.Open("E") ? "E" : "") + (CampLevels.Open("D") ? "D" : "") + (CampLevels.Open("C") ? "C" : "") + (CampLevels.Open("O") ? "O" : "") + " ";
                }
                Check(opened == "1: 2:I 3:IE 4:IE 5:IED 6:IEDCO ", "the areas open by level: " + opened);
                string prices = "";
                for (int n = 2; n <= CampLevels.Max; n++) prices += CampLevels.PriceOf(n) + " ";
                Check(prices == "100 200 300 400 500 ", "the prices: " + prices);
                Check(CampLevels.StartCrate(3) == -1 && CampLevels.StartCrate(4) == 1 && CampLevels.StartCrate(5) == 1 && CampLevels.StartCrate(6) == 2, "the start crate: none, green from 4, purple at 6");
                CampSave.Forget();
                Check(CampLevels.Level == 6, "the level is kept in the file");
            }
            finally
            {
                if (kept != null) System.IO.File.WriteAllText(CampSave.Path, kept); else System.IO.File.Delete(CampSave.Path);
                CampSave.Forget();
            }

            int marked = 0, wrong = 0;
            var kinds = new HashSet<string>();
            for (uint seed = 1; seed <= 60; seed++)
                for (int ch = 1; ch <= Campaign.Chapters.Length; ch++)
                {
                    if (DesignData.Current.Chapter(ch) == null) continue;
                    var a = new CampaignState { chapter = ch, mazeSeed = seed * 7919u, playthrough = 1 };
                    var b = new CampaignState { chapter = ch, mazeSeed = seed * 7919u, playthrough = 1 };
                    if (a.MazeMarked == "") { wrong++; continue; }
                    string code = a.Dealt.types[a.MazeMarked];
                    kinds.Add(code);
                    if (a.MazeMarked != b.MazeMarked || (code != "宝" && code != "补" && code != "挑")) wrong++; else marked++;
                }
            Check(wrong == 0 && marked > 0, $"a reward room is marked in {marked} dealt chapters ({string.Join(" ", kinds)}), the same for the same run; {wrong} wrong");
            // the crates the scope shows: by the desk's odds, none for the boss room (its chest goes by the 表现), the same when asked again
            var n4 = new int[4]; int low = 0, moved = 0, seats = 0;
            for (uint seed = 1; seed <= 400; seed++)
            {
                var a = new CampaignState { chapter = 1, mazeSeed = seed * 104729u, playthrough = 1 };
                int q = CampLevels.RoomCrate(a, "1,4", "battle", -1);
                n4[q]++;
                if (q != CampLevels.RoomCrate(a, "1,4", "battle", -1)) moved++;
                foreach (var t in a.Dealt.types) if (t.Value == "王" && CampLevels.RoomCrate(a, t.Key, -1) != -1) low++;
                if (CampLevels.RoomCrate(a, "1,4", "battle", 1) != CampLevels.RoomCrate(a, "1,4", "battle", 2)) seats++;
            }
            Check(n4[0] > 180 && n4[0] < 260 && n4[1] > 100 && n4[1] < 180 && n4[2] > 15 && n4[2] < 60 && low == 0 && moved == 0 && seats > 100,
                $"400 fight rooms' crates {string.Join("/", n4)} (desk 55/35/9/1 %), {low} boss rooms with a colour told ahead, {moved} changed, {seats} differ between two seats");
            var l4 = new int[4];
            for (uint seed = 1; seed <= 400; seed++) l4[CampLevels.LanStartCrate(seed * 104729u, (int)(seed % 4))]++;
            Check(System.Array.TrueForAll(l4, x => x > 65 && x < 135), $"400 co-op start crates {string.Join("/", l4)}, all colours alike");
            return bad.Count == 0 ? "PASS" : "FAIL: " + string.Join("; ", bad);
        }
    }
}
#endif
