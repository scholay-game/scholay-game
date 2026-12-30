using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class Enemy
    {
        // 吐酸 (主创 2026-12-08: 「小怪加招 可以」; 怪物加难方案第 9 条: 二周目起，前两章小怪各加一招). From the second
        // playthrough on (ExtraMovesFrom) 显色巡检球 stops a few strides off, rocks back with a circle marked on the floor
        // where the hero stands, and spits a glob of its liquid in an arc onto it: whoever is still inside when it splashes
        // is hit. The circle does not follow: walk out of it or roll as it lands. Hitting the ball before it spits takes the
        // circle away; once the glob is in the air it comes down whatever happens to the ball. Between spits it comes in and
        // bumps like before. The circle is a Hazard (the bosses' floor warning) going off in an acid splash; co-op guests
        // see it, the glob flying (EnemyLob, a shared effect) and the splash.
        internal sealed class SpitSpec
        {
            public float windup = .5f, flight = .6f, apex = 1.6f, recover = .6f;
            public float radius = .9f, depthHalf = .45f;           // the circle it lands on
            public float minDx = 2.2f, maxDx = 6.5f, maxDd = 2.5f;   // how far the hero may be along the floor and across it
            public Vector2 mouth;                                   // where the glob leaves it, from its feet, facing right at scale 1 (units)
        }

        /// Who spits (by campaign enemy id); BossAutopilot.ExtraMoves.cs checks each one.
        internal static readonly Dictionary<string, SpitSpec> Spits = new Dictionary<string, SpitSpec>
        {
            // 第 2 章小怪显色巡检球：玻璃球里的液体会变色，往前一倾就吐一团
            ["indicator"] = new SpitSpec { mouth = new Vector2(.52f, .7f) },
        };

        /// Seconds between one enemy's spits (tuning key enemy.spitCooldown; each wait is ±25 %). 0: nobody spits.
        public static float SpitCooldown = 4f;

        SpitSpec spit;
        bool spitting;
        float spitCd, spitToX, spitToD;
        Hazard spitCircle;

        /// Rocking back to spit (the circle on the floor is a Hazard: the test bot sees it there).
        internal bool Spitting => spitting && (State == EnemyState.Windup || State == EnemyState.Strike);
        internal bool CanSpit => spit != null;
        /// The circle its glob is coming down on (null when none is).
        internal Hazard SpitCircle => spitCircle;

        void InitSpit()
        {
            spit = ExtraMoves && clipPrefix != null && Spits.TryGetValue(clipPrefix, out var s) ? s : null;
            spitCd = NextSpitWait() * Random.Range(.35f, .7f);   // the first one comes a little sooner
        }

        static float NextSpitWait() => SpitCooldown * Random.Range(.75f, 1.25f);

        /// Chase, once a melee swing is out of the question: true when it rocks back to spit this frame.
        bool TrySpit(float dx, float dd)
        {
            if (spit == null || SpitCooldown <= 0f || spitCd > 0f) return false;
            float adx = Mathf.Abs(dx);
            if (adx < spit.minDx || adx > spit.maxDx || Mathf.Abs(dd) > spit.maxDd) return false;
            if (!SlotFree()) { spitCd = Random.Range(.3f, .6f); return false; }
            StartSpit();
            return true;
        }

        internal void StartSpit()
        {
            if (spit == null || !target) return;
            spitting = true;
            spitCd = NextSpitWait();
            spitToX = Mathf.Clamp(target.X, minX, maxX);
            spitToD = Mathf.Clamp(target.Depth, DepthBody.MinDepth, DepthBody.MaxDepth);
            if (Mathf.Abs(spitToX - body.x) > .05f) facing = Mathf.Sign(spitToX - body.x);
            State = EnemyState.Windup; timer = windupTotal = GearWarn(spit.windup, "吐酸", isElite);
            hitHeroes.Clear(); hitSummons.Clear(); vx = 0f;
            spitCircle = Hazard.Circle(this, spitToX, spitToD, spit.radius, spit.depthHalf, windupTotal + spit.flight, attackDamage, false, TeleRed);
            spitCircle.Liquid = true;   // 白大褂 halves it
            spitCircle.Blast = "acid-splash"; spitCircle.BlastLift = 0f;   // the puddle stands on the floor
            spitCircle.LandCue = GameAudio.Cue.AcidSplash;
            BeginWindup(GameAudio.Cue.WindupSpit, false);
        }

        /// The wind-up is over: the glob is on its way and the circle no longer depends on the ball (Hazard.Launched).
        void SpitRelease()
        {
            timer = .15f;
            if (!spitCircle) return;
            spitCircle.Launched = true;
            float k = visualScale * DepthBody.Scale(body.depth);
            var mouth = new Vector3(body.x + facing * spit.mouth.x * k, DepthBody.ScreenY(body.depth) + body.height + spit.mouth.y * k, 0f);
            var landing = new Vector3(spitToX, DepthBody.ScreenY(spitToD), 0f);
            int order = DepthBody.Order(Mathf.Min(body.depth, spitToD)) + 6;
            EnemyLob.Throw(transform.parent, mouth, landing, spit.flight, spit.apex, order);
            GameAudio.Action(GameAudio.Cue.EelThrowA, body.x, 1.3f);
        }

        void EndSpit() { spitting = false; spitCircle = null; }
    }
}
