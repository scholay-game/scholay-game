using System.Linq;

namespace ScholayGame
{
    /// 祝圣 (第四十五、四十九段): a 传奇 the hero wears is raised to 圣堂 (holy), once a run. Its 词条 work ×1.5 and its cost
    /// is gone (gear.json ascend; GearFx.N reads the piece through Scaled). Two ways in, as in the sim (gear-sim.ts ascend):
    ///   电车难题 thrown to the branch (GearFun "branch"): the best 传奇 worn now is blessed; with none worn, nothing.
    ///   恶魔交易 refused refuseHoly times (D.B. 柜台 or a devil room, GearFun.Refusals): owed until a 传奇 is worn.
    /// The bag keeps it (given "holy:…"): it outlasts rooms and saves. Settled where the hero's gear is applied
    /// (PlayerController.ApplyGearStats), on the machine that owns the bag.
    internal static class GearHoly
    {
        internal const string Used = "holy:used", Owed = "holy:owed", Try = "holy:try";
        static GearDesign G => DesignData.Current?.gear;

        /// GearFun.Play, after a room's outcome: the trolley thrown to the branch tries at once; a refusal may make it owed.
        internal static void After(GearBag bag, string kind, string outcome)
        {
            if (bag == null || bag.given.Contains(Used)) return;
            if (kind == "trolley" && outcome == "branch" && !bag.given.Contains(Try)) bag.given.Add(Try);
            if (outcome == "refuse" && !bag.given.Contains(Owed) && GearFun.Refusals(bag) >= (int)(G?.Sim("refuseHoly", 2) ?? 2)) bag.given.Add(Owed);
        }

        /// The blessing due now, if any: the 传奇 raised (its piece), or null. A trolley's try is spent either way; a debt
        /// from refusals waits for a 传奇.
        internal static GearPiece Settle(GearBag bag, string hero)
        {
            if (bag == null || bag.given.Contains(Used)) return null;
            bool tried = bag.given.Remove(Try);
            if (!tried && !bag.given.Contains(Owed)) return null;
            var p = Raise(bag, hero, "holy");
            if (p == null) return null;
            bag.given.Remove(Owed);
            bag.given.Add(Used);
            return p;
        }

        /// Raise the worn 传奇 that gains most from `to` (holy / fallen, among its item's ascend); null when none can.
        internal static GearPiece Raise(GearBag bag, string hero, string to)
        {
            var g = G;
            if (bag == null || g == null) return null;
            GearPiece best = null;
            double gain = double.NegativeInfinity;
            foreach (var p in bag.worn)
            {
                var it = DesignData.Current.Item(p.id);
                string q = string.IsNullOrEmpty(p.q) ? it?.tier : p.q;
                if (it == null || q != "legend" || it.ascend == null || !it.ascend.Contains(to)) continue;
                double d = GearMath.WorthOf(g, it, hero, to) - GearMath.WorthOf(g, it, hero, q);
                if (d > gain) { gain = d; best = p; }
            }
            if (best == null) return null;
            best.q = to;
            GearBag.Version++;
            return best;
        }

        /// A 词条 number of a piece at quality `q`: 圣堂 ×worth (1.5) with its cost gone, 堕落 ×worth (2) cost and all.
        /// A cost is a negative 生命上限 (hp); still / again / scale are better smaller (a wait, a cooldown, the slow-motion
        /// scale), so they are divided instead.
        internal static float Scaled(string key, float value, string q)
        {
            if (q != "holy" && q != "fallen") return value;
            double worth = 1;
            if (G?.ascend != null) foreach (var a in G.ascend) if (a.quality == q) worth = a.worth;
            if (worth <= 0) worth = q == "holy" ? 1.5 : 2;
            if (key == "hp" && value < 0) return q == "holy" ? 0f : (float)(value * worth);
            if (key == "hurt") return q == "holy" ? 0f : (float)(value * worth);   // more damage taken: a cost too
            if (key == "window") return value;   // seconds a catch counts as 精准, not a bonus on them
            if (key == "still" || key == "again" || key == "scale") return (float)(value / worth);
            return (float)(value * worth);
        }
    }
}
