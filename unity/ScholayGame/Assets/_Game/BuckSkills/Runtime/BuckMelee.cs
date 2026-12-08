using UnityEngine;

namespace ScholayGame
{
    public sealed partial class BuckSkillCombat
    {
        // 近战技 (塔吉巴 I) since 0.2.0 M3: 铁山靠 (长按 K), then three heavy punches on the number keys:
        //   撼地锤  jump, both fists over the head, slam the floor: a ring of shock knocks everyone round him down
        //   破城拳  sink the shoulder, step in, one straight punch: the one in front flies, the wind pushes the line behind
        //   崩天拳  about a second of wind-up (a hit breaks it), then one punch that breaks guard and sends the target far;
        //           a long recovery after it. Timed for enemies getting up.
        // The 体术 moves (单臂空翻披挂腿 K+L, 托马斯, 大回环, 寸拳) share the clock.
        enum MeleeMove { None, Shoulder, Hammer, Siege, SkyWindup, SkyStrike, Flip, Flare, Circle, Inch }

        const float FlipTravel = 1.2f;   // 单臂空翻披挂腿 (K+L): the flip carries him this far forward, well inside one back-hop
        // 铁山靠 (长按 K 接招, M3): let go untouched he darts a step and shoulders whoever is there; 硬扛 darts farther
        // and hits harder through super armour; 精准 turns the blow aside and the shoulder sends the attacker flying
        const float ShoulderStep = 1.05f, ShoulderTankedStep = 1.6f;
        internal const float ShoulderKnock = 8f, ShoulderTankedKnock = 11f, ShoulderPreciseKnock = 14f;
        // the three punches (game-assets/gorilla-*.json): clips, reach and weight
        internal const string HammerClip = "gorilla-ground-hammer", SiegeClip = "gorilla-siege-punch",
            SkyWindupClip = "gorilla-sky-breaker-windup", SkyStrikeClip = "gorilla-sky-breaker-strike";
        internal const float HammerJump = .55f, HammerRadius = 2f, HammerDepth = .75f;
        internal const float SiegeStep = .7f, SiegeReach = 1.75f, SiegeWindReach = 5.5f;
        internal const float SkyReach = 2.1f;
        readonly object shoulderArmour = new();
        CatchResult shoulderCatch;
        MeleeMove meleeMove;
        LayeredClip meleeClip, meleeEffectClip, skyStrike;
        float meleeClock, meleeOriginX, meleeFacing;
        int meleeFrame;
        float meleePower = 1f;

        internal bool MeleeActive => meleeMove != MeleeMove.None;
        /// The catch outcome of the last 铁山靠, for tests.
        internal CatchResult LastShoulder { get; private set; }
        /// For tests: the last heavy punch that landed its blow (撼地锤 / 破城拳 / 崩天拳 slug) and how many it hit.
        internal string LastPunch { get; private set; }
        internal int LastPunchHits { get; private set; }
        /// For tests: 崩天拳 is still winding up.
        internal bool SkyWindingUp => meleeMove == MeleeMove.SkyWindup;

