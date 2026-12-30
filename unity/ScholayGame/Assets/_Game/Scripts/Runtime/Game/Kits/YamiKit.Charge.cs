using UnityEngine;

namespace ScholayGame
{
    public partial class YamiKit
    {
        internal const string ChargeId = "giraffe.ustadi.charge.core";
        readonly Skill ChargeSkill = new Skill
        {
            id = ChargeId, name = "蓄力攻击", passive = true, castAnim = false, cooldown = 0f,
            desc = "按住 J 拉弓，方向键调整落点，松开 J 射出贯穿沿线敌人的箭。"
        };
        SpriteRenderer bowReticle;
        Vector2 bowTarget;
        bool LearnedCharge => P.RunSkillLevel(ChargeId) > 0 && (KnowsGuide(ChargeId) || (GuideChoice < 0 && !LanSession.Active &&
            P.Level && P.Level.Player == P && P.Level.CampaignMode && LanProgress.HasUnlockedSkill(ChargeId)));

        Vector2 DefaultBowTarget => new Vector2(Mathf.Clamp(P.X + P.Facing * 3.5f, P.minX, P.maxX), P.Depth);

        internal void AimBow(float dt, ref Vector2 move)
        {
            if (!P.IsChargingRanged || !LearnedCharge) return;
            if (!bowReticle)
            {
                bowTarget = DefaultBowTarget;
                bowReticle = new GameObject("雅美 · 贯穿箭落点").AddComponent<SpriteRenderer>();
                bowReticle.transform.SetParent(P.Level.transform, false);
                LanVisual.Track(bowReticle);   // in co-op she aims on her own screen, and her team sees the mark
            }
            bowTarget.x = Mathf.Clamp(bowTarget.x + move.x * 6f * dt, P.minX, P.maxX);
            bowTarget.y = Mathf.Clamp(bowTarget.y + move.y * 3.4f * dt, DepthBody.MinDepth, DepthBody.MaxDepth);
            FloorDecal.Target(bowReticle, bowTarget.x, bowTarget.y, .475f, new Color32(113, 228, 235, 235));
            bowReticle.sortingOrder = Floor.Order(bowTarget.y) + 2;
            float dx = bowTarget.x - P.X;
            if (Mathf.Abs(dx) > .1f && Mathf.Sign(dx) != P.Facing) P.Face(dx);
            move = Vector2.zero;
        }

        internal Vector2? ReleaseBowAim(float power)
        {
            Vector2? result = power > 1f && LearnedCharge ? (bowReticle ? bowTarget : DefaultBowTarget) : null;
            ClearBowAim();
            return result;
        }

        internal void ClearBowAim()
        {
            if (bowReticle) { LanVisual.End(bowReticle); Object.Destroy(bowReticle.gameObject); }
            bowReticle = null;
        }

        internal void FirePiercingArrow(Vector3 muzzle, float height, Vector2 target, DamageSource source, bool down, float power)
        {
            // The range and drift are measured from the bow's release-frame marker, in the floor plane.
            const float range = 15f;
            var dir = target - new Vector2(muzzle.x, P.Depth);
            if (dir.x * P.Facing < 0f) dir.x = 0f; // A reticle inside the bow's reach must not turn the arrow backwards.
            dir = dir.sqrMagnitude > .01f ? dir.normalized : Vector2.right * P.Facing;
            var bullet = P.NextBullet();
            // 主创 12-21: the charged arrow's damage grows with the move's level; Shot multiplies its damage by power, and the
            // range below is measured with the same number, so only the damage changes
            power *= RunSkillTuning.Power(P.RunSkillLevel(ChargeId));
            float drift = range * dir.y * (down ? Mathf.Cos(PlayerController.AirShotAngle * Mathf.Deg2Rad) : 1f);
            var arrow = Shot.Spawn(P.Def, muzzle.x, P.Depth, height, dir.x, drift, down, PlayerController.DepthTolerance, power,
                owner: P, source: source, element: bullet.element, status: bullet.status, statusStacks: bullet.stacks,
                extraPierce: bullet.extraPierce, tint: bullet.color ?? new Color32(160, 238, 255, 255),
                procCoef: P.Def.PelletProcCoef, rangeMul: range / (P.Def.range * Shot.ReachMultiplier(power)), round: bullet.round);
            if (!down) P.ComeDown(arrow);
            arrow.name = "雅美 · 蓄力贯穿箭";
            if (Practice) Practice.DressShot(arrow);
        }
    }
}
