using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 铁花 (0.2.0 M3): a small spray of iron sparks knocked off Rhino's bat. The sparks fan out forward and fall; the
    /// spray's front runs out to Reach and every enemy it passes is hit once, so the damage all comes from the sparks.
    /// Used by 闪身打铁 (J+L 居合) now and meant for the bat J (打铁花) later. The sparks are shared visuals; the hits
    /// run where the skill runs (the host).
    internal sealed class RhinoIronSparks : MonoBehaviour
    {
        internal static readonly Color SparkColor = new Color32(255, 168, 72, 255);
        const float Speed = 16f;
        PlayerController owner;
        float x, lane, facing, reach, travelled;
        int damage;
        HitType type;
        string move;   // the move that knocked them off (SchoolGrowth)
        float knock;
        readonly HashSet<Enemy> struck = new();

        /// Knocks a spray from `bat` (the bat head at the swing's contact) toward the hero's facing.
        internal static RhinoIronSparks Spray(PlayerController owner, Vector3 bat, int damage, HitType type, float knock,
            string move, float reach = 4.2f, int sparks = 7)
        {
            var spray = new GameObject("iron-sparks").AddComponent<RhinoIronSparks>();
            spray.owner = owner;
            spray.x = owner.X; spray.lane = owner.Depth; spray.facing = owner.Facing;
            spray.damage = damage; spray.type = type; spray.knock = knock; spray.move = move; spray.reach = reach;
            int order = owner.Body.SortingOrder + 10;
            FxClip.Play("shot-fizzle", bat, order, width: .95f, tint: SparkColor, seconds: .2f, share: true);   // the bat meets the ball
            for (int i = 0; i < sparks; i++)
            {
                // a fan from a little below level to well above it; gravity pulls the high ones down into the floor
                float angle = Mathf.Lerp(-12f, 26f, (i + Random.value * .8f) / sparks) * Mathf.Deg2Rad;
                float speed = Speed * Random.Range(.7f, 1.05f);
                FxClip.Play("iron-spark", bat, order + 1, width: Random.Range(.2f, .32f), angle: Random.Range(0f, 360f),
                    loop: true, duration: reach / speed * Random.Range(.8f, 1.1f), fade: .08f,
                    velocity: new Vector2(spray.facing * speed * Mathf.Cos(angle), speed * Mathf.Sin(angle)), gravity: 7f,
                    light: .35f, share: true);
            }
            return spray;
        }

        void Update()
        {
            if (!owner || !owner.IsAlive) { Destroy(gameObject); return; }
            float from = travelled;
            travelled = Mathf.Min(reach, travelled + Speed * Time.deltaTime);
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || !enemy.Alive || struck.Contains(enemy) || enemy.Height > 1.7f) continue;
                float ahead = (enemy.X - x) * facing;
                if (ahead + enemy.halfWidth < from - .2f || ahead - enemy.halfWidth > travelled) continue;
                // the fan widens across the lanes as it flies
                if (Mathf.Abs(enemy.Depth - lane) > .42f + .1f * Mathf.Max(0f, ahead)) continue;
                struck.Add(enemy);
                var packet = new DamagePacket {
                    attacker = owner, owner = owner, source = DamageSource.Skill, move = move, min = damage, max = damage + 4, procCoef = .5f,
                    reaction = new HitInfo { type = type, dirX = facing, knock = knock, point = enemy.Center, shake = .05f }
                };
                DamageSystem.Deal(packet, enemy);
            }
            if (travelled >= reach) Destroy(gameObject);
        }
    }
}
