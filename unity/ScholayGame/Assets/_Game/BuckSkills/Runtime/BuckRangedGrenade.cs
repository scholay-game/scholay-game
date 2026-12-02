using UnityEngine;

namespace ScholayGame
{
    // Detonates once on the first body along its swept path, or when it reaches the floor.
    internal sealed class BuckRangedGrenade : MonoBehaviour
    {
        PlayerController owner;
        LayeredClip art;
        SpriteRenderer sprite;
        CampTrainingRange.Shell rangeShell;
        float x, depth, height, facing, speedY, rangeLeft, speed;

        internal static void Launch(PlayerController owner, Vector3 muzzle, float facing, LayeredClip clip)
        {
            var grenade = new GameObject("Buck science grenade").AddComponent<BuckRangedGrenade>();
            grenade.owner = owner; grenade.art = clip; grenade.x = muzzle.x; grenade.depth = owner.Depth;
            grenade.height = muzzle.y - owner.Body.GroundPoint.y; grenade.facing = facing;
            grenade.speed = owner.Def.bulletSpeed * .52f;
            grenade.speedY = 1.8f; grenade.rangeLeft = owner.Def.range;
            grenade.rangeShell = BuckRangedDamage.Track(owner);
            grenade.transform.position = muzzle;
            grenade.transform.localScale = new Vector3(facing, 1f, 1f);
            grenade.sprite = grenade.gameObject.AddComponent<SpriteRenderer>();
            grenade.sprite.sprite = clip && clip.FrameCount > 1 ? clip.body[1] : SpriteFactory.Get(SpriteFactory.Kind.Bullet);
            grenade.sprite.sortingOrder = owner.Body.SortingOrder + 9;
            LanVisual.Track(grenade);
        }

        void Update()
        {
            if (!owner || owner.Def?.id != "gorilla") { Destroy(gameObject); return; }
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            float distance = Mathf.Min(speed * dt, rangeLeft);
            float hitDistance = distance;
            float endHeight = height + speedY * dt - 5f * dt * dt;
            bool explode = rangeLeft <= distance || endHeight <= .08f;
            if (endHeight <= .08f && height > .08f) hitDistance = distance * Mathf.InverseLerp(height, endHeight, .08f);
            foreach (var target in Enemy.AttackTargets)
            {
                if (!target || !target.Alive || Mathf.Abs(target.Depth - depth) > .42f) continue;
                float offset = (target.X - x) * facing;
                if (offset < -target.halfWidth || offset - target.halfWidth > hitDistance) continue;
                float entry = Mathf.Max(0f, offset - target.halfWidth);
                float impactHeight = Mathf.Lerp(height, endHeight, entry / Mathf.Max(.001f, distance));
                if (impactHeight < target.Height - .18f || impactHeight > target.Height + target.bodyHeight + .18f) continue;
                hitDistance = entry; explode = true;
            }
            height = Mathf.Max(.08f, Mathf.Lerp(height, endHeight, hitDistance / Mathf.Max(.001f, distance)));
            x += facing * hitDistance; speedY -= 10f * dt; rangeLeft -= hitDistance;
            transform.position = Floor.Point(x, depth, height);
            if (!explode) return;
            BuckRangedEffect.Play(art, transform.position, facing, sprite.sortingOrder + 1, .3f, firstFrame:2);
            FxClip.Play("bomb-blast", transform.position, sprite.sortingOrder, width: 2.4f, share: true);
            GameAudio.Action(GameAudio.Cue.Heavy, x, .67f);
            for (int i = Enemy.AttackTargets.Count - 1; i >= 0; i--)
            {
                var target = Enemy.AttackTargets[i];
                if (!target || !target.Alive) continue;
                float dx = Mathf.Max(0f, Mathf.Abs(target.X - x) - target.halfWidth) / 1.75f;
                float dz = (target.Depth - depth) / .86f;
                float dy = (Mathf.Clamp(height, target.Height, target.Height + target.bodyHeight) - height) / 1.4f;
                if (dx*dx + dz*dz + dy*dy <= 1f)
                    BuckRangedDamage.Hit(owner, target, owner.Def.pellets, target.X >= x ? 1f : -1f, Element.None, rangeShell);
            }
            Destroy(gameObject);
        }
        void OnDestroy() { if (rangeShell != null) rangeShell.pending--; }
    }
}
