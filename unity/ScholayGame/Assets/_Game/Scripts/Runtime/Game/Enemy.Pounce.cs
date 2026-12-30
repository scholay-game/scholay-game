using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class Enemy
    {
        // 扑击 (主创 2026-12-08: 「小怪加招 可以」; 怪物加难方案第 9 条: 二周目起，前两章小怪各加一招). From the second
        // playthrough on (ExtraMovesFrom) 外骨骼跳跃者 crouches on its springs with a circle marked on the floor where the hero
        // stands, then leaps and lands on it, knocking down whoever is inside. The circle does not follow: walk out of it
        // or roll as it comes down; a precise catch (精准接招) takes the landing. Hit in the air, it drops out of its leap
        // (TakeHit). The circle is the boss leap's floor warning; co-op guests see it (the enemy's own warning), the leap
        // (its body in the air) and the dust (shared effects).
        internal sealed class PounceSpec
        {
            public float windup = .55f, flight = .45f, apex = 1.6f, recover = .7f;
            public float radius = 1f, depthHalf = .45f;           // the circle it lands on (fixed in the world, as a leap's)
            public float minDx = 2.5f, maxDx = 5.5f, maxDd = 1.5f;   // how far the hero may be along the floor and across it
        }

        /// Who pounces (by campaign enemy id); BossAutopilot.ExtraMoves.cs checks each one.
        internal static readonly Dictionary<string, PounceSpec> Pounces = new Dictionary<string, PounceSpec>
        {
            // 第 1 章小怪外骨骼跳跃者：膝侧的大弹簧，起跳前腿后的支架压向地面
            ["hopper"] = new PounceSpec(),
        };

        /// Seconds between one enemy's pounces (tuning key enemy.pounceCooldown; each wait is ±25 %). 0: nobody pounces.
        public static float PounceCooldown = 5f;

        PounceSpec pounce;
        bool pouncing;
        float pounceCd, pounceFromX, pounceFromD, pounceToX, pounceToD;

        /// Crouching for a pounce or in its leap (the test bot times its dodge from this and PounceLands).
        internal bool Pouncing => pouncing && (State == EnemyState.Windup || State == EnemyState.Strike);
        /// Seconds until it lands.
        internal float PounceLands => !Pouncing ? 0f : State == EnemyState.Windup ? Mathf.Max(0f, timer) + pounce.flight : Mathf.Max(0f, timer);
        internal bool CanPounce => pounce != null;
        /// Its wind-up and leap fill the circle (the Windup case draws it).
        float PounceFill => Mathf.Clamp01((windupTotal - timer) / (windupTotal + pounce.flight));

        void InitPounce()
        {
            pounce = ExtraMoves && clipPrefix != null && Pounces.TryGetValue(clipPrefix, out var s) ? s : null;
            pounceCd = NextPounceWait() * Random.Range(.35f, .7f);   // the first one comes a little sooner
        }

        static float NextPounceWait() => PounceCooldown * Random.Range(.75f, 1.25f);

        /// Chase, once a melee swing is out of the question: true when it crouches for a pounce this frame.
        bool TryPounce(float dx, float dd)
        {
            if (pounce == null || PounceCooldown <= 0f || pounceCd > 0f) return false;
            float adx = Mathf.Abs(dx);
            if (adx < pounce.minDx || adx > pounce.maxDx || Mathf.Abs(dd) > pounce.maxDd) return false;
            if (!SlotFree()) { pounceCd = Random.Range(.3f, .6f); return false; }
            StartPounce();
            return true;
        }

        internal void StartPounce()
        {
            if (pounce == null || !target) return;
            pouncing = true;
            pounceCd = NextPounceWait();
            pounceFromX = body.x; pounceFromD = body.depth;
            pounceToX = Mathf.Clamp(target.X, minX, maxX);
            pounceToD = Mathf.Clamp(target.Depth, DepthBody.MinDepth, DepthBody.MaxDepth);
            if (Mathf.Abs(pounceToX - body.x) > .05f) facing = Mathf.Sign(pounceToX - body.x);
            State = EnemyState.Windup; timer = windupTotal = GearWarn(pounce.windup, "扑击", isElite);
            hitHeroes.Clear(); hitSummons.Clear(); vx = 0f;
            ShowTele(new AttackFootprint(pounceToX, pounceToD, pounce.radius, pounce.depthHalf, SpriteFactory.Kind.ThreatEllipse), TeleRed);
            BeginWindup(GameAudio.Cue.WindupPounce, true);
        }

        /// The crouch is over: off its springs.
        void PounceTakeoff()
        {
            timer = pounce.flight;
            FxClip.Play("hop-dust", body.GroundPoint, body.SortingOrder - 1, width: 1.4f, share: true);
            GameAudio.Action(GameAudio.Cue.BackHop, body.x, .8f);
        }

        /// One frame of the leap (before the Strike case counts its timer down): through the air to the circle, landing
        /// on it as the timer runs out.
        void PounceStrike(float dt)
        {
            float left = Mathf.Max(0f, timer - dt), t = 1f - left / pounce.flight;
            body.x = Mathf.Lerp(pounceFromX, pounceToX, t);
            body.depth = Mathf.Lerp(pounceFromD, pounceToD, t);
            body.height = 4f * pounce.apex * t * (1f - t);
            markedArea.Draw(tele, warningColor, (windupTotal + t * pounce.flight) / (windupTotal + pounce.flight));
            if (left > 0f) return;
            body.height = 0f;
            HitMarkedArea(attackDamage, true);
            FxClip.Play("land-dust", body.GroundPoint, body.SortingOrder + 1, width: 2.2f, share: true);
            GameAudio.Action(GameAudio.Cue.GroundSlam, body.x, 1.2f);
            GameFeel.Shake(.12f, .1f);
        }

        void EndPounce() => pouncing = false;
    }
}
