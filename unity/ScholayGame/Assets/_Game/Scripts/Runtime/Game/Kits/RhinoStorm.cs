using UnityEngine;

namespace ScholayGame
{
    /// 高速风暴 (rhino.ustadi.charge.ult, Ub's ultimate; 主创 12-21 drawn as 「铁花风暴」, the name in game stays): after a
    /// 0.5 s spin (RhinoStrikes, Move.Storm) a ring of iron sparks spins round 牛犀犀 at Radius (depth flattened like the
    /// other rings) for Lifetime s and goes wherever he goes. It pulls everyone near it in toward him and hits everyone
    /// inside every TickEvery s (TickDamage); when it ends it bursts outward (BurstDamage) and launches them.
    /// Level 1, an enemy that stays in it: 12 × 50 + 300 = 900, times the level power read at the cast.
    /// No steering and no charging any more (the old 20 s tornado steered with the direction keys is gone).
    /// Hits and the pull run where the hero is simulated (the co-op host).
    /// What is seen (12-28, before: twenty sparks on a ring round a grey disc) is Unity's particles only: gusts of air, dust off the floor
    /// and iron sparks, carried round him in broken streaks, wide at the foot, never two alike (FxCastPrefabs.Storm.cs). They are
    /// shared as they start, so guests see it all.
    /// Art hooks (SkillMoments): Release when the ring starts; Segment on each tick (0-11) and on the burst (12, the last).
    internal sealed class RhinoStorm : MonoBehaviour
    {
        internal const string SkillId = "rhino.ustadi.charge.ult";
        internal const float Lifetime = 6f, Radius = 3.5f, DepthRadius = Radius * RhinoField.RingFlatten, TickEvery = .5f;
        internal const int Ticks = 12, TickDamage = 50, BurstDamage = 300;
        /// Enemies within PullReach of the ring's size are drawn in at PullSpeed along the floor (half that across it).
        const float PullReach = 1.3f, PullSpeed = 2.4f;
        PlayerController owner;
        float age, power = 1f, nextTick;
        int ticks;
        float nextGust;
        int gusts;
        SoundLoop wind;

        /// For tests: ticks dealt so far, and whether the closing burst went off.
        internal int TicksDone => ticks;
        internal bool Burst { get; private set; }
        Vector2 Centre => new(owner.X, owner.Depth);

        /// The old steered tornado's hooks, still read by PlayerController (GuidedStorm). RhinoKit.Storm is always null
        /// now, so they never run; they can go with those lines.
        internal LayeredClip ChannelPose => null;
        internal float Charge => 0f;
        internal void Steer(Vector2 input, float dt) { }

        internal static RhinoStorm Spawn(PlayerController player, float power)
        {
            var storm = new GameObject("高速风暴 · 铁花").AddComponent<RhinoStorm>();
            storm.owner = player;
            storm.power = power;
            storm.nextTick = TickEvery;
            SkillMoments.Release(player, SkillId);   // 出手时刻 (美术的特效接口)
            SkillFx.Flash(player.Center, RhinoIronSparks.SparkColor, 4.5f, 1.2f, .4f, share: true);
            GameAudio.At(GameAudio.Cue.IronCrack, player.X, .8f, louder: 1.3f);
            return storm;
        }

        void Update()
        {
            if (!owner || !owner.isActiveAndEnabled || !owner.IsAlive || owner.Def.id != "rhino")
            {
                Destroy(gameObject);
                return;
            }
            float dt = Time.deltaTime;
            if (dt <= 0f || LanMenu.SoloPaused) return;
            age += dt;
            transform.position = Floor.Point(owner.X, owner.Depth);
            Pull(dt);
            // Preserve the number of ticks across a slow frame; the twelfth lands as the storm ends.
            while (ticks < Ticks && age >= nextTick)
            {
                Tick(ticks++);
                nextTick += TickEvery;
            }
            if (age >= Lifetime)
            {
                Explode();
                Destroy(gameObject);
                return;
            }
            wind.Tick(GameAudio.Cue.StormLoop, owner.X);
            for (; age >= nextGust && age < Lifetime - .15f; nextGust += Random.Range(.05f, .11f)) Gust();
        }

