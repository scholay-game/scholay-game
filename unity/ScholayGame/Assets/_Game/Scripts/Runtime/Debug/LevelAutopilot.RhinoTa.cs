using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    // 牛犀犀 塔吉巴 Ta's middle and ultimate (主创 12-21, RhinoStrikes.Ta.cs, RhinoHeadbuttPhantom.cs), through the heroes' own
    // skills: each is one heavy move that is done when it lands.
    public partial class LevelAutopilot
    {
        // 犀牛翻滚 curls, rolls about 6 units ahead with super armour over a grunt, bounces and slams, and is over in well
        // under 2 s with no self-stun; its cooldown waits for the slam. 犀牛乱撞 enters a stance: three K taps dash through a
        // grunt (along the facing, held left, held right), the third launches it; a stance left alone lapses after RushIdle. 恶魔头锤's phantom lands ahead and knocks down a grunt beyond
        // the old small ring with a heavy hit.
        IEnumerator RhinoTaMoves()
        {
            var strikes = p.rhinoStrikes;
            Skill Ready(string id) { var s = p.Kit.PracticeSkill(id); if (s != null) s.ReadyAt = 0f; return s; }

            // ---- 犀牛翻滚
            yield return Settle();
            d.ClearEnemies();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var roll = Ready("rhino.tajriba.technique.a");
            if (roll == null || !strikes) { Check(false, "inputs: rhino has 犀牛翻滚 and its strikes"); yield break; }
            var grunt = d.SpawnEnemy(p.X + 3f, p.Depth, 4000);
            yield return null;
            int hp = grunt.hp;
            float from = p.X, start = Time.time, top = 0f;
            bool cast = p.UseSkillForTest(roll), armoured = false, waited = true;
            yield return Until(() => RhinoStrikes.Rolling(p), .5f);
            bool rolled = RhinoStrikes.Rolling(p);
            while (RhinoStrikes.Rolling(p) && Time.time < start + 4f)
            {
                armoured |= p.Stats.Has(ActorFlag.SuperArmor);
                top = Mathf.Max(top, p.Body.height);
                waited &= roll.CooldownLeft <= 0f;
                yield return null;
            }
            float took = Time.time - start, moved = p.X - from;
            yield return null; yield return null;   // the cooldown starts on the hero's next tick (Skill.TickEnds)
            Capture("inputs_rhino_roll_slam");
            Check(cast && rolled && armoured && waited && moved > RhinoStrikes.RollReach * .8f && top > .4f && strikes.RollSlammed &&
                  grunt && grunt.hp < hp && took < 2.4f && roll.CooldownLeft > 0f && !p.Stats.Has(ActorFlag.SuperArmor),
                $"inputs: rhino 犀牛翻滚 curls, rolls {moved:0.00} with super armour ({armoured}) over a grunt (dealt {hp - (grunt ? grunt.hp : 0)}), " +
                $"bounces {top:0.00} and slams ({strikes.RollSlammed}) in {took:0.00} s with no stun; cooldown waited {waited}, then {roll.CooldownLeft:0.0}");

            // ---- 犀牛乱撞 (主创 12-21): the cast enters the stance; three K taps, each a long dash along the held direction
            yield return Settle();
            d.ClearEnemies();
            p.Teleport(-3f, 1.2f, 1f);
            p.Face(1f);
            yield return null;
            var rush = Ready("rhino.tajriba.technique.b");
            grunt = d.SpawnEnemy(p.X + 2.5f, p.Depth, 40000);
            yield return null;
            hp = grunt.hp;
            cast = rush != null && p.UseSkillForTest(rush);
            yield return new WaitForSeconds(.3f);
            bool waiting = rush != null && rush.CooldownLeft <= 0f && !RhinoStrikes.Busy(p);
            var dashes = new float[3];
            var hits = new int[3];
            bool turned = false, launched = false;
            Vector2[] holds = { Vector2.zero, Vector2.left, Vector2.right };
            for (int k = 0; k < 3; k++)
            {
                float x0 = p.X; int before = grunt ? grunt.hp : 0;
                p.autoMove = holds[k];
                p.autoMeleePress = true;
                yield return Until(() => RhinoStrikes.Busy(p), .5f);
                for (float end = Time.time + 1f; RhinoStrikes.Busy(p) && Time.time < end; )
                {
                    turned |= k == 1 && p.Facing < 0f;
                    launched |= k == 2 && grunt && grunt.State == EnemyState.Air;
                    yield return null;
                }
                p.autoMove = Vector2.zero;
                dashes[k] = Mathf.Abs(p.X - x0);
                hits[k] = before - (grunt ? grunt.hp : 0);
                for (float end = Time.time + .5f; k == 2 && Time.time < end && !launched; )
                {
                    launched |= grunt && grunt.State == EnemyState.Air;
                    yield return null;
                }
                yield return new WaitForSeconds(.25f);
            }
            yield return new WaitForSeconds(.2f);
            float cooldown = rush?.CooldownLeft ?? 0f;
            Check(cast && waiting && strikes.RamsDone == RhinoStrikes.Rams && dashes[0] > RhinoStrikes.RushReach - .6f && turned && launched &&
                hits[0] > 0 && hits[1] > 0 && hits[2] > hits[0] && cooldown > 0f,
                $"inputs: rhino 犀牛乱撞 waits for K after the cast ({waiting}); three taps dash {dashes[0]:0.0} / {dashes[1]:0.0} / {dashes[2]:0.0}, " +
                $"the second held left turns round ({turned}), each pierces the grunt ({hits[0]} / {hits[1]} / {hits[2]}), the last launches ({launched}); " +
                $"cooldown after the third {cooldown:0.0}");

            // one tap, then nothing: the stance lapses after RushIdle and the cooldown starts
            yield return Settle();
            d.ClearEnemies();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            rush = Ready("rhino.tajriba.technique.b");
            cast = rush != null && p.UseSkillForTest(rush);
            yield return new WaitForSeconds(.2f);
            float depth0 = p.Depth, x1 = p.X;
            p.autoMove = Vector2.up;   // held up: a diagonal through depth
            p.autoMeleePress = true;
            yield return Until(() => RhinoStrikes.Busy(p), .5f);
            yield return Until(() => !RhinoStrikes.Busy(p), 1f);
            p.autoMove = Vector2.zero;
            float deeper = p.Depth - depth0, along = Mathf.Abs(p.X - x1);
            yield return new WaitForSeconds(RhinoStrikes.RushIdle * .6f);
            float early = rush?.CooldownLeft ?? -1f;
            yield return new WaitForSeconds(RhinoStrikes.RushIdle * .7f);
            float late = rush?.CooldownLeft ?? 0f;
            Check(cast && strikes.RamsDone == 1 && early <= 0f && late > 0f && deeper > .8f && along > 2f,
                $"inputs: rhino 犀牛乱撞 one tap held up then nothing: {strikes.RamsDone} dash, diagonal ({along:0.0} along, {deeper:0.00} deeper), no cooldown while waiting ({early:0.0}), " +
                $"after {RhinoStrikes.RushIdle:0.0} s the stance ends and the cooldown runs ({late:0.0})");

            // ---- 恶魔头锤
            yield return Settle();
            d.ClearEnemies();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var headbutt = Ready("rhino.tajriba.technique.ult");
            grunt = d.SpawnEnemy(p.X + RhinoHeadbuttPhantom.Reach + 2.5f, p.Depth + .4f, 4000);   // outside the old 2.25 ring
            yield return null;
            hp = grunt.hp;
            cast = headbutt != null && p.UseSkillForTest(headbutt);
            bool downed = false;
            for (float end = Time.time + 3.5f; Time.time < end && !(grunt && grunt.hp < hp && downed); )
            {
                downed |= grunt && grunt.State is EnemyState.Down or EnemyState.Air;
                yield return null;
            }
            int dealt = hp - (grunt ? grunt.hp : 0);
            Capture("inputs_rhino_demon_headbutt");
            Check(cast && dealt >= RhinoHeadbuttPhantom.Damage / 2 && downed,
                $"inputs: rhino 恶魔头锤's phantom lands ahead and knocks down a grunt in its wide ring (dealt {dealt}, down {downed})");
            d.ClearEnemies();
            yield return Settle();
            yield return RhinoUbMoves();   // Ub's middles and ultimate (LevelAutopilot.RhinoUb.cs)
        }
    }
}
