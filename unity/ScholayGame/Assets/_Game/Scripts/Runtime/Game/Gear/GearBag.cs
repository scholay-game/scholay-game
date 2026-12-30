using System;
using System.Collections.Generic;

namespace ScholayGame
{
    /// One saved piece: the design item's id, its quality now, and where it is worn ("" = in the backpack).
    [Serializable]
    public sealed class GearPiece
    {
        public string id, q, slot, from;
        public int lv;   // a 词条件's level (0 in saves from before: read as 1)
    }

    /// One run's gear (装备一局一清, §三): what the hero wears and carries. Saved in campaign.json with the run, so a run
    /// continued from the save keeps it; emptied when a run starts at chapter 1 and when the party falls.
    /// The slot kinds (gear.json slots, 主创 12-22): head, body, belt, legs, feet (帽衣带裤鞋) in two outfits of which one is
    /// worn, two to four trinkets (the camp's levels open the third and fourth), mods in three types with one or two slots each (GearMath.ModCap).
    /// Qualities: common, elite, epic, legend, and the 传奇's two raises, holy and fallen.
    [Serializable]
    public sealed class GearBag
    {
        /// What is on: the active outfit's five wear pieces, the trinkets and the mods (the two outfits share those).
        public List<GearPiece> worn = new List<GearPiece>();
        /// The other outfit's wear pieces (slot set as worn): gives nothing until Swap puts it on.
        public List<GearPiece> spare = new List<GearPiece>();
        /// Which outfit is on, 0 (A) or 1 (B): the gear page lights that column.
        public int active;
        public List<GearPiece> pack = new List<GearPiece>();
        /// Trinket slots: 2, 3 or 4 by the camp's level when the run started (CampLevels.Trinkets); 1 in old saves after a
        /// devil's deal that took one (金怀表 before 12-18).
        public int trinketCap = 2;

        /// The drop dice (GearDropper): where the run's generator stands (0 = not drawn yet), the PRD counter, and the
        /// desk's learner the 智能掉落 weighs by (its minor route and learned moves; phase 4 replaces it with real learning).
        public uint rng;
        public int prdN;
        public string minor = "";
        public List<string> learned = new List<string>();
        /// Fixed pieces already handed out this run (story room, 食梦貘's gift, boss piece), so a reload does not repeat them.
        public List<string> given = new List<string>();
        /// The merchant room's stall (GearStall): which room it stands in (chapter:cell), its shelves, and how often
        /// the unsold ones were swapped (each swap costs 5 more).
        public string stallRoom = "";
        public List<GearShelf> stall = new List<GearShelf>();
        public int stallSwaps;
        /// What the worn 词条 keep for the rest of the run (GearFx): 赎罪券 used, 架挡's loaded shot, by gear.json id.
        public List<KeyNum> fxRun = new List<KeyNum>();
        /// 古巴水烟's bill on this hero (moved here from CampaignState 12-18 so co-op has one per seat): HP still to take
        /// back, and how much a second (it drains to 1 HP, never below).
        public float hookahDebt, hookahRate;

        /// Bumped on every change in play (not saved): the hero re-reads the attributes when it moves.
        public static int Version;

        /// Ids of pieces that became another (主创 12-21: the four 编号手环 are one now, anyone's). Old saves read the new one.
        /// The old thirty set pieces (主创 12-22) each became the new piece in the same place of the same-numbered set.
        static string Renamed(string id) => id == null ? null : id.StartsWith("c3.band.", StringComparison.Ordinal) ? "c3.band" : Became.TryGetValue(id, out var now) ? now : id;
        static readonly Dictionary<string, string> Became = new Dictionary<string, string>
        {
            ["c2.ledger"] = "set.2.body", ["c2.gloves"] = "set.2.feet", ["c3.camo"] = "set.3.body", ["c4.headset"] = "set.4.head",
            ["c5.speech"] = "set.5.head", ["filler.1.body"] = "set.1.body", ["filler.1.feet"] = "set.1.feet",
            ["filler.2.head"] = "set.2.head", ["filler.3.head"] = "set.3.head", ["filler.3.feet"] = "set.3.feet", ["filler.4.body"] = "set.4.body",
            ["filler.4.feet"] = "set.4.feet", ["filler.5.body"] = "set.5.body", ["filler.5.feet"] = "set.5.feet",
            ["c1.belt"] = "set.1.belt", ["c1.legs"] = "set.1.legs", ["c2.belt"] = "set.2.belt",
            ["c2.legs"] = "set.2.legs", ["c3.belt"] = "set.3.belt", ["c3.legs"] = "set.3.legs", ["c4.belt"] = "set.4.belt",
            ["c4.legs"] = "set.4.legs", ["c5.belt"] = "set.5.belt", ["c5.legs"] = "set.5.legs",
        };
        /// What the old rules kept for the run (活体's growth, 授权's and 誓约's counters, 共生's feed): the new ones have keys of their own.
        static readonly HashSet<string> OldCounts = new HashSet<string> { "rule.3.lv", "rule.3.kills", "rule.6.rooms", "rule.3.feed", "rule.3.eaten", "rule.6.knots", "rule.6.count" };

