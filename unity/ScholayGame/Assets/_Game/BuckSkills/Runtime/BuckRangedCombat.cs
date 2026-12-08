using UnityEngine;

namespace ScholayGame
{
    public sealed partial class BuckSkillCombat : ISkillSupply
    {
        internal string RangedSkillId { get; private set; }
        internal bool RangedBusy => RangedSkillId != null;
        // The rapid-fire guns are supplies (see ISkillSupply): J held or mashed fires, Buck moves and jumps freely,
        // another gun of the route replaces the one in hand, and the cooldown starts when it runs dry or times out.
        static bool IsSupplyGun(string id) => id is "origin-12" or "ts-12" or "twin-uzi";
        internal bool CanSwitchRanged => IsSupplyGun(RangedSkillId) && OriginRecoveryLeft <= 0f || RangedSkillId == "flamethrower";
        static int GunCapacity(string id) => id switch { "origin-12" => 30, "twin-uzi" => 40, "ts-12" => 20, _ => 0 };
        static float GunSeconds(string id) => id == "ts-12" ? 10f : 15f;
        public bool SupplyActive => IsSupplyGun(RangedSkillId) && OriginRecoveryLeft <= 0f && RangedRounds < GunCapacity(RangedSkillId);
        public int SupplyRemaining => GunCapacity(RangedSkillId) - RangedRounds;
        public int SupplyCapacity => GunCapacity(RangedSkillId);
        public bool SupplyExpiring => SupplyActive && GunSeconds(RangedSkillId) - RangedElapsed <= 3f;
        public string SupplyLabel => $"剩 {SupplyRemaining} 发";
        internal int RangedRounds { get; private set; }
        internal float RangedElapsed { get; private set; }
        internal int RangedNearRounds { get; private set; }
        internal int RangedFarRounds { get; private set; }
        internal float RangedChannelSeconds { get; private set; }
        internal float RangedChargeProgress => RangedSkillId switch {
            "rail-cannon" when RangedRounds == 0 => Mathf.Clamp01(RangedElapsed / 2f),
            _ => -1f
        };
        internal float OriginRecoveryLeft => RangedSkillId == "origin-12" && RangedRounds == 30
            ? Mathf.Max(0f, rangedFinishAt - RangedElapsed) : 0f;
        LayeredClip rangedActor, rangedEffect, uziLower;
        CharacterDef rangedWeapon;
        float rangedNext, rangedFinishAt, rangedFacing, rangedLastShot;
        bool rangedHeld, rangedStarted, rangedReleaseQueued, tsTap;
        AudioSource tsAudio;
        // 美式居合 (J+L 居合, M3): the quickdraw clip (game-assets/gorilla-quickdraw.json) fires on frames 2, 3, 5 and 6
        // while Buck hops back a small step over frames 2-6 (IaiHop); he lands for the spin and the holster.
        static readonly int[] SixgunShots = { 2, 3, 5, 6 };
        static readonly Vector2Int SixgunStep = new(2, 6);
        IaiHop sixgunHop;
        float drawAt, sixgunHopEnd, sixgunEnd;
        int drawFrame;
        bool sixgunAir;

