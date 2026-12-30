using UnityEngine;

namespace ScholayGame
{
    /// 整局难度 C (主创 12-21, 「都按建议」): what every boss shares from now on; each boss's own mechanics come in later
    /// batches on top of this. With BossBaseline off (tuning key boss.baseline 0) a boss fights as before 12-21.
    /// - No poise breaks: damage no longer wears a guard down. A boss is not stunned, knocked down or pushed by hits
    ///   (as before); a freeze holds it at most BossFreezeCap seconds, and only once in BossControlGap seconds.
    /// - Breaker moves (巴克 崩天拳 and 咏春寸拳's last blow, 雅美 暗杀: Enemy.BreakGuard / BreakPoise) do not drop it:
    ///   for BreakerWindow seconds it takes BreakerBonus times the damage.
    /// - Two pressure phases instead of the half-health enrage's haste: at PressureAt1 and PressureAt2 of its health it
    ///   glows red and attacks without pause for PressureSeconds (shorter wind-ups and gaps, more repeats, faster
    ///   steps), taking PressureTaken of the damage: the hero mostly dodges. Each ends in a big opening: it drops,
    ///   seeing stars, for OpeningSeconds and takes OpeningTaken times the damage (the old poise break's look and sound,
    ///   counted in PoiseBreaks). The enrage line itself stays: its transform, idle and enraged-only moves.
    /// - The move picker is weighted chance, not the longest wait: a move that suits the distance is likelier, the
    ///   same move twice rarely, and a hero who keeps hitting it up close (Greedy) draws its close moves. Now and then
    ///   (FeintChance) it winds a move up halfway and breaks off into another.
    /// Co-op needs nothing new: the host decides, the guests see the states, flashes and effects as before.
    public partial class Enemy
    {
        public static float BossBaselineOn = 1f;
        public static bool BossBaseline { get => BossBaselineOn >= .5f; set => BossBaselineOn = value ? 1f : 0f; }
        public static float BossFreezeCap = .4f, BossControlGap = 6f;
        public static float BreakerBonus = 1.5f, BreakerWindow = 1.2f;
        public static float PressureAt1 = .75f, PressureAt2 = .4f, PressureSeconds = 5f, PressureTaken = .5f;
        public static float OpeningSeconds = 2.5f, OpeningTaken = 1.5f;
        public static float FeintChance = .2f;
        // in a pressure phase: wind-ups, move cool-downs and the gap after a move are this share; steps this much faster
        const float PressureWindup = .65f, PressureCooldown = .35f, PressureGap = .3f, PressureStep = 1.3f;
        const float GreedHits = 4f, GreedFade = 1.5f, NearReach = 2.2f;

        float pressureLeft, openingLeft, breakerLeft, lastControl = -999f, greed;
        int pressuresDone, lastPick = -1, feintPick = -1;
        bool openingDue;
        float feintCut;
        readonly object pressureToken = new object(), openingToken = new object(), breakerToken = new object();
        static readonly float[] pickWeights = new float[32];

        /// In a pressure phase (red glow, no pauses).
        internal bool Pressing => pressureLeft > 0f;
        /// Faster and redder: in a pressure phase, or (the rules before 12-21) below the enrage line.
        internal bool Hasted => BossBaseline ? Pressing : Enraged;
        /// For checks: openings and pressure phases so far, and whether it is open now.
        internal int PressuresDone => pressuresDone;
        internal bool Open => openingLeft > 0f;

        /// A freeze or another hold on a boss: false while the last one is less than BossControlGap seconds ago.
        internal bool TakeControl()
        {
            if (Time.time - lastControl < BossControlGap) return false;
            lastControl = Time.time;
            return true;
        }

        /// A breaker move lands on a boss: it takes BreakerBonus times the damage for a moment.
        internal void BreakerHit()
        {
            if (!isBoss || !Alive) return;
            if (breakerLeft <= 0f) Stats.Add(new[] { StatMod.Pct(Stat.DamageTaken, BreakerBonus - 1f) }, breakerToken);
            breakerLeft = BreakerWindow;
        }

        /// A hero's hit on the boss: hits close together make it greedy.
        void NoteGreed() => greed += 1f;
        bool Greedy(float adx) => greed >= GreedHits && adx < NearReach + Girth;

