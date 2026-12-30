#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    /// 祝圣 in the game (GearHoly): the trolley's branch blesses a worn 传奇 at once or not at all; refusals make it owed
    /// until a 传奇 is worn; once a run; the best gain is picked; a raised piece reads its numbers ×1.5 with its cost gone.
    /// Run: tools/unity exec ScholayGame.GearHolyCheck.Run   (prints [Holy] STATUS OK / STATUS FAILED)
    public static class GearHolyCheck
    {
        public static void Run()
        {
            var sb = new StringBuilder();
            int pass = 0, fail = 0;
            void Check(bool ok, string what) { if (ok) pass++; else fail++; sb.AppendLine((ok ? "PASS " : "FAIL ") + what); }
            var data = DesignData.Current;
            const string hero = "rhino";
            GearBag Fresh(params string[] ids)
            {
                var b = new GearBag();
                foreach (var id in ids) b.Add(data.Item(id), hero, "检查");
                return b;
            }
            string Q(GearBag b, string id) { foreach (var p in b.worn) if (p.id == id) return p.q; return null; }

            // the trolley's branch with a 传奇 worn: blessed now, once
            var bag = Fresh("boss.1.咒茧斗篷");
            GearFun.Play(bag, "c6.trolley", "branch", hero, 1);
            var got = GearHoly.Settle(bag, hero);
            Check(got != null && Q(bag, "boss.1.咒茧斗篷") == "holy" && bag.given.Contains(GearHoly.Used),
                $"trolley branch with 咒茧斗篷 worn: it turns 圣堂 ({Q(bag, "boss.1.咒茧斗篷")})");
            Check(GearHoly.Settle(bag, hero) == null, "a second settle does nothing");
            bag.given.Add(GearHoly.Try);
            bag.Add(data.Item("boss.2.遮光墨镜"), hero, "检查");
            Check(GearHoly.Settle(bag, hero) == null && Q(bag, "boss.2.遮光墨镜") == "legend", "once a run: a second trolley blesses nothing");

            // the trolley's branch with none worn: nothing, and nothing owed later
            bag = Fresh("c1.badge");
            GearFun.Play(bag, "c6.trolley", "branch", hero, 1);
            Check(GearHoly.Settle(bag, hero) == null && !bag.given.Contains(GearHoly.Try), "trolley branch with no 传奇 worn: nothing, the try is spent");
            bag.Add(data.Item("boss.1.咒茧斗篷"), hero, "检查");
            Check(GearHoly.Settle(bag, hero) == null && Q(bag, "boss.1.咒茧斗篷") == "legend", "a 传奇 worn after it is not blessed (as the sim)");

            // straight on: nothing
            bag = Fresh("boss.1.咒茧斗篷");
            GearFun.Play(bag, "c6.trolley", "straight", hero, 1);
            Check(GearHoly.Settle(bag, hero) == null, "trolley left straight on: no blessing");

            // refusals: one is not enough; the second makes it owed; paid when a 传奇 is worn
            bag = Fresh("c1.badge");
            bag.given.Add(GearFun.Refused + "c1.db");
            GearHoly.After(bag, "db", "refuse");
            Check(!bag.given.Contains(GearHoly.Owed), "one refusal: not owed yet");
            bag.given.Add(GearFun.Refused + "c2.db");
            GearHoly.After(bag, "db", "refuse");
            Check(bag.given.Contains(GearHoly.Owed) && GearHoly.Settle(bag, hero) == null && bag.given.Contains(GearHoly.Owed),
                "two refusals with no 传奇 worn: owed, and it waits");
            bag.Add(data.Item("boss.6.石像护腕"), hero, "检查");
            got = GearHoly.Settle(bag, hero);
            Check(got != null && Q(bag, "boss.6.石像护腕") == "holy" && !bag.given.Contains(GearHoly.Owed), "the owed blessing lands on the 传奇 worn next");

            // two 传奇 worn: the one that gains most
            bag = Fresh("boss.1.咒茧斗篷", "devil.1");
            var g = data.gear;
            double gainA = GearMath.WorthOf(g, data.Item("boss.1.咒茧斗篷"), hero, "holy") - GearMath.WorthOf(g, data.Item("boss.1.咒茧斗篷"), hero, "legend");
            double gainB = GearMath.WorthOf(g, data.Item("devil.1"), hero, "holy") - GearMath.WorthOf(g, data.Item("devil.1"), hero, "legend");
            string want = gainB > gainA ? "devil.1" : "boss.1.咒茧斗篷";
            GearFun.Play(bag, "c6.trolley", "branch", hero, 1);
            got = GearHoly.Settle(bag, hero);
            Check(got != null && got.id == want, $"two 传奇 worn: {got?.id} blessed, the bigger gain ({gainA:0.0} / {gainB:0.0})");

            // the numbers: effect ×1.5, the 生命上限 cost gone; a wait shorter; 堕落 doubles both
            Check(Mathf.Approximately(GearHoly.Scaled("aspd", 20, "holy"), 30) && GearHoly.Scaled("hp", -20, "holy") == 0f &&
                  Mathf.Approximately(GearHoly.Scaled("still", 1, "holy"), 1f / 1.5f) && Mathf.Approximately(GearHoly.Scaled("hp", -20, "fallen"), -40) &&
                  GearHoly.Scaled("aspd", 20, "legend") == 20f,
                "numbers: 圣堂 aspd 20→30, hp −20→0, still 1→0.67; 堕落 hp −20→−40; 传奇 unchanged");

            Debug.Log("[Holy]\n" + sb + $"[Holy] STATUS {(fail == 0 ? "OK" : "FAILED")} ({pass} pass, {fail} fail)");
        }
    }
}
#endif