        internal bool CastRanged(string id)
        {
            if (RangedBusy || id is not ("sixgun" or "origin-12" or "ts-12" or "twin-uzi"
                or "science-cannon" or "rail-cannon" or "flamethrower")) return false;
            RangedSkillId = id;
            RangedRounds = RangedNearRounds = RangedFarRounds = 0;
            RangedElapsed = RangedChannelSeconds = 0f;
            rangedStarted = rangedHeld = rangedReleaseQueued = tsTap = false;
            rangedFinishAt = float.PositiveInfinity;
            rangedLastShot = -10f;
            rangedFacing = p.Facing;
            rangedNext = id switch {
                "origin-12" or "twin-uzi" => .22f,
                "science-cannon" => .48f, "rail-cannon" => 2f, _ => 0f };
            rangedActor = Resources.Load<LayeredClip>("BuckSkills/Clips/move-" + id);
            if (id == "sixgun")
            {
                var quickdraw = p.assets.Clip("gorilla-quickdraw");
                if (quickdraw) rangedActor = quickdraw;
                drawFrame = rangedActor ? Mathf.Clamp(rangedActor.projectileReleaseFrame, 0, rangedActor.FrameCount-1) : 0;
                drawAt = rangedActor ? rangedActor.FrameStart(drawFrame) : 0f;
                rangedNext = drawAt;
                sixgunHop = new IaiHop(p, rangedActor, SixgunStep, SixgunStep);
                sixgunHopEnd = rangedActor ? rangedActor.FrameStart(SixgunStep.y + 1) : .37f;
                sixgunEnd = rangedActor ? rangedActor.FrameStart(rangedActor.FrameCount) : .55f;
            }
            rangedEffect = Resources.Load<LayeredClip>("BuckSkills/Clips/" + (id == "twin-uzi" ? "uzi-upper" : "fx-" + id));
            if (id == "twin-uzi" && !uziLower) uziLower = Resources.Load<LayeredClip>("BuckSkills/Clips/uzi-lower");
            var basis = p.Def;
            bool shell = id is "ts-12" or "origin-12";
            rangedWeapon = new CharacterDef {
                id = "buck-" + id, pellets = shell ? basis.pellets : 1, blunderbuss = shell,
                dmgMin = basis.dmgMin, dmgMax = basis.dmgMax, bulletSpeed = basis.bulletSpeed,
                spreadDepth = shell ? basis.spreadDepth : 0f, range = basis.range, shotSprite = basis.shotSprite,
                hit = shell ? basis.hit : HitType.Light, knock = shell ? basis.knock : 1f,
                shake = shell ? basis.shake * .35f : .02f, shellCritChance = shell ? basis.shellCritChance : 0f,
                shellCritDamageBonus = shell ? basis.shellCritDamageBonus : 0f
            };
            p.CancelRangedInput();
            if (id is "origin-12" or "twin-uzi") rangedNext = 0f;
            if (IsSupplyGun(id)) p.Say(id == "ts-12" ? "TS-12 · 十秒内按住或连按 J 射击，可移动或跳跃" : "按住或连按 J 射击，可移动或跳跃");
            if (id == "flamethrower") p.Say("按住 J 喷火，松开收枪");
            return true;
        }

        internal void CancelRangedSkill(bool landed = false)
        {
            // emptied guns started their cooldown on the last round; timed-out or replaced ones start it now
            if (IsSupplyGun(RangedSkillId) && RangedRounds < GunCapacity(RangedSkillId) && p && p.Kit is BuckKit kit)
                kit.BeginCooldownOf(RangedSkillId);
            if (sixgunAir && p) p.FinishSixgunHop(landed);
            sixgunAir = false;
            RangedSkillId = null;
            rangedHeld = rangedStarted = rangedReleaseQueued = tsTap = false;
        }

        internal bool ConsumeRangedFire(bool pressed)
        {
            if (!RangedBusy) return false;
            if (IsSupplyGun(RangedSkillId) && pressed && !rangedHeld)
            {
                tsTap = true;
                rangedNext = Mathf.Max(rangedNext, RangedElapsed);
            }
            if (RangedSkillId == "flamethrower")
            {
                if (pressed && !rangedStarted) { rangedStarted = true; rangedNext = RangedElapsed; }
                if (!pressed && rangedHeld) rangedReleaseQueued = true;
            }
            rangedHeld = pressed;
            return true;
        }

        internal bool BlockRangedControl(bool backHop)
        {
            if (!RangedBusy || RangedSkillId == "flamethrower" || IsSupplyGun(RangedSkillId) && OriginRecoveryLeft <= 0f) return false;
            if (backHop && (OriginRecoveryLeft > 0f || CanSwitchRanged))
            {
                CancelRangedSkill();
                return false; // The normal back-hop handler starts the actual jump.
            }
            return true;
        }

