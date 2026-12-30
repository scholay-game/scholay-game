using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Side = ScholayGame.CampaignState.MazeSide;

namespace ScholayGame
{
    /// 钓鱼 (coop49, 主创 12-20): one play at every fishing place (校园喷泉, 夜市捞金鱼, 能源池, 冷却水槽, 会堂喷泉, 许愿池),
    /// each pool painted into one of its chapter's rooms (PoolOf). E at the water's edge casts: 经费 each time, dearer every
    /// few casts, as many as the purse lasts. From then on the hero stands with its back to us and only K is heard: it
    /// strikes when the float goes under, works the piston of the slider (FishReel), and casts again. Walking away or L
    /// ends it. What is landed flies over the hero and flops on the floor behind it until its angler walks over it: only
    /// then it pays (FishCatch).
    /// The judge (solo, or the co-op host) takes the money, rolls each cast (which fish, its dice, a 宝物 or not) and pays;
    /// the wait, the strike and the slider run on the angler's own machine (FishAngler), which says only what came of them.
    /// No words: the prompt is a key, the 经费 icon and the price.
    public sealed class FunFishing : FunPlay
    {
        // ---- 调参
        internal static int Price = 5, PriceStep = 1, PriceEvery = 3;
        internal static readonly float[] Share = { .5f, .28f, .15f, .05f, .02f };
        internal static readonly int[] Pay = { 3, 8, 20, 50, 150 };
        /// A fish that never left the piston pays this much more (a share of its 经费).
        internal static float PerfectMore = .5f;
        internal static float ChestChance = .05f;
        /// The room's own piece is in a 宝物 no later than this cast.
        internal const int RoomChestBy = 3;
        const float ShowSeconds = .45f;

        internal enum Stance { Off, Ready, Out, Reel, Show }
        internal enum Word { None, Cast, Strike, Early, Late, Landed, Lost, Leave }

        // each seat, the judge's (mirrored on guests)
        internal readonly int[] stance = new int[Seats], casts = new int[Seats], track = new int[Seats], dice = new int[Seats], last = new int[Seats];
        internal readonly bool[] chest = new bool[Seats];
        internal readonly float[] floatX = new float[Seats];
        /// Seconds from the cast to the float leaving the rod, as the hero's clips have it (0 = it has none), and how many of
        /// them it turns to the water (only the first cast; after that its back is to us already).
        internal readonly float[] lead = new float[Seats], turn = new float[Seats];
        readonly bool[] roomChest = new bool[Seats];
        readonly int[] roomChestAt = new int[Seats];
        readonly float[] showUntil = new float[Seats];
        internal readonly List<FishCatch.Lying> lying = new();
        int nextCatch = 1;

        internal static FishTrack[] Tracks { get; private set; }
        FishCatch field;
        internal FishCatch Field => field;
        internal FishAngler Angler { get; private set; }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// The next casts as they are to be (checks, films): the track, the cast's 虚惊 and bite, a 宝物 or not.
        internal sealed class Forced { internal string track; internal FishBite bite; internal bool chest; internal int seed; }
        internal static readonly Queue<Forced> DevNext = new();
        internal FishBite devBite;
#endif

        // ---------------------------------------------------------------- the pools
        /// Where each chapter's pool is painted: the room, the water's two ends and its row, the box of the patch on the wall
        /// and how far down the floor it goes on, in the painting's pixels (outputs/2026-12-20-趣味房整间/说明.md).
        static readonly (string room, int left, int right, int water, int x0, int y0, int x1, int floor)[] Pools =
        {
            ("c1field", 2870, 3330, 634, 2718, 183, 3471, 792),
            ("c2a", 3640, 4050, 650, 3399, 135, 4332, 801),
            ("c3b", 1230, 1640, 692, 1059, 300, 1902, 900),
            ("c4b", 3560, 3860, 589, 3399, 27, 4245, 861),
            ("c5a", 3300, 3570, 667, 3198, 219, 3720, 822),
            ("c6a", 2780, 3230, 587, 2640, 75, 3300, 861),
        };
        internal static (string room, int left, int right, int water, int x0, int y0, int x1, int floor) PoolOf(int chapter) => Pools[Mathf.Clamp(chapter, 1, Pools.Length) - 1];
        /// 能源池's basin stands out from the wall: its two ends and the row of its foot. Nobody walks on it. The other pools end at the wall's foot.
        static readonly (string room, int left, int right, int foot) Basin = ("c3b", 1150, 1715, 805);

