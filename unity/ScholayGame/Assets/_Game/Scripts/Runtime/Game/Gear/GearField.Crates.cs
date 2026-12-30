using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// An air-drop crate's three moves (the lead, 12-19): down on its canvas parachute, rocking; a squash, a ring of dust and
    /// the canvas settling back on the lid; and, when its hero opens it, the latch, the lid, the light inside and the pieces
    /// thrown out one by one. The empty chest stands for a while and fades. Frames outing-airdrop-chest-<colour>-00…13:
    /// 0–1 canvas open, 2–7 coming down (7 is the closed chest), 8–13 opening (13: empty).
    /// Opened by hand (主创 12-22: 「空投箱不要走近就打开，要交互或者被打一下才开。自己只能开自己箱子。」): F beside it, or any
    /// blow of its hero's; walking up does nothing. Its little flag is its hero's. A closed crate is in nobody's way: no body,
    /// shots and lunges go on past it; it stays with the room, closed, when the party leaves (GearDropping.cs).
    public sealed partial class GearField
    {
        internal const float FallSeconds = .78f, SettleSeconds = .42f, OpenSeconds = .5f;
        const float FallHeight = 8.5f, ThrowSeconds = .36f, ThrowGap = .09f, EmptySeconds = 2.4f, FadeSeconds = .7f;
        const float ChestWidth = 2.5f;   // the frame's world width; the box is 1.2 of it
        const int ClosedFrame = 7, EmptyFrame = 13;
        const int FlagFrames = 8;
        const float FlagRate = 8f;   // frames a second: one wave along the flag

        sealed class Crate : IBlowTarget
        {
            public Transform root;
            public DepthBody body;
            public SpriteRenderer box, flag, light;
            public ItemLook look, flagLook;
            public Sprite[] wave;   // the flag in the wind, looping (scripts/flag_wave.py)
            public Sprite[] frames;   // null: no frames drawn for this colour yet, the one picture stands in
            public float x, depth, t, openT = -1f, sway;
            public int colour, picks;
            public double funds;
            public List<GearOwned> inside;
            public bool landed;
            public bool boss;   // a 首领宝箱
            public int seat = -1;
            public string hero;
            public Enemy target;   // what a blow reaches, once it stands
            public GearField field;
            public PlayerController struckBy;

            public float Fall => boss ? BossFallSeconds : FallSeconds;
            public float Reach => boss ? OpenReach + .8f : OpenReach;
            public bool LetsPast => true;
            /// A blow of its own hero's (a summon's too): it opens in the field's next Update. A status tick is none.
            public bool Struck(ICombatant owner, in HitInfo info)
            {
                if (openT >= 0f || struckBy || info.tick || owner is not PlayerController by || !field || !field.pickers.Contains(by) || !field.Mine(this, by)) return false;
                struckBy = by;
                return true;
            }
        }

        /// 首领宝箱 (the lead, 12-29: 「用甲」, 「大一点、华丽一点」): the expedition's iron chest, boss-chest-purple / orange-00 (shut) … 07
        /// (open), its lock the hexagram disc. No plane and no canvas: it falls straight down where the boss fell and strikes hard.
        /// Opened as any crate, by its own hero; open, it stays standing.
        internal const float BossChestStep = 3.4f;
        const float BossFallSeconds = .46f, BossOpenSeconds = .72f, BossChestWidth = 256f * PropScale, BossHalfWidth = 1.3f;
        const int BossFrames = 8;

        internal void DropBossChest(int colour, List<GearOwned> inside, int picks, double funds, float x, float depth, string hero, int seat, float wait)
        {
            var spot = ClearSpot(KeepX(Mathf.Clamp(x, LevelDirector.PlayerMinX + BossHalfWidth + .3f, LevelDirector.PlayerMaxX - BossHalfWidth - .3f)), Mathf.Clamp(depth, .5f, DepthBody.MaxDepth - .9f), chest: true);
            var c = MakeCrate(colour, inside, picks, funds, spot.x, spot.y, hero, seat, boss: true);
            c.t = -wait;
            Draw(c, 0f);
            LanVisual.Track(c.root);
            if (LandedAt == null || spot.x > LandedAt.Value.x) LandedAt = spot;   // whoever comes along stands on the right of them all
            GameAudio.Action(GameAudio.Cue.CrateFall, c.x, pitch: .8f);
        }
        internal bool BossChestOf(int seat, out int colour, out Vector2 at)
        {
            foreach (var c in crates) if (c.boss && c.seat == seat) { colour = c.colour; at = new Vector2(c.x, c.depth); return true; }
            colour = -1; at = default; return false;
        }

        const float CrateHalfWidth = .6f, CrateHeight = 1.75f;   // a pupil's cage's height, over its lid: sparks and arrows in an arc reach it too
        bool Mine(Crate c, PlayerController hero) => c.seat < 0 || hero.LanSeat == c.seat;

        readonly List<Crate> crates = new List<Crate>();
        readonly List<Crate> opened = new List<Crate>();   // given out already: the lid's move, then the empty chest

        /// The free floor nearest to (x, depth) a crate can come down on: not on another crate (its pieces need room beside it),
        /// on something lying there, on anybody, on a prop, or off the walkable ground. Nothing free about: (x, depth) itself.
        internal Vector2 ClearSpot(float x, float depth, bool chest = false)
        {
            var wanted = new Vector2(x, depth);
            if (Free(wanted, chest)) return wanted;
            // nothing free nearby (a boss room full of chests, crates and heroes): further off, then closer together
            foreach (var (reach, tight) in new[] { (10, false), (16, false), (20, true) })
            {
                var best = wanted;
                float nearest = float.MaxValue;
                for (int i = -reach; i <= reach; i++)
                    for (int k = -6; k <= 6; k++)
                    {
                        var at = new Vector2(x + i * .7f, depth + k * .6f);
                        float far = Mathf.Abs(i * .7f) + Mathf.Abs(k * .6f) * 1.5f;
                        if (far >= nearest || at.y < .4f || at.y > DepthBody.MaxDepth - .8f || KeepX(at.x) != at.x || !Free(at, chest, tight)) continue;
                        nearest = far; best = at;
                    }
                if (nearest < float.MaxValue) return best;
            }
            return wanted;
        }

        internal bool Free(Vector2 at, bool chest = false, bool tight = false)
        {
            float wide = chest ? BossHalfWidth - CrateHalfWidth : 0f;
            bool On(float x, float depth, float across, float deep) => Mathf.Abs(x - at.x) < across + wide && Mathf.Abs(depth - at.y) < deep;
            float More(Crate c) => c.boss ? BossHalfWidth - CrateHalfWidth : 0f;
            bool atBoss = crates.Exists(c => c.boss);   // the companions stand there for good: nothing comes down behind them
            if (level && level.LadderComesTo(at)) return false;
            if (tight)
            {
                foreach (var c in crates) if (On(c.x, c.depth, 1.6f + More(c), 1.1f) || c.boss && On(c.x, c.depth, 1.2f + More(c), 2.6f)) return false;
                return !RoomProp.StandsWithin(at, 1.6f, 1f) && FunFishing.OffBasin(at) == at && (RoomSpace.Walk == null || RoomSpace.Walk.Free(at.x, at.y));
            }
            foreach (var c in crates) if (chest && c.boss ? On(c.x, c.depth, BossChestStep - .7f - .05f, 1.4f) : On(c.x, c.depth, 3.2f + More(c), 1.1f) || On(c.x, c.depth, 1.8f + More(c), 2.3f)) return false;   // nor drawn over one
            foreach (var c in opened) if (On(c.x, c.depth, 1.7f + More(c), .8f)) return false;
            foreach (var p in pieces) if (On(p.x, p.depth, 1.2f, .7f)) return false;   // where it comes to lie, thrown or not
            foreach (var b in DepthBody.All)
                if (b && b.isActiveAndEnabled && !b.GetComponent<Critter>() && !(chest && b.GetComponent<Enemy>()) && !b.transform.IsChildOf(transform) && On(b.x, b.depth, 1.3f, atBoss ? 2.6f : 1.7f)) return false;
            foreach (var f in foods) if (On(f.x, f.depth, 1.2f, .7f)) return false;
            if (RoomProp.StandsWithin(at, 2.1f, 1.2f)) return false;
            return FunFishing.OffBasin(at) == at && (RoomSpace.Walk == null || RoomSpace.Walk.Free(at.x, at.y));
        }

        /// A crate falls at (x, depth), or at the nearest free spot; `exact`: there and nowhere else (past a trap's goal).
        internal void DropCrate(int colour, List<GearOwned> inside, int picks, double funds, float x, float depth, string hero, int seat = -1, bool exact = false)
        {
            var spot = exact ? new Vector2(KeepX(x), depth) : ClearSpot(KeepX(x), depth);
            var c = MakeCrate(colour, inside, picks, funds, spot.x, spot.y, hero, seat);
            c.t = -PlanePass.SecondsTo(transform.parent, c.x, c.depth, out bool began);
            if (began) LanWorld.SharePlane(c.x, c.depth);
            Draw(c, 0f);
            LanVisual.Track(c.root);
            LandedAt ??= spot;
            GameAudio.Action(GameAudio.Cue.CrateFall, c.x);
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        /// Two crates one over the other, or one behind a 首领宝箱's lid; null when each stands clear.
        internal string TestCratesOver()
        {
            foreach (var a in crates)
                foreach (var b in crates)
                    if (a != b && Mathf.Abs(a.x - b.x) < (a.boss ? 1.9f : 1.2f) && (Mathf.Abs(a.depth - b.depth) < .9f || a.boss && b.depth > a.depth && b.depth - a.depth < 2.2f))
                        return $"crates at {a.x:0.0}, {a.depth:0.0} and {b.x:0.0}, {b.depth:0.0} stand over one another";
            return null;
        }
#endif

        /// A crate left closed in this room earlier: it stands where it stood.
        void StandCrate(MazeFloorGear k)
        {
            var inside = new List<GearOwned>();
            foreach (var p in k.inside) if (GearBag.Own(p) is { } o) inside.Add(o);
            var c = MakeCrate(k.crate - 1, inside, k.picks, k.funds, k.x, k.depth, k.hero, k.seat, k.boss);
            c.t = FallSeconds + SettleSeconds + 1f;
            c.landed = true;
            Draw(c, 0f);
            LanVisual.Track(c.root);
        }

        Crate MakeCrate(int colour, List<GearOwned> inside, int picks, double funds, float x, float depth, string hero, int seat, bool boss = false)
        {
            var c = new Crate { boss = boss, field = this, hero = hero, x = x, depth = depth, colour = Mathf.Clamp(colour, 0, 3), inside = inside, picks = picks, funds = funds, seat = seat, sway = Random.value < .5f ? 1f : -1f };
            c.root = new GameObject((boss ? "Boss chest " : "Air-drop crate ") + ColourNames[c.colour]).transform;
            c.root.SetParent(transform);
            c.body = ItemLook.Stand(c.root, "crate", x, depth, boss ? 2.5f : 1.15f, FallHeight, reach: FallHeight);
            c.box = ItemLook.Picture(c.body, "box");
            string name = (boss ? "boss-chest-" + (c.colour >= 3 ? "orange" : "purple") : "outing-airdrop-chest-" + Colours[c.colour]) + "-";
            if (GameSprites.Get(name + "00"))
            {
                c.frames = new Sprite[boss ? BossFrames : EmptyFrame + 1];
                for (int i = 0; i < c.frames.Length; i++) c.frames[i] = GameSprites.Get(name + i.ToString("00"));
                c.box.sprite = c.frames[0];
                c.box.transform.localScale = Vector3.one * ((boss ? BossChestWidth : ChestWidth) / c.box.sprite.bounds.size.x);
            }
            else if (!GameSprites.Use(c.box, "outing-airdrop-crate-" + Colours[c.colour], 1.25f)) c.box.enabled = false;
            c.look = ItemLook.Dress(c.box);
            c.flag = ItemLook.Picture(c.body, "flag");
            if (GameSprites.Use(c.flag, "outing-airdrop-flag-" + hero, boss ? .8f : .63f))
            {
                c.flagLook = ItemLook.Dress(c.flag);
                if (GameSprites.Get("outing-airdrop-flag-" + hero + "-w0"))
                {
                    c.wave = new Sprite[FlagFrames];
                    for (int i = 0; i < c.wave.Length; i++) c.wave[i] = GameSprites.Get("outing-airdrop-flag-" + hero + "-w" + i);
                }
            }
            else c.flag.enabled = false;
            c.flag.transform.localPosition = boss ? new Vector3(1.02f, 1.2f, 0) : new Vector3(.7f, .96f, 0);   // planted on the lid's corner, clear of the canvas; it goes with the lid
            c.light = ItemLook.Picture(c.body, "light");
            c.light.sprite = SceneAmbience.Soft;
            ItemLook.Glow(c.light);
            c.light.enabled = false;
            crates.Add(c);
            return c;
        }

        static bool Stands(Crate c) => c.t >= c.Fall + SettleSeconds;

        void SetTarget(Crate c)
        {
            var go = new GameObject("Crate target");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            c.target = go.AddComponent<Enemy>();
            c.target.InitCage(c, c.x, c.depth, c.boss ? BossHalfWidth : CrateHalfWidth, CrateHeight, "空投箱");
            go.SetActive(true);
        }

        /// The closed crate `hero` stands beside and may open; null: none.
        Crate CrateNear(PlayerController hero)
        {
            if (!hero || !hero.IsAlive || hero.Body.height > .6f) return null;
            Crate best = null; float bestD = float.MaxValue;
            foreach (var c in crates)
            {
                if (!Stands(c) || !Mine(c, hero)) continue;
                float dx = Mathf.Abs(hero.Body.x - c.x), dd = Mathf.Abs(hero.Body.depth - c.depth);
                if (dx > c.Reach || dd > .9f || dx + dd >= bestD) continue;
                best = c; bestD = dx + dd;
            }
            return best;
        }
        internal bool CanOpen(PlayerController hero) => CrateNear(hero) != null;

        /// F: opens `hero`'s own crate beside it. False: none there.
        internal bool OpenAt(PlayerController hero)
        {
            var c = CrateNear(hero);
            if (c == null) return false;
            hero.InteractPose();
            OpenNow(c, hero);
            return true;
        }

        void OpenNow(Crate c, PlayerController hero)
        {
            crates.Remove(c);   // before Open: what is kept for the room is without it
            opened.Add(c);
            if (c.target) Destroy(c.target.gameObject);
            Open(c, hero);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// For the checks: five crates for the spot a hero stands on. Null when each finds one of its own, clear of the heroes.
        internal string TestPile(float x, float depth)
        {
            var spots = new List<Vector2>();
            for (int i = 0; i < 5; i++)
            {
                var at = ClearSpot(KeepX(x), depth);
                foreach (var h in level.Heroes)
                    if (h && Mathf.Abs(h.Body.x - at.x) < 1.2f && Mathf.Abs(h.Body.depth - at.y) < .6f) return $"one would land on a hero at {at}";
                foreach (var other in spots)
                    if (Mathf.Abs(other.x - at.x) < 1.7f && Mathf.Abs(other.y - at.y) < 2.2f) return $"two on one spot, {other} and {at}";
                spots.Add(at);
                crates.Add(new Crate { x = at.x, depth = at.y });
            }
            crates.RemoveRange(crates.Count - 5, 5);
            Debug.Log("[LanTest] crates: five for one spot stand at " + string.Join(" ", spots));
            return null;
        }
#endif

        void TickCrates()
        {
            for (int i = crates.Count - 1; i >= 0; i--)
            {
                var c = crates[i];
                Draw(c, c.t < 0f && LoadingScreen.Dark ? 0f : Time.deltaTime);   // its plane waits too
                if (!Stands(c)) continue;   // only once it stands still
                if (!c.target) SetTarget(c);
                var hero = c.struckBy ? c.struckBy : WalkOverTakes ? Within(c.seat, c.x, c.depth, c.Reach, .9f) : null;
                if (hero) OpenNow(c, hero);
            }
            for (int i = opened.Count - 1; i >= 0; i--)
            {
                var c = opened[i];
                Draw(c, Time.deltaTime);
                if (c.boss || c.openT < OpenSeconds + EmptySeconds + FadeSeconds) continue;
                Gone(c.root);
                opened.RemoveAt(i);
            }
        }

        void Draw(Crate c, float dt)
        {
            float before = c.t;
            c.t += dt;
            bool aboard = c.t < 0f;   // the plane has not let go of it yet
            c.box.enabled = !aboard && c.box.sprite; c.flag.enabled = !aboard && c.flagLook;
            if (c.body.shadow) c.body.shadow.GetComponent<ContactShadow>().Fade = aboard ? 0f : 1f;
            if (aboard) { c.body.height = FallHeight; return; }
            if (c.wave != null) c.flag.sprite = c.wave[(int)((c.t + Mathf.Abs(c.x)) * (c.landed ? FlagRate : FlagRate * 1.8f)) % c.wave.Length];   // harder on the way down
            if (c.boss) { DrawBossChest(c, dt); return; }
            float fall = Mathf.Clamp01(c.t / FallSeconds), left = 1f - fall, settle = c.t - FallSeconds;
            // the canvas holds it back: fast from above the screen, slower toward the floor, still with some weight at the end
            c.body.height = FallHeight * (.3f * left + .7f * left * left);
            float rock = Mathf.Sin(c.t * 5.2f) * left * c.sway;
            c.body.x = c.x + rock * .28f;
            c.body.transform.localRotation = Quaternion.Euler(0, 0, -rock * 6f);
            if (!c.landed && settle >= 0f) { c.landed = CrateDown = true; Land(c); }

            int frame = 0;
            var squash = Vector2.one;
            if (settle < 0f) frame = (int)(c.t * 7f) % 2;
            else
            {
                frame = Mathf.Min(ClosedFrame, 2 + (int)(settle / SettleSeconds * (ClosedFrame - 2)));
                float s = (.16f + .035f * c.colour) * Mathf.Exp(-9f * settle) * Mathf.Cos(21f * settle);
                squash = new Vector2(1f + .6f * s, 1f - s);
            }
            float alpha = 1f, glow = 0f;
            if (c.openT >= 0f)
            {
                c.openT += dt;
                frame = Mathf.Min(EmptyFrame, ClosedFrame + 1 + (int)(c.openT / OpenSeconds * (EmptyFrame - ClosedFrame)));
                float kick = .07f * Mathf.Exp(-8f * c.openT) * Mathf.Sin(26f * c.openT);   // the lid thrown back rocks the box
                squash = new Vector2(1f - .6f * kick, 1f + kick);
                alpha = 1f - Mathf.Clamp01((c.openT - OpenSeconds - EmptySeconds) / FadeSeconds);
                glow = Mathf.Clamp01((c.openT - .14f) / .2f) * (1f - Mathf.Clamp01((c.openT - 1f) / .6f));
            }
            c.body.transform.localScale = new Vector3(squash.x, squash.y, 1f);
            int order = c.body.SortingOrder;
            if (c.frames != null) c.box.sprite = c.frames[frame];
            c.box.sortingOrder = order; c.flag.sortingOrder = order - 1; c.light.sortingOrder = order + 2;
            c.box.color = new Color(1f, 1f, 1f, alpha);
            c.flag.color = new Color(1f, 1f, 1f, c.openT < 0f ? 1f : 1f - Mathf.Clamp01(c.openT / .16f));
            if (c.body.shadow) c.body.shadow.GetComponent<ContactShadow>().Fade = alpha;
            c.light.enabled = glow > 0f;
            if (glow > 0f)
            {
                var q = LanMenu.QualityColor(Best(c));
                c.light.color = new Color(q.r, q.g, q.b, .42f * glow);
                c.light.transform.localPosition = new Vector3(0f, .86f, 0f);
                c.light.transform.localScale = new Vector3(1.5f, 1.15f + .2f * glow, 1f);
            }
        }

        /// Straight down, faster and faster; one heavy squash; the disc turns, the lid goes up and the light comes out of it.
        void DrawBossChest(Crate c, float dt)
        {
            float fall = Mathf.Clamp01(c.t / BossFallSeconds), settle = c.t - BossFallSeconds;
            c.body.height = FallHeight * (1f - fall * fall);
            if (!c.landed && settle >= 0f) { c.landed = CrateDown = true; Land(c); }
            var squash = Vector2.one;
            if (settle >= 0f) { float s = .2f * Mathf.Exp(-8f * settle) * Mathf.Cos(19f * settle); squash = new Vector2(1f + .5f * s, 1f - s); }
            int frame = 0; float glow = 0f, flag = 1f;
            if (c.openT >= 0f)
            {
                c.openT += dt;
                frame = Mathf.Min(BossFrames - 1, (int)(c.openT / BossOpenSeconds * BossFrames));
                float kick = .05f * Mathf.Exp(-7f * c.openT) * Mathf.Sin(24f * c.openT);
                squash = new Vector2(1f - .6f * kick, 1f + kick);
                glow = Mathf.Clamp01((c.openT - .3f) / .25f) * (1f - .8f * Mathf.Clamp01((c.openT - 1.6f) / 1.2f));   // a little of it stays in the open chest
                flag = 1f - Mathf.Clamp01((c.openT - .3f) / .15f);
            }
            c.body.transform.localScale = new Vector3(squash.x, squash.y, 1f);
            int order = c.body.SortingOrder;
            if (c.frames != null) c.box.sprite = c.frames[frame];
            c.box.sortingOrder = order; c.flag.sortingOrder = order - 1; c.light.sortingOrder = order + 2;
            c.flag.color = new Color(1f, 1f, 1f, flag);
            c.light.enabled = glow > 0f;
            if (glow <= 0f) return;
            var q = LanMenu.QualityColor(Best(c));
            c.light.color = new Color(q.r, q.g, q.b, .42f * glow);
            c.light.transform.localPosition = new Vector3(0f, 1.25f, 0f);
            c.light.transform.localScale = new Vector3(2.7f, 1.9f + .3f * glow, 1f);
        }

        static readonly string[] Ranks = { "common", "elite", "epic", "legend", "holy", "fallen" };
        /// The light inside is the colour of the best piece in it, the crate's own when it holds none.
        static string Best(Crate c)
        {
            int best = System.Array.IndexOf(Ranks, Quality(c.colour));
            foreach (var o in c.inside) best = Mathf.Max(best, System.Array.IndexOf(Ranks, o.q));
            return Ranks[Mathf.Max(0, best)];
        }

        static void Land(Crate c)
        {
            var at = c.body.GroundPoint;
            if (c.boss)
            {
                FxClip.Play("fx-dust", at + new Vector3(0f, .8f, 0f), c.body.SortingOrder + 3, width: 6.2f, seconds: .7f, grow: 1.3f,
                    squash: .7f, tint: new Color(.86f, 1f, .95f, .6f), share: true);
                GameAudio.Action(GameAudio.Cue.CrateLand, c.x, pitch: .68f, gain: 1.15f);
                GameFeel.Shake(.13f, .24f); LanWorld.ShareShake(.13f, .24f);
                return;
            }
            float size = .95f + .18f * c.colour;
            FxClip.Play("fx-dust", at + new Vector3(0f, .72f, 0f), c.body.SortingOrder + 3, width: 3.1f * size, seconds: .55f, grow: 1.25f,
                squash: .8f, tint: new Color(.86f, 1f, .95f, .5f), share: true);
            GameAudio.Action(GameAudio.Cue.CrateLand, c.x, pitch: 1f - .05f * c.colour, gain: .8f + .07f * c.colour);
            float shake = .035f + .025f * c.colour, seconds = .12f + .02f * c.colour;
            GameFeel.Shake(shake, seconds);
            LanWorld.ShareShake(shake, seconds);
        }
    }
}