        /// Pieces that are gone (主创 12-22: 天才班名册, 货签, 圣像碎片, 信号放大器; 12-28: 誓约 and what became it, 安眠药, 病历夹): an old save's are dropped without a word.
        static readonly HashSet<string> Gone = new HashSet<string> { "c1.roster", "c3.label", "c6.shard", "stat.信号放大器",
            "set.6.head", "set.6.body", "set.6.belt", "set.6.legs", "set.6.feet", "c6.textbook", "filler.6.body", "filler.6.feet", "c6.belt", "c6.legs", "gift.3", "gift.4" };

        /// Brings an older bag up to date: pieces that are gone and the elite pods' records out, ids (Renamed), and pieces worn in a slot their item no longer has (the hands slot
        /// went 12-22: its pieces moved to belt, legs, feet and trinket) put where the item goes now, or into the backpack
        /// when that place is taken. True when something changed.
        public bool RenameOld()
        {
            bool changed = false;
            void Fix(List<GearPiece> l) { if (l != null) foreach (var p in l) { var n = Renamed(p.id); if (n != p.id) { p.id = n; if (DesignData.Current?.Item(n) is { type: "set" } it) p.q = it.tier; changed = true; } } }
            spare ??= new List<GearPiece>();
            int dropped = (worn?.RemoveAll(p => Gone.Contains(p.id)) ?? 0) + (pack?.RemoveAll(p => Gone.Contains(p.id)) ?? 0) + spare.RemoveAll(p => Gone.Contains(p.id))
                + (stall?.RemoveAll(s => Gone.Contains(s.id)) ?? 0) + (given?.RemoveAll(g => Gone.Contains(g) || g.StartsWith("elite:", StringComparison.Ordinal)) ?? 0)
                + (fxRun?.RemoveAll(k => k.key == "c6.shard.used" || OldCounts.Contains(k.key)) ?? 0);
            changed |= dropped > 0;
            Fix(worn); Fix(pack); Fix(spare);
            changed |= Reslot(worn, true) | Reslot(spare, false);
            // 改装格分三类 (12-23): mods worn past their own type's slots (old saves) go into the backpack
            int before = worn.Count;
            TrimMods();
            changed |= worn.Count != before;
            if (stall != null) foreach (var s in stall) { var n = Renamed(s.id); if (n != s.id) { s.id = n; if (DesignData.Current?.Item(n) is { type: "set" } it) s.q = it.tier; changed = true; } }
            if (given != null) for (int i = 0; i < given.Count; i++) { var n = Renamed(given[i]); if (n != given[i]) { given[i] = n; changed = true; } }
            if (changed) Version++;
            return changed;
        }

        bool Reslot(List<GearPiece> list, bool on)
        {
            bool changed = false;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                var it = DesignData.Current?.Item(p.id);
                if (it == null || p.slot == it.slot) continue;
                list.RemoveAt(i--);
                changed = true;
                bool free = on ? HasFreeSlot(it) : GearMath.IsWear(it.slot) && !list.Exists(w => w.slot == it.slot);
                if (free) { p.slot = it.slot; list.Insert(++i, p); }
                else { p.slot = ""; pack.Add(p); }
            }
            return changed;
        }

        /// Puts the other outfit on (主创 12-22: not during a fight; the gear page and the host ask CanSwap). The wear pieces
        /// trade places; trinkets and mods stay.
        public void Swap()
        {
            spare ??= new List<GearPiece>();
            var on = worn.FindAll(p => GearMath.IsWear(p.slot));
            worn.RemoveAll(p => GearMath.IsWear(p.slot));
            worn.InsertRange(0, spare);
            spare.Clear();
            spare.AddRange(on);
            active = 1 - active;
            Version++;
            TrimMods();
        }

