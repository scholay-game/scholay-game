using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 第 7 阶段 7f 趣味房: the play a quiet 「趣」 room holds (FunRooms, FunPlay), and what the plays give. Each hero gets
    /// its own: by its own bag and dice (each co-op seat its own, as a cleared room gives), laid where only it can take it.
    public partial class LevelDirector
    {
        FunPlay fun;
        internal FunPlay Fun => fun;
        /// Checks (LanPlaytest fun): the seat the last gift of a fun room was laid for (-1 solo, -2 none yet), how many.
        internal int FunLaidSeat { get; private set; } = -2;
        internal int FunLaidCount { get; private set; }

        /// A 「趣」 cell played as a quiet room: the play the deal gave it, on every machine. Not on a revisit (played), in
        /// the third playthrough's hidden area, or in the room of chapter 4's Turing test (MazeTuring). Every room first
        /// settles the D.B. counters left without paying (FunCounter.Settle, the judge).
        void BeginFunRoom(CampaignState s)
        {
            FunKind? kind = null;
            if (Node.kind == NodeKind.Curio && !Node.revisit && Node.chapter != null && s.MazeCode(Node.cell) == "趣")
                kind = FunRooms.PlayedIn(s, Node.chapter, Node.cell);
            if (FunPlay.Judges) FunCounter.Settle(kind == FunKind.Counter ? FunRooms.GearId(Node.chapter.number, FunKind.Counter) : null);
            if (kind.HasValue && FunRooms.Built(kind.Value)) fun = FunPlay.Attach(this, Node.cell, kind.Value, s.mazeSeed, Node.chapter.number);
        }

        /// 钓鱼 at the quay, the 过场 after chapter 3 (the painting has the opening for it).
        void BeginQuay(CampaignState s)
        {
            if (Node.room == FunFishing.QuayRoom && Node.chapter != null) fun = FunPlay.Attach(this, Node.cell, FunKind.Fish, s.mazeSeed, Node.chapter.number);
        }

        /// What fun room `id` (gear.json funRooms) gives `hero` for `outcome` (GearFun: once a run per room and hero), laid
        /// at (x, depth) for it alone. How many pieces.
        internal int FunGear(PlayerController hero, string id, string outcome, float x, float depth)
        {
            if (id == null || !FunBag(hero, out var bag, out int seat)) return 0;
            var s = CampaignState.Current;
            var d = bag.Dropper(hero.Def.id, s.playthrough, FunSeed(s, seat));
            var got = GearFun.Play(bag, id, outcome, hero.Def.id, s.playthrough, d);
            bag.Keep(d);
            if (got.Count > 0) { GearFloorNow().Lay(got, FunX(x), depth, seat); Laid(seat); }
            if (!lan) s.Save();
            return got.Count;
        }

        /// One loose piece of the chapter for `hero` (`from` names the room), at (x, depth) for it alone: a white 散件
        /// when `white`, else one of the chapter's general pool. False when there was none to give.
        internal bool FunPiece(PlayerController hero, string from, float x, float depth, bool white = false)
        {
            if (!FunBag(hero, out var bag, out int seat) || Node.chapter == null) return false;
            var s = CampaignState.Current;
            int ch = Node.chapter.number;
            var d = bag.Dropper(hero.Def.id, s.playthrough, FunSeed(s, seat));
            var o = white ? d.General(ch, false, from, "mixed", it => it.type == "filler") : d.General(ch, false, from);
            bag.Keep(d);
            if (o == null) return false;
            GearFloorNow().Lay(new List<GearOwned> { o }, FunX(x), depth, seat);
            Laid(seat);
            if (!lan) s.Save();
            return true;
        }

        static readonly string[] PrizeQuality = { "common", "common", "elite", "epic", "legend" };
        static int Rank(string q) => q switch { "elite" => 1, "epic" => 2, "legend" => 3, _ => 0 };

        /// D.B. 柜台's prize of tier `tier` (1–4) for `hero`, at (x, depth) for it alone, in exactly that colour: 1 a white
        /// 散件; 2–4 one of the chapter's general pieces (not a 散件), green, purple or orange: a piece whose own colour is no
        /// higher, raised to it; where there is none, one brought down to it. Orange: an orange piece first, of this chapter
        /// or an earlier one (chapters 4–6 have none of their own, and a raised 套件 has fewer points at orange than at
        /// purple). Never the counter's own pieces (`room`: 红头文件 is tier 4's).
        /// (待 gear-2: the draw may move into GearDropper.)
        /// `laid`: the ids given in the same go, not given twice (this one's is added).
        internal bool FunPrize(PlayerController hero, int tier, string from, float x, float depth, string room = null, List<string> laid = null)
        {
            if (!FunBag(hero, out var bag, out int seat) || Node.chapter == null) return false;
            var s = CampaignState.Current;
            int ch = Node.chapter.number;
            string q = PrizeQuality[Mathf.Clamp(tier, 1, 4)];
            int want = Rank(q);
            bool white = tier <= 1;
            bool Kind(GearItem it) => (white ? it.type == "filler" : it.type != "filler") && (string.IsNullOrEmpty(room) || it.room != room) && (laid == null || !laid.Contains(it.id));
            var d = bag.Dropper(hero.Def.id, s.playthrough, FunSeed(s, seat));
            GearOwned Draw(System.Func<GearItem, bool> only, bool wide = false) => d.General(ch, wide, from, "mixed", only);
            var o = (want == 3 ? Draw(it => Kind(it) && Rank(it.tier) == 3) ?? Draw(it => Kind(it) && Rank(it.tier) == 3, true) : null)
                ?? Draw(it => Kind(it) && Rank(it.tier) <= want)
                ?? Draw(Kind)                              // none that low (chapters 4–6's 散件 are green): one brought down
                ?? d.General(ch, false, from);
            bag.Keep(d);
            if (o == null) return false;
            if (o.q != q) o = o.Raised(q);
            laid?.Add(o.item.id);
            GearFloorNow().Lay(new List<GearOwned> { o }, FunX(x), depth, seat);
            Laid(seat);
            if (!lan) s.Save();
            return true;
        }

        /// The piece `id` in the colour `q` for `hero`, at (x, depth) for it alone. False when the hero has it already or it
        /// does not drop in this run.
        internal bool FunNamed(PlayerController hero, string id, string q, string from, float x, float depth)
        {
            if (!FunBag(hero, out var bag, out int seat)) return false;
            var s = CampaignState.Current;
            var it = DesignData.Current.Item(id);
            if (it == null || bag.worn.Exists(p => p.id == id) || bag.pack.Exists(p => p.id == id) || !bag.Dropper(hero.Def.id, s.playthrough, FunSeed(s, seat)).Ok(it)) return false;
            GearFloorNow().Lay(new List<GearOwned> { new GearOwned(it, from, q) }, FunX(x), depth, seat);
            Laid(seat);
            if (!lan) s.Save();
            return true;
        }

        static readonly string[] Qualities = { "common", "elite", "epic", "legend" };
        /// 孟德尔锻台: the tier above the better parent goes no further than this (待 gear-2: a raised set piece has fewer
        /// points at legend than at epic).
        internal static string ForgeCap = "epic";

        /// 孟德尔锻台: `hero` crosses its backpack pieces `a` and `b` (indices; FunMendel.Fits both), and both are gone. One
        /// parent (the dice choose) gives the child's slot, the other its attribute (学派): a piece with that slot and
        /// attribute that the hero may have and is not wearing, other than the parents. Looked for in this chapter, then
        /// with the parents' roles swapped, then in every chapter, then by the slot alone; a parent's own piece only when
        /// nothing else is left. Quality 1:2:1: a tier above the better parent (no further than ForgeCap), the better
        /// parent's, the worse parent's. Laid at (x, depth) for it alone; null when it could not.
        internal GearOwned FunForge(PlayerController hero, int a, int b, float x, float depth)
        {
            if (a == b || !FunBag(hero, out var bag, out int seat) || Node.chapter == null) return null;
            if (a < 0 || b < 0 || a >= bag.pack.Count || b >= bag.pack.Count) return null;
            var data = DesignData.Current;
            GearPiece pa = bag.pack[a], pb = bag.pack[b];
            GearItem ia = data.Item(pa.id), ib = data.Item(pb.id);
            if (!FunMendel.Parent(ia, pa.q) || !FunMendel.Parent(ib, pb.q)) return null;
            var s = CampaignState.Current;
            int ch = Node.chapter.number;
            var d = bag.Dropper(hero.Def.id, s.playthrough, FunSeed(s, seat));
            bool slotFromA = d.r.Chance(.5);
            GearItem slotOf = slotFromA ? ia : ib, attrOf = slotFromA ? ib : ia;
            List<GearItem> Pool(string slot, string attr, bool here) => data.gear.items.Where(it => FunMendel.Fits(it) && d.Ok(it) && !bag.IsWorn(it.id) &&
                it.id != ia.id && it.id != ib.id && it.slot == slot && (attr == null || it.attr == attr) && (!here || it.chapter == ch)).ToList();
            var pool = Pool(slotOf.slot, attrOf.attr, true);
            if (pool.Count == 0) pool = Pool(attrOf.slot, slotOf.attr, true);
            if (pool.Count == 0) pool = Pool(slotOf.slot, attrOf.attr, false);
            if (pool.Count == 0) pool = Pool(attrOf.slot, slotOf.attr, false);
            if (pool.Count == 0) pool = Pool(slotOf.slot, null, true);
            if (pool.Count == 0) pool = new List<GearItem> { slotOf };
            var item = pool[Mathf.Clamp((int)(d.r.Next() * pool.Count), 0, pool.Count - 1)];
            int ra = Rank(string.IsNullOrEmpty(pa.q) ? ia.tier : pa.q), rb = Rank(string.IsNullOrEmpty(pb.q) ? ib.tier : pb.q);
            int better = Mathf.Max(ra, rb), worse = Mathf.Min(ra, rb);
            double roll = d.r.Next();
            int rank = roll < .25 ? Mathf.Min(better + 1, Mathf.Max(better, Rank(ForgeCap))) : roll < .75 ? better : worse;
            bag.Keep(d);
            bag.Discard(Mathf.Max(a, b));
            bag.Discard(Mathf.Min(a, b));
            var child = new GearOwned(item, "孟德尔锻台", Qualities[Mathf.Clamp(rank, 0, 3)]);
            GearFloorNow().Lay(new List<GearOwned> { child }, FunX(x), depth, seat);
            Laid(seat);
            if (!lan) s.Save();
            return child;
        }

        /// A crate for `hero` as a `room` (challenge …) of this chapter drops, at (x, depth) for it alone.
        internal bool FunCrate(PlayerController hero, string room, string from, float x, float depth)
        {
            if (!FunBag(hero, out var bag, out int seat) || Node.chapter == null) return false;
            var s = CampaignState.Current;
            var d = bag.Dropper(hero.Def.id, s.playthrough, FunSeed(s, seat));
            var box = d.OpenBox(Node.chapter.number, room, from);
            bag.Keep(d);
            GearFloorNow().DropCrate(box.q, box.got, box.picks, box.funds, FunX(x), depth, hero.Def.id, seat);
            Laid(seat);
            if (!lan) s.Save();
            return true;
        }

        /// A plate of food (tier 0 烤串, 1 便当, 2 拼盘) for `hero` at (x, depth), for it alone.
        internal bool FunFood(PlayerController hero, int tier, float x, float depth)
        {
            if (!FunBag(hero, out _, out int seat)) return false;
            GearFloorNow().DropFood(tier, FunX(x), depth, seat);
            return true;
        }

        void Laid(int seat) { FunLaidSeat = seat; FunLaidCount++; }

        /// The bag `hero` plays from here (solo: the one player; co-op: the host, any seat) and its seat (-1 solo).
        bool FunBag(PlayerController hero, out GearBag bag, out int seat)
        {
            bag = null; seat = -1;
            if (!hero || !CampaignMode || !GearHere) return false;
            if (lan) { if (hero.LanSeat < 0) return false; seat = hero.LanSeat; }
            else if (hero != Player) return false;
            bag = hero.Gear;
            return bag != null;
        }

        // each seat its own dice (as DropRoomCrate)
        static uint FunSeed(CampaignState s, int seat) => s.mazeSeed * 2654435761u + 0x9E37u + (uint)Mathf.Max(0, seat) * 0x9E3779B9u;
        static float FunX(float x) => Mathf.Clamp(x, PlayerMinX + .6f, PlayerMaxX - .6f);

        /// Developer panel and checks (DevApi fun, RoomsCheck): this room plays as `kind` from now, fresh.
        internal FunPlay DevFun(FunKind kind)
        {
            if (!CampaignMode || Node.chapter == null) return null;
            if (fun) { fun.enabled = false; Destroy(fun.gameObject); }
            fun = FunPlay.Attach(this, Node.cell, kind, CampaignState.Current.mazeSeed, Node.chapter.number);
            return fun;
        }
    }
}
