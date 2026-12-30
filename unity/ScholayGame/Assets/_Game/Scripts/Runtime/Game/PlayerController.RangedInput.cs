using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    public partial class PlayerController
    {
        public const float RangedHoldThreshold = .22f;
        public const float RangedFullChargeTime = .75f;   // the scale power, lamps and pictures are written on; each hero's own seconds are ChargeSeconds
        float chargeRestUntil = float.NegativeInfinity;
        /// The charge counts from here: the press, or the end of the rest after the last charged shot (issue 431). Held through
        /// the rest it starts charging by itself; let go before that it is a plain shot.
        float ChargeFrom => Mathf.Max(rangedPressedAt, chargeRestUntil);
        /// How long J has charged, on RangedFullChargeTime's scale: the threshold is the same for all, the rest is stretched to the hero's own time.
        float ChargeHeld
        {
            get
            {
                float held = Time.time - ChargeFrom;
                return held <= RangedHoldThreshold ? held : RangedHoldThreshold + (held - RangedHoldThreshold) *
                    (RangedFullChargeTime - RangedHoldThreshold) / Mathf.Max(.05f, ChargeSeconds - RangedHoldThreshold);
            }
        }
        const float RangedBufferTime = .42f;
        readonly Queue<(float power, float expiry, bool empty, bool airborne, Vector2? bowTarget)> rangedReleases = new();
        bool rangedHeld, pressedEmpty, sampledFire;
        float rangedPressedAt, activeRangedPower = 1f;
        LayeredClip chargeWalk, farChargeWalk;
        public float LastRangedPower { get; private set; } = 1f;
        bool CanAcceptRangedInput => Def != null && Hp > 0 &&
            State is PlayerState.Free or PlayerState.Air or PlayerState.Attack or PlayerState.Reload or PlayerState.Punch;
        public bool IsChargingRanged => rangedHeld && !pressedEmpty && CanAcceptRangedInput && ChargeUnlocked &&
            Time.time - ChargeFrom >= RangedHoldThreshold;

        /// When a hold turned into a charge.
        internal float ChargeShownAt => ChargeFrom + RangedHoldThreshold;

        /// 长按 J charges only once its route core is learned (the lead, 2026-12-11: 没学习之前是用不了的); before that a
        /// held J is just a shot on release. Outside a run (no growth) RunSkillLevel is 1, so the camp trial charges.
        internal bool ChargeUnlocked => Def != null && RunSkillLevel(PracticeSkillBook.GuideId(Def.id, ChargeSlot, 0)) > 0;

        /// A back-hop no longer carries a ranged shot on the skill row (the lead, 2026-12-11: L then J out-hit the J+L
        /// skill it was meant to lead up to). The hop-and-shoot is the learned J+L; the old item pages keep it.
        bool BackHopShotAllowed => !UsesUniversalInputs;
        public float RangedChargeProgress
        {
            get
            {
                if (IsChargingRanged) return Mathf.Clamp01(ChargeHeld / RangedFullChargeTime);
                if (Kit is BuckKit buck && buck.Combat) return buck.Combat.RangedChargeProgress;
                return -1f;
            }
        }

        /// The charge as it is drawn on the hero (here and on every guest's screen): 架挡's loaded shot keeps the full charge's light.
        internal float ChargeShown => BraceLoaded ? ChargeFeedback.Kept : RangedChargeProgress;

        public void QueueRangedEdge(bool pressed)
        {
            if (Kit is WizardKit beast && beast.Practice && beast.Practice.TakesFire(pressed)) return;   // 木之灵: J is only held
            if (CastingSkill != null || TryGetComponent<RhinoMachines>(out var machine) && machine.AimingDetonation) return;
            if (RhinoMachines.TruckTrigger(this, pressed)) return;   // standing in the 酸液飞弹车: its launcher
            if (RhinoGatling.FireEdge(this, pressed)) return;
            if (TryGetComponent<FireSupply>(out var fireSupply) && fireSupply.FireEdge(pressed)) { if (!fireSupply.HoldRepeats) TapBuffCharge(pressed); return; }
            if (rhinoStrikes && rhinoStrikes.ConsumeFire(pressed)) return;
            if (pressed && TryCombatCommand('J')) return;
            if (Kit is BuckKit buck && buck.Combat && buck.Combat.FireEdge(pressed)) return;
            if (Kit is YamiKit { Practice: { } forms } && forms.FormFire(pressed)) return;   // J in one of 雅美's beasts
            if (rhinoRapid && rhinoRapid.FireEdge(pressed)) return;
            if (pressed == rangedHeld) return;
            if (pressed)
            {
                if (!CanAcceptRangedInput || State == PlayerState.Air && backHopping && !BackHopShotAllowed) return;
                rangedHeld = true;
                rangedPressedAt = Time.time;
                pressedEmpty = !Brawler && !Def.Unlimited && Ammo <= 0;
                return;
            }
            ReleaseRanged(false);
        }

        void ReleaseRanged(bool chargedOnly)
        {
            rangedHeld = false;
            float duration = ChargeHeld;
            bool charge = ChargeUnlocked;
            if (chargedOnly && (duration < RangedHoldThreshold || !charge)) return;
            float power = charge ? ChargedPower(duration) : 1f;
            Vector2? bowTarget = (Kit as YamiKit)?.ReleaseBowAim(power);
            if (!CanAcceptRangedInput || rangedReleases.Count >= 2) return;
            rangedReleases.Enqueue((power, Time.time + RangedBufferTime, pressedEmpty, State == PlayerState.Air, bowTarget));
        }

        /// While a tap buff lasts, a J tap fires the buff (the buff itself saw the edge) and holding J still charges
        /// the normal shot: only a release after the hold threshold lets the charged shot go. With 连点辅助 holding
        /// J taps for the player instead, so nothing charges.
        void TapBuffCharge(bool pressed)
        {
            if (pressed)
            {
                rangedHeld = !TapAssist && CanAcceptRangedInput;
                rangedPressedAt = Time.time;
                pressedEmpty = rangedHeld && !Brawler && !Def.Unlimited && Ammo <= 0;
                return;
            }
            if (rangedHeld) ReleaseRanged(true);
        }

        public void CancelRangedInput()
        {
            rangedHeld = false;
            if (Kit is YamiKit yami) yami.ClearBowAim();
            if (view) view.SetCharge(-1f);
            rangedReleases.Clear();
            sampledFire = autoFire;
            autoFirePress = false;
            airFireQueued = false;
        }

        internal void ClearHeldAttack()
        {
            if (TryGetComponent<RhinoMachines>(out var machine)) machine.CancelDetonationAim();
            ResetCombatCommands();
            RhinoGatling.Withdraw(this);
            CancelRangedInput();
            if (Kit is WizardKit beast && beast.Practice) beast.Practice.TakesFire(false);
            if (rhinoRapid) rhinoRapid.FireEdge(false);
            if (TryGetComponent<FireSupply>(out var fireSupply)) fireSupply.FireEdge(false);
            if (Kit is BuckKit buck && buck.Combat) buck.Combat.ClearHeld();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused && (LanSeat < 0 || LanSeat == LanSession.LocalSeat))
            {
                ClearHeldAttack();
            }
        }

        internal bool FireButtonHeld => autoFire || keyboardEnabled && KeyBinds.Held(GameKey.Fire);

        void SampleRangedInput()
        {
            if (LanSeat >= 0 && LanSession.InGame) return; // The host receives ordered edges directly for every seat.
            bool held = FireButtonHeld;
            bool pressed = autoFirePress || keyboardEnabled && KeyBinds.Down(GameKey.Fire);
            if (pressed || (autoFire && !sampledFire)) QueueRangedEdge(true);
            if (!held && (sampledFire || pressed)) QueueRangedEdge(false);
            sampledFire = held;
        }

        void ConsumeRangedRelease(Vector2 move)
        {
            if (State == PlayerState.Reload && IsChargingRanged && Ammo > 0)
            {
                ReloadMoving = false;
                State = PlayerState.Free;
            }
            while (rangedReleases.Count > 0 && rangedReleases.Peek().expiry < Time.time) rangedReleases.Dequeue();
            if (rangedReleases.Count == 0) return;
            var release = rangedReleases.Peek();
            if (release.airborne && State != PlayerState.Air) { rangedReleases.Dequeue(); return; }
            var relay = (Kit as BuckKit)?.Combat;
            if (relay && relay.WaitingForRelay) return;
            bool dryPress = release.empty && !(relay && relay.RecentlyReceivedShell(RangedBufferTime));
            if (!Brawler && (dryPress || (!Def.Unlimited && Ammo <= 0)))
            {
                rangedReleases.Dequeue();
                if (Ammo > 0 || Reloading) return;
                if (State == PlayerState.Air) { DryFire(); reloadOnLand = true; }
                else StartReload(move.sqrMagnitude > .04f);
                return;
            }
            var brace = release.empty ? null : LoadedBrace;
            if (brace != null)
            {   // 架挡: whatever the press was, it leaves fully charged
                release.power = ChargedPower(RangedFullChargeTime);
                release.bowTarget ??= (Kit as YamiKit)?.ReleaseBowAim(release.power);
            }
            if (State == PlayerState.Air && release.power <= 1f && !Brawler && !backHopping && body.height < MinAirShotHeight) return;
            if (release.bowTarget is Vector2 target)
            {
                if (Mathf.Abs(target.x - body.x) > .1f) facing = Mathf.Sign(target.x - body.x);
                move = Vector2.zero;
            }
            bool movingShot = move.sqrMagnitude > .04f && !Brawler && c.walkShoot;
            if (Mathf.Abs(move.x) > .2f) facing = Mathf.Sign(move.x);
            walkingShot = movingShot;
            if (TryAttack(release.empty ? 1f : release.power, release.bowTarget))
            {
                rangedReleases.Dequeue();
                if (brace != null) SpendBrace(brace);   // no rest after it: he held nothing
                else if (!release.empty && release.power > 1f) chargeRestUntil = Time.time + Def.chargeRest;
            }
            else walkingShot = false;
        }

        bool ShowGroundRangedPose(float dt, Vector2 move)
        {
            if (!IsChargingRanged) return false;
            WalkAndAim(dt, move, false);
            if (walkingShot)
            {
                var gait = NextThrowFarHand && farChargeWalk ? farChargeWalk : chargeWalk;
                if (!gait) gait = Brawler || Def.ThrowsBall ? c.walk : c.walkShoot;
                if (!gait) return ShowRangedHoldPose(false);
                Armed = true;
                showWeapon = !Brawler;
                sheathe = SheatheSeconds;
                anim.Play(gait);
                anim.Tick(dt);
                return true;
            }
            return ShowRangedHoldPose(false, walkingShot);
        }

        bool ShowRangedHoldPose(bool airborne, bool moving = false)
        {
            if (!IsChargingRanged) return false;
            LayeredClip clip;
            if (Brawler) clip = c.punch2;
            else if (airborne)
            {
                clip = backHopping ? c.backHopShot : c.airShot;
                if (Def.ThrowsBall) clip = ThrowClip(clip, backHopping ? farHopThrow : farJumpThrow);
            }
            else if (moving && c.walkFire) clip = Def.ThrowsBall ? ThrowClip(c.walkFire, farWalkThrow) : c.walkFire;
            else if (ShellLoading) clip = c.armedIdle;
            else clip = Def.ThrowsBall ? (batCharge ? batCharge : ThrowClip(c.shoot, farStandThrow)) : c.shoot;
            if (!airborne && !moving && OwnChargeHold is { } held && held) clip = held;
            if (!clip) return false;
            var brace = !airborne && !moving && !ShellReloadPending ? DoubleBarrelArt("gorilla-double-charge") : null;
            int pose = clip.chargeHoldFrame;
            if (clip.id == "zebra-charge-hold") pose = clip.FrameAt(Mathf.Repeat(Time.time, ClipPlayer.Cycle(clip)));
            // 打铁花: she pulls the balls out one by one while J is held, then holds them up
            if (clip == batCharge) pose = Mathf.Min(clip.FrameCount - 1, Mathf.FloorToInt(RangedChargeProgress * clip.FrameCount));
            if (pose < 0)
            {
                if (Brawler) pose = Mathf.Max(0, clip.impactFrame - 1);
                else if (Def.ThrowsBall && !airborne && !moving) pose = NextThrowFarHand ? 1 : 3;
                else pose = Mathf.Max(0, clip.projectileReleaseFrame - 1);
            }
            if (Kit is YamiKit && !airborne && !moving && clip == c.shoot)   // 雅美 draws the bow, then holds it
                pose = Mathf.Min(pose, 1 + (int)((Time.time - ChargeShownAt) / .045f));
            if (brace)
            {   // 双管齐下: he drops his weight behind the gun, then strains there until he lets go
                int step = (int)((Time.time - ChargeShownAt) / .06f), settled = brace.FrameCount - 4;
                clip = brace; pose = step < settled ? step : settled + (step - settled) / 2 % 4;
            }
            Armed = true;
            stowAfterCast = false;
            sheathe = SheatheSeconds;
            showWeapon = !Brawler;
            Frame(clip, pose);
            return true;
        }

        /// One of 双管齐下's own drawings, once 巴克 knows the move.
        LayeredClip DoubleBarrelArt(string id) =>
            Kit is BuckKit buck && buck.DoubleBarrelCritMultiplier(2f) > 1f ? assets.Clip(id) : null;
    }
}
