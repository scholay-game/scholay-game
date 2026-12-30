using UnityEngine;

namespace ScholayGame
{
    /// How the last 长按 K ended (PlayerController.LastCatch): let go untouched, let go after taking a blow, or a blow
    /// caught in the window.
    internal enum CatchResult { None, Plain, Tanked, Precise }

    // 长按 K 接招 (planning/四角色主流派局内成长.md「长按 K：接招」; 0.2.0 M2, third PR). Holding K past HoldMeleeSeconds cuts
    // the swing the press started and takes a stance: the hero stands braced, turning but not walking, while K stays
    // down. Three outcomes:
    //   精准   a blow in the stance's first CatchWindow seconds does no damage; the hero turns to the attacker and casts
    //          the technique core (slot 5) on the next frame, CatchPrecisePower times as strong.
    //   硬扛   a later blow lands at (1 - CatchCut) of its damage without staggering (super armour) and builds 攒劲, at
    //          most CatchChargeMax levels; letting go casts the core 1 + CatchChargePower per level as strong.
    //   没挨打 letting go casts the plain core.
    // The window counts from the stance, not from the press, so a K tap stays a plain swing and never parries: a perfect
    // catch means pressing K about HoldMeleeSeconds to HoldMeleeSeconds + CatchWindow before the blow (0.22-0.37 s by
    // default). Jumping, the back-hop or dodge, J, a skill key, or anything that takes the hero out of the stance (a
    // grab, a freeze) ends it without casting. The kits take the bonus once, when the cast starts (TakeCatchPower),
    // where they scale the move by its level; M3's own 接招 moves read LastCatch for their three versions. A LAN guest's
    // hold of K and the blows it takes are judged on the host; the pose and the bar over the head show the stance on
    // every screen.
    public partial class PlayerController
    {
        // the first-pass numbers of the version plan (第六节), tunable in the developer panel (input.catch, input.catchCut)
        internal static float CatchWindow = .15f, CatchCut = .5f;
        internal const int CatchChargeMax = 1;
        internal const float CatchPrecisePower = 2f, CatchChargePower = .5f;
        const float CatchBonusSeconds = .5f;   // a bonus no cast took by then (the cast was refused) is dropped
        const float CatchGuardSeconds = .35f;  // after a precise catch the rest of that combo does not land either

        float catchFrom = -1f, catchGuardUntil = float.NegativeInfinity;
        int catchCharge;
        bool counterPending;
        float catchBonus = 1f, catchBonusUntil;
        string catchBonusGuide;

        internal bool InCatchStance => catchFrom >= 0f;
        /// Held where it stands though its state is free: braced in 接招, standing in the 老爷车, or steering a landing
        /// mark. The arrows only turn it. Co-op guests are told, so they do not walk their own copy ahead (ActorFrame.rooted).
        internal bool Rooted => InCatchStance || Fishing || FunFishing.Holds(this) || RhinoMachines.StandsOnVehicle(this) || OnSaddle || (Kit != null && Kit.Rooted);
        /// 攒劲 built in the stance so far.
        internal int CatchCharge => catchCharge;
        /// The stance is inside its precise window.
        internal bool CatchPreciseNow => InCatchStance && Time.time - catchFrom <= PreciseWindow;
        /// CatchWindow, or a worn piece's wider one.
        internal float PreciseWindow => Mathf.Max(CatchWindow, GearAdds("window"));
        internal CatchResult LastCatch { get; private set; }
        /// Who struck the last blow the stance caught (精准): 爆炸符 sends its talisman back onto them.
        internal ICombatant CatchAttacker { get; private set; }
        internal int PreciseCatches { get; private set; }
        internal int TankedBlows { get; private set; }
        /// Times a kit's technique core took a 接招 bonus (TakeCatchPower).
        internal int CatchBonusesTaken { get; private set; }

        /// The power a release with this outcome adds to the technique core.
        internal static float CatchPower(CatchResult result, int charge) => result switch
        {
            CatchResult.Precise => CatchPrecisePower,
            CatchResult.Tanked => 1f + CatchChargePower * Mathf.Clamp(charge, 0, CatchChargeMax),
            _ => 1f
        };

        /// What a blow landing `age` seconds into the stance does (精准 inside the window, else 硬扛).
        internal static CatchResult CatchOutcome(float age, float window = 0f) => age >= 0f && age <= Mathf.Max(CatchWindow, window) ? CatchResult.Precise : CatchResult.Tanked;

        /// K was held long enough and the technique core can start: the swing gives way to the stance.
        void BeginCatch()
        {
            TakeBackOpening(true);
            catchFrom = Time.time;
            catchCharge = 0;
        }

