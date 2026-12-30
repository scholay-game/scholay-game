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
        // 主创 12-22 尺子: the three guns together deal 300 a second at level 1 and none hits below half a 普攻 (their strength
        // is in RunSkillTuning, their cooldowns in BuckKit). Origin-12 went from 30 shells to 10, TS-12 from 20 to 10; the
        // Uzis keep their 40 bullets (20 beats of both guns), each beat now half a 普攻
        const int OriginShots = 10, TsShots = 10, UziShots = 40;
        // 主创 12-25 「射速也过于不平衡 不真实」: Origin-12 fired every .13 s, TS-12 every .495, and both Uzis on the same beat. Now each at the pace of
        // the real gun, the two shotguns closer: 300 rounds a minute, 185, and 600 for each Uzi, the two in turn. A magazine deals what it did.
        const float OriginInterval = .2f, TsInterval = .325f, UziInterval = .05f;
        /// No two shots the same time apart (「子弹太规则了 不自然」): shares of the interval, one after another; they add up to ten.
        static readonly float[] Rhythm = { 1f, .9f, 1.08f, .96f, 1.14f, .92f, 1.04f, .98f, 1.1f, .88f };
        static float Beat(int shot, float loose = 1f) => 1f + (Rhythm[shot * 7 % Rhythm.Length] - 1f) * loose;
        int GunCapacity(string id) => IsSupplyGun(id) ? gunRounds : 0;
        int gunRounds;   // what the gun in his hands was loaded with (CastRanged)
        /// The Uzis fire in pairs: an even number.
        int LoadOf(string id) => id switch { "origin-12" => p.GearRapid(OriginShots), "twin-uzi" => p.GearRapid(UziShots / 2) * 2, "ts-12" => p.GearRapid(TsShots), _ => 0 };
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
            "rail-cannon" when RangedRounds == 0 => Mathf.Clamp01(RangedElapsed / rangedNext),   // the 0.5 s set-up, not a charge
            _ => -1f
        };
        internal float OriginRecoveryLeft => RangedSkillId == "origin-12" && RangedRounds == gunRounds
            ? Mathf.Max(0f, rangedFinishAt - RangedElapsed) : 0f;
        LayeredClip rangedActor;
        // 主创 12-21「每段的动作都要独立有区别」: each shot of a supply gun shows its own pose: the art's clip for the shot
        // (SegmentMotions, by the gun's skill id), else the next pair (fire, settle) of the gun's own frames in turn
        LayeredClip shotActor;
        int gunLoopDrawn = -9;
        int shotFire;
        static readonly Vector2Int[] TsPoses = { new(0, 1), new(2, 3), new(4, 5) };
        /// TS-12's last shot is the heavy last one (主创 12-21 清单二「三姿势轮换 + 末发重击」): its own pose and a shake.
        static readonly Vector2Int TsLast = new(4, 5);
        static readonly Vector2Int[] OriginPoses = { new(0, 1), new(2, 1) };
        static readonly Vector2Int[] UziPoses = { new(2, 1), new(3, 0) };
        CharacterDef rangedWeapon;
        float rangedNext, rangedFinishAt, rangedFacing, rangedLastShot;
        float rangedPower = 1f;   // the move's skill level (RunSkillTuning.Power), taken at the cast
        bool rangedHeld, tsTap;
        AudioSource tsAudio;
        // 美式居合 (J+L 居合, M3): the quickdraw clip (game-assets/gorilla-quickdraw.json) fires on frames 2, 3, 5 and 6
        // while Buck hops back a small step over frames 2-6 (IaiHop); he lands for the spin and the holster.
        static readonly int[] SixgunShots = { 2, 3, 5, 6 };
        static readonly Vector2Int SixgunStep = new(2, 6);
        IaiHop sixgunHop;
        float drawAt, sixgunHopEnd, sixgunEnd;
        int drawFrame;
        bool sixgunAir;

        // Ub (乌斯塔 II, 主创 12-21): one big hit each after a short set-up; no charging, holding, aiming or homing. Damage is
        // in 巴克's pellets (15-19, ≈ 17) to each enemy at skill level 1, × the move's level power taken at the cast. Absolute
        // numbers (主创 12-21 整局难度 B): the pellets are CharacterDef's and stay; only 普攻 hits start lower (SchoolGrowth).
        internal const float UbSetup = .5f;
        internal const string CannonGuide = "gorilla.ustadi.charge.a", RailGuide = "gorilla.ustadi.charge.b",
            FlameGuide = "gorilla.ustadi.charge.ult";
        internal const float CannonRange = 8f, CannonRadius = 2.5f, CannonDepth = .95f;   // the ring flattened like 撼地锤's
        internal const int CannonPellets = 82;   // 科学重炮 ≈ 1400 to everyone in the blast
        internal const int RailPellets = 82;     // 电磁火炮 ≈ 1400 to everyone on the line
        internal const float FlameSeconds = 3f, FlameTick = .2f, FlameReach = 5f, FlameNear = .45f, FlameFar = 1.5f;
        internal const int FlameTicks = 15, FlamePellets = 11;   // 喷火器 15 × ≈ 187 ≈ 2800 to whoever stays in it 3 s
        internal const float FlameLinger = 2f;   // the fire it leaves on the floor burns on this long after the burst

        static string RangedGuide(string id) => id switch {
            "sixgun" => "gorilla.ustadi.rapid.core", "origin-12" => "gorilla.ustadi.rapid.a",
            "ts-12" => "gorilla.ustadi.rapid.b", "twin-uzi" => "gorilla.ustadi.rapid.ult",
            "science-cannon" => "gorilla.ustadi.charge.a", "rail-cannon" => "gorilla.ustadi.charge.b",
            "flamethrower" => "gorilla.ustadi.charge.ult", _ => null };

        internal bool CastRanged(string id)
        {
            if (RangedBusy || id is not ("sixgun" or "origin-12" or "ts-12" or "twin-uzi"
                or "science-cannon" or "rail-cannon" or "flamethrower")) return false;
            RangedSkillId = id;
            gunRounds = LoadOf(id);
            rangedPower = SkillPower(RangedGuide(id));
            RangedRounds = RangedNearRounds = RangedFarRounds = 0;
            RangedElapsed = RangedChannelSeconds = 0f;
            rangedHeld = tsTap = false;
            rangedFinishAt = float.PositiveInfinity;
            rangedLastShot = -10f;
            rangedFacing = p.Facing;
            rangedNext = id switch {
                "origin-12" or "twin-uzi" => .22f,
                "science-cannon" => .48f, "rail-cannon" or "flamethrower" => UbSetup, _ => 0f };
            if (id == "flamethrower") rangedFinishAt = UbSetup + FlameSeconds;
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
            shotActor = null;
            shotFire = 0;
            stowAt = float.PositiveInfinity;
            if (IsSupplyGun(id)) TakeOut(id);
            heavyShutAt = float.PositiveInfinity;
            if (IsHeavy(id)) TakeOutHeavy(id);
            var basis = p.Def;
            bool shell = id is "ts-12" or "origin-12";
            rangedWeapon = new CharacterDef {
                id = "buck-" + id, gun = GunFx.KindOf(id), pellets = shell ? basis.pellets : 1, blunderbuss = shell,
                dmgMin = Mathf.RoundToInt(basis.dmgMin * rangedPower), dmgMax = Mathf.RoundToInt(basis.dmgMax * rangedPower), bulletSpeed = basis.bulletSpeed,
                spreadDepth = shell ? basis.spreadDepth : 0f, range = basis.range, shotSprite = basis.shotSprite,
                hit = shell ? basis.hit : HitType.Light, knock = shell ? basis.knock : 1f,
                shake = shell ? basis.shake * .35f : .02f, shellCritChance = shell ? basis.shellCritChance : 0f,
                shellCritDamageBonus = shell ? basis.shellCritDamageBonus : 0f
            };
            p.CancelRangedInput();
            if (id is "origin-12" or "twin-uzi") rangedNext = 0f;
            if (IsSupplyGun(id)) p.Say(id == "ts-12" ? "TS-12 · 十秒内按住或连按 J 射击，可移动或跳跃" : "按住或连按 J 射击，可移动或跳跃");
            return true;
        }

        SoundLoop flameSound;
        internal void CancelRangedSkill(bool landed = false)
        {
            // emptied guns started their cooldown on the last round; timed-out or replaced ones start it now
            if (IsSupplyGun(RangedSkillId) && RangedRounds < GunCapacity(RangedSkillId) && p && p.Kit is BuckKit kit)
                kit.BeginCooldownOf(RangedSkillId);
            if (IsSupplyGun(RangedSkillId) && p && p.State == PlayerState.Free && RangedRounds < GunCapacity(RangedSkillId) | RangedSkillId != "origin-12") PutAway();
            if (IsHeavy(RangedSkillId)) ShutHeavy();
            if (p && flameSound.End(GameAudio.Cue.FlameLoop, p.X)) GameAudio.Action(GameAudio.Cue.FlameStop, p.X);
            if (sixgunAir && p) p.FinishSixgunHop(landed);
            sixgunAir = false;
            RangedSkillId = null;
            rangedHeld = tsTap = false;
            CloseUziPair();
        }

        internal bool ConsumeRangedFire(bool pressed)
        {
            if (!RangedBusy) return false;
            if (IsSupplyGun(RangedSkillId) && pressed && !rangedHeld)
            {
                tsTap = true;
                rangedNext = Mathf.Max(rangedNext, RangedElapsed);
            }
            rangedHeld = pressed;
            return true;
        }

        internal bool BlockRangedControl(bool backHop)
        {
            // the Ub moves (喷火器 too) hold him in place; a back hop still breaks off the flame
            if (!RangedBusy || IsSupplyGun(RangedSkillId) && OriginRecoveryLeft <= 0f) return false;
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
            TickFlameGround(dt);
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
                    while ((rangedHeld || tsTap) && RangedRounds < gunRounds && rangedNext < 10f && rangedNext <= RangedElapsed)
                    {
                        ChooseShotPose(RangedRounds);
                        rangedNext = RangedElapsed + TsInterval * Beat(RangedRounds) / p.ActionPace;
                        FireGun(p.Facing, shotFire);
                        tsTap = false;
                    }
                    if (RangedElapsed >= 10f) CancelRangedSkill();
                    else if (RangedRounds == gunRounds && rangedFinishAt > RangedElapsed + .14f)
                    {
                        rangedFinishAt = RangedElapsed + .14f;
                        if (p.Kit is BuckKit kit) kit.BeginCooldownOf("ts-12");
                    }
                    break;
                case "science-cannon":
                    if (RangedRounds == 0 && RangedElapsed >= rangedNext)
                    {
                        RangedRounds = 1; rangedLastShot = RangedElapsed;
                        volley = BuckRangedGrenade.Launch(p, Muzzle(rangedFacing, 2), rangedFacing, rangedPower); rocketsOut = 0;   // from the same place as ever; the rockets out of the tubes are drawn round it
                        SkillMoments.Release(p, CannonGuide);   // 出手时刻: the shell leaves (美术的特效接口)
                        rangedFinishAt = 1.18f;
                    }
                    TickHeavy(dt);
                    break;
                case "rail-cannon":
                    TickHeavy(dt);
                    if (RangedRounds == 0 && RangedElapsed >= rangedNext)
                    {
                        RangedRounds = 1; rangedLastShot = RangedElapsed;
                        var muzzle = Muzzle(rangedFacing, 2);
                        float reach = p.Def.range * 2f;
                        // drawn from the rails; what it strikes is reckoned from the same place as ever
                        BuckHeavyFx.Shot(p, HeavyDrawn ? HeavyMouth() : muzzle, rangedFacing, reach);
                        BuckRangedDamage.Line(p, muzzle, rangedFacing, reach, .48f, .48f, RailPellets, Element.Shock, rangedPower, StatusDef.Shock, move: RangedGuide("rail-cannon"), struck: e => BuckHeavyFx.Through(p, e, rangedFacing));
                        SkillMoments.Release(p, RailGuide, new Vector2(p.X, p.Depth));   // 出手时刻: the laser fires (美术的特效接口)
                        GameFeel.Shake(.16f, .14f);
                        rangedFinishAt = rangedNext + .48f;
                    }
                    break;
                case "flamethrower":
                    TickHeavy(dt);
                    // one 3 s burst after the set-up (no holding): a tick every .2 s over the fan in front, burning
                    while (RangedRounds < FlameTicks && RangedElapsed >= rangedNext + RangedRounds * FlameTick)
                        FlameTickOnce();
                    RangedChannelSeconds = Mathf.Clamp(RangedElapsed - rangedNext, 0f, FlameSeconds);
                    if (RangedChannelSeconds > .35f) flameSound.Tick(GameAudio.Cue.FlameLoop, p.X);   // the roar comes up under the lighting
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
            int cap = GunCapacity(id);
            float interval = (id == "origin-12" ? OriginInterval : UziInterval) / p.ActionPace;   // 攻速 (主创 12-24)
            while ((rangedHeld || tsTap || uziPair) && RangedRounds < cap && RangedElapsed >= rangedNext)
            {
                tsTap = false;
                rangedFacing = p.Facing;
                if (id == "twin-uzi")
                {   // the guns fire in turn, the lower one after the upper; the two are one shot: one attribute roll, both bullets carry it
                    if (!uziPair) { ChooseShotPose(RangedFarRounds); p.OpenSkillVolley(); }
                    FireGun(rangedFacing, shotFire, uziPair);
                    if (uziPair) CloseUziPair(); else uziPair = true;
                }
                else
                {
                    ChooseShotPose(RangedRounds);
                    FireGun(rangedFacing, shotFire);
                }
                if (RangedRounds == cap)
                {
                    rangedFinishAt = RangedElapsed + (id == "origin-12" ? 3f : .24f);
                    if (p.Kit is BuckKit kit) kit.BeginCooldownOf(id);   // emptied: the cooldown runs during the recovery
                }
                rangedNext = Mathf.Max(rangedNext, RangedElapsed - interval) + interval * Beat(RangedRounds, id == "twin-uzi" ? 2f : 1f);
            }
        }

        /// 喷火器: one tick of the burst. Every third tick leaves a patch of fire on the floor in the fan; the patches burn
        /// whoever stands in them until FlameLinger after the burst's planned end (TickFlameGround).
        void FlameTickOnce()
        {
            float f = rangedFacing;
            var muzzle = Muzzle(f, 2 + RangedRounds % 2);
            if (RangedRounds == 0) SkillMoments.Release(p, FlameGuide);   // 出手时刻: the flame starts (美术的特效接口)
            if (RangedRounds == 0) GameAudio.Action(GameAudio.Cue.FlameStart, p.X);
            BuckHeavyFx.Pour(p, HeavyDrawn ? HeavyMouth() : muzzle, f, FlameReach, RangedRounds == 0);   // from the jaws; it burns from the same place as ever
            BuckRangedDamage.Cone(p, muzzle, f, FlameReach, FlameNear, FlameFar, FlamePellets, Element.Fire, rangedPower, StatusDef.Burn, true, RangedGuide("flamethrower"));
            SkillMoments.Segment(p, FlameGuide, RangedRounds, FlameTicks);   // 每段回调: each tick of fire
            if (RangedRounds % 3 == 0)
            {
                int k = RangedRounds / 3;
                float ahead = 1.2f + k * .9f;
                var at = new Vector2(p.X + f * ahead, p.Depth + (k % 2 == 0 ? -.3f : .3f) * ahead / FlameReach);
                float life = rangedNext + FlameSeconds - RangedElapsed + FlameLinger;
                if (flamePatches.Count == 0) flameGroundBeat = 0f;
                BuckHeavyFx.Embers(at);
                flamePatches.Add((at, Time.time + life, rangedPower, Time.time + .9f));
            }
            RangedRounds++; rangedLastShot = RangedElapsed;
        }

        readonly System.Collections.Generic.List<(Vector2 at, float until, float power, float again)> flamePatches = new();
        float flameGroundBeat;

        /// The fire 喷火器 left on the floor: every .5 s one pellet of fire and a stack of burn to whoever stands in a patch on
        /// the floor; runs on after the burst (and after any other move takes over) until the patches go out.
        void TickFlameGround(float dt)
        {
            if (flamePatches.Count == 0 || dt <= 0f) return;
            for (int i = 0; i < flamePatches.Count; i++)
            {   // the fire on the floor is laid a second at a time (BuckHeavyFx.Embers)
                var patch = flamePatches[i];
                if (Time.time < patch.again || patch.until - Time.time < .45f) continue;
                BuckHeavyFx.Embers(patch.at); patch.again = Time.time + .9f; flamePatches[i] = patch;
            }
            flameGroundBeat += dt;
            if (flameGroundBeat < .5f) return;
            flameGroundBeat -= .5f;
            flamePatches.RemoveAll(patch => Time.time >= patch.until);
            if (flamePatches.Count == 0 || !p) return;
            var rangeShell = BuckRangedDamage.Track(p);
            for (int i = Enemy.AttackTargets.Count - 1; i >= 0; i--)
            {
                var target = Enemy.AttackTargets[i];
                if (!target || !target.Alive || target.Height > .4f) continue;
                foreach (var patch in flamePatches)
                {
                    if (Mathf.Abs(target.X - patch.at.x) > .7f + target.halfWidth || Mathf.Abs(target.Depth - patch.at.y) > .35f) continue;
                    BuckRangedDamage.Hit(p, target, 1, target.X >= patch.at.x ? 1f : -1f, Element.Fire, rangeShell, patch.power, StatusDef.Burn, true, FlameGuide);
                    break;
                }
            }
            if (rangeShell != null) rangeShell.pending--;
        }

        /// The pose of a supply gun's shot `beat` (0-based; 双乌兹 counts a beat of both guns once).
        void ChooseShotPose(int beat)
        {
            shotActor = rangedActor;
            if (!rangedActor || rangedActor.FrameCount == 0) return;
            var art = SegmentMotions.Clip(p, RangedGuide(RangedSkillId), beat, new[] { rangedActor });
            if (art && art != rangedActor)
            {
                shotActor = art;
                shotFire = Mathf.Clamp(art.projectileReleaseFrame >= 0 ? art.projectileReleaseFrame : 0, 0, art.FrameCount - 1);
                return;
            }
            var poses = RangedSkillId switch { "ts-12" => TsPoses, "origin-12" => OriginPoses, _ => UziPoses };
            bool tsLast = RangedSkillId == "ts-12" && beat == GunCapacity("ts-12") - 1;
            var pose = tsLast ? TsLast : poses[SegmentMotions.Block(RangedGuide(RangedSkillId), beat) % poses.Length];
            if (tsLast) GameFeel.Shake(.14f, .12f);
            shotFire = Mathf.Clamp(pose.x, 0, rangedActor.FrameCount - 1);
        }

        Vector3 Muzzle(float facing, int frame, bool lower = false)
        {
            // a supply gun's shot leaves the picture he is drawn with as it goes off: standing, on a step, held down in a jump
            var actor = rangedActor;
            if (IsSupplyGun(RangedSkillId) && GunPose(out var drawn, out int at)) { actor = drawn; frame = at; }
            Vector2 offset = lower && actor && actor.bakedMuzzleLower?.Length == actor.FrameCount ? actor.bakedMuzzleLower[Mathf.Clamp(frame, 0, actor.FrameCount-1)] :
                actor && actor.HasBakedWeapon ? actor.bakedMuzzle[Mathf.Clamp(frame, 0, actor.FrameCount-1)] :
                new Vector2(.92f, .91f);
            var scale = p.View.transform.lossyScale;
            return Floor.Point(p.X + facing * offset.x * Mathf.Abs(scale.x), p.Depth, p.Body.height + offset.y * Mathf.Abs(scale.y));
        }

        void FireGun(float facing, int frame, bool lower = false)
        {
            bool down = RangedSkillId != "sixgun" && p.State == PlayerState.Air && p.Body.height > .35f;
            shotDown = down; rangedLastShot = RangedElapsed; shotAt = Time.time; if (!lower) kickAt = Time.time;
            var muzzle = Muzzle(facing, frame, lower);
            var volley = new ShotVolley(rangedWeapon, p);
            // a skill gun's shot carries the bullet attribute like a J shot: element, status and, once it triggers, the
            // affixes (a spread shot shares them over its pellets, PlayerController.EmitSingleRound)
            var mod = p.NextSkillBullet();
            var mixed = mod.mix?.Split(rangedWeapon.pellets);
            for (int pellet = 0; pellet < rangedWeapon.pellets; pellet++)
            {
                // 主创 12-25 「子弹太规则了」: every grain its own way, a little sooner or later, faster or slower. Across the floor each keeps to its
                // own share of the spread, so a shot still reaches as many as it did
                float lane = rangedWeapon.pellets > 1 ? 2f * (pellet + Random.value) / rangedWeapon.pellets - 1f : Random.Range(-.1f, .1f);
                float wide = RangedSkillId switch { "origin-12" => 8f, "ts-12" => 5.5f, "twin-uzi" => 4f, _ => 1f };
                float lift = (Random.value + Random.value - 1f) * wide;
                Shot.Spawn(rangedWeapon, muzzle.x + facing * Random.Range(0f, rangedWeapon.pellets > 1 ? .3f : .12f), p.Depth, muzzle.y - p.Body.GroundPoint.y, facing,
                    lane * (rangedWeapon.pellets > 1 ? rangedWeapon.spreadDepth : 1f), down, PlayerController.DepthTolerance,
                    owner:p, source:DamageSource.Skill, element:mod.element, status:mod.status, statusStacks:mod.stacks,
                    extraPierce:mod.extraPierce, tint:mod.color, procCoef:rangedWeapon.PelletProcCoef, volley:volley,
                    liftDeg:lift, speedMul:Random.Range(.86f, 1.12f), round:mixed != null ? mixed[pellet] : mod.round, move:RangedGuide(RangedSkillId));
            }
            GunFx.Fire(rangedWeapon.gun, muzzle, facing, down, p.Body.SortingOrder + 9, DepthBody.ScreenY(p.Depth));
            if (RangedSkillId == "ts-12") QuietShot();
            else if (!lower) GameAudio.Action(RangedSkillId == "origin-12" ? GameAudio.Cue.OriginShot : rangedWeapon.blunderbuss ? GameAudio.Cue.Heavy : GameAudio.Cue.Shot, p.X);
            if (lower) RangedNearRounds++; else if (RangedSkillId == "twin-uzi") RangedFarRounds++;
            RangedRounds++;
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
        /// ends it for good: it never resumes before the next 双管齐下.
        bool DoubleBarrelRecoil()
        {
            if (doubleBarrelPhase < 0 || !doubleBarrelActor) return false;
            if (p.ShotsFired != doubleBarrelShot) { doubleBarrelPhase = -1; return false; }
            float age = Time.time - doubleBarrelFiredAt;
            float recoil = FrameTime(doubleBarrelActor, doubleBarrelActor.FrameCount) - FrameTime(doubleBarrelActor, doubleBarrelActor.projectileReleaseFrame);
            bool still = age < recoil && !p.Moving && actionClip == null && armor == null;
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
                GameMixer.Route(tsAudio, GameMixer.Group.Effects);
            }
            if (tsAudio.clip) tsAudio.PlayOneShot(tsAudio.clip, .09f);
        }

        internal bool RangedPose(out LayeredClip clip, out int frame)
        {
            clip = rangedActor; frame = 0;
            if (!RangedBusy)
            {
                if (PuttingAway(out clip, out frame) || PuttingHeavyAway(out clip, out frame)) return true;
                if (!DoubleBarrelRecoil()) return false;
                clip = doubleBarrelActor;
                // never before the shot frame: at age 0 the float sums can come out a hair short and give the frame before it
                frame = Mathf.Max(clip.projectileReleaseFrame, FumboFrame(clip, FrameTime(clip, clip.projectileReleaseFrame) + (Time.time - doubleBarrelFiredAt)));
                return true;
            }
            doubleBarrelPhase = -1;   // a ranged skill has his hands
            if (!clip) return false;
            float since = RangedElapsed - rangedLastShot;
            if (IsSupplyGun(RangedSkillId)) return GunPose(out clip, out frame);
            if (HeavyDrawn) { HeavyPose(out clip, out frame); return true; }
            frame = RangedSkillId switch {
                "sixgun" => SixgunPose(),
                "flamethrower" when RangedRounds > 0 => 2 + RangedRounds % 2,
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

        /// A skill gun's shot (巴克's Ua guns): not a charged one, whatever the last J shot was.
        internal BulletMod NextSkillBullet()
        {
            LastRangedPower = 1f;
            return NextBullet();
        }

        /// 双乌兹's two guns on one beat: one attribute roll, both bullets carry it (PlayerController.Ammo).
        internal void OpenSkillVolley() => OpenVolley();
        internal void CloseSkillVolley() => CloseVolley();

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
