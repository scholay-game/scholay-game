using System;
using UnityEngine;

namespace ScholayGame
{
    /// 三门牌桌 (第 7 阶段 7f, 房间线的表; 三门问题): stand at a card and press E to bet 10 经费 on it. The dealer turns over
    /// another card, a blank one; then press E at the card you hold to keep it, or at the other face-down one to change.
    /// The star wins (changing wins two times in three). The first win brings the room's own pieces and a general one
    /// (GearFun "win"; a table with nothing of its own gives a general piece). One round a hero a room. Co-op: one hero at
    /// the table at a time (the others wait their turn); a hero who walks off keeps the card it holds after a while.
    public sealed class FunTable : FunPlay
    {
        internal static int Bet = 10;
        internal static float TurnSeconds = .9f, ShowSeconds = 2.2f, LeftSeconds = 8f;
        /// The three copper trays on the painted table (ftb): their middles and the row a card stands on, in the painting's
        /// pixels. A card stands CardWidth wide (about 100 px high), in front of the niche behind it.
        static readonly float[] TrayPx = { 3217f, 3570f, 3917f };
        const float TrayPy = 444f, CardWidth = .73f;

        internal const int Open = 0, Turning = 1, Choosing = 2, Shown = 3;

        // the round on the table (the judge's, mirrored on guests)
        internal int State { get; private set; }
        internal int Player { get; private set; } = -1;   // the seat playing, -1 none
        internal int Pick { get; private set; } = -1;     // the card first picked
        internal int Turned { get; private set; } = -1;   // the blank the dealer turned
        internal int Final { get; private set; } = -1;    // the card kept at the end
        internal int Star { get; private set; } = -1;     // where the star is (told to guests at the end only)
        internal int Played { get; private set; }         // seats that had their round (bit a seat)
        int round;
        float stateAt, awaySince = -1f;

        static float TableX => PaintX(TrayPx[1]);
        readonly SpriteRenderer[] cards = new SpriteRenderer[3];
        readonly CardProp[] props = new CardProp[3];

        protected override void Build()
        {
            for (int i = 0; i < 3; i++)
            {
                cards[i] = WorldUtil.Rect(transform, "Card " + i, Vector3.zero, new Vector2(CardWidth, CardWidth), Color.white, OnWallOrder);
                GameSprites.Use(cards[i], "room-card-back", CardWidth);
                cards[i].transform.position = cardAt[i] = new Vector3(PaintX(TrayPx[i]), PaintY(TrayPy), -.1f);
                var go = new GameObject("Card spot " + i);
                go.transform.SetParent(transform);
                var p = go.AddComponent<CardProp>();
                p.owner = this; p.index = i;
                p.x = PaintX(TrayPx[i]); p.depth = WallDepth; p.reachX = 1.6f; p.reachDepth = .8f;
                props[i] = p;
            }
        }

        PlayerController HeroOf(int seat) => LanSession.Active ? LanWorld.ForSeat(seat) : seat == 0 && level ? level.Player : null;

        // ---------------------------------------------------------------- the prompt and E
        internal string Hint(int card, PlayerController hero)
        {
            int seat = hero ? SeatOf(hero) : MySeat;
            switch (State)
            {
                case Open:   // no words (第五张清单): the E key with the bet, then the E key alone at the two cards left
                    if ((Played & Bit(seat)) != 0) return null;
                    return "E " + PromptArt.FundsIcon + Bet;
                case Choosing:
                    if (seat != Player || card == Turned) return null;
                    return "E ";
                default:
                    return null;
            }
        }

        internal bool Use(int card, PlayerController hero)
        {
            if (!Judges || !Plays(hero)) return false;
            int seat = SeatOf(hero);
            float now = Time.time;
            if (State == Open)
            {
                if ((Played & Bit(seat)) != 0 || !Pay(hero, Bet)) return false;
                Player = seat; Pick = card; Turned = -1; Final = -1; round++;
                Star = (int)(FunRooms.Mix(seed + ":" + Chapter + ":" + Cell + ":table:" + seat + ":" + round) % 3u);
                State = Turning; stateAt = now; awaySince = -1f;
                dirty = true;
                Debug.Log($"[Rooms] table: seat {seat} bets {Bet} on card {card}");
                return true;
            }
            if (State != Choosing || seat != Player || card == Turned) return false;
            Reveal(card, now);
            return true;
        }

