using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class BuckSkillCombat
    {
        static readonly Dictionary<string, LayeredClip> fumboClips = new();
        readonly List<BuckFumboCompanion> troop = new();
        readonly object armorStats = new();
        GameObject orbit;
        float orbitUntil, armorUntil, actionStarted, impactAt, nextRigShot, rigBufferedUntil;
        bool rigTriggerHeld;
        string armor, actionClip, pendingSummon;
        bool swinging, ownsVajra;
        string armorRestTake;
        float armorRestStarted;
        BuckFumboCompanion recorder;
        int spareRounds, regularBeforeRig, rigMagazine = -1;
        bool showRelayCatch;
        float shellTimeLeft, relayShellLength, relayHandoffAt = float.NegativeInfinity;
        bool relayIssued;
        const float CatchSeconds = .19f, SecondsPerShell = .67f;

        internal bool HasOrbitShield => orbit && ReferenceEquals(p.ShieldSource, this) && p.ShieldHp > 0f && Time.time < orbitUntil;
        internal int ActiveRelaySlot { get; private set; }
        internal int RelaySwaps { get; private set; }
        internal int RelayLoads { get; private set; }
        internal int RelayBackupRounds => spareRounds;
        internal bool RelayLoading => recorder && shellTimeLeft > 0f;
        internal bool ShowingRelayCatch => showRelayCatch && CanPassShotgun && RelayHandoffAge < .38f &&
            p.State is PlayerState.Free or PlayerState.Attack or PlayerState.Air && p.CastingSkill == null && actionClip == null;
        internal float RelayHandoffAge => Time.time - relayHandoffAt;
        internal const float RelayWeaponContact = .16f;
        internal bool RelayGunInFlight => CanPassShotgun && RelayHandoffAge < RelayWeaponContact;
        internal bool RecentlyReceivedShell(float buffer) => CanPassShotgun && p.Ammo > 0 && RelayHandoffAge <= buffer;
        internal float RelayShellProgress => RelayLoading ? Mathf.Clamp01(1f - shellTimeLeft / relayShellLength) : -1f;
        internal int RelayShellsSeated { get; private set; }
        internal bool WaitingForRelay => CanPassShotgun && p.Ammo == 0 && spareRounds == 0 && RelayLoading;
        bool CanPassShotgun => recorder && p && p.IsAlive && !p.Brawler && !RangedBusy && armor == null &&
            p.Def?.weaponId == "shotgun-basic" && p.View.weapon && p.View.weapon.id == p.Def.weaponId;
        internal int BackupShots { get; private set; }
        internal int ShotsWhileRelayLoading { get; private set; }
        internal int FamiliarShots { get; private set; }
        internal int FamiliarStrikes { get; private set; }
        internal int RigShots { get; private set; }
        internal string FumboArmor => armor;
        internal Transform OrbitAttachment => orbit ? orbit.transform : null;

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
            if (id.StartsWith("relay-") && BuckRecorderArt.ResolveClip(id) is LayeredClip relay) return relay;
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
            if (BuckFumboMotion.ResolveSprite(name) is Sprite motion) return motion;
            if (BuckRecorderArt.ResolveSprite(name) is Sprite frameArt) return frameArt;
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
                case "orbit-shield":
                    if (!orbit)
                    {
                        orbit = Instantiate(Resources.Load<GameObject>("BuckSkills/Parts/shield-orbit-attachment"));
                        var body = p.View.transform.Find("Body").GetComponent<SpriteRenderer>();
                        orbit.GetComponent<BuckShieldOrbit>().Bind(p.View.transform, body);
                        LanVisual.Track(orbit.transform);
                    }
                    orbitUntil = Time.time + BuckKit.ShieldSeconds;
                    p.GiveShield(BuckKit.ShieldHp, BuckKit.ShieldSeconds, new Color32(161, 213, 231, 255), this);
                    return true;
                case "ape-knight":
                case "cudgel-king":
                case "ape-rig":
                    EndArmor();
                    armor = id;
                    armorUntil = Time.time + BuckKit.VajraSeconds;
                    if (id == "ape-rig" && p.Kit is BuckKit kit)
                    {
                        regularBeforeRig = p.Ammo;
                        p.ExchangeBuckMagazine(rigMagazine < 0 ? p.Def.ammo : rigMagazine);
                        ownsVajra = kit.State != BuckKit.Phase.Vajra;
                        if (ownsVajra) kit.DevVajra();
                        BeginFumboAction("armor-rig");
                        nextRigShot = 0f;
                    }
                    else
                    {
                        p.Stats.Add(StatMod.Pct(Stat.DamageTaken, -.30f), armorStats);
                        StartSwing();
                    }
                    return true;
                case "harmonica":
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
            var strike = BuckFumboMotion.Clip(knight ? "knight-strike" : "king-strike");
            BeginFumboAction(strike ? strike.id : knight ? "armor-knight" : "armor-king");
            var clip = FumboClip(actionClip);
            impactAt = actionStarted + FrameTime(clip, clip.impactFrame);
            GameAudio.Swing(p, 2);
        }

        internal bool TryFumboMelee()
        {
            if (armor != "ape-knight" && armor != "cudgel-king") return false;
            if (p.IsAlive && (p.State == PlayerState.Free || p.State == PlayerState.Air) && actionClip == null) StartSwing();
            return true;
        }

        internal bool TryFumboAttack(float power)
        {
            if (TryFumboMelee()) return true;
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
                    procCoef: p.Def.PelletProcCoef, volley: volley, liftDeg: Mathf.Lerp(-6f, 6f, t));
            }
            var flash = FumboClip("fx-ape-rig");
            if (flash) BuckRangedEffect.Play(flash, muzzle, p.Facing, p.Body.SortingOrder + 5, .20f);
            else Fx.MuzzleFlash(muzzle, p.Facing > 0 ? 0 : 180, p.Body.SortingOrder + 5, 1.8f);
            GameAudio.Shot(p.CharIndex, p.X);
            p.RecordRigShot(muzzle, power);
            RigShots++;
            CombatEvents.Attack(p, p, DamageSource.Skill);
        }

        internal bool FumboPose(out LayeredClip clip, out int frame)
        {
            clip = null;
            frame = 0;
            if (!p || p.Hp <= 0) return false;
            bool rigAttacking = armor == "ape-rig" && (p.State == PlayerState.Punch || p.State == PlayerState.Melee ||
                p.InAirMelee);
            if (actionClip != null && !(rigAttacking && (actionClip == "armor-rig" || actionClip == "rig-shot")))
            {
                clip = FumboClip(actionClip);
                int first = actionClip == "rig-shot" ? RigFireFrame(clip) : 0;
                frame = FumboFrame(clip, Time.time - actionStarted + FrameTime(clip, first));
            }
            else if (armor == "ape-rig")
            {
                clip = FumboClip(p.InAirMelee ? "rig-dive" : rigAttacking ? "rig-punch" : "armor-rig");
                if (!clip || clip.FrameCount == 0) return false;
                frame = clip.FrameCount - 1;
                if (rigAttacking)
                {
                    var underlying = p.View.clip;
                    frame = underlying && underlying.FrameCount > 1
                        ? Mathf.RoundToInt(Mathf.Clamp01(p.View.frame / (float)(underlying.FrameCount - 1)) * (clip.FrameCount - 1)) : 0;
                }
            }
            else if (armor != null) clip = ArmorRestPose(out frame);
            else if (ShowingRelayCatch)
                clip = BuckRecorderArt.Buck(RelayHandoffAge, out frame)?.clip;
            return clip;
        }

        LayeredClip ArmorRestPose(out int frame)
        {
            bool knight = armor == "ape-knight";
            string take = p.State switch
            {
                PlayerState.Hurt => knight ? "knight-hurt" : "king-hurt",
                PlayerState.Down => knight ? "knight-down" : "king-down",
                PlayerState.Air => knight ? "knight-air" : "king-air",
                _ when p.Moving || p.State == PlayerState.Dodge => knight ? "knight-walk" : "king-walk",
                _ => knight ? "knight-idle" : "king-idle"
            };
            if (take != armorRestTake) { armorRestTake = take; armorRestStarted = Time.time; }
            var clip = BuckFumboMotion.Clip(take);
            frame = 0;
            if (!clip) return FumboClip(knight ? "armor-knight" : "armor-king");
            if (p.State == PlayerState.Down) frame = p.KnockdownPose;
            else if (p.State == PlayerState.Air) frame = p.AirbornePose;
            else frame = BuckFumboMotion.At(clip, Time.time - armorRestStarted, p.State != PlayerState.Hurt);
            return clip;
        }

        internal void TickFumbo(float dt)
        {
            if (orbit && !HasOrbitShield) { Destroy(orbit); orbit = null; }
            if (armor != null && (armor == "ape-rig" && p.Kit is BuckKit kit
                    ? kit.State != BuckKit.Phase.Vajra : Time.time >= armorUntil)) EndArmor();
            if ((p.State == PlayerState.Hurt || p.State == PlayerState.Down) &&
                actionClip is "fmb-knight-strike" or "fmb-king-strike")
            {
                swinging = false;
                actionClip = null;
            }
            if (armor == "ape-rig" && !RangedBusy && !MeleeActive && (rigTriggerHeld || Time.time < rigBufferedUntil)) TryFireRig();
            if (actionClip != null && Time.time >= impactAt && (swinging || pendingSummon != null))
            {
                if (swinging)
                {
                    bool knight = armor == "ape-knight";
                    float length = knight ? 2.1f : 3.55f;
                    int damage = p.Def.meleeDamage;
                    FumboEffect(armor, knight ? .91f : 1.26f, knight ? .82f : 1.05f);
                    Floor.HitArea(p, p.X + p.Facing * length * .5f, p.Depth, length * .5f, .48f,
                        damage, damage, knight ? HitType.Down : HitType.Launch, 6f, 1f);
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
            TickRelay(dt);
            for (int i = troop.Count - 1; i >= 0; i--)
            {
                var member = troop[i];
                if (member) member.Step(dt);
                else troop.RemoveAt(i);
            }
        }

        void EndArmor()
        {
            if (armor == null) return;
            if (armor == "ape-rig" && p.Def?.id == "gorilla")
            {
                rigMagazine = p.Ammo;
                p.ExchangeBuckMagazine(regularBeforeRig);
            }
            if (ownsVajra && p.Kit is BuckKit kit) kit.EndVajra();
            p.Stats.RemoveSource(armorStats);
            ownsVajra = false;
            ReleaseRigTrigger();
            armor = null;
            armorRestTake = null;
            swinging = false;
            actionClip = null;
        }

        void SummonTroop(string id)
        {
            // Each instrument recalls its own formation. A repeat cast never duplicates the same pet.
            for (int i = troop.Count - 1; i >= 0; i--)
            {
                var member = troop[i];
                if (member && member.Instrument != id) continue;
                if (member) Destroy(member.gameObject);
                troop.RemoveAt(i);
            }
            switch (id)
            {
                case "harmonica": AddPet(id, "pet-harmonica", 0); break;
                case "leaf-flute": AddPet(id, "pet-orangutan", 0); break;
                case "golden-hair":
                    AddPet(id, "pet-sage", 0);
                    for (int i = 1; i <= 3; i++) AddPet(id, "pet-retinue", i);
                    break;
                case "recorder":
                    recorder = AddPet(id, "pet-recorder", 0);
                    if (!relayIssued)
                    {
                        // Issue the second real magazine only once for this actor, including camp recalls.
                        spareRounds = p.Def.ammo;
                        relayIssued = true;
                    }
                    if (spareRounds < p.Def.ammo && shellTimeLeft <= 0f) BeginRelayService();
                    if (CanPassShotgun && p.Ammo == 0 && spareRounds > 0) SwapRelay();
                    break;
            }
        }

        BuckFumboCompanion AddPet(string instrument, string clip, int index)
        {
            // The recorder monkey loads from behind Buck (rear spin hand-off).
            if (clip == "pet-recorder" && BuckRecorderArt.SpinActive)
            {
                float gap = BuckRecorderSpin.RearGap(p.X, p.Facing, p.minX, p.maxX);
                return CreatePet(instrument, clip, index, BuckRecorderSpin.RearX(p.X, p.Facing, p.minX, p.maxX), BuckRecorderSpin.RearDepth(p.Depth, gap));
            }
            float offset = clip == "pet-recorder" ? 1.52f : -1.1f - .35f * index;
            return CreatePet(instrument, clip, index, Mathf.Clamp(p.X + p.Facing * offset, p.minX, p.maxX), p.Depth);
        }

        BuckFumboCompanion CreatePet(string instrument, string clip, int index, float x, float depth)
        {
            var pet = new GameObject(clip).AddComponent<BuckFumboCompanion>();
            pet.transform.SetParent(p.transform.parent, false);
            pet.Bind(this, p, instrument, clip, index, x, depth);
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

        internal void SpawnZombie(float x, float depth) => CreatePet("ape-roar", "pet-zombie", 0, x, depth);
        internal void RecordPetAttack(bool shot) { if (shot) FamiliarShots++; else FamiliarStrikes++; }

        internal void OnBasicShotgunFired()
        {
            showRelayCatch = false;
            if (!CanPassShotgun) return;
            if (ActiveRelaySlot == 1) BackupShots++;
            if (RelayLoading) ShotsWhileRelayLoading++;
            if (p.Ammo == 0 && spareRounds > 0) SwapRelay();
        }

        void BeginRelayService(bool catching = true)
        {
            relayShellLength = SecondsPerShell / Mathf.Max(.25f, p.Stats.Get(Stat.ReloadSpeed));
            shellTimeLeft = spareRounds < p.Def.ammo ? relayShellLength + (catching ? CatchSeconds : 0f) : 0f;
        }

        void TickRelay(float dt)
        {
            if (!recorder || !p.IsAlive) return;
            if (shellTimeLeft > 0f && dt > 0f)
            {
                shellTimeLeft -= dt;
                if (shellTimeLeft <= 0f && spareRounds < p.Def.ammo)
                {
                    spareRounds++;
                    RelayShellsSeated++;
                    GameAudio.Action(spareRounds == 1 ? GameAudio.Cue.ShellFirst : GameAudio.Cue.ShellSecond, recorder.X, .96f);
                    if (spareRounds < p.Def.ammo) BeginRelayService(false);
                    else { shellTimeLeft = 0f; RelayLoads++; }
                }
            }
            if (CanPassShotgun && p.Ammo == 0 && spareRounds > 0) SwapRelay();
        }

        void SwapRelay()
        {
            // Only an empty equipped shotgun comes back. A partially loaded spare can go straight into use.
            int received = spareRounds;
            spareRounds = p.Ammo;
            p.ExchangeBuckMagazine(received);
            ActiveRelaySlot = 1 - ActiveRelaySlot;
            RelaySwaps++;
            relayHandoffAt = Time.time;
            showRelayCatch = true;
            BeginRelayService();
            recorder.Relay();
        }

        internal void ResetFumbo()
        {
            if (p) EndArmor();
            if (ActiveRelaySlot == 1 && p && p.Def?.id == "gorilla")
            {
                int second = p.Ammo;
                p.ExchangeBuckMagazine(spareRounds);
                spareRounds = second;
            }
            ActiveRelaySlot = 0;
            shellTimeLeft = 0f;
            relayHandoffAt = float.NegativeInfinity;
            showRelayCatch = false;
            recorder = null;
            if (p) p.RemoveShield(this);
            if (orbit) Destroy(orbit);
            orbit = null;
            foreach (var pet in troop) if (pet) Destroy(pet.gameObject);
            troop.Clear();
            pendingSummon = actionClip = null;
            swinging = false;
        }
    }
}
