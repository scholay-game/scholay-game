using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // 塔吉巴 Ta's middle moves (主创 12-21「Ta Tb 就按这版」): one cast is one heavy move, a clear wind-up, a heavy hit, done.
    //   犀牛翻滚 (rhino.tajriba.technique.a): curls up for 0.4 s, then rolls about 6 units straight ahead with super armour,
    //            hitting everyone it rolls over once, bounces up at the end and slams the floor. No self-stun any more.
    //            Its cooldown starts when the slam is over (RhinoKit: skill.Lasting(Rolling)).
    //   犀牛乱撞 (rhino.tajriba.technique.b, 主创 12-21 rework): the cast enters a stance (ComboStance, like Tb's); each K
    //            tap is one long dash-strike of RushReach, along the held direction read at that tap (left / right turns him,
    //            up / down runs a diagonal through depth, nothing runs along the facing). No homing. Every enemy on the path
    //            takes the hit once a segment (it pierces); the third segment launches. Super armour while dashing. RushIdle
    //            without a tap between segments ends the stance, and the cooldown starts then.
    // Numbers are at skill level 1, times the move's level power (strikePower). Hits run where the hero is simulated (the
    // host in co-op), like the other strikes; the roll's trail is a LanVisual (RhinoEelFx.StartRoll).
    public sealed partial class RhinoStrikes
    {
        internal const float RollCurl = .4f, RollReach = 6f, RollSpeed = 13f, RollBounce = .38f, RollBounceHeight = .95f,
            RollRecover = .26f, RollSlamRadius = 1.9f, RollSlamDepth = .95f;
        internal const int RollDamage = 140, RollSlamDamage = 160;
        internal const int Rams = 3;
        /// Damage per segment at skill level 1: the middle standard (about 3 s of normal attacks, absolute), the last heavier.
        internal static readonly int[] RamDamage = { 90, 90, 120 };
        /// The dash: a short crouch, RamDash seconds over RushReach, a sharp stop held RushHold; contact pauses RushBite.
        internal const float RushReach = 5.5f, RushCrouch = .05f, RamDash = .15f, RushHold = .14f, RushBite = .05f,
            RushHalfDepth = .55f, RushIdle = 1.2f;
        static readonly int[] CurlFrames = { 0, 0, 1 }, TumbleFrames = { 1, 2, 3, 4, 5, 6 };

        float rollTravelled, bounceAt = -1f, slamAt = -1f;
        readonly HashSet<Enemy> rolledOver = new();
        int ram;
        Vector2 ramHeading;
        float ramMoved, ramBite;
        bool ramAimed;

        /// For tests: how many rams of 犀牛乱撞 have gone off, and whether the roll's slam landed.
        internal int RamsDone { get; private set; }
        internal bool RollSlammed => slamAt >= 0f;

        void StartTa()
        {
            rollTravelled = 0f; bounceAt = slamAt = -1f;
            rolledOver.Clear();
            ram = xiliuRound; ramAimed = false; ramMoved = ramBite = 0f;
            if (ram == 0) RamsDone = 0;
            if (move == Move.Rush)
            {
                player.Stats.AddFlags(ActorFlag.SuperArmor, this);
                // 主创 12-22: three different moves, a head-down ram, a flying shoulder slam, a horn uppercut
                var art = SegmentMotions.ArtClip(player, RushSkill, ram);
                if (art) clip = art;
                ramStruck = false;
            }
            if (move == Move.Roll)
            {
                player.Stats.AddFlags(ActorFlag.SuperArmor, this);
                GameAudio.Action(GameAudio.Cue.SwingHeavy, player.X, .7f);
            }
        }

        // ---- 犀牛翻滚

        void TickRoll(float dt)
        {
            float f = player.Facing;
            if (elapsed < RollCurl)
            {   // the curl: tucks in, then tips forward
                Pose(CurlFrames[Mathf.Min(CurlFrames.Length - 1, (int)(elapsed / RollCurl * CurlFrames.Length))]);
                return;
            }
            if (bounceAt < 0f)
            {
                if (rollTravelled == 0f) SkillMoments.Release(player, "rhino.tajriba.technique.a");   // 出手时刻 (美术的特效接口)
                if (!rollWake) rollWake = RhinoEelFx.StartRoll(player);
                float step = Mathf.Min(RollSpeed * dt, RollReach - rollTravelled), before = player.X;
                Shift(Vector2.right * f, step);
                float moved = Mathf.Abs(player.X - before);
                rollTravelled = moved < step * .5f ? RollReach : rollTravelled + step;   // a wall ends the roll early
                RollOver(before);
                rollWake.FollowRoll(player, Vector2.right * f, elapsed - RollCurl);
                Pose(TumbleFrames[(int)((elapsed - RollCurl) * 20f) % TumbleFrames.Length]);
                if (rollTravelled >= RollReach)
                {
                    StopRollWake();
                    bounceAt = elapsed;
                    GameAudio.Action(GameAudio.Cue.SwingHeavy, player.X, .9f);
                }
                return;
            }
            float b = elapsed - bounceAt;
            if (b < RollBounce)
            {   // bounces up, still tumbling, and drifts on a little
                float u = b / RollBounce;
                player.Body.height = RollBounceHeight * 4f * u * (1f - u);
                Shift(Vector2.right * f, 1.4f * dt);
                Pose(TumbleFrames[(int)(b * 20f) % TumbleFrames.Length]);
                return;
            }
            if (slamAt < 0f)
            {
                player.Body.height = 0f;
                slamAt = elapsed;
                float x = player.X + f * .35f;
                MartialHit(player, x, player.Depth, RollSlamRadius, RollSlamDepth, 0f, 2.2f, RollSlamDamage, HitType.Down, 6f, 0f, true, strikePower, xiliuId);
                Stamp(x, player.Depth, RollSlamRadius);
                FxClip.Play("ground-slam", Floor.Point(x, player.Depth), Floor.Order(player.Depth) + 3, width: 2.6f,
                    squash: DepthBody.DepthToScreen, share: true);
                GameAudio.Action(GameAudio.Cue.GroundSlam, player.X, .85f);
                GameFeel.Shake(.14f, .16f);
            }
            Pose(elapsed - slamAt < RollRecover * .5f ? 7 : 8);   // lands on his feet, then stands
            if (elapsed - slamAt >= RollRecover) Finish(true);
        }

        /// Everyone the ball rolls over (from `fromX` to where he is now) takes one heavy hit, pushed on ahead of it.
        void RollOver(float fromX)
        {
            float f = player.Facing, front = player.X + f * .55f, back = fromX - f * .3f;
            float lo = Mathf.Min(front, back), hi = Mathf.Max(front, back);
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || !enemy.Alive || rolledOver.Contains(enemy) || enemy.Height > 1.5f) continue;
                if (enemy.X + enemy.halfWidth < lo || enemy.X - enemy.halfWidth > hi || Mathf.Abs(enemy.Depth - player.Depth) > .55f) continue;
                rolledOver.Add(enemy);
                DamageSystem.Deal(new DamagePacket
                {
                    attacker = player, owner = player, source = DamageSource.Skill, move = xiliuId, procCoef = .5f,
                    min = Mathf.RoundToInt(RollDamage * strikePower), max = Mathf.RoundToInt((RollDamage + 6) * strikePower),
                    reaction = new HitInfo { type = HitType.Heavy, dirX = f, knock = 3.2f, point = enemy.Center,
                        meleeStyle = MeleeStyle.Horn, meleeFinisher = true, shake = .1f }
                }, enemy);
                RhinoEelFx.Hit(enemy.Center, f, player.Body.SortingOrder + 10);
                GameAudio.Action(GameAudio.Cue.SwingHoof, player.X, .8f);
            }
        }

        // ---- 犀牛乱撞

        /// One segment: crouch, aim by the held direction, dash RushReach hitting everyone on the way once, stop sharp.
        void TickRush(float dt, Vector2 held)
        {
            if (!ramAimed)
            {   // the direction held at the tap: left / right may turn him round, up / down runs a diagonal
                ramAimed = true;
                if (Mathf.Abs(held.x) > .3f) player.Face(held.x);
                float f = player.Facing >= 0f ? 1f : -1f;
                ramHeading = Mathf.Abs(held.y) > .3f ? new Vector2(f * .8f, Mathf.Sign(held.y) * .6f) : new Vector2(f, 0f);
                if (ram == 0) SkillMoments.Release(player, RushSkill);   // 出手时刻 (美术的特效接口)
                if (!RushTrail(f))
                    FxClip.Play("dash-dust", player.Body.GroundPoint - Vector3.right * f * .5f, player.Body.SortingOrder - 1,
                        width: 1.1f, flip: f > 0f, share: true);
                GameAudio.Action(GameAudio.Cue.SwingHeavy, player.X, 1f + .08f * ram);
            }
            if (ramBite > 0f) { ramBite -= dt; elapsed -= dt; ShowRush(); return; }   // the bite: he stops dead for a beat
            float t = elapsed - RushCrouch;
            if (t > 0f && ramMoved < RushReach)
            {
                float want = Mathf.Min(RushReach, RushReach * Mathf.Clamp01(t / RamDash)) - ramMoved;
                if (want > 0f)
                {
                    float x0 = player.X, d0 = player.Depth;
                    Shift(ramHeading, want);
                    ramMoved += want;
                    if (Mathf.Abs(player.X - x0) + Mathf.Abs(player.Depth - d0) < want * .2f) ramMoved = RushReach;   // a wall
                    if (RushOver(x0, d0)) ramBite = RushBite;
                }
                if (ramMoved >= RushReach)
                {
                    RamsDone++;
                    GameFeel.Shake(ram == Rams - 1 ? .12f : .06f, ram == Rams - 1 ? .14f : .07f);
                }
            }
            ShowRush();
            if (t >= RamDash + RushHold) Finish(true);
        }

        /// Everyone between where he was (x0, d0) and where he is now takes this segment's hit once; true: someone did.
        bool RushOver(float x0, float d0)
        {
            bool last = ram == Rams - 1, any = false;
            var a = new Vector2(x0, d0 / .68f);
            var b = new Vector2(player.X, player.Depth / .68f) + ramHeading * .55f;
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || !enemy.Alive || rolledOver.Contains(enemy) || enemy.Height > 1.8f) continue;
                var e = new Vector2(enemy.X, enemy.Depth / .68f);
                var ab = b - a;
                float u = ab.sqrMagnitude > .0001f ? Mathf.Clamp01(Vector2.Dot(e - a, ab) / ab.sqrMagnitude) : 0f;
                var off = e - (a + ab * u);
                if (Mathf.Abs(off.x) > enemy.halfWidth + .45f || Mathf.Abs(off.y) * .68f > RushHalfDepth) continue;
                rolledOver.Add(enemy);
                any = true;
                int dmg = RamDamage[Mathf.Clamp(ram, 0, Rams - 1)];
                DamageSystem.Deal(new DamagePacket
                {
                    attacker = player, owner = player, source = DamageSource.Skill, move = xiliuId, procCoef = .5f,
                    min = Mathf.RoundToInt(dmg * strikePower), max = Mathf.RoundToInt((dmg + 5) * strikePower),
                    reaction = new HitInfo { type = last ? HitType.Launch : HitType.Heavy, dirX = player.Facing, knock = last ? 4.5f : 1.2f,
                        point = enemy.Center, meleeStyle = MeleeStyle.Horn, meleeFinisher = last, shake = last ? .1f : .05f }
                }, enemy);
                if (!ramStruck) RushStrike(last);   // the shock where the horn or shoulder meets the first one
                else RhinoEelFx.Hit(enemy.Center, player.Facing, player.Body.SortingOrder + 10, grow: last ? 1.4f : 1f);
                GameAudio.Action(GameAudio.Cue.SwingHoof, player.X, last ? .8f : 1f);
            }
            return any;
        }

        const string RushSkill = "rhino.tajriba.technique.b";
        bool ramStruck;

        // The light of 犀牛乱撞 is pinned to his body (主创 12-22: 特效没有找对锚点). Each offset is where the art's own
        // anchor sits from the effect's pivot, in widths (measured on the FxLib sheets): the streak's narrow end, the
        // middle of the shock, the foot of the pillar's own column.
        static readonly Vector2 TrailTip = new(.397f, -.253f), StrikeMiddle = new(-.12f, -.11f), PillarFoot = new(.22f, -.33f);
        const float TrailFlat = .42f, TrailUnder = .10f;   // the streak lies on the floor: how flat, and how far it reaches below its tip
        const int TrailOrder = -20;   // on the floor, under every shadow and everyone's feet

        /// Where the effect's pivot goes so its anchor (local, in widths, drawn facing right) lands on target.
        static Vector3 Pinned(Vector3 target, Vector2 local, float width, float f, float angle, float flat = 1f) =>
            target - Quaternion.Euler(0f, 0f, angle) * new Vector3(local.x * width * f, local.y * width * flat, 0f);

        /// The streak along the floor behind him, riding with his body: its narrow end at his hind hooves, turned along
        /// the dash (a diagonal tilts it), mirrored when he dashes left. False when the clip is missing.
        bool RushTrail(float f)
        {
            bool last = ram == Rams - 1;
            float width = last ? 3.4f : 2.9f;
            var ground = player.Body.GroundPoint;
            var screen = (Vector2)(Floor.Point(player.X + ramHeading.x, player.Depth + ramHeading.y) - Floor.Point(player.X, player.Depth));
            if (screen.sqrMagnitude < 1e-6f) screen = new Vector2(f, 0f);
            float angle = Mathf.Atan2(screen.y, screen.x) * Mathf.Rad2Deg - (f < 0f ? 180f : 0f);
            var dir = (Vector3)screen.normalized;
            var tip = ground - dir * .35f + Vector3.up * (TrailUnder * TrailFlat * width);   // its lower edge on the floor
            return FxClip.Play("rhino-ram-trail", Pinned(tip, TrailTip, width, f, angle, TrailFlat), TrailOrder,
                width: width, angle: angle, flip: f < 0f, seconds: RushCrouch + RamDash + RushHold, fade: .12f,
                follow: player.transform, light: last ? .5f : .35f, squash: TrailFlat, share: true);
        }

        /// The point the move strikes with, where its art puts the horn tip (the ram, the uppercut) or the shoulder (the
        /// slam) on its impact frame, from where he is now; his front at chest height when the art has none.
        Vector3 RushContact()
        {
            if (clip && clip.HasBakedWeapon && player.View)
                return player.View.transform.TransformPoint(clip.bakedMuzzle[Mathf.Clamp(clip.impactFrame, 0, clip.FrameCount - 1)]);
            return player.Body.GroundPoint + new Vector3(player.Facing * .9f, .7f, 0f);
        }

        /// The first contact of a dash: the shock and flash at the horn or shoulder; on the third, the pillar shoots up from
        /// the floor under the horn tip that lifts them.
        void RushStrike(bool last)
        {
            ramStruck = true;
            float f = player.Facing >= 0f ? 1f : -1f, width = last ? 1.5f : 2.1f;   // small on the third: the pillar is its light
            var at = RushContact();
            FxClip.Play("rhino-ram-hit", Pinned(at, StrikeMiddle, width, f, 0f), player.Body.SortingOrder + 10,
                width: width, flip: f < 0f, light: last ? .4f : .6f, share: true);
            if (!last) return;
            var foot = new Vector3(at.x, player.Body.GroundPoint.y, at.z);
            FxClip.Play("rhino-ram-launch", Pinned(foot, PillarFoot, 3.2f, f, 0f), player.Body.SortingOrder + 11,
                width: 3.2f, flip: f < 0f, light: .9f, share: true);
        }

        void ShowRush()
        {
            if (!clip) return;
            float t = Mathf.Clamp01((elapsed) / (RushCrouch + RamDash + RushHold));
            player.ShowRhinoPose(clip, Mathf.Clamp((int)(t * clip.FrameCount), 0, clip.FrameCount - 1));
        }

        void Pose(int frame)
        {
            if (clip) player.ShowRhinoPose(clip, Mathf.Clamp(frame, 0, clip.FrameCount - 1));
        }
    }
}
