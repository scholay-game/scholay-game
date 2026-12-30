using System;
using UnityEngine;

namespace ScholayGame
{
    /// 孟德尔锻台 (第 7 阶段 7f, 房间线的表; 孟德尔 lednemu 守着锻台): two clamps on the bench. E before a clamp puts the next
    /// backpack piece on it (the prompt names it; after the last the clamp is empty again); with a piece on both, E at
    /// the furnace pays 10 经费 and crosses them (LevelDirector.FunForge): both are gone and the child lies in front of
    /// the bench, one parent's slot and the other's attribute (学派), quality 1:2:1 (a tier above the better parent, the
    /// better's, the worse's). 专属 (传奇), 词条件, the devil's pieces and orange or higher ones (橙, 圣堂, 堕落) stay off the clamps
    /// (list 4, item 24: the child is purple at most);
    /// worn pieces are not in the backpack.
    /// Its room is painted whole (fmd): the furnace and the bench are the painting's; the pieces show in the painted clamps
    /// and the fire flares up when it burns.
    /// Each hero its own clamps: co-op, every seat's, and the bench shows this machine's hero's.
    public sealed class FunMendel : FunPlay
    {
        internal static int Cost = 10;
        internal static float BurnSeconds = 1.4f;
        /// In the painted room (fmd): the furnace's middle and mouth, the clamps' jaws, the keeper, in the painting's pixels.
        const float FurnacePx = 3245f, MouthPy = 527f, ClampAPx = 3700f, ClampBPx = 3950f, JawPy = 300f, KeeperPx = 4270f, IconSize = .45f;
        /// Where the hero stands for the furnace: right of its mouth, so that the E over its head leaves the fire in sight.
        const float StokePx = 3400f;

        // each seat's two clamps: the backpack index (-1 empty), the piece's id and quality (the judge checks it is still
        // that piece; guests show them)
        readonly int[] at = new int[Seats * 2];
        readonly string[] ids = new string[Seats * 2], qs = new string[Seats * 2];
        internal int Crossed { get; private set; }   // crosses made in the room (all seats)
        int shownCrossed;
        float burnUntil;

        SpriteRenderer fireWall, fireFloor;   // the furnace burning, laid over the painting
        GlowAnim fireLight;                   // and the room's light at its mouth
        readonly SpriteRenderer[] icons = new SpriteRenderer[2];
        readonly MendelProp[] props = new MendelProp[3];   // 0 furnace, 1 clamp A, 2 clamp B
        string shownA, shownB;

        protected override void Build()
        {
            for (int i = 0; i < at.Length; i++) at[i] = -1;
            fireWall = Piece("furnace-wall", 3060, 297, 3420, 699);
            fireFloor = Piece("furnace-floor", 3060, 699, 3420, 960, FloorPieceOrder);
            Burn(false);
            props[0] = Prop("Furnace spot", StokePx, 0);
            props[1] = Prop("Clamp A spot", ClampAPx, 1);
            props[2] = Prop("Clamp B spot", ClampBPx, 2);
            for (int k = 0; k < 2; k++)
            {
                icons[k] = WorldUtil.Rect(transform, "Clamp " + k, Vector3.zero, new Vector2(IconSize, IconSize), Color.white, OnWallOrder, SpriteFactory.Kind.Square);
                icons[k].transform.position = new Vector3(PaintX(k == 0 ? ClampAPx : ClampBPx), PaintY(JawPy) - IconSize / 2f, -.1f);   // pictures stand on their foot
                icons[k].enabled = false;
            }
            Keeper("lednemu", KeeperPx);
            fireLight = level ? RoomLamps.Near(level.WorldRoot, Mouth) : null;
            Debug.Log($"[Rooms] Mendel bench: furnace {Spot(0)}, clamps {Spot(1)} and {Spot(2)}");
        }

        static Vector3 Mouth => new(PaintX(FurnacePx), PaintY(MouthPy), 0f);

        void Burn(bool on)
        {
            if (fireWall) fireWall.enabled = on;
            if (fireFloor) fireFloor.enabled = on;
            if (on && fireLight) fireLight.Kick(.7f);
        }

