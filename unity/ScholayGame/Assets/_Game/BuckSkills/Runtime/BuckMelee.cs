using UnityEngine;

namespace ScholayGame
{
    public sealed partial class BuckSkillCombat
    {
        enum MeleeMove { None, Shoulder, Guard, Counter, Roar, Flip, Flare, Circle, Inch }

        const float PerfectGuardSeconds = .16f;
        const float CounterInputSeconds = .45f;
        const string SteelGaugeId = "buck-steel-back";
        MeleeMove meleeMove;
        LayeredClip meleeClip, meleeEffectClip;
        float meleeClock, meleeOriginX, meleeFacing, counterUntil;
        int meleeFrame;
        bool guardHeld, guardReleased;
        Gauge steelGauge;
        LayeredClip steelEffect, steelPose;
        float steelBlockedAt = float.NegativeInfinity;

        internal bool MeleeActive => meleeMove != MeleeMove.None;
        internal float SteelBackEnergy => steelGauge?.Value ?? 0f;
        internal int MeleeCounterHits { get; private set; }
        internal int MeleeConversions { get; private set; }

        internal bool TryStartMelee(string slug)
        {
            if (MeleeActive || p.Body.height > .05f) return false;
            var next = slug switch
            {
                "iron-shoulder" => MeleeMove.Shoulder,
                "arm-counter" => MeleeMove.Guard, "ape-roar" => MeleeMove.Roar,
                "one-hand-flip" => MeleeMove.Flip, "thomas-flare" => MeleeMove.Flare,
                "giant-circle" => MeleeMove.Circle, "inch-punch" => MeleeMove.Inch,
                _ => MeleeMove.None
            };
            if (next == MeleeMove.None) return false;
            meleeClip = Resources.Load<LayeredClip>("BuckSkills/Clips/move-" + slug);
            if (!meleeClip || meleeClip.FrameCount == 0) return false;
            meleeEffectClip = Resources.Load<LayeredClip>("BuckSkills/Clips/fx-" + slug);
            meleeMove = next;
            meleeClock = 0f;
            meleeFrame = 0;
            counterUntil = -1f;
            guardHeld = true;
            guardReleased = false;
            meleeOriginX = p.X;
            meleeFacing = p.Facing;
            return true;
        }

        internal bool MeleePose(out LayeredClip clip, out int frame)
        {
            clip = meleeClip;
            frame = meleeFrame;
            if (MeleeActive) return clip;
            if (!steelPose || p.State != PlayerState.Free || p.CastingSkill != null || RangedBusy ||
                armor != null || actionClip != null || ShowingRelayCatch) return false;
            float age = Time.time - steelBlockedAt;
            if (age >= FrameTime(steelPose, steelPose.FrameCount)) return false;
            clip = steelPose;
            frame = FumboFrame(clip, age);
            return true;
        }

        float MeleeFrameStart(int frame)
        {
            float t = 0f;
            for (int i = 0; i < frame; i++) t += meleeClip.frameSeconds[i];
            return t;
        }

        internal void TickMelee(float dt, bool skillHeld, bool meleePressed)
        {
            if (!MeleeActive || dt <= 0f) return;
            if (!p.IsAlive || p.State is PlayerState.Down or PlayerState.Hurt)
            {
                EndMelee();
                return;
            }
            meleeClock += dt;
            if (meleeMove == MeleeMove.Guard)
            {
                guardReleased |= !skillHeld;
                guardHeld = !guardReleased;
                if (meleePressed && counterUntil >= meleeClock)
                {
                    meleeMove = MeleeMove.Counter;
                    meleeFrame = 2;
                    meleeClock = MeleeFrameStart(meleeFrame);
                }
                else
                {
                    meleeFrame = meleeClock < MeleeFrameStart(1) ? 0 : 1;
                    if (!guardHeld && meleeClock > counterUntil && meleeClock >= PerfectGuardSeconds) EndMelee();
                    return;
                }
            }

            if (meleeMove == MeleeMove.Shoulder)
            {
                float t = Mathf.InverseLerp(MeleeFrameStart(2), MeleeFrameStart(meleeClip.impactFrame), meleeClock);
                p.Body.x = Mathf.Clamp(meleeOriginX + meleeFacing * Mathf.SmoothStep(0f, 1.05f, t), p.minX, p.maxX);
            }
            while (meleeFrame + 1 < meleeClip.FrameCount && meleeClock >= MeleeFrameStart(meleeFrame + 1))
            {
                meleeFrame++;
                EnterMeleeFrame();
            }
            if (meleeClock >= MeleeFrameStart(meleeClip.FrameCount)) EndMelee();
        }

