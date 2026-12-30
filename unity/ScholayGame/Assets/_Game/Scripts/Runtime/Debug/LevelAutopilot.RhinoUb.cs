using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    // 牛犀犀 乌斯塔 II Ub's middles and ultimate (主创 12-21, RhinoField.cs, RhinoStorm.cs), through the heroes' own skills:
    // a short wind-up, then one big hit, nothing to aim.
    public partial class LevelAutopilot
    {
        // 磁暴陷阱 goes down at his feet by itself and zaps a grunt in its ring three times; 岩浆反射仪 sprays a lava line
        // ahead that burns a grunt on it for 3 s; 高速风暴's ring of sparks spins round him for 6 s, hitting a grunt in it,
        // and bursts, launching it (the grunt starts outside the ring and is pulled in). Each skill's cooldown waits for its effect to end.
        IEnumerator RhinoUbMoves()
        {
            Skill Ready(string id) { var s = p.Kit.PracticeSkill(id); if (s != null) s.ReadyAt = 0f; return s; }

            // ---- 磁暴陷阱
            yield return Settle();
            d.ClearEnemies();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var trap = Ready(RhinoField.TrapId);
            if (trap == null) { Check(false, "inputs: rhino has 磁暴陷阱"); yield break; }
            var grunt = d.SpawnEnemy(p.X + 2.5f, p.Depth + .3f, 4000);
            yield return null;
            int hp = grunt.hp;
            float start = Time.time;
            bool cast = p.UseSkillForTest(trap);
            yield return Until(() => RhinoField.Live(p, false), 1.5f);
            var field = RhinoField.Of(p, false);
            bool planted = field && Mathf.Abs(field.At.x - p.X) < .5f;
            bool waited = true;
            int zaps = 0;
            while (RhinoField.Live(p, false) && Time.time < start + 4f)
            {
                waited &= trap.CooldownLeft <= 0f;
                if (field) zaps = field.Hits;
                yield return null;
            }
            float took = Time.time - start;
            yield return null; yield return null;   // the cooldown starts on the hero's next tick (Skill.TickEnds)
            int dealt = hp - (grunt ? grunt.hp : 0);
            Capture("inputs_rhino_magnet_trap");
            Check(cast && planted && zaps == RhinoField.Zaps && dealt >= RhinoField.ZapDamage * 2 && took < 3f && waited && trap.CooldownLeft > 0f,
                $"inputs: rhino 磁暴陷阱 goes down at his feet with no aiming ({planted}), zaps {zaps} times, deals {dealt} to a grunt in the ring " +
                $"in {took:0.00} s; cooldown waited {waited}, then {trap.CooldownLeft:0.0}");

            // ---- 岩浆反射仪
            yield return Settle();
            d.ClearEnemies();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var magma = Ready(RhinoField.MagmaId);
            if (magma == null) { Check(false, "inputs: rhino has 岩浆反射仪"); yield break; }
            grunt = d.SpawnEnemy(p.X + p.Facing * 5f, p.Depth, 4000);
            yield return null;
            hp = grunt.hp;
            start = Time.time;
            cast = p.UseSkillForTest(magma);
            yield return Until(() => RhinoField.Live(p, true), 1.5f);
            field = RhinoField.Of(p, true);
            int ticks = 0;
            waited = true;
            while (RhinoField.Live(p, true) && Time.time < start + 6f)
            {
                waited &= magma.CooldownLeft <= 0f;
                if (field) ticks = field.Hits;
                yield return null;
            }
            took = Time.time - start;
            yield return null; yield return null;
            dealt = hp - (grunt ? grunt.hp : 0);
            Capture("inputs_rhino_magma_line");
            Check(cast && ticks == RhinoField.LavaTicks && dealt >= RhinoField.LavaTickDamage * 3 && took >= RhinoField.LavaSeconds &&
                  took < RhinoField.LavaSeconds + 2f && waited && magma.CooldownLeft > 0f,
                $"inputs: rhino 岩浆反射仪 sprays a lava line ahead that burns {took:0.00} s in {ticks} ticks, dealing {dealt} to a grunt 5 units ahead; " +
                $"cooldown waited {waited}, then {magma.CooldownLeft:0.0}");

            // ---- 高速风暴 (铁花风暴)
            yield return Settle();
            d.ClearEnemies();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var storm = Ready(RhinoStorm.SkillId);
            var kit = p.Kit as RhinoKit;
            if (storm == null || kit == null) { Check(false, "inputs: rhino has 高速风暴"); yield break; }
            grunt = d.SpawnEnemy(p.X + 4.2f, p.Depth + .3f, 6000);   // outside the ring, inside its pull
            yield return null;
            hp = grunt.hp;
            start = Time.time;
            cast = p.UseSkillForTest(storm);
            yield return Until(() => kit.IronStorm != null, 2.5f);
            var ring = kit.IronStorm;
            bool spun = ring;
            float from = p.X, rose = Time.time;
            waited = true;
            bool launched = false, followed = false;
            int stormTicks = 0;
            while (kit.IronStorm && Time.time < rose + 8f)
            {
                waited &= storm.CooldownLeft <= 0f;
                if (Time.time - rose > 1f && Time.time - rose < 1.5f) p.autoMove = Vector2.right * p.Facing;   // he walks, the ring comes along
                else p.autoMove = Vector2.zero;
                if (ring) { stormTicks = ring.TicksDone; followed |= Mathf.Abs(ring.transform.position.x - p.X) < .5f && Mathf.Abs(p.X - from) > .3f; }
                yield return null;
            }
            p.autoMove = Vector2.zero;
            float lasted = Time.time - rose;
            bool burst = !ReferenceEquals(ring, null) && ring.Burst;
            for (float end = Time.time + .5f; Time.time < end && !launched; )
            {
                launched |= grunt && grunt.State == EnemyState.Air;
                yield return null;
            }
            yield return null; yield return null;
            dealt = hp - (grunt ? grunt.hp : 0);
            Capture("inputs_rhino_iron_storm");
            Check(cast && spun && burst && stormTicks >= RhinoStorm.Ticks - 1 && followed && lasted > RhinoStorm.Lifetime - .3f &&
                  lasted < RhinoStorm.Lifetime + 1f && dealt >= RhinoStorm.TickDamage * 6 + RhinoStorm.BurstDamage / 2 && launched &&
                  waited && storm.CooldownLeft > 0f,
                $"inputs: rhino 高速风暴's ring of sparks spins round him for {lasted:0.00} s (followed him {followed}, {stormTicks} ticks), " +
                $"bursts ({burst}) and launches the grunt ({launched}); dealt {dealt}; cooldown waited {waited}, then {storm.CooldownLeft:0.0}");
            d.ClearEnemies();
            yield return Settle();
        }
    }
}