        MendelProp Prop(string name, float px, int what)
        {
            var p = new GameObject(name).AddComponent<MendelProp>();
            p.transform.SetParent(transform);
            p.owner = this; p.what = what;
            p.x = PaintX(px); p.depth = WallDepth; p.reachX = 1.2f; p.reachDepth = .8f;
            return p;
        }

        /// A kind of piece the forge works with (a clamp's, a child's): not 专属, not a 词条件, not the devil's.
        internal static bool Fits(GearItem it, string q = null) => it != null && it.type != "solo" && it.type != "affix" && !it.devil && q != "holy" && q != "fallen";

        /// A backpack piece that may go on a clamp: Fits, and below orange (its quality, else its item's tier).
        internal static bool Parent(GearItem it, string q) => Fits(it, q) && (string.IsNullOrEmpty(q) ? it.tier : q) is not ("legend" or "holy" or "fallen");

        // ---------------------------------------------------------------- the prompts and E
        /// No words (第五张清单): at a clamp the E key (the piece on it shows as its icon over the clamp); at the furnace,
        /// once both clamps hold a piece, the E key with the funds icon and the cost.
        internal string Hint(int what, PlayerController hero)
        {
            int seat = hero ? SeatOf(hero) : MySeat;
            if (what == 0)   // the fire after a cross is only a look: another seat's clamps may go in at once
                return ids[seat * 2] != null && ids[seat * 2 + 1] != null ? "E " + PromptArt.FundsIcon + Cost : null;
            return "E ";
        }

        /// The next backpack piece for clamp `k` after the one on it now (-1: none left, the clamp goes empty).
        int Next(GearBag bag, int seat, int k)
        {
            if (bag == null) return -1;
            int other = at[seat * 2 + 1 - k];
            for (int i = at[seat * 2 + k] + 1; i < bag.pack.Count; i++)
                if (i != other && Parent(DesignData.Current.Item(bag.pack[i].id), bag.pack[i].q)) return i;
            return -1;
        }

        internal bool Use(int what, PlayerController hero)
        {
            if (!Judges || !Plays(hero)) return false;
            int seat = SeatOf(hero);
            var bag = hero.Gear;
            if (bag == null) return false;
            Check(bag, seat);
            if (what > 0)
            {
                int k = what - 1, slot = seat * 2 + k;
                int i = Next(bag, seat, k);
                if (i < 0 && at[slot] < 0) { Say(seat, Outcome.Nope); return false; }
                Put(slot, i, bag);
                dirty = true;
                return true;
            }
            if (at[seat * 2] < 0 || at[seat * 2 + 1] < 0) return false;
            if (!Pay(hero, Cost)) return false;
            float x = PaintX((ClampAPx + FurnacePx) / 2f), d = WallDepth - 1.3f;
            var child = level ? level.FunForge(hero, at[seat * 2], at[seat * 2 + 1], x, d) : null;
            if (child == null) { Earn(hero, Cost); Say(seat, Outcome.Miss); return false; }
            Put(seat * 2, -1, bag); Put(seat * 2 + 1, -1, bag);
            Crossed++; burnUntil = Time.time + BurnSeconds;
            Say(seat, Outcome.Piece);
            dirty = true;
            Debug.Log($"[Rooms] Mendel: seat {seat} crosses, child {child.item.id} ({child.item.slot}, {child.item.attr}, {child.q})");
            return true;
        }

        /// Every machine: a cross pops its child out of the furnace in a burst; one that failed puffs black smoke.
        private protected override void Showed(int seat, Outcome what, int n, Vector2 at)
        {
            if (what != Outcome.Piece && what != Outcome.Miss) return;
            if (what == Outcome.Piece) FxClip.Play("treasure-burst", Mouth, RoomArt.Order(WallDepth) + 6, width: 1.4f);
            else FxClip.Play("fx-dust", Mouth, RoomArt.Order(WallDepth) + 6, width: 1.2f, tint: new Color(.25f, .22f, .22f));
        }

        void Put(int slot, int index, GearBag bag)
        {
            at[slot] = index;
            var p = index >= 0 && bag != null && index < bag.pack.Count ? bag.pack[index] : null;
            ids[slot] = p?.id; qs[slot] = p != null ? (string.IsNullOrEmpty(p.q) ? DesignData.Current.Item(p.id)?.tier : p.q) : null;
        }