        internal bool TryStartMelee(string slug)
        {
            if (MeleeActive || p.Body.height > .05f) return false;
            var next = slug switch
            {
                "iron-shoulder" => MeleeMove.Shoulder,
                "ground-hammer" => MeleeMove.Hammer, "siege-punch" => MeleeMove.Siege, "sky-breaker" => MeleeMove.SkyWindup,
                "one-hand-flip" => MeleeMove.Flip, "thomas-flare" => MeleeMove.Flare,
                "giant-circle" => MeleeMove.Circle, "inch-punch" => MeleeMove.Inch,
                _ => MeleeMove.None
            };
            if (next == MeleeMove.None) return false;
            bool punch = next is MeleeMove.Hammer or MeleeMove.Siege or MeleeMove.SkyWindup;
            meleeClip = punch ? p.assets.Clip(next switch { MeleeMove.Hammer => HammerClip, MeleeMove.Siege => SiegeClip, _ => SkyWindupClip })
                : Resources.Load<LayeredClip>("BuckSkills/Clips/move-" + slug);
            if (!meleeClip || meleeClip.FrameCount == 0) return false;
            skyStrike = next == MeleeMove.SkyWindup ? p.assets.Clip(SkyStrikeClip) : null;
            if (next == MeleeMove.SkyWindup && !skyStrike) return false;
            meleeEffectClip = punch ? null : Resources.Load<LayeredClip>("BuckSkills/Clips/fx-" + slug);
            string guide = next switch {
                MeleeMove.Shoulder => RunSkillTuning.Shoulder, MeleeMove.Hammer => RunSkillTuning.GroundHammer,
                MeleeMove.Siege => RunSkillTuning.SiegePunch, MeleeMove.SkyWindup => RunSkillTuning.SkyBreaker, _ => null
            };
            float catchPower = 1f;
            shoulderCatch = CatchResult.Plain;
            if (next == MeleeMove.Shoulder) shoulderCatch = p.TakeCatch(guide, out catchPower);
            else if (guide != null) catchPower = p.TakeCatchPower(guide);
            meleePower = guide == null ? 1f : RunSkillTuning.Power(p.RunSkillLevel(guide)) * catchPower;
            if (next == MeleeMove.Shoulder) LastShoulder = shoulderCatch;
            if (next == MeleeMove.Shoulder && shoulderCatch != CatchResult.Plain)
            {
                p.Stats.AddFlags(ActorFlag.SuperArmor, shoulderArmour);
                if (shoulderCatch == CatchResult.Precise)
                    FxClip.Play("parry", p.Body.GroundPoint + new Vector3(p.Facing * .55f, 1.05f), p.Body.SortingOrder + 10,
                        width: 1.3f, flip: p.Facing < 0f, share: true);
                p.Say(shoulderCatch == CatchResult.Precise ? "精准接招 · 格开" : "攒劲 · 铁山靠");
            }
            meleeMove = next;
            meleeClock = 0f;
            meleeFrame = 0;
            meleeOriginX = p.X;
            meleeFacing = p.Facing;
            if (next == MeleeMove.SkyWindup)
            {   // the arm draws back: wind gathers round the fist for the whole wind-up
                FxClip.Play("cast-ranged", p.Body.GroundPoint + new Vector3(-p.Facing * .35f, 1.25f), p.Body.SortingOrder + 9,
                    width: 1.6f, loop: true, duration: MeleeFrameStart(meleeClip.FrameCount), fade: .15f, follow: p.transform, share: true);
                GameAudio.Action(GameAudio.Cue.Magic, p.X, .7f);
            }
            return true;
        }

