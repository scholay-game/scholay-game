using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class Enemy
    {
        // 突进 (主创 2026-12-08: 「四种新出招，按你说的来」; 怪物加难方案「四种新出招」). A few grunts and elites stop and
        // wind up with their run marked on the floor (the boss charge's arrow band, FloorDecals), then charge down their own
        // depth line and knock over the hero they run into. A wall ends the run early; afterwards they stand a while, open
        // to a counter. A precise catch (精准接招) throws the charger back, stunned for DashCaughtStun seconds. Dodge by
        // stepping off its line or rolling through. The run is the boss charge's (WarnForward / StrikeForward): co-op
        // guests see the warning, the run and the dust.
        internal sealed class DashSpec
        {
            public float windup, distance, speed, recover;
        }

        /// Who charges (by campaign enemy id) and how; BossAutopilot.Dash.cs checks each one.
        internal static readonly Dictionary<string, DashSpec> Dashes = new Dictionary<string, DashSpec>
        {
            // 第 3 章精英合群鳍阵：头一回见到突进，蓄力长一点
            ["finpack"] = new DashSpec { windup = .7f, distance = 6.5f, speed = 11f, recover = .8f },
            // 第 4 章小怪奔袭机甲：突进的主力
            ["rusher"] = new DashSpec { windup = .6f, distance = 6.5f, speed = 11f, recover = .8f },
            // 第 5 章精英封控机甲：推着挡板冲，短一点、慢一点
            ["lockdown"] = new DashSpec { windup = .7f, distance = 4.5f, speed = 8f, recover = .9f },
            // 主创 12-21 整局难度 D：只会挥击的小怪各加一招（复用招块）。第 1 章持盾机甲：顶着盾短冲
            ["shieldmech"] = new DashSpec { windup = .7f, distance = 4f, speed = 8f, recover = .9f },
            // 第 6 章牧羊人：冲刺
            ["shepherd"] = new DashSpec { windup = .6f, distance = 5.5f, speed = 10f, recover = .8f },
        };

        /// Seconds between one enemy's charges (tuning key enemy.dashCooldown; each wait is ±25 %). 0: nobody charges.
        public static float DashCooldown = 4f;
        internal const float DashCaughtStun = 1f;
        // a charge starts with the hero at least DashMinDx away along its line; within DashLineUp of the line it first
        // walks onto it (keeping its distance), and goes once it is within DashOnLine
        const float DashMinDx = 2.2f, DashLineUp = 1.2f, DashOnLine = .3f;

        DashSpec dash;
        bool dashing, dashCaught;
        float dashCd;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void DashSoon() => dashCd = 0f;
#endif

        /// Winding up or running a charge (the test bot times its dodge from this, DashSpeed and DashReach).
        internal bool Dashing => dashing && (State == EnemyState.Windup || State == EnemyState.Strike);
        internal float DashSpeed => travelSpeed;
        internal float DashReach => reach;
        internal bool CanDash => dash != null;

        void InitDash()
        {
            dash = !isBoss && clipPrefix != null && Dashes.TryGetValue(clipPrefix, out var d) ? d : null;
            dashCd = NextDashWait() * Random.Range(.35f, .7f);   // the first one comes a little sooner
        }

        static float NextDashWait() => DashCooldown * Random.Range(.75f, 1.25f);

        /// Chase, once a melee swing is out of the question: true when the charge took over this frame (it winds up, or
        /// it walks onto the hero's depth line first).
        bool TryDash(float dt, float dx, float dd)
        {
            if (dash == null || DashCooldown <= 0f || dashCd > 0f) return false;
            float adx = Mathf.Abs(dx), add = Mathf.Abs(dd);
            if (adx < DashMinDx || adx > dash.distance - .5f || add > DashLineUp) return false;
            if (add > DashOnLine) { WalkToTarget(0f, Stats.Get(Stat.MoveSpeed), dt, true); return true; }
            if (!SlotFree()) { dashCd = Random.Range(.3f, .6f); return false; }
            StartDash();
            return true;
        }

        internal void StartDash()
        {
            if (dash == null) return;
            dashing = true; dashCaught = false;
            dashCd = NextDashWait();
            State = EnemyState.Windup; timer = windupTotal = GearWarn(dash.windup, "突进", isElite);
            hitHeroes.Clear(); hitSummons.Clear(); vx = 0f;
            WarnForward(dash.distance, dash.distance / dash.speed, .9f * visualScale, .42f, TeleRed);
            BeginWindup(GameAudio.Cue.WindupDash, true);
        }

        /// One frame of the run: the front hits what it reaches; a precise catch ends it, a wall stops it.
        void DashStrike(float dt)
        {
            StrikeForward(Mathf.Min(timer, dt), attackDamage, true);
            if (dashCaught)
            {   // thrown back the way it came, seeing stars
                dashCaught = false;
                Stun(DashCaughtStun, -facing * 5f, true);
                GameFeel.Shake(0.15f, 0.12f);
                FxClip.Play("stun-stars", body.GroundPoint + Vector3.up * bodyHeight * 1.2f, body.SortingOrder + 6, width: 1f,
                    loop: true, duration: DashCaughtStun, fade: .2f, follow: transform, share: true);
                return;
            }
            markedArea = ForwardArea(body.x, travelEnd);   // what is still ahead of it (the test bot reads this)
            if ((dustClock -= dt) <= 0f)
            {
                dustClock = .14f;
                FxClip.Play("dash-dust", body.GroundPoint + new Vector3(-facing * .5f, 0f, 0), body.SortingOrder - 1,
                    width: 1.3f, flip: facing > 0f, share: true);
            }
            if (Mathf.Approximately(body.x, travelEnd) && (body.x <= minX || body.x >= maxX)) { timer = 0f; GameFeel.Shake(.12f, .1f); GameAudio.Action(GameAudio.Cue.WallCrash, body.x); }
        }
    }
}
