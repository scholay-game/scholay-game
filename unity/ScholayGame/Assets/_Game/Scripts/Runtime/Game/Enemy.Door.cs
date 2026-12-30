using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // 越狱猩猩's cell door (BuckFumboCompanion.Guard.cs, 主创 12-24). A blow or a shot along a side (direction not 0) that meets it ends
    // there, and whoever stands behind it is not touched; a grunt's or elite's charge stops on it as on a precise catch, a boss's
    // goes on and throws him back. A grunt or elite cannot walk through it: it takes the line beside it, and strikes the door
    // when it is held there. A boss's fists and claws, whose ground has no direction, ask FistMeetsDoor.
    public partial class Enemy
    {
        internal const float DoorHalf = .6f;   // how much of its half width it keeps from the door
        const float DoorShadow = 3.5f;         // behind the door by up to this much a hero is out of a blow that goes on past it

        const float DoorTop = 1.9f;            // a shot at a hero up on a vehicle goes over it

        /// from: where the blow set off (its thrower's body), when `area` begins ahead of that: a door in between stops it as well.
        /// True when the door stops it; `at`: where. heroes, summons: who this blow has met already; those behind the door are added.
        internal bool MeetsDoor(AttackFootprint area, bool heavy, float direction, HashSet<PlayerController> heroes, HashSet<Summon> summons,
            out float at, float height = .95f, float from = float.NaN)
        {
            at = 0f;
            float back = area.X - direction * area.HalfWidth, front = area.X + direction * area.HalfWidth;
            if (direction != 0f && (back - from) * direction > 0f)   // false for NaN
                area = new AttackFootprint((from + front) * .5f, area.Depth, Mathf.Abs(front - from) * .5f, area.HalfDepth, SpriteFactory.Kind.ThreatBox, direction);
            var door = direction != 0f && height < DoorTop ? BuckFumboCompanion.DoorAgainst(this, area, direction) : null;
            return door && Stops(door, area, heavy, heroes, summons, out at, height);
        }

        /// A boss's fist, claw or tail (主创 12-25, for now: 「暂时按建议」), whose ground has no direction: the door stops it on the
        /// side of him it stands on, from his body out, however wide it swings. One who stands on the door's inner side hits as ever, and
        /// what comes from above (a stamp, a leap, 双臂合砸) or shines through (讲解光束) never asks here.
        /// throws: he is thrown back, as by any heavy blow; the blows of a run before its last only knock on the door.
        bool FistMeetsDoor(AttackFootprint area, bool throws, HashSet<PlayerController> heroes, HashSet<Summon> summons)
        {
            bool met = false;
            for (float side = -1f; side <= 1f; side += 2f)
            {
                float reach = (area.X - body.x) * side + area.HalfWidth;
                if (reach <= 0f) continue;
                var half = new AttackFootprint(body.x + side * reach * .5f, area.Depth, reach * .5f, area.HalfDepth, SpriteFactory.Kind.ThreatBox, side);
                var door = BuckFumboCompanion.DoorAgainst(this, half, side, area.HalfDepth);
                met |= door && Stops(door, half, throws, heroes, summons, out _, .95f);
            }
            return met;
        }

        /// A boss: how long until the blow it draws back for lands, 0 in the middle of a run of blows; else infinity. The ape keeps his
        /// door up meanwhile (BuckFumboCompanion.BlowComing).
        internal float BlowIn => !isBoss ? float.PositiveInfinity
            : State == EnemyState.Windup ? Mathf.Max(0f, timer)
            : State == EnemyState.Strike && (kit != null && kit.MoreBlows || bossMove?.kind == BossMoveKind.Stabs) ? 0f : float.PositiveInfinity;

        bool Stops(BuckFumboCompanion door, AttackFootprint area, bool heavy, HashSet<PlayerController> heroes, HashSet<Summon> summons, out float at, float height)
        {
            at = door.DoorX;
            bool Hidden(float x, float depth) => door.Hides(x, depth) && (Mathf.Abs(x - door.DoorX) < DoorShadow || area.Contains(x, depth));
            if (level) { foreach (var hero in level.Heroes) if (hero && Hidden(hero.X, hero.Depth)) heroes.Add(hero); }
            else if (target && Hidden(target.X, target.Depth)) heroes.Add(target);
            foreach (var sm in Summon.All) if (sm && Hidden(sm.X, sm.Depth)) summons.Add(sm);
            if (door.Take(heroes, heavy, height) && !isBoss && ReferenceEquals(heroes, hitHeroes))
            {   // its own body behind the blow: it goes no further
                travelEnd = body.x;
                if (dashing) dashCaught = true;
            }
            return true;
        }

        float doorGap = float.NaN, doorSide, doorSince;
        bool AtDoor => !float.IsNaN(doorGap);
        /// It has stood against the door for a while and still has no way round: it strikes it.
        bool StuckAtDoor => AtDoor && Time.time - doorSince > .8f;

        /// Held where it is by the door, and moved off if it stands in it (Update, after its own step).
        void HoldAtDoor(float dt)
        {
            float keep = halfWidth * DoorHalf;
            var door = isBoss || body.height > .3f || State is not (EnemyState.Chase or EnemyState.Windup or EnemyState.Strike or EnemyState.Recover) ? null
                : BuckFumboCompanion.DoorBefore(this, body.x, body.depth, BuckFumboCompanion.DoorDepth, keep, out float gap) is var d && d ? Gap(d, gap) : null;
            if (!door) doorGap = float.NaN;

            BuckFumboCompanion Gap(BuckFumboCompanion d, float gap)
            {
                float face = (d.DoorX - d.X) * d.Facing + keep;
                if (float.IsNaN(doorGap)) doorSince = Time.time;
                doorGap = Mathf.Min(face, Mathf.Max(gap, float.IsNaN(doorGap) ? gap : doorGap) + 3f * dt);
                body.x = Mathf.Clamp(d.X + d.Facing * doorGap, minX, maxX);
                return d;
            }
        }

        /// The way to its hero runs into the door: past it on the line beside, the nearer one, or the other if that is no way.
        bool RoundDoor(ref float px, ref float pd)
        {
            var door = BuckFumboCompanion.DoorBefore(this, body.x, body.depth, .95f, halfWidth * DoorHalf + 1.2f, out _);
            if (!door || !target || !door.Hides(target.Body.x, door.Depth)) { doorSide = 0f; return false; }
            const float Beside = .85f;
            float off = body.depth - door.Depth;
            if (doorSide == 0f) doorSide = Mathf.Abs(off) > .05f ? Mathf.Sign(off) : (walkOrder & 1) == 0 ? 1f : -1f;
            if (AtDoor && Time.time - doorSince > 1.6f) { doorSide = -doorSide; doorSince = Time.time; }
            float to = door.Depth + doorSide * Beside;
            if (to < DepthBody.MinDepth || to > DepthBody.MaxDepth) { doorSide = -doorSide; to = door.Depth + doorSide * Beside; }
            pd = to;
            if (Mathf.Abs(off) < BuckFumboCompanion.DoorDepth + .05f || off * doorSide < 0f) px = body.x;
            return true;
        }
    }
}
