#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Linq;

namespace ScholayGame
{
    /// Phase 3 acceptance (§十): 装备一局一清 and the beaten-boss record. Run by EditorTools.GearSimCheck.
    public static class GearRunClearCheck
    {
        /// 装备一局一清 and 领主装备进掉落池 on a save in memory (no file): a new run at chapter 1 and a fall empty the run's
        /// gear and 经费-side state; the record of beaten bosses' pieces stays.
        public static List<string> Run(out string line)
        {
            var fails = new List<string>();
            void Fail(string f) => fails.Add(f);
            var g = DesignData.Current.gear;
            var piece = g.items.First(it => it.source == "set" || it.type == "set");
            var s = new CampaignState();
            void Fill()
            {
                s.gear ??= new GearBag();
                s.gear.Add(piece, "rhino", "test");
                s.gear.given.Add("story:x");
                s.gear.trinketCap = 1;
                s.gearUnlocked.Remove("boss.test"); s.gearUnlocked.Add("boss.test");
            }
            bool Empty() => s.gear.worn.Count == 0 && s.gear.pack.Count == 0 && s.gear.given.Count == 0 && s.gear.trinketCap == 2;
            Fill();
            bool filled = s.gear.worn.Count + s.gear.pack.Count == 1;
            s.StartMaze(1);
            bool newRun = Empty() && s.gearUnlocked.Contains("boss.test");
            Fill();
            s.StartMaze(2);
            bool kept = !Empty();
            s.Fall();
            bool fell = Empty() && s.gearUnlocked.Contains("boss.test");
            if (!filled || !newRun) Fail("a run starting at chapter 1 does not empty the gear, or loses the boss record");
            if (!kept) Fail("moving on to chapter 2 emptied the gear");
            if (!fell) Fail("a fall does not empty the gear, or loses the boss record");
            line = ($"装备一局一清: chapter 1 start {(newRun ? "clears" : "KEEPS")}, chapter 2 {(kept ? "keeps" : "CLEARS")}, fall {(fell ? "clears" : "KEEPS")}; beaten-boss record kept");
            return fails;
        }

        /// 词条件: eight of them, any chapter, only from challenge rooms' and chests' crates; a second copy raises the one
        /// the hero has (up to maxLv) instead of taking a slot; the worn level scales the effect's number.
        public static List<string> Affixes(out string line)
        {
            var fails = new List<string>();
            var g = DesignData.Current.gear;
            var affixes = g.items.Where(it => it.type == "affix").ToList();
            if (affixes.Count != 8 || affixes.Any(it => it.slot != "mod" || string.IsNullOrEmpty(it.affix) || it.maxLv < 2))
                fails.Add($"expected 8 词条件 on the mod slot with an affix and a max level ({affixes.Count})");
            var unmapped = affixes.Where(it => !GearAffixSource.TryAffix(it.affix, out _)).Select(it => it.id).ToList();
            if (unmapped.Count > 0) fails.Add("词条件 the bullets do not know: " + string.Join(", ", unmapped));
            if (affixes.Select(it => GearAffixSource.TryAffix(it.affix, out var a) ? a : (AmmoAffix)(-1)).Distinct().Count() != AmmoAffixes.All.Length)
                fails.Add("the eight 词条件 should load the eight bullet affixes, one each");
            var drill = affixes.FirstOrDefault(it => it.affix == "pierce");
            var bag = new GearBag();
            bool worn = drill != null && bag.Add(drill, "rhino", "test");
            for (int k = 0; k < 4 && drill != null; k++) bag.Add(drill, "rhino", "test");
            int lv = bag.AffixLevel("pierce");
            if (!worn || lv != drill?.maxLv || bag.worn.Count != 1 || bag.pack.Count != 0 || bag.Loadout().mod[0].lv != lv)
                fails.Add($"a 词条件 found again should level the worn one, not add a piece (worn {worn}, lv {lv}, {bag.worn.Count} worn, {bag.pack.Count} carried)");
            var loadout = new GearLoadout();
            var d = new GearDropper(g, new GearRng(7), "rhino", 1, new GearLearner("rhino"), () => loadout);
            int inBattle = 0, inChest = 0;
            for (int k = 0; k < 400; k++)
            {
                foreach (var o in d.OpenBox(1 + k % 6, "battle", "test").got) if (o.item.type == "affix") inBattle++;
                foreach (var o in d.OpenBox(1 + k % 6, "chest", "test").got) if (o.item.type == "affix") inChest++;
            }
            if (inBattle > 0 || inChest == 0) fails.Add($"词条件 should come from chests, never battle crates (battle {inBattle}, chest {inChest})");
            line = $"词条件: {affixes.Count} pieces; a copy found again levels the worn one to Lv{lv}; in 400 crates battle {inBattle}, chest {inChest}";
            return fails;
        }

