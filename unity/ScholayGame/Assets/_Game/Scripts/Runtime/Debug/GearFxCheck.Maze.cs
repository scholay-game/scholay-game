#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // The pieces on the maze, its scope, the vote and learning (GearMaze.cs): 空白支票; what drops and what does not; older saves.
    public sealed partial class GearFxCheck
    {
        /// The raised scope's drawn things of a name (under the room `cell`, or anywhere), after it has drawn again.
        static List<Transform> OnScope(string name, string cell = null)
        {
            var found = new List<Transform>();
            var map = MazeMiniMap.Shown;
            if (!map) return found;
            map.Rebuild();
            foreach (var t in map.Big.GetComponentsInChildren<Transform>(true))
                if (t.name == name && (cell == null || t.parent && t.parent.name == cell)) found.Add(t);
            return found;
        }

        IEnumerator MazeChecks()
        {
            var s = CampaignState.Current;
            var kept = JsonUtility.ToJson(s.Layout);
            void Restore() { var l = JsonUtility.FromJson<MazeLayout>(kept); l.Fix(); s.SetLayout(l); }
            void Forget() { s.Layout.pending = ""; s.Layout.pendingCell = ""; }

            // a drop at either end of the room is taken without stepping into a side door (it would walk the hero out)
            Check(GearField.TakenClearOfDoors(GearField.KeepX(-1000f)) && GearField.TakenClearOfDoors(GearField.KeepX(1000f)),
                $"掉落：最靠边的也在侧门外够得着（{GearField.KeepX(-1000f):0.0} 到 {GearField.KeepX(1000f):0.0}）");

            // 按 E 捡 (主创 12-21): a piece on the floor stays under a hero who walks onto it; E takes it; a full backpack
            // takes nothing, and the prompt over the hero has no key then
            {
                Clean(); yield return null;
                var floor = level.GearFloorNow();
                var item = DesignData.Current.Item("filler.1.head");
                var lying = new GearOwned(item, "检查");
                floor.Lay(new List<GearOwned> { lying }, Hero.Body.x + 1.5f, Hero.Body.depth);
                yield return Frames(2);
                var spot = floor.Where(lying).Value;
                Hero.Teleport(spot.x, spot.y, 1f);
                yield return new WaitForSeconds(.4f);
                bool stayed = floor.Where(lying) != null && Bag.pack.Count + Bag.worn.Count == 0;
                bool shown = NpcConversation.FloorPiece == lying && NpcConversation.FloorPieceMine && NpcConversation.FloorPieceRoom;
                bool took = floor.TakeAt(Hero) && floor.Where(lying) == null && Bag.worn.Count + Bag.pack.Count == 1;
                Check(stayed && shown && took, $"按 E 捡：走上去不捡（{stayed}），头上是它的提示（{shown}），按 E 进包（{took}）");
                while (Bag.pack.Count < GearBag.PackCap) Bag.Add(item, Hero.Def.id, "检查");   // the head is worn: these go into the pack
                var more = new GearOwned(item, "检查");
                floor.Lay(new List<GearOwned> { more }, Hero.Body.x, Hero.Body.depth);
                yield return Frames(3);
                bool noKey = NpcConversation.FloorPiece == more && !NpcConversation.FloorPieceRoom && !GearField.Prompt(more, true, false).StartsWith("E ");
                int packed = Bag.pack.Count;
                bool refused = floor.TakeAt(Hero) && floor.Where(more) != null && Bag.pack.Count == packed;
                Check(noKey && refused, $"背包满 {GearBag.PackCap} 格：提示没有键（{noKey}），按 E 不捡（{refused}）");
                Clean(); yield return null;
                if (floor.Where(more) is { } m) { Hero.Teleport(m.x, m.y, 1f); yield return Frames(2); floor.TakeAt(Hero); }
                Clean(); yield return null;
            }

            // 空白支票: this room opens a door toward the picked room beside it, once a chapter
            Clean(); Forget(); yield return As(3); Forget();
            Wear("devil.5");
            string here = s.MazeCell, written = null;
            foreach (var c in GearMaze.ChequeRooms(s))
            {
                GearMaze.Act(c);
                if (s.Layout.pending != "") { written = c; break; }
            }
            bool openBefore = written != null && s.MazeCorridorOpen(s.Layout, here, written);
            bool once = !GearMaze.CanWrite(s);
            bool changed = written != null && level.RunMazeShift(s.Layout.pending, out _);
            Check(changed && once && !openBefore && s.MazeCorridorOpen(s.Layout, here, written), $"空白支票：这间房（{here}）朝 {written} 开了一道门，本章只能写一次（{once}）");
            Restore();
            level.ShowMazeShift();   // the doors as they were

            // what the lead holds back is in no drop and on no shelf; a solo run gives no co-op piece either, a co-op run does
            var held = DesignData.Current.gear.items.Where(i => i.hold || i.coop).Select(i => i.id).ToHashSet();
            int seen = 0, slipped = 0;
            foreach (string hero in new[] { "rhino", "gorilla", "giraffe", "zebra" })
                foreach (int cycle in new[] { 1, 3 })
                    for (uint n = 1; n <= 30; n++)
                    {
                        var d = new GearDropper(DesignData.Current.gear, new GearRng(n * 104729u), hero, cycle, new GearLearner(hero, null, false), () => new GearLoadout());
                        for (int ch = 1; ch <= 6; ch++)
                        {
                            foreach (var room in new[] { "battle", "challenge", "chest", "boss" })
                                foreach (var o in d.OpenBox(ch, room, "检查").got) { seen++; if (held.Contains(o.item.id)) slipped++; }
                            if (d.General(ch, true, "商店", "plain") is { } shelf) { seen++; if (held.Contains(shelf.item.id)) slipped++; }
                        }
                    }
            // every seat's mine start crate (each colour) and shelves, stocked a few times over
            int mine = 0;
            foreach (string hero in new[] { "rhino", "gorilla", "giraffe", "zebra" })
                for (int seat = 0; seat < 4; seat++)
                    for (int ch = 1; ch <= 6; ch++)
                    {
                        var bag = new GearBag();
                        for (int colour = 0; colour < GearField.Colours.Length; colour++)
                        {
                            var d = bag.Dropper(hero, 3, (uint)(ch * 7919 + seat * 104729 + 1));
                            foreach (var o in d.OpenBox(ch, "battle", "营地", colour: colour).got) { mine++; if (held.Contains(o.item.id)) slipped++; }
                            bag.Keep(d);
                        }
                        for (int k = 0; k < 8; k++)
                        {
                            StallTrade.Open(bag, $"检查:{ch}:{k}", hero, ch, 2, seat);
                            foreach (var shelf in bag.stall) if (!string.IsNullOrEmpty(shelf.id)) { mine++; if (held.Contains(shelf.id)) slipped++; }
                        }
                    }
            // an animal's gift, every chapter
            for (uint n = 1; n <= 200; n++)
                for (int ch = 1; ch <= 6; ch++)
                    if (CagedPupils.Draw(new GearBag(), "rhino", n * 7919u, ch, 3, "0,0", 0) is { } gift) { seen++; if (held.Contains(gift.item.id)) slipped++; }
            foreach (var room in DesignData.Current.gear.funRooms)
                foreach (var outcome in new[] { "win", "straight", "catch", "jackpot", "done", "tier4" })
                {
                    Clean();
                    var d = Bag.Dropper(Hero.Def.id, 3, 7u);
                    foreach (var o in GearFun.Play(new GearBag(), room.id, outcome, Hero.Def.id, 3, d)) { seen++; if (held.Contains(o.item.id)) slipped++; }
                }
            Check(seen > 1000 && mine > 2000 && slipped == 0 && held.Count == 0,
                $"先不掉落的 {held.Count} 件：掉落、货架、趣味房共 {seen} 件，各座位的开局箱和货架 {mine} 件，里面出现 {slipped} 次");
            GearItem.CoopDrops = true;
            try
            {
                var d = new GearDropper(DesignData.Current.gear, new GearRng(7919u), "rhino", 1, new GearLearner("rhino", null, false), () => new GearLoadout());
                var db = GearFun.Play(new GearBag(), "c2.db", "tier5", "rhino", 1, d).Select(o => o.item.id).ToList();
                GearItem.CoopDrops = false;
                var dbSolo = GearFun.Play(new GearBag(), "c2.db", "tier5", "rhino", 1, d).Select(o => o.item.id).ToList();
                Check(DesignData.Current.Item("devil.2").solo && !db.Contains("devil.2") && dbSolo.Contains("devil.2"),
                    $"金怀表：联机局 D.B. 柜台第 5 档不给（给了 {db.Count} 件），单人局给");
            }
            finally { GearItem.CoopDrops = null; }
            var band = DesignData.Current.Item("c3.band");
            Check(band != null && !band.Withheld && band.use == "" && band.type == "solo" && band.slot == "trinket" && band.source == "story" &&
                  new[] { "rhino", "gorilla", "giraffe", "zebra" }.All(h => GearBag.Fits(band, h)) &&
                  DesignData.Current.gear.items.All(i => !i.id.StartsWith("c3.band.")), "编号手环：一只，谁都能戴，能掉落，只有属性，饰品独件（12-22）");
            // an older save's four bands read as the one
            var old = new GearBag();
            old.worn.Add(new GearPiece { id = "c3.band.gorilla", q = "epic", slot = "hands" });
            old.pack.Add(new GearPiece { id = "c3.band.zebra", q = "epic", slot = "hands" });
            old.given.Add("c3.band.rhino");
            Check(old.RenameOld() && old.worn[0].id == "c3.band" && old.worn[0].slot == "trinket" && old.pack[0].id == "c3.band" && old.given[0] == "c3.band" && !old.RenameOld(),
                "编号手环：旧存档里的四只读档时换成新的那只，戴在手上的挪到饰品格");
            // 12-22: pieces that are gone and the elite pods' records drop out of an older save
            var lost = new GearBag();
            foreach (var id in new[] { "c1.roster", "c3.label", "c6.shard", "stat.信号放大器", "c1.ruler" }) lost.pack.Add(new GearPiece { id = id, q = "epic", slot = "" });
            lost.worn.Add(new GearPiece { id = "c6.shard", q = "elite", slot = "mod" });
            lost.given.Add("elite:1:take"); lost.given.Add("c1.roster"); lost.given.Add("camp:start"); lost.SetRunNum("c6.shard.used", 1);
            Check(lost.RenameOld() && lost.worn.Count == 0 && lost.pack.Count == 1 && lost.pack[0].id == "c1.ruler" && lost.given.Count == 1 && lost.RunNum("c6.shard.used") == 0 && !lost.RenameOld(),
                "旧存档里的名册、货签、圣像碎片、信号放大器和精英舱记录：读档时直接去掉，别的不动");
            // 装备格重排 (12-22): an older save's hands pieces go where their item is now, or into the backpack when that is taken
            var hands = new GearBag();
            hands.worn.Add(new GearPiece { id = "c1.ruler", q = "elite", slot = "hands" });
            hands.worn.Add(new GearPiece { id = "c5.legs", q = "elite", slot = "legs" });
            hands.worn.Add(new GearPiece { id = "filler.2.hands", q = "common", slot = "hands" });
            // 12-22: the old thirty set pieces each read as the new piece in the same place, and the old rules' counts go
            var sets = new GearBag();
            var was = new[] { "c2.ledger", "c4.headset", "filler.1.feet", "c6.legs", "c2.gloves" };
            var now = new[] { "set.2.body", "set.4.head", "set.1.feet", "set.2.feet" };
            foreach (var id in was) sets.pack.Add(new GearPiece { id = id, q = "elite", slot = "" });
            sets.worn.Add(new GearPiece { id = "c5.belt", q = "elite", slot = "belt" });
            sets.stall.Add(new GearShelf { id = "c3.camo", q = "elite" });
            sets.SetRunNum("rule.3.lv", 3f); sets.SetRunNum("rule.3.feed", 9f); sets.SetRunNum("devil.6", 1f);
            Check(sets.RenameOld() && sets.pack.Select(p => p.id).SequenceEqual(now) && sets.pack.All(p => p.q == "epic") && sets.worn[0].id == "set.5.belt" && sets.worn[0].slot == "belt"
                  && sets.stall[0].id == "set.3.body" && sets.RunNum("rule.3.lv") == 0f && sets.RunNum("rule.3.feed") == 0f && sets.RunNum("devil.6") == 1f && !sets.RenameOld() && now.All(id => DesignData.Current.Item(id) != null),
                "旧存档的套装件：读档时换成新套装同一格的那件，第六套的直接去掉，活体、共生的旧计数清掉，赎罪券用过的还算用过");
            Check(hands.RenameOld() && hands.worn.Exists(p => p.id == "c1.ruler" && p.slot == "belt") && hands.worn.Exists(p => p.id == "set.5.legs" && p.slot == "legs")
                  && hands.pack.Exists(p => p.id == "filler.2.hands" && p.slot == "") && hands.spare.Count == 0 && !hands.RenameOld(),
                "旧存档：手上的评分尺挪到腰，围裙的腿上已有东西就进背包");
            Clean(); Restore();
            if (MazeMiniMap.Shown) MazeMiniMap.Shown.Rebuild();
        }
    }
}
#endif
