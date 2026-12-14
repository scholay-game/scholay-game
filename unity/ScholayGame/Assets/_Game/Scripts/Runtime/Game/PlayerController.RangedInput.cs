using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    public partial class PlayerController
    {
        public const float RangedHoldThreshold = .22f;
        public const float RangedFullChargeTime = .75f;
        const float RangedBufferTime = .42f;
        readonly Queue<(float power, float expiry, bool empty, bool airborne, Vector2? bowTarget)> rangedReleases = new();
        bool rangedHeld, pressedEmpty, sampledFire;
        float rangedPressedAt, activeRangedPower = 1f, windRecoveryUntil;
        LayeredClip vajraWindClip, chargeWalk, farChargeWalk;
        public int VajraWindShots { get; private set; }
        public float LastRangedPower { get; private set; } = 1f;
        bool CanAcceptRangedInput => Def != null && Hp > 0 &&
            State is PlayerState.Free or PlayerState.Air or PlayerState.Attack or PlayerState.Reload or PlayerState.Punch;
        public bool IsChargingRanged => rangedHeld && !pressedEmpty && CanAcceptRangedInput && ChargeUnlocked &&
            Time.time - rangedPressedAt >= RangedHoldThreshold;

        /// 长按 J charges only once its route core is learned (the lead, 2026-12-11: 没学习之前是用不了的); before that a
        /// held J is just a shot on release. Outside a run (no growth) RunSkillLevel is 1, so the camp trial charges.
        internal bool ChargeUnlocked => Def != null && RunSkillLevel(PracticeSkillBook.GuideId(Def.id, ChargeSlot, 0)) > 0;

        /// A back-hop no longer carries a ranged shot on the skill row (the lead, 2026-12-11: L then J out-hit the J+L
        /// skill it was meant to lead up to). The hop-and-shoot is the learned J+L; the old item pages keep it.
        bool BackHopShotAllowed => !UsesUniversalInputs;
        RhinoStorm GuidedStorm => Kit is RhinoKit rhino && rhino.Storm && FireButtonHeld &&
            !RhinoStrikes.Busy(this) && (State == PlayerState.Free || State == PlayerState.Air) ? rhino.Storm : null;
        public float RangedChargeProgress
        {
            get
            {
                if (GuidedStorm is RhinoStorm storm) return storm.Charge;
                if (IsChargingRanged) return Mathf.Clamp01((Time.time - rangedPressedAt) / RangedFullChargeTime);
                if (Kit is BuckKit buck && buck.Combat) return buck.Combat.RangedChargeProgress;
                return rhinoStrikes ? rhinoStrikes.AimProgress : -1f;
            }
        }

        public void QueueRangedEdge(bool pressed)
        {
            if (CastingSkill != null || TryGetComponent<RhinoMachines>(out var machine) && machine.AimingDetonation) return;
            if (RhinoGatling.FireEdge(this, pressed)) return;
            if (TryGetComponent<FireSupply>(out var fireSupply) && fireSupply.FireEdge(pressed)) { TapBuffCharge(pressed); return; }
            if (rhinoStrikes && rhinoStrikes.ConsumeFire(pressed)) return;
            if (pressed && TryCombatCommand('J')) return;
            if (Kit is BuckKit buck && buck.Combat && buck.Combat.FireEdge(pressed)) return;
            if (rhinoRapid && rhinoRapid.FireEdge(pressed)) return;
            if (Kit is RhinoKit rhino && rhino.Storm) return;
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
            float duration = Time.time - rangedPressedAt;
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
            windRecoveryUntil = 0f;
        }

        internal void ClearHeldAttack()
        {
            if (TryGetComponent<RhinoMachines>(out var machine)) machine.CancelDetonationAim();
            ResetCombatCommands();
            RhinoGatling.Withdraw(this);
            CancelRangedInput();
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

        bool FireButtonHeld => autoFire || (keyboardEnabled && (Keyboard.current?.jKey.isPressed == true ||
            Gamepad.current?.buttonWest.isPressed == true || Gamepad.current?.rightTrigger.isPressed == true));

        void SampleRangedInput()
        {
            if (LanSeat >= 0 && LanSession.InGame) return; // The host receives ordered edges directly for every seat.
            var j = keyboardEnabled ? Keyboard.current?.jKey : null;
            var pad = keyboardEnabled ? Gamepad.current : null;
            bool held = FireButtonHeld;
            bool pressed = autoFirePress || j?.wasPressedThisFrame == true ||
                pad?.buttonWest.wasPressedThisFrame == true || pad?.rightTrigger.wasPressedThisFrame == true;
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
            if (relay && (relay.RelayGunInFlight || relay.WaitingForRelay)) return;
            bool dryPress = release.empty && !(relay && relay.RecentlyReceivedShell(RangedBufferTime));
            if (!Brawler && (dryPress || (!Def.Unlimited && Ammo <= 0)))
            {
                rangedReleases.Dequeue();
                if (Ammo > 0 || Reloading) return;
                if (State == PlayerState.Air) { DryFire(); reloadOnLand = true; }
                else StartReload(move.sqrMagnitude > .04f);
                return;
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
            if (TryAttack(release.empty ? 1f : release.power, release.bowTarget)) rangedReleases.Dequeue();
            else walkingShot = false;
        }

        bool ShowGroundRangedPose(float dt, Vector2 move)
        {
            if (Brawler && Time.time < windRecoveryUntil)
            {
                ShowVajraWindRecovery();
                return true;
            }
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
            if (Brawler && Time.time < windRecoveryUntil) { ShowVajraWindRecovery(); return true; }
            if (!IsChargingRanged) return false;
            LayeredClip clip;
            if (Brawler) clip = vajraWindClip ? vajraWindClip : c.punch2;
            else if (airborne)
            {
                clip = backHopping ? c.backHopShot : c.airShot;
                if (Def.ThrowsBall) clip = ThrowClip(clip, backHopping ? farHopThrow : farJumpThrow);
            }
            else if (moving && c.walkFire) clip = Def.ThrowsBall ? ThrowClip(c.walkFire, farWalkThrow) : c.walkFire;
            else if (ShellLoading) clip = c.armedIdle;
            else clip = Def.ThrowsBall ? (batCharge ? batCharge : ThrowClip(c.shoot, farStandThrow)) : c.shoot;
            if (!clip) return false;
            int pose = clip.chargeHoldFrame;
            // 打铁花: she pulls the balls out one by one while J is held, then holds them up
            if (clip == batCharge) pose = Mathf.Min(clip.FrameCount - 1, Mathf.FloorToInt(RangedChargeProgress * clip.FrameCount));
            if (pose < 0)
            {
                if (Brawler) pose = Mathf.Max(0, clip.impactFrame - 1);
                else if (Def.ThrowsBall && !airborne && !moving) pose = NextThrowFarHand ? 1 : 3;
                else pose = Mathf.Max(0, clip.projectileReleaseFrame - 1);
            }
            Armed = true;
            stowAfterCast = false;
            sheathe = SheatheSeconds;
            showWeapon = !Brawler;
            Frame(clip, pose);
            return true;
        }

        static readonly CharacterDef VajraWind = new()
        {
            id = "vajra-fist-wave", ammo = 0, bulletSpeed = 18f, range = 8f, dmgMin = 36, dmgMax = 44,
            shotSprite = SpriteFactory.Kind.FistWave, shotScale = 1.4f, hit = HitType.Heavy, knock = 7f, shake = .12f
        };

        bool TryVajraWind(float power)
        {
            if ((State != PlayerState.Free && State != PlayerState.Air) || cooldown > 0f) return false;
            bool air = State == PlayerState.Air;
            if (air && (airPunching || airSlashTime > 0f || BackHopAttackSpent || AirShotsThisJump >= MaxAirShots)) return false;
            var clip = vajraWindClip ? vajraWindClip : c.punch2;
            if (!clip) return false;
            int release = clip.projectileReleaseFrame >= 0 ? clip.projectileReleaseFrame : Mathf.Max(0, clip.impactFrame);
            Frame(clip, release);
            ShowNow(0f);
            Vector3 fist = view.MuzzleWorld() ?? (body.GroundPoint + new Vector3(facing * 1.4f, body.height + 1.25f, 0f));
            bool down = air && !backHopping;
            Shot.Spawn(VajraWind, fist.x, body.depth, fist.y - body.GroundPoint.y, facing, 0f, down, DepthTolerance, power,
                owner: this, source: air ? DamageSource.AirShot : DamageSource.Weapon);
            if (air) AirShotsThisJump++;
            LastGroundMuzzle = LastAirMuzzle = fist;
            LastGroundFacing = facing;
            float downAngle = down ? Shot.DownAngle(power) : 0f;
            LastAirShotAngle = facing > 0f ? -downAngle : 180f + downAngle;
            LastShotAirborne = air;
            ShotsFired++;
            VajraWindShots++;
            LastRangedPower = power;
            cooldown = .32f / Stats.Get(Stat.AttackSpeed);
            windRecoveryUntil = Time.time + .18f;
            ChargeFeedback.Release(fist, LastAirShotAngle, power, body.SortingOrder + 10);
            GameFeel.Shake(.1f, .1f);
            CombatEvents.Attack(this, this, air ? DamageSource.AirShot : DamageSource.Weapon);
            return true;
        }

        void ShowVajraWindRecovery()
        {
            var clip = vajraWindClip ? vajraWindClip : c.punch2;
            if (!clip) return;
            int release = clip.projectileReleaseFrame >= 0 ? clip.projectileReleaseFrame : Mathf.Max(0, clip.impactFrame);
            Frame(clip, release + (int)((1f - Mathf.Clamp01((windRecoveryUntil - Time.time) / .18f)) * (clip.FrameCount - release)));
        }
    }
}