        internal void TickRanged(float dt)
        {
            // a K move outranks RangedPose, which then is not asked: the recoil it cut must not come back after the move
            if (MeleeActive) doubleBarrelPhase = -1;
            if (!RangedBusy || dt <= 0f) return;
            if (p && p.Def?.id == "gorilla" && IsSupplyGun(RangedSkillId) && p.State is PlayerState.Down or PlayerState.Hurt)
            {   // a knock pauses the supply instead of throwing it away; the time limit keeps running
                rangedHeld = tsTap = false;
                RangedElapsed += dt;
                if (RangedElapsed >= GunSeconds(RangedSkillId)) CancelRangedSkill();
                return;
            }
            if (!p || p.Def?.id != "gorilla" || p.State is PlayerState.Dead or PlayerState.Down or PlayerState.Hurt)
            {
                CancelRangedSkill();
                return;
            }
            RangedElapsed += dt;
            switch (RangedSkillId)
            {
                case "sixgun":
                    TickSixgun();
                    break;
                case "origin-12":
                case "twin-uzi":
                    TickBurst();
                    if (RangedRounds < GunCapacity(RangedSkillId) && RangedElapsed >= GunSeconds(RangedSkillId)) CancelRangedSkill();
                    break;
                case "ts-12":
                    while ((rangedHeld || tsTap) && RangedRounds < 20 && rangedNext < 10f && rangedNext <= RangedElapsed)
                    {
                        FireGun(p.Facing, 0);
                        tsTap = false;
                        rangedNext += .495f;
                    }
                    if (RangedElapsed >= 10f) CancelRangedSkill();
                    else if (RangedRounds == 20 && rangedFinishAt > RangedElapsed + .14f)
                    {
                        rangedFinishAt = RangedElapsed + .14f;
                        if (p.Kit is BuckKit kit) kit.BeginCooldownOf("ts-12");
                    }
                    break;
                case "science-cannon":
                    if (RangedRounds == 0 && RangedElapsed >= rangedNext)
                    {
                        RangedRounds = 1; rangedLastShot = RangedElapsed;
                        BuckRangedGrenade.Launch(p, Muzzle(rangedFacing, 2), rangedFacing, rangedEffect);
                        GameAudio.Action(GameAudio.Cue.Heavy, p.X, .83f);
                        rangedFinishAt = 1.18f;
                    }
                    break;
                case "rail-cannon":
                    if (RangedRounds == 0 && RangedElapsed >= 2f)
                    {
                        RangedRounds = 1; rangedLastShot = RangedElapsed;
                        var muzzle = Muzzle(rangedFacing, 2);
                        float reach = p.Def.range * 2f;
                        BuckRangedEffect.Play(rangedEffect, muzzle, rangedFacing, p.Body.SortingOrder + 9, .32f, reach);
                        BuckRangedDamage.Line(p, muzzle, rangedFacing, reach, .48f, .48f, p.Def.pellets, Element.Shock);
                        GameAudio.Action(GameAudio.Cue.ChargeRelease, p.X, .86f);
                        GameFeel.Shake(.16f, .14f);
                        rangedFinishAt = 2.48f;
                    }
                    break;
                case "flamethrower":
                    if (!rangedHeld && !rangedReleaseQueued) break;
                    if (rangedHeld) RangedChannelSeconds = Mathf.Min(15f, RangedChannelSeconds + dt);
                    while (RangedRounds < 75 && (RangedRounds == 0 || RangedRounds * .2f < RangedChannelSeconds))
                    {
                        var muzzle = Muzzle(p.Facing, 2 + RangedRounds % 2);
                        BuckRangedEffect.Play(rangedEffect, muzzle, p.Facing, p.Body.SortingOrder + 8, .205f, 3f, p.transform);
                        BuckRangedDamage.Line(p, muzzle, p.Facing, 3f, .43f, .55f, 1, Element.Fire);
                        RangedRounds++; rangedLastShot = RangedElapsed;
                    }
                    if (RangedChannelSeconds >= 15f || rangedReleaseQueued) CancelRangedSkill();
                    break;
            }
            if (RangedElapsed >= rangedFinishAt) CancelRangedSkill();
        }

        void TickSixgun()
        {
            float t = RangedElapsed;
            if (t >= drawAt && t < sixgunHopEnd && !sixgunAir)
            {
                sixgunAir = true;
                p.BeginSixgunHop();
            }
            sixgunHop?.Tick(t);
            p.Body.Sync();
            while (RangedRounds < SixgunShots.Length && t >= (rangedActor ? rangedActor.FrameStart(SixgunShots[RangedRounds]) : drawAt))
                FireGun(rangedFacing, SixgunShots[RangedRounds]);
            if (sixgunAir && t >= sixgunHopEnd)
            {   // down for the spin and the holster
                sixgunAir = false;
                p.FinishSixgunHop(true);
            }
            if (t >= sixgunEnd) CancelRangedSkill(true);
        }

        int SixgunPose() => rangedActor ? rangedActor.FrameAt(RangedElapsed) : 0;