        internal bool MeleePose(out LayeredClip clip, out int frame)
        {
            clip = meleeClip;
            frame = meleeFrame;
            return MeleeActive && clip;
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
            {   // a hit breaks every move, 崩天拳's long wind-up included
                EndMelee();
                return;
            }
            meleeClock += dt;
            if (meleeMove == MeleeMove.Shoulder)
            {
                float t = Mathf.InverseLerp(MeleeFrameStart(2), MeleeFrameStart(meleeClip.impactFrame), meleeClock);
                float step = shoulderCatch == CatchResult.Tanked ? ShoulderTankedStep : ShoulderStep;
                p.Body.x = Mathf.Clamp(meleeOriginX + meleeFacing * Mathf.SmoothStep(0f, step, t), p.minX, p.maxX);
            }
            else if (meleeMove == MeleeMove.Flip)
            {   // from the hand plant until the kicking leg comes down past the impact
                float t = Mathf.InverseLerp(MeleeFrameStart(1), MeleeFrameStart(Mathf.Min(meleeClip.impactFrame + 1, meleeClip.FrameCount)), meleeClock);
                p.Body.x = Mathf.Clamp(meleeOriginX + meleeFacing * Mathf.SmoothStep(0f, FlipTravel, t), p.minX, p.maxX);
            }
            else if (meleeMove == MeleeMove.Hammer)
            {   // up off the floor on the airborne poses, down onto it on the impact
                float up = MeleeFrameStart(3), down = MeleeFrameStart(meleeClip.impactFrame);
                p.Body.height = meleeClock > up && meleeClock < down ? HammerJump * Mathf.Sin(Mathf.PI * (meleeClock - up) / (down - up)) : 0f;
            }
            else if (meleeMove == MeleeMove.Siege)
            {   // the step in under the punch
                float t = Mathf.InverseLerp(MeleeFrameStart(1), MeleeFrameStart(meleeClip.impactFrame), meleeClock);
                p.Body.x = Mathf.Clamp(meleeOriginX + meleeFacing * Mathf.SmoothStep(0f, SiegeStep, t), p.minX, p.maxX);
            }
            while (meleeFrame + 1 < meleeClip.FrameCount && meleeClock >= MeleeFrameStart(meleeFrame + 1))
            {
                meleeFrame++;
                EnterMeleeFrame();
            }
            if (meleeClock < MeleeFrameStart(meleeClip.FrameCount)) return;
            if (meleeMove == MeleeMove.SkyWindup)
            {   // the wind-up is drawn back to its full pose: the punch goes out
                meleeClock -= MeleeFrameStart(meleeClip.FrameCount);
                meleeMove = MeleeMove.SkyStrike;
                meleeClip = skyStrike;
                meleeFrame = 0;
                GameAudio.Action(GameAudio.Cue.ChargeRelease, p.X, .8f);
                return;
            }
            EndMelee();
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
                    MeleeHit(-Mathf.Abs(p.X - meleeOriginX) - .1f, 1.18f, .56f, 1.2f, HitType.Down,
                        shoulderCatch == CatchResult.Precise ? ShoulderPreciseKnock : shoulderCatch == CatchResult.Tanked ? ShoulderTankedKnock : ShoulderKnock);
                    break;
                case MeleeMove.Flip:
                    MeleeFxAt(1.2f, .2f);   // where the heel lands on the floor in frame 9 of the 12-08 art
                    // the old art hit when the flip had carried him .92; the 12-08 heel lands later and further on (1.12 in the open,
                    // less against a wall): the window steps back by what he really went past .92, so it covers the same floor
                    float past = Mathf.Max(0f, Mathf.Abs(p.X - meleeOriginX) - .92f);
                    MeleeHit(-.22f - past, 1.5f - past, .52f, 1f, HitType.Down, 4.6f);
                    break;
                case MeleeMove.Inch:
                    MeleeFxAt(1.07f, .62f);
                    MeleeHit(-.08f, 1.12f, .4f, 1.8f, HitType.Heavy, 8.5f);
                    break;
                case MeleeMove.Hammer: GroundHammer(); break;
                case MeleeMove.Siege: SiegePunch(); break;
                case MeleeMove.SkyStrike: SkyBreaker(); break;
            }
        }

        /// 撼地锤: both fists into the floor. Everyone round him on the floor is knocked down and away from him.
        void GroundHammer()
        {
            p.Body.height = 0f;
            var ground = p.Body.GroundPoint;
            int order = p.Body.SortingOrder;
            FxClip.Play("stamp-ring", ground, order - 2, width: HammerRadius * 2.1f, squash: DepthBody.DepthToScreen, share: true);
            FxClip.Play("rock-impact", ground + Vector3.right * p.Facing * .45f, order + 8, width: 2.6f, share: true);
            GameAudio.Action(GameAudio.Cue.GroundSlam, p.X);
            GameFeel.Shake(.26f, .2f);
            GameFeel.Blur(.08f);
            Landed("ground-hammer", MeleeHit(-HammerRadius, HammerRadius, HammerDepth, 1.4f, HitType.Down, 6f, sound: false, top: 1.2f));
        }