        /// The spot moved off the basin of the pool in cell `cell` (null = the room being played): the shortest way out, down the
        /// floor or to a side.
        internal static Vector2 OffBasin(Vector2 at, string cell = null)
        {
            var pool = Current as FunFishing;
            if (!pool || pool.Quay || PoolOf(pool.Chapter).room != Basin.room || cell != null && cell != pool.Cell) return at;
            float front = PaintDepth(Basin.foot), left = PaintX(Basin.left), right = PaintX(Basin.right);
            if (at.y <= front || at.x <= left || at.x >= right) return at;
            float down = at.y - front, toLeft = at.x - left, toRight = right - at.x;
            if (down <= toLeft && down <= toRight) at.y = front;
            else at.x = toLeft < toRight ? left : right;
            return at;
        }

        /// The painting's row of the wall's foot: the patch is cut there, its lower part lies on the floor.
        const int SeamRow = 699;

        // ---- the quay (chapter 3's 过场 t3, after its boss; 主创 12-20): a stretch of the railing is painted open, four stand
        // side by side on the stones and cast into the sea (outputs/2026-12-20-钓鱼/码头/坐标.md)
        internal const string QuayRoom = "t3";
        const int QuayPlace = 7;   // fish.json: the sea's own 鱼王
        static readonly float[] QuayStands = { 25.35f, 26.9f, 28.45f, 30f };
        const float QuayFloat = 1f, QuayWater = .38f;
        internal bool Quay { get; private set; }
        /// Nobody fishes while somebody is still talking (食梦貘's words come first).
        bool Quiet => !Quay || !level || !level.Story || !level.Story.Showing;
        /// Where each seat's hero is to stand while it fishes (it is brought there in a step or two).
        readonly float[] standX = new float[Seats];

        float waterLeft, waterRight, waterY;
        float PoolX => (waterLeft + waterRight) / 2f;
        FishEdge edge;

        protected override void Build()
        {
            Tracks = JsonUtility.FromJson<FishList>(Resources.Load<TextAsset>("Design/fish").text).Ready();
            Quay = level && level.Node.kind == NodeKind.Interlude && level.Node.room == QuayRoom;
            if (Quay) { waterLeft = QuayStands[0]; waterRight = QuayStands[^1]; waterY = QuayWater; }   // the room is painted with it
            else
            {
                var pool = PoolOf(Chapter);
                waterLeft = PaintX(pool.left); waterRight = PaintX(pool.right); waterY = PaintY(pool.water);
                string patch = $"room-fish-{pool.room}-";
                DoorPaint.Stretch(transform, "Pool wall", patch + "wall", pool.x0, pool.y0, pool.x1, SeamRow, PieceOrder, -.1f);
                DoorPaint.Stretch(transform, "Pool floor", patch + "floor", pool.x0, SeamRow, pool.x1, pool.floor, FloorPieceOrder, -.1f);
            }
            var go = new GameObject("Fishing edge");
            go.transform.SetParent(transform);
            edge = go.AddComponent<FishEdge>();
            edge.owner = this; edge.x = PoolX; edge.depth = Quay ? DepthBody.MaxDepth : Mathf.Min(WallDepth, OffBasin(new Vector2(PoolX, WallDepth)).y);
            if (!Quay) go.AddComponent<BasinGuard>().owner = this;
            edge.reachX = (waterRight - waterLeft) / 2f + .6f; edge.reachDepth = .8f;
            for (int seat = 0; seat < Seats; seat++)
            {
                roomChestAt[seat] = 1 + (int)(Seed01("chest" + seat) * RoomChestBy);
                new GameObject("Rod " + seat).AddComponent<FishRod>().Init(this, seat);
            }
            field = new GameObject("Catches").AddComponent<FishCatch>();
            field.transform.SetParent(transform);
            field.owner = this;
            Angler = new GameObject("Angler").AddComponent<FishAngler>();
            Angler.transform.SetParent(transform);
            Angler.owner = this;
        }

        /// The water's surface at x (world), where a float rests.
        internal Vector3 Water(float x) => new(x, waterY, -.1f);
        internal const int WaterOrder = OnWallOrder;

        internal bool InReach(Vector2 at) => edge && edge.InReach(at);
        /// Where a hero stands to fish (the middle of the water's edge).
        internal Vector2 EdgeSpot => edge ? new Vector2(edge.x, edge.depth) : new Vector2(PoolX, WallDepth);

        internal PlayerController HeroOf(int seat) => LanSession.Active ? LanWorld.ForSeat(seat) : seat == 0 && level ? level.Player : null;

