using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 电车难题 (第 7 阶段 7f, 房间线的表; 第 6 章必出, 顶替告解室): two tracks cross the room, the near one straight on, the far
    /// one the branch. Five small things lie on the straight track (经费 and food), one good piece on the branch (誓约戒指,
    /// gear.json c6.trolley). When a hero first comes up to the lever or
    /// in among the things, the trolley leaves in 10 s; it runs straight on
    /// unless the lever is thrown (E at the lever, back and forth until it leaves). What lies on the track it runs is gone;
    /// what lies on the other is every hero's own: on the straight run each gets the piece (GearFun "straight"), on the
    /// branch each gets the five small things (经费 into its purse, food on the floor for it alone; GearFun "branch").
    /// Nobody is hurt. No words (第五张清单): the countdown is a lamp on the lever blinking faster and faster, a bell with
    /// each blink; the track the lever sets is a run of sparks along it. 河马耶洛提 sits by the lever. The room is painted whole (ftr), the tracks and the lever's
    /// stone with it; the switch itself is off the room's left edge, where the trolley comes from. Co-op: one lever and one trolley for all, the host judges; every hero gets its own share.
    public sealed class FunTrolley : FunPlay
    {
        internal static float Countdown = 10f, Speed = 9f, NearX = 3f;
        internal static int Funds = 12;

        const string LeverArt = "room-c6-trolley-lever", LeverOnArt = "room-c6-trolley-lever-on";
        const string CarArt = "room-c6-trolley", CoinArt = "room-coin";
        static readonly string[] FoodArt = { "room-food-small", "room-food-medium", "room-food-large" };
        /// In the painted room (ftr), in the painting's pixels: the middle of each track (the near one straight on, the far one
        /// the branch), the wheels on its near rail, the lever on its stone, the keeper before the ticket booth.
        const float NearPy = 1110f, FarPy = 948f, RailDown = .2f, LeverPx = 645f, StonePy = 606f, KeeperPx = 925f;
        /// Where the hero stands for the lever: right of it, so that the E over its head leaves the lever in sight. The five
        /// things lie from FirstPx on: the hero at the lever sees them all.
        const float PullPx = 780f, FirstPx = 1080f, StepPx = 190f;

        internal const int Waiting = 0, Counting = 1, Running = 2, Done = 3;
        internal const int Straight = 0, Branch = 1;
        /// The five small things on the straight track: -1 a pile of 经费, else a plate of that food tier (烤串, 便当).
        static readonly int[] Things = { -1, 0, -1, 1, -1 };
        const int PieceBit = 1 << 5;

        // the run (the judge's, mirrored on guests)
        internal int Phase { get; private set; }
        internal int Lever { get; private set; }       // where the lever stands now: Straight or Branch
        internal int Route { get; private set; } = -1; // the track the trolley took (-1 before it left)
        internal int Crushed { get; private set; }     // things run over (bit i: thing i; PieceBit the piece)
        internal bool Given { get; private set; }      // the spared things went to the heroes
        float countAt, runAt, blinkAt;
        int shownLever = -1, shownCrushed, shownGiven;

        float nearDepth, farDepth;
        static float LeverX => PaintX(LeverPx);
        internal float NearDepth => nearDepth;
        internal float FarDepth => farDepth;
        SpriteRenderer lever, car;
        readonly List<SpriteRenderer>[] thingArt = new List<SpriteRenderer>[Things.Length + 1];
        readonly float[] thingX = new float[Things.Length + 1];
        GearItem piece;

        protected override void Build()
        {
            nearDepth = PaintDepth(NearPy);
            farDepth = PaintDepth(FarPy);
            lever = RoomArt.Stand(transform, "Lever", LeverArt, LeverX, DepthBody.MaxDepth, -1);
            lever.transform.position = new Vector3(LeverX, PaintY(StonePy), 0f);
            var prop = new GameObject("Lever spot").AddComponent<LeverProp>();
            prop.transform.SetParent(transform);
            prop.owner = this; prop.x = PaintX(PullPx); prop.depth = WallDepth; prop.reachX = 1.8f; prop.reachDepth = 1.2f;
            Keeper("yeloti", KeeperPx);

            // the five small things on the straight track, the piece on the branch
            float first = PaintX(FirstPx), step = StepPx / 100f;
            for (int i = 0; i < Things.Length; i++)
            {
                thingX[i] = first + i * step;
                var art = thingArt[i] = new List<SpriteRenderer>();
                float d = nearDepth;
                if (Things[i] < 0)
                {   // a little pile of three coins
                    art.Add(Shade(thingX[i], d, .6f));
                    art.Add(RoomArt.Stand(transform, "Coin " + i, CoinArt, thingX[i] - .12f, d + .05f, 2));
                    art.Add(RoomArt.Stand(transform, "Coin " + i, CoinArt, thingX[i] + .1f, d + .08f, 2));
                    art.Add(RoomArt.Stand(transform, "Coin " + i, CoinArt, thingX[i] - .01f, d - .04f, 3));
                    foreach (var sr in art.GetRange(1, 3)) ItemLook.Dress(sr, ItemLook.MoneyColour, ItemLook.Plain * .6f);   // three halos overlap
                }
                else
                {
                    art.Add(Shade(thingX[i], d, RoomArt.Width(FoodArt[Things[i]], d) * .9f));
                    art.Add(RoomArt.Stand(transform, "Food " + i, FoodArt[Things[i]], thingX[i], d, 2));
                    ItemLook.Dress(art[1], ItemLook.FoodColour, ItemLook.Plain);
                }
            }
            int p = Things.Length;
            thingX[p] = first + 2f * step;
            thingArt[p] = new List<SpriteRenderer>();
            string gid = FunRooms.GearId(Chapter, Kind);
            piece = Showcase(gid);
            thingArt[p].Add(Shade(thingX[p], farDepth, .52f));
            // the piece as it lies on a floor (GearField): its icon with its quality's halo, a square of that colour without one
            var icon = WorldUtil.Rect(transform, "Piece", Vector3.zero, new Vector2(.5f, .5f), LanMenu.QualityColor(piece?.tier ?? "epic"), RoomArt.Order(farDepth) + 3, SpriteFactory.Kind.Square);
            if (piece != null && !string.IsNullOrEmpty(piece.icon) && GameSprites.Use(icon, piece.icon, .7f * DepthBody.Scale(farDepth))) icon.color = Color.white;
            icon.transform.position = new Vector3(thingX[p], DepthBody.ScreenY(farDepth) + .15f, 0f);
            ItemLook.Dress(icon, piece?.tier ?? "epic");
            thingArt[p].Add(icon);

            car = RoomArt.Stand(transform, "Trolley", CarArt, StartX, nearDepth, 5);
            car.enabled = false;
            Debug.Log($"[Rooms] trolley: lever {LeverX:0.0}, tracks {nearDepth:0.0} and {farDepth:0.0}, piece {piece?.name ?? "none"} ({gid ?? "no line"})");
        }

        /// The room's own piece to show on the branch (the first of gear.json's pieces for this room), or null.
        static GearItem Showcase(string id)
        {
            var items = DesignData.Current?.gear?.items;
            if (id == null || items == null) return null;
            foreach (var it in items) if (it.room == id && !it.devil) return it;
            return null;
        }

        /// The shadow under one of the things, as an actor's (no ring on the floor, the lead 12-19).
        SpriteRenderer Shade(float x, float depth, float width) => ItemLook.Stand(transform, "shadow", x, depth, width).shadow.GetComponent<SpriteRenderer>();

        static void Hide(List<SpriteRenderer> art)
        {
            foreach (var sr in art)
                if (!sr) continue;
                else if (sr.TryGetComponent(out ContactShadow shadow)) shadow.Fade = 0f;
                else sr.enabled = false;
        }

        /// The near rail of the track at `depth`, where the wheels stand.
        static float RailY(float depth) => DepthBody.ScreenY(depth) - RailDown;

        static float StartX => LevelDirector.RoomMinX - 5f;
        static float EndX => LevelDirector.RoomMaxX + 5f;
        float CarX => StartX + Speed * Mathf.Max(0f, Time.time - runAt);
        float TrackDepth(int route) => route == Branch ? farDepth : nearDepth;
        /// Thing i lies on the track the trolley runs.
        bool OnRoute(int i) => (i == Things.Length) == (Route == Branch);

        // ---------------------------------------------------------------- the lever
        internal string Hint(PlayerController hero)
        {
            switch (Phase)
            {
                case Waiting:
                case Counting:
                    return "E ";
                default: return null;   // the trolley left: the lever no longer moves
            }
        }

        internal bool Use(PlayerController hero)
        {
            if (!Judges || !Plays(hero) || Phase > Counting) return false;
            if (Phase == Waiting) { Phase = Counting; countAt = Time.time; }
            Lever = Lever == Straight ? Branch : Straight;
            Say(SeatOf(hero), Outcome.Click);
            dirty = true;
            Debug.Log($"[Rooms] trolley: seat {SeatOf(hero)} throws the lever to {(Lever == Branch ? "the branch" : "straight on")}");
            return true;
        }

        // ---------------------------------------------------------------- every frame
        protected override void Update()
        {
            float now = Time.time;
            if (Judges) Judge(now);
            Show();
            base.Update();
        }

        void Judge(float now)
        {
            if (Phase == Waiting)
            {
                foreach (var hero in Heroes())
                    if (hero.IsAlive && Near(hero.X, hero.Depth)) { Phase = Counting; countAt = now; dirty = true; break; }
            }
            if (Phase == Counting && now >= countAt + Countdown)
            {
                Phase = Running; Route = Lever; runAt = now; dirty = true;
                Debug.Log($"[Rooms] trolley leaves, {(Route == Branch ? "on the branch" : "straight on")}");
            }
            if (Phase != Running) return;
            float front = CarX + RoomArt.Width(CarArt, TrackDepth(Route)) / 2f;
            for (int i = 0; i <= Things.Length; i++)
                if (OnRoute(i) && (Crushed & ThingBit(i)) == 0 && front >= thingX[i] - .2f) { Crushed |= ThingBit(i); dirty = true; }
            float last = float.MinValue;
            for (int i = 0; i <= Things.Length; i++) if (OnRoute(i)) last = Mathf.Max(last, thingX[i]);
            if (!Given && front >= last + 1.5f) Give();
            if (CarX - RoomArt.Width(CarArt, TrackDepth(Route)) / 2f > LevelDirector.RoomMaxX + 1f) { Phase = Done; dirty = true; }
        }

        /// Up at the lever, or among the things on the tracks: the countdown starts. Not just in by the left door, beside it.
        bool Near(float x, float depth) =>
            depth > WallDepth - 1.5f && Mathf.Abs(x - PaintX(PullPx)) < NearX || x > thingX[0] - .5f && x < thingX[Things.Length - 1] + 1f;

        static int ThingBit(int i) => i == Things.Length ? PieceBit : 1 << i;

        /// The heroes in the room who get a share: the one player, or every co-op seat's.
        IEnumerable<PlayerController> Heroes()
        {
            if (!level) yield break;
            if (!LanSession.Active) { if (level.Player) yield return level.Player; yield break; }
            foreach (var h in level.Heroes) if (h && h.LanSeat >= 0) yield return h;
        }

        /// The trolley went past what lay on its track: what lay on the other is every hero's own.
        void Give()
        {
            Given = true; dirty = true;
            foreach (var hero in Heroes())
            {
                int seat = SeatOf(hero);
                if (Route == Straight)
                {
                    float x = thingX[Things.Length], d = farDepth;
                    int got = RoomGear(hero, "straight", x, d);
                    if (got == 0 && level) level.FunPiece(hero, "电车难题", x, d, false);
                    Say(seat, Outcome.Piece);
                }
                else
                {
                    int funds = 0;
                    for (int i = 0; i < Things.Length; i++)
                        if (Things[i] < 0) funds += Funds;
                        else if (level) level.FunFood(hero, Things[i], thingX[i], nearDepth);
                    Earn(hero, funds);
                    RoomGear(hero, "branch", thingX[0], nearDepth);
                    Say(seat, Outcome.Funds, funds);
                }
            }
            Debug.Log($"[Rooms] trolley: {(Route == Straight ? "the piece on the branch" : "the five small things")} given to every hero");
        }

        void Show()
        {
            if (Phase == Counting) Blink();
            if (shownLever != Lever)
            {
                if (shownLever >= 0) Sparks(TrackDepth(Lever));
                shownLever = Lever;
                RoomArt.Show(lever, Lever == Branch ? LeverOnArt : LeverArt, DepthBody.MaxDepth);
            }
            bool moving = Phase == Running || (Phase == Done && CarX < EndX);
            car.enabled = moving;
            if (moving)
            {
                float d = TrackDepth(Route);
                car.sortingOrder = RoomArt.Order(d) + 5;
                car.transform.position = new Vector3(CarX, RailY(d), 0f);
                if (!Judges && Route >= 0)
                {   // a guest runs the trolley over what lies on its track as it gets there too
                    float front = CarX + car.bounds.size.x / 2f;
                    for (int i = 0; i <= Things.Length; i++)
                        if (OnRoute(i) && front >= thingX[i] - .2f) Crushed |= ThingBit(i);
                }
            }
            if (shownCrushed != Crushed)
            {
                for (int i = 0; i <= Things.Length; i++)
                {
                    if ((Crushed & ThingBit(i)) == 0 || (shownCrushed & ThingBit(i)) != 0) continue;
                    Hide(thingArt[i]);
                    float d = i == Things.Length ? farDepth : nearDepth;
                    var at = new Vector3(thingX[i], DepthBody.ScreenY(d) + .2f, 0f);
                    FxClip.Play("fx-dust", at, RoomArt.Order(d) + 6, width: 1.1f);
                    FxClip.Play("iron-spark", at, RoomArt.Order(d) + 7, width: .8f);
                }
                shownCrushed = Crushed;
            }
            int given = Given ? 1 : 0;
            if (shownGiven != given)
            {   // what was spared went to the heroes: theirs lie on the floor now (laid per hero), or in their purses
                shownGiven = given;
                for (int i = 0; i <= Things.Length; i++)
                    if (!OnRoute(i)) Hide(thingArt[i]);
            }
        }

        /// The countdown on every machine: the lamp on the lever blinks, faster as the trolley's time comes (once a second
        /// at first, five times a second at the end), and the bell rings with each blink.
        void Blink()
        {
            float left = Mathf.Clamp01((Countdown - (Time.time - countAt)) / Mathf.Max(.1f, Countdown));
            if (Time.time < blinkAt) return;
            blinkAt = Time.time + Mathf.Lerp(.2f, 1f, left);
            float top = PaintY(StonePy) + RoomArt.Height(LeverArt, DepthBody.MaxDepth) * .9f;
            FxClip.Play("spell-flash", new Vector3(LeverX, top, 0f), RoomArt.Order(DepthBody.MaxDepth) + 6, width: .6f, tint: new Color(1f, .45f, .3f), seconds: .18f);
            GameAudio.Play(GameAudio.Cue.TrolleyBell);
        }

        /// The lever thrown: a run of sparks along the track it set, from the left edge to the things.
        void Sparks(float depth)
        {
            float y = RailY(depth);
            for (int i = 0; i < 6; i++)
            {
                float x = LeverX - 1f + i * 1.6f;
                FxClip.Play("iron-spark", new Vector3(x, y, 0f), RoomArt.Order(depth) + 4, width: .6f, velocity: new Vector2(8f, 0f), hold: i * .05f, fade: .2f);
            }
        }

        // ---------------------------------------------------------------- checks
        internal Vector2 LeverSpot => new(PaintX(PullPx), WallDepth);
        internal Vector2 ThingSpot(int i) => new(thingX[Mathf.Clamp(i, 0, Things.Length)], i >= Things.Length ? farDepth : nearDepth);
        internal static int ThingCount => Things.Length;
        internal static int CoinPiles { get { int n = 0; foreach (int t in Things) if (t < 0) n++; return n; } }
        internal static int Plates => Things.Length - CoinPiles;
        internal string PieceName => piece?.name;
        /// The developer check: the countdown is over now.
        internal void DevLeave() { if (Judges && Phase <= Counting) { Phase = Counting; countAt = Time.time - Countdown - 1f; dirty = true; } }
        /// The developer check: the trolley is past everything now.
        internal void DevPast() { if (Judges && Phase == Running) runAt = Time.time - (EndX - StartX) / Mathf.Max(.1f, Speed) - 1f; }

        // ---------------------------------------------------------------- co-op
        [Serializable]
        internal sealed class TrolleyNote : FunNote
        {
            public int phase, lever, route, crushed, given;
            public float left, run;
        }

        private protected override FunNote Note() => new TrolleyNote
        {
            phase = Phase, lever = Lever, route = Route, crushed = Crushed, given = Given ? 1 : 0,
            left = Phase == Counting ? Mathf.Max(0f, Countdown - (Time.time - countAt)) : 0f,
            run = Phase >= Running ? Time.time - runAt : 0f,
        };

        private protected override void Read(string json)
        {
            var n = JsonUtility.FromJson<TrolleyNote>(json);
            if (n == null) return;
            if (n.phase == Counting) countAt = Time.time - (Countdown - n.left);
            if (n.phase >= Running && (Phase < Running || Mathf.Abs((Time.time - runAt) - n.run) > .25f)) runAt = Time.time - n.run;
            Phase = n.phase; Lever = n.lever; Route = n.route; Crushed |= n.crushed; Given = n.given != 0;
        }
    }

    /// The trolley's lever: E throws it (until the trolley leaves).
    internal sealed class LeverProp : RoomProp
    {
        internal FunTrolley owner;
        internal override string Hint(Vector2 at, PlayerController hero) => owner ? owner.Hint(hero) : null;
        internal override bool Use(Vector2 at, PlayerController hero) => owner && owner.Use(hero);
    }
}
