using UnityEngine;

namespace ScholayGame
{
    /// Supplies movement and button presses to a hero's regular combat controller.
    internal sealed class SoloCompanion
    {
        static readonly Vector2[] Formation = { new(-1.35f, .8f), new(-1.45f, -.8f), new(-2.65f, 0f) };
        readonly PlayerController actor;
        internal int Slot { get; }
        float nextAttack, nextSkill;

        internal SoloCompanion(PlayerController actor, int slot)
        {
            this.actor = actor;
            Slot = slot;
            nextSkill = Time.time + 3f + slot * .7f;
        }

        internal Vector2 FormationPosition()
        {
            var leader = actor.Level.Player;
            var offset = Formation[Slot - 1];
            var spot = new Vector2(Mathf.Clamp(leader.X + offset.x * leader.Facing, actor.minX, actor.maxX),
                Mathf.Clamp(leader.Depth + offset.y, DepthBody.MinDepth, DepthBody.MaxDepth));
            return RoomSpace.Walk != null ? RoomSpace.Walk.Nearest(spot) : FunFishing.OffBasin(spot);
        }

        internal static bool StandStill;   // a check measures one hero: the others leave its enemies alone

        internal void Tick()
        {
            var level = actor.Level;
            var leader = level.Player;
            actor.autoMove = Vector2.zero;
            if (StandStill) return;
            if (!actor.IsAlive || !leader.IsAlive || level.Completed || (level.Story && level.Story.Showing)) return;

            // Companions hold their ground between fights. Floor.Nearest excludes practice dummies.
            var enemy = Floor.Nearest(actor.X, actor.Depth, float.PositiveInfinity, float.PositiveInfinity);
            if (!enemy) return;

            float dx = enemy.X - actor.X;
            float direction = Mathf.Sign(dx);
            float distance = Mathf.Abs(dx);
            float lane = Mathf.Clamp(enemy.Depth + (Slot - 2) * .12f, DepthBody.MinDepth, DepthBody.MaxDepth);
            float reach = actor.Def.blunderbuss ? 2.5f : actor.Def.ThrowsBall ? 3.6f : 4.6f + Slot * .25f;
            actor.autoMove = Steer(direction * Mathf.Max(0f, distance - reach), lane - actor.Depth);
            if (distance > .1f && actor.Facing != direction)
            {
                actor.autoMove.x = direction;
                return;
            }
            if (distance > reach + .5f || Mathf.Abs(enemy.Depth - actor.Depth) > .28f ||
                actor.State != PlayerState.Free || Time.time < nextAttack) return;

            nextAttack = Time.time + Mathf.Max(.5f, actor.FireInterval);
            if (Time.time >= nextSkill)
            {
                int skill = actor.Kit switch { RhinoKit => 2, WizardKit => 0, _ => 1 };
                if (actor.UsesRunSkills)
                {
                    var skills = actor.Skills;
                    // Prefer an available advanced move, falling back to the main route's core.
                    for (int i = skills.Count - 1; i >= 0; i--)
                        if (skills[i] != null && !skills[i].passive && !skills[i].WaitingForEnd && skills[i].CooldownLeft <= 0f) { skill = i; break; }
                }
                nextSkill = Time.time + 5f + Slot * .5f;
                if (actor.UseSkill(skill)) return;
            }
            if (distance < actor.Def.meleeRange * .8f) actor.autoMeleePress = true;
            else actor.autoFirePress = true;
        }

        static Vector2 Steer(float dx, float depth)
        {
            var move = new Vector2(Mathf.Abs(dx) > .12f ? dx : 0f, Mathf.Abs(depth) > .08f ? depth : 0f);
            return Vector2.ClampMagnitude(move * 4f, 1f);
        }
    }
}