        // ---------------------------------------------------------------- the hero at it
        internal Stance StanceOf(int seat) => seat >= 0 && seat < Seats ? (Stance)stance[seat] : Stance.Off;
        internal FishTrack TrackOf(int seat) => Tracks[Mathf.Clamp(track[seat], 0, Tracks.Length - 1)];

        /// The hero stands at the water with a rod: it takes no other input (PlayerController.Update).
        internal static bool Holds(PlayerController hero)
        {
            if (Current is not FunFishing f || !hero) return false;
            int seat = LanSession.Active ? hero.LanSeat : f.level && hero == f.level.Player ? 0 : -1;
            return f.StanceOf(seat) != Stance.Off;
        }

        // ---------------------------------------------------------------- the price, E and K
        internal int PriceFor(int seat) => Price + casts[seat] / Mathf.Max(1, PriceEvery) * PriceStep;

        internal string Hint(PlayerController hero)
        {
            int seat = hero ? SeatOf(hero) : MySeat;
            if (StanceOf(seat) == Stance.Off && (hero ? hero.Fishing : LanSession.Active && LanWorld.ShownFishTip(seat) != null)) return null;   // the rod is still being put away: no E yet
            string price = PromptArt.Funds(PriceFor(seat), hero && RunState.For(hero) is { } run ? run.Currency : int.MaxValue);
            return StanceOf(seat) switch { Stance.Off => Quiet ? "E " + price : null, Stance.Ready => "K " + price, _ => null };
        }

        /// E at the edge: the first cast.
        internal bool Use(PlayerController hero)
        {
            if (!Judges || !Quiet || !Plays(hero) || hero.State != PlayerState.Free || hero.Fishing) return false;
            int seat = SeatOf(hero);
            if (StanceOf(seat) != Stance.Off) return false;
            return Cast(seat, hero);
        }

        bool Cast(int seat, PlayerController hero)
        {
            if (!Pay(hero, PriceFor(seat))) return false;
            bool first = StanceOf(seat) == Stance.Off;
            if (first) standX[seat] = StandFor(seat, hero);
            casts[seat]++;
            Roll(seat, hero);
            stance[seat] = (int)Stance.Out;
            last[seat] = (int)Word.None;
            // ahead of where it stands, off its own outline
            float lo = waterLeft + .3f, hi = waterRight - .3f, side = Quay || standX[seat] < PoolX ? 1f : -1f;
            floatX[seat] = Quay ? standX[seat] + QuayFloat : Mathf.Clamp(standX[seat] + side * 1.4f, lo, hi);
            if (first) { hero.FaceWater(side); hero.BeginFishing(); }
            turn[seat] = first ? hero.FishSeconds(FishAct.Turn) : 0f;
            lead[seat] = turn[seat] + hero.FishMoment(FishAct.Throw, PlayerController.FishReleaseFrame);
            dirty = true;
            return true;
        }

        /// Where it fishes: here, or with another angler close by the nearest free place; at the quay the nearest free of the four.
        float StandFor(int seat, PlayerController hero)
        {
            bool Free(float x) => !Enumerable.Range(0, Seats).Any(o => o != seat && StanceOf(o) != Stance.Off && Mathf.Abs(standX[o] - x) < StandApart * .95f);
            if (Quay) return QuayStands.Where(Free).DefaultIfEmpty(hero.X).OrderBy(x => Mathf.Abs(x - hero.X)).First();
            if (Free(hero.X)) return hero.X;
            float best = hero.X, least = float.MaxValue;
            for (float x = PoolX - edge.reachX; x <= PoolX + edge.reachX + .01f; x += .1f)
                if (Free(x) && Mathf.Abs(x - hero.X) < least) { least = Mathf.Abs(x - hero.X); best = x; }
            return best;
        }
        /// Four of them fit the narrowest pool's edge.
        float StandApart => Mathf.Min(1.1f, edge.reachX * 2f / 3f);