        /// The backpack changed meanwhile (picked up, dropped, worn): a clamp whose piece moved is emptied.
        void Check(GearBag bag, int seat)
        {
            for (int k = 0; k < 2; k++)
            {
                int slot = seat * 2 + k;
                if (at[slot] < 0) continue;
                if (at[slot] >= bag.pack.Count || bag.pack[at[slot]].id != ids[slot]) { Put(slot, -1, bag); dirty = true; }
            }
        }

        // ---------------------------------------------------------------- every frame
        protected override void Update()
        {
            Show();
            base.Update();
        }

        void Show()
        {
            int seat = MySeat;
            ShowClamp(0, ids[seat * 2], qs[seat * 2], ref shownA);
            ShowClamp(1, ids[seat * 2 + 1], qs[seat * 2 + 1], ref shownB);
            Burn(Time.time < burnUntil);
            if (shownCrossed != Crossed)
            {   // the cross on this machine: two lights run from the clamps to the middle, the child rises there
                shownCrossed = Crossed;
                float y = icons[0].transform.position.y, mid = (icons[0].transform.position.x + icons[1].transform.position.x) / 2f;
                int order = RoomArt.Order(WallDepth) + 4;
                for (int k = 0; k < 2; k++)
                {
                    float from = icons[k].transform.position.x;
                    FxClip.Play("iron-spark", new Vector3(from, y, 0f), order, width: .7f, velocity: new Vector2((mid - from) / .5f, 0f), seconds: .5f);
                }
                FxClip.Play("heal-plus", new Vector3(mid, y + .2f, 0f), order + 1, width: .9f, tint: new Color(1f, .85f, .4f), velocity: new Vector2(0f, .8f));
            }
        }

        void ShowClamp(int k, string id, string q, ref string shown)
        {
            string key = id == null ? null : id + "|" + q;
            if (key == shown) return;
            shown = key;
            var icon = icons[k];
            var it = id != null ? DesignData.Current?.Item(id) : null;
            icon.enabled = it != null;
            if (it == null) return;
            icon.color = LanMenu.QualityColor(q ?? it.tier);
            if (!string.IsNullOrEmpty(it.icon) && GameSprites.Use(icon, it.icon, IconSize)) icon.color = Color.white;
            ItemLook.Dress(icon, q ?? it.tier);
        }

        // ---------------------------------------------------------------- checks
        internal Vector2 Spot(int what) => new(props[Mathf.Clamp(what, 0, 2)].x, props[Mathf.Clamp(what, 0, 2)].depth);
        internal string OnClamp(int seat, int k) => seat >= 0 && seat < Seats && k >= 0 && k < 2 ? ids[seat * 2 + k] : null;

        // ---------------------------------------------------------------- co-op
        [Serializable]
        internal sealed class MendelNote : FunNote
        {
            public string[] ids, qs;
            public int crossed;
            public float burn;
        }

        private protected override FunNote Note() => new MendelNote
        {
            ids = (string[])ids.Clone(), qs = (string[])qs.Clone(), crossed = Crossed, burn = Mathf.Max(0f, burnUntil - Time.time),
        };

        private protected override void Read(string json)
        {
            var n = JsonUtility.FromJson<MendelNote>(json);
            if (n == null) return;
            if (n.ids != null && n.ids.Length == ids.Length) for (int i = 0; i < ids.Length; i++) ids[i] = string.IsNullOrEmpty(n.ids[i]) ? null : n.ids[i];
            if (n.qs != null && n.qs.Length == qs.Length) for (int i = 0; i < qs.Length; i++) qs[i] = string.IsNullOrEmpty(n.qs[i]) ? null : n.qs[i];
            if (n.crossed != Crossed) { Crossed = n.crossed; burnUntil = Time.time + n.burn; }
        }
    }

    /// The bench's furnace (what 0: E crosses) or one of its clamps (1, 2: E puts the next piece on).
    internal sealed class MendelProp : RoomProp
    {
        internal FunMendel owner;
        internal int what;
        internal override string Hint(Vector2 at, PlayerController hero) => owner ? owner.Hint(what, hero) : null;
        internal override bool Use(Vector2 at, PlayerController hero) => owner && owner.Use(what, hero);
    }
}