        public void Clear()
        {
            worn.Clear(); spare ??= new List<GearPiece>(); spare.Clear(); active = 0; pack.Clear(); trinketCap = 2; roomBoost = default;
            rng = 0; prdN = 0; minor = ""; learned ??= new List<string>(); learned.Clear(); given ??= new List<string>(); given.Clear();
            stallRoom = ""; stall ??= new List<GearShelf>(); stall.Clear(); stallSwaps = 0;
            fxRun ??= new List<KeyNum>(); fxRun.Clear();
            hookahDebt = 0; hookahRate = 0;
            Version++;
        }

        /// The run's drop engine on this bag. Call Keep(d) after drawing so the dice and the learner are saved.
        public GearDropper Dropper(string hero, int cycle, uint seed)
        {
            if (rng == 0) rng = seed == 0 ? 0x5EEDu : seed;
            var learner = new GearLearner(hero, null, DesignData.Current.gear.Sim("learnWide", 0) > 0);
            learner.Restore(minor, learned ?? new List<string>());
            learner.Relearn(Attrs(), DesignData.Current.gear.Sim("learnWide", 0));   // the gear may have changed since the last crate
            var d = new GearDropper(DesignData.Current.gear, new GearRng(rng), hero, cycle, learner, Loadout) { prdN = prdN };
            return d;
        }

        public void Keep(GearDropper d)
        {
            rng = d.r.a;
            prdN = d.prdN;
            minor = d.learner.minor ?? "";
            learned = d.learner.LearnedIds();
        }

        static GearDesign G => DesignData.Current.gear;

        internal float RunNum(string key)
        {
            if (fxRun != null) foreach (var k in fxRun) if (k.key == key) return (float)k.value;
            return 0f;
        }

        internal void SetRunNum(string key, float value)
        {
            fxRun ??= new List<KeyNum>();
            foreach (var k in fxRun) if (k.key == key) { k.value = value; return; }
            fxRun.Add(new KeyNum { key = key, value = value });
        }

        internal static GearOwned Own(GearPiece p)
        {
            var it = DesignData.Current.Item(p.id);
            return it == null ? null : new GearOwned(it, p.from ?? "", string.IsNullOrEmpty(p.q) ? it.tier : p.q) { lv = Math.Max(1, p.lv) };
        }

        internal static GearPiece Save(GearOwned o, string slot) => new GearPiece { id = o.item.id, q = o.q, slot = slot, from = o.from, lv = o.lv };

        /// 词条件 the hero wears: each bullet effect and its level (GearAffixSource hands it to the bullets; 0 = not worn).
        /// The numbers per level are the bullets' own (AmmoTuning, tuning keys ammo.*), one place to tune them.
        /// The worn pieces' 挂钩 `k` added up (GearItem.hooks).
        internal float Hook(string k)
        {
            float n = 0f;
            foreach (var p in worn)
            {
                var it = DesignData.Current.Item(p.id);
                if (it?.hooks == null) continue;
                foreach (var h in it.hooks) if (h.key == k) n += (float)h.value;
            }
            // 布甲、轻甲、重甲: every wear piece adds its kind's small gain and price
            foreach (var p in worn)
                if (DesignData.Current.Item(p.id) is { } it && !string.IsNullOrEmpty(it.armour))
                    foreach (var a in G.armours) if (a.id == it.armour) foreach (var h in a.hooks) if (h.key == k) n += (float)h.value;
            return n;
        }

        public int AffixLevel(string affix)
        {
            int best = 0;
            foreach (var p in worn)
            {
                var it = DesignData.Current.Item(p.id);
                if (it != null && it.type == "affix" && it.affix == affix) best = Math.Max(best, Math.Max(1, p.lv));
            }
            return best;
        }


        /// The worn pieces as a loadout (fresh objects each call; pieces whose design item is gone are skipped).
        public GearLoadout Loadout()
        {
            var l = new GearLoadout { done = Done };
            foreach (var p in worn)
            {
                var o = Own(p);
                if (o == null) continue;
                if (GearMath.IsWear(p.slot)) l.Set(p.slot, o);
                else l.List(p.slot)?.Add(o);
            }
            return l;
        }

        public List<GearOwned> Pack()
        {
            var out_ = new List<GearOwned>();
            foreach (var p in pack) { var o = Own(p); if (o != null) out_.Add(o); }
            return out_;
        }

        /// Write a loadout and a backpack back (the drop engine works on GearLoadout, the save keeps pieces).
        public void Store(GearLoadout l, List<GearOwned> backpack)
        {
            worn.Clear();
            foreach (var s in GearLoadout.Wear) { var o = l.Get(s); if (o != null) worn.Add(Save(o, s)); }
            foreach (var o in l.trinket) worn.Add(Save(o, "trinket"));
            foreach (var o in l.mod) worn.Add(Save(o, "mod"));
            pack.Clear();
            foreach (var o in backpack) pack.Add(Save(o, ""));
            Version++;
        }

