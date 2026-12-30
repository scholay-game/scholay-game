using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ScholayGame
{
    /// D.B. 柜台 (第 7 阶段 7f, 房间线的表; 魔鬼 D.B. 坐在柜台后面): each E at the blood vial pays 5% of the hero's max HP out
    /// of its HP and the prize rises a tier (at most 5); at 1 HP a payment locks 5% of max HP for the rest of the run
    /// instead (at most 50% a run; GearBag.RunNum LockKey, PlayerController.Gear takes it off). E at the contract stops and
    /// takes the tier's prize: 1 a white 散件, 2 green, 3 purple, 4 orange (chapter 5: 红头文件), 5 the chapter's devil piece
    /// (orange when it has none); GearFun "tier1".."tier5", the pieces from LevelDirector.FunPrize. Each hero its own
    /// counter: co-op, every seat's tier and prize its own, and the counter shows this machine's hero's. Leaving without
    /// paying anything refuses the deal (GearFun "refuse", counted for the 祝圣 path): settled when the hero is in another
    /// room (Settle). Paying and walking off without signing gives nothing: D.B. keeps the blood.
    /// In its own painted room (FunRooms.RoomOf) the counter, the cabinet and the contract are the painting's; what changes
    /// is laid over it: a lit shelf a tier, the blood in the vial, the contract unrolled.
    public sealed class FunCounter : FunPlay
    {
        internal static float PayShare = .05f, LockMax = .5f;
        internal const int TopTier = 5;
        /// The run's share of max HP locked at the counters (GearBag.RunNum).
        internal const string LockKey = "db.hpLock";
        /// bag.given "db:met:<room>": the hero stood at that counter and has paid nothing yet; still there when it is in
        /// another room, it refused.
        internal const string MetKey = "db:met:";

        const string CounterArt = "room-db-counter-vial", SignedArt = "room-db-counter-signed", CabinetArt = "room-db-cabinet-tier";

        readonly int[] tier = new int[Seats];
        internal int Took { get; private set; }   // seats that signed (bit a seat)
        int shownTier = -1;
        bool shownSigned;
        float counterX, counterDepth, cabinetDepth;
        SpriteRenderer counter, cabinet;
        // the painted room (outputs/2026-12-20-趣味房整间/说明.md): pieces of the painting, boxes in its pixels
        bool painted;
        readonly SpriteRenderer[] shelves = new SpriteRenderer[TopTier], blood = new SpriteRenderer[TopTier];
        SpriteRenderer contract;
        static readonly int[] ShelfTop = { 423, 348, 267, 186, 96 }, ShelfFoot = { 507, 426, 351, 270, 189 };   // the shelves, from the bottom up
        const float KeeperX = 23.05f, ContractX = 24.74f, VialX = 30.55f;
        /// Where the hero stands for each: beside it, so that the E over its head covers neither the vial nor the contract.
        const float PayX = 31.75f, SignX = 26.2f, KeeperScale = 1.6f;
        /// Over the backdrop and under the floor (DoorPaint): the pieces, D.B. before the curtain, the counter's front
        /// before D.B. Nobody gets behind the counter: the floor ends at its foot.
        const int KeeperOrder = -38, FrontOrder = -37;
        /// D.B. stands behind the counter this much above the floor's back edge: the counter's top comes to its chest.
        const float KeeperLift = .84f;
        CounterProp pay, sign;
        string gid;

        internal int TierOf(int seat) => seat >= 0 && seat < Seats ? tier[seat] : 0;


        protected override void Build()
        {
            gid = FunRooms.GearId(Chapter, Kind);
            painted = level && level.CurrentRoom == FunRooms.RoomOf(Kind, Chapter);
            if (painted) BuildPainted(); else BuildStanding();
            if (Judges) Meet();
            Debug.Log($"[Rooms] D.B. counter at {counterX:0.0}/{counterDepth:0.0}{(painted ? " (painted room)" : "")}, gear {gid ?? "none"}, devil piece {DevilName() ?? "none"}");
        }

        void BuildPainted()
        {
            counterX = ContractX;
            counterDepth = DepthBody.MaxDepth;
            var keeper = level.SpawnNpc("dbdemon", KeeperX, counterDepth, Resident.None);
            if (keeper)
            {
                keeper.transform.SetParent(transform, true);
                var body = keeper.GetComponent<DepthBody>();
                body.seatLift = KeeperLift;
                keeper.transform.localScale *= KeeperScale;
                if (body.shadow) body.shadow.gameObject.SetActive(false);   // its feet are behind the counter
                keeper.GetComponent<NpcIdle>().ownOnEach = true;   // a guest's copy of the host's would stand before the counter
                keeper.AddComponent<SortingGroup>().sortingOrder = KeeperOrder;
            }
            for (int i = 0; i < TopTier; i++)
            {
                shelves[i] = Piece("shelf-" + (i + 1), 3690, ShelfTop[i], 3975, ShelfFoot[i], PieceOrder);
                blood[i] = Piece("blood-" + (i + 1), 3990, 456 - 27 * i, 4041, 486, PieceOrder);
            }
            contract = Piece("contract-open", 3348, 471, 3522, 522, FrontOrder);
            Piece("counter-front", 2925, 516, 4146, 699, FrontOrder);
            pay = Prop("Vial spot", PayX, true);
            sign = Prop("Contract spot", SignX, false);
            // wide enough to take in the spot right under the vial and the contract too
            foreach (var p in new[] { pay, sign }) { p.depth = counterDepth - .6f; p.reachX = 1.5f; p.reachDepth = .8f; }
        }

        /// In another room (DevFun: the checks, the developer panel): the counter and the cabinet as things on the floor.
        void BuildStanding()
        {
            counterX = LevelDirector.MidX + 1f;
            counterDepth = DepthBody.Stretch(1.15f);
            cabinetDepth = counterDepth + 1.3f;
            if (level)
            {
                var keeper = level.SpawnNpc("dbdemon", counterX - .35f, counterDepth + .55f, Resident.None);
                if (keeper) keeper.transform.SetParent(transform, true);
            }
            cabinet = RoomArt.Stand(transform, "Cabinet", CabinetArt + 0, counterX + 2.4f, cabinetDepth);
            counter = RoomArt.Stand(transform, "Counter", CounterArt + 0, counterX, counterDepth);
            float w = RoomArt.Width(CounterArt + 0, counterDepth);
            pay = Prop("Vial spot", counterX + w * .27f, true);       // the blood vial at the counter's right end
            sign = Prop("Contract spot", counterX - w * .02f, false);  // the contract in the middle
        }

        CounterProp Prop(string name, float x, bool isPay)
        {
            var p = new GameObject(name).AddComponent<CounterProp>();
            p.transform.SetParent(transform);
            p.owner = this; p.pay = isPay;
            p.x = x; p.depth = counterDepth - .35f; p.reachX = .36f; p.reachDepth = .6f;
            return p;
        }

        /// Every hero in the room stands at the counter: marked as not having paid (refused if it leaves so).
        void Meet()
        {
            if (gid == null) return;
            foreach (var bag in Bags())
                if (!GearFun.Played(bag, gid) && !bag.given.Contains(MetKey + gid)) bag.given.Add(MetKey + gid);
        }

        /// The judge's run bags: the solo hero's, or every co-op seat's on the host.
        static IEnumerable<GearBag> Bags()
        {
            if (!LanSession.Active) { var b = CampaignState.Current?.RunGear; if (b != null) yield return b; yield break; }
            if (!LanSession.IsHost) yield break;
            for (int seat = 0; seat < Seats; seat++) { var b = LanProgress.GearForSeat(seat); if (b != null) yield return b; }
        }

        /// A room begins (the judge, LevelDirector.BeginFunRoom): a hero who stood at another counter and paid nothing
        /// refused that deal. `here`: this room's counter (gear id), whose mark stays.
        internal static void Settle(string here)
        {
            bool changed = false;
            foreach (var bag in Bags())
            {
                var left = bag.given.FindAll(g => g.StartsWith(MetKey, StringComparison.Ordinal) && g != MetKey + here);
                foreach (var mark in left)
                {
                    bag.given.Remove(mark);
                    string id = mark.Substring(MetKey.Length);
                    GearFun.Play(bag, id, "refuse", "", 0);
                    changed = true;
                    Debug.Log($"[Rooms] D.B. counter {id}: left without paying, refused ({GearFun.Refusals(bag)} refusals this run)");
                }
            }
            if (changed) Saved();
        }

        /// The counter's devil piece at tier 5, by name, or null (the log).
        string DevilName() => PieceName(true);
        string PieceName(bool devil)
        {
            var items = DesignData.Current?.gear?.items;
            if (gid == null || items == null) return null;
            foreach (var it in items) if (it.room == gid && it.devil == devil) return it.name;
            return null;
        }

        /// The bag behind a hero's prompt: the judge's own copy, or a guest's mirror of its seat's.
        static GearBag BagOf(PlayerController hero) => Judges ? hero ? hero.Gear : null : LanProgress.LocalGear;

        // ---------------------------------------------------------------- the prompts and E
        /// No words (第五张清单): the E key at the vial while it can pay, at the contract once a tier is paid; the tier
        /// shows on the cabinet (one lamp a tier) and the vial.
        internal string Hint(bool atVial, PlayerController hero)
        {
            int seat = hero ? SeatOf(hero) : MySeat;
            if ((Took & Bit(seat)) != 0) return null;
            int t = tier[seat];
            if (!atVial) return t == 0 ? null : "E ";
            if (t >= TopTier) return null;
            if (hero && hero.Hp <= 1)
            {
                var bag = BagOf(hero);
                if (bag == null || bag.RunNum(LockKey) + PayShare > LockMax + .001f) return null;
            }
            return "E ";
        }

        internal bool Use(bool atVial, PlayerController hero)
        {
            if (!Judges || !Plays(hero)) return false;
            int seat = SeatOf(hero);
            if ((Took & Bit(seat)) != 0) return false;
            var bag = hero.Gear;
            if (!atVial)
            {
                if (tier[seat] == 0) return false;
                Took |= Bit(seat); dirty = true;
                Give(hero, seat, tier[seat]);
                return true;
            }
            if (tier[seat] >= TopTier) return false;
            if (hero.Hp > 1)
            {
                int cost = Mathf.Max(1, Mathf.CeilToInt(hero.maxHp * PayShare));
                hero.CarryHealth(hero.Hp - cost);
                Say(seat, Outcome.Blood, cost);
            }
            else
            {
                float had = bag != null ? bag.RunNum(LockKey) : 0f;
                if (bag == null || had + PayShare > LockMax + .001f) { Say(seat, Outcome.Nope); return false; }
                bag.SetRunNum(LockKey, had + PayShare);
                GearBag.Version++;
                Say(seat, Outcome.Blood);
            }
            tier[seat]++;
            if (bag != null && gid != null) bag.given.Remove(MetKey + gid);
            Saved();
            dirty = true;
            Debug.Log($"[Rooms] D.B. counter: seat {seat} pays, tier {tier[seat]} (HP {hero.Hp}/{hero.maxHp}, locked {(bag != null ? bag.RunNum(LockKey) : 0f):0.00})");
            return true;
        }

        /// The hero signs at tier `t`: the room's line gives its piece for tiers 4 and 5 (红头文件, the devil's), else the
        /// counter's prize of that colour; laid by the counter for it alone.
        void Give(PlayerController hero, int seat, int t)
        {
            float x = Mathf.Clamp(counterX - 1.8f, LevelDirector.PlayerMinX + .6f, LevelDirector.PlayerMaxX - .6f), d = Mathf.Max(DepthBody.MinDepth + .3f, counterDepth - 1f);
            int got = level ? level.FunGear(hero, gid, "tier" + t, x, d) : 0;
            if (got == 0 && level) level.FunPrize(hero, Mathf.Min(t, 4), "D.B. 柜台", x, d, gid);
            if (hero.Gear != null && gid != null) hero.Gear.given.Remove(MetKey + gid);
            Say(seat, Outcome.Piece, t);
            Debug.Log($"[Rooms] D.B. counter: seat {seat} signs at tier {t}, {(got > 0 ? "the room's own piece" : "the counter's prize")}");
        }

        /// Every machine: blood paid flows into the vial (a red heal-plus over it).
        private protected override void Showed(int seat, Outcome what, int n, Vector2 at)
        {
            if (what == Outcome.Blood)
                FxClip.Play("heal-plus", new Vector3(painted ? VialX : pay.x, painted ? .95f : DepthBody.ScreenY(counterDepth) + 1.1f, 0f), RoomArt.Order(counterDepth) + 4, width: .7f, tint: new Color(.9f, .15f, .2f));
        }

        // ---------------------------------------------------------------- every frame
        protected override void Update()
        {
            Show();
            base.Update();
        }

        void Show()
        {
            int seat = MySeat, t = Mathf.Clamp(tier[seat], 0, TopTier);
            bool signed = (Took & Bit(seat)) != 0;
            if (t == shownTier && signed == shownSigned) return;
            shownTier = t; shownSigned = signed;
            if (painted)
            {
                for (int i = 0; i < TopTier; i++)
                {
                    if (shelves[i]) shelves[i].enabled = i < t;
                    if (blood[i]) blood[i].enabled = i == t - 1;
                }
                if (contract) contract.enabled = signed;
                return;
            }
            RoomArt.Show(counter, signed ? SignedArt : CounterArt + t, counterDepth);
            RoomArt.Show(cabinet, CabinetArt + t, cabinetDepth);
        }

        // ---------------------------------------------------------------- checks
        internal Vector2 PaySpot => new(pay.x, pay.depth);
        internal Vector2 SignSpot => new(sign.x, sign.depth);

        // ---------------------------------------------------------------- co-op
        [Serializable]
        internal sealed class CounterNote : FunNote
        {
            public int[] tier;
            public int took;
        }

        private protected override FunNote Note() => new CounterNote { tier = (int[])tier.Clone(), took = Took };

        private protected override void Read(string json)
        {
            var n = JsonUtility.FromJson<CounterNote>(json);
            if (n == null) return;
            if (n.tier != null && n.tier.Length == Seats) Array.Copy(n.tier, tier, Seats);
            Took = n.took;
        }

        /// The run's share of max HP still the hero's (1 minus what the counters locked).
        internal static float Kept(GearBag bag) => 1f - Mathf.Clamp(bag != null ? bag.RunNum(LockKey) : 0f, 0f, LockMax);
    }

    /// The counter's blood vial (E pays) or its contract (E signs).
    internal sealed class CounterProp : RoomProp
    {
        internal FunCounter owner;
        internal bool pay;
        internal override string Hint(Vector2 at, PlayerController hero) => owner ? owner.Hint(pay, hero) : null;
        internal override bool Use(Vector2 at, PlayerController hero) => owner && owner.Use(pay, hero);
    }
}
