using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// One shelf of the meerkat's stall, saved with the run's gear so a sold shelf stays empty when the room is walked
    /// back into (卖了不补货).
    [Serializable]
    public sealed class GearShelf
    {
        public string id, q;
        public bool sold;
    }

    /// The merchant room's stall (§三 「不开面板买卖」「商人卖装备」「货架刷新」): no trading panel. The meerkat stands
    /// behind a row of shelves, one piece of gear on each; walk up to a shelf and press E to buy it where it stands.
    /// Sold shelves stay empty. The sign at the end swaps every unsold piece for a new one for 经费 (10, then 5 more each
    /// time). Shelves are drawn like the design desk's shop: half weighted toward what the hero lacks, half plain, from
    /// this chapter's and earlier chapters' pool; prices by quality (gear.json sim priceCommon / Elite / Epic / Legend).
    /// The rules are in StallTrade. In co-op every machine builds its own player's stall from its own bag, and each deal is
    /// the host's to apply (LanProgress.Stall); the others' shelves are never seen here.
    public sealed class GearStall : MonoBehaviour
    {
        const float ShelfStep = StallTrade.ShelfStep, Reach = StallTrade.Reach, DepthReach = StallTrade.DepthReach;
        internal const float ShelfDepth = StallTrade.ShelfDepth, FirstShelfX = StallTrade.FirstShelfX;

        sealed class Spot
        {
            public int shelf = -1;        // index into the bag's shelves; -1 = the swap sign, the food and the hookah
            public int food = -1;         // 0 / 1 / 2 = 烤串 / 便当 / 拼盘 on this shelf
            public bool hookah;
            public float x;
            public Transform root;
            public SpriteRenderer board, icon;
            public TextMesh price;
        }

        readonly List<Spot> spots = new List<Spot>();
        LevelDirector level;
        GearBag soloBag;
        GearBag bag => LanSession.Active ? LanProgress.LocalGear ?? Nothing : soloBag;   // a guest's is a new copy with every snapshot
        static readonly GearBag Nothing = new GearBag();
        int chapter, seenVersion = -1;

        internal static GearStall Build(LevelDirector level, Transform parent, GearBag bag, int chapter)
        {
            var go = new GameObject("Gear stall");
            go.transform.SetParent(parent);
            var s = go.AddComponent<GearStall>();
            s.level = level; s.soloBag = bag; s.chapter = chapter;
            s.Lay();
            return s;
        }

        GearDesign G => DesignData.Current.gear;
        internal int SwapPrice => StallTrade.SwapPrice(bag);
        internal int ShelfCount => bag.stall.Count;
        /// The gear shelves as drawn: the price on each, "-" for an empty one (for the checks).
        internal string Drawn => string.Join(" ", spots.Where(s => s.shelf >= 0).Select(s => s.icon.enabled ? s.price.text : "-"));

        internal static int PriceOf(GearDesign g, string q) => (int)(q == "legend" ? g.Sim("priceLegend", 50) :
            q == "epic" ? g.Sim("priceEpic", 35) : q == "elite" ? g.Sim("priceElite", 20) : g.Sim("priceCommon", 10));

        void Lay()
        {
            foreach (var spot in spots) if (spot.root) Destroy(spot.root.gameObject);
            spots.Clear();
            for (int i = 0; i < bag.stall.Count; i++) spots.Add(MakeSpot(i, FirstShelfX + i * ShelfStep));
            int n = bag.stall.Count;
            spots.Add(MakeSpot(-1, StallTrade.SwapX(n)));
            // 回血: three plates and the hookah after the gear (HP carries across maze rooms)
            for (int t = 0; t < 3; t++) { var f = MakeSpot(-1, StallTrade.FoodX(n, t), food: t); }
            MakeSpot(-1, StallTrade.HookahX(n), hookah: true);
            // the counter, the meerkat behind it (LevelDirector.BeginGearStall), the gear shelves in front
            counter = WorldUtil.Rect(transform, "counter", new Vector3(CounterX, DepthBody.ScreenY(CounterDepth), 0), new Vector2(3f, 3.4f), Color.white,
                DepthBody.Order(CounterDepth) + 5);
            counter.enabled = GameSprites.Use(counter, "shop-merchant-stall", 260 * GearField.PropScale);
            ItemLook.Dress(counter);
            ItemLook.Stand(counter.transform.parent, "counter shadow", CounterX, CounterDepth, 2.4f);
        }

        SpriteRenderer counter;
        internal static float CounterX => FirstShelfX - 2.3f;
        internal const float CounterDepth = ShelfDepth + .3f;

        Spot MakeSpot(int shelf, float x, int food = -1, bool hookah = false)
        {
            var spot = new Spot { shelf = shelf, x = x, food = food, hookah = hookah };
            if (food >= 0 || hookah) spots.Add(spot);
            bool sign = shelf < 0 && food < 0 && !hookah;
            spot.root = new GameObject(hookah ? "Stall hookah" : food >= 0 ? "Stall food " + food : sign ? "Stall swap sign" : "Stall shelf " + shelf).transform;
            spot.root.SetParent(transform);
            var ground = new Vector3(x, DepthBody.ScreenY(ShelfDepth), 0);
            int order = DepthBody.Order(ShelfDepth);
            float shelfH = 95 * GearField.PropScale;
            if (hookah)
            {   // the hookah stands on the floor
                spot.board = WorldUtil.Rect(spot.root, "hookah", ground + Vector3.up * (110 * GearField.PropScale / 2), new Vector2(.6f, 1.2f), new Color32(0x6A, 0x8A, 0x9A, 0xFF), order);
                if (GameSprites.Use(spot.board, "shop-hookah", 75 * GearField.PropScale)) { spot.board.color = Color.white; spot.board.transform.position = ground; }   // drawn art stands on its bottom edge
            }
            else if (sign)
            {   // drawn sign wanted (art hook shop-swap-sign); until then only the words
                spot.board = WorldUtil.Rect(spot.root, "sign", ground + Vector3.up * .5f, new Vector2(.45f, .7f), Color.white, order);
                spot.board.enabled = GameSprites.Use(spot.board, "shop-swap-sign", .6f);
                spot.board.transform.position = ground;
            }
            else
            {
                spot.board = WorldUtil.Rect(spot.root, "shelf", ground + Vector3.up * (shelfH / 2), new Vector2(1f, shelfH), new Color32(0x5B, 0x3E, 0x24, 0xFF), order);
                if (GameSprites.Use(spot.board, "shop-merchant-shelf", 95 * GearField.PropScale)) { spot.board.color = Color.white; spot.board.transform.position = ground; }
            }
            spot.icon = WorldUtil.Rect(spot.root, "icon", ground + Vector3.up * (shelfH - .12f), new Vector2(.5f, .5f), Color.white, order + 2);   // drawn icons stand on their bottom edge, on the shelf top
            var text = new GameObject("price");
            text.transform.SetParent(spot.root, false);
            text.transform.position = ground + Vector3.up * (hookah ? 1.45f : sign ? (spot.board.enabled ? .13f : .35f) : shelfH * .45f);   // on the drawn sign: its blank strip at the foot
            spot.price = text.AddComponent<TextMesh>();
            spot.price.characterSize = .04f; spot.price.fontSize = 48; spot.price.anchor = TextAnchor.MiddleCenter;
            spot.price.font = UiSkin.Font;
            if (UiSkin.Font) text.GetComponent<MeshRenderer>().sharedMaterial = UiSkin.Font.material;
            text.GetComponent<MeshRenderer>().sortingOrder = order + 3;
            if (!hookah && !sign)
            {   // the drawn price plate behind the number (shop-price-tag, bottom pivot): nothing until the art is in
                var tag = WorldUtil.Rect(spot.root, "price tag", text.transform.position, new Vector2(.5f, .17f), Color.white, order + 2);
                tag.enabled = GameSprites.Use(tag, "shop-price-tag", .5f);
                if (tag.enabled) tag.transform.position = text.transform.position - Vector3.up * tag.bounds.size.y / 2;
            }
            // the furniture stands in the room's light with a shadow of its own; what lies on it has its halo (Paint)
            ItemLook.Dress(spot.board);
            if (spot.board.enabled) ItemLook.Stand(spot.root, "shadow", x, ShelfDepth, sign ? .5f : hookah ? .7f : .95f);
            Paint(spot);
            return spot;
        }

        void Update()
        {
            if (seenVersion == GearBag.Version) return;
            if (LanSession.Active && LanProgress.LocalGear == null) return;
            seenVersion = GearBag.Version;
            if (spots.FindAll(s => s.shelf >= 0).Count != bag.stall.Count) Lay();
            else foreach (var s in spots) Paint(s);
        }

        void Paint(Spot spot)
        {
            if (spot.food >= 0)
            {
                spot.icon.color = Color.white;
                spot.icon.enabled = GameSprites.Use(spot.icon, GearField.FoodArt[spot.food], GearField.FoodPixels[spot.food] * GearField.PropScale);
                ItemLook.Dress(spot.icon, ItemLook.FoodColour, ItemLook.Plain);
                spot.price.text = StallTrade.FoodPrice(spot.food).ToString();
                spot.price.color = new Color32(0xF2, 0xE6, 0xC8, 0xFF);
                return;
            }
            if (spot.hookah)
            {
                spot.icon.enabled = false;
                spot.price.text = "";   // the pipe is drawn
                spot.price.color = new Color32(0xF2, 0xE6, 0xC8, 0xFF);
                return;
            }
            if (spot.shelf < 0)
            {
                spot.icon.enabled = false;
                spot.price.text = SwapPrice.ToString();   // the drawn sign says 换货 by its arrows
                spot.price.color = new Color32(0xF2, 0xC1, 0x4E, 0xFF);
                return;
            }
            var shelf = bag.stall[spot.shelf];
            var item = shelf.sold ? null : DesignData.Current.Item(shelf.id);
            spot.icon.enabled = item != null;
            spot.price.text = item != null ? PriceOf(G, shelf.q).ToString() : "";
            spot.price.color = item != null ? LanMenu.QualityColor(shelf.q) : Color.white;
            if (item == null) return;
            spot.icon.color = LanMenu.QualityColor(shelf.q);
            if (!string.IsNullOrEmpty(item.icon) && GameSprites.Use(spot.icon, item.icon, .7f)) spot.icon.color = Color.white;
            ItemLook.Dress(spot.icon, shelf.q);
        }

        Spot At(Vector2 at)
        {
            Spot best = null;
            float bestDx = Reach;
            foreach (var spot in spots)
            {
                float dx = Mathf.Abs(spot.x - at.x);
                if (dx <= bestDx && Mathf.Abs(ShelfDepth - at.y) <= DepthReach) { bestDx = dx; best = spot; }
            }
            return best;
        }

        /// The E prompt for the shelf the hero stands at, or null.
        internal string Hint(Vector2 at)
        {
            var spot = At(at);
            if (spot == null) return null;
            int funds = LevelHud.LocalCurrency;
            Health(out int hp, out int maxHp);
            if (spot.food >= 0)
            {
                int fp = StallTrade.FoodPrice(spot.food);
                // the plate and its price; nothing to buy at full health
                if (hp >= maxHp) return null;
                string what = PromptArt.Icon(GearField.FoodArt[spot.food]) + " " + PromptArt.Funds(fp, funds);
                return funds >= fp ? "E " + what : what;
            }
            if (spot.hookah)
            {
                if (hp >= maxHp) return null;
                int pipe = StallTrade.HookahPrice(hp, maxHp);
                string what = PromptArt.Icon("shop-hookah") + " " + PromptArt.Funds(pipe, funds);
                return funds >= pipe ? "E " + what : what;
            }
            if (spot.shelf < 0) return (funds >= SwapPrice ? "E " : "") + PromptArt.Funds(SwapPrice, funds);
            var shelf = bag.stall[spot.shelf];
            if (shelf.sold) return null;
            var item = DesignData.Current.Item(shelf.id);
            if (item == null) return null;
            int price = PriceOf(G, shelf.q);
            // the piece's name in its quality colour, and the price (red when short)
            string name = PromptArt.Tint(LanMenu.QualityColor(shelf.q)) + item.name + PromptArt.Untint + "  ";
            return (funds >= price && bag.HasRoomFor(item, null) ? "E " : "") + name + PromptArt.Funds(price, funds);   // no key with the backpack full
        }

        /// The piece on the shelf the hero stands at and its price, for the plate; null at the food, the hookah and the signs.
        internal GearOwned PieceAt(Vector2 at, out int price)
        {
            price = 0;
            var spot = At(at);
            if (spot == null || spot.shelf < 0 || spot.food >= 0 || spot.hookah) return null;
            var shelf = bag.stall[spot.shelf];
            var item = shelf.sold ? null : DesignData.Current.Item(shelf.id);
            if (item == null) return null;
            price = PriceOf(G, shelf.q);
            return new GearOwned(item, "商人", shelf.q);
        }

        /// The hero of this machine: a co-op guest reads its seat's row of the HUD.
        void Health(out int hp, out int maxHp)
        {
            var hud = LanSession.Active ? LanWorld.LocalSeatHud : null;
            var hero = level ? level.Player : null;
            hp = hud != null ? hud.hp : hero ? hero.Hp : 0;
            maxHp = hud != null ? hud.maxHp : hero ? hero.maxHp : 0;
        }

        /// E at a shelf: buy what is on it, or swap the unsold ones at the sign.
        internal bool Use(Vector2 at, PlayerController buyer)
        {
            var spot = At(at);
            if (spot == null) return false;
            if (spot.food >= 0) return Deal(StallDeal.Food, spot.food, buyer);
            if (spot.hookah) return Deal(StallDeal.Hookah, 0, buyer);
            if (spot.shelf < 0) return Afford(SwapPrice) && Deal(StallDeal.Swap, 0, buyer);
            var shelf = bag.stall[spot.shelf];
            return !shelf.sold && Afford(PriceOf(G, shelf.q)) && Deal(StallDeal.Buy, spot.shelf, buyer);
        }

        static bool Afford(int price)
        {
            if (LevelHud.LocalCurrency >= price) return true;
            GameAudio.Play(GameAudio.Cue.Denied);
            return false;
        }

        bool Deal(StallDeal deal, int index, PlayerController buyer)
        {
            if (LanSession.Active) return LanProgress.TryStall(deal, index);   // a guest's answer is the next snapshot
            if (!StallTrade.Do(deal, index, bag, RunState.Current, buyer, chapter, -1)) return false;
            GearBag.Version++;
            CampaignState.Current.Save();
            return true;
        }

        /// Selling to the meerkat (from the gear page, while in its room): half the shelf price (主创 12-18, 策划稿第一百
        /// 二十一段; gear.json sim.sellShare). Returns the 经费 got, or -1.
        internal static int SellPrice(GearPiece p) =>
            Mathf.FloorToInt(PriceOf(DesignData.Current.gear, p.q) * (float)DesignData.Current.gear.Sim("sellShare", .5));

        internal int Sell(int packIndex)
        {
            if (packIndex < 0 || packIndex >= bag.pack.Count) return -1;
            int got = SellPrice(bag.pack[packIndex]);
            return Deal(StallDeal.Sell, packIndex, level ? level.Player : null) ? got : -1;
        }

        /// Developer walk: where a food shelf / the hookah stands.
        internal Vector2? FoodSpot(int food)
        {
            foreach (var spot in spots)
                if ((food >= 0 && spot.food == food) || (food < 0 && spot.hookah)) return new Vector2(spot.x, ShelfDepth - .5f);
            return null;
        }

        /// Developer walk: where the swap sign stands.
        internal Vector2? SwapSpot()
        {
            foreach (var spot in spots)
                if (spot.shelf < 0 && spot.food < 0 && !spot.hookah) return new Vector2(spot.x, ShelfDepth - .5f);
            return null;
        }

        /// Developer walk: where the next unsold shelf stands.
        internal Vector2? NextShelf()
        {
            foreach (var spot in spots)
                if (spot.shelf >= 0 && !bag.stall[spot.shelf].sold) return new Vector2(spot.x, ShelfDepth - .5f);
            return null;
        }
    }
}