        void TickBossBaseline(float dt)
        {
            greed *= Mathf.Exp(-dt / GreedFade);
            if (breakerLeft > 0f && (breakerLeft -= dt) <= 0f) Stats.RemoveSource(breakerToken);
            if (openingLeft > 0f && (openingLeft -= dt) <= 0f) Stats.RemoveSource(openingToken);
            if (IsPrince && hp > 0) { TickPrince(dt); return; }   // phases of his own (Enemy.Prince.cs)
            if (IsPupa && hp > 0) { TickPupa(dt); return; }   // and so has 咒之蛹 (Enemy.Pupa.cs)
            if (IsBug && hp > 0) { TickBug(dt); return; }   // and 虫之蛹 (Enemy.BugPupa.cs)
            if (kit != null && hp > 0) { if (!Held) kit.Phases(dt); return; }   // a kit's boss too (Enemy.BossKit.cs)
            if (!BossBaseline || hp <= 0) return;
            if (feintPick >= 0 && State == EnemyState.Windup && timer <= feintCut) BreakOff();
            if (Pressing)
            {
                if ((pressureLeft -= dt) <= 0f) { Stats.RemoveSource(pressureToken); openingDue = true; }
                return;
            }
            if (openingDue)
            {
                if (State == EnemyState.Chase && body.height <= 0f && !Held) OpenUp();
                return;
            }
            bool busy = State is EnemyState.Down or EnemyState.GetUp or EnemyState.Transform || TransformPending && Enraged;
            float line = pressuresDone == 0 ? PressureAt1 : pressuresDone == 1 ? PressureAt2 : -1f;
            if (!busy && openingLeft <= 0f && hp <= maxHp * line) StartPressure();
        }

        /// A boss loses its temper, changes its face or calls for help: something of its own shows it (BossKit.Rage); one that has
        /// nothing throws up the dust round its feet, outwards, another cloud every time (no round swirl: 12-24).
        void RageFx() { if (kit == null || !kit.Rage()) DustRing(); }
        /// A boss comes in: the same, in place of the round ring of light that used to turn at its feet (12-24).
        /// A frame later, once its pieces are on it.
        internal void ArriveFx() => StartCoroutine(Arriving());
        System.Collections.IEnumerator Arriving() { yield return null; if (hp > 0 && (kit == null || !kit.Arrive())) DustRing(); }

        void DustRing()
        {
            int n = Random.Range(8, 11); float turn = Random.Range(0f, 360f);
            for (int i = 0; i < n; i++)
            {
                float a = (turn + (i + Random.Range(-.3f, .3f)) * 360f / n) * Mathf.Deg2Rad, r = halfWidth * Random.Range(.45f, .8f);
                float d = Mathf.Clamp(body.depth + Mathf.Sin(a) * r * .5f, DepthBody.MinDepth, DepthBody.MaxDepth);
                FxBurst.Play("boss-dust", new Vector3(body.x + Mathf.Cos(a) * r, DepthBody.ScreenY(d), 0f), DepthBody.Order(d) + (Mathf.Sin(a) > 0f ? -1 : 3), left: Mathf.Cos(a) < 0f, share: true, tint: new Color(.52f, .43f, .34f));
            }
        }

        void StartPressure()
        {
            pressuresDone++;
            pressureLeft = PressureSeconds;
            Stats.Add(new[] { StatMod.Pct(Stat.DamageTaken, PressureTaken - 1f) }, pressureToken);
            attackCd = 0f;
            for (int i = 0; i < moveCd.Length; i++) moveCd[i] = Mathf.Min(moveCd[i], .2f);
            RageFx();
            GameFeel.Quake(body.x, 0.3f, 0.3f);
            GameAudio.Action(GameAudio.Cue.BossEnrage, body.x);
        }

        /// The big opening after a pressure phase: down, seeing stars, taking more.
        void OpenUp()
        {
            openingDue = false;
            openingLeft = OpeningSeconds;
            Stats.Add(new[] { StatMod.Pct(Stat.DamageTaken, OpeningTaken - 1f) }, openingToken);
            BreakBossPoise(target ? Mathf.Sign(body.x - target.Body.x) : 0f, OpeningSeconds);
            Refresh();
        }

        /// A feint: the wind-up breaks off halfway; the move waits a little, the next pick is another.
        void BreakOff()
        {
            int pick = feintPick;
            feintPick = -1;
            CancelAttack();
            State = EnemyState.Chase; anim.Play(idle, true, false, true);
            if (pick < moveCd.Length) moveCd[pick] = Mathf.Max(moveCd[pick] > 0f ? Mathf.Min(moveCd[pick], 1.5f) : 0f, 1.5f);
            attackCd = .12f;
        }