        /// Leave the stance without casting. The held K is spent: letting it go does nothing, a new press starts over.
        void DropCatch()
        {
            catchFrom = -1f;
            catchCharge = 0;
            meleeHeldFrom = -1f;
            holdArmed = false;
        }

        /// Every frame: the stance ends when something else took the hero (a grab, a freeze, a cast, a vehicle seat).
        void CheckCatchStance()
        {
            if (InCatchStance && (State != PlayerState.Free || !IsAlive || CastingSkill != null || Stats.Has(ActorFlag.Frozen) ||
                !ReadsUniversalInputs || HoldMeleeClaimed))
                DropCatch();
        }

        /// The stance's frame in the Free state: braced on the swing's wind-up pose, turning toward the stick, not walking.
        void HoldCatchPose(Vector2 move)
        {
            if (Mathf.Abs(move.x) > .2f) facing = Mathf.Sign(move.x);
            Moving = false;
            moveTime = 0f;
            if (Kit?.CatchPose(Time.time - catchFrom) is { clip: { } stance } pose)
            {   // the move's own guard (M3): 犀角顶 lowers the horn, 侧身挑弓 turns side-on behind the bow
                showWeapon = false;
                Frame(stance, Mathf.Clamp(pose.frame, 0, stance.FrameCount - 1));
                return;
            }
            showWeapon = MeleeShowsWeapon;
            Frame(MeleeClip(0), 0);
        }

        /// A blow on the stance (TakeHit). True when it was caught (精准, or the guard right after one): no damage, and
        /// the counter goes off on the hero's next frame. A blow taken in the stance (硬扛) comes back smaller with
        /// `braced` set, so the hero keeps standing.
        bool CatchBlow(ref int damage, float fromX, ICombatant attacker, out bool braced)
        {
            braced = false;
            if (Time.time < catchGuardUntil) return true;
            if (!InCatchStance || damage <= 0) return false;
            CatchAttacker = attacker;
            float side = fromX - body.x;
            if (Mathf.Abs(side) > .01f) facing = Mathf.Sign(side);   // the counter goes back at whoever struck
            var spark = Center + Vector3.right * facing * .42f;
            if (CatchOutcome(Time.time - catchFrom, PreciseWindow) == CatchResult.Precise)
            {
                DropCatch();
                counterPending = true;
                catchGuardUntil = Time.time + CatchGuardSeconds;
                PreciseCatches++;
                GearCaught(true);
                Haptics.For(this, Buzz.Catch);
                FxClip.Play("hit-crit", spark, body.SortingOrder + 9, width: 1.5f, share: true);
                GameAudio.Action(GameAudio.Cue.Block, body.x, 1.25f);
                return true;
            }
            damage = Mathf.Max(1, Mathf.RoundToInt(damage * (1f - CatchCut)));
            TankedBlows++;
            GearCaught(false);
            braced = true;
            FxClip.Play("shield-hit", spark, body.SortingOrder + 9, width: 1.4f, tint: CastBarColor, seconds: .3f, share: true);
            GameAudio.Action(GameAudio.Cue.Block, body.x, .9f);
            if (catchCharge < CatchChargeMax) catchCharge++;   // the bar over the head lights the 攒劲 lamp
            return false;
        }

        /// The technique core is about to be pressed with this outcome: the kit casting it takes the bonus once.
        void ArmCatchBonus(CatchResult result, int charge)
        {
            LastCatch = result;
            var skill = TriggerSkill(TechniqueSlot);
            catchBonus = CatchPower(result, charge);
            catchBonusGuide = skill != null && catchBonus != 1f ? SkillCastTimings.GuideId(Def.id, skill) : null;
            catchBonusUntil = Time.time + CatchBonusSeconds;
        }

        /// Kits with 接招 versions (M3): how the 长按 K that cast `guideId` now ended, and its bonus, taken once as
        /// TakeCatchPower takes it. A cast that no 长按 K armed (a plain let-go, a key, a test) counts as Plain.
        internal CatchResult TakeCatch(string guideId, out float power)
        {
            bool armed = catchBonusGuide != null && guideId == catchBonusGuide && Time.time <= catchBonusUntil;
            power = TakeCatchPower(guideId);
            return armed ? LastCatch : CatchResult.Plain;
        }

        /// Kits: the 接招 bonus for the move `guideId` starting now (1 for any other move, or once it was taken).
        internal float TakeCatchPower(string guideId)
        {
            if (catchBonusGuide == null || guideId != catchBonusGuide || Time.time > catchBonusUntil) return 1f;
            float power = catchBonus;
            catchBonusGuide = null;
            catchBonus = 1f;
            CatchBonusesTaken++;
            return power;
        }
    }
}
