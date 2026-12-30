using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ScholayGame
{
    /// Plays the solo hero for CampaignAutopilot's real-combat statistics (-campaign-real), like a steady player who
    /// watches the floor. A quarter second after a warning shows (a player's reaction time; Reaction) it keeps out of the warned
    /// area (hazards, a grunt's or a boss's wind-up, a charge's lane): it walks to the quickest safe spot and, when the hit
    /// lands before it gets there, rolls through it (a roll is invulnerable for its first quarter second). A spinning boss
    /// drifts after the hero, so from a spin it runs instead (across the floor first, where the spin follows slowest),
    /// rolls through the beats it cannot outrun and does not turn back to fight until the spin is over. The reaction time
    /// is what makes quicker wind-ups (an enraged boss) and crowded rooms cost hits. Otherwise it fights like the solo
    /// companions (SoloCompanion): up to the nearest enemy at its hero's range (a boss from just outside its bite). When the
    /// boss walks in, or a grunt walks up to a hero who shoots from afar (雅美, 热烈), it backs off in one go, past its range,
    /// then turns and fights for a while before it backs off again. A warning that comes while it swings K is left by L's
    /// back-hop once the swing has struck, as a player does. These three came 12-22: numbers from before do not compare.
    /// It fights lined up in depth, firing or striking on the fire interval,
    /// and every few seconds the ready skill furthest along the skill row, unless something is about to go off nearby,
    /// a grunt stands within striking distance or a boss close by is not in an opening (a skill roots the hero: a
    /// rhino's leap or roll for a second or more). Skills come from the row only: J or K and L are never pressed within a chord's
    /// window of each other (PlayerController.ChordWindow), where they would cast a core instead of shooting or rolling.
    /// Its numbers compare playthroughs, heroes and tuning passes with each other, not with people, so keep its behaviour
    /// fixed between baseline runs (planning/二周目数值台账.md).
    internal sealed partial class CampaignBot
    {
        const float SkillEvery = 2.5f;
        /// While a move has loaded J (FireSupply: 雅美's 浮空追踪箭, 神圣箭雨 and 神剑御雷), the bot mashes J this fast, as the
        /// move is meant to be played: about 6 taps a second. At its normal pace, and only from the ground, most of
        /// the shots ran out of time and learning such a move made her weaker (12-23).
        const float MashEvery = .16f;
        /// A warning is acted on this long after it shows. The ledger's runs use the default; a slower one
        /// (-campaign-reaction, tools/unity check campaign reaction=0.5) estimates how a less practised player fares.
        internal const float DefaultReaction = .25f;
        internal static float Reaction = DefaultReaction;
        /// Holds J this long for a charged shot (PlayerController.ChargedPower) instead of tapping it; 0, the default, taps
        /// as the ledger's runs do. -campaign-hold / tools/unity check campaign hold=0.45 asks how much a hero's tap-only
        /// numbers undersell it (0.2.0 M5: is 热烈 slow, or does tapping cost her?).
        internal static float Hold;
        const float RollLead = .15f;      // roll when a hit lands this soon: PlayerController.DodgeInvuln (.25 s) covers it
        const float RollRecovery = .45f;  // the next roll at the earliest (a roll lasts PlayerController.DodgeSeconds, .36 s)
        const float Margin = .25f, DepthMargin = .12f;   // a safe spot is this far outside every warned area
        const float LeapFlight = .5f, ChargeSpeed = 11f; // Enemy: a leap lands this long after its wind-up; a charge's front speed
        const float SpinBeat = .35f;      // Enemy.BossStrike: a spin hits around the boss this often, from its first frame on
        const float SpinNearX = 2.5f, SpinNearDepth = 1f;   // it starts running from a spin this close to the spin's area
        const float SpinFarX = 6f, SpinFarDepth = 2.5f;     // and keeps running until this far (stopping loses the run-up)
        const float BackOff = .6f;        // a boss this far inside the hero's range is kited back out
        const float GruntBackOff = 2.2f;  // a grunt this near a hero who shoots from afar is
        const float BackPast = .3f;       // how far past the range a retreat goes (it still fires from there: reach + .5)
        const float BackSeconds = 1.4f, FightSeconds = 1.6f;   // a retreat ends after so long; the next one waits so long
        const float StrikeX = 2.5f, StrikeDepth = .6f;   // a grunt this close strikes before a skill's cast is over
        static float ChordGap => PlayerController.ChordWindow + .05f;   // J or K and L at least this far apart

        // An enemy keeps the area it warns of and its wind-up clock to itself (Enemy.markedArea / timer / bossMove); the bot
        // reads them as a player reads the floor. If Enemy renames them the bot stops seeing enemy warnings: CanSeeWarnings
        // turns false and the autopilot fails the run instead of reporting a blind bot's numbers.
        static readonly FieldInfo MarkedArea = EnemyField("markedArea"), Clock = EnemyField("timer"), CurrentMove = EnemyField("bossMove");
        static FieldInfo EnemyField(string name) => typeof(Enemy).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        internal static bool CanSeeWarnings => MarkedArea?.FieldType == typeof(AttackFootprint) && Clock?.FieldType == typeof(float) &&
                                               CurrentMove?.FieldType == typeof(BossMove);

        struct Threat
        {
            public AttackFootprint area;
            public float inSeconds;   // until it goes off; 0 = it is going off (a spin, a charge passing, a beam's linger)
        }

        readonly PlayerController p;
        readonly List<Threat> threats = new List<Threat>();
        // when each enemy's current wind-up was first seen (stamp: its boss move count and wind-up or strike)
        readonly Dictionary<Enemy, (int stamp, float seen)> sighted = new Dictionary<Enemy, (int, float)>();
        float nextAttack, nextSkill, nextMash, rolledAt = -9f;
        internal int Mashed;   // J taps spent on a loaded move
        float holdFrom = -1f;   // when it went down on J for a charged shot (Hold)
        float attackPressed = -9f, rollPressed = -9f;   // the last J or K press, the last L press
        Vector2 refuge;   // the safe spot it is heading for (x, depth)
        bool fleeing, rolling, hopping, backingOff;
        float backFrom, backAgainAt;   // when this retreat began, when the next may
        // a boss winding up a spin or spinning (seen for the reaction time), the area it hits and the time to its next beat
        Enemy spinner;
        AttackFootprint spinArea;
        float spinNext, spinStruck;   // spinStruck: when the spin's beats started
        bool spinning, spinFleeing;
        Vector2 spinFlee;   // the way it runs from this spin (kept while the spin lasts: turning back costs the run-up)

        /// Rolls and back-hops out of a warned area.
        internal int Dodges { get; private set; }
        int hops = -1;   // the hero's back-hops when last looked
        internal int SkillsUsed { get; private set; }
        /// What it was doing on its last tick (idle, evade, back, close, turn, wait, aim, fire, melee, skill): the hit log names it.
        internal string Doing { get; private set; } = "idle";

        internal CampaignBot(PlayerController player)
        {
            p = player;
            nextSkill = Time.time + 1f;
        }

        /// Stop pressing anything (the room ended, a story page came up, or the autopilot takes over).
        internal void Release()
        {
            fleeing = spinFleeing = backingOff = false;
            if (holdFrom >= 0f) LetGo();
            if (!p) return;
            p.autoMove = Vector2.zero; p.autoHolds = 0;
            p.autoFirePress = p.autoMeleePress = p.autoDodgePress = p.autoBackHopPress = false;
        }

        internal void Tick()
        {
            Decide();
            // a held J (Hold) is let go as soon as the bot stops waiting to fire: a short hold still fires a plain shot
            if (holdFrom >= 0f && Doing != "wait" && Doing != "fire") LetGo();
        }

        void LetGo()
        {
            if (p) p.autoFire = false;
            holdFrom = -1f;
        }

        void Decide()
        {
            var level = p ? p.Level : null;
            if (!p || !level || !p.IsAlive || level.Completed || (level.Story && level.Story.Showing)) { Release(); Doing = "idle"; return; }
            bool roll = p.State == PlayerState.Dodge;
            if (roll && !rolling) { Dodges++; rolledAt = Time.time; }   // a roll the hero did start (Roll)
            rolling = roll;
            if (p.BackHops != hops) { if (hops >= 0 && hopping) Dodges++; hops = p.BackHops; hopping = false; }
            p.autoMove = Vector2.zero;
            if (Rides && Ride()) return;
            // (the rhino's Ub trap and magma no longer aim since 12-21: a half-second wind-up, then they go down by themselves.)
            // (Yami's Ub moves no longer aim since 12-21: a half-second bow draw, then the blow goes off by itself.)
            Collect();
            if (Evade()) { Doing = "evade"; backingOff = false; return; }
            fleeing = false;
            if (spinner) { Doing = "wait"; backingOff = false; return; }   // out of the spin's way: wait for it to end

            var target = Nearest();
            Doing = "idle";
            if (!target) return;
            float dx = target.X - p.X, dd = target.Depth - p.Depth;
            float direction = Mathf.Sign(dx), distance = Mathf.Abs(dx);
            float reach = Reach(target), gap = distance - reach;
            if (BackingOff(target, direction, distance, gap))
            {
                p.autoMove = Safe(Toward(direction * (gap - BackPast - .3f), dd));   // aims a little past it: Toward eases off at the end
                Doing = "back";
                return;
            }
            // close in to the hero's range on the target's lane without stepping onto warned ground, then face it
            p.autoMove = Safe(Toward(direction * Mathf.Max(0f, gap), dd));
            Doing = "close";
            if (distance > .1f && p.Facing != direction)
            {
                p.autoMove = Safe(new Vector2(direction, 0f));
                Doing = "turn";
                return;
            }
            if (distance > reach + .5f || Mathf.Abs(dd) > .28f) return;
            Doing = "wait";
            if (p.TryGetComponent<FireSupply>(out var loaded) && loaded.SupplyActive)
            {   // no other skill meanwhile: one of the same route would throw the rest of the shots away
                if (holdFrom >= 0f) LetGo();
                if (Time.time < nextMash || Time.time - rollPressed <= ChordGap ||
                    p.State is not (PlayerState.Free or PlayerState.Air or PlayerState.Attack)) return;
                nextMash = Time.time + MashEvery;
                p.autoFirePress = true;
                attackPressed = Time.time;
                Mashed++;
                Doing = "fire";
                return;
            }
            if (holdFrom >= 0f)
            {   // charging a shot (Hold): let go once it has charged that long
                if (Time.time - holdFrom >= Hold) { LetGo(); attackPressed = Time.time; Doing = "fire"; }
                return;
            }
            if (Time.time < nextAttack || (p.State != PlayerState.Free && p.State != PlayerState.Attack)) return;
            if (Time.time - rollPressed <= ChordGap) return;   // L + J or K would be a chord

            nextAttack = Time.time + Mathf.Max(.2f, p.FireInterval);
            bool calm = Calm();   // a skill or a strike roots the hero for a moment
            if (calm && Time.time >= nextSkill && Opening() && UseReadySkill()) { Doing = "skill"; return; }
            bool melee = calm && distance < p.Def.meleeRange * .8f;
            if (melee) p.autoMeleePress = true;
            else if (Hold > 0f) { p.autoFire = true; holdFrom = Time.time; }   // J goes down; the wait above lets it go
            else p.autoFirePress = true;
            attackPressed = Time.time;
            Doing = melee ? "melee" : "fire";
        }

        /// The hero shoots from afar (雅美, 热烈): grunts are kept away too.
        bool FromAfar => !p.Def.blunderbuss && !p.Def.ThrowsBall;

        /// A retreat from `target`, begun when it is too near and there is room behind, kept up until the hero is past its
        /// range (or BackSeconds): no turning back and forth on the edge of the range.
        bool BackingOff(Enemy target, float direction, float distance, float gap)
        {
            float behind = direction > 0f ? p.X - LevelDirector.PlayerMinX : LevelDirector.PlayerMaxX - p.X;
            bool room = behind > 1f && !Behind(direction);
            if (backingOff)
            {
                if (room && gap < BackPast && Time.time - backFrom < BackSeconds) return true;
                backingOff = false;
                backAgainAt = Time.time + FightSeconds;
                return false;
            }
            bool near = target.isBoss ? gap < -BackOff : FromAfar && distance < GruntBackOff;
            if (!near || !room || Time.time < backAgainAt) return false;
            backingOff = true;
            backFrom = Time.time;
            return true;
        }

        /// Another enemy stands close behind the hero, where a retreat would run into it.
        bool Behind(float direction)
        {
            foreach (var e in Enemy.All)
                if (e && e.Alive && (p.X - e.X) * direction is > 0f and < 2.5f && Mathf.Abs(e.Depth - p.Depth) < .8f) return true;
            return false;
        }

        /// How far from the target it fights: the hero's range, and against a boss at least just outside its bite.
        float Reach(Enemy target)
        {
            float reach = p.Def.blunderbuss ? 2.5f : p.Def.ThrowsBall ? 3.6f : 4.6f;
            return target.isBoss ? Mathf.Max(reach + target.Girth, .52f + 2f * target.visualScale + .3f) : reach;
        }

        Enemy Nearest()
        {
            Enemy best = null;
            float bestScore = float.MaxValue;
            foreach (var e in Enemy.All)
            {
                if (!e || !e.Alive) continue;
                float score = Mathf.Abs(e.X - p.X) + Mathf.Abs(e.Depth - p.Depth) * 2f;
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        /// Nothing close by can strike while a skill roots the hero: no grunt within striking distance, and every boss
        /// within 8 along the floor is recovering from a move, stunned, knocked down or getting up.
        bool Opening()
        {
            foreach (var e in Enemy.All)
            {
                if (!e || !e.Alive) continue;
                float ax = Mathf.Abs(e.X - p.X);
                if (e.isBoss ? ax < 8f && !(e.State is EnemyState.Recover or EnemyState.Stun or EnemyState.Down or EnemyState.GetUp)
                             : ax < StrikeX && Mathf.Abs(e.Depth - p.Depth) < StrikeDepth) return false;
            }
            return true;
        }

        /// The ready skill furthest along the row (core moves come first, learned middle moves and the ultimate later).
        /// The id of the skill the bot cast last (CampaignAutopilot puts skill damage down to its route).
        internal string LastSkill;
        internal int LastSlot = -1;

        bool UseReadySkill()
        {
            nextSkill = Time.time + SkillEvery;
            var skills = p.Skills;
            if (skills == null) return false;
            for (int i = skills.Count - 1; i >= 0; i--)
            {
                var skill = skills[i];
                if (skill == null || skill.passive || skill.CooldownLeft > 0f || skill.WaitingForEnd && skill.turnBack != null) continue;
                if (p.UseSkill(i)) { SkillsUsed++; LastSkill = skill.id; LastSlot = i; return true; }
            }
            return false;
        }

        // ------------------------------------------------------------------ staying out of harm's way
        /// Every warned area on the floor that has shown for the reaction time, with the time until it goes off.
        void Collect()
        {
            threats.Clear();
            var spun = spinner;
            spinner = null;
            float now = Time.time;
            foreach (var h in Hazard.All)
                if (h && h.Warns(out var area, out float inSeconds, out float shown) && shown >= Reaction)
                    threats.Add(new Threat { area = area, inSeconds = inSeconds });
            // a grunt's or elite's shot in flight (EnemyShot): its aim line showed before it was fired, so it is seen at once
            foreach (var s in EnemyShot.All)
                if (s && s.Warns(p.X, out var path, out float reaches))
                    threats.Add(new Threat { area = path, inSeconds = reaches });
            if (!CanSeeWarnings) return;
            foreach (var e in Enemy.All)
            {
                if (!e) continue;
                e.Kit<Enemy.ConciergeKit>()?.Lines(p.X, p.Depth, Reaction, (area, soon) => threats.Add(new Threat { area = area, inSeconds = soon }));
                bool windup = e.State == EnemyState.Windup;
                // Living: a blinked-out enemy (Enemy.Blink.cs) is not to be hit, but its warning is to be dodged
                if (!e.Living || !e.Telegraph || !e.Telegraph.enabled || (!windup && e.State != EnemyState.Strike)) { sighted.Remove(e); continue; }
                // a new wind-up (a chained charge's included) is seen afresh; its strike continues what was seen
                int stamp = e.BossMoves * 2 + (windup ? 0 : 1);
                if (!sighted.TryGetValue(e, out var sight) || (windup && sight.stamp != stamp)) sight.seen = now;
                sighted[e] = (stamp, sight.seen);
                if (now - sight.seen < Reaction) continue;
                float t = windup ? (float)Clock.GetValue(e) : 0f;
                var area = (AttackFootprint)MarkedArea.GetValue(e);
                if (e.isBoss && CurrentMove.GetValue(e) is BossMove m)
                {
                    if (m.kind == BossMoveKind.Summon) continue;
                    if (m.kind == BossMoveKind.Leap) t = windup ? t + LeapFlight : (float)Clock.GetValue(e);   // lands when its flight ends
                    if (m.kind == BossMoveKind.Charge)
                    {   // the charge's front reaches the hero later the further down the lane it stands
                        float ahead = (p.X - e.X) * e.Facing - 1.5f * e.visualScale;
                        t += Mathf.Max(0f, ahead) / (ChargeSpeed * (e.Enraged ? 1.2f : 1f));
                    }
                    if (m.kind == BossMoveKind.Spin)
                    {   // its first beat ends the wind-up, the next ones follow every SpinBeat
                        if (windup) spinning = false;
                        else if (!spinning || e != spun) { spinning = true; spinStruck = now; }
                        if (!windup) t = SpinBeat - Mathf.Repeat(now - spinStruck, SpinBeat);
                        spinner = e; spinArea = area; spinNext = t;
                    }
                }
                else if (e.Dashing)
                {   // a grunt's or elite's charge (Enemy.Dash.cs): the same, at its own speed; markedArea is what is still ahead of it
                    float ahead = (p.X - e.X) * e.Facing - e.DashReach;
                    t += Mathf.Max(0f, ahead) / Mathf.Max(.1f, e.DashSpeed);
                }
                else if (e.Aiming)
                {   // a shooter's aim line (Enemy.Ranged.cs): the shot leaves the muzzle when the wind-up ends and flies at its own speed
                    float ahead = (p.X - e.MuzzleX) * e.AimDirection - EnemyShot.HalfWidth;
                    t += Mathf.Max(0f, ahead) / Mathf.Max(.1f, e.ShotSpeed);
                }
                else if (e.Hooking)
                {   // a tether's hook (Enemy.Hook.cs): the same, from the crane (in the air it is an EnemyShot, seen above)
                    float ahead = (p.X - e.HookFrom) * e.Facing - EnemyShot.HalfWidth;
                    t += Mathf.Max(0f, ahead) / Mathf.Max(.1f, e.HookSpeed);
                }
                else if (e.Pouncing) t = e.PounceLands;   // a hopper's circle (Enemy.Pounce.cs): it lands when its leap ends
                threats.Add(new Threat { area = area, inSeconds = t });
            }
        }

        bool Evade()
        {
            float x = p.X, depth = p.Depth, soonest = float.MaxValue;
            if (!spinner) spinFleeing = false;
            else if (Covers(spinArea, x, depth, spinFleeing ? SpinFarX : SpinNearX, spinFleeing ? SpinFarDepth : SpinNearDepth))
            {   // a spin drifts after the hero (Enemy.BossStrike): no spot stays safe, so run, and roll through a beat that would catch it
                if (!spinFleeing || Blocked(spinFlee)) { spinFlee = FleeFrom(spinner); spinFleeing = true; }
                p.autoMove = spinFlee;
                if (spinNext <= RollLead && Covers(spinArea, x, depth, .6f, .1f)) Roll(spinFlee);
                return true;
            }
            foreach (var t in threats)
                if (Covers(t.area, x, depth, .1f, .05f)) soonest = Mathf.Min(soonest, t.inSeconds);
            if (soonest == float.MaxValue) return false;
            // head for the quickest safe spot (and keep heading for it while it stays safe: turning back costs the run-up)
            if (!fleeing || Unsafe(refuge.x, refuge.y, Margin, DepthMargin)) fleeing = FindRefuge(x, depth, out refuge);
            p.autoMove = fleeing ? Toward(refuge.x - x, refuge.y - depth) : Vector2.zero;
            if (p.State == PlayerState.Melee) { HopOut(soonest); return true; }   // it cannot walk or roll out of a swing
            if (soonest <= RollLead) Roll(p.autoMove);   // too late to walk out: roll through it, towards the safe spot
            return true;
        }

        /// L alone during a K swing: a back-hop, which the hero takes once the swing has struck (PlayerController.BackHop) and
        /// which is as invulnerable as a roll. Pressed when the hit is about to land, or sooner when it lands clear of every
        /// warning; not within a chord's window of the K.
        void HopOut(float soonest)
        {
            if (Time.time - attackPressed <= ChordGap) return;
            float far = 2f * PlayerController.BackHopSpeed / PlayerController.Gravity * PlayerController.BackHopRun;
            float x = Mathf.Clamp(p.X - p.Facing * far, LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX);
            if (soonest > RollLead && Unsafe(x, p.Depth, .1f, .05f)) return;
            p.autoMove = Vector2.zero;   // with a direction L would be a roll, which a swing refuses
            p.autoBackHopPress = true;
            hopping = true;
            rollPressed = Time.time;
        }

        /// Press roll (counted once the hero rolls, in Tick). The hero refuses it while the first shot of a string still
        /// plays (PlayerController.StartDodge), and right after a shot it would make a J+L chord: it is pressed again on
        /// the next tick then.
        void Roll(Vector2 direction)
        {
            if (rolling || Time.time - rolledAt <= RollRecovery || Time.time - attackPressed <= ChordGap) return;
            if (p.State != PlayerState.Free && p.State != PlayerState.Attack && p.State != PlayerState.Reload) return;
            p.autoMove = direction.sqrMagnitude > .04f ? direction.normalized : new Vector2(-p.Facing, 0f);
            p.autoDodgePress = true;
            rollPressed = Time.time;
        }

        /// Away from a spinning boss (Enemy.BossStrike: it drifts 3.4 along the floor and 1.6 across it, its band reaching
        /// only .6 across): straight across the floor first, away from the boss's line or to the side with more room,
        /// where the hero (2.6) outpaces it from the start; at the floor's edge along it, away from the boss while there
        /// is room and past it when cornered (rolling through its beat), where a running hero (5.8) outpaces it.
        Vector2 FleeFrom(Enemy e)
        {
            float up = DepthBody.MaxDepth - p.Depth, down = p.Depth - DepthBody.MinDepth, dd = p.Depth - e.Depth;
            float across = Mathf.Abs(dd) > .2f ? Mathf.Sign(dd) : up >= down ? 1f : -1f;
            if ((across > 0f ? up : down) >= .5f) return new Vector2(0f, across);
            float right = LevelDirector.PlayerMaxX - p.X, left = p.X - LevelDirector.PlayerMinX, dx = p.X - e.X;
            float along = Mathf.Abs(dx) > .3f ? Mathf.Sign(dx) : right >= left ? 1f : -1f;
            if ((along > 0f ? right : left) < 3f) along = -along;
            return new Vector2(along, 0f);
        }

        /// The run would go into the floor's edge.
        bool Blocked(Vector2 v) =>
            (v.y > .1f && DepthBody.MaxDepth - p.Depth < .3f) || (v.y < -.1f && p.Depth - DepthBody.MinDepth < .3f) ||
            (v.x > .1f && LevelDirector.PlayerMaxX - p.X < 1f) || (v.x < -.1f && p.X - LevelDirector.PlayerMinX < 1f);

        /// The spot outside every warned area the hero reaches soonest (walking speed; x and depth move at once).
        bool FindRefuge(float x, float depth, out Vector2 spot)
        {
            spot = default;
            float best = float.MaxValue;
            for (float ox = -8f; ox <= 8.01f; ox += .5f)
            {
                float tx = x + ox;
                if (tx < LevelDirector.PlayerMinX + .3f || tx > LevelDirector.PlayerMaxX - .3f) continue;
                for (float td = DepthBody.MinDepth + .1f; td <= DepthBody.MaxDepth - .1f; td += .25f)
                {
                    float time = new Vector2(ox / p.Def.walkSpeed, (td - depth) / p.Def.depthSpeed).magnitude;
                    if (time >= best || Unsafe(tx, td, Margin, DepthMargin)) continue;
                    best = time;
                    spot = new Vector2(tx, td);
                }
            }
            return best < float.MaxValue;
        }

        /// The move, or the part of it that does not walk onto warned ground within a third of a second.
        Vector2 Safe(Vector2 move)
        {
            if (move.sqrMagnitude < .0001f) return move;
            const float Ahead = .35f;
            float x = p.X, d = p.Depth, ax = move.x * p.Def.walkSpeed * Ahead, ad = move.y * p.Def.depthSpeed * Ahead;
            if (!Unsafe(x + ax, d + ad, .1f, .05f)) return move;
            if (Mathf.Abs(move.x) > .01f && !Unsafe(x + ax, d, .1f, .05f)) return new Vector2(move.x, 0f);
            if (Mathf.Abs(move.y) > .01f && !Unsafe(x, d + ad, .1f, .05f)) return new Vector2(0f, move.y);
            return Vector2.zero;
        }

        /// Nothing is about to go off around the hero.
        bool Calm()
        {
            foreach (var t in threats)
                if (t.inSeconds < 1.2f && Covers(t.area, p.X, p.Depth, 1.5f, .6f)) return false;
            return true;
        }

        bool Unsafe(float x, float depth, float mx, float md)
        {
            foreach (var t in threats)
                if (Covers(t.area, x, depth, mx, md)) return true;
            return false;
        }

        /// AttackFootprint.Contains with the area grown by a margin.
        static bool Covers(in AttackFootprint a, float x, float depth, float mx, float md)
        {
            float dx = Mathf.Abs(x - a.X), dd = Mathf.Abs(depth - a.Depth), hw = a.HalfWidthAt(depth) + mx, hd = a.HalfDepth + md;
            if (dx > hw || dd > hd) return false;
            if (!a.Elliptical) return true;
            float u = dx / hw, v = dd / hd;
            return u * u + v * v <= 1f;
        }

        /// Input that gets there soonest (x and depth speeds differ, the stick is clamped to length 1), easing off at the end.
        Vector2 Toward(float dx, float dd)
        {
            var v = new Vector2(Mathf.Abs(dx) > .1f ? dx / p.Def.walkSpeed : 0f, Mathf.Abs(dd) > .06f ? dd / p.Def.depthSpeed : 0f);
            float time = v.magnitude;
            return time < .0001f ? Vector2.zero : v / time * Mathf.Clamp01(time * 6f);
        }
    }
}
