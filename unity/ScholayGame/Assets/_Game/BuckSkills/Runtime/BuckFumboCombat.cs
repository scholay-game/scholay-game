using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class BuckSkillCombat
    {
        static readonly Dictionary<string, LayeredClip> fumboClips = new();
        readonly List<BuckFumboCompanion> troop = new();
        readonly object armorStats = new();
        static readonly StatMod[] RigMods =
            { StatMod.Pct(Stat.MoveSpeed, -0.3f), StatMod.Pct(Stat.Damage, 0.2f) };
        float armorPower = 1f;   // the armour's skill level (RunSkillTuning.Power), taken at the cast
        float actionStarted, impactAt, nextRigShot, rigBufferedUntil;
        bool rigTriggerHeld;
        string armor, actionClip, pendingSummon;
        bool swinging;
        string armorRestTake;
        float armorRestStarted, armorSteps;   // armorSteps: how far through its steps the walk is, in seconds of the clip
        int rigHits;   // HitsTaken when the rig last looked: a hit since then shakes it (super armour, he never staggers)
        float rigHurtAt = float.NegativeInfinity, rigAirAt = float.NegativeInfinity;
        bool walked;   // he was walking when he was last drawn (Moving is not yet known when the armour ticks)
        bool backSwing;   // the next swing of the sword or staff is the second one
        /// The three armours' own names in their pictures (BuckFumboMotion).
        static string ArmorRole(string armor) => armor switch { "ape-knight" => "knight", "cudgel-king" => "king", _ => "rig" };
        bool TakingOff => actionClip is "fmb-rig-off" or "fmb-knight-off" or "fmb-king-off";
        BuckFumboCompanion recorder;
        int regularBeforeRig, rigMagazine = -1;
        // 装弹手: when Buck's shotgun is empty they change guns (BuckGunExchange), and it is full from the moment it is in the hand.
        // Then he loads the next, which takes him RelayLoadSeconds; if Buck runs dry meanwhile he reloads by himself.
        // Measured (12-24, J tapped for 20 s): 1.6 s gives ten guns handed and about 390 damage a second against 290 without
        // him; 3 s gave six and about 345. With the change of guns drawn and him walking up on his own feet: ten guns, about 377
        // against 290 (six runs each).
        internal const float RelayLoadSeconds = 1.6f;
        /// When the loader has the next gun full; past: he holds one.
        internal float RelayReadyAt { get; private set; } = float.NegativeInfinity;
        internal bool RelayReady => Time.time >= RelayReadyAt;
        float relayEmptySince = -1f, relayHandoffAt = float.NegativeInfinity;
        /// Guns handed over since the summon route came up (checks and shots).
        internal int RelaySwaps { get; private set; }
        internal bool RecentlyReceivedShell(float buffer) => CanPassShotgun && p.Ammo > 0 && Time.time - relayHandoffAt <= buffer;
        /// Empty, not reloading yet, and the loader has a full gun to hand him: he neither reloads nor dry-fires, a press waits for the gun.
        internal bool WaitingForRelay => SwingingGun || CanPassShotgun && p.Ammo == 0 && !p.Reloading && RelayReady;
        bool CanPassShotgun => recorder && p && p.IsAlive && !p.Brawler && !RangedBusy && armor == null &&
            p.Def?.weaponId == "shotgun-basic" && p.View.weapon && p.View.weapon.id == p.Def.weaponId;
        internal int FamiliarShots { get; private set; }
        internal int FamiliarStrikes { get; private set; }
        internal int RigShots { get; private set; }
        internal string FumboArmor => armor;

        /// 主创 12-21: a move's damage × its skill level (RunSkillTuning.Power); 1 without a guide id.
        internal float SkillPower(string guide) =>
            string.IsNullOrEmpty(guide) || !p ? 1f : RunSkillTuning.Power(p, guide);

        internal static string FumboGuide(string id) => id switch {
            "ape-knight" => "gorilla.fumbo.ride.a", "cudgel-king" => "gorilla.fumbo.ride.b", "ape-rig" => "gorilla.fumbo.ride.ult",
            "browning" or FollowerInstrument => "gorilla.fumbo.summon.core", "leaf-flute" => "gorilla.fumbo.summon.b",
            "golden-hair" => "gorilla.fumbo.summon.ult", _ => null };

        /// 叶笛 / 金色毛发 still on (cast and not yet out, or its pets on the field): their cooldown waits (Skill.Lasting).
        internal bool Summoned(string id)
        {
            if (pendingSummon == id) return true;
            foreach (var pet in troop) if (pet && pet.Instrument == id) return true;
            return false;
        }

        internal static LayeredClip FumboClip(string id)
        {
            if (id.StartsWith(BuckFumboMotion.Prefix, System.StringComparison.Ordinal)) return BuckFumboMotion.ResolveClip(id);
            if (!fumboClips.TryGetValue(id, out var clip))
                fumboClips[id] = clip = Resources.Load<LayeredClip>("BuckSkills/Clips/" + id);
            return clip;
        }

        // Host actor snapshots contain the clip id. Standalone sprite snapshots contain
        // the imported sheet frame name, e.g. pet-harmonica_02.
        internal static LayeredClip ResolveSkillClip(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 40) return null;
            if (id.StartsWith(BuckFumboMotion.Prefix, System.StringComparison.Ordinal)) return BuckFumboMotion.ResolveClip(id);
            int dash = id.IndexOf('-');
            if (dash < 1) return null;
            switch (id.Substring(0, dash))
            {
                case "armor": case "base": case "fx": case "move": case "pet":
                case "relay": case "rig": case "uzi": case "world": break;
                default: return null;
            }
            for (int i = dash + 1; i < id.Length; i++)
            {
                char c = id[i];
                if ((c < 'a' || c > 'z') && (c < '0' || c > '9') && c != '-') return null;
            }
            return FumboClip(id);
        }

        internal static Sprite ResolveSkillSprite(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (WingSprite(name) is Sprite wing) return wing;
            if (BuckFumboMotion.ResolveSprite(name) is Sprite motion) return motion;
            if (name == "shotgun-basic" || name == "shotgun-basic_0")
                return FindAnyObjectByType<GameAssets>()?.Weapon("shotgun-basic")?.sprite;
            int sep = name.LastIndexOf('_');
            if (sep < 1 || name.Length != sep + 3 || !int.TryParse(name.Substring(sep + 1), out var frame)) return null;
            var clip = ResolveSkillClip(name.Substring(0, sep));
            return clip && frame >= 0 && frame < clip.FrameCount ? clip.body[frame] : null;
        }

        internal static float FrameTime(LayeredClip clip, int frame)
        {
            float seconds = 0;
            for (int i = 0; i < frame && i < clip.frameSeconds.Length; i++) seconds += clip.frameSeconds[i];
            return seconds;
        }

        internal static int FumboFrame(LayeredClip clip, float seconds)
        {
            for (int i = 0; i < clip.frameSeconds.Length; i++)
            {
                seconds -= clip.frameSeconds[i];
                if (seconds < 0) return i;
            }
            return clip.FrameCount - 1;
        }

        internal bool CastFumbo(string id)
        {
            switch (id)
            {
                case "mech-wings": return CastWings();
                case "ape-knight":
                case "cudgel-king":
                case "ape-rig":
                    TakeUp(id);
                    GameAudio.Action(GameAudio.Cue.ArmorOn, p.X);   // not in PutOn: a loaded game puts it on without a sound
                    if (id == "ape-rig") BeginFumboAction("armor-rig");
                    else StartSwing();
                    return true;
                case "recorder":
                case "leaf-flute":
                case "golden-hair":
                    pendingSummon = id;
                    swinging = false;
                    var blow = id == "golden-hair" ? BuckFumboMotion.Clip("golden-blow") : null;
                    BeginFumboAction(blow ? blow.id : "move-" + id);
                    impactAt = actionStarted + FrameTime(FumboClip(actionClip), FumboClip(actionClip).projectileReleaseFrame);
                    return true;
                default: return false;
            }
        }

        void BeginFumboAction(string id)
        {
            actionClip = id;
            actionStarted = Time.time;
            shotInAir = false;
        }

        void FumboEffect(string id, float x, float y)
        {
            var clip = FumboClip("fx-" + id);
            BuckRangedEffect.Play(clip, p.transform.position + new Vector3(p.Facing * x, y, 0f),
                p.Facing, p.Body.SortingOrder + 4, .28f, follow: p.transform);
        }

        void StartSwing()
        {
            pendingSummon = null;
            swinging = true;
            bool knight = armor == "ape-knight";
            // out of the air it comes down over his head; on the ground two swings take turns
            string role = knight ? "knight" : "king";
            bool falling = p.State == PlayerState.Air;
            var strike = BuckFumboMotion.Clip(role + (falling ? "-smash" : backSwing ? "-strike2" : "-strike")) ??
                BuckFumboMotion.Clip(role + "-strike");
            if (!falling) backSwing = !backSwing;
            BeginFumboAction(strike ? strike.id : knight ? "armor-knight" : "armor-king");
            var clip = FumboClip(actionClip);
            impactAt = actionStarted + FrameTime(clip, clip.impactFrame);
            // the armour's own weapon, its weight on the blow (as in BeginHeavy)
            GameAudio.Action(knight ? GameAudio.Cue.KnightSlash : GameAudio.Cue.StaffSweep, p.X, .86f, Mathf.Max(0f, impactAt - Time.time - (knight ? .14f : .09f)));
        }

        internal bool TryFumboAttack(float power)
        {
            if (ArmorFireEdge(true)) return true;   // a shot asked for some other way: the armour's J
            if (armor != "ape-rig") return false;
            TryFireRig();
            return true;
        }

        internal bool RigFireEdge(bool pressed)
        {
            if (armor != "ape-rig") return false;
            rigTriggerHeld = pressed;
            if (pressed)
            {
                rigBufferedUntil = Time.time + .16f;
                TryFireRig();
            }
            return true;
        }

        internal void ReleaseRigTrigger()
        {
            rigTriggerHeld = false;
            rigBufferedUntil = -1f;
        }

        void TryFireRig()
        {
            if (!p.IsAlive || Time.time < nextRigShot || (p.State != PlayerState.Free && p.State != PlayerState.Air)) return;
            bool unlimited = Dev.InfiniteAmmo || p.Stats.Has(ActorFlag.FreeAmmo);
            if (p.Ammo <= 0 && !unlimited)
            {
                if (p.State == PlayerState.Free) p.StartReload();
                return;
            }
            if (!unlimited) p.SetAmmo(p.Ammo-1);
            BeginFumboAction("rig-shot");
            rigBufferedUntil = -1f;
            nextRigShot = Time.time + .54f;
            FireRig();
        }

        static int RigFireFrame(LayeredClip clip) =>
            Mathf.Clamp(clip.projectileReleaseFrame >= 0 ? clip.projectileReleaseFrame : 1, 0, clip.FrameCount-1);

        void FireRig()
        {
            var clip = FumboClip("rig-shot");
            var offset = clip && clip.HasBakedWeapon ? clip.bakedMuzzle[RigFireFrame(clip)] : new Vector2(1.80f,2.22f);
            var scale = p.View.transform.lossyScale;
            float height = p.Body.height + offset.y * Mathf.Abs(scale.y);
            var muzzle = Floor.Point(p.X + p.Facing * offset.x * Mathf.Abs(scale.x), p.Depth, height);
            const float power=1.7f;
            var volley = new ShotVolley(p.Def, p);
            for (int i = 0; i < p.Def.pellets; i++)
            {
                float t = i / (float)(p.Def.pellets - 1);
                Shot.Spawn(p.Def, muzzle.x, p.Depth, height, p.Facing, Mathf.Lerp(-1f, 1f, t), false,
                    PlayerController.DepthTolerance, power, owner: p, source: DamageSource.Skill,
                    procCoef: p.Def.PelletProcCoef, volley: volley, liftDeg: Mathf.Lerp(-6f, 6f, t), move: FumboGuide("ape-rig"));
            }
            var flash = FumboClip("fx-ape-rig");
            if (flash) BuckRangedEffect.Play(flash, muzzle, p.Facing, p.Body.SortingOrder + 5, .20f);
            else Fx.MuzzleFlash(muzzle, p.Facing > 0 ? 0 : 180, p.Body.SortingOrder + 5, 1.8f);
            GameAudio.At(GameAudio.Cue.RigShot, p.X);   // each guest plays its own (LanWorldView, rigShotSerial)
            p.RecordRigShot(muzzle, power);
            RigShots++;
            CombatEvents.Attack(p, p, DamageSource.Skill);
        }

        internal bool FumboPose(out LayeredClip clip, out int frame)
        {
            clip = null;
            frame = 0;
            if (!p || p.Hp <= 0) return false;
            walked = p.Moving;
            if (WornArmor) return WornPose(out clip, out frame);
            if (shotInAir && actionClip == "rig-shot" && p.State != PlayerState.Air) actionClip = null;   // he has come down: the landing, not the rest of a standing shot
            bool rigAttacking = armor == "ape-rig" && (p.State == PlayerState.Punch || p.State == PlayerState.Melee ||
                p.InAirMelee);
            if (armor == "ape-rig" && LadderPose("rig", out frame) is { } climb) clip = climb;   // over a move the ladder caught him in
            else if (RigWalksFiring && BuckFumboMotion.Clip("rig-walkfire") is LayeredClip walkFire)
            {   // the legs walk under the gun; the shot's own two frames only stand
                clip = walkFire;
                frame = BuckFumboMotion.At(clip, Time.time, true);
            }
            else if (actionClip == "rig-shot" && !rigAttacking && p.State == PlayerState.Air && BuckFumboMotion.Clip("rig-airshot") is LayeredClip airShot)
            {   // legs tucked, the gun kicking back; its barrel is where the standing shot has it
                clip = airShot;
                shotInAir = true;
                rigAirAt = Time.time;
                frame = BuckFumboMotion.At(clip, Time.time - actionStarted, false);
            }
            else if (actionClip != null && !(rigAttacking && (actionClip == "armor-rig" || actionClip == "rig-shot")))
            {
                clip = FumboClip(actionClip);
                int first = actionClip == "rig-shot" ? RigFireFrame(clip) : 0;
                frame = FumboFrame(clip, Time.time - actionStarted + FrameTime(clip, first));
            }
            else if (rigAttacking)
            {
                bool second = (p.State == PlayerState.Punch ? p.PunchStage : p.ActiveMeleeStage) % 2 == 1;
                clip = BuckFumboMotion.Clip(p.InAirMelee ? "rig-dive" : second ? "rig-punch2" : "rig-punch1");
                bool timed = clip && clip.impactFrame >= 0;
                if (!clip) clip = FumboClip(p.InAirMelee ? "rig-dive" : "rig-punch");
                if (!clip || clip.FrameCount == 0) return false;
                var underlying = p.View.clip;
                if (timed && underlying)
                {   // its fist is out on the frame the blow lands
                    int lands = Mathf.Max(1, underlying.impactFrame), now = p.View.frame, last = clip.FrameCount - 1;
                    frame = now < lands ? now * clip.impactFrame / lands : Mathf.Min(last, clip.impactFrame +
                        Mathf.RoundToInt((now - lands) / (float)Mathf.Max(1, underlying.FrameCount - 1 - lands) * (last - clip.impactFrame)));
                }
                else frame = underlying && underlying.FrameCount > 1
                    ? Mathf.RoundToInt(Mathf.Clamp01(p.View.frame / (float)(underlying.FrameCount - 1)) * (clip.FrameCount - 1)) : 0;
            }
            else if (armor == "ape-rig") clip = RigReloadPose(out frame) ?? RigRestPose(out frame);
            return clip;
        }

        /// 猿骑重铠 and 大圣重铠 going on, drawn over their cast. Null when he already wears one: that body keeps its own picture.
        internal static LayeredClip PutOnClip(LayeredClip now, string guide)
        {
            if (now && now.id != null && (now.id.StartsWith("armor-") || now.id.StartsWith("rig-") || now.id.StartsWith(BuckFumboMotion.Prefix))) return null;
            return guide switch { "gorilla.fumbo.ride.a" => BuckFumboMotion.Clip("knight-on"), "gorilla.fumbo.ride.b" => BuckFumboMotion.Clip("king-on"), _ => null };
        }

        /// Standing still and loading: he tips the gun up, then a shell goes in for each turn of the count. On the move the legs win.
        LayeredClip RigReloadPose(out int frame)
        {
            frame = 0;
            if (!p.Reloading) { rigLoading = false; return null; }
            if (!rigLoading) { rigLoading = true; rigLoadFrom = Time.time; }
            var clip = p.ReloadMoving ? null : BuckFumboMotion.Clip("rig-reload");
            float lifted = Time.time - rigLoadFrom;
            if (lifted < .2f) { rigLoadLifted = p.ReloadProgress; frame = (int)(lifted / .1f); }
            else
            {
                if (p.ReloadProgress < rigLoadLifted) rigLoadLifted = 0f;   // the next shell
                frame = 2 + Mathf.Clamp((int)(Mathf.InverseLerp(rigLoadLifted, 1f, p.ReloadProgress) * 4f), 0, 3);
            }
            return clip;
        }
        bool rigLoading, shotInAir;
        float rigLoadFrom, rigLoadLifted;

        bool RigWalksFiring => armor == "ape-rig" && p.State == PlayerState.Free && p.Moving &&
            (actionClip == "rig-shot" || actionClip == null && Time.time < nextRigShot + .12f);

        /// 猿之重械 with nothing to do but stand, walk, be in the air or shake under a blow.
        LayeredClip RigRestPose(out int frame)
        {
            if (p.State == PlayerState.Air) rigAirAt = Time.time;
            bool walks = p.Moving || p.Reloading && p.ReloadMoving;
            bool landing = !walks && Time.time - rigAirAt < .13f, hurt = Time.time - rigHurtAt < .42f;
            string take = p.State == PlayerState.Air || landing ? "rig-air" : hurt ? "rig-hurt" : walks ? "rig-walk" : "rig-idle";
            if (take != armorRestTake) { armorRestTake = take; armorRestStarted = Time.time; }
            var clip = BuckFumboMotion.Clip(take);
            if (!clip)
            {   // no such pictures: the old single stance
                clip = FumboClip("armor-rig");
                frame = clip ? clip.FrameCount - 1 : 0;
                return clip;
            }
            frame = take == "rig-air" ? p.State == PlayerState.Air ? p.AirbornePose : 3
                : hurt ? BuckFumboMotion.At(clip, Time.time - rigHurtAt, false)
                : BuckFumboMotion.At(clip, Time.time - armorRestStarted, true);
            if (take == "rig-walk") ArmorSteps(clip, frame, false);
            return clip;
        }

        /// The armour is broken: he climbs out while the rig sinks into the floor, or drops the plates and the weapon. Walking off
        /// (or doing anything else) leaves only what falls from him sinking where he stood: the picture never slides along.
        void LeaveArmor(string role)
        {
            if (!BuckFumboMotion.Clip(role + "-off")) return;
            BeginFumboAction(BuckFumboMotion.Prefix + role + "-off");
            CheckArmorLeft();
        }

        void CheckArmorLeft()
        {
            if (!TakingOff || p.State == PlayerState.Free && !walked) return;
            string role = actionClip.Substring(BuckFumboMotion.Prefix.Length).Replace("-off", "");
            actionClip = null;
            if (p.State == PlayerState.Air) return;
            var scrap = BuckFumboMotion.Clip(role + "-scrap");
            if (scrap) BuckRangedEffect.Play(scrap, p.transform.position, p.Facing, p.Body.SortingOrder - 1, .35f, solid: true);
        }

        internal void TickFumbo(float dt)
        {
            TickWings();
            KeepArmor();
            CheckArmorLeft();
            if (armor == "ape-rig" && p.HitsTaken != rigHits) { rigHits = p.HitsTaken; rigHurtAt = Time.time; }
            if ((p.State == PlayerState.Hurt || p.State == PlayerState.Down) &&
                (armor is "ape-knight" or "cudgel-king") && actionClip != null &&
                actionClip.StartsWith(BuckFumboMotion.Prefix, System.StringComparison.Ordinal))
            {
                swinging = false;
                heavy = null;
                actionClip = null;
            }
            if (WornArmor) TickWorn();
            if (armor == "ape-rig" && !RangedBusy && !MeleeActive && (rigTriggerHeld || Time.time < rigBufferedUntil)) TryFireRig();
            if (actionClip != null && Time.time >= impactAt && (swinging || pendingSummon != null))
            {
                if (swinging)
                {
                    bool knight = armor == "ape-knight";
                    float length = knight ? 2.1f : 3.55f;
                    int damage = Mathf.RoundToInt(p.Def.meleeDamage * armorPower);
                    FumboEffect(armor, knight ? .91f : 1.26f, knight ? .82f : 1.05f);
                    Floor.HitArea(p, p.X + p.Facing * length * .5f, p.Depth, length * .5f, .48f,
                        damage, damage, knight ? HitType.Down : HitType.Launch, 6f, 1f, move: FumboGuide(armor));
                    CombatEvents.Attack(p, p, DamageSource.Melee);
                    swinging = false;
                }
                if (pendingSummon != null)
                {
                    FumboEffect(pendingSummon, .5f, 1.44f);
                    SummonTroop(pendingSummon);
                    pendingSummon = null;
                }
            }
            if (actionClip != null)
            {
                var clip = FumboClip(actionClip);
                if (Time.time - actionStarted >= FrameTime(clip, clip.FrameCount)) actionClip = null;
            }
            TickRelay();
            for (int i = troop.Count - 1; i >= 0; i--)
            {
                var member = troop[i];
                if (member && Time.time >= member.LeaveAt)
                {   // an active summon's time is up (SkillRules.SummonSeconds): it goes the way a recast sends it
                    member.Leave();
                    Destroy(member.gameObject);
                    member = null;
                }
                if (member) member.Step(dt);
                else troop.RemoveAt(i);
            }
        }

        internal void EndArmor()
        {
            if (armor == null) return;
            if (armor == "ape-rig" && p.Def?.id == "gorilla")
            {
                rigMagazine = p.Ammo;
                p.ExchangeBuckMagazine(regularBeforeRig);
            }
            if (armor == "ape-rig")
            {
                p.SetSkin(null);
                p.SetBrawler(false);
            }
            p.Stats.RemoveSource(armorStats);
            ReleaseRigTrigger();
            armor = null;
            armorRestTake = null;
            swinging = false;
            heavy = null;
            actionClip = null;
        }

        void SummonTroop(string id)
        {
            // Each instrument recalls its own formation. A repeat cast never duplicates the same pet.
            for (int i = troop.Count - 1; i >= 0; i--)
            {
                var member = troop[i];
                if (member && member.Instrument != id) continue;
                if (member) { member.Leave(); Destroy(member.gameObject); }
                troop.RemoveAt(i);
            }
            // 主创 12-21: active summons stay SkillRules.SummonSeconds, their blows × the skill's level taken now
            float leaveAt = Time.time + SkillRules.SummonSeconds, power = SkillPower(FumboGuide(id));
            switch (id)
            {
                case "leaf-flute": AddPet(id, "pet-orangutan", 0).Summoned(leaveAt, power); break;
                case "golden-hair":
                    AddPet(id, "pet-sage", 0).Summoned(leaveAt, power);
                    for (int i = 1; i <= 3; i++) AddPet(id, "pet-retinue", i).Summoned(leaveAt, power);
                    break;
                case "recorder":
                    recorder = AddPet(id, "pet-recorder", 0);
                    RelayReadyAt = float.NegativeInfinity;   // he comes with a full gun
                    break;
            }
        }

        BuckFumboCompanion AddPet(string instrument, string clip, int index)
        {
            float offset = clip == "pet-sage" ? -1.3f : clip == "pet-retinue" ? -1.4f - .75f * index : -1.25f - .35f * index;
            return CreatePet(instrument, clip, index, Mathf.Clamp(p.X + p.Facing * offset, p.minX, p.maxX), p.Depth);
        }

        BuckFumboCompanion CreatePet(string instrument, string clip, int index, float x, float depth)
        {
            var pet = new GameObject(clip).AddComponent<BuckFumboCompanion>();
            pet.transform.SetParent(p.transform.parent, false);
            var at = SummonLegs.Beside(new Vector2(p.X, p.Depth), new Vector2(x, depth));
            pet.Bind(this, p, instrument, clip, index, at.x, at.y);
            troop.Add(pet);
            return pet;
        }

        // A pet's place in the troop: its slot among the brawlers already on the same enemy (SummonSlots.Around) and its
        // rank among the pets that follow Buck (SummonSlots.Follow). Troop order decides, so the places never swap.
        internal int SlotOf(BuckFumboCompanion pet, Enemy target, out int followRank)
        {
            int slot = 0;
            followRank = 0;
            foreach (var member in troop)
            {
                if (member == pet) break;
                if (!member || !member.Follows) continue;
                followRank++;
                if (target && member.Brawler && member.Engaged == target) slot++;
            }
            return slot;
        }

        internal bool LoaderOut => recorder;

        /// How many of the troop before this pet are on that foe.
        internal int OnFoe(BuckFumboCompanion pet, Enemy foe)
        {
            int count = 0;
            foreach (var member in troop)
            {
                if (member == pet) break;
                if (member && member.Engaged == foe) count++;
            }
            return count;
        }

        // 拆件猴 (勃朗宁小猴 before summons-v2), the summon core since 0.2.0 M3 (被动「多一个随从」, PlayerController.AddFollower): a monkey
        // with the torn-off gun arm of a mech, dropping in where the enemy fell. Its own instrument keeps it out of the instruments' recalls (SummonTroop).
        const string FollowerInstrument = "passive";

        internal int Followers
        {
            get
            {
                int count = 0;
                foreach (var pet in troop) if (pet && pet.Instrument == FollowerInstrument) count++;
                return count;
            }
        }

        internal bool AddFollower(Enemy victim)
        {
            if (!p || !p.IsAlive) return false;
            float x = victim ? Mathf.Clamp(victim.X, p.minX, p.maxX) : Mathf.Clamp(p.X - p.Facing * 1.1f, p.minX, p.maxX);
            var pet = CreatePet(FollowerInstrument, "pet-harmonica", Followers, x, victim ? victim.Depth : p.Depth);
            pet.Summoned(float.PositiveInfinity, SkillPower(FumboGuide(FollowerInstrument)));   // FollowerFuse times it
            LastFollower = pet.gameObject;
            return true;
        }

        /// The follower AddFollower just made, for its fuse (PlayerController.AddFollower).
        internal GameObject LastFollower { get; private set; }

        /// Its fuse blew: out of the troop (the fuse destroys it).
        internal void DropFollower(GameObject follower)
        {
            for (int i = troop.Count - 1; i >= 0; i--)
            {
                if (troop[i] && troop[i].gameObject != follower) continue;
                if (troop[i]) troop[i].Leave();
                troop.RemoveAt(i);
            }
        }

        internal void ClearFollowers()
        {
            for (int i = troop.Count - 1; i >= 0; i--)
            {
                if (troop[i] && troop[i].Instrument != FollowerInstrument) continue;
                if (troop[i]) Destroy(troop[i].gameObject);
                troop.RemoveAt(i);
            }
        }

        internal void RecordPetAttack(bool shot) { if (shot) FamiliarShots++; else FamiliarStrikes++; }

        /// He walks into another room alone: the troop is gone at once, the loader with it. His armour stays on him.
        internal void SendTroopAway()
        {
            foreach (var pet in troop) if (pet) { LanVisual.End(pet); Destroy(pet.gameObject); }
            troop.Clear();
            EndExchange();
            recorder = null;
            relayEmptySince = -1f;
            relayHandoffAt = RelayReadyAt = float.NegativeInfinity;
            if (pendingSummon != null) pendingSummon = actionClip = null;
        }

        internal void ResetFumbo()
        {
            if (p) EndArmor();
            relayHandoffAt = RelayReadyAt = float.NegativeInfinity;
            EndExchange();
            recorder = null;
            EndWings();
            foreach (var pet in troop) if (pet) Destroy(pet.gameObject);
            troop.Clear();
            pendingSummon = actionClip = null;
            swinging = false;
        }
    }
}