        static bool CloseMove(BossMoveKind k) => k is BossMoveKind.Bite or BossMoveKind.Stabs or BossMoveKind.Slam or BossMoveKind.Spin or BossMoveKind.Shockwave;

        /// Which move goes next, of those off cool-down and in range: weighted chance (BossBaseline), or the one that
        /// has waited longest (before 12-21). A move without a cool-down (the plain bite) is only the fallback. -1: none.
        int PickBossMove(float adx, float add)
        {
            if (IsPrince && PrincePick() is >= 0 and var next) return lastPick = next;
            if (IsPupa && PupaPick() is >= 0 and var rain) return lastPick = rain;
            if (kit != null && kit.Pick(adx) is >= 0 and var own) return lastPick = own;
            var moves = bossDef.moves;
            int pick = -1, fallback = -1;
            float total = 0f;
            for (int i = 0; i < moves.Length; i++)
            {
                if (i < pickWeights.Length) pickWeights[i] = 0f;
                var m = moves[i];
                if (moveCd[i] > 0 || m.scripted || (m.enragedOnly && !Enraged) || (IsPupa && !PupaMay(m)) || (IsBug && !BugMay(m, adx)) || (kit != null && !kit.May(m, adx))) continue;
                // a bigger body stands further off (wantX below) and reaches further: a minimum distance moves out by
                // the same amount (a move without one stays usable point-blank) and the close moves reach as far as
                // the body is big. A spin or a leap travels: its range is how far it goes, not how big it is.
                float far = m.kind == BossMoveKind.Bite || m.kind == BossMoveKind.Slam || m.kind == BossMoveKind.Shockwave || m.kind == BossMoveKind.Stabs ? visualScale : 1f;
                float near = m.minDx > 0f ? m.minDx + Girth : 0f;
                if (adx < near || adx > m.maxDx * far || (IsPrince ? !PrinceMay(m, add) : add > m.maxDd)) continue;
                if (m.kind == BossMoveKind.Summon)
                {
                    int adds = 0; foreach (var o in All) if (!o.isBoss && o.Living) adds++;
                    if (adds >= 3) continue;
                }
                if (m.cooldown <= 0) { if (fallback < 0) fallback = i; continue; }
                if (!BossBaseline || i >= pickWeights.Length)
                {
                    if (pick < 0 || moveCd[i] < moveCd[pick]) pick = i;
                    continue;
                }
                bool close = CloseMove(m.kind), nearHero = adx < NearReach + Girth;
                float w = 1f + Mathf.Min(3f, -moveCd[i]) * .35f;   // waited longer: a little likelier
                if (close == nearHero) w *= 1.8f;                    // suits the distance
                if (close && Greedy(adx)) w *= 2.5f;                 // punishes a hero who keeps hitting it up close
                if (i == lastPick) w *= .3f;                         // rarely the same twice
                if (IsPupa && m.kind == BossMoveKind.Ribbon) w *= RibbonWeight;
                if (IsBug) w *= BugWeight(m, adx);
                if (kit != null) w *= kit.Weight(m, adx);
                pickWeights[i] = w; total += w;
            }
            if (BossBaseline && total > 0f)
            {
                float roll = Random.value * total;
                for (int i = 0; i < moves.Length && i < pickWeights.Length; i++)
                {
                    if (pickWeights[i] <= 0f) continue;
                    pick = i;
                    if ((roll -= pickWeights[i]) <= 0f) break;
                }
            }
            if (pick < 0) pick = fallback;
            if (pick >= 0) lastPick = pick;
            return pick;
        }

        /// Right after a pick: now and then the wind-up is a feint (not in a pressure phase, not a summon, barrage, lanes or
        /// beam, and only when another move could follow).
        void MaybeFeint(int pick, BossMove m)
        {
            feintPick = -1;
            // only moves whose warning is on the body or a line it hides again: not the circles, lanes and beams laid on the floor
            if (IsPrince || IsPupa || IsBug || kit != null) return;   // his crouch has its own false endings, a look and a roll feints of their own
            if (!BossBaseline || Pressing || m.cooldown <= 0f || m.kind is BossMoveKind.Summon or BossMoveKind.Lanes or BossMoveKind.Barrage or BossMoveKind.Beam) return;
            if (Random.value >= FeintChance) return;
            int others = 0;
            for (int i = 0; i < bossDef.moves.Length; i++) if (i != pick && bossDef.moves[i].cooldown > 0f && moveCd[i] <= .5f) others++;
            if (others == 0) return;
            feintPick = pick;
            feintCut = windupTotal * .5f;
        }
    }
}
