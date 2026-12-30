using UnityEngine;

namespace ScholayGame
{
    // 科学重炮's shell (Ub, 主创 12-21), seen as the four rockets round it (BuckRocket): flies straight along his facing at the muzzle's height and blows up on the first
    // body along its swept path, or at the end of its range, in one big ring (BuckSkillCombat.Cannon*).
    internal sealed class BuckRangedGrenade : MonoBehaviour
    {
        PlayerController owner;
        CampTrainingRange.Shell rangeShell;
        BuckRocket.Flight flight;
        int order;
        float x, depth, height, facing, rangeLeft, speed, power = 1f;

        internal static BuckRocket.Flight Launch(PlayerController owner, Vector3 muzzle, float facing, float power = 1f)
        {
            var grenade = new GameObject("Buck science grenade").AddComponent<BuckRangedGrenade>();
            grenade.owner = owner; grenade.power = power; grenade.x = muzzle.x; grenade.depth = owner.Depth;
            grenade.height = muzzle.y - owner.Body.GroundPoint.y; grenade.facing = facing;
            grenade.speed = owner.Def.bulletSpeed * .52f;
            grenade.rangeLeft = BuckSkillCombat.CannonRange;
            grenade.rangeShell = BuckRangedDamage.Track(owner);
            grenade.transform.position = muzzle;
            grenade.order = owner.Body.SortingOrder + 9;
            return grenade.flight = new BuckRocket.Flight { at = muzzle, speed = grenade.speed };
        }

        void Update()
        {
            if (!owner || owner.Def?.id != "gorilla") { Destroy(gameObject); return; }
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            float distance = Mathf.Min(speed * dt, rangeLeft);
            float hitDistance = distance;
            bool explode = rangeLeft <= distance;
            foreach (var target in Enemy.AttackTargets)
            {   // anyone in its lane on the floor or low in the air (a flyer well above the shell lets it pass)
                if (!target || !target.Alive || Mathf.Abs(target.Depth - depth) > .42f || target.Height > height + .3f) continue;
                float offset = (target.X - x) * facing;
                if (offset < -target.halfWidth || offset - target.halfWidth > hitDistance) continue;
                if (target.LetsPast) { BuckRangedDamage.Hit(owner, target, 1, facing, Element.None, rangeShell, power, move: BuckSkillCombat.CannonGuide); continue; }   // a crate: it flies on
                hitDistance = Mathf.Max(0f, offset - target.halfWidth); explode = true;
            }
            x += facing * hitDistance; rangeLeft -= hitDistance;
            transform.position = flight.at = Floor.Point(x, depth, height);
            if (!explode) return;
            var ground = Floor.Point(x, depth);
            SkillMoments.Segment(owner, BuckSkillCombat.CannonGuide, 0, 1, new Vector2(x, depth));   // 每段回调: the blast (美术的特效接口)
            BuckHeavyFx.Blast(transform.position, ground, order + 2, Floor.Order(depth) - 1, facing);
            GameAudio.Action(GameAudio.Cue.RocketBlast, x);
            GameFeel.Shake(.24f, .2f);
            for (int i = Enemy.AttackTargets.Count - 1; i >= 0; i--)
            {
                var target = Enemy.AttackTargets[i];
                if (!target || !target.Alive) continue;
                float dx = Mathf.Max(0f, Mathf.Abs(target.X - x) - target.halfWidth) / BuckSkillCombat.CannonRadius;
                float dz = (target.Depth - depth) / BuckSkillCombat.CannonDepth;
                float dy = (Mathf.Clamp(height, target.Height, target.Height + target.bodyHeight) - height) / 1.6f;
                if (dx*dx + dz*dz + dy*dy <= 1f)
                    BuckRangedDamage.Hit(owner, target, BuckSkillCombat.CannonPellets, target.X >= x ? 1f : -1f, Element.None, rangeShell, power, move: BuckSkillCombat.CannonGuide);
            }
            Destroy(gameObject);
        }
        void OnDestroy() { flight.over = true; if (rangeShell != null) rangeShell.pending--; }
    }
}