        /// 破城拳: the one in front takes the punch and flies; the wind of it pushes back the rest of the line.
        void SiegePunch()
        {
            float f = meleeFacing;
            int order = p.Body.SortingOrder + 10;
            var fist = p.Body.GroundPoint + new Vector3(f * 1.15f, 1.05f);
            FxClip.Play("punch-flash", fist, order, width: 1.1f, share: true);
            FxClip.Play("sonic-boom", p.Body.GroundPoint + new Vector3(f * (SiegeReach + SiegeWindReach) * .5f, 1f), order - 1,
                width: SiegeWindReach - SiegeReach + 1.2f, flip: f < 0f, share: true);
            GameFeel.Shake(.2f, .15f);
            int front = MeleeHit(-.1f, SiegeReach, .55f, 2.4f, HitType.Launch, 11f);
            int wind = MeleeHit(SiegeReach, SiegeWindReach, .5f, .6f, HitType.Heavy, 8f, .5f, sound: false);
            Landed("siege-punch", front + wind);
        }

        /// 崩天拳: one blow that breaks a boss's guard (its poise empties) and sends whatever it hits far away.
        void SkyBreaker()
        {
            float f = meleeFacing;
            var fist = p.Body.GroundPoint + new Vector3(f * 1.35f, 1.1f);
            int order = p.Body.SortingOrder + 10;
            FxClip.Play("wind-impact-heavy", fist + Vector3.right * f * .5f, order, width: 2.6f, flip: f < 0f, share: true);
            FxClip.Play("hit-crit", fist, order + 1, width: 1.5f, share: true);
            GameAudio.Action(GameAudio.Cue.ChargeImpact, p.X);
            GameFeel.Shake(.36f, .3f);
            GameFeel.Blur(.15f);
            Landed("sky-breaker", MeleeHit(-.1f, SkyReach, .6f, 5f, HitType.Launch, 16f, breakGuard: true));
        }

        void Landed(string punch, int hits)
        {
            LastPunch = punch;
            LastPunchHits = hits;
        }

        int MeleeHit(float from, float to, float depthRange, float power, HitType type, float knock, float proc = 1f,
            bool sound = true, float top = float.PositiveInfinity, bool breakGuard = false)
        {
            if (sound) GameAudio.Action(GameAudio.Cue.SwingHeavy, p.X);
            int hits = 0;
            foreach (var target in Enemy.AttackTargets.ToArray())
            {
                if (!target || !target.Alive || Mathf.Abs(target.Depth - p.Depth) > depthRange || target.Height > top) continue;
                float ahead = (target.X - p.X) * meleeFacing;
                if (ahead + target.halfWidth < from || ahead - target.halfWidth > to) continue;
                // the spins and 撼地锤's ring throw whoever is behind him backwards
                bool round = meleeMove is MeleeMove.Flare or MeleeMove.Circle or MeleeMove.Hammer;
                if (breakGuard) target.BreakGuard();
                var hit = DealMelee(target, power, type, knock, round && ahead < 0f ? -meleeFacing : meleeFacing, proc);
                if (hit.damage > 0) hits++;
            }
            return hits;
        }

        HitEvent DealMelee(Enemy target, float power, HitType type, float knock, float direction, float proc)
        {
            int baseDamage = Mathf.RoundToInt(p.Def.meleeDamage * power * meleePower);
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
            if (p)
            {
                p.Stats.RemoveSource(shoulderArmour);
                if (meleeMove == MeleeMove.Hammer) p.Body.height = 0f;
            }
            meleeMove = MeleeMove.None;
            meleeClip = meleeEffectClip = skyStrike = null;
        }

        internal void ResetMelee()
        {
            EndMelee();
            LastPunch = null;
            LastPunchHits = 0;
            if (p)
                foreach (var effect in p.GetComponentsInChildren<BuckMeleeEffect>(true)) Destroy(effect.gameObject);
        }
    }

    public partial class Enemy
    {
        /// 崩天拳 breaks guard: a boss's poise is gone before the blow lands, so the blow knocks it down.
        internal void BreakGuard()
        {
            if (isBoss && Alive) Poise = Mathf.Min(Poise, 1);
        }
    }
}