        void TickBurst()
        {
            string id = RangedSkillId;
            int cap = id == "origin-12" ? 30 : 40;
            float interval = id == "origin-12" ? .061f : .092f;
            while ((rangedHeld || tsTap) && RangedRounds < cap && RangedElapsed >= rangedNext)
            {
                tsTap = false;
                rangedFacing = p.Facing;
                if (id == "twin-uzi")
                {
                    FireGun(rangedFacing, 2);
                    FireGun(rangedFacing, 2, true);
                }
                else FireGun(rangedFacing, 0);
                if (RangedRounds == cap)
                {
                    rangedFinishAt = RangedElapsed + (id == "origin-12" ? 3f : .24f);
                    if (p.Kit is BuckKit kit) kit.BeginCooldownOf(id);   // emptied: the cooldown runs during the recovery
                }
                rangedNext = Mathf.Max(rangedNext, RangedElapsed - interval) + interval;
            }
        }

        Vector3 Muzzle(float facing, int frame, bool lower = false)
        {
            Vector2 offset = lower ? new Vector2(.62f, .75f) :
                rangedActor && rangedActor.HasBakedWeapon ? rangedActor.bakedMuzzle[Mathf.Clamp(frame, 0, rangedActor.FrameCount-1)] :
                new Vector2(.92f, .91f);
            var scale = p.View.transform.lossyScale;
            return Floor.Point(p.X + facing * offset.x * Mathf.Abs(scale.x), p.Depth, p.Body.height + offset.y * Mathf.Abs(scale.y));
        }

        void FireGun(float facing, int frame, bool lower = false)
        {
            var muzzle = Muzzle(facing, frame, lower);
            var volley = new ShotVolley(rangedWeapon, p);
            var mod = p.NextBullet();
            for (int pellet = 0; pellet < rangedWeapon.pellets; pellet++)
            {
                float lane = rangedWeapon.pellets > 1 ? 2f * pellet / (rangedWeapon.pellets - 1) - 1f : 0f;
                bool down = RangedSkillId != "sixgun" && p.State == PlayerState.Air && p.Body.height > .35f;
                Shot.Spawn(rangedWeapon, muzzle.x, p.Depth, muzzle.y - p.Body.GroundPoint.y, facing,
                    lane * rangedWeapon.spreadDepth, down, PlayerController.DepthTolerance,
                    owner:p, source:DamageSource.Skill, element:mod.element, status:mod.status, statusStacks:mod.stacks,
                    extraPierce:mod.extraPierce, procCoef:rangedWeapon.PelletProcCoef, volley:volley,
                    liftDeg:lane * 4f);
            }
            BuckRangedEffect.Play(lower ? uziLower : rangedEffect, muzzle, facing, p.Body.SortingOrder + 9, .06f);
            if (RangedSkillId == "ts-12") QuietShot();
            else if (!lower) GameAudio.Action(rangedWeapon.blunderbuss ? GameAudio.Cue.Heavy : GameAudio.Cue.Shot, p.X);
            if (lower) RangedNearRounds++; else if (RangedSkillId == "twin-uzi") RangedFarRounds++;
            RangedRounds++; rangedLastShot = RangedElapsed;
        }

        LayeredClip doubleBarrelEffect, doubleBarrelActor;
        float doubleBarrelFiredAt = float.NegativeInfinity;
        int doubleBarrelPhase = -1;   // the recoil: -1 over, 0 in the shot's own attack state, 1 settling in the free state after it
        int doubleBarrelShot;         // p.ShotsFired with the 双管齐下 itself counted: any shot after it ends the recoil
        internal LayeredClip BeginDoubleBarrelRelease()
        {
            if (!doubleBarrelActor) doubleBarrelActor = FumboClip("move-double-barrel");
            if (!doubleBarrelActor || !doubleBarrelActor.HasBakedWeapon || doubleBarrelActor.projectileReleaseFrame < 0) return null;
            doubleBarrelFiredAt = Time.time;
            doubleBarrelPhase = 0;
            doubleBarrelShot = p.ShotsFired;   // EmitGroundShot has counted this shot before it asks for the release
            return doubleBarrelActor;
        }

