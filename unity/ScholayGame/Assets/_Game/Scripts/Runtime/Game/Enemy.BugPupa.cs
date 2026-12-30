using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 虫之蛹 (首领画像 第 3 节, 主创 12-21). Three green sacs on its back are what the fight is about. On top of the shared
    /// boss rules (Enemy.BossBaseline.cs), in place of their pressure phases:
    /// - Each sac has health of its own (SacShare of the boss's). A blow from behind goes into a sac and only half of it into
    ///   the body; a blow from the front never reaches one. It keeps its back away from the heroes and turns to them
    ///   TurnDelay seconds late, and not at all in the middle of a move: that is when to get round it.
    /// - 孵化 (Hatch): a sac pulses and opens and grubs drop out. Hit that sac first (HatchBreak of its health) and it shuts.
    /// - 背对挡板 (Guard): its legs stamp, it turns its shell to the hero and sits still; blows from the front are halved.
    /// - 翻滚 (Roll): it leans over and rolls along the hero's line. Half the time it only leans.
    /// - 酸液 (Spit): two to five globs of acid, each onto a circle marked on the floor.
    /// - 爬墙酸雨 (Climb): near an end of the room it runs up the wall and acid comes down along one whole line.
    /// - 虫潮 (Swarm): after each of the first two broken sacs the others open together, grubs run in from both sides along
    ///   the lines (jump them) and acid shuts one line. Nothing hurts it meanwhile, it is shut up in its shell.
    /// - The third sac: it falls on its back and kicks for FlipSeconds, taking OpeningTaken times the damage, its only
    ///   opening. In the last half second the kicking hits whoever is close, and turning over it sprays acid all round.
    ///   After that there is nothing left to hatch: it keeps to an end of the room, spits and climbs.
    /// Co-op: the host decides; sacs, grubs and globs are shared pictures (LanVisual), the grubs from a sac ordinary enemies.
    public partial class Enemy
    {
        internal const float SacShare = .09f, HatchBreak = .3f, TurnDelay = .45f, GuardSeconds = 2f, RollFeint = .5f;
        internal const float SwarmSeconds = 4f, FlipSeconds = 3f, KickSeconds = .5f, GrubSpeed = 6.5f;
        const float ToppleSeconds = .27f, RightUpSeconds = .81f, SpitFlight = .65f, RollReach = 8.5f, RollTime = .95f, ClimbTime = .55f, ClimbHigh = .8f;
        const int SacFrames = 23, SacOpen = 9, SacBroken = 14;   // of the bug-sac clip: 0-4 pulse, 5-13 open and shut, 14-22 break
        const float BugPixel = .017f;                            // one pixel of its art, before its scale

        /// One sac. frame clock, what is left of it, and whether it is opening.
        sealed class Sac
        {
            internal float hp, clock, hit, open = -1f, broke = -1f;
            internal SpriteRenderer sr;
            internal bool Whole => broke < 0f;
        }

        /// A grub of the swarm, running along a line.
        sealed class Runner
        {
            internal float x, line, way, end, age;
            internal SpriteRenderer sr;
            internal readonly HashSet<PlayerController> heroes = new();
            internal readonly HashSet<Summon> summons = new();
        }

        struct Glob { internal float at, x, depth, flight; }

        [System.Serializable] sealed class SacSeats { public Row[] clips; [System.Serializable] internal sealed class Row { public string id; public int[] at; } }
        static Dictionary<string, int[]> sacSeats;
        static readonly EnemyDef Grub = new("grub", "小虫", EnemyTier.Mob) { hpMult = .3f, speedMult = 1.15f, damageBonus = -3 };

        Sac[] sacs;
        readonly List<Runner> runners = new();
        readonly List<Enemy> brood = new();
        readonly List<Glob> globs = new();
        float bugTurn, stepClock, bugClock, flipClock, hatchHurt, runnerClock, knockClock, wallX, bugFrom, rainClock;
        int hatching = -1, sacsBroken, swarmsDone, runnersOut;
        bool guarding, shut, flipped, everFlipped, rollFeint, stepping, rainLit;

        bool IsBug => isBoss && bossDef != null && bossDef.prefix == "bugpupa";
        static bool BugKind(BossMoveKind k) => k is BossMoveKind.Acid or BossMoveKind.Hatch or BossMoveKind.Guard or BossMoveKind.Roll or BossMoveKind.Climb or BossMoveKind.Swarm;
        BossMove BugMove(BossMoveKind kind) => System.Array.Find(bossDef.moves, m => m.kind == kind);
        int WholeSacs { get { int n = 0; if (sacs != null) foreach (var s in sacs) if (s.Whole) n++; return n; } }
        /// Nothing left on its back but one sac or none, or badly hurt: quicker, and backed into an end of the room.
        bool Backed => IsBug && (WholeSacs <= 1 || hp <= maxHp * .35f);
        float BugWait => IsBug && Backed ? .7f : 1f;

        /// Shut up in its shell while its grubs swarm: nothing hurts it.
        internal bool InShell => shut;
        /// For checks.
        internal int SacsWhole => WholeSacs;
        internal bool SacWhole(int i) => sacs != null && sacs[i].Whole;
        internal float SacLeft(int i) => sacs == null ? 0f : sacs[i].hp / SacFull;
        internal int Hatching => hatching;
        internal bool Guarding => guarding;
        internal bool Flipped => flipped;
        internal bool RollIsFeint { get => rollFeint; set => rollFeint = value; }
        internal int Brood { get { int n = 0; foreach (var g in brood) if (g && g.Living) n++; return n; } }
        internal int RunnersNow => runners.Count;
        internal int SwarmsDone => swarmsDone;
        internal const float KickFrom = ToppleSeconds + FlipSeconds - KickSeconds;   // the kicks start this long after the last sac
        internal void FaceForCheck(float way) { facing = way; bugTurn = 0f; }
        internal void HoldAttacks(float seconds) => attackCd = seconds;
        internal void HoldTurn(float seconds) => bugTurn = -seconds;
        internal void SkipSwarm() => swarmsDone = 2;
        float SacFull => Mathf.Max(1f, maxHp * SacShare);

        // ------------------------------------------------------------------ what runs all the time
        void TickBugLights(float dt)
        {
            if (!IsBug || hp <= 0) return;
            if (sacs == null) GrowSacs();
            knockClock -= dt;
            TickRunners(dt);
            for (int i = globs.Count - 1; i >= 0; i--)
            {
                var g = globs[i];
                if ((g.at -= dt) > 0f) { globs[i] = g; continue; }
                globs.RemoveAt(i);
                Fling(g);
            }
        }

        /// Every frame, in place of the shared pressure phases: the swarm a broken sac has coming.
        void TickBug(float dt)
        {
            if (sacs == null || Held || flipped || body.height > .05f) return;
            if (swarmsDone >= Mathf.Min(sacsBroken, 2) || sacsBroken >= 3 || State is not (EnemyState.Chase or EnemyState.Recover)) return;
            CancelAttack();
            BeginBossMove(BugMove(BossMoveKind.Swarm));
        }

        // ------------------------------------------------------------------ the sacs
        void GrowSacs()
        {
            sacs = new Sac[3];
            for (int i = 0; i < 3; i++)
            {
                var s = sacs[i] = new Sac { hp = SacFull, clock = i * .23f };
                s.sr = Piece("Bug's sac", "bug-sac", i * SacFrames);
                s.sr.transform.SetParent(transform, false);
            }
        }

        static int[] Seats(string clip)
        {
            if (sacSeats == null)
            {
                sacSeats = new Dictionary<string, int[]>();
                var text = Resources.Load<TextAsset>("BugSacs");
                if (text) foreach (var r in JsonUtility.FromJson<SacSeats>(text.text).clips) sacSeats[r.id] = r.at;
            }
            return clip != null && sacSeats.TryGetValue(clip, out var at) ? at : null;
        }

        /// The sacs where its back is in the picture shown now; gone from sight while it is curled up or on its back.
        void SeatSacs()
        {
            if (sacs == null) return;
            var clip = FxClip.Get("bug-sac");
            var seats = Seats(view.clip ? view.clip.id : null);
            float dt = Time.deltaTime;
            for (int i = 0; i < sacs.Length; i++)
            {
                var s = sacs[i];
                if (!s.sr) continue;
                int at = seats != null ? Mathf.Min(view.frame * 6, seats.Length - 6) + i * 2 : -1;
                s.sr.enabled = clip != null && at >= 0 && seats[at] >= 0;
                s.clock += dt; s.hit -= dt;
                if (s.broke >= 0f) s.broke += dt;
                if (!s.sr.enabled) continue;
                int f;
                if (!s.Whole) f = Mathf.Min(SacFrames - 1, SacBroken + (int)(s.broke / .06f));
                else if (s.open >= 0f) f = 5 + Mathf.Clamp((int)(s.open * 8.99f), 0, 8);
                else
                {   // beating; a hurt one beats faster, the one about to hatch fastest
                    float beat = hatching == i ? .05f : Mathf.Lerp(.07f, .13f, s.hp / SacFull);
                    f = (int)(s.clock / beat) % 5;
                }
                s.sr.sprite = clip.frames[i * SacFrames + f];
                float shake = s.hit > 0f ? Mathf.Sin(s.hit * 90f) * .05f : 0f, swell = hatching == i && s.open < 0f ? 1.16f : s.hit > 0f ? 1.06f : 1f;
                s.sr.transform.localPosition = new Vector3((seats[at] - 127.5f) * BugPixel + shake, (235.9f - seats[at + 1]) * BugPixel, 0f);
                s.sr.transform.localScale = new Vector3(swell, swell, 1f);
                s.sr.sortingOrder = view.sortingOrder - 1;
                float k = s.Whole ? Mathf.Lerp(.72f, 1f, s.hp / SacFull) : 1f;   // darker as it is worn down
                s.sr.color = new Color(view.tint.r * k, view.tint.g * k, view.tint.b * k, view.tint.a);
            }
        }

        Vector3 SacAt(int i) => sacs != null && sacs[i].sr && sacs[i].sr.enabled ? sacs[i].sr.transform.position : Center - Vector3.right * facing;

        /// What of a hit reaches the body: from behind it lands on a sac first, from the front a raised guard halves it.
        int BugHit(HitInfo info)
        {
            if (flipped || sacs == null || info.dirX == 0f) return info.damage;
            bool behind = Mathf.Sign(info.dirX) == Mathf.Sign(facing);
            if (!behind)
            {
                if (!guarding) return info.damage;
                Knock(info.point);
                return Mathf.Max(1, info.damage / 2);
            }
            int i = hatching >= 0 && sacs[hatching].Whole ? hatching : sacs[2].Whole ? 2 : sacs[1].Whole ? 1 : sacs[0].Whole ? 0 : -1;
            if (i < 0 || rolling) return info.damage;
            HurtSac(i, info.damage);
            return Mathf.Max(1, info.damage / 2);
        }

        bool rolling => bossMove != null && bossMove.kind == BossMoveKind.Roll && State == EnemyState.Strike;

        /// A blow that glances off the shell.
        void Knock(Vector3 at)
        {
            if (knockClock > 0f) return;
            knockClock = .12f;
            GameAudio.Action(GameAudio.Cue.Block, body.x, .8f);
        }

        void HurtSac(int i, int damage)
        {
            var s = sacs[i];
            s.hp -= damage; s.hit = .18f;
            if (i == hatching && State == EnemyState.Windup) hatchHurt += damage;
            if (s.hp > 0f) return;
            s.hp = 0f; s.broke = 0f; s.open = -1f; sacsBroken++;
            FxClip.Play("shot-acid-hit", SacAt(i), body.SortingOrder + 5, width: 2.1f, angle: Random.Range(-25f, 25f), flip: facing < 0f, share: true);
            GameAudio.Action(GameAudio.Cue.EelHitB, body.x, .75f);
            GameAudio.Action(GameAudio.Cue.ShieldBreak, body.x, 1.15f);
            GameFeel.Quake(body.x, .22f, .2f);
        }

        // ------------------------------------------------------------------ choosing
        bool BugMay(BossMove m, float adx)
        {
            return m.kind switch
            {
                BossMoveKind.Hatch => WholeSacs > 0 && Brood < 3,
                BossMoveKind.Guard => WholeSacs > 0,
                BossMoveKind.Climb => Mathf.Min(body.x - minX, maxX - body.x) < 11f,
                _ => true
            };
        }

        /// A hero at its back draws the guard and the roll, one far off the acid and the grubs; hurt, it spits and climbs more.
        float BugWeight(BossMove m, float adx)
        {
            bool behind = target && Mathf.Sign(target.X - body.x) != Mathf.Sign(facing), far = adx > 6f;
            float w = 1f;
            if (behind && !far && m.kind is BossMoveKind.Guard or BossMoveKind.Roll) w *= 2f;
            if (far && m.kind is BossMoveKind.Acid or BossMoveKind.Hatch) w *= 2f;
            if (Backed && m.kind is BossMoveKind.Climb or BossMoveKind.Acid or BossMoveKind.Hatch) w *= 1.7f;
            return w;
        }

        /// It turns to a hero who has got round it, only a moment late.
        void BugTurn(float dx, float dt)
        {
            if (Mathf.Abs(dx) < .3f || Mathf.Sign(dx) == Mathf.Sign(facing)) { bugTurn = Mathf.Min(bugTurn, 0f); return; }
            if ((bugTurn += dt) < TurnDelay) return;
            bugTurn = 0f; facing = Mathf.Sign(dx);
        }

        /// Short quick runs that keep it a few strides off the hero with its back to the nearer end of the room; hurt, it
        /// goes to that end and stays.
        void BugDrift(float dt)
        {
            float side = Mathf.Sign(body.x - target.X); if (Mathf.Abs(body.x - target.X) < .4f) side = -facing;
            float end = body.x - minX < maxX - body.x ? minX + 3.4f : maxX - 3.4f;
            float tx = Backed ? end : Mathf.Clamp(target.X + side * 4.8f, minX + 3.2f, maxX - 3.2f), td = target.Depth;
            bool off = Mathf.Abs(tx - body.x) > .5f || Mathf.Abs(td - body.depth) > .9f;
            if ((stepClock -= dt) <= 0f) { stepping = !stepping && off; stepClock = stepping ? Random.Range(.4f, .65f) : Random.Range(.25f, .5f); }
            if (!off) stepping = false;
            anim.Play(stepping ? move : idle);
            if (!stepping) return;
            float speed = Stats.Get(Stat.MoveSpeed) * 2.6f;
            body.x = Mathf.MoveTowards(body.x, tx, speed * dt);
            body.depth = Mathf.MoveTowards(body.depth, td, speed * .5f * dt);
        }

        // ------------------------------------------------------------------ winding up
        void FaceTarget() { if (target && Mathf.Abs(target.X - body.x) > .2f) facing = Mathf.Sign(target.X - body.x); }

        void BugStart(BossMove m, float windup, int dmg)
        {
            moveClock = 0f; bugTurn = 0f;
            switch (m.kind)
            {
                case BossMoveKind.Acid:
                {   // one on the hero, the rest round about, each a moment later
                    int n = Random.Range(Backed ? 3 : 2, 6);
                    float tx = target ? target.X : body.x, td = target ? target.Depth : body.depth;
                    for (int i = 0; i < n; i++)
                    {
                        float x = i == 0 ? tx : tx + Random.Range(-3.8f, 3.8f), d = i == 0 ? td : Random.Range(DepthBody.MinDepth + .3f, DepthBody.MaxDepth - .3f);
                        AcidCircle(Mathf.Clamp(x, minX, maxX), d, windup + i * .14f, SpitFlight, m, dmg);
                    }
                    BeginWindup(GameAudio.Cue.WindupSpit, false, .8f);
                    break;
                }
                case BossMoveKind.Hatch:
                {
                    if (Backed) timer = windupTotal = windup * .75f;
                    hatchHurt = 0f; hatching = -1; int seen = 0;
                    for (int i = 0; i < 3; i++) if (sacs != null && sacs[i].Whole && Random.Range(0, ++seen) == 0) hatching = i;
                    BeginWindupSound(GameAudio.Cue.WindupSeals, .7f);
                    break;
                }
                case BossMoveKind.Guard:
                    FaceTarget();
                    BeginWindupSound(GameAudio.Cue.BossLand, 1.5f);
                    break;
                case BossMoveKind.Roll:
                    FaceTarget();
                    rollFeint = Random.value < RollFeint; rainLit = false;
                    BeginWindup(GameAudio.Cue.WindupCharge, true, .8f);
                    break;
                case BossMoveKind.Climb:
                    wallX = body.x - minX < maxX - body.x ? minX + 3f : maxX - 3f;
                    facing = Mathf.Sign(wallX - body.x);
                    timer = windupTotal = Mathf.Abs(wallX - body.x) / 8f + ClimbTime + .45f;
                    bugFrom = body.x; stepClock = 0f; rainLit = false;
                    BeginWindupSound(GameAudio.Cue.WindupPounce, .7f);
                    break;
                case BossMoveKind.Swarm:
                    FaceTarget();
                    swarmsDone++; shut = true; runnersOut = 0; runnerClock = 0f; rainClock = 0f;
                    BeginWindupSound(GameAudio.Cue.BossEnrage);
                    GameFeel.Quake(body.x, .3f, .3f);
                    break;
            }
        }

        /// A circle on the floor and, once it is time, the glob that comes down on it: it leaves `after` seconds from now.
        void AcidCircle(float x, float depth, float after, float flight, BossMove m, int dmg)
        {
            var c = Hazard.Circle(this, x, depth, m.radius, m.depthHalf, after + flight, dmg, false, TeleOrange);
            c.Liquid = true; c.Blast = "acid-splash"; c.BlastLift = 0f; c.LandCue = GameAudio.Cue.AcidSplash;
            globs.Add(new Glob { at = after, x = x, depth = depth, flight = flight });
        }

        /// The crack in its shell, from its feet, facing right, in its standing and its climbing pictures.
        Vector3 Crack => new Vector3(body.x + facing * (view.clip == moveClip && bossMove != null && bossMove.kind == BossMoveKind.Climb ? -.6f : .62f) * CrackScale,
            DepthBody.ScreenY(body.depth) + body.height + 2.7f * CrackScale, 0f);
        float CrackScale => visualScale * DepthBody.Scale(body.depth);

        void Fling(Glob g)
        {
            foreach (var h in Hazard.All)   // in the air: it comes down whatever happens to the pupa
                if (h && h.Owner == this && h.Pending && Mathf.Abs(h.X - g.x) < .01f && Mathf.Abs(h.Depth - g.depth) < .01f) h.Launched = true;
            var to = new Vector3(g.x, DepthBody.ScreenY(g.depth), 0f);
            bool fromAbove = shut || (bossMove != null && bossMove.kind == BossMoveKind.Climb && Mathf.Abs(g.x - body.x) > 9f);
            var from = fromAbove ? to + new Vector3(-facing * 1.2f, 7.5f, 0f) : Crack;
            EnemyLob.Throw(transform.parent, from, to, g.flight, fromAbove ? 0f : 1.4f + .12f * Mathf.Abs(to.x - from.x), DepthBody.Order(Mathf.Min(body.depth, g.depth)) + 6);
            GameAudio.Action(GameAudio.Cue.EelThrowA, body.x, 1.05f);
        }

        /// Acid along one whole line, one circle after another from its own side: the line `depth` lies on.
        void LineOfAcid(float depth, float after, int dmg)
        {
            var m = BugMove(BossMoveKind.Climb);
            float line = LaneCentre(LaneOf(depth)), mid = target ? target.X : body.x, way = Mathf.Sign(mid - body.x); if (way == 0f) way = 1f;
            int k = 0;
            for (float s = -9.6f; s <= 9.7f; s += 2.4f)
            {
                float x = mid + way * s + Random.Range(-.25f, .25f);
                if (x < minX || x > maxX) continue;
                AcidCircle(x, line + Random.Range(-.18f, .18f), after + k++ * .07f, .55f, m, dmg);
            }
        }

        void BugWindup(float dt)
        {
            moveClock += dt;
            timer -= dt;
            float done = windupTotal > 0f ? Mathf.Clamp01(1f - timer / windupTotal) : 1f;
            switch (bossMove.kind)
            {
                case BossMoveKind.Acid:   // the crack swells with light
                    anim.Hold(moveClip, WindupFrame(moveClip, done));
                    break;
                case BossMoveKind.Hatch:
                    anim.Hold(moveClip, 3 + (int)(moveClock / .22f) % 2);   // bears down
                    if (hatching < 0 || !sacs[hatching].Whole || hatchHurt >= SacFull * HatchBreak)
                    {   // hit in time: it shuts again, nothing comes out
                        if (hatching >= 0) sacs[hatching].open = -1f;
                        hatching = -1;
                        GameAudio.Action(GameAudio.Cue.Denied, body.x, .7f);
                        State = EnemyState.Recover; timer = recoverTotal = .9f;
                        return;
                    }
                    if (done > .7f) sacs[hatching].open = Mathf.InverseLerp(.7f, 1f, done) * .5f;
                    break;
                case BossMoveKind.Guard:
                {   // six legs stamp, then a hop round
                    int beat = (int)(moveClock / .09f);
                    anim.Hold(moveClip, timer > .14f ? beat % 2 : 2);
                    if (timer > .14f && beat % 2 == 1 && stepClock != beat) { stepClock = beat; GameAudio.Action(GameAudio.Cue.RunHeavyLeft, body.x, .8f + .1f * (beat % 3)); }
                    break;
                }
                case BossMoveKind.Roll:
                    if (target && done < .5f) body.depth = Mathf.MoveTowards(body.depth, target.Depth, 2.4f * dt);
                    else if (!rainLit && !rollFeint) { rainLit = true; WarnForward(RollReach, RollTime, 1.1f * visualScale, .7f, TeleRed); }
                    anim.Hold(moveClip, done < .25f ? 0 : 1);
                    vx = done > .25f && (int)(moveClock / .05f) % 2 == 0 ? facing * .5f : 0f;   // rocks on the edge of its shell
                    if (tele && tele.enabled) markedArea.Draw(tele, warningColor, done);
                    break;
                case BossMoveKind.Climb:
                {   // runs to the wall and up it
                    float run = Mathf.Abs(wallX - bugFrom) / 8f, up = moveClock - run;
                    if (up < 0f)
                    {
                        body.x = Mathf.MoveTowards(body.x, wallX, 8f * dt);
                        anim.Hold(move, 1 + (int)(moveClock / .035f) % 8);
                    }
                    else
                    {
                        body.x = wallX;
                        anim.Hold(moveClip, up < ClimbTime ? Mathf.Min(5, 1 + (int)(up / ClimbTime * 5f)) : 6 + Mathf.Min(2, (int)((up - ClimbTime) / .15f)));
                        body.height = ClimbHigh * Mathf.SmoothStep(0f, 1f, up / ClimbTime);
                    }
                    if ((stepClock -= dt) <= 0f) { stepClock = .09f; GameAudio.Action(GameAudio.Cue.RunLightLeft, body.x, Random.Range(1.2f, 1.5f)); }
                    if (!rainLit && up > ClimbTime * .4f && target) { rainLit = true; LineOfAcid(target.Depth, windupTotal - moveClock, attackDamage + bossMove.bonus); }
                    break;
                }
                case BossMoveKind.Swarm:
                    anim.Hold(moveClip, Mathf.Min(5, 1 + (int)(done * 5f)));
                    foreach (var s in sacs) if (s.Whole) s.open = done * .5f;
                    break;
            }
            if (timer > 0f) return;
            BossMoves++;
            vx = 0f;
            if (bossMove.kind == BossMoveKind.Roll && rollFeint) { HideTele(); State = EnemyState.Recover; timer = recoverTotal = .25f; return; }
            State = EnemyState.Strike;
            moveClock = 0f;
            BugStrike(attackDamage + bossMove.bonus);
        }

        // ------------------------------------------------------------------ striking
        void BugStrike(int dmg)
        {
            switch (bossMove.kind)
            {
                case BossMoveKind.Acid:
                    timer = .75f;
                    GameAudio.Action(GameAudio.Cue.EelCannonA, body.x, .8f);
                    break;
                case BossMoveKind.Hatch:
                    timer = .5f;
                    DropGrubs(hatching, Backed ? 3 : 2);
                    break;
                case BossMoveKind.Guard:
                    timer = GuardSeconds; guarding = true;
                    GameAudio.Action(GameAudio.Cue.BossLand, body.x, 1.1f);
                    FxClip.Play("land-dust", body.GroundPoint, body.SortingOrder + 1, width: 2.2f * visualScale, share: true);
                    GameFeel.Shake(.12f, .12f);
                    break;
                case BossMoveKind.Roll:
                    timer = RollTime; dustClock = 0f; bugFrom = body.x;
                    GameAudio.Action(GameAudio.Cue.SwingHeavy, body.x, .6f);
                    GameAudio.Action(GameAudio.Cue.GroundSlam, body.x, .9f);
                    GameFeel.Quake(body.x, .2f, .25f);
                    break;
                case BossMoveKind.Climb:
                    timer = .9f; bugFrom = body.height;
                    GameAudio.Action(GameAudio.Cue.EelCannonB, body.x, .7f);
                    break;
                case BossMoveKind.Swarm:
                    timer = SwarmSeconds;
                    GameAudio.Action(GameAudio.Cue.BossSummon, body.x);
                    break;
            }
        }

        /// The grubs of one sac: they drop out behind it, land on their backs and get up.
        void DropGrubs(int sac, int n)
        {
            var lvl = level ? level : FindFirstObjectByType<LevelDirector>();
            if (!lvl || sac < 0) return;
            var at = SacAt(sac);
            for (int i = 0; i < n && Brood < 5; i++)
            {
                var g = lvl.SpawnCampaignEnemy(Grub, Mathf.Clamp(at.x - facing * .3f * i, minX, maxX), Mathf.Clamp(body.depth + (i - .5f) * .9f, DepthBody.MinDepth, DepthBody.MaxDepth));
                if (!g) continue;
                g.bounty = 0; g.studyWorth = 0f;
                g.body.height = Mathf.Max(.5f, at.y - DepthBody.ScreenY(g.body.depth));
                g.Launch(2.2f, -facing * (1.6f + 1.3f * i), .25f);
                g.facing = facing;
                brood.Add(g);
            }
            FxClip.Play("shot-acid-hit", at, body.SortingOrder + 5, width: 1.5f, flip: facing < 0f, share: true);
            GameAudio.Action(GameAudio.Cue.EelHitB, body.x, 1.2f);
        }

        /// Every frame of a strike of its own kinds. True: it has gone on to something else by itself.
        bool BugStrikeTick(float dt, int dmg)
        {
            moveClock += dt;
            switch (bossMove.kind)
            {
                case BossMoveKind.Acid:
                    anim.Hold(moveClip, timer > .3f ? 6 : 7);
                    return false;
                case BossMoveKind.Hatch:
                    anim.Hold(moveClip, 4);
                    if (hatching >= 0 && sacs[hatching].Whole) sacs[hatching].open = timer > 0f ? .5f + .5f * (1f - timer / .5f) : -1f;
                    if (timer <= 0f) hatching = -1;
                    return false;
                case BossMoveKind.Guard:
                    anim.Hold(moveClip, moveClock < .2f ? 3 + (int)(moveClock / .1f) : 5 + (int)(moveClock / .3f) % 3);
                    if (timer <= 0f) guarding = false;
                    return false;
                case BossMoveKind.Roll:
                {
                    float gone = Mathf.Abs(body.x - bugFrom);
                    anim.Hold(moveClip, 2 + (int)(gone / 1.05f) % 9);   // one turn every 9.5 units: its shell rolls, it does not slide
                    StrikeForward(Mathf.Min(dt, Mathf.Max(0f, timer + dt)), dmg, true);
                    if ((dustClock -= dt) <= 0f)
                    {
                        dustClock = .12f;
                        FxClip.Play("dash-dust", body.GroundPoint - new Vector3(facing * .9f, 0f, 0f), body.SortingOrder - 1, width: 2.2f, flip: facing > 0f, share: true);
                        GameAudio.Action(GameAudio.Cue.RunHeavyRight, body.x, .7f);
                    }
                    if (body.x <= minX || body.x >= maxX) { if (timer > 0f) GameFeel.Quake(body.x, .3f, .2f); timer = 0f; }
                    return false;
                }
                case BossMoveKind.Climb:
                {   // hangs there while it rains, then lets go
                    anim.Hold(moveClip, timer > .3f ? 8 : timer > .15f ? 1 : 0);
                    body.height = bugFrom * (timer > .3f ? 1f : Mathf.Clamp01(timer / .3f) * Mathf.Clamp01(timer / .3f));
                    if (timer > 0f) return false;
                    body.height = 0f;
                    GameAudio.Action(GameAudio.Cue.GroundSlam, body.x, .9f);
                    FxClip.Play("land-dust", body.GroundPoint, body.SortingOrder + 1, width: 2.4f * visualScale, share: true);
                    GameFeel.Quake(body.x, .2f, .2f);
                    return false;
                }
                case BossMoveKind.Swarm:
                    anim.Hold(moveClip, 5 + (int)(moveClock / .18f) % 3);
                    foreach (var s in sacs) if (s.Whole) s.open = timer > .4f ? .42f + .1f * Mathf.Sin(moveClock * 14f) : .5f + .5f * (1f - timer / .4f);
                    if (timer > 1.2f && (rainClock -= dt) <= 0f) { rainClock = 1.45f; LineOfAcid(LaneCentre(rainLane), .5f, dmg); }
                    if (timer > .5f && (runnerClock -= dt) <= 0f) { runnerClock = .42f; Send(); }
                    if (timer <= 0f) { foreach (var s in sacs) s.open = -1f; shut = false; }
                    return false;
            }
            return false;
        }

        // the line the swarm's acid shuts: the hero's as the first drops fall, the same to the end
        int rainLane => runnersOut == 0 && target ? swarmLane = LaneOf(target.Depth) : swarmLane;
        int swarmLane;

        void BugRecoverPose(float done)
        {
            switch (bossMove.kind)
            {
                case BossMoveKind.Roll: anim.Hold(moveClip, done < .35f ? 1 : 0); break;
                case BossMoveKind.Guard: anim.Hold(moveClip, done < .5f ? 3 : 0); break;
                case BossMoveKind.Climb: anim.Hold(moveClip, 0); break;
                case BossMoveKind.Hatch: anim.Hold(moveClip, done < .6f ? 3 : 0); break;
                case BossMoveKind.Swarm: anim.Hold(moveClip, done < .6f ? 4 : 3); break;
                default: anim.Hold(moveClip, RecoverFrame(moveClip, done)); break;
            }
        }

        // ------------------------------------------------------------------ the swarm's grubs
        /// One more, from the left and the right in turn, along a line the acid leaves open.
        void Send()
        {
            int lane = (rainLane + 1 + Random.Range(0, LaneCount - 1)) % LaneCount;
            float way = runnersOut++ % 2 == 0 ? 1f : -1f, mid = target ? target.X : body.x;
            var r = new Runner { line = LaneCentre(lane) + Random.Range(-.25f, .25f), way = way, x = Mathf.Clamp(mid - way * 11.5f, minX - 1f, maxX + 1f), age = Random.value };
            r.end = Mathf.Clamp(mid + way * 13f, minX - 1.5f, maxX + 1.5f);
            r.sr = Piece("Bug's grub", "bug-grub", 0);
            runners.Add(r);
        }

        void TickRunners(float dt)
        {
            var clip = runners.Count > 0 ? FxClip.Get("bug-grub") : null;
            for (int i = runners.Count - 1; i >= 0; i--)
            {
                var r = runners[i];
                r.age += dt; r.x += r.way * GrubSpeed * dt;
                float left = (r.end - r.x) * r.way, k = DepthBody.Scale(r.line);
                if (left <= 0f || !r.sr) { Drop(ref r.sr); runners.RemoveAt(i); continue; }
                if (clip != null) r.sr.sprite = clip.frames[(int)(r.age * clip.fps * 1.3f) % clip.frames.Length];
                r.sr.transform.position = new Vector3(r.x, DepthBody.ScreenY(r.line), 0f);
                r.sr.transform.localScale = new Vector3(r.way * k, k, 1f);
                r.sr.sortingOrder = DepthBody.Order(r.line);
                r.sr.color = new Color(1f, 1f, 1f, Mathf.Clamp01(left / 1.2f));
                if (left > .6f) StrikeArea(new AttackFootprint(r.x, r.line, .5f, .32f, SpriteFactory.Kind.ThreatBox), Mathf.Max(1, attackDamage / 2), false, r.way, r.heroes, r.summons);
            }
        }

        // ------------------------------------------------------------------ on its back
        /// The last sac is gone: over it goes, off the wall too, whatever it was doing.
        void FlipOver()
        {
            CancelAttack();
            flipped = true; flipClock = 0f; rainLit = false; bugFrom = body.height; PoiseBreaks++;
            openingLeft = ToppleSeconds + FlipSeconds + .05f;
            Stats.Add(new[] { StatMod.Pct(Stat.DamageTaken, OpeningTaken - 1f) }, openingToken);
            State = EnemyState.Down; timer = 1f; vx = 0f;
            moveClip = assetsRef.Clip(clipPrefix + "-flip") ?? weak;
            GameFeel.Blur(.15f);
            GameFeel.Quake(body.x, .35f, .3f);
            GameAudio.Action(GameAudio.Cue.BossBreak, body.x);
        }

        void FlipTick(float dt)
        {
            float was = flipClock;
            flipClock += dt;
            float lying = flipClock - ToppleSeconds;
            if (lying < 0f)
            {
                anim.Hold(moveClip, 1 + (int)(flipClock / ToppleSeconds * 2f));
                body.height = bugFrom * (1f - flipClock / ToppleSeconds);
                return;
            }
            body.height = 0f;
            if (was < ToppleSeconds)
            {
                GameAudio.Action(GameAudio.Cue.GroundSlam, body.x, .75f);
                FxClip.Play("land-dust", body.GroundPoint, body.SortingOrder + 1, width: 3f * visualScale, share: true);
                GameFeel.Quake(body.x, .3f, .25f);
            }
            if (lying < FlipSeconds)
            {   // six legs in the air; at the end they go fastest and nobody should stand there
                bool wild = lying > FlipSeconds - KickSeconds;
                spinTick -= dt;
                anim.Hold(moveClip, 3 + (int)(lying / (wild ? .045f : .1f)) % 6);
                if (wild && spinTick <= 0f)
                {
                    spinTick = .24f; hitHeroes.Clear(); hitSummons.Clear();
                    GameAudio.Action(GameAudio.Cue.EnemySwipe, body.x, .8f);
                    StrikeArea(new AttackFootprint(body.x, body.depth, 1.35f * visualScale, .9f, SpriteFactory.Kind.ThreatEllipse), Mathf.Max(1, attackDamage / 2), false, 0f, hitHeroes, hitSummons);
                }
                return;
            }
            if (lying - dt < FlipSeconds)
            {   // over it comes, acid flying off it all round, no two drops alike
                moveClip = assetsRef.Clip(clipPrefix + "-rightup") ?? idle;
                bossMove = BugMove(BossMoveKind.Acid);
                float turn = Random.Range(0f, 60f);
                for (int i = 0; i < 6; i++)
                {
                    float a = (turn + i * 60f + Random.Range(-14f, 14f)) * Mathf.Deg2Rad, r = Random.Range(2.7f, 3.7f);
                    AcidCircle(Mathf.Clamp(body.x + Mathf.Cos(a) * r, minX, maxX), Mathf.Clamp(body.depth + Mathf.Sin(a) * r * .75f, DepthBody.MinDepth, DepthBody.MaxDepth),
                        .5f + .03f * (i * 5 % 6), .45f, bossMove, attackDamage + bossMove.bonus);
                }
                GameAudio.Action(GameAudio.Cue.WindupSpit, body.x, .7f);
            }
            float rise = lying - FlipSeconds;
            anim.Hold(moveClip, Mathf.Min(moveClip.FrameCount - 1, (int)(rise / RightUpSeconds * moveClip.FrameCount)));
            if (rise < RightUpSeconds + .2f) return;
            flipped = false;
            State = EnemyState.Chase; attackCd = .6f;
            anim.Play(idle, true, false, true);
        }

        // ------------------------------------------------------------------ ending
        /// A move cut short: whatever it had going (its globs in the air still come down).
        void EndBugMove()
        {
            if (sacs == null) return;
            guarding = false; shut = false; hatching = -1;
            foreach (var s in sacs) s.open = -1f;
            globs.Clear();
        }

        /// Beaten, or gone from the room: nothing of it stays, its grubs die with it.
        void EndBug()
        {
            if (sacs == null) return;
            EndBugMove();
            flipped = false;
            foreach (var s in sacs) Drop(ref s.sr);
            foreach (var r in runners) Drop(ref r.sr);
            runners.Clear();
            foreach (var g in brood) if (g && g.Living) { g.hp = 0; g.Die(); }
            brood.Clear();
        }
    }
}
