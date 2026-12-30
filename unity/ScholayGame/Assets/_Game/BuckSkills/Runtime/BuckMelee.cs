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
        // 12-21 (主创 「Ta Tb 就按这版」): the Ta middles and ultimate are one heavy blow each, cast and done (cooldown on
        // cast); the Tb middles and ultimate only open a ComboStance (BuckKit) and each tap of K plays one segment here:
        //   托马斯 4 segments, a spin in place that hits all round; 大回环 4 segments, each spins him about 1.2 forward and drags
        //   what it hits along; 咏春寸拳 3 segments, two short close blows, then a held 寸劲 that breaks guard and sends far.
        // Damage is at skill level 1 against 巴克's 普攻 55: a middle ≈ 930 (普攻 3 s), an ultimate ≈ 1860 (6 s), × the skill
        // level's power taken when the move is cast (a stance takes it once, when it opens). No move picks an area: straight
        // ahead or a ring round him. These are absolute numbers (主创 12-21 整局难度 B): the 55 is CharacterDef's, which stays;
        // the 普攻's lower start (65 %) is SchoolGrowth's, on 普攻 hits only, so the moves keep today's damage and grow with
        // their school from there.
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
        internal const float SkyReach = 2.6f, SkyDepth = .75f;
        // × 巴克's 普攻 (55) per target at skill level 1
        internal const float HammerPower = 16.9f;                      // ≈ 930 to everyone in the ring
        internal const float SiegePower = 16.9f, SiegeWindPower = 4.2f; // ≈ 930 to the front, ≈ 230 to the line behind
        internal const float SkyPower = 33.8f;                         // ≈ 1860
        internal const float FlarePower = 1.41f;                       // 3 hits a segment × 4 segments ≈ 930
        internal const float CirclePower = 2.11f;                      // 2 hits a segment × 4 segments ≈ 930
        internal const float InchJabPower = 6f, InchFinishPower = 21.8f; // 330 + 330 + 1200 ≈ 1860
        internal const int FlareSegments = 4, CircleSegments = 4, InchSegments = 3;
        // 大回环: each segment spins him this far forward; a hit slides the enemy about as far (vx decays ×.0025 a second,
        // so a slide covers knock / 6: two hits of 3.6 ≈ 1.2)
        internal const float CircleTravel = 1.2f, CircleDrag = 3.6f;
        // 寸拳's last segment holds the pose before the blow this long (寸劲 gathering: gorilla-inch-coil)
        internal const float InchChargeSeconds = .45f;
        internal const float InchReach = 1.12f, InchFinishReach = 1.6f;
        readonly object shoulderArmour = new();
        CatchResult shoulderCatch;
        MeleeMove meleeMove;
        LayeredClip meleeClip, meleeEffectClip, skyStrike;
        // 主创 12-21「每段的动作都要独立有区别」: a Tb segment is drawn with SegmentMotions' clip for it (the art's, else these
        // stand-ins in turn), stretched over the move's own clip (meleeClip), which keeps the clock, the hits and the 寸劲 hold
        LayeredClip meleeShown;
        static readonly string[] FlareMotions = { "move-thomas-flare", "gorilla-knuckle-sweep", "move-giant-circle" };
        static readonly string[] CircleMotions = { "move-giant-circle", "move-thomas-flare", "gorilla-knuckle-sweep" };
        static readonly string[] InchMotions = { "gorilla-melee-1", "gorilla-melee-2", "move-inch-punch" };   // the 寸劲 last
        static string ComboGuide(MeleeMove m) => m switch {
            MeleeMove.Flare => "gorilla.tajriba.combo.a", MeleeMove.Circle => "gorilla.tajriba.combo.b",
            MeleeMove.Inch => "gorilla.tajriba.combo.ult", _ => null };
        /// Whose blow it is (游玩记录).
        static string MeleeGuide(MeleeMove m) => m switch {
            MeleeMove.Shoulder => RunSkillTuning.Shoulder, MeleeMove.Hammer => RunSkillTuning.GroundHammer, MeleeMove.Siege => RunSkillTuning.SiegePunch,
            MeleeMove.SkyWindup or MeleeMove.SkyStrike => RunSkillTuning.SkyBreaker, MeleeMove.Flip => "gorilla.tajriba.combo.core", _ => ComboGuide(m) };
        float meleeClock, meleeOriginX, meleeFacing;
        int meleeFrame;
        float meleePower = 1f;
        int meleeSegment, meleeHoldFrame = -1;   // the stance segment this round plays; a frame held longer (寸劲)
        float meleeHoldSeconds;

        internal bool MeleeActive => meleeMove != MeleeMove.None;
        /// The catch outcome of the last 铁山靠, for tests.
        internal CatchResult LastShoulder { get; private set; }
        /// For tests: the last heavy punch that landed its blow (撼地锤 / 破城拳 / 崩天拳 slug) and how many it hit.
        internal string LastPunch { get; private set; }
        internal int LastPunchHits { get; private set; }
        /// For tests: 崩天拳 is still winding up.
        internal bool SkyWindingUp => meleeMove == MeleeMove.SkyWindup;
        /// For tests: the stance segment (0-based) of the last 体术 round that reached its blow.
        internal int LastSegment { get; private set; } = -1;
        /// For tests: 寸拳's last segment is holding its 寸劲.
        internal bool InchCharging => meleeMove == MeleeMove.Inch && meleeHoldFrame >= 0 && meleeFrame == meleeHoldFrame;

        bool FinalSegment => meleeMove switch {
            MeleeMove.Flare => meleeSegment >= FlareSegments - 1, MeleeMove.Circle => meleeSegment >= CircleSegments - 1,
            MeleeMove.Inch => meleeSegment >= InchSegments - 1, _ => true };

        /// The level power a 体术 stance takes when it opens (BuckKit), passed back to each of its rounds.
        internal float ComboPower(string slug) => SkillPower(slug switch {
            "thomas-flare" => "gorilla.tajriba.combo.a", "giant-circle" => "gorilla.tajriba.combo.b",
            "inch-punch" => "gorilla.tajriba.combo.ult", _ => "gorilla.tajriba.combo.core" });

        /// segment / stancePower: a ComboStance round (BuckKit) says which segment it is and the power its stance took.
        internal bool TryStartMelee(string slug, int segment = 0, float stancePower = -1f)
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
            // the 体术 moves take no catch, but their damage grows with their level too (主创 12-21)
            string level = guide ?? next switch {
                MeleeMove.Flip => "gorilla.tajriba.combo.core", MeleeMove.Flare => "gorilla.tajriba.combo.a",
                MeleeMove.Circle => "gorilla.tajriba.combo.b", MeleeMove.Inch => "gorilla.tajriba.combo.ult", _ => null };
            meleePower = (stancePower > 0f ? stancePower : SkillPower(level)) * catchPower;
            if (next == MeleeMove.Shoulder) LastShoulder = shoulderCatch;
            if (next == MeleeMove.Shoulder && shoulderCatch != CatchResult.Plain)
            {
                p.Stats.AddFlags(ActorFlag.SuperArmor, shoulderArmour);
                if (shoulderCatch == CatchResult.Precise)
                    FxClip.Play("parry", p.Body.GroundPoint + new Vector3(p.Facing * .55f, 1.05f), p.Body.SortingOrder + 10,
                        width: 1.3f, flip: p.Facing < 0f, share: true);
                p.Say(shoulderCatch == CatchResult.Precise ? "精准接招 · 格开" : "攒劲 · 铁山靠");
            }
            rollPose = null;
            meleeMove = next;
            meleeClock = 0f;
            meleeFrame = 0;
            meleeOriginX = p.X;
            meleeFacing = p.Facing;
            meleeSegment = segment;
            meleeShown = next is MeleeMove.Flare or MeleeMove.Circle or MeleeMove.Inch
                ? SegmentMotions.Clip(p, ComboGuide(next), segment,
                    next == MeleeMove.Flare ? FlareMotions : next == MeleeMove.Circle ? CircleMotions : InchMotions)
                : null;
            meleeHoldFrame = -1;
            meleeHoldSeconds = 0f;
            if (next == MeleeMove.Inch && FinalSegment && meleeClip.impactFrame > 0)
            {   // the last 寸拳: the fist stays drawn in a moment, power gathering round it, then the blow
                meleeHoldFrame = meleeClip.impactFrame - 1;
                meleeHoldSeconds = InchChargeSeconds;
                FxClip.Play("cast-ranged", p.Body.GroundPoint + new Vector3(p.Facing * .45f, 1f), p.Body.SortingOrder + 9,
                    width: 1.1f, loop: true, duration: MeleeFrameStart(meleeClip.impactFrame), fade: .1f, follow: p.transform, share: true);
                GameAudio.Action(GameAudio.Cue.Magic, p.X, .6f);
            }
            else if (next == MeleeMove.Hammer)
            {   // 抬手蓄势: the fists go up and gather before the jump
                FxClip.Play("cast-ranged", p.Body.GroundPoint + new Vector3(0f, 1.5f), p.Body.SortingOrder + 9,
                    width: 1.3f, loop: true, duration: MeleeFrameStart(Mathf.Min(3, meleeClip.FrameCount)), fade: .1f, follow: p.transform, share: true);
            }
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
            if (MeleeActive && clip && meleeShown && meleeShown != clip)
            {
                float from = MeleeFrameStart(meleeFrame), to = MeleeFrameStart(meleeFrame + 1);
                frame = SegmentMotions.MapFrame(clip, meleeShown, meleeFrame, to > from ? (meleeClock - from) / (to - from) : 0f);
                clip = meleeShown;
            }
            if (MeleeActive && meleeMove == MeleeMove.Inch && meleeHoldSeconds > 0f)
            {   // the last 寸拳 gathers: the open hand measures the distance, the fist sinks to the hip, down to the blow's own frame
                float blow = MeleeFrameStart(meleeClip.impactFrame);
                var coil = meleeClock < blow ? p.assets.Clip("gorilla-inch-coil") : null;
                if (coil) { clip = coil; frame = Mathf.Min(coil.FrameCount - 1, (int)(meleeClock / blow * coil.FrameCount)); }
            }
            if (MeleeActive && FromGuard) { clip = guardIn; frame = guardIn.FrameCount - 1; }
            return MeleeActive && clip;
        }

        float MeleeFrameStart(int frame)
        {
            float t = 0f;
            for (int i = 0; i < frame; i++) t += meleeClip.frameSeconds[i];
            return frame > meleeHoldFrame && meleeHoldFrame >= 0 ? t + meleeHoldSeconds : t;
        }

        internal void TickMelee(float dt, bool skillHeld, bool meleePressed)
        {
            RollWheel();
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
            else if (meleeMove == MeleeMove.Circle)
            {   // 大回环: each segment spins him forward the whole round, evenly, so he does not stop between two segments
                float t = Mathf.InverseLerp(0f, MeleeFrameStart(meleeClip.FrameCount), meleeClock);
                p.Body.x = Mathf.Clamp(meleeOriginX + meleeFacing * CircleTravel * t, p.minX, p.maxX);
            }
            else if (meleeMove == MeleeMove.Siege)
            {   // the step in under the punch
                float t = Mathf.InverseLerp(MeleeFrameStart(1), MeleeFrameStart(meleeClip.impactFrame), meleeClock);
                p.Body.x = Mathf.Clamp(meleeOriginX + meleeFacing * Mathf.SmoothStep(0f, SiegeStep, t), p.minX, p.maxX);
            }
            RollWheel();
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
            var rolled = meleeMove == MeleeMove.Circle && !FinalSegment ? meleeShown : null;
            EndMelee();
            rollPose = rolled;
            rollPoseUntil = Time.time + RollPoseSeconds;
        }

        /// 大回环 between two segments: he stays in the pose he is turning through for a moment, so the next K press goes on from
        /// it instead of from a frame of standing up straight.
        bool RollPose(out LayeredClip clip, out int frame)
        {
            clip = rollPose;
            frame = clip ? clip.FrameCount - 1 : 0;
            return clip && Time.time < rollPoseUntil && p.State == PlayerState.Free && p.Body.height <= 0f;
        }
        LayeredClip rollPose;
        float rollPoseUntil;
        const float RollPoseSeconds = .1f;

        void EnterMeleeFrame()
        {
            if (meleeMove == MeleeMove.Flare && (meleeFrame == 1 || meleeFrame == 3 || meleeFrame == 5))
            {   // 托马斯: three sweeps all round him a segment; only the last segment's last sweep knocks down (the earlier
                // ones keep the ring standing for the next segment)
                BreakWind(meleeFrame == 1, meleeFrame == 5);
                bool down = meleeFrame == 5 && FinalSegment;
                int hits = MeleeHit(-1.42f, 1.42f, .56f, FlarePower, down ? HitType.Down : HitType.Light, down ? 4f : .35f, 1f / 3f);
                if (meleeFrame == 5) Landed("thomas-flare", hits);
                return;
            }
            if (meleeMove == MeleeMove.Circle && (meleeFrame == 2 || meleeFrame == 4))
            {   // 大回环: what it hits slides forward with him; the last segment's last hit throws it up
                BreakWind(meleeFrame == 2, meleeFrame == 4);
                bool launch = meleeFrame == 4 && FinalSegment;
                int hits = MeleeHit(-.97f, 1.43f, .64f, CirclePower, launch ? HitType.Launch : HitType.Light, launch ? 5f : CircleDrag, .5f);
                if (meleeFrame == 4) Landed("giant-circle", hits);
                return;
            }
            if (meleeMove == MeleeMove.Shoulder && meleeFrame == 2)   // the back foot shoves off
                FxBurst.Play("fist-step", p.Body.GroundPoint - Vector3.right * meleeFacing * .35f, p.Body.SortingOrder - 1, meleeFacing < 0f, share: true);
            if (meleeFrame != meleeClip.impactFrame) return;
            switch (meleeMove)
            {
                case MeleeMove.Shoulder:
                    FxBurst.Play("buck-shoulder", p.Body.GroundPoint + new Vector3(meleeFacing * .55f, .67f), p.Body.SortingOrder + 6, meleeFacing < 0f, share: true);
                    GameFeel.Shake(.08f, .1f);
                    if (MeleeHit(-Mathf.Abs(p.X - meleeOriginX) - .1f, 1.18f, .56f, 1.2f, HitType.Down,
                        shoulderCatch == CatchResult.Precise ? ShoulderPreciseKnock : shoulderCatch == CatchResult.Tanked ? ShoulderTankedKnock : ShoulderKnock) > 0)
                        GameAudio.Action(GameAudio.Cue.ShoulderHit, p.X);
                    break;
                case MeleeMove.Flip:
                    FxBurst.Play("buck-heel", p.Body.GroundPoint + Vector3.right * meleeFacing * 1.05f, p.Body.SortingOrder + 6, meleeFacing < 0f, share: true);   // where the heel lands on the floor in frame 9 of the 12-08 art
                    // the old art hit when the flip had carried him .92; the 12-08 heel lands later and further on (1.12 in the open,
                    // less against a wall): the window steps back by what he really went past .92, so it covers the same floor
                    float past = Mathf.Max(0f, Mathf.Abs(p.X - meleeOriginX) - .92f);
                    MeleeHit(-.22f - past, 1.5f - past, .52f, 1f, HitType.Down, 4.6f);
                    break;
                case MeleeMove.Inch: InchPunch(); break;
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
            SkillMoments.Release(p, RunSkillTuning.GroundHammer, new Vector2(p.X, p.Depth));   // 出手时刻 (美术的特效接口)
            FxClip.Play("stamp-ring", ground, order - 2, width: HammerRadius * 2.1f, squash: DepthBody.DepthToScreen, share: true);
            FxClip.Play("rock-impact", ground + Vector3.right * p.Facing * .45f, order + 8, width: 2.6f, share: true);
            GameAudio.Action(GameAudio.Cue.GroundSlam, p.X);
            GameFeel.Shake(.26f, .2f);
            GameFeel.Blur(.08f);
            Landed("ground-hammer", MeleeHit(-HammerRadius, HammerRadius, HammerDepth, HammerPower, HitType.Down, 6f, sound: false, top: 1.2f));
        }

        /// 破城拳: the one in front takes the punch and flies; the wind of it pushes back the rest of the line.
        void SiegePunch()
        {
            float f = meleeFacing;
            int order = p.Body.SortingOrder + 10;
            var fist = p.Body.GroundPoint + new Vector3(f * 1.15f, 1.05f);
            SkillMoments.Release(p, RunSkillTuning.SiegePunch);   // 出手时刻 (美术的特效接口)
            FxClip.Play("punch-flash", fist, order, width: 1.1f, share: true);
            FxClip.Play("sonic-boom", p.Body.GroundPoint + new Vector3(f * (SiegeReach + SiegeWindReach) * .5f, 1f), order - 1,
                width: SiegeWindReach - SiegeReach + 1.2f, flip: f < 0f, share: true);
            GameFeel.Shake(.2f, .15f);
            int front = MeleeHit(-.1f, SiegeReach, .55f, SiegePower, HitType.Launch, 11f);
            int wind = MeleeHit(SiegeReach, SiegeWindReach, .5f, SiegeWindPower, HitType.Heavy, 8f, .5f, sound: false);
            Landed("siege-punch", front + wind);
        }

        /// 崩天拳: one blow into the group in front: it breaks guard (a boss's poise empties) and sends whatever it hits far away.
        void SkyBreaker()
        {
            float f = meleeFacing;
            var fist = p.Body.GroundPoint + new Vector3(f * 1.35f, 1.1f);
            SkillMoments.Release(p, RunSkillTuning.SkyBreaker);   // 出手时刻 (美术的特效接口)
            int order = p.Body.SortingOrder + 10;
            FxClip.Play("wind-impact-heavy", fist + Vector3.right * f * .5f, order, width: 2.6f, flip: f < 0f, share: true);
            FxClip.Play("hit-crit", fist, order + 1, width: 1.5f, share: true);
            GameAudio.Action(GameAudio.Cue.ChargeImpact, p.X);
            GameFeel.Shake(.36f, .3f);
            GameFeel.Blur(.15f);
            Landed("sky-breaker", MeleeHit(-.1f, SkyReach, SkyDepth, SkyPower, HitType.Launch, 36f, breakGuard: true));
        }

        /// 咏春寸拳: the first two segments are short close blows that leave the enemy in reach; the last breaks guard and
        /// sends whatever is close in front far away.
        void InchPunch()
        {
            MeleeFxAt(1.07f, .62f);
            if (!FinalSegment)
            {
                Landed("inch-punch", MeleeHit(-.08f, InchReach, .4f, InchJabPower, HitType.Heavy, .6f));
                return;
            }
            float f = meleeFacing;
            var fist = p.Body.GroundPoint + new Vector3(f * 1.1f, 1f);
            int order = p.Body.SortingOrder + 10;
            FxClip.Play("wind-impact-heavy", fist + Vector3.right * f * .4f, order, width: 2.2f, flip: f < 0f, share: true);
            FxClip.Play("hit-crit", fist, order + 1, width: 1.3f, share: true);
            GameAudio.Action(GameAudio.Cue.ChargeImpact, p.X);
            GameFeel.Shake(.3f, .25f);
            GameFeel.Blur(.12f);
            Landed("inch-punch", MeleeHit(-.08f, InchFinishReach, .55f, InchFinishPower, HitType.Launch, 36f, breakGuard: true));
        }

        void Landed(string punch, int hits)
        {
            LastPunch = punch;
            LastPunchHits = hits;
            LastSegment = meleeMove is MeleeMove.Flare or MeleeMove.Circle or MeleeMove.Inch ? meleeSegment : -1;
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
                // (大回环 drags everything it hits forward instead)
                bool round = meleeMove is MeleeMove.Flare or MeleeMove.Hammer;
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
                attacker = p, owner = p, source = DamageSource.Skill, procCoef = proc, move = MeleeGuide(meleeMove),
                min = baseDamage, max = baseDamage,
                reaction = new HitInfo
                {
                    type = type, dirX = direction, knock = knock, shake = type == HitType.Light ? .045f : .13f,
                    point = target.Center, meleeStyle = MeleeStyle.Fist, meleeFinisher = type != HitType.Light
                }
            }, target);
        }

        /// 托马斯 / 大回环 (主创 12-21「到时候把拳风 腿风 搞的夸张点」): red Tajriba wind cut from each move's own video.
        /// The first sweep of a segment sets the wind going round him for the rest of the segment; every sweep flashes red
        /// light; the segments grow, and the last one ends in its burst, a heavier shake and dust thrown both ways.
        void BreakWind(bool first, bool last)
        {
            bool flare = meleeMove == MeleeMove.Flare;
            int segments = flare ? FlareSegments : CircleSegments;
            float grow = Mathf.Lerp(.85f, 1.2f, segments > 1 ? meleeSegment / (float)(segments - 1) : 1f);
            var ground = p.Body.GroundPoint;
            int order = p.Body.SortingOrder;
            float f = meleeFacing;
            if (first)
            {
                float left = MeleeFrameStart(meleeClip.FrameCount) - MeleeFrameStart(meleeFrame);
                // the arcs sit well below the video's centre, which is the clip's pivot: lift it so they ring his hips
                float w = 4.4f * grow;
                if (flare)
                    FxClip.Play("buck-thomas-arc", ground + new Vector3(0f, .5f + .31f * w), order + 6, width: w,
                        loop: true, duration: left, fade: .12f, follow: p.transform, light: .9f * grow, share: true);
                else
                {   // the wheel rolls over the floor with him inside it (RollWheel): the clip is one roll across its frame,
                    // twelve frames a segment, the ring .212 of the frame wide of the left edge at first and .1453 further each segment
                    const int Frames = 12;
                    if (wheel) Destroy(wheel.gameObject);   // the last segment's, still rolling: never two rings on him
                    wheelSegment = Mathf.Min(meleeSegment, 3);
                    wheelWidth = 6.6f * grow;
                    wheelFrom = Time.time;
                    wheelSeconds = left + (FinalSegment ? 0f : MeleeFrameStart(meleeFrame));   // on into the next segment, so the wheel does not blink out
                    wheel = FxClip.Play("buck-circle-wheel", ground, order - 1,   // behind him: the white core stays off his face
                        width: wheelWidth, flip: f < 0f, first: wheelSegment * Frames, stopAt: wheelSegment * Frames + Frames - 1,
                        seconds: wheelSeconds, fade: .1f, share: true);
                    RollWheel();
                    // its light by hand: the clip's own would reach as far as its whole wide frame
                    SkillFx.Flash(ground + new Vector3(f * .1f, 1f), new Color(1f, .23f, .23f), 3f * grow, .9f * grow, .35f, share: true);
                }
            }
            GameFeel.Shake(.05f + .04f * meleeSegment, .1f);
            if (!last || !FinalSegment) return;
            Vector3 at = flare ? ground + new Vector3(0f, .35f) : ground + new Vector3(f * .9f, 0f);
            FxClip.Play(flare ? "buck-thomas-burst" : "buck-circle-burst", at, order + 7, width: flare ? 4.2f : 2.5f, flip: f < 0f,
                fade: .3f, light: 1.6f, share: true);
            FxClip.Play("land-dust", ground + new Vector3(-1.1f, 0f), order - 1, width: 1.6f, flip: true, share: true);
            FxClip.Play("land-dust", ground + new Vector3(1.1f, 0f), order - 1, width: 1.6f, share: true);
            GameFeel.Shake(.24f, .22f);
        }

        FxParticle wheel;
        int wheelSegment;
        float wheelWidth, wheelFrom, wheelSeconds;

        /// Keeps the middle of 大回环's ring on him: the ring crosses its clip evenly while he starts and stops softly.
        void RollWheel()
        {
            if (!wheel) return;
            float ring = .212f + .1453f * (wheelSegment + Mathf.Clamp01((Time.time - wheelFrom) / wheelSeconds)) - .5f;
            var at = p.Body.GroundPoint;
            wheel.transform.position = new Vector3(at.x + meleeFacing * (WheelAhead - ring * wheelWidth), at.y, wheel.transform.position.z);
        }
        const float WheelAhead = .08f;   // his drawn middle, a little ahead of his feet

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
            meleeClip = meleeEffectClip = skyStrike = meleeShown = null;
            meleeHoldFrame = -1;
            meleeHoldSeconds = 0f;
        }

        internal void ResetMelee()
        {
            EndMelee();
            LastPunch = null;
            LastPunchHits = 0;
            LastSegment = -1;
            if (p)
                foreach (var effect in p.GetComponentsInChildren<BuckMeleeEffect>(true)) Destroy(effect.gameObject);
        }
    }

    public partial class Enemy
    {
        /// 崩天拳 breaks guard: a boss's poise is gone before the blow lands, so the blow knocks it down.
        internal void BreakGuard()
        {
            if (!isBoss || !Alive) return;
            if (BossBaseline) BreakerHit();   // 主创 12-21: no poise breaks; the blow hurts a boss ×1.5 instead
            else Poise = Mathf.Min(Poise, 1);
        }
    }
}