        /// 改装格分三类 (主创 12-23): one slot a type, the second after chapters 3 (弹头), 4 (机件) and 5 (弹药), counted from the
        /// voyage's own chapter; a mod goes only into its type's slots; an old save's mods past them land in the backpack.
        public static List<string> Mods(out string line)
        {
            var fails = new List<string>();
            var g = DesignData.Current.gear;
            GearItem It(string id) => DesignData.Current.Item(id);
            int Worn(GearBag b, string type) => b.worn.Count(p => p.slot == "mod" && It(p.id).mod == type);
            var opens = new List<string>();
            for (int done = 0; done <= 6; done++)
            {
                var b = new GearBag { doneForTests = done };
                string caps = string.Join("", g.modTypes.Select(t => b.ModCap(t.id)));   // ammo, tip, part
                opens.Add(caps);
                string want = $"{(done >= 5 ? 2 : 1)}{(done >= 3 ? 2 : 1)}{(done >= 4 ? 2 : 1)}";
                if (caps != want) fails.Add($"mod slots after chapter {done}: {caps}, not {want}");
                foreach (var it in g.items.Where(x => x.slot == "mod" && !x.hold)) b.Add(it, "rhino", "test");
                foreach (var t in g.modTypes) if (Worn(b, t.id) != b.ModCap(t.id)) fails.Add($"after chapter {done}, {Worn(b, t.id)} {t.name} worn in {b.ModCap(t.id)} slots");
            }
            // an old save: six mods worn, three of them 弹药, before chapter 3 is finished
            var old = new GearBag { doneForTests = 2 };
            string[] six = { "mod.ember", "mod.frost", "mod.arc", "mod.drill", "mod.nav", "c1.winch" };
            foreach (var id in six) old.worn.Add(new GearPiece { id = id, q = "elite", slot = "mod", lv = 2 });
            old.worn.Add(new GearPiece { id = "c4.gpu", q = "elite", slot = "mod" });   // 显卡 is a trinket now
            old.RenameOld();
            bool kept = old.worn.Count + old.pack.Count == 7 && six.All(id => old.worn.Concat(old.pack).Any(p => p.id == id && p.lv == 2));
            bool fits = g.modTypes.All(t => Worn(old, t.id) == 1) && old.worn.Any(p => p.id == "c4.gpu" && p.slot == "trinket") && old.pack.All(p => p.slot == "");
            if (!kept || !fits) fails.Add($"an old save's mods: worn {string.Join(" ", old.worn.Select(p => p.id))}, carried {string.Join(" ", old.pack.Select(p => p.id))}");
            if (old.RenameOld()) fails.Add("bringing an old bag up to date twice changes it again");
            // putting one on where its type is full swaps with that type only
            int nav = old.pack.FindIndex(p => p.id == "mod.nav"), ember = old.worn.FindIndex(p => p.id == "mod.ember");
            if (nav < 0 || old.PutOn(nav, "rhino", ember)) fails.Add("a 弹头 took a 弹药's place");
            nav = old.pack.FindIndex(p => p.id == "mod.nav");
            if (nav < 0 || !old.PutOn(nav, "rhino") || Worn(old, "tip") != 1) fails.Add("a 弹头 does not swap with the one worn");
            // the chapter comes from the voyage: in chapter 4, and from chapter 3's interlude on, chapter 3 is finished
            foreach (var (ch, inter, want) in new[] { (3, false, 1), (3, true, 2), (4, false, 2) })
            {
                var s = new CampaignState { chapter = ch, mazeInterlude = inter };
                if (GearMath.ModCap(g, "tip", GearBag.DoneIn(s)) != want) fails.Add($"chapter {ch}{(inter ? " interlude" : "")}: 弹头 slots should be {want}");
            }
            line = $"改装格: slots after chapters 0–6 (弹药 弹头 机件) {string.Join(" ", opens)}; an old save keeps every mod, those past its type's slots in the backpack";
            return fails;
        }
    }
}
#endif
