using System.Collections.Generic;
using System.Linq;

namespace ScholayGame
{
    /// 趣味房给装备 (gear.json funRooms; the same rules as the desk's run sim, GearSim): what a fun room hands over once it is
    /// played, once a run per room (bag.given "fun:<room id>"). The rooms themselves (the rooms and maze sessions) call these
    /// with how it went; this class only says what the outcome gives. Room ids are gear.json's: c<chapter>.<kind> (c1.lab,
    /// c2.table, c6.trolley …, 第 7 阶段 7f; FunRooms deals them).
    ///   lab: the room's pieces (物理实验室 → 评分尺).
    ///   fish: the room's pieces, and one more of this chapter's general pieces on a good catch.
    ///   table (三门牌桌, and the old gamble): a win gives the room's pieces and one general piece; a loss gives nothing.
    ///   skinner (斯金纳箱): its jackpot gives what a table's win does (the junk the booths pay is the room's own).
    ///   trolley (电车难题): the room's pieces lie on the branch. Left straight on ("straight"), the trolley spares them
    ///          and they are the hero's; thrown to the branch ("branch"), it runs them over and spares the five small
    ///          things on the straight track (经费 and food, the room's own), which is counted (bag.given "trolley:spared:<room>"). The 祝圣 that
    ///          goes with the branch, and the one two refusals owe, are gear-2's GearHoly (PR #183, merged after this one): it looks
    ///          at the room's kind and outcome at the end of Play. This file only keeps the marks.
    ///   db (D.B. 柜台): "tier1".."tier5", signed at that tier. Tier 5 gives the room's devil pieces, tier 4 its own pieces
    ///          (红头文件) in orange like every 4th tier (a set piece is 8 points there, 7 in its own green); nothing else comes from here (the counter lays its prize, LevelDirector.FunPrize, when this
    ///          gives none). No trinket slot is locked: the counter takes max HP instead. "refuse": left without paying,
    ///          counted as a devil deal refused.
    ///   (mendel changes the bag itself, 7f-b; till then it gives what a lab does.)
    ///   devil: taking the deal gives its pieces; a deal that locks a trinket slot (金怀表) takes one away for the run,
    ///          the second worn trinket going to the backpack. Refusing is counted (bag.given "devil:refused:<room>").
    public static class GearFun
    {
        internal const string Key = "fun:", Refused = "devil:refused:", Spared = "trolley:spared:";

        static GearDesign G => DesignData.Current?.gear;

        internal static FunRoom Room(string id) => G?.funRooms?.FirstOrDefault(r => r.id == id);

        /// The fun room a campaign room plays as (the physics lab of chapter 1 is Campaign's "c1lab").
        internal static string OfCampaignRoom(string room) => room switch { "c1lab" => "c1.lab", _ => null };

        internal static bool Played(GearBag bag, string id) => bag != null && bag.given.Contains(Key + id);

        static List<GearItem> Pieces(GearBag bag, string id, string hero, int cycle, bool devil) =>
            G.items.Where(it => !it.Withheld && it.room == id && it.devil == devil && it.source == (devil ? "devil" : "fun") &&
                GearBag.Fits(it, hero) && (it.minCycle == 0 || it.minCycle <= cycle) && !bag.IsWorn(it.id)).ToList();

        /// What room `id` gives for `outcome`: lab "done"; fish "catch" or "miss"; table (gamble) "win" or "lose"; skinner
        /// "jackpot"; trolley "straight" or "branch"; db "tier1".."tier5" or "refuse"; devil "take" or "refuse". Marks the room played; an empty list when it was played already or gives nothing.
        /// The caller lays the pieces on the floor (LevelDirector.LayFunGear) or adds them to the bag.
        internal static List<GearOwned> Play(GearBag bag, string id, string outcome, string hero, int cycle, GearDropper d = null)
        {
            var got = new List<GearOwned>();
            var room = Room(id);
            if (bag == null || room == null || G?.items == null || Played(bag, id)) return got;
            bag.given.Add(Key + id);
            switch (room.kind)
            {
                case "gamble":
                case "table":
                case "skinner":
                    if (outcome != (room.kind == "skinner" ? "jackpot" : "win")) break;
                    got.AddRange(Pieces(bag, id, hero, cycle, false).Select(it => new GearOwned(it, room.name)));
                    var o = d?.General(room.chapter, true, room.name);
                    if (o != null) got.Add(o);
                    break;
                case "trolley":
                    if (outcome == "straight") got.AddRange(Pieces(bag, id, hero, cycle, false).Select(it => new GearOwned(it, room.name)));
                    else bag.given.Add(Spared + id);
                    break;
                case "db":
                    if (outcome == "refuse") { bag.given.Add(Refused + id); break; }
                    if (outcome == "tier5" || outcome == "tier4")
                        got.AddRange(Pieces(bag, id, hero, cycle, outcome == "tier5").Select(it => new GearOwned(it, room.name, outcome == "tier4" ? "legend" : null)));
                    break;
                case "devil":
                    if (outcome != "take") { bag.given.Add(Refused + id); break; }
                    var deal = Pieces(bag, id, hero, cycle, true);
                    got.AddRange(deal.Select(it => new GearOwned(it, room.name)));
                    if (deal.Any(it => it.locksTrinket)) LockTrinket(bag);
                    break;
                case "fish":
                    got.AddRange(Pieces(bag, id, hero, cycle, false).Select(it => new GearOwned(it, room.name)));
                    if (outcome == "catch")
                    {
                        var f = d?.General(room.chapter, false, room.name);
                        if (f != null) got.Add(f);
                    }
                    break;
                default:   // lab, confess
                    got.AddRange(Pieces(bag, id, hero, cycle, false).Select(it => new GearOwned(it, room.name)));
                    break;
            }
            GearHoly.After(bag, room.kind, outcome);   // 祝圣: the trolley's branch, or a refusal that makes it owed
            GearBag.Version++;
            return got;
        }

        /// 恶魔交易的代价：one trinket slot for the rest of the run (never below one). A second worn trinket goes to the backpack.
        internal static void LockTrinket(GearBag bag)
        {
            if (bag.trinketCap <= 1) return;
            bag.trinketCap = 1;
            for (int i = bag.worn.Count - 1, seen = 0; i >= 0; i--)
            {
                if (bag.worn[i].slot != "trinket") continue;
                if (++seen > 1) bag.TakeOff(i);
            }
        }

        /// How many devil deals this run refused (the 圣 path counts them, GearSim refuseHoly).
        internal static int Refusals(GearBag bag) => bag?.given.Count(g => g.StartsWith(Refused, System.StringComparison.Ordinal)) ?? 0;
    }
}