        internal bool TryBlockMelee(int damage, HitInfo reaction, ICombatant attacker)
        {
            if (damage <= 0 || reaction.tick || !p.IsAlive || attacker?.Team == Team.Player) return false;
            float side = attacker != null ? attacker.X - p.X : 0f;
            if (Mathf.Abs(side) < .001f) side = -reaction.dirX;
            if (side * p.Facing < 0f && p.Kit is BuckKit kit && kit.SteelBackPassive)
            {
                steelGauge ??= p.AddGauge(new Gauge(SteelGaugeId, 100f) { name = "钢背储能" });
                steelGauge.Add(damage);
                p.Say($"钢背储能 {steelGauge.Value:0}/{steelGauge.max:0}");
                steelBlockedAt = Time.time;
                if (!steelPose) steelPose = FumboClip("move-steel-back");
                if (!steelEffect) steelEffect = FumboClip("fx-steel-back");
                MeleeFxAt(-.62f, 1.04f, effect:steelEffect);
                GameAudio.Action(GameAudio.Cue.Block, p.X, .9f);
                return true;
            }
            if (meleeMove != MeleeMove.Guard || side * meleeFacing <= 0f || (!guardHeld && meleeClock >= PerfectGuardSeconds)) return false;
            MeleeFxAt(.64f, 1.12f);
            GameAudio.Action(GameAudio.Cue.Block, p.X, meleeClock <= PerfectGuardSeconds ? 1.18f : 1f);   // a perfect guard rings higher
            if (meleeClock <= PerfectGuardSeconds)
            {
                counterUntil = meleeClock + CounterInputSeconds;
                p.Say("精准格挡 · K 重拳");
            }
            return true;
        }

        void EnterMeleeFrame()
        {
            if (meleeMove == MeleeMove.Flare && (meleeFrame == 1 || meleeFrame == 3 || meleeFrame == 5))
            {
                if (meleeFrame == 1) MeleeFxAt(.27f, .13f);
                MeleeHit(-1.42f, 1.42f, .56f, .4f, meleeFrame == 5 ? HitType.Down : HitType.Light, meleeFrame == 5 ? 4f : .35f, 1f / 3f);
                return;
            }
            if (meleeMove == MeleeMove.Circle && (meleeFrame == 2 || meleeFrame == 4))
            {
                if (meleeFrame == 2) MeleeFxAt(.25f, 1.07f);
                MeleeHit(-.97f, 1.43f, .64f, .6f, meleeFrame == 4 ? HitType.Launch : HitType.Light, meleeFrame == 4 ? 5f : .3f, .5f);
                return;
            }
            if (meleeFrame != meleeClip.impactFrame) return;
            switch (meleeMove)
            {
                case MeleeMove.Shoulder:
                    MeleeFxAt(1.19f, .67f);
                    MeleeHit(-Mathf.Abs(p.X - meleeOriginX) - .1f, 1.18f, .56f, 1.2f, HitType.Down, 8f);
                    break;
                case MeleeMove.Flip:
                    MeleeFxAt(.7f, .87f);
                    MeleeHit(-.22f, 1.5f, .52f, 1f, HitType.Down, 4.6f);
                    break;
                case MeleeMove.Counter:
                    MeleeFxAt(.64f, 1.12f);
                    MeleeCounterHits += MeleeHit(-.1f, 1.58f, .53f, 1.5f, HitType.Down, 7f);
                    break;
                case MeleeMove.Inch:
                    MeleeFxAt(1.07f, .62f);
                    MeleeHit(-.08f, 1.12f, .4f, 1.8f, HitType.Heavy, 8.5f);
                    break;
                case MeleeMove.Roar:
                    MeleeFxAt(.07f, 1.09f, true);
                    Roar();
                    break;
            }
        }