        /// The dealer turns a blank that is not the picked card (of two, the dice choose).
        void TurnOne(float now)
        {
            int a = -1, b = -1;
            for (int i = 0; i < 3; i++)
                if (i != Pick && i != Star) { if (a < 0) a = i; else b = i; }
            Turned = b < 0 ? a : FunRooms.Mix(seed + ":" + Cell + ":turn:" + round) % 2u == 0 ? a : b;
            State = Choosing; stateAt = now;
            dirty = true;
        }

        void Reveal(int card, float now)
        {
            Final = card; State = Shown; stateAt = now;
            Played |= Bit(Player);
            dirty = true;
            bool won = Final == Star, changed = Final != Pick;
            var hero = HeroOf(Player);
            Debug.Log($"[Rooms] table: seat {Player} {(changed ? "changed to" : "kept")} card {Final}, the star was {Star}: {(won ? "won" : "lost")}");
            if (!won) { Say(Player, Outcome.Miss); return; }
            Say(Player, Outcome.Win);
            if (!hero) return;
            float x = TableX, d = WallDepth - 1.4f;
            if (RoomGear(hero, "win", x, d) == 0 && level) level.FunPiece(hero, "三门牌桌", x, d, false);
        }

        // ---------------------------------------------------------------- every frame
        protected override void Update()
        {
            float now = Time.time;
            if (Judges)
            {
                if (State == Turning && now >= stateAt + TurnSeconds) TurnOne(now);
                else if (State == Shown && now >= stateAt + ShowSeconds) { State = Open; Player = Pick = Turned = Final = -1; Star = -1; dirty = true; }
                else if (State == Choosing)
                {   // the player walked off: after a while it keeps the card it holds
                    var hero = HeroOf(Player);
                    bool near = hero && hero.IsAlive && Mathf.Abs(hero.X - TableX) < 6.5f && hero.Depth > WallDepth - 2f;
                    if (near) awaySince = -1f;
                    else if (awaySince < 0f) awaySince = now;
                    else if (now >= awaySince + LeftSeconds) Reveal(Pick, now);
                }
            }
            Show();
            base.Update();
        }

        void Show()
        {
            for (int i = 0; i < 3; i++)
            {
                string art = "room-card-back";
                if (State == Shown) art = i == Star ? "room-card-star" : "room-card-blank";
                else if (i == Turned && (State == Choosing)) art = "room-card-blank";
                GameSprites.Use(cards[i], art, CardWidth);
                bool held = (State == Turning || State == Choosing) && i == Pick || State == Shown && i == Final;
                cards[i].color = held ? new Color(1f, .93f, .62f) : State == Shown && i != Final ? new Color(.7f, .7f, .7f) : Color.white;
                // the card held stands a little up from its tray (no words say which one is held, 第五张清单)
                cards[i].transform.position = cardAt[i] + (held ? Vector3.up * .14f : Vector3.zero);
            }
        }

        readonly Vector3[] cardAt = new Vector3[3];

        // ---------------------------------------------------------------- checks
        internal Vector2 CardSpot(int card) => new(props[card].x, props[card].depth);
        /// The developer check: where the star is in the round on the table (the judge knows).
        internal int DevStar => Star;
        /// The developer check: every hero may play again.
        internal void DevAgain() { Played = 0; dirty = true; }

        // ---------------------------------------------------------------- co-op
        [Serializable]
        internal sealed class TableNote : FunNote
        {
            public int state, player, pick, turned, final, star, played;
        }

        private protected override FunNote Note() => new TableNote
        {
            state = State, player = Player, pick = Pick, turned = Turned, final = Final, played = Played,
            star = State == Shown ? Star : -1,
        };

        private protected override void Read(string json)
        {
            var n = JsonUtility.FromJson<TableNote>(json);
            if (n == null) return;
            if (n.state != State) stateAt = Time.time;
            State = n.state; Player = n.player; Pick = n.pick; Turned = n.turned; Final = n.final; Star = n.star; Played = n.played;
        }
    }

    /// One card on its tray: E bets on it, keeps it or changes to it.
    internal sealed class CardProp : RoomProp
    {
        internal FunTable owner;
        internal int index;
        internal override string Hint(Vector2 at, PlayerController hero) => owner ? owner.Hint(index, hero) : null;
        internal override bool Use(Vector2 at, PlayerController hero) => owner && owner.Use(index, hero);
    }
}