        void Roll(int seat, PlayerController hero)
        {
            dice[seat] = UnityEngine.Random.Range(1, int.MaxValue);
            float at = UnityEngine.Random.value * Share.Sum();
            int tier = 0;
            while (tier < Share.Length - 1 && (at -= Share[tier]) >= 0f) tier++;
            var of = Enumerable.Range(0, Tracks.Length).Where(i => (int)Tracks[i].Tier == tier && (Tracks[i].place == 0 || Tracks[i].place == (Quay ? QuayPlace : Chapter))).ToList();
            track[seat] = of.Count > 0 ? of[UnityEngine.Random.Range(0, of.Count)] : 0;
            roomChest[seat] = casts[seat] >= roomChestAt[seat] && RoomPieceLeft(seat, hero);
            chest[seat] = roomChest[seat] || UnityEngine.Random.value < ChestChance;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            devBite = null;
            if (DevNext.Count > 0)
            {
                var f = DevNext.Dequeue();
                int i = Array.FindIndex(Tracks, t => t.id == f.track);
                if (i >= 0) track[seat] = i;
                devBite = f.bite; chest[seat] = f.chest; roomChest[seat] = false;
                if (f.seed != 0) dice[seat] = f.seed;
            }
#endif
        }

        /// The room's own piece is still to be had by this hero (and not lying on the floor in a box already).
        bool RoomPieceLeft(int seat, PlayerController hero)
        {
            string id = Quay ? null : FunRooms.GearId(Chapter, Kind);   // the sea holds no room's own piece
            return id != null && hero && hero.Gear != null && !GearFun.Played(hero.Gear, id) && !lying.Any(c => c.seat == seat && c.kind == FishCatch.RoomBox);
        }

        /// What the angler's machine says came of its cast (solo: this machine's own; co-op: the guest's word for its seat).
        internal void Hear(int seat, int cast, Word word, bool withChest, bool perfect)
        {
            if (!Judges || seat < 0 || seat >= Seats || cast != casts[seat]) return;
            var hero = HeroOf(seat);
            var now = StanceOf(seat);
            if (now == Stance.Off || !hero) return;
            switch (word)
            {
                case Word.Cast when now == Stance.Ready && Plays(hero): Cast(seat, hero); return;
                case Word.Leave: Leave(seat); return;
                case Word.Strike when now == Stance.Out: stance[seat] = (int)Stance.Reel; break;
                case Word.Early or Word.Late when now == Stance.Out:
                case Word.Lost when now == Stance.Reel:
                    End(seat, word); break;
                case Word.Landed when now == Stance.Reel:
                    End(seat, word);
                    Land(seat, hero, withChest && chest[seat], perfect);
                    break;
                default: return;
            }
            dirty = true;
        }

        void End(int seat, Word how)
        {
            PlayRecorder.Fish(level, seat, TrackOf(seat).name, TrackOf(seat).Tier.ToString(), how.ToString());
            stance[seat] = (int)Stance.Show; last[seat] = (int)how; 
            // the empty pull is seen through; after a catch the next cast may come as soon as the fish is past the head
            var hero = HeroOf(seat);
            float act = !hero || !hero.Fishing ? 0f : how == Word.Landed ? hero.FishMoment(FishAct.Land, PlayerController.FishOverFrame) + .3f : hero.FishSeconds(FishAct.Miss);
            showUntil[seat] = Time.time + Mathf.Max(ShowSeconds, act);
            Debug.Log($"[Rooms] fishing: seat {seat} cast {casts[seat]} ({TrackOf(seat).id}): {how}");
        }

        void Leave(int seat)
        {
            if ((Stance)stance[seat] is Stance.Out or Stance.Reel) PlayRecorder.Fish(level, seat, TrackOf(seat).name, TrackOf(seat).Tier.ToString(), nameof(Word.Leave));
            stance[seat] = (int)Stance.Off; dirty = true;
            var hero = HeroOf(seat);
            if (hero && LanSession.Active) hero.ResetLanInput();
        }

        // ---------------------------------------------------------------- what is landed
        void Land(int seat, PlayerController hero, bool withChest, bool perfect)
        {
            var t = TrackOf(seat);
            int funds = Mathf.CeilToInt(Pay[(int)t.Tier] * (perfect ? 1f + PerfectMore : 1f) - .001f);
            Lay(seat, hero, (int)t.Tier, funds);
            if (withChest) Lay(seat, hero, roomChest[seat] ? FishCatch.RoomBox : FishCatch.Box, 0);
        }

        void Lay(int seat, PlayerController hero, int kind, int funds)
        {
            var at = FreeSpot(hero);
            bool swung = hero.Fishing;   // the clip swings it out on the line and over the head; else it just flies
            float late = kind >= FishCatch.Box ? .18f : 0f;
            lying.Add(new FishCatch.Lying
            {
                id = nextCatch++, seat = seat, kind = kind, funds = funds, x = at.x, depth = at.y, fromX = floatX[seat], track = track[seat], overX = hero.X, overY = DepthBody.ScreenY(hero.Depth),
                leave = late + (swung ? hero.FishMoment(FishAct.Land, PlayerController.FishOutFrame) : 0f), over = late + (swung ? hero.FishMoment(FishAct.Land, PlayerController.FishOverFrame) : 0f),
            });
        }