        int MeleeHit(float from, float to, float depthRange, float power, HitType type, float knock, float proc = 1f)
        {
            GameAudio.Action(GameAudio.Cue.SwingHeavy, p.X);
            int hits = 0;
            foreach (var target in Enemy.AttackTargets.ToArray())
            {
                if (!target || !target.Alive || Mathf.Abs(target.Depth - p.Depth) > depthRange) continue;
                float ahead = (target.X - p.X) * meleeFacing;
                if (ahead + target.halfWidth < from || ahead - target.halfWidth > to) continue;
                bool spinning = meleeMove is MeleeMove.Flare or MeleeMove.Circle;
                var hit = DealMelee(target, power, type, knock, spinning && ahead < 0f ? -meleeFacing : meleeFacing, proc);
                if (hit.damage > 0) hits++;
            }
            return hits;
        }

        HitEvent DealMelee(Enemy target, float power, HitType type, float knock, float direction, float proc)
        {
            int baseDamage = Mathf.RoundToInt(p.Def.meleeDamage * power);
            return DamageSystem.Deal(new DamagePacket
            {
                attacker = p, owner = p, source = DamageSource.Skill, procCoef = proc,
                min = baseDamage, max = baseDamage,
                reaction = new HitInfo
                {
                    type = type, dirX = direction, knock = knock, shake = type == HitType.Light ? .045f : .13f,
                    point = target.Center, meleeStyle = MeleeStyle.Fist, meleeFinisher = type != HitType.Light
                }
            }, target);
        }

        void Roar()
        {
            var camera = Camera.main;
            if (!camera) return;
            GameAudio.Action(GameAudio.Cue.GroundSlam, p.X);
            foreach (var target in Enemy.AttackTargets.ToArray())
            {
                if (!target || !target.Alive || !target.Body) continue;
                var screen = camera.WorldToViewportPoint(target.Center);
                if (screen.z <= 0f || screen.x < 0f || screen.x > 1f || screen.y < 0f || screen.y > 1f) continue;
                bool convert = target.CanRecruitByRoar();
                target.buckConverting = convert;
                try
                {
                    var hit = DealMelee(target, .8f, HitType.Heavy, 2.4f, target.X < p.X ? -1f : 1f, .65f);
                    if (convert && hit.killed)
                    {
                        SpawnZombie(target.X, target.Depth);
                        MeleeConversions++;
                    }
                }
                finally { if (target) target.buckConverting = false; }
            }
        }

        void MeleeFxAt(float x, float y, bool wave = false, LayeredClip effect = null)
        {
            if (!effect) effect = meleeEffectClip;
            if (!effect || effect.FrameCount == 0) return;
            var go = new GameObject(effect.id);
            go.transform.SetParent(p.transform, false);
            go.transform.localPosition = new Vector3(x, y, 0);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sortingOrder = p.Body.SortingOrder + 6;
            go.AddComponent<BuckMeleeEffect>().Play(renderer, effect, p, wave);
            LanVisual.Track(renderer);
        }

        void EndMelee()
        {
            meleeMove = MeleeMove.None;
            meleeClip = meleeEffectClip = null;
            counterUntil = -1f;
        }

        internal void ResetMelee()
        {
            EndMelee();
            if (steelGauge != null && p) p.RemoveGauge(SteelGaugeId);
            steelGauge = null;
            steelBlockedAt = float.NegativeInfinity;
            MeleeCounterHits = MeleeConversions = 0;
            if (p)
                foreach (var effect in p.GetComponentsInChildren<BuckMeleeEffect>(true)) Destroy(effect.gameObject);
        }
    }

    public partial class Enemy
    {
        internal bool buckConverting;

        internal bool CanRecruitByRoar()
        {
            if (PracticeDummy || isBoss) return false;
            foreach (var def in Campaign.AllEnemies())
                if (def.prefix == clipPrefix) return def.tier == EnemyTier.Mob;
            return maxHp <= Enemy.TunedHp;
        }

        bool CompleteBuckConversion()
        {
            if (!buckConverting) return false;
            buckConverting = false;
            hitsTaken++;
            hp = 0;
            Die();
            gameObject.SetActive(false);
            if (body.shadow) Destroy(body.shadow.gameObject);
            Destroy(gameObject);
            return true;
        }
    }
}

