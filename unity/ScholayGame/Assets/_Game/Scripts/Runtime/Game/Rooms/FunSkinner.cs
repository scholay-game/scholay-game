using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 斯金纳箱 (第 7 阶段 7f, 房间线的表; 主创 第一百零八段): four booths in the wall of its painted room (fsk) that look
    /// the same. Stand on one's copper ring and hit the pad with K: 1 经费 a go. Each booth pays by its own hidden
    /// schedule of reinforcement: every go (连续), every 4th (定比), 1 in 4 by the dice (变比, the most addictive), the first
    /// go 20 s after the last payout (定时), 10–30 s at random (变时), or twice and never again (消退). A payout is mostly
    /// junk (1–2 经费 or a white piece of the chapter), one in ten a good one: a 挑战房's crate; the every-go booth only
    /// junk (设计文档: 每次都出，但只出烂货). A hero gets at most ten payouts in the room, then nothing more (its own
    /// 消退; else the every-go booth and the timed ones print 经费 and crates). The pigeon 雷尼基西 keeps the booths.
    /// Co-op: the booths are everyone's (one hero in a booth at a time is enough); each pays its own goes.
    public sealed class FunSkinner : FunPlay
    {
        internal static int Cost = 1, JunkFundsMin = 1, JunkFundsMax = 2, PayMax = 10;
        internal static float GoodChance = .1f, JunkPiece = .3f, FixedSeconds = 20f, VariableMin = 10f, VariableMax = 30f;
        internal const int Ratio = 4, ExtinctAfter = 2;
        const float SpinSeconds = .6f, ResultSeconds = .7f;
        /// The four booths of the painted room (fsk), in the painting's pixels: where the hero stands (the copper ring on the
        /// floor), the three windows over it (their left edges and the row), the lamp on top, the payout tray.
        static readonly (int stand, int[] windows, int y0, int y1, RectInt top, int tray)[] Painted =
        {
            (919, new[] { 768, 867, 879, 975, 990, 1086 }, 117, 207, new RectInt(900, 39, 72, 63), 1147),
            (1591, new[] { 1443, 1542, 1554, 1650, 1668, 1761 }, 117, 210, new RectInt(1554, 39, 81, 63), 1800),
            (3214, new[] { 3048, 3156, 3165, 3267, 3273, 3375 }, 111, 210, new RectInt(3150, 30, 96, 69), 3412),
            (3866, new[] { 3708, 3807, 3813, 3915, 3930, 4026 }, 111, 210, new RectInt(3840, 30, 60, 63), 4066),
        };
        const float TrayPy = 602f, KeeperPx = 620f, BoothHalf = 1.7f;
        static readonly Color LostRed = new(.75f, .16f, .12f);
        internal enum Plan { Continuous, FixedRatio, VariableRatio, FixedInterval, VariableInterval, Extinction }
        internal static string PlanName(Plan p) => p switch
        {
            Plan.Continuous => "连续", Plan.FixedRatio => "定比", Plan.VariableRatio => "变比",
            Plan.FixedInterval => "定时", Plan.VariableInterval => "变时", _ => "消退",
        };

        internal const int Ready = 0, Spinning = 1, Won = 2, Lost = 3;

        sealed class Booth
        {
            public float x, tray;
            public Plan plan;
            public int pulls, paid, state, stateCount, payTo = -1;
            public float stateAt, lastPay, nextPay;
            public bool pays, devPay;
            public readonly SpriteRenderer[] lights = new SpriteRenderer[4];   // the three windows, the lamp on top
        }

        readonly List<Booth> booths = new();
        internal int Count => booths.Count;
        readonly int[] paidTo = new int[Seats];   // payouts each seat had here (PayMax)
        readonly List<(SpriteRenderer sr, Vector3 from, Vector3 to, float age)> coins = new();
        int hooked = -1;

        protected override void Build()
        {
            // the booths' plans: four of the six, by the dice
            var plans = new List<Plan> { Plan.Continuous, Plan.FixedRatio, Plan.VariableRatio, Plan.FixedInterval, Plan.VariableInterval, Plan.Extinction };
            for (int i = plans.Count - 1; i > 0; i--) { int j = (int)(Seed01("plan" + i) * (i + 1)) % (i + 1); (plans[i], plans[j]) = (plans[j], plans[i]); }
            for (int i = 0; i < Painted.Length; i++)
            {
                var at = Painted[i];
                var bt = new Booth { x = PaintX(at.stand), tray = PaintX(at.tray), plan = plans[i], lastPay = Time.time };
                bt.nextPay = Time.time + Mathf.Lerp(VariableMin, VariableMax, UnityEngine.Random.value);
                for (int k = 0; k < 3; k++) bt.lights[k] = Piece($"booth-{i + 1}-window-{k + 1}", at.windows[2 * k], at.y0, at.windows[2 * k + 1], at.y1);
                bt.lights[3] = Piece($"booth-{i + 1}-top", at.top.xMin, at.top.yMin, at.top.xMax, at.top.yMax);
                foreach (var sr in bt.lights) if (sr) sr.enabled = false;
                var go = new GameObject("Booth " + i);
                go.transform.SetParent(transform);
                var prop = go.AddComponent<BoothProp>();
                prop.owner = this; prop.index = i; prop.x = bt.x; prop.depth = WallDepth;
                booths.Add(bt);
            }
            Keeper("renikisi", KeeperPx);
            Debug.Log($"[Rooms] skinner booths {booths.Count}: {string.Join(", ", booths.ConvertAll(bt => $"{bt.x:0.0} {PlanName(bt.plan)}"))}");
        }

        /// The booth a hero at `at` stands at (on its copper ring, by the wall), or -1.
        internal int Inside(Vector2 at)
        {
            if (at.y < WallDepth - .9f) return -1;
            for (int i = 0; i < booths.Count; i++) if (Mathf.Abs(at.x - booths[i].x) <= BoothHalf) return i;
            return -1;
        }

        /// Inside a booth: the K key with the funds icon and the cost (no words, 第五张清单).
        internal string Hint(int index, Vector2 at) => Inside(at) == index ? "K " + PromptArt.FundsIcon + Cost : null;

        // ---------------------------------------------------------------- K
        void OnAttacked(AttackEvent e)
        {
            if (!Judges || e.source != DamageSource.Melee || e.attacker is not PlayerController hero || !Plays(hero)) return;
            int i = Inside(new Vector2(hero.X, hero.Depth));
            if (i >= 0) Pull(hero, i);
        }

        /// A go at booth `index` (the judge; K inside it). A booth still spinning or showing its last go ignores it.
        internal bool Pull(PlayerController hero, int index)
        {
            if (index < 0 || index >= booths.Count) return false;
            var bt = booths[index];
            if (bt.state != Ready || !Pay(hero, Cost)) return false;
            float now = Time.time;
            bt.pulls++;
            int seat = SeatOf(hero);
            bt.pays = bt.devPay || paidTo[Mathf.Clamp(seat, 0, Seats - 1)] < PayMax && bt.plan switch
            {
                Plan.Continuous => true,
                Plan.FixedRatio => bt.pulls % Ratio == 0,
                Plan.VariableRatio => FunRooms.Mix(seed + ":" + Cell + ":booth" + index + ":" + bt.pulls) % (uint)Ratio == 0,   // 1 in 4, by the room's dice
                Plan.FixedInterval => now - bt.lastPay >= FixedSeconds,
                Plan.VariableInterval => now >= bt.nextPay,
                _ => bt.paid < ExtinctAfter,
            };
            bt.devPay = false;
            bt.payTo = seat;
            SetState(bt, Spinning, now);
            Debug.Log($"[Rooms] skinner: seat {bt.payTo} booth {index} ({PlanName(bt.plan)}) go {bt.pulls}: {(bt.pays ? "pays" : "nothing")}");
            return true;
        }

        void SetState(Booth bt, int state, float now) { bt.state = state; bt.stateAt = now; bt.stateCount++; dirty = true; }

        void Settle(Booth bt, float now)
        {
            if (!bt.pays) { SetState(bt, Lost, now); return; }
            bt.paid++; bt.lastPay = now;
            paidTo[Mathf.Clamp(bt.payTo, 0, Seats - 1)]++;
            bt.nextPay = now + Mathf.Lerp(VariableMin, VariableMax, UnityEngine.Random.value);
            SetState(bt, Won, now);
            var hero = HeroOf(bt.payTo);
            if (!hero) return;
            float x = bt.x + 1.2f, d = WallDepth - 1.3f;
            if (bt.plan != Plan.Continuous && UnityEngine.Random.value < GoodChance)
            {
                if (RoomGear(hero, "jackpot", x, d) > 0 || (level && level.FunCrate(hero, "challenge", "斯金纳箱", x, d)))
                {
                    Say(bt.payTo, Outcome.Win);
                    Debug.Log($"[Rooms] skinner: seat {bt.payTo} won the good one");
                    return;
                }
            }
            if (UnityEngine.Random.value < JunkPiece && level && level.FunPiece(hero, "斯金纳箱", x, d, true))
            {
                Say(bt.payTo, Outcome.Piece);
                return;
            }
            int funds = UnityEngine.Random.Range(JunkFundsMin, JunkFundsMax + 1);
            Earn(hero, funds);
            Say(bt.payTo, Outcome.Funds, funds);
        }

        PlayerController HeroOf(int seat) => LanSession.Active ? LanWorld.ForSeat(seat) : seat == 0 && level ? level.Player : null;

        // ---------------------------------------------------------------- every frame
        protected override void Update()
        {
            if (hooked != CombatEvents.Clears || hooked < 0)
            {   // a new room clears the bus (CombatEvents.Clear): hook again
                CombatEvents.Attacked -= OnAttacked;
                CombatEvents.Attacked += OnAttacked;
                hooked = CombatEvents.Clears;
            }
            float now = Time.time;
            if (Judges)
                foreach (var bt in booths)
                {
                    if (bt.state == Spinning && now >= bt.stateAt + SpinSeconds) Settle(bt, now);
                    else if ((bt.state == Won || bt.state == Lost) && now >= bt.stateAt + ResultSeconds) SetState(bt, Ready, now);
                }
            Show(now);
            base.Update();
        }

        readonly Dictionary<int, int> seenCount = new();

        void Show(float now)
        {
            for (int i = 0; i < booths.Count; i++)
            {
                var bt = booths[i];
                // the windows run in turn while it spins; all light and the lamp on top with a payout; dark red with none
                int running = (int)(now / .12f) % 3;
                for (int k = 0; k < bt.lights.Length; k++)
                {
                    var sr = bt.lights[k];
                    if (!sr) continue;
                    sr.enabled = bt.state switch { Spinning => k == running, Won => true, Lost => k < 3, _ => false };
                    sr.color = bt.state == Lost ? LostRed : Color.white;
                }
                if (!seenCount.TryGetValue(i, out int seen) || seen != bt.stateCount)
                {
                    if (seen != bt.stateCount && bt.state == Won && seenCount.ContainsKey(i)) Coins(bt);
                    seenCount[i] = bt.stateCount;
                }
            }
            for (int k = coins.Count - 1; k >= 0; k--)
            {
                var c = coins[k];
                c.age += Time.deltaTime;
                float t = Mathf.Clamp01(c.age / .7f);
                if (c.sr) c.sr.transform.position = Vector3.Lerp(c.from, c.to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * .9f;
                if (t >= 1f) { if (c.sr) Destroy(c.sr.gameObject); coins.RemoveAt(k); }
                else coins[k] = c;
            }
        }

        void Coins(Booth bt)
        {
            var from = new Vector3(bt.tray, PaintY(TrayPy), 0f);
            for (int k = 0; k < 2; k++)
            {
                float w = RoomArt.Width("room-coin", WallDepth);
                var sr = WorldUtil.Rect(transform, "Coin", Vector3.zero, new Vector2(w, w), Color.white, RoomArt.Order(WallDepth) + 5);
                GameSprites.Use(sr, "room-coin", w);
                sr.transform.position = from;
                coins.Add((sr, from, new Vector3(from.x + .5f + k * .45f, DepthBody.ScreenY(WallDepth - .8f), 0f), -k * .12f));
            }
            GameAudio.Play(GameAudio.Cue.Pickup);
        }

        protected override void OnDestroy()
        {
            CombatEvents.Attacked -= OnAttacked;
            base.OnDestroy();
        }

        // ---------------------------------------------------------------- checks
        internal Plan PlanOf(int index) => booths[index].plan;
        internal int StateOf(int index) => booths[index].state;
        internal int PullsOf(int index) => booths[index].pulls;
        internal int PaidOf(int index) => booths[index].paid;
        internal int PaidTo(int seat) => paidTo[seat];
        /// Where a hero stands inside booth `index` (x, depth).
        internal Vector2 InsideSpot(int index) => new(booths[index].x, WallDepth);
        /// Developer check: booth `index`'s clocks, its last payout `sincePay` seconds back (定时) and the next 变时 one
        /// due in `untilNext`.
        internal void DevClock(int index, float sincePay, float untilNext) { var bt = booths[index]; bt.lastPay = Time.time - sincePay; bt.nextPay = Time.time + untilNext; }
        /// Developer check: the next go at booth `index` pays, whatever its plan.
        internal void DevPay(int index) => booths[index].devPay = true;

        // ---------------------------------------------------------------- co-op
        [Serializable]
        internal sealed class SkinnerNote : FunNote
        {
            public int[] state, stateCount, pulls;
        }

        private protected override FunNote Note() => new SkinnerNote
        {
            state = booths.ConvertAll(bt => bt.state).ToArray(),
            stateCount = booths.ConvertAll(bt => bt.stateCount).ToArray(),
            pulls = booths.ConvertAll(bt => bt.pulls).ToArray(),
        };

        private protected override void Read(string json)
        {
            var n = JsonUtility.FromJson<SkinnerNote>(json);
            if (n?.state == null || n.state.Length != booths.Count || n.stateCount == null || n.stateCount.Length != booths.Count) return;
            for (int i = 0; i < booths.Count; i++)
            {
                if (booths[i].stateCount != n.stateCount[i]) booths[i].stateAt = Time.time;
                booths[i].state = n.state[i]; booths[i].stateCount = n.stateCount[i];
                if (n.pulls?.Length == booths.Count) booths[i].pulls = n.pulls[i];
            }
        }
    }

    /// One booth: says what to do there (K is the go; no E).
    internal sealed class BoothProp : RoomProp
    {
        internal FunSkinner owner;
        internal int index;
        internal override bool InReach(Vector2 at) => owner && owner.Inside(at) == index;
        internal override string Hint(Vector2 at, PlayerController hero) => owner ? owner.Hint(index, at) : null;
    }
}
