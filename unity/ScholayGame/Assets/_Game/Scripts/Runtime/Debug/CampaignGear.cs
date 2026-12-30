using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The campaign bot's fixed gear tier (-campaign-gear 0 / 3 / 5, bot-H-gK), to test 主创 12-22's 「基本没成形就打不动，
    /// 大概成形也能过关」: the whole run is played with the same amount of a chapter's set on, whatever the crates give.
    ///   0  没成形: never more than one set piece of any chapter, so no set's rule is ever lit
    ///   3  三件: the first three pieces of the set of chapter -campaign-gear-set (OwnSet unless given), from the first room on
    ///   5  五件: all five
    /// Everything else is found, chosen and worn as in any other bot run, so the tiers differ by the set alone. A run that
    /// falls loses its gear like a player's; the set comes back with the next room.
    internal static class CampaignGear
    {
        internal static bool Valid(int pieces) => pieces is 0 or 3 or 5;

        /// The set pieces the tier wears: the chapter's, in gear.json's order, those this hero can wear in a solo run.
        internal static List<GearItem> Kit(int pieces, int chapter, string hero)
        {
            var kit = new List<GearItem>();
            foreach (var it in DesignData.Current.gear.items)
                if (kit.Count < pieces && IsSet(it) && it.chapter == chapter && !it.Withheld && GearBag.Fits(it, hero)) kit.Add(it);
            return kit;
        }

        /// The first set whose attribute the route's school takes (符巫姆 智力, 乌斯塔 技艺, 塔吉巴 体能). With chapter 1's (体能) on
        /// everyone, 雅美 and 热烈 could hardly learn their own moves and the tiers measured that (bot runs 12-22).
        internal static int OwnSet(int route)
        {
            string attr = (route / 2) switch { 0 => "int", 1 => "tech", _ => "phys" };
            int first = 0;
            foreach (var it in DesignData.Current.gear.items)
                if (IsSet(it) && it.attr == attr && (first == 0 || it.chapter < first)) first = it.chapter;
            return Mathf.Max(1, first);
        }

        static bool IsSet(GearItem it) => it != null && it.type == "set";
        static GearItem Item(GearPiece p) => DesignData.Current.Item(p.id);

        static int WornOf(GearBag bag, int chapter)
        {
            int n = 0;
            foreach (var p in bag.worn) { var it = Item(p); if (IsSet(it) && it.chapter == chapter) n++; }
            return n;
        }

        /// Whether the bot may pick this piece up at all: not a set piece that would make a set grow.
        internal static bool May(GearBag bag, GearItem it, int pieces, int chapter) =>
            !IsSet(it) || !(pieces > 0 && it.chapter == chapter) && WornOf(bag, it.chapter) == 0;

        /// Bring the bag to the tier: the kit on the hero, set pieces beyond it gone. True when something changed.
        internal static bool Keep(GearBag bag, string hero, int pieces, int chapter)
        {
            int version = GearBag.Version;
            var kit = Kit(pieces, chapter, hero);
            bool InKit(GearPiece p) => kit.Exists(k => k.id == p.id);

            // set pieces beyond the tier: the first worn one of each other chapter stays
            var seen = new HashSet<int>();
            bool Extra(GearPiece p)
            {
                var it = Item(p);
                if (!IsSet(it) || InKit(p)) return false;
                return pieces > 0 && it.chapter == chapter || !seen.Add(it.chapter);
            }
            for (int k = 0; k < bag.worn.Count; k++)
                if (Extra(bag.worn[k]) && bag.TakeOff(k)) { bag.Discard(bag.pack.Count - 1); k = -1; seen.Clear(); }
            for (int k = 0; k < bag.pack.Count; k++)
                if (Extra(bag.pack[k])) { bag.Discard(k); k--; }

            foreach (var it in kit)
            {
                if (bag.IsWorn(it.id)) continue;
                int at = bag.pack.FindIndex(p => p.id == it.id);
                if (at < 0)
                {
                    if (bag.Add(it, hero, "档")) continue;   // it went straight on
                    at = bag.pack.Count - 1;
                }
                // a full trinket or mod row: in place of a piece that is not the kit's
                int replace = bag.worn.FindLastIndex(w => w.slot == it.slot && !InKit(w));
                bag.PutOn(at, hero, replace);
            }
            return GearBag.Version != version;
        }

        /// What is wrong with the bag for this tier; null when it is as asked.
        internal static string Wrong(GearBag bag, string hero, int pieces, int chapter)
        {
            var kit = Kit(pieces, chapter, hero);
            if (kit.Count < pieces) return $"chapter {chapter}'s set has only {kit.Count} piece(s) this hero can wear, not {pieces}";
            foreach (var it in kit) if (!bag.IsWorn(it.id)) return $"{it.id} is not worn";
            foreach (var p in bag.worn)
            {
                var it = Item(p);
                if (!IsSet(it)) continue;
                int most = pieces > 0 && it.chapter == chapter ? pieces : 1, n = WornOf(bag, it.chapter);
                if (n > most) return $"{n} pieces of chapter {it.chapter}'s set are worn, not {most} at most";
            }
            return null;
        }

        /// The attributes the bot's next moves need, as the study board shows a player (12-23): what is learned already keeps
        /// its share; until the first middle move is known, each attribute covers its two cores (主创 12-21 六核门槛) and
        /// the main route's own reach the first middle move, whose other half comes from the next attribute.
        internal static GearAttrs Needs(RunSkillGrowth growth, string hero, int main)
        {
            var used = growth.Used;
            var need = new GearAttrs { i = used.i, t = used.t, p = used.p };
            for (int r = 0; r < RunSkillGrowth.Routes; r++) if (growth.Level(r, 1) > 0 || growth.Level(r, 2) > 0) return need;
            for (int r = 0; r < RunSkillGrowth.Routes; r++)
                if (SkillLoadout.Learnable(hero, r, 0) && growth.Level(r, 0) <= 0)
                {
                    var core = SkillOccupancy.Take(r, 0, 1, out _, out _);
                    for (int x = 0; x < 3; x++) need[x] += core[x];
                }
            var middle = SkillOccupancy.Take(main, 1, 1, out int attr, out double at);
            for (int x = 0; x < 3; x++) need[x] += middle[x];
            if (attr >= 0) need[attr] = System.Math.Max(need[attr], at);
            return need;
        }

        /// How many points a loadout's attributes fall short of `need`.
        internal static double Short(GearAttrs has, GearAttrs need)
        {
            double n = 0;
            for (int x = 0; x < 3; x++) n += System.Math.Max(0, need[x] - has[x]);
            return n;
        }

        /// How many of the kit's pieces a loadout does not wear.
        internal static int Missing(GearLoadout l, List<GearItem> kit)
        {
            int n = kit.Count;
            foreach (var o in l.Worn()) if (kit.Exists(k => k.id == o.item.id)) n--;
            return n;
        }

        /// Whether raising the main core to `level` would take the points the first middle move needs, so the bot waits.
        internal static bool KeepsForMiddle(RunSkillGrowth growth, GearBag bag, string hero, int main, int level)
        {
            if (bag == null) return false;
            var need = Needs(growth, hero, main);
            var has = bag.Attrs();
            int own = SkillOccupancy.Attr(main);
            return need[own] + SkillOccupancy.Take(main, 0, level, out _, out _)[own] > has[own];
        }

        /// The attribute points lying in the backpack, 智力/技艺/体能: clothes, then trinkets and mods (the GEAR rows).
        internal static string PackAttrs(GearBag bag)
        {
            var wear = new GearAttrs();
            var small = new GearAttrs();
            foreach (var o in bag.Pack())
            {
                if (string.IsNullOrEmpty(o.attr)) continue;
                double n = GearMath.PointsOf(DesignData.Current.gear, o);
                if (GearMath.IsWear(o.item.slot)) wear[o.attr] += n; else small[o.attr] += n;
            }
            return $"{wear.i:0}/{wear.t:0}/{wear.p:0} {small.i:0}/{small.t:0}/{small.p:0}";
        }

        /// The worn set pieces by chapter for the GEAR rows, "1x5 3x1"; "-" with none.
        internal static string Sets(GearBag bag)
        {
            var parts = new List<string>();
            for (int c = 1; c <= 7; c++) { int n = WornOf(bag, c); if (n > 0) parts.Add($"{c}x{n}"); }
            return parts.Count > 0 ? string.Join(" ", parts) : "-";
        }
    }
}