        bool Inside(Enemy enemy, float scale = 1f)
        {
            if (!enemy || !enemy.Alive || enemy.Height > 2.5f) return false;
            float dx = (enemy.X - owner.X) / (Radius * scale), dz = (enemy.Depth - owner.Depth) / (DepthRadius * scale);
            return dx * dx + dz * dz <= 1f;
        }

        void Pull(float dt)
        {
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || enemy.isBoss || !Inside(enemy, PullReach)) continue;
                enemy.GearPull(owner.X, PullSpeed * dt);   // along the floor, stopping short of him
                float gap = owner.Depth - enemy.Body.depth;
                if (Mathf.Abs(gap) > .25f)
                    enemy.Body.depth = Mathf.Clamp(enemy.Body.depth + Mathf.Sign(gap) * Mathf.Min(Mathf.Abs(gap) - .25f, PullSpeed * .5f * dt),
                        DepthBody.MinDepth, DepthBody.MaxDepth);
            }
        }

        void Tick(int tick)
        {
            SkillMoments.Segment(owner, SkillId, tick, Ticks + 1, Centre);   // 每段回调 (美术的特效接口)
            int damage = Mathf.RoundToInt(TickDamage * power);
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!Inside(enemy)) continue;
                DamageSystem.Deal(new DamagePacket {
                    attacker = owner, owner = owner, source = DamageSource.Skill, min = damage, max = damage + 2, procCoef = .2f, move = SkillId,
                    reaction = new HitInfo { tick = true, type = HitType.Light, dirX = enemy.X >= owner.X ? -1f : 1f, point = enemy.Center }
                }, enemy);
            }
            if ((tick & 1) == 0) GameAudio.At(GameAudio.Cue.IronCrackle, owner.X, 1f + .03f * tick);
        }

        void Explode()
        {
            Burst = true;
            var c = Centre;
            SkillMoments.Segment(owner, SkillId, Ticks, Ticks + 1, c);   // the burst, the last segment
            int damage = Mathf.RoundToInt(BurstDamage * power);
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!Inside(enemy, 1.1f)) continue;
                DamageSystem.Deal(new DamagePacket {
                    attacker = owner, owner = owner, source = DamageSource.Skill, min = damage, max = damage + 10, procCoef = .6f, move = SkillId,
                    reaction = new HitInfo { type = HitType.Launch, knock = 4.5f, shake = .14f,
                        dirX = enemy.X >= c.x ? 1f : -1f, point = enemy.Center }
                }, enemy);
            }
            // it comes apart: the dust rolls out over the floor, the iron flies off in clumps, more to one side than the other
            FxBurst.Play("storm-end", Floor.Point(c.x, c.y, .5f), Floor.Order(c.y) + 12, left: Random.value < .5f, share: true, floor: Floor.Point(c.x, c.y).y);
            SkillFx.Flash(Floor.Point(c.x, c.y, .8f), RhinoIronSparks.SparkColor, 5f, 1.6f, .45f, share: true);
            GameAudio.At(GameAudio.Cue.IronCrack, c.x, .7f, louder: 1.5f);
            GameFeel.Shake(.24f, .3f);
        }

        /// One breath of the whirl: streaks of air, dust and iron carried part of the way round him, now on the near side, now behind him.
        void Gust()
        {
            var c = Centre;
            bool near = gusts++ % 2 == 0;
            FxBurst.Play(near ? "storm-near" : "storm-far", Floor.Point(c.x, c.y), Floor.Order(c.y) + (near ? 6 : -6), share: true);
        }

        void OnDestroy()
        {
            if (owner) wind.End(GameAudio.Cue.StormLoop, owner.X, .3f);
        }
    }
}
