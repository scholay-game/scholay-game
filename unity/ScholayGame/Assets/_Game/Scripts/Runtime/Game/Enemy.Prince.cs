using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 王子 (首领画像 第 1 节, 主创 12-21; 12-22 「踢桌子比较跳戏」: every move comes from the cane). On top of the shared boss
    /// rules (Enemy.BossBaseline.cs), in place of their pressure phases:
    /// - 点名 (Mark): the cane points a hero out, a gold ring stays at its feet for MarkSeconds and every charge steps onto
    ///   its line until just before it runs. One jump, or two changes of lane, shakes the ring off.
    /// - 扑冲 (Charge): one to three runs. The crouch before the first has three endings: the run, a dead stop into 教鞭连刺
    ///   (a flick of light behind him first) or a hop back and then the run. A hero who keeps hitting him from up close
    ///   for GreedySeconds makes the hop twice as likely.
    /// - 教鞭连刺 (Stabs): three thrusts; the tip flashes three times first. 贴地一鞭 (Lash): a gold light sweeps along his
    ///   line over the floor, a jump clears it.
    /// - 罚站 (Detention), once, at DetentionAt of his health or when he loses BurstShare of it within BurstSeconds: a knock,
    ///   the room dims, a bell; then three to five rings (主创 12-22 「快速画出一个矩形，尝试圈玩家」). He leaps to a corner of the
    ///   next one, a sound and a flare of the mane with it, and runs once round it with the cane's tip on the floor. As it
    ///   closes, the floor inside burns: whoever is in it, or walks in while it burns, is hurt once. Nothing else of it
    ///   hurts. He glows gold and takes DetentionTaken of the damage.
    /// - At KneelAt, once, he kneels and pants for KneelSeconds and takes OpeningTaken times the damage; then his mane
    ///   flares and he rises with an upward cut (Rise) that throws whoever stayed. From then on 点名 marks two: two
    ///   heroes, or the only hero and the lane beside it.
    /// Nothing is written on the screen. The host decides all of it; the rings, lines and lights are shared sprites.
    public partial class Enemy
    {
        internal const float MarkSeconds = 4f, KneelAt = .5f, KneelSeconds = 3f, KneelDown = .45f, HastyAt = .4f;
        internal const float DetentionAt = .6f, BurstShare = .2f, BurstSeconds = 10f, DetentionTaken = .1f;
        const float ChargeLock = .22f, HintLead = .2f, GreedySeconds = 2f, StopChance = .3f, HopChance = .2f;
        /// How long the cane stays up after 起身上挑: as long as its light (prince-rise-slash, 20 frames at 26 a second).
        internal const float RiseHold = .8f, RiseLower = .25f;
        const float StabOut = .12f, StabBack = .16f, LashSpeed = 11f, LashRange = 12f;
        const float KnockSeconds = 1.1f, HopSeconds = .4f;
        static readonly Color Gold = new Color(1f, .78f, .35f, 1f);

        internal enum Crouch { Run, Stop, Hop }

        /// Whom 点名 marked: a hero, or (a second mark with one hero about) the lane beside it.
        sealed class Mark
        {
            internal PlayerController hero;
            internal bool beside, grounded, over;
            internal float line, left = MarkSeconds, age, ended;
            internal int lane, changes;
            internal SpriteRenderer ring;
        }

        readonly List<Mark> marks = new List<Mark>();
        readonly List<(float at, int hp)> health = new List<(float, int)>();
        readonly object detentionToken = new object();
        SpriteRenderer dimmer;
        Ring ring;   // the one he is drawing; rings: that one and those still burning
        readonly List<Ring> rings = new List<Ring>();
        FxParticle tipSparks;
        Crouch crouch;
        bool crouchHinted, stabLow, detained, kneeled, kneeling, markedLast, hopping;
        int runsDone, stabsDone, tipFlashes, bellStage;
        float greedyFor, healthClock, moveClock, stabClock, hopFrom, hopTo, hopFromDepth, hopToDepth, manePulse;
        // 罚站: which part of a ring he is at, how many are left, whose turn it is, and the corner he leaps to
        int ringStage, ringsLeft, ringTurn;
        float ringSide, dimLeft;
        PlayerController ringed;

        bool IsPrince => isBoss && bossDef != null && bossDef.prefix == "prince";
        /// For checks, and for the statistics bot.
        internal int MarksOn { get { int n = 0; foreach (var m in marks) if (!m.over) n++; return n; } }
        internal bool Detaining => bossMove != null && bossMove.kind == BossMoveKind.Detention && State is EnemyState.Windup or EnemyState.Strike;
        internal bool Kneeling => kneeling;
        internal bool SecondPhase => kneeled;
        internal Crouch CrouchEnds { get => crouch; set => crouch = value; }
        internal int RunsLeft { set => repeatsLeft = value; }
        /// The ring being drawn, for checks: the floor it takes in, and how much of it is drawn (0 before, 1 closed).
        internal bool Drawing(out AttackFootprint area, out float done)
        {
            area = ring != null ? ring.area : default; done = ring != null ? ring.done : 0f;
            return ring != null;
        }
        internal int RingsLeft { set => ringsLeft = value; }
        internal int RingsDrawn { get; private set; }
        /// The rings of 罚站 whose wind-up sound has been heard, and whom the last one was for.
        internal int RingCues { get; private set; }
        internal PlayerController Ringed => ringed;
        internal static int LaneOf(float depth) => Mathf.Clamp(Mathf.FloorToInt((depth - DepthBody.MinDepth) / LaneWidth), 0, LaneCount - 1);
        internal static float LaneCentre(int lane) => DepthBody.MinDepth + (lane + .5f) * LaneWidth;

        static bool PrinceKind(BossMoveKind k) => k is BossMoveKind.Mark or BossMoveKind.Stabs or BossMoveKind.Lash or BossMoveKind.Detention or BossMoveKind.Rise;
        BossMove PrinceMove(BossMoveKind kind) => System.Array.Find(bossDef.moves, m => m.kind == kind);

        // ------------------------------------------------------------------ what runs all the time
        /// His rings and the dimmed room run on also while a story card holds the fight.
        void TickPrinceLights(float dt)
        {
            if (!IsPrince) return;
            TickMarks(dt);
            TickDim(dt);
            TickRings(dt);
        }

        /// Every frame, in place of the shared pressure phases: how greedy the hero is, and when 罚站 and the
        /// kneeling come.
        void TickPrince(float dt)
        {
            manePulse += dt;
            float adx = target ? Mathf.Abs(target.X - body.x) : 99f;
            greedyFor = Greedy(adx) ? greedyFor + dt : Mathf.Max(0f, greedyFor - dt * 2f);
            if ((healthClock -= dt) <= 0f)
            {
                healthClock = .25f;
                health.Add((Time.time, hp));
                while (health.Count > 0 && Time.time - health[0].at > BurstSeconds) health.RemoveAt(0);
            }
            if (Held || body.height > .05f || kneeling || State is not (EnemyState.Chase or EnemyState.Recover)) return;
            bool burst = health.Count > 0 && health[0].hp - hp >= maxHp * BurstShare;
            if (!detained && (hp <= maxHp * DetentionAt || burst)) { StartDetention(); return; }
            if (!kneeled && hp <= maxHp * KneelAt) Kneel();
        }

        void StartDetention()
        {
            CancelAttack();
            ClearMarks();
            BeginBossMove(PrinceMove(BossMoveKind.Detention));
        }

        /// Down on one knee, out of breath: his only big opening.
        internal void Kneel()
        {
            CancelAttack();
            ClearMarks();
            kneeling = kneeled = true;
            PoiseBreaks++;
            openingLeft = KneelDown + KneelSeconds;
            Stats.RemoveSource(openingToken);
            Stats.Add(new[] { StatMod.Pct(Stat.DamageTaken, OpeningTaken - 1f) }, openingToken);
            State = EnemyState.Down; timer = openingLeft; vx = 0f; body.height = 0f;
            anim.Play(weak ? weak : idle, false, false, true);
            GameFeel.Quake(body.x, .2f, .2f);
            GameAudio.Action(GameAudio.Cue.BossBreak, body.x);
        }

        /// While he kneels (from the Down state). True once he starts to rise.
        bool KneelTick(float dt)
        {
            var pant = assetsRef.Clip("prince-pant");
            anim.Tick(dt);
            if (timer <= KneelSeconds && pant && anim.Clip != pant) anim.Play(pant, true, false, true);
            if ((timer -= dt) > 0f) return false;
            kneeling = false;
            if (target) facing = target.X >= body.x ? 1f : -1f;
            BeginBossMove(PrinceMove(BossMoveKind.Rise));
            return true;
        }

        // ------------------------------------------------------------------ 点名
        /// Marks the target, and from the kneeling on a second hero or the lane beside the only one.
        internal void CallOut()
        {
            ClearMarks();
            if (!target || !LanWorld.Available(target)) return;
            AddMark(target, false);
            if (!kneeled) return;
            PlayerController other = null;
            if (level)
                foreach (var h in level.Heroes)
                    if (h && h != target && LanWorld.Available(h) && h.IsAlive && (!other || Mathf.Abs(h.X - body.x) < Mathf.Abs(other.X - body.x))) other = h;
            AddMark(other ? other : target, !other);
        }

        void AddMark(PlayerController hero, bool beside)
        {
            var m = new Mark { hero = hero, beside = beside, lane = LaneOf(hero.Depth), line = hero.Depth };
            if (beside) m.line = LaneCentre(m.lane == LaneCount - 1 ? m.lane - 1 : m.lane + 1);
            m.ring = GameSprites.World(transform.parent, "Prince's ring", "prince-call-ring", Vector3.zero, 3.4f, Color.white, 0,
                SpriteFactory.Kind.Circle, new Vector2(3.4f, 1f));
            PlaceRing(m);
            LanVisual.Track(m.ring);
            marks.Add(m);
        }

        void PlaceRing(Mark m)
        {
            if (!m.ring) return;
            float depth = m.beside ? m.line : m.hero ? m.hero.Depth : m.line, x = m.hero ? m.hero.X : m.ring.transform.position.x;
            float pop = 1f + .35f * Mathf.Max(0f, 1f - m.age / .15f) + (m.over ? .5f * m.ended / .25f : 0f);
            float size = 3.4f / Mathf.Max(.01f, m.ring.sprite.bounds.size.x) * DepthBody.Scale(depth) * pop;
            m.ring.transform.position = new Vector3(x, DepthBody.ScreenY(depth), 0f);
            m.ring.transform.localScale = new Vector3(size, size, 1f);
            m.ring.sortingOrder = DepthBody.Order(depth) - 8;
            float alpha = m.over ? 1f - m.ended / .25f : Mathf.Min(1f, m.left / .4f) * (.85f + .15f * Mathf.Sin(m.age * 9f));
            m.ring.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
        }

        void TickMarks(float dt)
        {
            bool shaken = false;
            foreach (var m in marks)
            {
                m.age += dt;
                if (m.over) { m.ended += dt; PlaceRing(m); continue; }
                var h = m.hero;
                if ((m.left -= dt) <= 0f || !h || !h.IsAlive || !LanWorld.Available(h)) m.over = true;
                else if (!m.beside)
                {
                    if (h.Body.height < .05f) m.grounded = true;
                    int lane = LaneOf(h.Depth);
                    if (lane != m.lane && Mathf.Abs(h.Depth - LaneCentre(m.lane)) > LaneWidth * .5f + .1f) { m.lane = lane; m.changes++; }
                    if ((m.grounded && h.Body.height > .5f) || m.changes >= 2) { m.over = true; shaken |= !kneeled || marks.Count < 2 || marks[1].beside; }
                }
                PlaceRing(m);
            }
            if (shaken) foreach (var m in marks) m.over = true;   // the lane beside a hero goes with its ring
            for (int i = marks.Count - 1; i >= 0; i--)
                if (marks[i].over && marks[i].ended >= .25f) { DropRing(marks[i]); marks.RemoveAt(i); }
        }

        static void DropRing(Mark m)
        {
            if (!m.ring) return;
            LanVisual.End(m.ring);
            Destroy(m.ring.gameObject);
        }

        void ClearMarks()
        {
            foreach (var m in marks) DropRing(m);
            marks.Clear();
        }

        /// The marked line this run goes for: with two marks they take turns.
        bool Called(out float line, out PlayerController hero)
        {
            line = 0f; hero = null;
            int on = MarksOn;
            if (on == 0) return false;
            int want = runsDone % on;
            foreach (var m in marks)
                if (!m.over && want-- == 0) { line = m.beside ? m.line : m.hero.Depth; hero = m.hero; return true; }
            return false;
        }

        // ------------------------------------------------------------------ choosing
        /// Before the weighted pick: the runs follow a 点名. -1: no say in it.
        int PrincePick()
        {
            if (!markedLast || MarksOn == 0) return -1;
            markedLast = false;
            return System.Array.FindIndex(bossDef.moves, m => m.kind == BossMoveKind.Charge);
        }

        /// A charge crosses to a marked hero's line by itself; no second 点名 while a ring is out.
        bool PrinceMay(BossMove m, float add) => m.kind == BossMoveKind.Mark ? MarksOn == 0 : add <= m.maxDd || (m.kind == BossMoveKind.Charge && MarksOn > 0);

        /// Impatient at low health: the waits between his moves shrink.
        float PrinceWait => IsPrince && hp <= maxHp * HastyAt ? .3f : 1f;

        void PrinceBegin(BossMove m)
        {
            markedLast = m.kind == BossMoveKind.Mark;
            if (m.kind != BossMoveKind.Charge) return;
            runsDone = 0;
            repeatsLeft = Random.Range(0, 3);
            float hop = HopChance * (greedyFor > GreedySeconds ? 2f : 1f), run = 1f - StopChance - HopChance;
            float roll = Random.value * (run + StopChance + hop);
            crouch = roll < run ? Crouch.Run : roll < run + StopChance ? Crouch.Stop : Crouch.Hop;
            if (crouch == Crouch.Hop && Mathf.Abs(HopTo() - body.x) < 1.5f) crouch = Crouch.Run;   // his back is to the wall
        }

        float HopTo() => Mathf.Clamp(body.x - facing * 3.4f, minX, maxX);

        // ------------------------------------------------------------------ winding up
        void PrinceStart(BossMove m, float windup)
        {
            moveClock = 0f; crouchHinted = false; tipFlashes = 0; hopping = false;
            switch (m.kind)
            {
                case BossMoveKind.Mark:
                    ShowTele(new AttackFootprint(body.x, body.depth, .1f, .1f, SpriteFactory.Kind.ThreatEllipse), TeleOrange);
                    BeginWindup(GameAudio.Cue.WindupBlink, false);
                    break;
                case BossMoveKind.Charge:
                    AimRun();
                    break;
                case BossMoveKind.Stabs:
                    WarnForward(.4f, StabOut, 2.4f * visualScale, .45f, TeleRed);
                    BeginWindup(GameAudio.Cue.WindupMelee, false);
                    break;
                case BossMoveKind.Lash:
                    WarnForward(0f, 1f, LashRange, .45f, TeleRed);
                    BeginWindup(GameAudio.Cue.WindupHeavy, true, .85f);
                    break;
                case BossMoveKind.Rise:
                    ShowTele(new AttackFootprint(body.x + facing * 2.5f, body.depth, 3.3f, .9f, SpriteFactory.Kind.ThreatEllipse), TeleRed);
                    BeginWindup(GameAudio.Cue.WindupCharge, true, .8f);
                    break;
                case BossMoveKind.Detention:
                    detained = true;
                    bellStage = 0; ringStage = 0; ringsLeft = Random.Range(3, 6);
                    ringTurn = Random.Range(0, 4);
                    Stats.RemoveSource(detentionToken);
                    Stats.Add(new[] { StatMod.Pct(Stat.DamageTaken, DetentionTaken - 1f) }, detentionToken);
                    break;
            }
        }

        void AimRun() => WarnForward(11f * (Enraged ? 1.2f : 1f) * ChargeSeconds, ChargeSeconds, 1.5f * visualScale, .55f, TeleRed);

        /// Winding up a move of his. True: this frame is done (the shared wind-up does nothing more).
        bool PrinceWindup(float dt)
        {
            moveClock += dt;
            timer -= dt;
            if (hopping) return HopTick(dt);
            switch (bossMove.kind)
            {
                case BossMoveKind.Charge:
                    CrouchTick(dt);
                    return hopping || bossMove.kind != BossMoveKind.Charge || timer > 0f;
                case BossMoveKind.Stabs:
                {   // drawn back, side on; at each flash of its tip the cane twitches forward
                    if (tipFlashes < 3 && moveClock >= windupTotal * (.2f + .28f * tipFlashes)) { tipFlashes++; TipFlash(1.1f, StabReadyTip); }
                    float since = moveClock - windupTotal * (.2f + .28f * (tipFlashes - 1));
                    anim.Hold(moveClip, tipFlashes > 0 && since < .08f ? 3 : 1);
                    break;
                }
                case BossMoveKind.Lash:
                    anim.Hold(moveClip, Mathf.Min(moveClip.FrameAt(moveClock), StrikeFrame(moveClip) - 1));
                    if (!tipSparks && moveClock > .15f)
                    {   // the tip drags over the floor
                        tipSparks = FxClip.Play("prince-tip-sparks", Tip(DragTip), body.SortingOrder + 2, width: 2.8f, flip: facing < 0f, loop: true, share: true);
                        GameAudio.Action(GameAudio.Cue.IronCrackle, body.x, .9f);
                    }
                    break;
                case BossMoveKind.Mark:
                    anim.Hold(moveClip, Mathf.Min(moveClip.FrameAt(moveClock), StrikeFrame(moveClip) - 1));
                    if (tipFlashes == 0 && moveClock > windupTotal * .55f) { tipFlashes++; TipFlash(1.8f, RaisedTip); }
                    break;
                case BossMoveKind.Rise:
                    anim.Hold(moveClip, Mathf.Min(moveClip.FrameAt(moveClock), StrikeFrame(moveClip) - 1));
                    if (tipFlashes == 0) { tipFlashes++; SkillFx.Flash(Center + Vector3.up * .4f, Gold, 3.2f, 1.6f, windupTotal, share: true, peakAt: .7f); }
                    break;
                case BossMoveKind.Detention:
                    KnockTick(dt);
                    break;
            }
            if (timer > 0f) return true;
            BossMoves++;
            State = EnemyState.Strike;
            PrinceStrike(attackDamage + bossMove.bonus);
            return true;
        }

        /// The crouch: he steps onto the marked line and turns with the hero until just before the run, then one of its
        /// three endings. The first part looks the same for all of them.
        void CrouchTick(float dt)
        {
            anim.Hold(moveClip, CrouchFrame());
            if (timer > ChargeLock && target)
            {
                var at = target;
                if (Called(out float line, out var called))
                {   // however far across the room it is, he is on the line before the run (the crouch of a repeat is short)
                    line = Mathf.Clamp(line, DepthBody.MinDepth, DepthBody.MaxDepth);
                    float speed = Mathf.Max(7f, Mathf.Abs(line - body.depth) / Mathf.Max(dt, timer - ChargeLock - .06f));
                    body.depth = Mathf.MoveTowards(body.depth, line, speed * dt);
                    if (called) at = called;
                }
                float dx = at.X - body.x;
                if (Mathf.Abs(dx) > .4f) facing = Mathf.Sign(dx);
                AimRun();
            }
            float done = windupTotal > 0f ? Mathf.Clamp01(1f - timer / windupTotal) : 1f;
            markedArea.Draw(tele, warningColor, done);
            if (crouch == Crouch.Run) return;
            if (!crouchHinted && timer <= HintLead)
            {
                crouchHinted = true;
                if (crouch == Crouch.Stop)
                {   // the flick of his tail
                    var tail = Tip(TailTip);
                    FxClip.Play("prince-tip-sparks", tail, body.SortingOrder + 3, width: 2.4f, flip: facing > 0f, loop: true, duration: .22f, fade: .08f, share: true);
                    GameAudio.Action(GameAudio.Cue.FamiliarSwipe, body.x, 1.5f);
                }
            }
            if (timer > (crouch == Crouch.Hop ? .1f : 0f)) return;
            HideTele();
            if (crouch == Crouch.Stop)
            {   // pulls up short and thrusts
                repeatsLeft = 0;
                GameAudio.Action(GameAudio.Cue.BackHop, body.x, .8f);
                FxClip.Play("dash-dust", body.GroundPoint, body.SortingOrder - 1, width: 1.5f, flip: facing > 0f, share: true);
                StartBoss(PrinceMove(BossMoveKind.Stabs), .4f);
                return;
            }
            crouch = Crouch.Run;
            StartHop(HopTo(), body.depth);
            GameAudio.Action(GameAudio.Cue.BackHop, body.x, .9f);
        }

        /// The clip prince-pounce: 0 to 3 the crouch (lower and lower, the tail sinking back), 4 to 6 in the air, 7 down again.
        const int PounceLow = 3, PounceOff = 4, PounceLand = 7;

        /// Down for the run. A run after a run starts from where he came down; before a dead stop the tail whips up and back.
        int CrouchFrame()
        {
            if (runsDone > 0 && moveClock < .1f) return PounceLand;
            if (crouch == Crouch.Stop && crouchHinted) return (int)((HintLead - timer) / .05f) % 2 == 0 ? 0 : PounceLow;
            return Mathf.Clamp((int)(moveClock / Mathf.Max(.01f, windupTotal) * (PounceLow + 1)), 0, PounceLow);
        }

        /// 扑冲 itself: pushes off, stretches out, and gathers his legs just before he is down. Dust only where he leaves the floor and where he comes down.
        void PounceTick()
        {
            if (anim.Clip == moveClip && view.frame < PounceOff) PounceDust(-.9f);
            anim.Hold(moveClip, timer > ChargeSeconds - .1f ? PounceOff : timer > .14f ? PounceOff + 1 : PounceOff + 2);
        }

        void PounceDust(float ahead) =>
            FxClip.Play("dash-dust", body.GroundPoint + new Vector3(facing * ahead, 0f, 0f), body.SortingOrder - 1, width: 2.1f, flip: facing > 0f, share: true);

        void StartHop(float x, float depth)
        {
            hopping = true; timer = HopSeconds; EndWindupFlash();
            hopFrom = body.x; hopTo = x; hopFromDepth = body.depth; hopToDepth = depth;
        }

        /// In the air backwards; landed, he crouches for the run.
        bool HopTick(float dt)
        {
            HopMove();
            if (timer > 0f) return true;
            hopping = false; body.height = 0f;
            StartBoss(bossMove, .5f);
            return true;
        }

        void HopMove()
        {
            float t = 1f - Mathf.Clamp01(timer / HopSeconds);
            body.x = Mathf.Lerp(hopFrom, hopTo, t);
            body.depth = Mathf.Lerp(hopFromDepth, hopToDepth, t);
            body.height = 4f * .8f * t * (1f - t);
            anim.Hold(moveClip, 0);
        }

        // ------------------------------------------------------------------ striking
        void PrinceStrike(int dmg)
        {
            switch (bossMove.kind)
            {
                case BossMoveKind.Mark:
                    timer = .25f;
                    CallOut();
                    TipFlash(1.2f, PointTip);
                    GameAudio.Action(GameAudio.Cue.BossWarn, body.x, 1.1f);
                    break;
                case BossMoveKind.Stabs:
                    stabsDone = 0; stabClock = 0f;
                    timer = bossMove.count * (StabOut + StabBack);
                    break;
                case BossMoveKind.Lash:
                    timer = .16f;
                    EndSparks();
                    HideTele();
                    EnemyShot.Fire(this, body.x + facing * 1.1f * visualScale, body.depth, 0f, facing, LashRange, LashSpeed, dmg, bossMove.heavy,
                        "prince-ground-arc", 4.2f, null, 0f, true, sweep: true);
                    FxClip.Play("prince-tip-sparks", Tip(SweptTip), body.SortingOrder + 2, width: 3.8f, flip: facing < 0f, loop: true, duration: .3f, fade: .15f, share: true);
                    GameAudio.Action(GameAudio.Cue.SwingBow, body.x, .8f);
                    break;
                case BossMoveKind.Rise:
                    timer = RiseHold;
                    HideTele();
                    StrikeArea(markedArea, dmg, true, facing, hitHeroes, hitSummons, h => h.TossUp(8.5f));
                    FxClip.Play("prince-rise-slash", body.GroundPoint + new Vector3(facing * 3.3f, 1.6f, 0f), body.SortingOrder + 6, width: 8.5f, flip: facing < 0f, share: true);
                    GameAudio.Action(GameAudio.Cue.SwingHeavy, body.x, .7f);
                    GameFeel.Quake(body.x, .3f, .25f);
                    break;
                case BossMoveKind.Detention:
                    timer = 60f;   // until its last ring has burnt out
                    NextRing();
                    break;
            }
        }

        /// Every frame of a strike of his own kinds.
        void PrinceStrikeTick(float dt, int dmg)
        {
            moveClock += dt;
            switch (bossMove.kind)
            {
                case BossMoveKind.Stabs:
                {
                    float beat = StabOut + StabBack, into = stabClock - (stabsDone - 1) * beat;
                    if (stabsDone < bossMove.count && stabClock >= stabsDone * beat)
                    {
                        stabsDone++; into = 0f;
                        hitHeroes.Clear(); hitSummons.Clear();
                        WarnForward(.4f, StabOut, 2.4f * visualScale, .45f, TeleRed);
                        stabLow = target && Mathf.Abs(target.X - body.x) < 1.6f * visualScale;   // right in front of him: steeply down
                        TipFlash(.8f, stabLow ? StabLowTip : StabTip);
                        GameAudio.Action(GameAudio.Cue.SwingBow, body.x, 1.05f + .08f * stabsDone);
                    }
                    int thrust = Mathf.Min(2 * stabsDone, StrikeFrame(moveClip));   // the clip: steeply down, then back, out, back, out, back, out, back
                    if (into < StabOut) { anim.Hold(moveClip, stabLow ? 0 : thrust); StrikeForward(Mathf.Min(dt, StabOut - into), dmg, false); }
                    else { HideTele(); anim.Hold(moveClip, thrust + 1); }
                    stabClock += dt;
                    break;
                }
                case BossMoveKind.Detention: DetentionTick(dt, dmg); break;
                case BossMoveKind.Rise:
                    anim.Hold(moveClip, moveClip.FrameAt(moveClock));   // up with the light, and there the cane stays until it is gone
                    break;
                case BossMoveKind.Lash:
                case BossMoveKind.Mark:
                    anim.Hold(moveClip, StrikeFrame(moveClip));
                    break;
            }
        }

        // ------------------------------------------------------------------ 罚站
        /// Two knocks, the room dims and a bell rings; the first ring follows.
        void KnockTick(float dt)
        {
            float t = moveClock;
            anim.Hold(attack, Mathf.Repeat(t, .26f) < .13f && t < .52f ? StrikeFrame(attack) : 0);
            if (bellStage < 2 && t >= bellStage * .26f) { bellStage++; GameAudio.Action(GameAudio.Cue.Block, body.x, .62f); TipFlash(1f, ThrustTip); }
            else if (bellStage == 2 && t >= .6f)
            {
                bellStage++;
                dimLeft = DimSeconds;
                GameAudio.Action(GameAudio.Cue.AmbushBell, body.x, .7f, gain: 1.6f);
            }
        }

        // A ring's size on the floor halfway up it (half its front and its back edge, narrower by the floor's perspective), and its clocks. It is drawn as one picture scaled as a whole (RingScale), and
        // what it takes in is scaled with it: its height follows the floor's perspective by itself, its width by RingScale.
        internal const float RingFront = 4.9f, RingBack = 3.9f, RingDepth = 2.58f, RingLeap = .35f, RingDraw = .8f, RingFire = .5f;
        const float RingFade = .3f;
        static float RingScale(float depth) => DepthBody.Scale(depth) / DepthBody.Scale((DepthBody.MinDepth + DepthBody.MaxDepth) * .5f);

        /// One ring: its picture (prince-ring: frame n shows it drawn as far as n), the floor inside it, and its clock.
        sealed class Ring
        {
            internal AttackFootprint area;
            internal float side, done, left = float.PositiveInfinity;   // left: seconds from the fire's start to the end
            internal SpriteRenderer line;
            internal Hazard burn;
            internal readonly List<FxParticle> fire = new List<FxParticle>();
        }

        /// The floor a ring around the hero takes in: the hero in its middle, all of it on the floor.
        AttackFootprint RingAround(PlayerController hero)
        {
            float halfDepth = RingDepth * .5f;
            float depth = Mathf.Clamp(hero ? hero.Depth : body.depth, DepthBody.MinDepth + halfDepth, DepthBody.MaxDepth - halfDepth);
            float scale = RingScale(depth), front = RingFront * scale;
            float at = hero ? hero.X : body.x, x = Mathf.Clamp(at, minX + front, maxX - front);
            // in a corner at the wall its narrower back edge would leave the hero outside: it goes on toward him, its front
            // corner past where one can walk (by about 1)
            float reach = Mathf.Lerp(front, RingBack * scale, Mathf.InverseLerp(depth - halfDepth, depth + halfDepth, hero ? hero.Depth : body.depth));
            if (reach < front) reach -= .1f;
            x = Mathf.Clamp(x, at - reach, at + reach);
            return new AttackFootprint(x, depth, (RingFront + RingBack) * .5f * scale, halfDepth,
                SpriteFactory.Kind.ThreatBox, lean: (RingFront - RingBack) * .5f * scale);
        }

        /// The next ring: the heroes take turns. He leaps to its corner at the wall, the one on his side.
        void NextRing()
        {
            if (ringsLeft-- <= 0) { ringStage = 2; moveClock = 0f; return; }
            ringed = target;
            if (level)
            {
                var up = new List<PlayerController>();
                foreach (var h in level.Heroes) if (h && h.IsAlive && LanWorld.Available(h)) up.Add(h);
                if (up.Count > 0) ringed = up[ringTurn++ % up.Count];
            }
            ringStage = 0; moveClock = 0f;
            hopFrom = body.x; hopFromDepth = body.depth;
            ringSide = body.x >= RingAround(ringed).X ? 1f : -1f;
            RingCues++;
            BeginWindupSound(GameAudio.Cue.WindupCharge, 1.1f);
        }

        /// How far ahead of the cane's tip his feet are as he drags it.
        float DragLead(float depth) => -DragTip.x * visualScale * DepthBody.Scale(depth);

        /// Where on the ring s is (0 to 1), and which way he faces there: from the corner at the wall down its near side, along the front, up the far side,
        /// and along the wall back to where it began, so that he closes it behind the hero.
        static Vector2 OnRing(AttackFootprint a, float side, float s, out float way)
        {
            const float w = 9f, d = 1.92f;   // the shares of the way the picture's frames give the long and the short sides
            float at = Mathf.Clamp01(s) * 2f * (w + d), back = a.Depth + a.HalfDepth, front = a.Depth - a.HalfDepth;
            float atBack = side * a.HalfWidthAt(back), atFront = side * a.HalfWidthAt(front);
            way = -side;
            if (at <= d) return new Vector2(a.X + Mathf.Lerp(atBack, atFront, at / d), Mathf.Lerp(back, front, at / d));
            if ((at -= d) <= w) return new Vector2(a.X + Mathf.Lerp(atFront, -atFront, at / w), front);
            way = Mathf.Lerp(-side, side, (at -= w) / d);
            if (at <= d) return new Vector2(a.X - Mathf.Lerp(atFront, atBack, at / d), Mathf.Lerp(front, back, at / d));
            return new Vector2(a.X + Mathf.Lerp(-atBack, atBack, (at - d) / w), back);
        }

        void DetentionTick(float dt, int dmg)
        {
            if (ringStage == 0)
            {   // the leap: the corner goes with the hero until he lands on it
                float t = Mathf.Clamp01(moveClock / RingLeap);
                var area = RingAround(ringed);
                float back = area.Depth + area.HalfDepth;
                body.x = Mathf.Lerp(hopFrom, area.X + ringSide * (area.HalfWidthAt(back) - DragLead(back)), t);   // the cane's tip on the corner
                body.depth = Mathf.Lerp(hopFromDepth, back, t);
                body.height = 4f * 1.1f * t * (1f - t);
                facing = body.x >= area.X ? -1f : 1f;
                anim.Hold(move, move ? Mathf.Min(1, move.FrameCount - 1) : 0);
                if (t < 1f) return;
                body.height = 0f; ringStage = 1; moveClock = 0f;
                ring = new Ring { area = area, side = ringSide };
                rings.Add(ring);
                ring.burn = Hazard.On(this, area, RingDraw, Mathf.Max(1, dmg / 2), Gold, RingFire).Unseen();
                tipSparks = FxClip.Play("prince-tip-sparks", Tip(DragTip), body.SortingOrder + 2, width: 2.8f, flip: facing < 0f, loop: true, share: true);
                GameAudio.Action(GameAudio.Cue.IronCrackle, body.x, .9f);
                return;
            }
            if (ringStage == 1)
            {   // the cane's tip runs round it and he runs ahead of the tip; up the far side he turns round
                ring.done = Mathf.Clamp01(moveClock / RingDraw);
                var tip = OnRing(ring.area, ring.side, ring.done, out float way);
                float lead = DragLead(tip.y) * way;
                facing = Mathf.Sign(way);
                body.x = Mathf.Clamp(tip.x + lead, minX, maxX); body.depth = tip.y;
                ring.burn.GoOffIn(Mathf.Max(0f, RingDraw - moveClock));
                DrawRing(ring);
                var drag = assetsRef.Clip(Look + "-lash");   // its last frames before the sweep: the tip trails behind him on the floor
                if (tipSparks) tipSparks.transform.position = new Vector3(tip.x, DepthBody.ScreenY(tip.y), 0f);
                anim.Hold(drag, drag ? Mathf.Max(0, StrikeFrame(drag) - 2) : 0);
                if (moveClock < RingDraw) return;
                EndSparks();
                Ignite(ring);
                ring = null; RingsDrawn++;
                NextRing();
                return;
            }
            anim.Hold(attack, RecoverFrame(attack, .5f));   // the last one burns out
            if (moveClock >= RingFire) EndDetention();
        }

        void DrawRing(Ring r)
        {
            var clip = FxClip.Get("prince-ring");
            if (clip == null) return;
            if (!r.line)
            {
                r.line = new GameObject("Prince's ring line").AddComponent<SpriteRenderer>();
                r.line.transform.SetParent(transform.parent, false);
                r.line.transform.position = new Vector3(r.area.X, DepthBody.ScreenY(r.area.Depth), 0f);
                r.line.transform.localScale = Vector3.one * RingScale(r.area.Depth);
                r.line.flipX = r.side < 0f;   // drawn from its right-hand corner
                r.line.sortingOrder = DepthBody.Order(r.area.Depth + r.area.HalfDepth) - 9;
                LanVisual.Track(r.line);
            }
            int n = clip.frames.Length;
            r.line.sprite = clip.frames[Mathf.Clamp(Mathf.FloorToInt(r.done * n), 0, n - 1)];
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// For checks: is all of him, standing with his feet at (x, y) in the world, inside the picture of a hero at heroDepth
        /// (this machine's camera left and right; up and down the 1080p frame, which a batch run's camera is smaller than)?
        internal static bool AllInView(float x, float y, float heroDepth)
        {
            var cam = Camera.main;
            float scale = DepthBody.Scale(DepthBody.DepthAt(y)), half = 1.95f * scale;
            float low = PaintedRoom.RoomBottom + 5.4f, high = PaintedRoom.RoomTop - 5.4f;
            float middle = low >= high ? (low + high) * .5f : Mathf.Clamp(DepthBody.ScreenY(heroDepth) + 1.2f, low, high);
            return cam && x - half >= cam.transform.position.x - 9.6f && x + half <= cam.transform.position.x + 9.6f && y >= middle - 5.4f && y + 4.7f * scale <= middle + 5.4f;
        }
#endif

        /// It has closed: the floor inside burns for RingFire, whatever becomes of him but his death.
        void Ignite(Ring r)
        {
            r.done = 1f; DrawRing(r);
            r.burn.Launched = true;
            r.left = RingFire;
            // three layers, so that the flames in front of a hero hide his legs whichever row he stands in
            var at = new Vector3(r.area.X, DepthBody.ScreenY(r.area.Depth), 0f);
            float scale = RingScale(r.area.Depth);
            void Flames(string layer, float depth) => r.fire.Add(FxClip.Play("prince-ring-fire-" + layer, at, DepthBody.Order(r.area.Depth + depth),
                width: FxClip.Size("prince-ring-fire-" + layer).x * scale, flip: r.side < 0f, share: true));
            Flames("back", .23f); Flames("mid", -.65f); Flames("front", -1.4f);
            SkillFx.Flash(at + Vector3.up * .5f, FxClip.Get("prince-ring-fire-mid")?.light ?? Gold, 4.2f, .6f, RingFire, share: true);
            GameAudio.Action(GameAudio.Cue.StatusBurn, r.area.X, .7f, gain: 1.6f);
            GameFeel.Shake(.14f, .15f);
        }

        void TickRings(float dt)
        {
            for (int i = rings.Count - 1; i >= 0; i--)
            {
                var r = rings[i];
                if ((r.left -= dt) > 0f) continue;
                if (r.line) r.line.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f + r.left / RingFade));
                if (r.left <= -RingFade) { EndRing(r); rings.RemoveAt(i); }
            }
        }

        static void EndRing(Ring r)
        {
            if (r.burn) r.burn.Cancel();
            foreach (var f in r.fire) if (f) { LanVisual.End(f); Destroy(f.gameObject); }
            if (r.line) { LanVisual.End(r.line); Destroy(r.line.gameObject); }
        }

        void EndRings()
        {
            foreach (var r in rings) EndRing(r);
            rings.Clear();
            ring = null;
        }

        void EndDetention()
        {
            Stats.RemoveSource(detentionToken);
            HideTele();
            timer = 0f;
        }

        const float DimSeconds = 1.4f;

        /// The room goes dark for a moment, behind the actors.
        void TickDim(float dt)
        {
            if (dimLeft <= 0f) return;
            dimLeft -= dt;
            if (!dimmer)
            {
                dimmer = WorldUtil.Rect(transform.parent, "Room dims", new Vector3(body.x, 0f, 0f), new Vector2(60f, 24f), Color.clear, DepthBody.Order(DepthBody.MaxDepth) - 20);
                LanVisual.Track(dimmer);
            }
            if (dimLeft <= 0f) { EndDim(); return; }
            float t = 1f - dimLeft / DimSeconds;
            dimmer.color = new Color(.02f, .03f, .06f, .6f * Mathf.Clamp01(Mathf.Min(t / .15f, (1f - t) / .45f)));
        }

        void EndDim()
        {
            dimLeft = 0f;
            if (!dimmer) return;
            LanVisual.End(dimmer);
            Destroy(dimmer.gameObject);
            dimmer = null;
        }

        // ------------------------------------------------------------------ light
        // where the cane's tip is in his clips: ahead of his feet and above them, before his scale
        static readonly Vector2 StabReadyTip = new(.35f, 1.3f), StabTip = new(2.18f, .9f), StabLowTip = new(1.31f, .5f), TailTip = new(-1.3f, 1.95f), ThrustTip = new(2.26f, 1.98f), RaisedTip = new(-1.03f, 3.48f),
                                PointTip = new(2.77f, 2.5f), DragTip = new(-1.11f, .07f), SweptTip = new(2.66f, .13f);
        Vector3 Tip(Vector2 at) => body.GroundPoint + new Vector3(facing * at.x * visualScale, body.height + at.y * visualScale, 0f);

        /// The tip of the cane lights up.
        void TipFlash(float width, Vector2 at)
        {
            var tip = Tip(at);
            FxClip.Play("prince-tip-sparks", tip, body.SortingOrder + 4, width: width * 1.6f, flip: facing < 0f, loop: true, duration: .14f, fade: .08f, share: true);
            SkillFx.Flash(tip, Gold, 1.1f + width, .9f, .16f, share: true);
            if (bossMove != null && bossMove.kind == BossMoveKind.Stabs) GameAudio.Action(GameAudio.Cue.ChargeReady, body.x, 1.3f, gain: .6f);
        }

        void EndSparks()
        {
            if (!tipSparks) return;
            LanVisual.End(tipSparks);
            Destroy(tipSparks.gameObject);
            tipSparks = null;
        }

        /// Whatever cuts his move short (CancelAttack): nothing of it stays behind.
        void EndPrinceMove()
        {
            if (ring != null) { EndRing(ring); rings.Remove(ring); ring = null; }   // never closed: nothing burns
            EndSparks();
            hopping = false; kneeling = false;
            Stats.RemoveSource(detentionToken);
        }

        /// Gone, or beaten: his rings and the dimmed room too.
        void EndPrince() { EndPrinceMove(); EndRings(); ClearMarks(); EndDim(); }

        /// After 起身上挑 the raised cane comes down the way it went up.
        int RiseDown(LayeredClip c, float done) => Mathf.Clamp(c.FrameCount - 2 - (int)(done * 4f), c.impactFrame + 1, c.FrameCount - 1);

        /// His gold glow (GoldFlash: the mane and a halo behind the head, his uniform stays black): through 罚站, and as his mane flares before he rises.
        internal const float ManeFlare = .4f;   // no brighter than any wind-up (总台 12-22): the mane keeps its own light and dark
        bool PrinceGlow(out float glow)
        {
            glow = 0f;
            if (!IsPrince || bossMove == null || State is not (EnemyState.Windup or EnemyState.Strike)) return false;
            if (bossMove.kind == BossMoveKind.Detention)
            {
                glow = .08f + .02f * Mathf.Sin(manePulse * 10f);   // low, so that the flare before a ring stands out below WindupFlashPeak
                if (State == EnemyState.Strike && ringStage < 2)   // up as he leaps, down again as he draws
                    glow = Mathf.Lerp(glow, ManeFlare, Mathf.Clamp01(ringStage == 0 ? moveClock / .1f : 1f - moveClock / .2f));
            }
            else if (bossMove.kind == BossMoveKind.Rise && State == EnemyState.Windup) glow = ManeFlare * Mathf.Clamp01(moveClock / .08f) * (1f - .5f * Mathf.Clamp01(moveClock / Mathf.Max(.1f, windupTotal)));
            return glow > 0f;
        }
    }
}
