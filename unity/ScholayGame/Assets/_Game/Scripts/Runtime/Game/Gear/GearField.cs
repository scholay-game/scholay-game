using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The room's air-drop crates and the gear lying on the floor (收尾二 「清完房间落空投箱」). 迦翌学妹's ornithopter drops
    /// a crate from above the screen; it lands with the hero's flag in it; walking up to it opens it, and what is inside
    /// spills onto the floor in a row. E at a piece takes it (按 E 捡, 主创 12-21; worn at once when its slot has room, else
    /// into the backpack, not when the backpack is full: GearBag.HasRoomFor). A challenge room's crate holds more pieces
    /// than may be taken: taking one sends the rest away (2 选 1).
    /// 白 crates hold 经费 and sometimes a 散件. The plane passes over first (PlanePass).
    /// Co-op (on the host): every crate, piece and plate may carry a seat; only that seat's hero opens, takes or eats it
    /// (seat -1: anyone; solo is all -1 and only the player's own hero, not the computer teammates, picks up). Guests
    /// see it all through LanVisual; their E reaches the host as input (LanWorld), and the host sends each seat what lies
    /// in its reach (HintFor, read back with FromHint) for the plate over its hero.
    public sealed partial class GearField : MonoBehaviour
    {
        public static readonly string[] Colours = { "white", "green", "purple", "orange" };
        public static readonly string[] ColourNames = { "白", "绿", "紫", "橙" };
        const float OpenReach = 1.3f, TakeReach = .8f, PieceStep = 1.1f;

        sealed class Piece
        {
            public Transform root;
            public DepthBody body;
            public SpriteRenderer icon;
            public GearOwned owned;
            public float x, depth;
            public float fromX, wait, t;   // thrown out of a crate: from there, after this long (wait < 0: it lay here from the start)
            public int group;   // pieces from one crate share a group: a 2 选 1 crate's take empties its group
            public int groupPicks;
            public int seat = -1;
            public bool lies;
        }

        sealed class Food
        {
            public Transform root;
            public DepthBody body;
            public SpriteRenderer plate;
            public int tier;
            public float x, depth;
            public int seat = -1;
            public float Share => FoodShare(tier);
            public string Name => FoodNames[tier];
        }

        /// The three plates (烤串 / 便当 / 拼盘), their heal shares (economy.json food.small / mid / big) and art.
        internal static readonly string[] FoodArt = { "shop-food-small", "shop-food-medium", "shop-food-large" };
        internal static readonly string[] FoodNames = { "烤串", "便当", "拼盘" };
        internal static float FoodShare(int tier) => (float)DesignData.Current.economy.Food(tier == 0 ? "food.small" : tier == 1 ? "food.mid" : "food.big", tier == 0 ? .1 : tier == 1 ? .3 : .5);
        /// World width per source pixel for the drawn props (stall, shelf, hookah, food): one scale, so they sit in one layer.
        internal const float PropScale = .0115f;
        internal static readonly int[] FoodPixels = { 55, 45, 120 };

        readonly List<Food> foods = new List<Food>();
        internal int FoodLeft => foods.Count;

        /// A plate on the floor; walking over it eats it (not at full HP: it waits for later in the room).
        internal void DropFood(int tier, float x, float depth, int seat = -1)
        {
            tier = Mathf.Clamp(tier, 0, 2);
            var f = new Food { tier = tier, x = KeepX(x), depth = depth, seat = seat };
            f.root = new GameObject("Food " + FoodNames[tier]).transform;
            f.root.SetParent(transform);
            f.body = ItemLook.Stand(f.root, "food", f.x, f.depth, FoodPixels[tier] * PropScale * .9f);
            f.plate = ItemLook.Picture(f.body, "plate");
            if (!GameSprites.Use(f.plate, FoodArt[tier], FoodPixels[tier] * PropScale))
            {
                f.plate.sprite = SpriteFactory.Get(SpriteFactory.Kind.Square);
                f.plate.color = new Color32(0xC8, 0x8A, 0x4A, 0xFF);
            }
            ItemLook.Rest(f.plate);
            ItemLook.Dress(f.plate, ItemLook.FoodColour, ItemLook.Plain);
            f.plate.sortingOrder = f.body.SortingOrder + 1;
            foods.Add(f);
            LanVisual.Track(f.root);
        }

        readonly List<Piece> pieces = new List<Piece>();
        LevelDirector level;
        int nextGroup = 1;

        /// Pieces and crates still in the room (tests read them).
        internal int CratesLeft => crates.Count;
        /// Where the room's first crate fell (it stays known after the crate is opened): the bystanders' spot.
        internal Vector2? LandedAt { get; private set; }
        /// A crate has touched the floor: the ladders of those who came with it fall now (LevelDirector.Party).
        internal bool CrateDown { get; private set; }
        /// A crate is still on its way, or in its plane.
        internal bool CrateFalling => crates.Exists(c => !c.landed);
        /// A crate, closed or just opened, stands within `across` of x.
        internal bool CrateWithin(float x, float across) => crates.Exists(c => Mathf.Abs(c.x - x) < across) || opened.Exists(c => Mathf.Abs(c.x - x) < across);
        internal int PiecesLeft => pieces.Count;
        /// Where the next crate stands, else the next lying piece (developer walk).
        internal Vector2? Next()
        {
            foreach (var c in crates) return new Vector2(c.x, c.depth);
            foreach (var f in foods) return new Vector2(f.x, f.depth);
            foreach (var p in pieces) return new Vector2(p.x, p.depth);
            return null;
        }
        internal IEnumerable<GearOwned> Lying { get { foreach (var p in pieces) yield return p.owned; } }
        /// Where a lying piece is (checks), or null.
        internal Vector2? Where(GearOwned o) { foreach (var p in pieces) if (p.owned == o) return new Vector2(p.x, p.depth); return null; }
        /// Co-op checks (LanPlaytest gear): a seat's crates still standing, and where its next crate or piece is.
        internal int CratesOf(int seat) { int n = 0; foreach (var c in crates) if (c.seat == seat) n++; return n; }
        internal int CrateColourOf(int seat) { foreach (var c in crates) if (c.seat == seat) return c.colour; return -1; }
        /// Every lying piece's seat and spot (checks).
        /// The lying pieces, for the dev floor report (gearfloor).
        internal string Describe => string.Join("；", pieces.ConvertAll(p => $"{p.owned.item.name} 座 {p.seat} 在 {p.x:0.0},{p.depth:0.0} 落地 {p.lies} t {p.t:0.0} 开着 {isActiveAndEnabled}"));
        internal IEnumerable<(int seat, Vector2 at)> Spots { get { foreach (var p in pieces) if (p.lies) yield return (p.seat, new Vector2(p.x, p.depth)); } }
        internal int PiecesOf(int seat) { int n = 0; foreach (var p in pieces) if (p.seat == seat) n++; return n; }
        internal Vector2? NextOf(int seat)
        {
            foreach (var c in crates) if (c.seat == seat) return new Vector2(c.x, c.depth);
            foreach (var p in pieces) if (p.seat == seat) return new Vector2(p.x, p.depth);
            return null;
        }

        /// The campaign bot's walk: a crate first; then, of the lying pieces, the one `better` ranks highest (one pick
        /// of a 2 选 1 crate sends the rest away, so the bot takes the piece it wants); then a plate when the hero is
        /// hurt (food at full HP stays on the floor). Null when nothing here is worth a step.
        internal Vector2? NextFor(PlayerController hero, System.Func<GearOwned, double> better)
        {
            foreach (var c in crates) return new Vector2(c.x, c.depth);
            Piece best = null;
            double bestScore = double.NegativeInfinity;
            foreach (var p in pieces)
            {
                double s = better != null ? better(p.owned) : 0;
                if (best == null || s > bestScore) { best = p; bestScore = s; }
            }
            if (best != null) return new Vector2(best.x, best.depth);
            if (hero && hero.Hp < hero.maxHp) foreach (var f in foods) return new Vector2(f.x, f.depth);
            return null;
        }
        /// Fired when the hero takes a piece (tests and the HUD).
        internal static event System.Action<GearOwned, bool> Taken;
        /// Fired when the hero eats a plate off the floor (its tier; the campaign bot counts them).
        internal static event System.Action<int> Ate;

        internal static GearField Attach(LevelDirector level, Transform parent)
        {
            var go = new GameObject("Gear field");
            go.transform.SetParent(parent);
            var f = go.AddComponent<GearField>();
            f.level = level;
            return f;
        }

        /// Where a thing may lie across the room: within reach of a hero who stands clear of both side doors (a step into
        /// the door's own reach walks the hero out of the room, and leaves the thing behind).
        internal static float KeepX(float x) => Mathf.Clamp(x, LevelDirector.PlayerMinX + .4f, Mathf.Min(LevelDirector.PlayerMaxX, LevelDirector.ExitX) - .4f);

        /// The checks: the spot clear of both side doors nearest to `x`, and whether a piece there is in a hero's reach.
        internal static bool TakenClearOfDoors(float x)
        {
            float clear = Mathf.Clamp(x, LevelDirector.PlayerMinX + LevelDirector.SideDoorReach + .05f, LevelDirector.ExitX - LevelDirector.SideDoorReach - .05f);
            return Mathf.Abs(clear - x) <= TakeReach;
        }

        /// Fixed pieces (a story room's, 食梦貘's gift, the boss's) laid straight on the floor.
        internal void Lay(List<GearOwned> list, float x, float depth, int seat = -1)
        {
            int g = nextGroup++;
            for (int k = 0; k < list.Count; k++) AddPiece(list[k], x + (k - (list.Count - 1) * .5f) * PieceStep, depth, g, 0, seat);
        }

        static string Quality(int colour) => colour switch { 1 => "elite", 2 => "epic", 3 => "legend", _ => "common" };

        void AddPiece(GearOwned o, float x, float depth, int group, int groupPicks, int seat, float? fromX = null, float wait = -1f)
        {
            var p = new Piece { owned = o, x = KeepX(x), depth = depth, group = group, groupPicks = groupPicks, seat = seat, fromX = fromX ?? x, wait = wait };
            p.root = new GameObject("Gear " + o.item.name).transform;
            p.root.SetParent(transform);
            p.body = ItemLook.Stand(p.root, "piece", p.x, p.depth, .52f);
            p.icon = ItemLook.Picture(p.body, "icon");
            if (string.IsNullOrEmpty(o.item.icon) || !GameSprites.Use(p.icon, o.item.icon, .7f))
            {
                p.icon.sprite = SpriteFactory.Get(SpriteFactory.Kind.Square);
                p.icon.transform.localScale = Vector3.one * 1.5f;
                p.icon.color = LanMenu.QualityColor(o.q);
            }
            ItemLook.Dress(p.icon, o.q);   // its quality is the halo round it; no ring on the floor (the lead, 12-19)
            Place(p, 0f);
            pieces.Add(p);
            LanVisual.Track(p.root);
        }

        /// Who picks up here: solo, the player's own hero; co-op (host), every seat's hero.
        readonly List<PlayerController> pickers = new List<PlayerController>();
        void Pickers()
        {
            pickers.Clear();
            if (!level) return;
            if (!LanSession.Active) { if (level.Player) pickers.Add(level.Player); return; }
            if (!LanSession.IsHost) return;
            foreach (var h in level.Heroes) if (h && h.LanSeat >= 0) pickers.Add(h);
        }

        /// The hero (of the right seat) standing within reach of (x, depth) on the floor, or null.
        PlayerController Within(int seat, float x, float depth, float reach, float depthReach, bool hurt = false)
        {
            foreach (var h in pickers)
            {
                if (!h || !h.IsAlive || h.Body.height > .6f || (seat >= 0 && h.LanSeat != seat) || (hurt && h.Hp >= h.maxHp)) continue;
                if (Mathf.Abs(h.Body.x - x) <= reach && Mathf.Abs(h.Body.depth - depth) <= depthReach) return h;
            }
            return null;
        }

        // ---------------------------------------------------------------- 按 E 捡 (主创 12-21)
        /// The checks that walk onto crates and pieces: opened and taken by walking up, as before F and E (developer runs).
        internal static bool WalkOverTakes;

        /// The lying piece in `hero`'s reach: its own (or anyone's) first, the nearest; else another seat's, which it may
        /// only look at. Null when none.
        Piece InReach(PlayerController hero)
        {
            if (!hero || !hero.IsAlive || hero.Body.height > .6f) return null;
            Piece best = null; bool bestMine = false; float bestD = float.MaxValue;
            foreach (var p in pieces)
            {
                if (!p.lies) continue;
                float dx = Mathf.Abs(hero.Body.x - p.x), dd = Mathf.Abs(hero.Body.depth - p.depth);
                if (dx > TakeReach || dd > .7f) continue;
                bool mine = p.seat < 0 || p.seat == hero.LanSeat;
                float d = dx + dd;
                if (best == null || mine && !bestMine || mine == bestMine && d < bestD) { best = p; bestMine = mine; bestD = d; }
            }
            return best;
        }

        /// What lies in `hero`'s reach for its E (solo and the host; a guest reads its seat's HintFor): the piece, whether it
        /// is its own (another's: look, no key) and whether its bag has room for it (full: the key greyed). False: nothing.
        internal bool PieceNear(PlayerController hero, out GearOwned piece, out bool mine, out bool room)
        {
            var p = InReach(hero);
            piece = p?.owned;
            mine = p != null && (p.seat < 0 || p.seat == hero.LanSeat);
            room = mine && hero.Gear != null && hero.Gear.HasRoomFor(p.owned.item, hero.Def.id);
            return p != null;
        }

        /// E: takes the piece in `hero`'s reach when it is its own and its bag has room. True when it took one; E at a full
        /// bag plays the denied sound and is used up (true), E at another's piece is not (false: the next thing may take it).
        internal bool TakeAt(PlayerController hero)
        {
            if (!PieceNear(hero, out var piece, out bool mine, out bool room) || !mine) return false;
            if (!room) { GameAudio.Play(GameAudio.Cue.Denied); return true; }
            Take(pieces.FindIndex(x => x.owned == piece), hero);
            return true;
        }

        /// Marks the host's word to a seat about the piece in its reach (LanWorld.VehicleHint).
        internal const string PieceMark = "\u0003";

        /// The host's word for `hero`'s seat: the piece in reach as id, quality and two flags (its own, room), or null.
        internal string HintFor(PlayerController hero) =>
            PieceNear(hero, out var o, out bool mine, out bool room) ? $"{PieceMark}{o.item.id}\t{o.q}\t{(mine ? 1 : 0)}{(room ? 1 : 0)}" : null;

        /// A guest reads the host's word (HintFor) back: false when it is not about a piece.
        internal static bool FromHint(string hint, out GearOwned piece, out bool mine, out bool room)
        {
            piece = null; mine = room = false;
            if (hint == null || !hint.StartsWith(PieceMark)) return false;
            var parts = hint.Substring(PieceMark.Length).Split('\t');
            var item = parts.Length == 3 ? DesignData.Current?.Item(parts[0]) : null;
            if (item == null || parts[2].Length != 2) return false;
            piece = new GearOwned(item, "", parts[1]);
            mine = parts[2][0] == '1'; room = parts[2][1] == '1';
            return true;
        }

        /// The prompt over the hero (until the gear plate draws it, GearCard): the key when E takes it, the name in its
        /// quality's colour.
        internal static string Prompt(GearOwned piece, bool mine, bool room) =>
            (mine && room ? "E " : "") + PromptArt.Tint(LanMenu.QualityColor(piece.q)) + piece.item.name + PromptArt.Untint;

        void Update()
        {
            Pickers();
            TickCrates();
            for (int i = foods.Count - 1; i >= 0; i--)
            {
                var f = foods[i];
                var hero = Within(f.seat, f.x, f.depth, TakeReach, .7f, hurt: true);   // at full HP it stays on the floor
                if (!hero || !hero.HealFraction(f.Share)) continue;
                // eaten: the heal light and the potion sound, no words (the lead 12-18)
                FxClip.Play("heal-plus", hero.Center, hero.Body.SortingOrder + 9, width: 1.1f, share: true);
                GameAudio.At(GameAudio.Cue.Potion, hero.Body.x);
                Ate?.Invoke(f.tier);
                Gone(f.root);
                foods.RemoveAt(i);
                Saved();
            }
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                var p = pieces[i];
                if (!(p.lies = Place(p, Time.deltaTime)) || !WalkOverTakes) continue;   // still in the air; else E takes it (TakeAt)
                var taker = Within(p.seat, p.x, p.depth, TakeReach, .7f);
                if (!taker || taker.Gear == null) continue;
                Take(i, taker);
            }
        }

        /// Where a piece is drawn this frame: thrown out of its crate in an arc, one small bounce, then at rest. True: it lies.
        static bool Place(Piece p, float dt)
        {
            p.t += dt;
            float u = p.wait < 0f ? 1f : Mathf.Clamp01((p.t - p.wait) / ThrowSeconds), rest = p.wait < 0f ? 1f : p.t - p.wait - ThrowSeconds;
            bool lies = u >= 1f, hidden = p.wait >= 0f && p.t < p.wait;
            p.body.x = Mathf.Lerp(p.fromX, p.x, u);
            p.body.height = lies ? (rest < .16f ? .12f * Mathf.Sin(rest / .16f * Mathf.PI) : 0f) : .7f * (1f - u) + 1.15f * 4f * u * (1f - u);
            p.body.transform.localScale = Vector3.one * Mathf.Lerp(.55f, 1f, u * 2.5f);
            ItemLook.Rest(p.icon);
            p.icon.enabled = !hidden;
            p.body.shadow.GetComponent<ContactShadow>().Fade = hidden ? 0f : 1f;
            p.icon.sortingOrder = p.body.SortingOrder + 2;
            return lies;
        }

        void Open(Crate c, PlayerController hero)
        {
            c.openT = 0f;
            if (c.funds > 0)
            {   // the 经费 picture and the sum over the hero, no words
                RunState.For(hero)?.AddCurrency((int)c.funds);
                GearSign.Show(hero.Center + Vector3.up * 1.2f, "currency-funds", Color.white, $"+{c.funds:0}", new Color32(255, 224, 74, 255));
            }
            int g = nextGroup++;
            int n = c.inside.Count;
            float ahead = (hero.Body.x <= c.x ? 1f : -1f) * (c.boss ? 2.1f : 1.3f);   // spill on the far side, so nothing is taken by the opening step
            for (int k = 0; k < n; k++) AddPiece(c.inside[k], c.x + ahead + k * PieceStep * Mathf.Sign(ahead), c.depth, g, n > c.picks ? c.picks : 0, c.seat, c.x, (c.boss ? .42f : .24f) + k * ThrowGap);
            GameAudio.Action(GameAudio.Cue.CrateOpen, c.x);
            Remember();   // what spilled is the room's now, kept with it (Gear/GearDropping.cs)
            Saved();
        }

        /// Gone from the floor: guests drop their copy at once.
        static void Gone(Transform t)
        {
            LanVisual.End(t);
            Destroy(t.gameObject);
        }

        /// Save what a pickup changed: the campaign in solo, the voyage (and every machine's copy) in co-op.
        void Saved()
        {
            if (level && level.KeepsSpoils) { level.KeepSpoils(); return; }   // a won boss room comes back as it is now
            if (LanSession.Active) LanProgress.GearChanged();
            else CampaignState.Current.Save();
        }

        void Take(int i, PlayerController hero)
        {
            var p = pieces[i];
            var bag = hero.Gear;
            if (bag == null || !bag.HasRoomFor(p.owned.item, hero.Def.id)) return;
            bool worn = bag.Add(p.owned.item, hero.Def.id, p.owned.from, p.owned.q);
            Gone(p.root);
            pieces.RemoveAt(i);
            // the piece's icon flies onto the hero (worn) or into the pack, with the pickup sound; no words
            GearSign.Fly(p.owned.item.icon, p.icon.transform.position, hero, intoBag: !worn, quality: p.owned.q);
            GameAudio.Pickup(hero);
            Taken?.Invoke(p.owned, worn);
            if (p.groupPicks > 0)
            {   // a 2 选 1 crate: count what this group has given; at its picks, the rest of the group goes
                int taken = 1 + takenByGroup.GetValueOrDefault(p.group);
                takenByGroup[p.group] = taken;
                // the ones not taken fade where they lie (the choice is made), no words
                if (taken >= p.groupPicks)
                    for (int k = pieces.Count - 1; k >= 0; k--)
                        if (pieces[k].group == p.group)
                        {
                            FxClip.Play("blink-out", pieces[k].icon.transform.position, pieces[k].icon.sortingOrder + 1, width: .9f, share: true);
                            Gone(pieces[k].root); pieces.RemoveAt(k);
                        }
            }
            Remember();   // the room's kept floor follows (Gear/GearDropping.cs)
            Saved();
        }

        readonly Dictionary<int, int> takenByGroup = new Dictionary<int, int>();
    }
}