        /// 双管齐下's nine-frame recoil from the shot frame on. Standing still it plays out through the shot's own attack state
        /// (about .26 s) and on into the free state. Moving, jumping, charging, the catch stance (held K), a 非 move, armour,
        /// a ranged skill, any later shot (one leaving at the .18 s cooldown inside this attack state too) or any other state
        /// ends it for good: it never resumes before the next 双管齐下. The recorder monkey's relayed gun takes over from .18 s.
        bool DoubleBarrelRecoil()
        {
            if (doubleBarrelPhase < 0 || !doubleBarrelActor) return false;
            if (p.ShotsFired != doubleBarrelShot) { doubleBarrelPhase = -1; return false; }
            float age = Time.time - doubleBarrelFiredAt;
            float recoil = FrameTime(doubleBarrelActor, doubleBarrelActor.FrameCount) - FrameTime(doubleBarrelActor, doubleBarrelActor.projectileReleaseFrame);
            bool still = age < recoil && !p.Moving && actionClip == null && armor == null;
            // the relay catch (an empty gun swapped for the spare) shows from .18 s, as it did before the recoil art
            still &= !(age >= .18f && ShowingRelayCatch);
            // the first .18 s show the shot as before, whatever else holds (a walking shot, armour)
            if (doubleBarrelPhase == 0 && p.State == PlayerState.Attack && (age < .18f || still)) return true;
            if (p.State == PlayerState.Free && still && p.RangedChargeProgress <= 0f && !p.InCatchStance)
            {
                doubleBarrelPhase = 1;
                return true;
            }
            doubleBarrelPhase = -1;
            return false;
        }

        internal void DoubleBarrelFlash(Vector3 muzzle)
        {
            if (!doubleBarrelEffect) doubleBarrelEffect = Resources.Load<LayeredClip>("BuckSkills/Clips/fx-double-barrel");
            BuckRangedEffect.Play(doubleBarrelEffect, muzzle, p.Facing, p.Body.SortingOrder + 9, .18f);
            GameAudio.Action(GameAudio.Cue.Heavy, p.X);
        }

        void QuietShot()
        {
            if (!tsAudio)
            {
                tsAudio = p.gameObject.AddComponent<AudioSource>();
                tsAudio.playOnAwake = false;
                tsAudio.clip = Resources.Load<AudioClip>("GameAudio/shot");
                tsAudio.pitch = .85f;
            }
            if (tsAudio.clip) tsAudio.PlayOneShot(tsAudio.clip, GameAudio.EffectsGain * .09f);
        }

        internal bool RangedPose(out LayeredClip clip, out int frame)
        {
            clip = rangedActor; frame = 0;
            if (!RangedBusy)
            {
                if (!DoubleBarrelRecoil()) return false;
                clip = doubleBarrelActor;
                // never before the shot frame: at age 0 the float sums can come out a hair short and give the frame before it
                frame = Mathf.Max(clip.projectileReleaseFrame, FumboFrame(clip, FrameTime(clip, clip.projectileReleaseFrame) + (Time.time - doubleBarrelFiredAt)));
                return true;
            }
            doubleBarrelPhase = -1;   // a ranged skill has his hands
            if (!clip) return false;
            float since = RangedElapsed - rangedLastShot;
            frame = RangedSkillId switch {
                "origin-12" when RangedRounds == 30 => 3,
                "sixgun" => SixgunPose(),
                "twin-uzi" => since < .055f ? 2 : 1,
                "ts-12" or "origin-12" => since < .06f ? 0 : RangedRounds > 0 ? 1 : 0,
                "flamethrower" when rangedHeld => 2 + RangedRounds % 2,
                _ when RangedRounds > 0 => since < .16f ? 2 : 3,
                _ => RangedElapsed < .15f ? 0 : 1
            };
            frame = Mathf.Clamp(frame, 0, clip.FrameCount - 1);
            return true;
        }
    }

    public partial class PlayerController
    {
        internal int LastRigShotSerial { get; private set; }

        internal void RecordRigShot(Vector3 muzzle, float power)
        {
            ShotsFired++;
            LastRigShotSerial = ShotsFired;
            LastRangedPower = power;
            LastShotAirborne = State == PlayerState.Air;
            if (LastShotAirborne)
            {
                LastAirMuzzle = muzzle;
                LastAirShotAngle = Facing > 0f ? 0f : 180f;
            }
            else
            {
                LastGroundMuzzle = muzzle;
                LastGroundFacing = Facing;
            }
        }

        internal void BeginSixgunHop()
        {
            ResetAirMelee(false);
            State = PlayerState.Air;
            airVx = vz = 0f;
        }

        internal void FinishSixgunHop(bool landed)
        {
            if (State != PlayerState.Air) return;
            body.height = 0f;
            State = PlayerState.Free;
            sheathe = SheatheSeconds;
            if (landed) Landed?.Invoke();
        }
    }
}