        /// A spot on the floor behind the hero: near it, away from what lies there already, off the doors, the stairs and the water.
        Vector2 FreeSpot(PlayerController hero)
        {
            // in sight of the angler, who stands at the wall with the camera on it
            float hi = Mathf.Max(DepthBody.MinDepth + 1f, EdgeSpot.y - 1.2f), lo = Mathf.Max(DepthBody.MinDepth + .5f, hi - 2.3f);
            float left = LevelDirector.PlayerMinX + 3f, right = LevelDirector.ExitX - 3f;
            var best = new Vector2(Mathf.Clamp(hero.X, left, right), lo);
            float most = float.NegativeInfinity;
            for (int i = 0; i < 80; i++)
            {
                var at = new Vector2(Mathf.Clamp(hero.X + UnityEngine.Random.Range(-4f, 4f), left, right), UnityEngine.Random.Range(lo, hi));
                if (OffBasin(at) != at || Vector2.Distance(at, LevelDirector.MazeDoorSpot(Side.Down)) < 2f || Vector2.Distance(at, LevelDirector.MazeDoorSpot(Side.Up)) < 2f) continue;
                float near = 3f;
                foreach (var c in lying) near = Mathf.Min(near, new Vector2(c.x - at.x, (c.depth - at.y) * 1.4f).magnitude);
                // well apart first, then no further from the hero than it needs to be
                float worth = Mathf.Min(near, 1.2f) * 4f - Mathf.Max(0f, Mathf.Abs(at.x - hero.X) - 2.5f) + UnityEngine.Random.value * .3f;
                if (worth > most) { most = worth; best = at; }
            }
            return best;
        }

        /// Its angler walked over it: now it pays.
        void Take(FishCatch.Lying c, PlayerController hero)
        {
            lying.Remove(c); dirty = true;
            if (c.kind == FishCatch.RoomBox)
            {
                if (RoomGear(hero, "catch", c.x, c.depth) > 0) { Say(c.seat, Outcome.Piece); return; }
                c.kind = FishCatch.Box;
            }
            if (c.kind == FishCatch.Box) { level.FunPiece(hero, FunRooms.Name(Kind, Chapter), c.x, c.depth, true); Say(c.seat, Outcome.Piece); return; }
            Earn(hero, c.funds);
            Say(c.seat, Outcome.Funds, c.funds);
            if (c.kind == (int)FishTier.Odd) level.FunPiece(hero, FunRooms.Name(Kind, Chapter), c.x, c.depth, true);
            else if (c.kind == (int)FishTier.King) KingPrize(c, hero);
        }

        /// Each king has its own (fish.json): a piece of its own, or a handful of one colour. A hero that has the piece already
        /// gets a purple one instead.
        void KingPrize(FishCatch.Lying c, PlayerController hero)
        {
            var king = Tracks[Mathf.Clamp(c.track, 0, Tracks.Length - 1)];
            string from = FunRooms.Name(Kind, Chapter);
            if (!string.IsNullOrEmpty(king.piece) && level.FunNamed(hero, king.piece, "epic", from, c.x, c.depth)) return;
            int[] tiers = king.prizes is { Length: > 0 } ? king.prizes : new[] { 3 };
            var laid = new List<string>();
            for (int i = 0; i < tiers.Length; i++) level.FunPrize(hero, tiers[i], from, c.x + (i - (tiers.Length - 1) / 2f) * .9f, c.depth, laid: laid);
        }

        // ---------------------------------------------------------------- every frame
        protected override void Update()
        {
            if (Judges)
            {
                for (int seat = 0; seat < Seats; seat++)
                {
                    if (stance[seat] == (int)Stance.Off) continue;
                    var hero = HeroOf(seat);
                    if (!hero || !hero.gameObject.activeInHierarchy || !hero.IsAlive || hero.State != PlayerState.Free) Leave(seat);
                    else hero.Body.x = Mathf.MoveTowards(hero.Body.x, standX[seat], 5f * Time.deltaTime);
                    if (Quay && stance[seat] != (int)Stance.Off) hero.Body.depth = Mathf.MoveTowards(hero.Body.depth, EdgeSpot.y, 3f * Time.deltaTime);
                    if (stance[seat] == (int)Stance.Show && Time.time >= showUntil[seat]) { stance[seat] = (int)Stance.Ready; dirty = true; }
                }
                for (int i = lying.Count - 1; i >= 0; i--)
                {
                    var c = lying[i];
                    if (c.age < c.over + FishCatch.FlySeconds + .15f || StanceOf(c.seat) != Stance.Off) continue;
                    var hero = HeroOf(c.seat);
                    if (hero && hero.IsAlive && StudyDrops.Near(hero.Body, c.x, c.depth)) Take(c, hero);
                }
            }
            base.Update();
        }