        /// The attributes from what is worn (and RoomBoost).
        public GearAttrs Attrs()
        {
            var l = Loadout();
            var a = GearMath.AttrsOf(G, l);
            for (int k = 0; k < 3; k++) a[k] += RoomBoost[k];
            return a;
        }

        /// Attribute points for this room only (cleared when the next room starts). No piece gives any since 12-22; the
        /// playtests set it. Kept in the bag so a co-op guest's study board counts them as the host does.
        public GearAttrs roomBoost;
        internal GearAttrs RoomBoost { get => roomBoost; set => roomBoost = value; }
        public List<int> Rules() => GearMath.ActiveRules(Loadout());
        /// Each chapter's set tier now (1, 2, 3 for one, three, five pieces worn), chapters with none left out.
        public SortedDictionary<int, int> RuleTiers()
        {
            var out_ = new SortedDictionary<int, int>();
            foreach (var kv in SetCounts()) { int t = GearMath.TierOf(G, kv.Value); if (t > 0) out_[kv.Key] = t; }
            return out_;
        }
        /// Set pieces worn by chapter (the gear page's 「飞轮 3/5」).
        public SortedDictionary<int, int> SetCounts() => GearMath.SetCounts(Loadout());

        /// Chapters finished in the run this bag belongs to (a chapter counts from its interlude on): read from the voyage,
        /// so a resumed save and every co-op machine agree without a number of their own. The checks set doneForTests.
        internal int Done
        {
            get
            {
                if (doneForTests >= 0) return doneForTests;
                return DoneIn(LanSession.Active ? LanProgress.Campaign : CampaignState.Current);
            }
        }
        internal static int DoneIn(CampaignState s) =>
            s == null ? 0 : Math.Max(0, s.chapter == 0 ? s.nextChapter - 1 : s.mazeInterlude ? s.chapter : s.chapter - 1);
        [NonSerialized] internal int doneForTests = -1;

        /// Slots open now for a mod type (ammo, tip, part): 1 or 2. The gear page draws the rest dark.
        public int ModCap(string type) => GearMath.ModCap(G, type, Done);

        /// How many pieces can be worn now where `it` goes: its slot kind, for a mod its own type's slots.
        public int Cap(GearItem it) => it.slot == "trinket" ? trinketCap : it.slot == "mod" ? ModCap(it.mod) : GearMath.IsWear(it.slot) ? 1 : 0;

        static bool SamePlace(GearPiece worn, GearItem it) => it.SamePlace(DesignData.Current.Item(worn.id));

        int CountWorn(GearItem it) { int n = 0; foreach (var p in worn) if (SamePlace(p, it)) n++; return n; }
        bool HasFreeSlot(GearItem it) => CountWorn(it) < Cap(it);

        /// Only the named hero can wear a hero's piece (编号手环).
        public static bool Fits(GearItem it, string hero) => it != null && (string.IsNullOrEmpty(it.hero) || it.hero == hero);

        /// The backpack's cells: the gear page shows this many, and a full backpack takes no more (按 E 捡, 主创 12-21).
        public const int PackCap = 30;

        /// Whether a new piece `it` would find a place: on the hero (its slot has room), as a higher level of a 词条件 the hero
        /// has, or in a backpack with a free cell.
        public bool HasRoomFor(GearItem it, string hero)
        {
            if (it == null) return false;
            if (it.type == "affix" && (worn.Exists(p => p.id == it.id) || pack.Exists(p => p.id == it.id))) return true;
            if (Fits(it, hero) && HasFreeSlot(it) && !IsWorn(it.id)) return true;
            return pack.Count < PackCap;
        }

        /// A new piece: into the backpack, then on the hero at once when its slot has room. Returns true when worn.
        public bool Add(GearItem it, string hero, string from, string quality = null)
        {
            if (it == null) return false;
            if (it.type == "affix")
            {   // 同一件再拿到就合成升级: a second copy raises the one the hero has instead of taking a slot
                var have = worn.Find(p => p.id == it.id) ?? pack.Find(p => p.id == it.id);
                if (have != null)
                {
                    have.lv = Math.Min(Math.Max(1, have.lv) + 1, Math.Max(1, it.maxLv));
                    Version++;
                    return have.slot == it.slot;
                }
            }
            var piece = new GearPiece { id = it.id, q = quality ?? it.tier, slot = "", from = from, lv = 1 };
            bool wear = Fits(it, hero) && HasFreeSlot(it) && !IsWorn(it.id);
            if (wear) { piece.slot = it.slot; worn.Add(piece); }
            else pack.Add(piece);
            Version++;
            if (wear) TrimMods();
            return wear;
        }

