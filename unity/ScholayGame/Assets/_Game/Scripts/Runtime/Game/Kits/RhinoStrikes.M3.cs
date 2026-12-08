using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // 0.2.0 M3 moves of two of Rhino's General slots (planning/技能编码映射.md):
    //   闪身打铁 (J+L 居合, rhino.ustadi.rapid.core): a backhand swing of the bat knocks a small spray of iron sparks
    //            forward (RhinoIronSparks) while she hops back a small step (IaiHop). The sparks do all the damage.
    //   犀角顶   (长按 K 接招, rhino.tajriba.technique.core): head down, horn first. Let go untouched, she charges a
    //            short way, knocking aside whoever is in the way, and the first one the horn meets is flicked up.
    //            硬扛 charges farther and harder through super armour. 精准 flicks the attacker away first, then charges
    //            on through and sends whoever the charge meets flying.
    public sealed partial class RhinoStrikes
    {
        const string SparkIaiClip = "rhino-schoolbag-bat-iai", HornClip = "rhino-schoolbag-horn-flip";
        // game-assets/rhino-schoolbag-bat-iai.json m3.step_back: the step back and the hop, both by frame
        static readonly Vector2Int IaiStepFrames = new(2, 7), IaiHopFrames = new(4, 6);
        internal const float HornDash = 2.2f, HornTankedDash = 3.2f, HornPreciseDash = 2.6f;
        const int SparkDamage = 24, HornFlickDamage = 30, HornRamDamage = 22;
        IaiHop iaiHop;
        CatchResult caught;
        float dashFrom, dashTo, dashLength, dashDone;
        bool released;
        readonly HashSet<Enemy> gored = new();

        /// The catch outcome of the last 犀角顶, for tests.
        internal CatchResult LastHorn { get; private set; }

        void StartM3(CatchResult catchResult)
        {
            caught = catchResult;
            released = false;
            iaiHop = null;
            gored.Clear();
            dashDone = 0f;
            duration = clip.FrameStart(clip.FrameCount);
            if (move == Move.SparkIai)
            {
                iaiHop = new IaiHop(player, clip, IaiStepFrames, IaiHopFrames);
                GameAudio.Action(GameAudio.Cue.SwingHeavy, player.X, 1.2f);
                return;
            }
            LastHorn = caught;
            // 精准 flicks first (frame 4) and charges after it; the others charge into the flick (frames 1-4)
            bool precise = caught == CatchResult.Precise;
            dashFrom = clip.FrameStart(precise ? 4 : 1);
            dashTo = clip.FrameStart(precise ? 8 : 5);
            dashLength = precise ? HornPreciseDash : caught == CatchResult.Tanked ? HornTankedDash : HornDash;
            if (caught != CatchResult.Plain) player.Stats.AddFlags(ActorFlag.SuperArmor, this);
            if (caught == CatchResult.Precise) player.Say("精准接招 · 犀角挑开");
            else if (caught == CatchResult.Tanked) player.Say("攒劲 · 犀角顶");
            GameAudio.Action(GameAudio.Cue.SwingHeavy, player.X, .82f);
        }

        void TickM3()
        {
            player.ShowRhinoPose(clip, clip.FrameAt(elapsed));
            if (move == Move.SparkIai) TickSparkIai();
            else TickHorn();
            if (elapsed >= duration) Finish(true);
        }

        void TickSparkIai()
        {
            iaiHop.Tick(elapsed);
            if (released || elapsed < clip.FrameStart(clip.projectileReleaseFrame >= 0 ? clip.projectileReleaseFrame : 4)) return;
            released = true;
            var bat = player.Body.GroundPoint + new Vector3(player.Facing * .78f, player.Body.height + .82f);
            RhinoIronSparks.Spray(player, bat, Mathf.RoundToInt(SparkDamage * strikePower), HitType.Light, 1.4f);
            GameAudio.Action(GameAudio.Cue.Shot, player.X, 1.1f);
        }

        void TickHorn()
        {
            float facing = player.Facing;
            float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(dashFrom, dashTo, elapsed));
            Shift(Vector2.right * facing, dashLength * u - dashDone);
            dashDone = dashLength * u;
            bool charging = elapsed >= dashFrom && elapsed <= dashTo + .03f;
            bool flick = !released && elapsed >= clip.FrameStart(clip.impactFrame >= 0 ? clip.impactFrame : 4);
            if (flick)
            {
                released = true;
                FxClip.Play("melee-horn", player.Body.GroundPoint + new Vector3(facing * .95f, .9f), player.Body.SortingOrder + 10,
                    width: 1.5f, flip: facing < 0f, share: true);
            }
            if (!charging && !flick) return;
            float power = strikePower;
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || !enemy.Alive || gored.Contains(enemy) || enemy.Height > 1.8f) continue;
                float dx = Mathf.Max(0f, Mathf.Abs(enemy.X - (player.X + facing * .8f)) - enemy.halfWidth) / .8f;
                float dy = (enemy.Depth - player.Depth) / .58f;
                if (dx * dx + dy * dy > 1f) continue;
                // the first one the horn meets is flicked up; the rest are rammed aside (精准: sent flying)
                bool first = gored.Count == 0;
                if (!first && !charging) continue;
                gored.Add(enemy);
                var type = first ? HitType.Launch : HitType.Heavy;
                float knock = first ? 2.2f : caught == CatchResult.Precise ? 11f : caught == CatchResult.Tanked ? 8f : 5f;
                int raw = first ? HornFlickDamage : HornRamDamage;
                var packet = new DamagePacket {
                    attacker = player, owner = player, source = DamageSource.Skill,
                    min = Mathf.RoundToInt(raw * power), max = Mathf.RoundToInt((raw + 4) * power), procCoef = .5f,
                    reaction = new HitInfo { type = type, dirX = facing, knock = knock, point = enemy.Center,
                        meleeStyle = MeleeStyle.Horn, meleeFinisher = first || caught != CatchResult.Plain, shake = first ? .12f : .07f }
                };
                DamageSystem.Deal(packet, enemy);
            }
            if (charging && Mathf.Repeat(elapsed, .09f) < Time.deltaTime)
                FxClip.Play("dash-dust", player.Body.GroundPoint - Vector3.right * facing * .4f, player.Body.SortingOrder - 1,
                    width: .9f, flip: facing > 0f, share: true);
        }

        void EndM3(bool restoreFloor)
        {
            if (iaiHop != null && restoreFloor) iaiHop.Land();
            iaiHop = null;
        }
    }
}