        // ---------------------------------------------------------------- co-op
        [Serializable]
        internal sealed class FishNote : FunNote
        {
            public int[] stance, casts, track, dice, last;
            public bool[] chest;
            public float[] floatX, lead;
            public List<FishCatch.Lying> lying;
        }

        private protected override FunNote Note() => new FishNote
        {
            stance = (int[])stance.Clone(), casts = (int[])casts.Clone(), track = (int[])track.Clone(), dice = (int[])dice.Clone(),
            last = (int[])last.Clone(), chest = (bool[])chest.Clone(), floatX = (float[])floatX.Clone(), lead = (float[])lead.Clone(), lying = lying,
        };

        private protected override void Read(string json)
        {
            var n = JsonUtility.FromJson<FishNote>(json);
            if (n?.stance == null || n.stance.Length != Seats || n.casts?.Length != Seats || n.track?.Length != Seats || n.dice?.Length != Seats ||
                n.last?.Length != Seats || n.chest?.Length != Seats || n.floatX?.Length != Seats || n.lead?.Length != Seats) return;
            Array.Copy(n.stance, stance, Seats); Array.Copy(n.casts, casts, Seats); Array.Copy(n.track, track, Seats); Array.Copy(n.dice, dice, Seats);
            Array.Copy(n.last, last, Seats); Array.Copy(n.chest, chest, Seats); Array.Copy(n.floatX, floatX, Seats); Array.Copy(n.lead, lead, Seats);
            var ages = lying.ToDictionary(c => c.id, c => c.age);
            lying.Clear();
            foreach (var c in n.lying ?? new()) { if (ages.TryGetValue(c.id, out float age)) c.age = age; lying.Add(c); }
        }

        /// The angler's machine to the judge.
        [Serializable] sealed class Said { public int epoch, cast, word; public string cell; public bool chest, perfect; }

        internal void Tell(Word word, bool withChest = false, bool perfect = false)
        {
            int seat = MySeat;
            if (Judges) { Hear(seat, casts[seat], word, withChest, perfect); return; }
            LanSession.SendHost("room.fish", JsonUtility.ToJson(new Said { epoch = LanSession.RoomEpoch, cell = Cell, cast = casts[seat], word = (int)word, chest = withChest, perfect = perfect }));
        }

        /// The host: a guest's word about its own cast.
        internal static void ReceiveAngler(int seat, string json)
        {
            if (Current is not FunFishing f || !LanSession.IsHost) return;
            var s = JsonUtility.FromJson<Said>(json);
            if (s == null || s.epoch != LanSession.RoomEpoch || s.cell != f.Cell) return;
            f.Hear(seat, s.cast, (Word)s.word, s.chest, s.perfect);
        }
    }

    /// Keeps the heroes off a basin that stands out from the wall, however the frame moved them (as WalkGuard does in the camp).
    [DefaultExecutionOrder(90)]
    internal sealed class BasinGuard : MonoBehaviour
    {
        internal FunFishing owner;

        void Update()
        {
            if (!owner || !FunPlay.Judges) return;
            for (int seat = 0; seat < FunPlay.Seats; seat++)
            {
                var hero = owner.HeroOf(seat);
                if (!hero || !hero.Body) continue;
                var was = new Vector2(hero.Body.x, hero.Body.depth);
                var at = FunFishing.OffBasin(was, LanSession.Active && LanWorld.Current ? LanWorld.Current.CellOfSeat(seat) : null);
                if (at != was) { hero.Body.x = at.x; hero.Body.depth = at.y; }
            }
        }
    }

    /// The water's edge: E casts.
    internal sealed class FishEdge : RoomProp
    {
        internal FunFishing owner;
        internal override string Hint(Vector2 at, PlayerController hero) => owner ? owner.Hint(hero) : null;
        internal override bool Use(Vector2 at, PlayerController hero) => owner && owner.Use(hero);
    }
}