        public bool IsWorn(string id) { foreach (var p in worn) if (p.id == id) return true; return false; }

        /// Take a worn piece off into the backpack.
        public bool TakeOff(int wornIndex)
        {
            if (wornIndex < 0 || wornIndex >= worn.Count) return false;
            var p = worn[wornIndex];
            worn.RemoveAt(wornIndex);
            p.slot = "";
            pack.Add(p);
            Version++;
            TrimMods();
            return true;
        }

        /// Put a backpack piece on. With room in its slot it just goes on; otherwise it takes the place of `replace` (a worn
        /// index of the same slot kind), or of the only piece in a one-piece slot. False when it cannot go on.
        public bool PutOn(int packIndex, string hero, int replace = -1)
        {
            if (packIndex < 0 || packIndex >= pack.Count) return false;
            var p = pack[packIndex];
            var it = DesignData.Current.Item(p.id);
            if (!Fits(it, hero) || IsWorn(p.id)) return false;
            string slot = it.slot;
            if (Cap(it) <= 0) return false;
            if (!HasFreeSlot(it))
            {
                if (replace < 0 && Cap(it) == 1) replace = worn.FindIndex(w => SamePlace(w, it));
                if (replace < 0 || replace >= worn.Count || !SamePlace(worn[replace], it)) return false;
                var old = worn[replace];
                old.slot = "";
                pack.Add(old);
                worn.RemoveAt(replace);
            }
            pack.Remove(p);
            p.slot = slot;
            worn.Add(p);
            Version++;
            TrimMods();
            return true;
        }

        /// The desk's greedy player (gear-sim.ts take): put on each backpack piece where it raises the loadout's 当量 most,
        /// pairing it with a set piece of the same chapter when the pair is worth more, until nothing improves. For the
        /// campaign bot and the developer panel; a player chooses on the gear page. Returns how many pieces went on.
        /// `penalty` is taken off a loadout's 当量 (the campaign bot: attributes its next moves still lack).
        internal int AutoEquip(string hero, System.Func<GearLoadout, double> penalty = null)
        {
            penalty ??= _ => 0;
            var g = G;
            var l = Loadout();
            var backpack = Pack();
            int changed = 0;
            for (bool again = true; again && changed < 32;)
            {
                again = false;
                foreach (var o in backpack.ToArray())
                {
                    if (!Fits(o.item, hero)) continue;
                    var before = l.Worn();
                    var n = GearMath.TryPair(g, l, o, backpack.FindAll(x => Fits(x.item, hero)), hero, trinketCap, penalty);
                    if (n == null) continue;
                    l = n;
                    var now = l.Worn();
                    foreach (var x in now) backpack.Remove(x);
                    foreach (var x in before) if (!now.Contains(x)) backpack.Add(x);
                    changed++;
                    again = true;
                    break;
                }
            }
            if (changed > 0) Store(l, backpack);
            return changed;
        }

        /// What putting o on would make of the loadout's 当量 (the desk's score), for choosing between pieces; the score
        /// as it stands when o would not go on.
        internal double ScoreWith(GearOwned o, string hero)
        {
            var l = Loadout();
            var n = Fits(o.item, hero) ? GearMath.TryEquip(G, l, o, hero, trinketCap, _ => 0) : null;
            return GearMath.ScoreOf(G, n ?? l, hero).total;
        }

        /// Take a backpack piece out for good (sold at the stall, given away in a fun room).
        public bool Discard(int packIndex) => PullFromPack(packIndex) != null;

        /// Take backpack piece `packIndex` out of the bag (丢弃 lays it on the floor: LevelDirector.DropFromPack), or null.
        internal GearOwned PullFromPack(int packIndex)
        {
            if (packIndex < 0 || packIndex >= pack.Count) return null;
            var o = Own(pack[packIndex]);
            pack.RemoveAt(packIndex);
            Version++;
            return o;
        }

        /// Mods past their type's slots go back into the backpack, the last put on first.
        void TrimMods()
        {
            for (int i = worn.Count - 1; i >= 0; i--)
            {
                var p = worn[i];
                if (p.slot != "mod" || DesignData.Current.Item(p.id) is not { } it || CountWorn(it) <= Cap(it)) continue;
                worn.RemoveAt(i);
                p.slot = "";
                pack.Add(p);
                Version++;
            }
        }
    }
}
