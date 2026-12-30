using UnityEngine;

namespace ScholayGame
{
    /// What a K finisher does with the round it spends (3b, 策划稿 乙, first version): 爆炸 a blast at the hit, 穿透 a sword
    /// wave that flies on through the enemies. 附元素 rides on the hit itself (PlayerController.StrikeMelee); 追踪, 反弹 and
    /// 分裂 only colour the swing for now.
    internal static class AmmoMelee
    {
        static float WaveReach => AmmoTuning.WaveReach;
        static float WaveSpeed => AmmoTuning.WaveSpeed;
        internal static int Blasts, Waves;

        internal static void Blast(PlayerController hero, Vector3 point, Enemy struck, int level, int damage)
        {
            float radius = AmmoTuning.MeleeBlastRadius + AmmoTuning.BlastRadiusPerLevel * level;
            int lo = Mathf.Max(1, Mathf.RoundToInt(damage * (AmmoTuning.MeleeBlastDamage + AmmoTuning.BlastDamagePerLevel * level))), hi = lo + 4;
            foreach (var other in Enemy.AttackTargets.ToArray())
            {
                if (!other || !other.Alive || other == struck) continue;
                if (Mathf.Abs(other.X - struck.X) > radius + other.halfWidth || Mathf.Abs(other.Depth - struck.Depth) > radius * .6f) continue;
                DamageSystem.Deal(new DamagePacket
                {
                    attacker = hero, owner = hero, source = DamageSource.Melee, min = lo, max = hi, procCoef = 0f,
                    reaction = new HitInfo { type = HitType.Light, dirX = Mathf.Sign(other.X - struck.X), knock = 3f, point = other.Center },
                }, other);
            }
            FxClip.Play("hazard-blast", point, hero.Body.SortingOrder + 12, width: radius * 1.6f,
                tint: AmmoAffixes.ColorOf(AmmoAffix.Explode), seconds: .35f, share: true);
            Blasts++;
        }

        /// A crescent of the round's colour flies WaveReach ahead and hits everyone on its depth line on the way.
        internal static void Wave(PlayerController hero, AmmoRound round, int damage)
        {
            if (Shot.Alive >= Shot.AliveCap) return;
            float face = hero.Facing, height = .9f + hero.Body.height;
            float x = hero.X + face * .8f;
            var def = hero.Def;
            var shot = Shot.Spawn(def, x, hero.Depth, height, face, 0f, false, PlayerController.DepthTolerance,
                owner: hero, source: DamageSource.Melee, element: round.Element, extraPierce: 99,
                speedMul: WaveSpeed / Mathf.Max(1f, def.bulletSpeed), rangeMul: WaveReach / Mathf.Max(1f, def.range));
            int lo = Mathf.Max(1, Mathf.RoundToInt(damage * AmmoTuning.WaveDamage));
            shot.AsWave(lo, lo + 4);
            FxClip.Play("slash-crescent", Floor.Point(x, hero.Depth, height - .15f), hero.Body.SortingOrder + 12, width: 1.35f,
                angle: -80f * face, flip: face < 0f, first: 1, seconds: WaveReach / WaveSpeed, fade: .06f,
                velocity: new Vector2(face * WaveSpeed, 0f), tint: round.Color, share: true);
            Waves++;
        }
    }
}
