using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    public enum PlayerState { Free, Attack, Air, Dodge, Reload, Melee, Cast, Hurt, Down, Dead, Punch }

    /// Player on the DNF-style depth floor, one of four characters selected before entering the game.
    /// Tapping the ranged button fires once. Holding draws the weapon and releasing fires the charged shot.
    /// Ordinary jump shots briefly hover. Charged shots follow the existing jump and reach farther forward.
    /// Keyboard: WASD/arrows move, J ranged (on an empty magazine J reloads), K melee, L back-hop (direction + L dodge),
    /// Space jump, U/I/O action page (skills / consumables / equipment), 1-0 use the slot on that page.
    /// Gamepad: stick move, West/RT ranged, North melee, East back-hop (with the stick: dodge), South jump, LB next page,
    /// D-pad left/right pick a slot, RB use it.
    /// Combat goes through the shared systems (SYSTEMS.md): stats, damage, events, statuses, forms, gauges.
    [RequireComponent(typeof(LayeredCharacterView), typeof(DepthBody))]
    public partial class PlayerController : MonoBehaviour, ICombatant, IHasGauges
    {
        // Feel numbers: static (not const) so the developer panel can tune them live; defaults live in Tuning.cs.
        public static float DrawSeconds = 0.05f, SheatheSeconds = 1.0f, DepthTolerance = 0.35f;
        public static float AirShotAngle = 40f, AirHover = 0.15f, DodgeInvuln = 0.25f, DodgeSeconds = 0.36f;
        public static int MaxAirShots = 3;
        /// The jump (2026-12-11): built from its height and timing rather than one gravity. It rises in about 0.33 s
        /// (JumpSpeed, JumpGravity), slows to half gravity while slower than ApexHangSpeed so the top hangs a moment,
        /// and falls JumpFallGravity times harder, about 0.26 s down. Peak about 1.7 (a little over at high frame rates), about 0.65 s in the air (it was a
        /// symmetric 1.7 / 0.72 s arc at 26). Before: rise and fall alike, which read floaty on the way down.
        public static float JumpSpeed = 10.6f, JumpGravity = 32f, JumpFallGravity = 1.6f, ApexHangSpeed = 1.5f, ApexHangGravity = .5f;
        /// A jump pressed while the hero cannot jump yet (an attack's recovery, a landing) still jumps if the hero is free
        /// again within this long.
        public static float JumpBufferSeconds = .1f;
        /// Everything else that flies under gravity: knock-downs, back-hops, the dive.
        public static float Gravity = 26f;
        float jumpBuffer;

        /// Gravity on a jump going at vertical speed vz.
        internal static float JumpGravityAt(float vz) =>
            JumpGravity * (Mathf.Abs(vz) < ApexHangSpeed ? ApexHangGravity : 1f) * (vz < 0f ? JumpFallGravity : 1f);

        /// How far through a jump the hero is at vertical speed vz, 0 at take-off, .5 at the top, 1 on landing; the fall
        /// lands faster than it took off (JumpFallGravity), so each half is measured against its own end speed.
        internal static float JumpProgress(float vz) => vz >= 0f
            ? .5f * (1f - Mathf.Clamp01(vz / JumpSpeed))
            : .5f + .5f * Mathf.Clamp01(-vz / (JumpSpeed * Mathf.Sqrt(JumpFallGravity)));
        /// Air shots start only this high (jump peak is about 1.7): a shot pressed at take-off waits until here,
        /// otherwise its hover would freeze the jump at the floor and the shot would hit the player's own feet.
        public static float MinAirShotHeight = 0.8f;   // 0.9 until the 12-11 jump: keeps the 0.48 s window for three shots
        static readonly float[] FireFrameMs = { 60, 80, 120 };

        public GameAssets assets;
        public float minX = -8.8f, maxX = 37.6f;
        public int maxHp = 100;
        [Tooltip("Automated playtest input: x = sideways, y = depth.")] public Vector2 autoMove;
        public bool autoFire;
        internal bool autoFirePress;
        public bool keyboardEnabled = true;
        public int LanSeat { get; internal set; } = -1;
        internal LevelDirector Level { get; set; }
        internal SoloCompanion Companion { get; set; }
        bool soloWaiting;

        internal void WaitAtCamp()
        {
            RhinoMachines.LeaveSeat(this);
            if (TryGetComponent<RhinoMachines>(out var machines)) machines.Withdraw();
            if (rhinoStrikes) rhinoStrikes.CancelAction();
            ResetLanInput();
            Kit?.Exit();
            SetLanEffectsVisible(false);
            soloWaiting = true;
            gameObject.SetActive(false);
        }

        internal void JoinFromCamp()
        {
            soloWaiting = false;
            gameObject.SetActive(true);
            Kit?.Enter();
        }
        internal int MeterSeat => Companion?.Slot ?? LanSeat;
        internal void ResetLanInput()
        {
            CancelSkillWindup();
            NetworkSkillHolds=0;NetworkVehiclePointer=null;
            lanHopDirection = null;
            autoFirePress = false;
            ClearHeldAttack();
            queuedRoll = Vector2.zero;
            rollMeleeQueued = false;
            autoMove = Vector2.zero; autoFire = autoMeleePress = autoJumpPress = autoBackHopPress = autoDodgePress = false;
            autoPage = autoSlot = -1;
        }

        internal void SetPracticeControl(SoloCompanion companion, float x, float depth, float face)
        {
            RhinoRapidBuff.Withdraw(this);
            FireSupply.Withdraw(this);
            ComboStance.Withdraw(this);
            ResetLanInput();
            if (rhinoStrikes) rhinoStrikes.CancelAction();
            if (Kit is BuckKit buck && buck.Combat) buck.Combat.ReleasePracticeInput();
            Companion = companion;
            keyboardEnabled = companion == null;
            vz = vx = hover = airVx = moveTime = 0f;
            meleeQueued = punchQueued = airPunching = backHopping = reloadOnLand = false;
            Moving = walkingShot = false;
            seqIndex = -1;
            shellProgress = -1f;
            anim.Play(Armed && c.armedIdle ? c.armedIdle : c.idle, true, Armed, true);
            Teleport(x, depth, face);
        }

        internal void SetLanEffectsVisible(bool online)
        {
            if (online) return; // The next simulated frame re-evaluates active shields and forms.
            if (shieldRing) shieldRing.enabled = false;
            if (auraRing) auraRing.enabled = auraGlow.enabled = false;
        }

        internal void Revive(bool assisted = false)
        {
            if (IsAlive) return;
            StopCrawl();
            GameAudio.At(GameAudio.Cue.Revive, body.x);
            Hp = Mathf.Max(1, Mathf.CeilToInt(maxHp * 0.30f));
            State = PlayerState.Free;
            body.height = vz = vx = hover = airVx = 0;
            timer = 0; seqIndex = -1; hitsSinceDown = 0; invuln = 1.5f;
            anim.Play(c.idle, true, false, true);
            ResetLanInput();
            if (assisted) StartGesture(c.getup);
            Refresh();
        }

        public PlayerState State { get; private set; }
        public CharacterDef Def { get; private set; }
        public int CharIndex { get; private set; } = -1;
        public int Hp { get; private set; }
        internal void SetFormHealth(int hp) => Hp = Mathf.Clamp(hp, 0, maxHp);

        public bool IsAlive => !soloWaiting && State != PlayerState.Dead;
        public bool Armed { get; private set; }
        float chargedBefore = -1f;   // the shot charge a frame ago (Haptics: full, once)
        public bool WeaponVisible => view.showWeapon && view.clip &&
            (Def.ThrowsBall ? view.frame < view.clip.projectileReleaseFrame :
                view.weapon && (view.clip.HasBakedWeapon || view.clip.near.VisibleAt(view.frame)));
        public bool Invulnerable => invuln > 0 || State == PlayerState.Down || State == PlayerState.Dead || SkyLift.Holding(this) || Gripped ||
            (Kit is YamiKit yami && yami.Practice && yami.Practice.Submerged) || Evading;
        public float Facing => facing;
        /// × the hero's drawn opacity while it walks through a side door (DoorWalk).
        internal float DoorFade { get; set; } = 1f;
        /// Seconds the hero has kept walking into the room's left (-1) or right (1) end (EdgeSide); 0 when it is not (DoorWalk).
        internal float EdgePushFor { get; private set; }
        internal int EdgeSide { get; private set; }
        public DepthBody Body => body;
        public LayeredCharacterView View => view;
        public int Ammo => Def.Unlimited ? -1 : ammo[CharIndex];
        public bool Reloading => State == PlayerState.Reload;
        public float ReloadProgress => !Reloading ? 0f : ShellLoading ? shellProgress : 1f - timer / reloadTotal;
        bool ShellLoading => !Brawler && Def?.weaponId == "shotgun-basic";
        internal bool TryGetShellSlots(out Vector2 slots)
        {
            slots = Vector2.zero;
            if (!ShellLoading || Def.id != "gorilla" || Hp <= 0) return false;
            bool loading = Reloading && shellProgress >= 0f;
            if (!loading && !(State == PlayerState.Free && Ammo == 2 && Time.time < reloadSettleUntil)) return false;
            float current = !loading ? 0f : shellTopUp ? shellProgress : Ammo == 0 ? shellProgress * 2f : shellProgress * 2f - 1f;
            current = Mathf.Clamp01(current);
            slots = new Vector2(Ammo >= 1 ? 1f : current, Ammo >= 2 ? 1f : Ammo == 1 ? current : 0f);
            return true;
        }
        bool ShellReloadPending => ShellLoading && shellProgress >= 0f;
        // Stored separately from the shared action timer so a roll or hit cannot overwrite it.
        float shellProgress = -1f;
        bool shellTopUp;
        public bool Moving { get; private set; }
        // counters for the automated playtest
        public int ShotsFired { get; private set; }
        internal Vector2 LastGroundMuzzle { get; private set; }
        internal float LastGroundFacing { get; private set; }
        internal bool LastShotAirborne { get; private set; }
        internal Vector2 LastAirMuzzle { get; private set; }
        internal float LastAirShotAngle { get; private set; }
        public int AirShotsThisJump { get; private set; }
        public int HitsTaken { get; private set; }
        public int Knockdowns { get; private set; }
        public float LastDrawSeconds { get; private set; } = -1f;

        struct Clips { public LayeredClip idle, walk, run, sprint, armedIdle, shoot, walkShoot, walkFire, armedWalk, jump, land, wingsHover, unarmedAir, armedAir, airShot, backHopShot, dodge, armedDodge, roll, melee, melee1, melee2, melee3, airMelee, cast, reload, hurt, unarmedHurt, armedHurt, interact, victory, rescue, getup, knockdown, death, punch, punch1, punch2, punch3, airPunch, smash, reloadWalk; }

        LayeredCharacterView view;
        DepthBody body;
        ClipPlayer anim;
        Clips c;
        LayeredClip gesture;
        float gestureRequestedAt;

        internal void InteractPose() => StartGesture(c.interact);
        internal void VictoryPose() => StartGesture(c.victory);

        internal void SetRescuing(bool active, float towardX = 0f)
        {
            if (active && Mathf.Abs(towardX - X) > .05f) facing = Mathf.Sign(towardX - X);
            if (active && gesture != c.rescue) StartGesture(c.rescue);
            else if (!active && gesture == c.rescue) gesture = null;
        }

        void StartGesture(LayeredClip clip)
        {
            if (!clip || !IsAlive) return;
            gesture = clip;
            gestureRequestedAt = Time.time;
            if (State == PlayerState.Free && CastingSkill == null && RangedChargeProgress < 0)
                anim.Play(clip, clip == c.rescue, false, true);
        }
        readonly int[] ammo = new int[8];
        float facing = 1f, timer, cooldown, sheathe, invuln, kick, moveTime;
        Vector2 lastMoveDirection;
        bool walkingShot;
        bool startedWalkingShot;
        LayeredClip groundReleaseClip, airReleaseClip;
        LayeredClip farStandThrow, farWalkThrow, farJumpThrow, farHopThrow;
        // 打铁花 (0.2.0 M3): Rhino's bat swings in place of the ball throws. The flurry swings once per ball pulled out.
        LayeredClip batSweep, batRise, batSmash, batFlurry, batCharge;
        int batTurn, batBalls, batSwingsLeft;
        int shotTurn;   // which of the standing shot motions comes next (StandingShot)
        static readonly int[] BatFlurryHits = { 3, 5, 6 };
        bool throwWithFarHand;
        internal bool NextThrowFarHand => Def != null && Def.ThrowsBall && throwWithFarHand;
        bool airReleased;
        float drawLeft, drawClock, seqTime, vz, vx, hover, airHoverDuration, ghostClock, pop = 1f;
        int seqIndex = -1, phase, hitsSinceDown;
        bool meleeDone, castDone, showWeapon;
        Vector2 dodgeDir;
        Vector2 queuedRoll;
        const float RollMeleeBufferSeconds = 1f / 15f;
        bool rollMeleeQueued;
        Vector2? lanHopDirection;
        float rollRecovery;
        int chainedRolls;   // rolls that followed the first one in this chain
        const float RollRecoverySeconds = .18f;

        internal void QueueLanHop(Vector2 direction)
        {
            lanHopDirection = Vector2.ClampMagnitude(direction, 1f);
            autoBackHopPress = true;
        }

        void Awake()
        {
            view = GetComponent<LayeredCharacterView>();
            body = GetComponent<DepthBody>();
            anim = new ClipPlayer(view);
            Status = gameObject.AddComponent<StatusHost>();
            Status.Init(this);
            Status.pipHeight = 1.3f;
            KitTriggers = new TriggerSet(this);
            Forms = new FormSet(this, KitTriggers);
            Forms.Changed += (_, f) => Refresh();
        }

        // ------------------------------------------------------------------ shared systems (SYSTEMS.md)
        public StatBlock Stats { get; } = new StatBlock();
        public StatusHost Status { get; private set; }
        public FormSet Forms { get; private set; }
        readonly System.Collections.Generic.Dictionary<string, Gauge> gauges = new System.Collections.Generic.Dictionary<string, Gauge>();
        public Gauge GetGauge(string id) => gauges.TryGetValue(id, out var g) ? g : null;
        public Gauge AddGauge(Gauge g) { gauges[g.id] = g; return g; }
        public void RemoveGauge(string id) { gauges.Remove(id); }
        Team ICombatant.Team => Team.Player;
        string ICombatant.Name => Def != null ? Def.displayName : "player";
        bool ICombatant.Alive => IsAlive;
        public float X => body.x;
        public float Depth => body.depth;
        public Vector3 Center => body.GroundPoint + Vector3.up * (body.height + 0.8f);
        float reloadTotal = 1f;
        const float ReloadSettleTime = .14f;
        float reloadSettleUntil;

        /// Fire interval after attack-speed modifiers.
        public float FireInterval => Def.fireInterval / Stats.Get(Stat.AttackSpeed);
        /// 射速 (主创 12-21): attack speed shortens the reload as much as the time between shots, for every hero who reloads.
        public float ReloadSeconds => Def.reloadSeconds / (Stats.Get(Stat.ReloadSpeed) * Stats.Get(Stat.AttackSpeed));

        /// Bullet attribute of the current form (null = plain).
        // ------------------------------------------------------------------ character kits (SYSTEMS.md 三)
        /// Trigger effects of the active kit and form (the run's items live in RunState.Triggers).
        public TriggerSet KitTriggers { get; private set; }
        /// The active character's signature mechanics; one instance per character, kept across switches.
        public CharacterKit Kit { get; private set; }
        readonly System.Collections.Generic.Dictionary<string, CharacterKit> kits = new System.Collections.Generic.Dictionary<string, CharacterKit>();
        public CharacterKit KitFor(string id) { kits.TryGetValue(id, out var k); return k; }
        public bool autoJumpPress, autoBackHopPress, autoDodgePress, autoMeleePress;   // automated playtest: one-frame presses
        [System.NonSerialized] public int autoPage = -1, autoSlot = -1;                 // automated playtest: U/I/O and 1-0 presses
        float airVx;         // sideways speed of a back-hop
        /// Back-hop (L): a jump backwards, facing kept, air shots allowed (DNF gunner style).
        // 12-17 lead: the hop went too far. Run 8.25 -> 6.2 takes it from about 3.2 to 2.4 (run x 2 x up / body.gravity).
        public static float BackHopSpeed = 5f, BackHopRun = 6.2f;
        /// How many rolls may follow the first without a pause (direction + L again during a roll). 0 since 12-17 (lead):
        /// one roll at a time. Meant to come from the hero's attributes later; ChainRollsAllowed is where to add them.
        public static int ExtraRolls = 0;
        internal int ChainRollsAllowed => Mathf.Max(ExtraRolls, GearExtraRolls);   // 体能 15: a second roll (PlayerController.Gear)
        bool backHopping, airMeleeUsed, meleeQueued;
        float airSlashTime, smashRecovery, diveStartHeight;
        bool airSlashHit;
        int meleeStage;
        bool BackHopAttackSpent => backHopping && (airMeleeUsed || AirShotsThisJump > 0);
        SpriteRenderer auraRing, auraGlow;

        void OnDestroy()
        {
            if (!soloWaiting) Kit?.Exit();
            KitTriggers?.Dispose();
            DisposeGrowthTriggers();
            UnhookGearFx();
            if (auraRing) Destroy(auraRing.gameObject);
            if (auraGlow) Destroy(auraGlow.gameObject);
        }

        /// Bullet attribute of the next shot: the form's, then the kit may change it (special rounds).
        public BulletMod NextBullet()
        {
            var b = new BulletMod { element = BulletElement, status = BulletStatus, stacks = BulletStacks };
            LoadAmmo(ref b);
            Kit?.OnFire(ref b);
            return b;
        }

        StatusDef BulletStatus => Forms.Current?.bulletStatus;
        int BulletStacks => Forms.Current != null ? Forms.Current.bulletStacks : 0;
        Element BulletElement => Forms.Current != null ? Forms.Current.bulletElement : Element.None;

        /// Switch form by hand: costs the form's cool-down and a short stagger (SYSTEMS.md: 切换要有代价).
        public bool SwitchForm(FormDef f)
        {
            if (State != PlayerState.Free && State != PlayerState.Attack) return false;
            if (!Forms.TryEnter(f)) return false;
            if (f != null && f.switchStagger > 0) { State = PlayerState.Hurt; timer = f.switchStagger; vx = 0; seqIndex = -1; }
            // a form without a colour of its own (the chambers) leaves the burst to its kit: a white one over it would drown its colour
            if (f != null && f.aura != Color.white)
                FxClip.Play("buff-burst", Center, body.SortingOrder + 8, width: 2f, tint: f.aura, seconds: .45f, fade: .1f, share: true);
            return true;
        }

        public bool ApplyDamage(int damage, HitInfo reaction, ICombatant attacker)
        {
            if (soloWaiting || attacker?.Team == Team.Player || (LanSeat >= 0 && (!gameObject.activeInHierarchy || Invulnerable))) return false;
            if (reaction.tick)
            {
                if (!IsAlive || Dev.God || Evading || QuickCheats.Locked(this)) return false;
                damage = Absorb(GearIncoming(damage, true));
                if (damage <= 0) return true;
                rollMeleeQueued = false;
                var suited = Suit;
                if (!suited || !suited.ArmorTakes(damage)) Hp = Mathf.Max(0, Hp - damage);
                if (LanSeat >= 0) HitsTaken++;
                CombatEvents.RaiseHurt(this, attacker, damage, tick: true);
                if (suited && suited.ArmorSpent) suited.BreakArmor();
                if (Hp <= 0 && GearRise()) return true;   // 赎罪券 (PlayerController.GearFx.cs)
                if (Hp <= 0) { Haptics.For(this, Buzz.Down); shellProgress = -1f; State = PlayerState.Dead; body.height = 0; Armed = false; anim.Play(c.death, false, false, true); }
                return true;
            }
            float fromX = attacker != null ? attacker.X : body.x - facing;
            return TakeHit(damage, fromX, reaction.type == HitType.Heavy || reaction.type == HitType.Down || reaction.type == HitType.Launch, attacker);
        }

        /// Buck's armour, which has health of its own (BuckArmorCombat); null for the others.
        BuckSkillCombat Suit => Kit is BuckKit buck ? buck.Combat : null;
        /// What the HUD shows of it: which one (0: none), what it has left, and its full health.
        internal (int kind, int hp, int max) SuitHealth => Suit is { } suit && suit && IsAlive ? (suit.ArmorKind, suit.ArmorHp, suit.ArmorMax) : default;

        void ICombatant.Heal(int amount)
        {
            if (!IsAlive || amount <= 0) return;
            int before = Hp; Hp = Mathf.Min(maxHp, Hp + amount);
            if (Hp > before) FxClip.Play("heal-plus", Center, body.SortingOrder + 9, width: 1.1f, share: true);
        }

        /// Use the reagent in a slot (keys 1-0 = slots 0-9; -1 = the selected one).
        public bool UseReagent(int slot = -1) => State != PlayerState.Dead && RunState.For(this) != null && RunState.For(this).UseReagent(slot);



        public void Init(GameAssets a, int character)
        {
            assets = a;
            view.holds = a.holds;
            view.SetMaterial(a.flashMaterial);
            for (int i = 0; i < CharacterDef.Roster.Count; i++) ammo[i] = CharacterDef.Roster[i].ammo;
            Hp = maxHp;
            Apply(character);
            Refresh();
        }

        void Apply(int i)
        {
            if (rhinoStrikes) rhinoStrikes.CancelAction();
            CancelSkillWindup();
            ResetCombatCommands();
            RhinoGatling.Withdraw(this);
            RhinoRapidBuff.Withdraw(this);
            FireSupply.Withdraw(this);
            ComboStance.Withdraw(this);
            CancelRangedInput();
            Kit?.Exit();
            rollRecovery = 0;
            queuedRoll = Vector2.zero;
            rollMeleeQueued = false;
            chainedRolls = 0;
            CharIndex = i;
            Def = CharacterDef.Roster[i];
            if (!kits.TryGetValue(Def.id, out var kit)) { kit = CharacterKit.Create(Def.id, this); kits[Def.id] = kit; }
            Kit = kit;
            RunGrowth = Level && Level.UsesSoloGrowth ? CampaignState.Current.GrowthFor(Def.id) :
                LanSession.InGame && !LanWorld.DeveloperStudyRoom ? LanProgress.GrowthForSeat(LanSeat) : null;
            if (RunGrowth?.heroId != Def.id) RunGrowth = null;
            ApplyGrowthBonuses();
            Skin = null;
            groundReleaseClip = airReleaseClip = null;
            throwWithFarHand = false;
            smashRecovery = 0f;
            Brawler = false;
            BuildClips();
            view.weapon = assets.Weapon(Def.weaponId);
            Armed = false;
            stowAfterCast = false;
            anim.Play(c.idle, true, false, true);
            Kit?.Enter();
            if (UsesRunSkills) BindRunSkills(RunGrowth);
            else if (!DeveloperSkills && !LevelAutopilot.Requested && !LanSession.Active && LanMenu.CampPractice == null && Level && Level.CampaignMode)
                Kit?.Equip(LanProgress.StudyChoice(i));
            else if (LanMenu.CampPractice != null && Kit is BuckKit)
                Kit.Equip(BuckSpecialization.Preferred);
        }

        /// Alternate look of the current character (巴克 under 猿之重械: BuckKit.RigSkin): clips named "<skin>-<action>" are used where
        /// they exist, the character's normal clips everywhere else. null = normal look.
        public string Skin { get; private set; }

        public void SetSkin(string skin)
        {
            if (skin == Skin) return;
            CancelRangedInput();
            Skin = skin;
            BuildClips();
            if (State == PlayerState.Free) anim.Play(Armed ? c.armedIdle : c.idle, true, Armed, true);
        }

        void BuildClips()
        {
            gesture = null;
            string p = Def.id + "-", k = Skin != null ? Skin + "-" : p;
            string baseIdle = Def.idleClipId ?? p + "idle";
            string baseWalk = Def.walkClipId ?? p + "walk";
            string baseRun = Def.groundRunId ?? p + "run";
            string gun = k + Def.weaponId;
            chargeWalk = assets.Clip(gun + "-charge-walk");
            farChargeWalk = Def.ThrowsBall ? assets.Clip(gun + "-charge-walk-far") : null;
            // the old third hit of 巴克's three-hit K; his four-hit combo (3b) has its own
            buckSweep = Skin == null && Def.id == "gorilla" && !assets.Clip(gun + "-melee-3") ? assets.Clip("gorilla-knuckle-sweep") : null;
            bool buckShotgun = Skin == null && Def.id == "gorilla" && Def.weaponId == "shotgun-basic";
            c = new Clips
            {
                idle = assets.Clip(Skin == null ? baseIdle : k + "idle", baseIdle, p + "idle", "idle"),
                walk = assets.Clip(Skin == null ? baseWalk : k + "walk", baseWalk, p + "walk", "walk"),
                run = assets.Clip(Skin == null ? baseRun : k + "run", baseRun, p + "run", "run"),
                sprint = Skin == null ? assets.Clip(baseRun.Replace("-run", "-sprint")) : null,   // 脱战疾跑; without one the run plays faster
                // Characters without a jump strip hold the airborne frame of their own run.
                unarmedAir = assets.Clip(k + "run", p + "run", "run"),
                armedIdle = assets.Clip(k + Def.weaponId + "-armed-idle", k + "armed-idle", p + "armed-idle"),
                walkShoot = buckShotgun ? assets.Clip(gun + "-walk-shoot", gun + "-armed-idle", gun + "-shoot")
                    : assets.Clip(gun + "-walk-shoot", k + "walk-shoot", p + "walk-shoot"),
                walkFire = assets.Clip(gun + "-walk-fire") ?? (buckShotgun ? assets.Clip(gun + "-shoot") : null),
                shoot = assets.Clip(k + Def.weaponId + "-shoot", k + Def.shootClip, k + "shoot", p + Def.shootClip, p + "shoot", p + "armed-idle"),
                // 雅美 only so far: the weapon still in hand for the first steps after a shot (Free)
                armedWalk = Def.ThrowsBall ? null : assets.Clip(k + Def.weaponId + "-walk"),
                wingsHover = assets.Clip(k + Def.weaponId + "-wings-hover"),   // 巴克 held up by 机械翅膀
                armedAir = assets.Clip(k + Def.weaponId + "-armed-air", k + "armed-air", p + "armed-air"),
                airShot = assets.Clip(k + Def.weaponId + "-air-shot-down", k + "air-shot-down", p + "air-shot-down", p + "armed-air"),
                backHopShot = assets.Clip(k + Def.weaponId + "-air-shot-forward"),
                dodge = Def.ThrowsBall ? assets.Clip(gun + "-dodge", k + "dodge") : assets.Clip(k + "dodge", p + "dodge"),
                armedDodge = assets.Clip(gun + "-armed-dodge"),
                roll = assets.Clip(gun + "-roll", k + "roll", p + "roll"),
                melee = assets.Clip(gun + "-" + Def.meleeClip, k + Def.meleeClip, k + "melee", p + Def.meleeClip, p + "melee"),
                // Combo hits 1 and 2 lead into the finisher above (the rhino's third hit is its horn butt).
                // Only the current look's own clips: a form without them repeats its finisher instead.
                melee1 = assets.Clip(gun + "-melee-1", k + "melee-1"),
                melee2 = assets.Clip(gun + "-melee-2", k + "melee-2"),
                melee3 = Def.meleeThirdClip != null ? assets.Clip(gun + "-melee-3", gun + "-" + Def.meleeThirdClip) : assets.Clip(gun + "-melee-3"),
                airMelee = assets.Clip(gun + "-air-melee", k + "air-melee"),
                cast = assets.Clip(k + "cast", p + "cast"),
                reload = assets.Clip(k + Def.weaponId + "-reload", k + "reload", p + "reload"),
                hurt = Def.ThrowsBall ? assets.Clip(gun + "-hurt", k + "hurt") : assets.Clip(k + "hurt", p + "hurt"),
                unarmedHurt = assets.Clip(k + "unarmed-hurt"),
                armedHurt = assets.Clip(gun + "-armed-hurt"),
                interact = assets.Clip(k + "interact"),
                victory = assets.Clip(k + "victory"),
                rescue = assets.Clip(k + "rescue"),
                getup = assets.Clip(k + "getup"),
                knockdown = assets.Clip(gun + "-knockdown", k + "knockdown", p + "knockdown"),
                death = assets.Clip(gun + "-death", k + "death", p + "death"),
                punch = assets.Clip(k + "punch", p + "punch"),
                punch1 = assets.Clip(k + "punch-1"),
                punch2 = assets.Clip(k + "punch-2"),
                punch3 = assets.Clip(k + "punch-3"),
                smash = assets.Clip(k + "smash"),
                airPunch = assets.Clip(k + "air-punch", p + "air-punch"),
                reloadWalk = assets.Clip(k + Def.weaponId + "-reload-walk", k + "reload-walk", p + "reload-walk"),
            };
            if (Skin == BuckKit.RigSkin)
            {
                // K opens with the two boxing strikes and finishes with its own overhead smash.
                c.melee1 ??= c.punch1;
                c.melee2 ??= c.punch2;
            }
            if (Def.jumpClipId != null)
            {
                c.jump = assets.Clip(Skin == null ? Def.jumpClipId : k + "jump");
                c.land = Skin == null ? assets.Clip(Def.jumpClipId.Replace("-jump", "-land")) : null;
            }
            if (Def.ThrowsBall)
            {
                c.armedIdle = c.idle;
                c.walkShoot = c.walk;
                c.unarmedAir = c.armedAir = c.jump;
                c.airShot = assets.Clip(gun + "-air-shot-down");
                farStandThrow = assets.Clip(gun + "-shoot-far");
                farWalkThrow = assets.Clip(gun + "-walk-fire-far");
                farJumpThrow = assets.Clip(gun + "-air-shot-down-far");
                farHopThrow = assets.Clip(gun + "-air-shot-forward-far");
                // 打铁花: the bat swings replace the ball throws, with no far-hand versions. She holds the bat for about a
                // second after a swing (SheatheSeconds).
                batSweep = assets.Clip(gun + "-bat-sweep");
                if (batSweep)
                {
                    batRise = assets.Clip(gun + "-bat-rise");
                    batSmash = assets.Clip(gun + "-bat-smash");
                    batFlurry = assets.Clip(gun + "-bat-flurry");
                    batCharge = assets.Clip(gun + "-bat-charge");
                    c.shoot = batSweep;
                    c.walkFire = assets.Clip(gun + "-bat-walk-hit") ?? c.walkFire;
                    c.armedIdle = assets.Clip(gun + "-bat-armed-idle") ?? c.idle;
                    c.airShot = assets.Clip(gun + "-bat-air") ?? c.airShot;
                    c.backHopShot = assets.Clip(gun + "-bat-backhop-hit") ?? c.backHopShot;
                    chargeWalk = assets.Clip(gun + "-bat-walk-charge") ?? chargeWalk;
                    farChargeWalk = farStandThrow = farWalkThrow = farJumpThrow = farHopThrow = null;
                }
            }
        }

        /// 打铁花: a charged release swings once per ball she pulled out (the flurry). Otherwise a walking swing is the
        /// walking hit, and standing swings take turns 平抡, 上挑, 下砸.
        LayeredClip BatClip(float power)
        {
            batSwingsLeft = 0;
            if (power > 1f && batFlurry)
            {
                batBalls = batSwingsLeft = BatBalls(power);
                walkingShot = false;   // she stops to swing them out
                return batFlurry;
            }
            if (walkingShot && c.walkFire) return c.walkFire;
            var clip = (batTurn++ % 3) switch { 1 => batRise, 2 => batSmash, _ => batSweep };
            return clip ? clip : batSweep;
        }

        /// Balls pulled out of the schoolbag for a charged release of `power`: the charge clip shows the second at about
        /// .5 s of holding J and the third at about .58 s.
        internal static int BatBalls(float power) => power < BatSecondBall ? 1 : power < BatThirdBall ? 2 : 3;
        internal const float BatSecondBall = 1.69f, BatThirdBall = 1.79f;

        BatSwing CurrentBatSwing(DamageSource source)
        {
            if (source == DamageSource.AirShot) return backHopping ? BatSwing.Hop : BatSwing.Air;
            var clip = groundReleaseClip;
            if (clip && clip == batFlurry) return BatSwing.Charged;
            if (clip && clip == batRise) return BatSwing.Rise;
            if (clip && clip == batSmash) return BatSwing.Smash;
            return BatSwing.Sweep;
        }

        /// The clip of the swing in progress, for checks.
        internal LayeredClip BatSwingClip => groundReleaseClip;
        internal int BatSwingsLeft => batSwingsLeft;
        internal void ResetBatSwings() => batTurn = 0;

        /// 主创 12-21「三种手甩都要」: a standing J takes the next of the hero's shot motions from SegmentMotions'
        /// "<hero>.shoot" row (热烈: forehand, backhand, two-finger flick of a talisman), each with its own release frame;
        /// without a row, or in another form, it is the one shoot clip as before.
        LayeredClip StandingShot(float power = 1f)
        {
            if (Skin != null || Def.ThrowsBall) return c.shoot;
            if (power > 1f && OwnChargeThrow is { } thrown && thrown) return thrown;   // 热烈 lets go of a charged talisman (12-25)
            var art = SegmentMotions.ArtClip(this, Def.id + ".shoot", shotTurn);
            if (!art || art.projectileReleaseFrame < 0) return c.shoot;
            shotTurn++;
            return art;
        }

        /// 热烈's own body: standing with a charge held, and letting it go (12-25). Null for anyone else or in another form.
        LayeredClip OwnChargeHold => Skin == null && Def.id == "zebra" ? assets.Clip("zebra-charge-hold") : null;
        LayeredClip OwnChargeThrow => Skin == null && Def.id == "zebra" ? assets.Clip("zebra-charge-throw") : null;

        LayeredClip ThrowClip(LayeredClip nearClip, LayeredClip farClip)
        {
            return throwWithFarHand && farClip && farClip.projectileReleaseFrame >= 0 ? farClip : nearClip;
        }

        // ------------------------------------------------------------------ brawler mode (巴克 under 猿之重械: bare fists, no gun)
        /// Short taps of J chain the ground punches.
        /// J in the air: one diving double-fist smash per jump that knocks down everything around the landing point.
        public bool Brawler { get; private set; }
        public int Punches { get; private set; }
        public int AirSmashes { get; private set; }
        public int LastAirSmashHits { get; private set; }
        public int PunchStage => punchStage;
        int punchStage; bool punchHit, punchQueued, airPunching;

        public void SetBrawler(bool on)
        {
            if (on == Brawler) return;
            CancelRangedInput();
            Brawler = on;
            smashRecovery = 0f;
            view.weapon = on ? null : assets.Weapon(Def.weaponId);
            if (!on && State == PlayerState.Punch) State = PlayerState.Free;
            airPunching = false;
        }

        bool TryPunch()
        {
            if (State == PlayerState.Punch) { punchQueued = true; return true; }
            if (State != PlayerState.Free || cooldown > 0) return false;
            State = PlayerState.Punch; timer = 0; punchStage = 0; punchHit = false; punchQueued = false;
            Armed = true; sheathe = SheatheSeconds;
            return true;
        }

        void PunchTick(float dt, bool melee)
        {
            timer += dt;
            bool last = punchStage == 2;
            float wind = last ? 0.13f : 0.07f, hitT = last ? 0.2f : 0.13f;
            var pose = punchStage == 0 ? c.punch1 : punchStage == 1 ? c.punch2 : c.punch3;
            if (pose && pose.impactFrame >= 0) Frame(pose, StrikePose(pose, timer, wind, wind + hitT + (last ? .16f : .06f)));
            else Frame(c.punch, punchStage * 2 + (timer < wind ? 0 : 1));
            if (timer >= wind && !punchHit)
            {
                if (pose && pose.impactFrame >= 0) Frame(pose, pose.impactFrame);
                punchHit = true;
                PunchHit(punchStage);
            }
            if (punchHit && melee && Melee()) return;
            if (timer < wind + hitT) return;
            if (punchQueued && !last) { punchStage++; timer = 0; punchHit = false; punchQueued = false; return; }
            if (timer >= wind + hitT + (last ? 0.16f : 0.06f)) { State = PlayerState.Free; cooldown = last ? 0.15f : 0f; sheathe = SheatheSeconds; }
        }

        void PunchHit(int stage)
        {
            Punches++;
            GameAudio.Swing(this, stage);
            int min = stage == 0 ? 18 : stage == 1 ? 22 : 38, max = stage == 0 ? 24 : stage == 1 ? 28 : 48;
            float reach = stage == 2 ? 2.0f : 1.75f;   // the big ape body is about 1.5x the size of normal Buck: long arms
            var type = stage == 2 ? HitType.Launch : HitType.Light;
            body.x = Mathf.Clamp(body.x + facing * (stage == 1 ? 0.22f : 0.12f), minX, maxX);   // step into each punch
            var fist = body.FeetPoint + new Vector3(facing * 1.25f, stage == 2 ? 1.7f : 1.2f, 0);
            MeleeFx.Strike(this, fist, stage, reach: reach, finisher: stage == 2);
            CombatEvents.Attack(this, this, DamageSource.Weapon);
            GameFeel.Shake(stage == 2 ? 0.16f : 0.07f, 0.08f);
            foreach (var e in Enemy.AttackTargets.ToArray())
            {
                if (!e.Alive) continue;
                float ahead = (e.X - body.x) * facing;
                // a scaled-up enemy is hit at its near face, not at its centre
                if (ahead < -0.3f || ahead - e.Girth > reach || Mathf.Abs(e.Depth - body.depth) > 0.5f || e.Height > 1.8f) continue;
                DamageSystem.Deal(new DamagePacket
                {
                    attacker = this, owner = this, source = DamageSource.Weapon, min = min, max = max, procCoef = 1f,
                    reaction = new HitInfo { type = type, dirX = facing, knock = stage == 2 ? 6f : 2.5f,
                                             shake = stage == 2 ? 0.14f : 0.06f, big = stage == 2, point = e.Center,
                                             meleeStyle = MeleeStyle.ApeFist, meleeFinisher = stage == 2 },
                }, e);
            }
        }

        bool TryAirPunch()
        {
            if (airPunching || airMeleeUsed || AirShotsThisJump >= 1 || (!backHopping && body.height < 0.5f)) return false;
            AirShotsThisJump = MaxAirShots; airPunching = true;
            diveStartHeight = Mathf.Max(.1f, body.height);
            backHopping = false;   // the diving strike takes over the hop's vertical and horizontal travel
            hover = 0; vz = -14f; airVx = facing * 3f;   // dive down and forward
            GameAudio.Swing(this, 2);
            Armed = true; sheathe = SheatheSeconds;
            CombatEvents.Attack(this, this, DamageSource.AirShot);
            return true;
        }

        void AirSmash()
        {
            AirSmashes++;
            if (c.smash) { smashRecovery = .22f; Frame(c.smash, Mathf.Max(0, c.smash.impactFrame)); }
            GameAudio.Action(GameAudio.Cue.GroundSlam, body.x);
            float cx = body.x + facing * 0.5f;
            var g = body.FeetPoint;
            MeleeFx.Strike(this, g, 2, slam: true);
            GameFeel.Blur(0.12f);
            GameFeel.Shake(0.26f, 0.2f);
            LastAirSmashHits = Floor.HitArea(this, cx, body.depth, 2.0f, 0.7f, 30, 40, HitType.Down, 6f, 1f,
                meleeStyle: MeleeStyle.ApeFist);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The solo regression harness drives the same controller as the developer panel.
        internal bool SwitchTo(int i) => LanSeat < 0 && ApplyDeveloperCharacter(i);

        internal bool ApplyDeveloperCharacter(int i)
        {
            if (i < 0 || i >= CharacterDef.Roster.Count || i == CharIndex || State != PlayerState.Free) return false;
            Apply(i);
            FxClip.Play("hero-swap", body.GroundPoint, body.SortingOrder + 8, width: 1.6f, share: true);
            Refresh();
            return true;
        }

#else
        internal bool SwitchTo(int i) => false;
#endif

        // ------------------------------------------------------------------ update
        /// At the water with a rod (FunFishing): the keys are the angler's, the hero only stands there.
        void StandFishing()
        {
            if (LanSeat >= 0 && LanSession.Active) ResetLanInput(); else ClearHeldAttack();
            autoMeleePress = autoJumpPress = autoBackHopPress = autoDodgePress = false;
            invuln -= Time.deltaTime; cooldown -= Time.deltaTime;
            Moving = false; showWeapon = false; moveTime = 0f;
            if (!Fishing)
            {   // a hero without fishing clips yet; the others show what FishRod says
                anim.Play(c.idle, true, false);
                anim.Tick(Time.deltaTime);
            }
            Refresh();
        }

        void Update()
        {
            TickGear();
            if (LanMenu.SoloPaused) { ClearHeldAttack(); return; }
            if (LanSeat >= 0 && LanWorld.BlocksActor(this)) { ResetLanInput(); return; }
            if (SkyLift.Holding(this)) { ClearHeldAttack(); Refresh(); return; }   // on the ladder or in the claw
            if (Gripped) { TickGrip(); return; }   // in a boss's claw (PlayerController.Grip.cs)
            if (Fishing || FunFishing.Holds(this)) { StandFishing(); return; }
            float dt = Time.deltaTime;
            CheckCastInterrupted();   // also during the hit-stop of the hit that interrupted it
            if (dt > 0f) Companion?.Tick();
            ReadInput(out var move, out bool jump, out bool hop, out int slot, out int page);
            int edge = State != PlayerState.Free || body.height > .05f ? 0 :
                move.x < -.5f && body.x <= minX + .05f ? -1 : move.x > .5f && body.x >= maxX - .05f ? 1 : RhinoMachines.PushesEnd(this, move.x);
            EdgePushFor = edge == 0 ? 0f : edge == EdgeSide ? EdgePushFor + dt : 0f;
            EdgeSide = edge;
            SampleUniversalKeys(hop);
            SampleEvadeSteer(move);
            if (LanSeat < 0 || !LanSession.InGame)
            {
                if (keyboardEnabled && PadInHand.Touch) TakeTouchMotion(move, TouchPad.Motion(Facing));
                else SampleCombatDirections(move);
            }
            SampleRangedInput();
            // A finishing attack may still be recovering when the boss room opens.
            bool waitingForVictory = gesture && gesture == c.victory && Time.time - gestureRequestedAt < 1.25f;
            if (gesture && (move.sqrMagnitude > .04f || jump || hop || !IsAlive || State == PlayerState.Hurt ||
                (!waitingForVictory && (State != PlayerState.Free || RangedChargeProgress >= 0 || CastingSkill != null))))
                gesture = null;
            autoFirePress = false;
            bool melee = autoMeleePress || (keyboardEnabled &&
                KeyBinds.Down(GameKey.Melee));
            melee |= MeleeHoldRepeat();
            autoMeleePress = false;
            if (dt <= 0)
            {
                if (State == PlayerState.Melee) meleeQueued |= melee;
                Refresh(); return;
            }   // frozen by hit-stop

            if (autoJumpPress) { jump = true; autoJumpPress = false; }
            if (autoBackHopPress)
            {
                hop = true; autoBackHopPress = false;
                if (lanHopDirection.HasValue) { move = lanHopDirection.Value; lanHopDirection = null; }
            }
            if (autoPage >= 0) { page = autoPage; autoPage = -1; }
            if (autoSlot >= 0) { slot = autoSlot; autoSlot = -1; }
            if (autoDodgePress) { hop = true; autoDodgePress = false; if (move.magnitude < 0.2f) move = new Vector2(-facing, 0); }
            KeepToVehicle(ref move, ref jump, ref hop, ref melee, ref slot, ref page);   // standing in the 老爷车: turn and J only
            KeepToSaddle(ref move, ref jump, ref hop, ref melee, ref slot, ref page);   // on a friend's back: J, and a jump off it
            int trigger = ResolveUniversalInputs(ref melee, ref hop);   // J+L, K+L, L at the jump's peak, letting go of a held K
            if (trigger >= 0) slot = trigger;
            if (InCatchStance && (jump || hop || jPressed || slot >= 0 || page >= 0)) DropCatch();   // anything else leaves 接招
            // a 搓招's button counts as held only while it is: let go, it no longer claims a held K or J (接招 after a K 搓招)
            if (commandButton != '\0' && !HoldingBuckCommand()) commandButton = '\0';
            if (melee && (LanSeat < 0 || !LanSession.InGame) && TryCombatCommand('K')) melee = false;
            if (TryGetComponent<ComboStance>(out var stance) && stance.Tick(melee)) melee = false;
            if (melee || (hop && move.magnitude > .2f) || slot >= 0 || !CanAcceptRangedInput) CancelRangedInput();
            // L alone = back-hop, direction + L = dodge
            bool dodge = hop && move.magnitude > 0.2f;
            bool backHop = hop && !dodge;
            if (page >= 0) SetPage(page);
            if (slot >= 0) PressSlot(slot);
            airTrigger = false;
            TickUniversalInputs();
            TickEvade();
            Kit?.Tick(dt);
            Skill.TickEnds(this);
            if (rhinoRapid) rhinoRapid.TickWindow();
            cooldown -= dt; invuln -= dt;
            rollRecovery = Mathf.Max(0, rollRecovery - dt);
            foreach (var g in gauges.Values) g.Tick(dt);
            kick *= Mathf.Pow(0.0004f, dt);
            pop = Mathf.MoveTowards(pop, 1f, dt / DrawSeconds * 0.6f);
            Moving = false;
            walkingShot = false;
            showWeapon = false;
            if (State != PlayerState.Free) skid = stepLeft = carried = 0f;

            if (CastingSkill != null)
            {
                TickSkillWindup(dt);
                Refresh();
                return;
            }
            if (TryGetComponent<RhinoMachines>(out var vehicleKit) && vehicleKit.AimDetonation(move,dt,hop))
            {
                Refresh();
                return;
            }
            if (Kit is YamiKit yamiControl && yamiControl.Practice &&
                yamiControl.Practice.Controls(dt, move, jump, melee)) { Refresh(); return; }
            if (Kit is YamiKit archer) archer.AimBow(dt, ref move);
            if (Kit is BuckKit buckKit && buckKit.Combat)
            {
                int selected = buckKit.Combat.Slot;
                bool held = keyboardEnabled && selected >= 0 &&
                    (SlotKeyHeld(selected) || Gamepad.current?.rightShoulder.isPressed == true && !KeyBinds.Taken("<Gamepad>/rightShoulder"));
                if (buckKit.Combat.Advance(dt, backHop, held || (selected < 0 && HoldingBuckCommand()), melee)) { Refresh(); return; }
                if (buckKit.Combat.Planted && !dodge) move = Vector2.zero;   // in the armour's own J he stands his ground
            }
            if (rhinoGatling && rhinoGatling.Tick(dt,move,hop,melee || jump)) { Refresh(); return; }
            if (rhinoStrikes && rhinoStrikes.Tick(dt, move, melee))
            {
                Refresh();
                return;
            }
            if (Kit is WizardKit aimed && aimed.Practice && aimed.Practice.AimInput(dt, move, ref melee))
            {
                Refresh();
                return;
            }
            if (backHop && BackHop())
            {
                moveTime = 0;
                if (melee) Melee();
                Refresh();
                return;
            }
            // 起跳缓冲: a jump pressed while the hero is busy fires once it is free again, within JumpBufferSeconds
            if (jump && State != PlayerState.Free) jumpBuffer = JumpBufferSeconds;
            else if (!jump && jumpBuffer > 0f && State == PlayerState.Free && !InCatchStance && !melee && !dodge && !hop &&
                CastingSkill == null) jump = true;
            if (jump && State == PlayerState.Free) jumpBuffer = 0f;
            jumpBuffer = Mathf.Max(0f, jumpBuffer - dt);
            if (!jump && !hop && !melee) ConsumeRangedRelease(move);
            switch (State)
            {
                case PlayerState.Free:
                    if (InCatchStance) { HoldCatchPose(move); break; }
                    if (!jump && !dodge && !melee && ShowGroundRangedPose(dt, move)) break;
                    Free(dt, move, jump, dodge, melee); break;
                case PlayerState.Attack: Attack(dt, move, jump, dodge, melee); break;
                case PlayerState.Air:
                    Air(dt, move, melee);
                    if (State == PlayerState.Air && hover <= 0f && airSlashTime <= 0f && !airPunching)
                        ShowRangedHoldPose(true);
                    break;
                case PlayerState.Dodge: DodgeTick(dt, dodge, melee, move); break;
                case PlayerState.Reload: ReloadTick(dt, move, dodge); break;
                case PlayerState.Melee: meleeQueued |= melee; MeleeTick(dt); break;
                case PlayerState.Punch: PunchTick(dt, melee); break;
                case PlayerState.Cast: CastTick(dt); break;
                case PlayerState.Hurt:
                    showWeapon = Armed && !stowAfterCast;
                    var hurt = showWeapon ? (c.armedHurt ? c.armedHurt : c.hurt) : (c.unarmedHurt ? c.unarmedHurt : c.hurt);
                    if (hurt) Frame(hurt, (int)((1f - Mathf.Clamp01(timer / .28f)) * hurt.FrameCount));
                    body.x = Mathf.Clamp(body.x + vx * dt, minX, maxX); vx *= Mathf.Pow(0.002f, dt);
                    if ((timer -= dt) <= 0) State = PlayerState.Free;
                    break;
                case PlayerState.Down: DownTick(dt); break;
                case PlayerState.Dead:
                    anim.Tick(dt);
                    Crawl(dt, move);
                    break;
            }
            if (!Moving || walkingShot) moveTime = 0;
            ShowExchange();
            if (rhinoRapid) rhinoRapid.AfterMotion();
            if (TryGetComponent<RhinoSeatRider>(out var seat)) seat.HopPose(this);
            if (rhinoStrikes) rhinoStrikes.AfterMotion();
            if (TryGetComponent<FireSupply>(out var supply)) supply.AfterMotion();   // the art's per-shot motion (SegmentMotions)
            Refresh();
        }

        void Free(float dt, Vector2 move, bool jump, bool dodge, bool melee)
        {
            if (smashRecovery > 0f)
            {
                if (!jump && !dodge && !melee && move.sqrMagnitude <= .04f && c.smash)
                {
                    smashRecovery = Mathf.Max(0f, smashRecovery - dt);
                    int first = Mathf.Max(0, c.smash.impactFrame);
                    Frame(c.smash, first + (int)((1f - smashRecovery / .22f) * (c.smash.FrameCount - 1 - first)));
                    return;
                }
                smashRecovery = 0f;
            }
            if (dodge && StartDodge(move)) return;
            if (jump)
            {
                Jump();
                if (melee) Melee();
                return;
            }
            if (melee && Melee()) return;
            if (ShellReloadPending) { StartReload(move.magnitude > 0.2f); return; }

            if (move.magnitude > 0.2f)
            {   // moving: the weapon is stowed at once (DNF gunner rule)
                Moving = true;
                // stowed for the rules; where there is a walk with it in hand, the picture keeps it out as long as standing would
                if (Armed && c.armedWalk) carried = stowAfterCast ? 0f : sheathe;
                Armed = false;
                carried = Mathf.Max(0f, carried - dt);
                if (Vector2.Dot(move, lastMoveDirection) <= 0f) moveTime = 0;
                lastMoveDirection = move;
                moveTime += dt;
                float runBlend = Mathf.SmoothStep(0f, 1f, (moveTime - RunDelay) / RunAccelerationSeconds);
                if (Mathf.Abs(move.x) > 0.2f) facing = Mathf.Sign(move.x);
                float speedMod = Stats.Get(Stat.MoveSpeed);
                var previousGround = body.GroundPoint;
                TickSprint(dt);
                float sp = Mathf.Lerp(Def.walkSpeed, Def.runSpeed, runBlend) * speedMod * SprintScale;
                if (Kit is WizardKit beast && beast.Practice && beast.Practice.Gallops)   // 木之灵's own pace
                    sp = beast.Practice.Gallop(Mathf.Abs(move.x) > 0.2f ? facing : 0f) * speedMod;
                var step = new Vector2(move.x * sp, move.y * Def.depthSpeed * speedMod * Mathf.Lerp(1f, 1.25f, runBlend) * SprintScale);
                body.x = Mathf.Clamp(body.x + step.x * dt, minX, maxX);
                body.depth = Mathf.Clamp(body.depth + step.y * dt, DepthBody.MinDepth, DepthBody.MaxDepth);
                stride = (Time.frameCount, runBlend, step);
                skid = stepLeft = 0f;
                if (PlayShellSettle(true)) return;
                int previousRunFrame = OnRunStrip ? view.frame : -1;
                StrideClip(dt, runBlend, ref previousRunFrame);
                if (OnRunStrip && !OnSaddle && !(Suit is { } suit && suit && suit.FumboArmor != null)) RunFootfalls.Tick(this, anim.Clip, previousRunFrame, body.GroundPoint - previousGround);
            }
            else if (Skid(dt)) { }
            else
            {
                if (carried > 0f) { Armed = true; sheathe = carried; carried = 0f; }   // stopped before it was put away
                if (Armed && (sheathe -= dt) <= 0) Armed = false;
                showWeapon = Armed && !stowAfterCast;
                if (PlayShellSettle(false)) return;
                if (gesture)
                {
                    anim.Play(gesture, gesture == c.rescue);
                    anim.Tick(dt);
                    showWeapon = false;
                    if (anim.Finished) gesture = null;
                    return;
                }
                if ((c.land && anim.Clip == c.land || HopLanding) && !anim.Finished)
                {   // straightening up from a landing; anything pressed takes over at once
                    anim.Tick(dt);
                    return;
                }
                anim.Play(showWeapon ? c.armedIdle : c.idle, true, showWeapon);
                anim.Tick(dt);
            }
        }

        // ------------------------------------------------------------------ ground fire
        /// Press of the attack button. Ground shots draw the weapon before firing.
        public bool TryAttack() => TryAttack(1f);

        Vector2? activeBowTarget;

        bool TryAttack(float power, Vector2? bowTarget = null)
        {
            if (RhinoRapidBuff.Active(this)) return false;
            if (Kit is YamiKit yami && yami.Practice && yami.Practice.OccupiesControls) return false;
            if (Kit is BuckKit buck && buck.Combat)
            {
                if (buck.Combat.TryFumboAttack(power)) return true;
                if (buck.Combat.WaitingForRelay) return false;
            }
            if (Brawler) return State == PlayerState.Air ? TryAirPunch() : TryPunch();
            if (Reloading && ShellReloadPending)
            {
                if (Ammo == 0 || cooldown > 0) return false;
                State = PlayerState.Free;
                ReloadMoving = false;
            }
            if (State == PlayerState.Air) return TryAirShot(power, bowTarget);
            bool recovering = State == PlayerState.Attack && seqIndex >= 1;
            if (State != PlayerState.Free && !recovering) return false;
            if (!Def.Unlimited && ammo[CharIndex] <= 0) { StartReload(); return false; }
            if (cooldown > 0) return false;
            var shotClip = walkingShot && c.walkFire ? c.walkFire : StandingShot(power);
            if (Def.ThrowsBall) shotClip = batSweep ? BatClip(power) : ThrowClip(shotClip, walkingShot ? farWalkThrow : farStandThrow);
            if (Def.ThrowsBall && (!shotClip || shotClip.projectileReleaseFrame < 0)) return false;
            activeRangedPower = power;
            activeBowTarget = bowTarget;
            stowAfterCast = false;
            State = PlayerState.Attack;
            startedWalkingShot = walkingShot;
            groundReleaseClip = shotClip && shotClip.projectileReleaseFrame >= 0 ? shotClip : null;
            if (groundReleaseClip)
            {
                Armed = true;
                seqIndex = -1;
                seqTime = 0;
                cooldown = FireInterval;
                Frame(groundReleaseClip, 0);
                if (power > 1f)
                {
                    seqTime = groundReleaseClip.projectileReleaseFrame / (float)groundReleaseClip.FrameCount;
                    TickGroundRelease(0f);
                }
                return true;
            }
            if (!Armed)
            {
                Armed = true; drawLeft = DrawSeconds; drawClock = 0; seqIndex = -1; pop = 0.4f;
                if (!walkingShot) Frame(c.armedIdle, 0);
                view.showWeapon = true; view.Apply();
                var g = view.GripWorld() ?? (body.FeetPoint + Vector3.up * 0.7f);
                if (!OnSaddle) FxClip.Play("draw-glint", g, body.SortingOrder + 9, width: .9f, seconds: .4f, share: true);
            }
            else FireNow();
            return true;
        }

        void WalkAndAim(float dt, Vector2 move, bool carryPose = true)
        {
            if ((Brawler && carryPose) || (!Brawler && !c.walkShoot) || move.magnitude <= 0.2f) return;
            walkingShot = Moving = showWeapon = true;
            if (Mathf.Abs(move.x) > 0.2f) facing = Mathf.Sign(move.x);
            float step = Stats.Get(Stat.MoveSpeed) * dt;
            body.x = Mathf.Clamp(body.x + move.x * Def.walkSpeed * step, minX, maxX);
            body.depth = Mathf.Clamp(body.depth + move.y * Def.depthSpeed * step, DepthBody.MinDepth, DepthBody.MaxDepth);
            if (carryPose)
            {
                anim.Play(c.walkShoot);
                anim.Tick(dt);
            }
        }

        void Attack(float dt, Vector2 move, bool jump, bool dodge, bool melee)
        {
            showWeapon = true;
            if (groundReleaseClip)
            {
                WalkAndAim(dt, move, false);
                if (walkingShot && !startedWalkingShot && seqIndex < 0) WalkTheShot();
                TickGroundRelease(dt);
                if (seqIndex >= 1 || (Def.ThrowsBall && State == PlayerState.Free))
                    CancelShotRecovery(move, jump, dodge, melee);
                return;
            }
            if (c.walkFire && startedWalkingShot) WalkAndAim(dt, move, seqIndex < 0);
            if (seqIndex < 0)
            {   // weapon is popping in
                drawClock += dt;
                if (!walkingShot) Frame(c.armedIdle, 0);
                if ((drawLeft -= dt) <= 0) { LastDrawSeconds = drawClock; FireNow(); }
                return;
            }
            seqTime += dt * 1000f;
            if (seqTime >= FireFrameMs[seqIndex]) { seqTime = 0; seqIndex++; }
            if (seqIndex >= FireFrameMs.Length)
            {
                seqIndex = -1; State = PlayerState.Free; sheathe = SheatheSeconds;
                return;
            }
            var clip = walkingShot ? c.walkFire : c.shoot;
            if (clip)
            {
                int pose = seqIndex + 1;
                if (clip.HasBakedWeapon)
                {
                    float phase = (seqIndex + seqTime / FireFrameMs[seqIndex]) / FireFrameMs.Length;
                    pose = walkingShot ? Mathf.FloorToInt(phase * clip.FrameCount)
                        : 1 + Mathf.FloorToInt(phase * (clip.FrameCount - 1));
                }
                Frame(clip, pose);
            }
            if (seqIndex >= 1) CancelShotRecovery(move, jump, dodge, melee);
        }

        /// A standing shot whose hero starts to walk before it leaves goes on as the walking shot, at the same share of the way
        /// to the release, so the shot leaves when it would have. (Once it has left, moving ends the recovery instead.)
        void WalkTheShot()
        {
            var from = groundReleaseClip;
            if (from == batFlurry) return;
            var to = Def.ThrowsBall && !batSweep && from == farStandThrow ? farWalkThrow : c.walkFire;
            if (!to || to == from || to.projectileReleaseFrame < 0) return;
            float left = from.projectileReleaseFrame / (float)from.FrameCount, right = to.projectileReleaseFrame / (float)to.FrameCount;
            seqTime = left > 0f ? Mathf.Clamp01(seqTime / left) * right : right;
            groundReleaseClip = to;
            startedWalkingShot = true;
        }

        void CancelShotRecovery(Vector2 move, bool jump, bool dodge, bool melee)
        {
            if (melee && Melee()) return;   // K cancels the shot's recovery
            if (dodge && StartDodge(move)) { seqIndex = -1; return; }
            if (jump) { seqIndex = -1; State = PlayerState.Free; Jump(); return; }
            if (move.magnitude > .2f && !startedWalkingShot) { seqIndex = -1; State = PlayerState.Free; sheathe = SheatheSeconds; }
        }

        void TickGroundRelease(float dt)
        {
            var clip = groundReleaseClip;
            seqTime += dt / FireInterval;
            int frame = Mathf.Min((int)(seqTime * clip.FrameCount), clip.FrameCount - 1);
            if (seqIndex < 0 && frame >= clip.projectileReleaseFrame)
            {
                // Sample the release pose even when a long frame skips over it.
                Frame(clip, clip.projectileReleaseFrame);
                EmitGroundShot();
                seqIndex = 1;
                if (clip == batFlurry) batSwingsLeft--;
            }
            else if (seqIndex >= 1 && batSwingsLeft > 0 && clip == batFlurry)
            {   // 打铁花 charged: the next ball, one swing each
                int next = BatFlurryHits[Mathf.Clamp(batBalls - batSwingsLeft, 0, BatFlurryHits.Length - 1)];
                if (frame >= next)
                {
                    Frame(clip, next);
                    EmitGroundShot();
                    batSwingsLeft--;
                }
            }
            Frame(clip, frame);
            if (seqTime < 1f) return;
            groundReleaseClip = null;
            seqIndex = -1;
            State = PlayerState.Free;
            sheathe = SheatheSeconds;
        }

        void FireNow()
        {
            cooldown = FireInterval;
            sheathe = SheatheSeconds;
            pop = 1f;
            // the shot leaves from the resting muzzle; the kick afterwards is only visual
            var clip = walkingShot ? c.walkFire : c.shoot;
            if (clip) Frame(clip, 0);
            startedWalkingShot = walkingShot;
            EmitGroundShot();
            seqIndex = 0; seqTime = 0;
            if (clip && !walkingShot) Frame(clip, 1);
        }

        /// ShotsFired of the last shot that had a sound of its own (a spirit's stone, lava or vine): sent to the guests with that
        /// sound, so they leave the hero's own shot out (ActorFrame.ownShot).
        internal int OwnShotSerial { get; private set; } = -1;
        bool OwnShotSound()
        {
            var own = Kit is WizardKit { Practice: var spirit } && spirit ? spirit.ShotSound :
                Kit is YamiKit { Practice: var card } && card ? card.ThrowSound(activeRangedPower > 1f) : null;
            if (own is not { } cue) return false;
            OwnShotSerial = ShotsFired;
            GameAudio.Action(cue, body.x, Kit is YamiKit ? 1f : activeRangedPower > 1f ? .85f : 1.06f);
            return true;
        }

        void EmitGroundShot()
        {
            LastShotAirborne = false;
            if (ShellLoading) shellProgress = -1f;
            ShotsFired++;
            LastRangedPower = activeRangedPower;
            bool heavyBat = Def.ThrowsBall && activeRangedPower > 1f;   // 牛犀犀 charged: only the blow is heard (RhinoIronShower)
            if (!heavyBat && !OwnShotSound()) GameAudio.Shot(CharIndex, body.x);
            var buck = Kit as BuckKit;
            float shellCritMultiplier = buck?.DoubleBarrelCritMultiplier(activeRangedPower) ?? 1f;
            if (shellCritMultiplier > 1f && buck.Combat.BeginDoubleBarrelRelease() is LayeredClip release)
                Frame(release, release.projectileReleaseFrame);
            ShowNow(0);
            var m = view.MuzzleWorld();
            // without a muzzle mount (the bat clips have none) the shot leaves from in front of the chest, wherever the
            // hero stands: up in the 老爷车's cockpit (seatLift) as well as on the floor
            Vector3 muzzle = m ?? body.GroundPoint + new Vector3(facing * .7f, (Def.ThrowsBall ? 1f : .6f) + body.seatLift, 0);
            LastGroundMuzzle = SeenMuzzle(muzzle);
            LastGroundFacing = facing;
            float h = Mathf.Max(0.2f, muzzle.y - body.GroundPoint.y);
            EmitVolley(muzzle, h, DamageSource.Weapon, shellCritMultiplier);
            muzzle = SeenMuzzle(muzzle);
            if (activeRangedPower > 1f) Haptics.For(this, Buzz.Heavy);
            ChargeFeedback.Release(muzzle, facing > 0 ? 0f : 180f, activeRangedPower, body.SortingOrder + 10, ChargeLook, heavyBat);
            if (Def.blunderbuss) Fx.MuzzleFlash(muzzle, facing > 0 ? 0f : 180f, body.SortingOrder + 8, 1.6f);
            if (Def.blunderbuss) Fx.Smoke(muzzle, facing, body.SortingOrder + 7, 1f);
            CombatEvents.Attack(this, this, DamageSource.Weapon);   // one attack action, however many pellets
            if (Def.ThrowsBall) return;
            GameFeel.Shake(Def.shake * 0.6f, 0.1f);
            kick = Def.recoil;
            body.x = Mathf.Clamp(body.x - facing * Def.pushback, minX, maxX);
        }


        void EmitVolley(Vector3 muzzle, float height, DamageSource source, float shellCritMultiplier, bool angledDown = false)
        {
            if (activeBowTarget is Vector2 target && Kit is YamiKit archer)
            {
                OpenVolley();
                archer.FirePiercingArrow(muzzle, height, target, source, angledDown, activeRangedPower);
                CloseVolley();
                return;
            }
            var buck = Kit as BuckKit;
            int shells = shellCritMultiplier > 1f ? Mathf.Max(1, Ammo) : 1;
            if (!Def.Unlimited && !Dev.InfiniteAmmo && !Stats.Has(ActorFlag.FreeAmmo)) ammo[CharIndex] -= shells;
            if (shellCritMultiplier > 1f) buck.Combat.DoubleBarrelFlash(muzzle);
            if (Def.ThrowsBall && !batSweep)
            {
                var released = view.clip;
                throwWithFarHand = !(released && (released == farStandThrow || released == farWalkThrow || released == farJumpThrow || released == farHopThrow));
            }
            OpenVolley();
            for (int shell = 0; shell < shells; shell++)
                EmitSingleRound(muzzle, height, source, angledDown, shellCritMultiplier);
            CloseVolley();
        }

        void EmitSingleRound(Vector3 muzzle, float height, DamageSource source, bool angledDown, float shellCritMultiplier)
        {
            var bm = NextBullet();
            if (Def.ThrowsBall && batSweep)
            {   // 打铁花: the bat knocks a fan of iron sparks off the ball
                RhinoBatSpark.Fan(this, muzzle, height, CurrentBatSwing(source), activeRangedPower, bm, source);
                return;
            }
            var volley = Def.pellets > 1 || Def.shellCritChance > 0 ? new ShotVolley(Def, this, shellCritMultiplier) : null;
            var mixed = bm.mix?.Split(Def.pellets);
            if (mixed != null) LastPellets = mixed;
            for (int i = 0; i < Def.pellets; i++)
            {
                float u = Def.pellets > 1 ? i / (float)(Def.pellets - 1) : .5f;
                float drift = Mathf.Lerp(-Def.spreadDepth, Def.spreadDepth, u);
                float lift = 0f, speed = 1f, range = 1f, drag = 0f;
                if (Def.blunderbuss && source == DamageSource.AirShot)
                {
                    // Swap alternate depth lanes across the centre so the fan also fills the floor plane.
                    float depthLane = Mathf.Min(i, Def.pellets - 1 - i) % 2 == 0 ? 1f - u : u;
                    drift = Mathf.Lerp(-Def.spreadDepth, Def.spreadDepth, depthLane);
                    // Keep an aimed centre and two guaranteed edges. Jitter only inside the remaining lanes.
                    if (i > 0 && i < Def.pellets - 1 && u != .5f)
                        u += Random.Range(-.2f, .2f) / (Def.pellets - 1);
                    lift = Mathf.Lerp(-Def.airConeDeg, Def.airConeDeg, u);
                    speed = Random.Range(.9f, 1.1f);
                }
                else if (Def.blunderbuss)
                {
                    u = Mathf.Clamp01(u + Random.Range(-.35f, .35f) / Def.pellets);
                    drift = Mathf.Lerp(-Def.spreadDepth, Def.spreadDepth, u);
                    lift = Random.Range(-Def.coneDeg, Def.coneDeg);
                    speed = Random.Range(.75f, 1.15f);
                    range = Random.Range(.75f, 1f);
                    drag = 1.3f;
                }
                var fired = Shot.Spawn(Def, muzzle.x, body.depth, height, facing, drift, angledDown, DepthTolerance, activeRangedPower,
                    owner: this, source: source, element: bm.element, status: bm.status, statusStacks: bm.stacks,
                    extraPierce: bm.extraPierce, tint: Def.ThrowsBall && source == DamageSource.Weapon ? null : bm.color, procCoef: Def.PelletProcCoef,
                    volley: volley, liftDeg: lift, speedMul: speed, rangeMul: range, drag: drag,
                    round: mixed != null ? mixed[i] : bm.round);
                ComeDown(fired);
                // 热烈's charge: its level raises the damage only (a bigger power would also stretch the shot)
                if (fired && Kit is WizardKit wizard)
                {
                    if (wizard.ChargeRank != 1f) fired.ScaleDamage(wizard.ChargeRank);
                    if (wizard.Practice) wizard.Practice.DressShot(fired);
                }
                if (Kit is YamiKit { Practice: var form } && form) form.DressShot(fired);
            }
        }

        // ------------------------------------------------------------------ jump + air fire
        public bool Jump()
        {
            if (State != PlayerState.Free) return false;
            ResetAirMelee(false);
            State = PlayerState.Air; vz = JumpSpeed; hover = 0; AirShotsThisJump = 0; timer = 0; airVx = 0;
            GameAudio.Action(GameAudio.Cue.Jump, body.x);
            airFireQueued = false; reloadOnLand = false;
            return true;
        }

        /// L: hop backwards (away from where the character faces), keeping the facing so air shots still go forward.
        public bool BackHop()
        {
            bool ready = State switch
            {
                PlayerState.Free or PlayerState.Reload => true,
                PlayerState.Attack => seqIndex >= 1,
                PlayerState.Melee => meleeDone,
                PlayerState.Punch => punchHit,
                PlayerState.Cast => castDone,
                PlayerState.Dodge => !Invulnerable,
                _ => false
            };
            if (!ready) return false;
            bool cancelledAttack = State is PlayerState.Attack or PlayerState.Melee or PlayerState.Punch or PlayerState.Cast;
            if (cancelledAttack)
                GhostFade.CancelAfterimage(view, ChangedPicture);
            seqIndex = -1;
            meleeQueued = punchQueued = false;
            ReloadMoving = false;
            ResetAirMelee(true);
            invuln = Mathf.Max(invuln, DodgeInvuln);
            State = PlayerState.Air; vz = BackHopSpeed; hover = 0; AirShotsThisJump = 0; timer = 0;
            BackHopPose(0);
            GameAudio.Action(GameAudio.Cue.BackHop, body.x, cancelledAttack ? 1.1f : 1f);
            airVx = -facing * BackHopRun;
            airFireQueued = false; reloadOnLand = false;
            if (!BackHopShotAllowed) CancelRangedInput();   // a J held into the hop does not fire from it
            BackHops++;
            FxClip.Play("hop-dust", body.FeetPoint, body.SortingOrder - 1, width: 1.1f, flip: facing < 0f, share: true);
            return true;
        }

        public int BackHops { get; private set; }

        bool TryAirShot(float power = 1f, Vector2? bowTarget = null)
        {
            if (Kit is BuckKit buck && buck.Combat && buck.Combat.WaitingForRelay) return false;
            if (BackHopAttackSpent || airSlashTime > 0 || AirShotsThisJump >= MaxAirShots || cooldown > 0 || hover > 0) return false;
            if (backHopping && !BackHopShotAllowed) return false;
            if (power <= 1f && !backHopping && body.height < MinAirShotHeight) { airFireQueued = vz > 0; return false; }
            airFireQueued = false;
            if (!Def.Unlimited && ammo[CharIndex] <= 0)
            {   // empty magazine in the air: attack means reload, which can only happen on the ground
                DryFire();
                reloadOnLand = true;
                return false;
            }
            AirShotsThisJump++;
            activeRangedPower = power;
            activeBowTarget = bowTarget;
            Armed = true; sheathe = SheatheSeconds;
            // the hover pauses the jump arc; afterwards the jump carries on (still rising if it was)
            float interval = FireInterval;
            float hang = Def.ThrowsBall && !backHopping ? AirHover * (4f / 3f) : AirHover;
            // Charged shots leave on release. Their animation plays while the existing jump or hop continues.
            hover = airHoverDuration = power > 1f ? 0f : Mathf.Max(0f, Def.blunderbuss ? Mathf.Min(hang, interval) : hang);
            if (hover > 0f)
            {
                pausedVz = backHopping ? vz : Mathf.Max(vz, 0f);
                vz = 0f;
            }
            cooldown = power > 1f || Def.blunderbuss ? interval : Mathf.Min(interval, hover + .02f);
            if (Def.ThrowsBall && !backHopping)   // 打铁花's air swing keeps its own pace, so three still fit in one jump
                cooldown = batSweep ? Def.jumpThrowInterval / Stats.Get(Stat.AttackSpeed)
                    : Mathf.Max(interval, Def.jumpThrowInterval / Stats.Get(Stat.AttackSpeed));
            var shotClip = backHopping ? (c.backHopShot ? c.backHopShot : c.armedAir) : c.airShot;
            if (Def.ThrowsBall) shotClip = ThrowClip(shotClip, backHopping ? farHopThrow : farJumpThrow);
            airDouble = power > 1f && !backHopping ? DoubleBarrelArt("gorilla-double-air") : null;
            if (airDouble) shotClip = airDouble;
            airReleaseClip = shotClip && shotClip.projectileReleaseFrame >= 0 ? shotClip : null;
            airReleased = false;
            if (airReleaseClip)
            {
                if (power > 1f)
                {
                    var chargedClip = airReleaseClip;
                    Frame(chargedClip, chargedClip.projectileReleaseFrame);
                    EmitAirShot();
                    airReleased = true;
                    airReleaseClip = null;
                    anim.Play(chargedClip, false, restart: true, startFrame: chargedClip.projectileReleaseFrame);
                    return true;
                }
                Frame(airReleaseClip, 0);
                TickAirRelease(hover > 0f ? 0f : 1f);
                if (hover <= 0f) airReleaseClip = null;
                return true;
            }
            if (Def.ThrowsBall && c.jump) Frame(c.jump, c.jump.FrameCount / 2);
            else if (shotClip && shotClip.HasBakedWeapon) anim.Play(shotClip, false, restart: true);
            else Frame(shotClip, 0);
            EmitAirShot();
            return true;
        }

        LayeredClip airDouble;   // 双管齐下 let go in the air: its recoil

        void TickAirRelease(float progress)
        {
            // The hand and projectile meet at the same point regardless of the number of authored poses.
            if (Def.ThrowsBall && !backHopping)
            {
                TickJumpThrow(progress);
                return;
            }
            int pose = Mathf.Clamp((int)(progress * airReleaseClip.FrameCount), 0, airReleaseClip.FrameCount - 1);
            if (!airReleased && pose >= airReleaseClip.projectileReleaseFrame)
            {
                Frame(airReleaseClip, airReleaseClip.projectileReleaseFrame);
                EmitAirShot();
                airReleased = true;
            }
            Frame(airReleaseClip, pose);
        }

        void TickJumpThrow(float progress)
        {
            const float releasePoint = 0.65f;
            var clip = airReleaseClip;
            int release = clip.projectileReleaseFrame;
            if (progress < releasePoint && release > 0)
            {
                Frame(clip, Mathf.Min(release - 1, (int)(release * progress / releasePoint)));
                return;
            }

            Frame(clip, release);
            EmitAirShot();
            // ClipPlayer continues this same clip in Air() after the physics hover ends.
            anim.Play(clip, false, restart: true, startFrame: release);
            float elapsedSinceRelease = (progress - (release == 0 ? 0f : releasePoint)) * airHoverDuration;
            anim.Tick(Mathf.Max(0f, elapsedSinceRelease));
            airReleased = true;
            airReleaseClip = null;
        }

        /// Whose charge effect to show: the hero's, or none while a spirit shows it on its own body.
        internal string ChargeLook => Kit is BuckKit { Combat: var gun } && gun && gun.RailCharging ? ChargeFeedback.OnBody : Kit is WizardKit { Practice: var spirit } && spirit && spirit.ShowsCharge ? ChargeFeedback.OnBody : Def?.id;

        void EmitAirShot()
        {
            if (ShellLoading) shellProgress = -1f;
            ShotsFired++;
            LastRangedPower = activeRangedPower;
            if (!OwnShotSound()) GameAudio.Shot(CharIndex, body.x);
            ShowNow(0);
            var m = view.MuzzleWorld();
            Vector3 muzzle = m ?? transform.position + new Vector3(facing * 0.7f, 0.5f, 0);
            float h = Mathf.Max(0.1f, muzzle.y - body.GroundPoint.y);
            float shellCritMultiplier = (Kit as BuckKit)?.DoubleBarrelCritMultiplier(activeRangedPower) ?? 1f;
            EmitVolley(muzzle, h, DamageSource.AirShot, shellCritMultiplier, !backHopping);
            float downAngle = backHopping ? 0f : Shot.DownAngle(activeRangedPower);
            LastShotAirborne = true;
            LastAirMuzzle = muzzle = SeenMuzzle(muzzle);
            LastAirShotAngle = facing > 0 ? -downAngle : 180f + downAngle;
            if (activeRangedPower > 1f) Haptics.For(this, Buzz.Heavy);
            ChargeFeedback.Release(muzzle, LastAirShotAngle, activeRangedPower, body.SortingOrder + 10, ChargeLook);
            if (Def.blunderbuss) Fx.MuzzleFlash(muzzle, LastAirShotAngle, body.SortingOrder + 8);
            CombatEvents.Attack(this, this, DamageSource.AirShot);
            GameFeel.Shake(Def.shake * 0.5f, 0.08f);
            kick = Def.recoil * 0.6f;
        }

        void ResetAirMelee(bool backHop)
        {
            backHopping = backHop;
            airReleaseClip = null;
            airMeleeUsed = airPunching = false;
            airSlashTime = 0;
            airSlashHit = false;
        }

        /// Coming down again from a jump, or from an edge.
        internal bool FallingFree => State == PlayerState.Air && vz <= 0f && hover <= 0f && !backHopping;
        /// Off something he stood on (RhinoMachines.Bus), `lift` over the floor: he falls from there, or hops first.
        internal void FallFrom(float lift, float along, float hop)
        {
            body.height += lift;
            if (!IsAlive || State == PlayerState.Down) { body.Sync(); return; }
            CancelRangedInput();
            if (State != PlayerState.Air) { State = PlayerState.Air; hover = 0f; ResetAirMelee(false); vz = hop; }
            airVx = along;
            body.Sync();
        }

        void Air(float dt, Vector2 move, bool melee)
        {
            if (melee) Melee();
            if (rhinoRapid && rhinoRapid.HoldAltitude && !melee && !backHopping)
            {
                vz = 0f;
                return;
            }
            if (Kit is BuckKit { Combat: { ExchangeHangs: true } })
            {   // a gun is on its way up to him: he waits for it here, and the jump goes on from where it was
                if (Mathf.Abs(move.x) > .2f) facing = Mathf.Sign(move.x);
                return;
            }
            if (!Brawler && airFireQueued) TryAirShot();
            if (hover > 0)
            {   // each air shot hangs in the air for a moment
                if ((hover -= dt) <= 0) vz = pausedVz;
                showWeapon = true;
                if (airReleaseClip)
                {
                    TickAirRelease(Mathf.Max(0f, 1f - hover / airHoverDuration));
                    if (hover <= 0f) airReleaseClip = null;
                }
                else anim.Tick(dt);
                return;
            }
            bool posedHop = backHopping;
            float previous = posedHop ? BackHopProgress : 0f;
            // 机械翅膀 (Buck's 空格+L) holds him at the top of the jump; shots and punches carry on as usual
            if (!posedHop && Kit is BuckKit winged && winged.Combat && winged.Combat.HoldWings(vz)) vz = 0f;
            else vz -= (airPunching ? Gravity : JumpGravityAt(vz)) * dt;
            float progress = posedHop ? BackHopProgress : 0f;
            if (posedHop)
            {
                // Feet push off, tuck and touch down before the last recovery pose. The path is
                // sampled by progress so the grounded ends and travel distance also hold at low FPS.
                float flight = Mathf.InverseLerp(.065f, .865f, progress);
                body.height = (2f * BackHopSpeed * BackHopSpeed / Gravity) * flight * (1f - flight);
                float travel = (Mathf.SmoothStep(0f, 1f, progress) - Mathf.SmoothStep(0f, 1f, previous)) * 2f * BackHopSpeed / Gravity;
                body.x = Mathf.Clamp(body.x + airVx * travel, minX, maxX);
            }
            else
            {
                body.height = Mathf.Max(0f, body.height + vz * dt);
                if (airVx != 0) body.x = Mathf.Clamp(body.x + airVx * dt, minX, maxX);
            }
            // vertical jump: same depth line, only a little air control sideways
            if (Mathf.Abs(move.x) > 0.2f)
            {
                facing = Mathf.Sign(move.x);
                body.x = Mathf.Clamp(body.x + move.x * Def.walkSpeed * Stats.Get(Stat.MoveSpeed) * dt, minX, maxX);
            }
            if (airSlashTime > 0)
            {
                showWeapon = MeleeShowsWeapon;
                float swing = dt * meleePace;   // the swing runs on attack speed, the fall does not
                if (c.airMelee)
                {
                    float swingProgress = 1f - Mathf.Clamp01((airSlashTime - swing) / .22f);
                    int pose = Mathf.Min((int)(swingProgress * c.airMelee.FrameCount), c.airMelee.FrameCount - 1);
                    if (!airSlashHit && pose >= c.airMelee.impactFrame)
                    {
                        Frame(c.airMelee, c.airMelee.impactFrame);
                        StrikeMelee(0, true);
                        airSlashHit = true;
                    }
                    Frame(c.airMelee, pose);
                }
                else Frame(c.melee, airSlashTime > 0.09f ? 1 : 2);
                airSlashTime -= swing;
            }
            else if (airPunching && c.airPunch)
            {
                int pose = c.airPunch.FrameCount <= 2 ? (vz > 0 ? 0 : 1)
                    : Mathf.RoundToInt((1f - Mathf.Clamp01(body.height / diveStartHeight)) * (c.airPunch.FrameCount - 1));
                Frame(c.airPunch, pose);
            }
            else if (!anim.Finished && anim.Clip && (anim.Clip == c.airShot || anim.Clip == c.backHopShot || anim.Clip == airDouble ||
                (Def.ThrowsBall && (anim.Clip == farJumpThrow || anim.Clip == farHopThrow))))
            {
                showWeapon = true;
                anim.Tick(dt);
            }
            else if (posedHop && BackHopClip)
                BackHopPose(progress);
            else if (!Brawler && c.wingsHover && Kit is BuckKit { Combat: { WingsHolding: true } })
            {
                showWeapon = true;
                Frame(c.wingsHover, c.wingsHover.FrameAt(Mathf.Repeat(Time.time, c.wingsHover.FrameStart(c.wingsHover.FrameCount))));
            }
            else if (!Brawler && !Def.ThrowsBall && Armed && c.armedAir)
            {
                showWeapon = true;
                int pose = c.armedAir.FrameCount > 2   // a drawn jump, first frame to last; the old pairs are up and down
                    ? Mathf.RoundToInt(JumpProgress(vz) * (c.armedAir.FrameCount - 1))
                    : (vz > 0 ? 0 : 1);
                Frame(c.armedAir, pose);
            }
            else if (c.jump)
            {
                float jumpProgress = JumpProgress(vz);
                Frame(c.jump, Mathf.RoundToInt(jumpProgress * (c.jump.FrameCount - 1)));
            }
            else Frame(c.unarmedAir, 3);
            if (posedHop ? progress >= 1f : body.height <= 0)
            {
                if (airMeleeUsed && !airSlashHit && c.airMelee && c.airMelee.impactFrame >= 0)
                {
                    Frame(c.airMelee, c.airMelee.impactFrame);
                    StrikeMelee(0, true);
                    airSlashHit = true;
                }
                if (c.land && anim.Clip == c.jump) anim.Play(c.land, false, restart: true);
                else if (posedHop && BackHopClip && BackHopClip.FrameCount > HopFlight) anim.Play(BackHopClip, false, restart: true, startFrame: HopFlight);
                body.height = 0; State = PlayerState.Free; sheathe = SheatheSeconds; airVx = 0;
                if (airPunching) { airPunching = false; AirSmash(); }
                Landed?.Invoke();
                if (Kit is YamiKit { Practice: { TwoLegged: true } light }) light.Touchdown();
                else FxClip.Play("land-dust", body.FeetPoint, body.SortingOrder - 1, width: 1.3f, share: true);
                if (Kit is not WizardKit { Practice: { SmashLands: true } }) GameAudio.Action(GameAudio.Cue.Land, body.x);   // a spirit's smash is heard instead
                airFireQueued = false;
                if (reloadOnLand) { reloadOnLand = false; StartReload(move.magnitude > 0.2f); }
            }
        }

        // ------------------------------------------------------------------ dodge / reload / melee / skill
        public bool StartDodge(Vector2 dir)
        {
            if (State != PlayerState.Free && State != PlayerState.Reload && !(State == PlayerState.Attack && seqIndex >= 1)) return false;
            if (Stats.Has(ActorFlag.NoDodge)) return false;
            bool followup = rollRecovery > 0;
            if (followup && (State != PlayerState.Free || chainedRolls >= ChainRollsAllowed || !LanProgress.CanChainRoll(this))) return false;
            BeginRoll(dir, followup);
            return true;
        }

        void BeginRoll(Vector2 dir, bool followup)
        {
            CancelRangedInput();
            chainedRolls = followup ? chainedRolls + 1 : 0;
            rollRecovery = 0;
            queuedRoll = Vector2.zero;
            rollMeleeQueued = false;
            dodgeDir = dir.magnitude > .2f ? dir.normalized : new Vector2(-facing, 0);
            if (Mathf.Abs(dodgeDir.x) > .2f) facing = Mathf.Sign(dodgeDir.x);
            State = PlayerState.Dodge; timer = 0; invuln = Mathf.Max(invuln, DodgeInvuln); ghostClock = 0;
            EvasionPose(c.roll, 0, false);
            CombatEvents.Act(this, ActionKind.Dodge);
        }

        void DodgeTick(float dt, bool dodgePressed, bool meleePressed, Vector2 move)
        {
            if (dodgePressed && chainedRolls < ChainRollsAllowed && queuedRoll == Vector2.zero && LanProgress.CanChainRoll(this))
                queuedRoll = move;
            timer += dt;
            if (meleePressed && timer >= DodgeSeconds - RollMeleeBufferSeconds) rollMeleeQueued = true;
            float sp = (timer < DodgeInvuln ? 9f : 2.5f) * GearRollScale;   // 体能 30: rolls 25% farther
            body.x = Mathf.Clamp(body.x + dodgeDir.x * sp * dt, minX, maxX);
            body.depth = Mathf.Clamp(body.depth + dodgeDir.y * sp * 0.45f * dt, DepthBody.MinDepth, DepthBody.MaxDepth);
            EvasionPose(c.roll, timer / Mathf.Max(DodgeSeconds, .001f), false);
            if ((ghostClock -= dt) <= 0 && timer < DodgeInvuln)
            {
                ghostClock = 0.05f;
                var ghost = ChangedPicture;
                if (view.clip) GhostFade.Spawn(ghost ? ghost : view.clip.body[view.frame], transform, body.SortingOrder - 2, new Color(0.7f, 1f, 0.95f, 0.45f));
            }
            if (timer < DodgeSeconds) return;
            if (queuedRoll != Vector2.zero && !Stats.Has(ActorFlag.NoDodge) && LanProgress.CanChainRoll(this))
            {
                BeginRoll(queuedRoll, true);
                return;
            }
            rollRecovery = RollRecoverySeconds;
            State = PlayerState.Free;
            sheathe = Mathf.Min(sheathe, .3f);
            if (rollMeleeQueued)
            {
                rollMeleeQueued = false;
                Melee();
            }
        }

        // Fit the authored poses to the existing movement and invulnerability windows.
        internal float EvasionFrame { get; private set; }
        internal float EvasionFramesPerSecond
        {
            get
            {
                if (!view.clip) return 0;
                float duration = State == PlayerState.Dodge && view.clip == c.roll ? DodgeSeconds :
                    State == PlayerState.Air && backHopping && view.clip == BackHopClip ? 2f * BackHopSpeed / Gravity : 0f;
                return duration > 0 ? view.clip.FrameCount * Time.timeScale / duration : 0;
            }
        }

        float BackHopProgress => Mathf.InverseLerp(BackHopSpeed, -BackHopSpeed, vz);

        // In the eight authored poses frame 3 is the apex, 5 absorbs the landing and 6–7 recover.
        static readonly float[] BackHopPoseStarts = { 0f, .07f, .17f, .36f, .57f, .775f, .855f, .93f };
        /// A hop drawn whole has more than eight: the rest straighten up from the squat once it is on the ground (HopLanding).
        const int HopFlight = 8;
        internal static int BackHopFrame(float progress, int count)
        {
            count = Mathf.Min(count, HopFlight);
            if (count != BackHopPoseStarts.Length)
                return Mathf.Clamp((int)(progress * count), 0, Mathf.Max(0, count - 1));
            for (int i = count - 1; i > 0; i--)
                if (progress >= BackHopPoseStarts[i]) return i;
            return 0;
        }

        bool HopLanding => anim.Clip && anim.Clip == BackHopClip && anim.Clip.FrameCount > HopFlight;

        LayeredClip BackHopClip => Armed && !stowAfterCast && c.armedDodge ? c.armedDodge : c.dodge;

        void BackHopPose(float progress)
        {
            var clip = BackHopClip;
            if (!clip || clip.FrameCount == 0) return;
            showWeapon = Armed && !stowAfterCast;
            EvasionFrame = progress * clip.FrameCount;
            Frame(clip, BackHopFrame(progress, clip.FrameCount));
        }

        void EvasionPose(LayeredClip clip, float progress, bool withWeapon)
        {
            if (!clip || clip.FrameCount == 0) return;
            showWeapon = withWeapon;
            EvasionFrame = Mathf.Clamp01(progress) * clip.FrameCount;
            Frame(clip, Mathf.Min((int)EvasionFrame, clip.FrameCount - 1));
        }

        /// Number of times fire was pressed on an empty magazine in the air (test hook).
        public int DryFires { get; private set; }

        bool airFireQueued, reloadOnLand;
        float pausedVz;

        void DryFire()
        {
            DryFires++;
            cooldown = 0.3f;
            var g = view.GripWorld() ?? (body.FeetPoint + new Vector3(facing * 0.5f, body.height + 0.7f, 0));
            FxClip.Play("hop-dust", g, body.SortingOrder + 9, width: .55f, seconds: .3f, share: true);
        }

        /// Reloading doesn't root you: hold a direction to walk (a bit slower, no running) while the hands reload.
        public static float ReloadMoveFactor = 0.85f;
        public bool ReloadMoving { get; private set; }

        LayeredClip ReloadClip(bool moving)
        {
            // A legacy walk cycle has no shell-insertion poses; keep the working gun while loading older art.
            return moving && c.reloadWalk && (!ShellLoading || c.reloadWalk.HasShellPoses) ? c.reloadWalk : c.reload;
        }

        void ShowShellProgress(LayeredClip clip)
        {
            if (!clip) return;
            if (!clip.HasShellPoses)
            {
                Frame(clip, Mathf.Min((int)(shellProgress * clip.FrameCount), clip.FrameCount - 1));
                return;
            }
            bool nextShell = !shellTopUp && shellProgress >= .5f;
            float phase = shellTopUp ? shellProgress : shellProgress * 2f - (nextShell ? 1f : 0f);
            Frame(clip, LayeredClip.PoseAt(nextShell ? clip.nextShellPoses : clip.firstShellPoses, phase));
        }

        bool PlayShellSettle(bool moving)
        {
            if (Time.time >= reloadSettleUntil || (view.clip != c.reload && view.clip != c.reloadWalk)) return false;
            var clip = ReloadClip(moving);
            if (!clip || !clip.HasShellPoses) return false;
            showWeapon = true;
            float progress = 1f - (reloadSettleUntil - Time.time) / ReloadSettleTime;
            Frame(clip, LayeredClip.PoseAt(clip.settleShellPoses, progress));
            return true;
        }

        void ReloadTick(float dt, Vector2 move, bool dodge)
        {
            showWeapon = true;
            if (dodge && StartDodge(move)) return;
            ReloadMoving = move.magnitude > 0.2f;
            if (ReloadMoving)
            {
                if (Mathf.Abs(move.x) > 0.2f) facing = Mathf.Sign(move.x);
                float ms = Stats.Get(Stat.MoveSpeed) * ReloadMoveFactor;
                body.x = Mathf.Clamp(body.x + move.x * Def.walkSpeed * ms * dt, minX, maxX);
                body.depth = Mathf.Clamp(body.depth + move.y * Def.depthSpeed * ms * dt, DepthBody.MinDepth, DepthBody.MaxDepth);
            }
            var clip = ReloadClip(ReloadMoving);
            if (ShellReloadPending)
            {
                float previous = shellProgress;
                shellProgress = Mathf.Min(1f, shellProgress + dt / reloadTotal);
                if (!shellTopUp && previous < .5f && shellProgress >= .5f) SeatShotgunShell();
                ShowShellProgress(clip);
                if (shellProgress < 1f) return;
                SeatShotgunShell();
                if (clip && clip.HasShellPoses)
                {
                    Frame(clip, clip.settleShellPoses[0]);
                    reloadSettleUntil = Time.time + ReloadSettleTime;
                }
                shellProgress = -1f;
                FinishReload();
                return;
            }
            Frame(clip, Mathf.Min(Mathf.FloorToInt(ReloadProgress * (clip ? clip.FrameCount : 1)), clip ? clip.FrameCount - 1 : 0));
            if ((timer -= dt) <= 0)
            {
                ammo[CharIndex] = Def.ammo;
                FinishReload();
            }
        }

        void SeatShotgunShell()
        {
            if (ammo[CharIndex] >= Def.ammo) return;
            ammo[CharIndex]++;
            var cue = Ammo == 1 ? GameAudio.Cue.ShellFirst : GameAudio.Cue.ShellSecond;
            GameAudio.Action(cue, body.x);
        }

        void FinishReload()
        {
            State = PlayerState.Free; Armed = true; sheathe = SheatheSeconds; ReloadMoving = false;
        }

        public bool StartReload() => StartReload(walkingShot || Moving);

        bool StartReload(bool moving)
        {
            if (Kit is BuckKit buck && buck.Combat && buck.Combat.WaitingForRelay) return false;
            if (Def.Unlimited || State != PlayerState.Free && State != PlayerState.Attack) return false;
            if (ammo[CharIndex] >= Def.ammo) return false;
            reloadTotal = ReloadSeconds;
            bool resume = ShellReloadPending;
            if (ShellLoading)
            {
                if (!resume)
                {
                    shellProgress = 0f;
                    shellTopUp = Ammo > 0;
                }
                if (shellTopUp) reloadTotal *= .65f;
            }
            stowAfterCast = false;
            State = PlayerState.Reload; timer = reloadTotal; seqIndex = -1; Armed = true;
            if (ShellLoading)
            {
                reloadSettleUntil = 0f;
                ReloadMoving = moving;
                showWeapon = true;
                ShowShellProgress(ReloadClip(moving));
            }
            if (!resume) CombatEvents.Act(this, ActionKind.Reload);
            return true;
        }

        public bool Melee()
        {
            if (Kit is YamiKit yami && yami.Practice && yami.Practice.OccupiesControls) return false;
            if (Kit is BuckKit armor && armor.Combat && armor.Combat.HoldsMelee()) return true;
            if (!c.melee) return false;
            CancelRangedInput();
            if (State == PlayerState.Air)
            {
                if (airMeleeUsed || BackHopAttackSpent || airPunching || hover > 0) return false;
                airMeleeUsed = true;
                airSlashTime = 0.22f;
                meleePace = SwingPace;
                airFireQueued = false;
                if (!MeleeShowsWeapon)
                {
                    Armed = showWeapon = false;
                    Frame(c.airMelee ? c.airMelee : c.melee, c.airMelee ? 0 : 1);
                }
                MeleeCount++;
                CombatEvents.Attack(this, this, DamageSource.Melee);
                airSlashHit = !c.airMelee || c.airMelee.impactFrame <= 0;
                if (airSlashHit) StrikeMelee(0, true);
                return true;
            }
            if (State == PlayerState.Melee)
            {
                meleeQueued = meleeStage < LastMeleeStage;
                return meleeQueued;
            }
            bool recovering = (State == PlayerState.Attack && seqIndex >= 1) || (State == PlayerState.Punch && punchHit);   // K cancels a shot's or a punch's recovery
            if (State != PlayerState.Free && !recovering) return false;
            seqIndex = -1;
            BeginMelee(0);
            return true;
        }

        bool MeleeShowsWeapon => !(Kit is BuckKit) && !(Kit is YamiKit yami && yami.Practice && yami.Practice.UnarmedStyle);

        void BeginMelee(int stage)
        {
            meleeStage = stage;
            meleeQueued = false;
            meleePace = SwingPace;
            State = PlayerState.Melee; timer = 0; meleeDone = false; Armed = MeleeShowsWeapon; sheathe = SheatheSeconds;
            MeleeSwings++;
            if (!MeleeShowsWeapon)
            {
                showWeapon = false;
                Frame(MeleeClip(stage), 0);
            }
            MeleeCount++;
            CombatEvents.Attack(this, this, DamageSource.Melee);
        }
        public int MeleeCount { get; private set; }

        /// K melee wind-up and impact hold for clips with 4 key poses (MeleeStrikeFor has the whole rhythm).
        public static float MeleeWindup = 0.13f, MeleeImpactHold = 0.15f;
        /// Holding a direction this long turns walking into running.
        public static float RunDelay = 0.30f;
        /// Walk to run speed takes this long, the steps quickening with it (12-17: 0.15 felt like a jolt).
        const float RunAccelerationSeconds = 0.3f;
        /// Past this share of the speed-up the strip switches from walking to running, on the same step.
        const float RunClipAt = .45f;
        /// Letting go at a run carries the hero on this long, slowing to a stop, instead of stopping dead.
        public static float SkidSeconds = .12f;

        /// Letting go at a walk finishes the step in this long, so a tap of a direction shows one whole step.
        internal static float StepSeconds = .2f;
        /// How much of the walking speed the hero still carries, on average, while that step finishes.
        const float StepCarry = .25f;

        /// The frame of a walk strip where the legs are furthest apart; walking starts there, not on the standing pose the
        /// older strips open with. A strip not listed opens on it (frame 0), or names it as its impact_frame.
        static readonly System.Collections.Generic.Dictionary<string, int> OpenStride = new()
        {
            ["zebra-walk"] = 7,
        };
        internal static int StrideStart(LayeredClip clip) => !clip || clip.FrameCount == 0 ? 0
            : Mathf.Clamp(clip.impactFrame >= 0 ? clip.impactFrame : OpenStride.TryGetValue(clip.id, out int f) ? f : 0, 0, clip.FrameCount - 1);

        (int frame, float runBlend, Vector2 velocity) stride;
        float stepLeft, stepRate;
        float carried;   // seconds the weapon stays in hand while walking (c.armedWalk)
        bool Strolling => anim.Clip && (anim.Clip == c.walk || anim.Clip == c.armedWalk);
        Vector2 stepVelocity;
        float skid;
        Vector2 skidVelocity;

        /// Walk or run strip for this much of the speed-up. The step rate follows the speed from walking's to running's, and
        /// a switch of strip keeps the step it is on (ClipPlayer.PlayInStep), so the feet never jump back to a first frame.
        void StrideClip(float dt, float runBlend, ref int runFrame)
        {
            var want = runBlend >= RunClipAt && c.run ? sprint > SprintClipAt && c.sprint ? c.sprint : c.run : carried > 0f ? c.armedWalk : c.walk;
            if (anim.Clip != want && OnRunStrip && (want == c.run || want == c.sprint))
            {   // run and sprint put their feet down on different pictures: carried over from footfall to footfall, none skipped or heard twice
                anim.PlayInStep(want, RunFootfalls.Carry(anim.Clip, want, anim.Phase));
                runFrame = view.frame;
            }
            else if (anim.Clip != want && (Strolling || OnRunStrip)) anim.PlayInStep(want, anim.Phase);
            else anim.Play(want, startFrame: want == c.run || want == c.sprint ? 0 : StrideStart(want));
            float walkCycle = ClipPlayer.Cycle(c.walk), runCycle = ClipPlayer.Cycle(c.run);
            float rate = 1f;
            if (walkCycle > 0f && runCycle > 0f)
            {   // steps a second, from walking's to running's, then played on whichever strip is showing
                float steps = Mathf.Lerp(1f / walkCycle, 1f / runCycle, runBlend);
                rate = steps * ClipPlayer.Cycle(anim.Clip) * SprintScale;
            }
            anim.Tick(dt, rate);
        }

        /// The first idle frames after letting go at a run (or more than half way to one): the hero carries on and slows to a
        /// stop on the running strip, which slows down with it. Anything pressed takes over at once.
        bool Skid(float dt)
        {
            if (stride.frame == Time.frameCount - 1 && stride.runBlend > .5f && c.run && SkidSeconds > 0f)
            {
                skid = SkidSeconds;
                skidVelocity = stride.velocity;
            }
            else if (stride.frame == Time.frameCount - 1 && Strolling) BeginStep();
            stride.frame = -1;
            if (skid <= 0f) return FinishStep(dt);
            float before = skid / SkidSeconds;
            skid = Mathf.Max(0f, skid - dt);
            float after = skid / SkidSeconds;
            // speed falls off in step with the time left (half the running speed's distance over SkidSeconds, about 0.35)
            float carried = SkidSeconds * (before * before - after * after) / 2f;
            body.x = Mathf.Clamp(body.x + skidVelocity.x * carried, minX, maxX);
            body.depth = Mathf.Clamp(body.depth + skidVelocity.y * carried, DepthBody.MinDepth, DepthBody.MaxDepth);
            if (!OnRunStrip) anim.PlayInStep(c.run, anim.Phase);
            anim.Tick(dt, Mathf.Lerp(.35f, 1f, before));
            return true;
        }

        /// Let go at a walk: the foot in the air comes down before the hero stands. The feet are under the hero a quarter
        /// of the strip after each open stride (two strides a strip).
        void BeginStep()
        {
            float open = StrideStart(anim.Clip) / (float)Mathf.Max(1, anim.Clip.FrameCount);
            float into = Mathf.Repeat(anim.Phase - open, .5f);
            float share = (into < .25f ? .25f : .75f) - into;
            stepLeft = StepSeconds * Mathf.Min(1f, share / .25f);
            stepRate = stepLeft > 0f ? share * ClipPlayer.Cycle(anim.Clip) / stepLeft : 0f;
            stepVelocity = stride.velocity * StepCarry;
        }

        bool FinishStep(float dt)
        {
            if (stepLeft <= 0f || !Strolling) { stepLeft = 0f; return false; }
            float span = Mathf.Min(dt, stepLeft);
            stepLeft -= span;
            body.x = Mathf.Clamp(body.x + stepVelocity.x * span, minX, maxX);
            body.depth = Mathf.Clamp(body.depth + stepVelocity.y * span, DepthBody.MinDepth, DepthBody.MaxDepth);
            anim.Tick(span, stepRate);
            return true;
        }

        /// How far a full direction walks the hero in a second right now (walking or running, with its move speed), sideways
        /// and in depth: what a co-op guest replays for the input the host has not seen yet (LanSmoothing).
        internal float NetWalkSpeed => Mathf.Lerp(Def.walkSpeed, Def.runSpeed, NetRunBlend) * Stats.Get(Stat.MoveSpeed) * NetSprint;
        internal float NetDepthSpeed => Def.depthSpeed * Stats.Get(Stat.MoveSpeed) * Mathf.Lerp(1f, 1.25f, NetRunBlend) * NetSprint;
        float NetSprint => Moving ? SprintScale : 1f;

        // 脱战疾跑 (issue 433): with nobody left to fight, a run held for a second picks up speed once more; a new fight ends it.
        internal static float SprintAfter = 1f, SprintUp = 1.3f;
        const float SprintRise = .5f, SprintFall = .15f, SprintClipAt = .4f;
        float sprint;
        /// 0 running as ever, 1 at full sprint.
        internal float Sprint => sprint;
        bool OnRunStrip => anim.Clip && (anim.Clip == c.run || anim.Clip == c.sprint);
        float SprintScale => Mathf.Lerp(1f, SprintUp, sprint);
        bool OutOfFight => Level && (Level.Cleared || Camp.Here) && Level.EnemiesAlive == 0;
        void TickSprint(float dt)
        {
            bool goes = moveTime - RunDelay - RunAccelerationSeconds >= SprintAfter && !OnSaddle && OutOfFight;
            if (moveTime <= dt) sprint = 0f;   // a new start, or turned round
            sprint = Mathf.MoveTowards(sprint, goes ? 1f : 0f, dt / (goes ? SprintRise : SprintFall));
        }
        float NetRunBlend => Moving ? Mathf.SmoothStep(0f, 1f, (moveTime - RunDelay) / RunAccelerationSeconds) : 0f;

        /// How far from walking (0) to running (1) he is, for a form with steps of its own.
        internal float StrideBlend => NetRunBlend;

        /// The clip for a combo stage: hits 1, 2 (and 3 in the four-hit combo) have their own, the last is the finisher.
        LayeredClip buckSweep;
        internal int LastMeleeStage => buckSweep || c.melee3 ? 3 : 2;
        internal int ActiveMeleeStage => State == PlayerState.Air ? 0 : meleeStage;
        internal bool InAirMelee => State == PlayerState.Air && airSlashTime > 0f;
        internal int AirbornePose => vz > 1f ? 0 : vz < -1f ? 2 : 1;
        internal int KnockdownPose => phase < 2 ? phase : timer > .2f ? 2 : 3;
        /// How far through a knockdown: 0–1 thrown back, 1–2 lying, 2–3 getting up (a form with more pictures of it than four).
        internal float KnockdownAge => phase == 0 ? Mathf.Clamp(.5f - vz / 10.4f, 0f, .99f) :
            phase == 1 ? 1.99f - Mathf.Clamp01(timer / .55f) * .99f : 2.99f - Mathf.Clamp01(timer / .4f) * .99f;
        /// How far through a jump by its speed, 0 taking off, 1 as fast down again.
        internal float JumpAge => Mathf.InverseLerp(JumpSpeed, -JumpSpeed, vz);
        /// K's blow has landed and is only recovering: the armour's J takes over from it.
        internal bool EndLandedMelee()
        {
            if (State != PlayerState.Melee || !meleeDone) return false;
            meleeQueued = false;
            State = PlayerState.Free;
            return true;
        }

        /// How far through a back-hop, 0–1, or -1 out of one.
        internal float BackHopAge => State == PlayerState.Air && backHopping ? BackHopProgress : -1f;
        /// How far through a dodge, 0–1.
        internal float DodgeAge => State == PlayerState.Dodge ? Mathf.Clamp01(timer / Mathf.Max(DodgeSeconds, .001f)) : 0f;
        LayeredClip MeleeClip(int stage) => stage switch
        {
            0 when c.melee1 => c.melee1,
            1 when c.melee2 => c.melee2,
            2 when c.melee3 => c.melee3,
            2 when buckSweep => buckSweep,
            _ => c.melee
        };

        static int StrikePose(LayeredClip clip, float elapsed, float strike, float end)
        {
            int contact = Mathf.Clamp(clip.impactFrame, 0, clip.FrameCount - 1);
            if (elapsed < strike) return Mathf.FloorToInt(contact * elapsed / strike);
            return Mathf.Min(clip.FrameCount - 1, contact + (int)((clip.FrameCount - contact) * (elapsed - strike) / (end - strike)));
        }

        void MeleeTick(float dt)
        {
            dt *= meleePace;   // wind-up, blow, recovery and lunge together: the same swing, sooner over
            timer += dt;
            showWeapon = MeleeShowsWeapon;
            var clip = MeleeClip(meleeStage);
            if (meleeStage == 2 && clip && clip.id == "rhino-schoolbag-horn-butt")
            {
                TickSchoolbagHorn(clip, dt);
                return;
            }
            var s = MeleeStrikeFor(meleeStage, false);
            if (s.leanIn)
            {
                // Shift the weight onto the leading limb before contact. Sampling the same
                // curve at both frame edges preserves the planted-foot travel at low FPS.
                float previous = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s.strike * .35f, s.impact, timer - dt));
                float current = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s.strike * .35f, s.impact, timer));
                body.x = Mathf.Clamp(body.x + facing * s.lunge * (current - previous), minX, maxX);
            }
            bool four = clip && clip.FrameCount >= 4;
            int f = timer < s.strike ? 0 : timer < s.impact ? 1 : !four ? 2 : timer < s.recover ? 2 : 3;
            Frame(clip, clip && clip.impactFrame >= 0 ? StrikePose(clip, timer, s.strike, s.end) : f);
            if (!meleeDone && timer >= s.strike)
            {
                if (clip && clip.impactFrame >= 0) Frame(clip, clip.impactFrame);
                meleeDone = true;
                StrikeMelee(meleeStage, false);
            }
            // Only integrate the part of this frame inside the lunge, after sampling first contact.
            float travelTime = Mathf.Clamp(timer, s.strike, s.impact) - Mathf.Clamp(timer - dt, s.strike, s.impact);
            if (!s.leanIn && s.impact > s.strike)
                body.x = Mathf.Clamp(body.x + facing * s.lunge * travelTime / (s.impact - s.strike), minX, maxX);
            if (meleeQueued && !s.finisher && timer >= s.impact)
                BeginMelee(meleeStage + 1);
            else if (timer >= s.end)
                State = PlayerState.Free;
        }

        /// The four-hit combo follows the hero's table (CharacterDef.comboHits). Otherwise combo hits 1 and 2 are light, so
        /// the chain connects; the finisher is the character's own hit, or a knock-down for characters whose melee is
        /// otherwise light. A single air swing keeps the character's own hit.
        internal HitType MeleeHitType(int stage, bool airborne)
        {
            if (airborne) return Def.meleeHit;
            if (c.melee3 && Def.comboHits != null && stage < Def.comboHits.Length) return Def.comboHits[stage];
            if (stage < LastMeleeStage) return HitType.Light;
            return Def.meleeHit == HitType.Light ? HitType.Down : Def.meleeHit;
        }

        void StrikeMelee(int stage, bool airborne, Vector3? hornTip = null)
        {
            if (Kit is WizardKit wizard && wizard.Practice && wizard.Practice.OnStrike()) return;
            if (Kit is YamiKit yami && yami.Practice && yami.Practice.OnStrike(stage, airborne)) return;
            if (Kit is BuckKit { Combat: { FumboArmor: not null } clad }) clad.ArmorSwingSound(airborne ? 2 : stage);
            else if (Kit is YamiKit { Practice: { TwoLegged: true } card }) card.BlowSound(stage, airborne);
            else GameAudio.Swing(this, stage);
            var s = MeleeStrikeFor(stage, airborne);
            bool finisher = s.finisher;
            int damage = s.damage;
            // 3b 乙: the finisher can trigger the bullets' attribute or use up a shot of it; the swing light takes its colour, the hit its element
            var round = MeleeRound(s);
            var element = BulletElement;
            StatusDef roundStatus = null; int roundStacks = 0;
            if (round != null)
            {
                s.tint = round.Color;
                if (round.Element != Element.None) element = round.Element;
                foreach (var (affix, level) in round.parts)
                    if (AmmoAffixes.StatusOf(affix) is StatusDef st && roundStatus == null) { roundStatus = st; roundStacks = level; }
            }
            var mid = hornTip ?? (body.FeetPoint + new Vector3(facing * 0.9f, body.height + 0.75f, 0));
            MeleeFx.Strike(this, mid, s, reach: hornTip.HasValue ? 0f : s.reach, overhead: finisher && Brawler);
            if (Kit is BuckKit { Combat: { WornArmor: true } worn }) worn.ArmorSwingEffect(s);
            GameFeel.Shake(finisher ? 0.18f : 0.1f, 0.08f);
            bool blasted = false;
            foreach (var e in Enemy.AttackTargets.ToArray())
            {
                if (!e.Alive || !s.Covers(this, e, out float ahead)) continue;
                var point = e.Center;
                if (hornTip.HasValue)
                {
                    // The lowered horn sweeps forward and up into the target on this cell.
                    float baseY = e.Body.GroundPoint.y + e.Height;
                    if (ahead < 0f || ahead - e.halfWidth > Mathf.Abs(mid.x - body.x) + .45f ||
                        mid.y < baseY - .14f || baseY + e.bodyHeight < mid.y - .88f) continue;
                    point = new Vector3(Mathf.Clamp(mid.x, e.X - e.halfWidth, e.X + e.halfWidth),
                        Mathf.Clamp(mid.y, baseY, baseY + e.bodyHeight));
                }
                int min = Mathf.Max(1, damage - 4), max = damage + 4;
                // 两仪掌法 (Relie): the K lays a 阴 on the enemy first and keeps 1/8 less of itself for each 阴 there, so
                // from the 8th on it deals nothing (WizardPractice.YinStrike)
                float yin = Kit is WizardKit relie && relie.Practice ? relie.Practice.YinStrike(e) : 1f;
                if (yin < 1f) { min = Mathf.RoundToInt(min * yin); max = Mathf.RoundToInt(max * yin); }
                DamageSystem.Deal(new DamagePacket
                {
                    attacker = this, owner = this, source = DamageSource.Melee, element = element,
                    min = min, max = max, procCoef = 1f, status = roundStatus, statusStacks = roundStacks,
                    reaction = new HitInfo { type = s.hit, dirX = facing,
                        knock = s.knock, shake = s.shake, big = true, point = point,
                        meleeStyle = s.style, meleeFinisher = finisher },
                }, e);
                round?.StickOthers(e, this, roundStatus);
                if (round != null && round.Level(AmmoAffix.Explode) > 0 && !blasted)
                {
                    blasted = true;
                    AmmoMelee.Blast(this, point, e, round.Level(AmmoAffix.Explode), damage);
                }
            }
            if (round != null && round.Level(AmmoAffix.Pierce) > 0)
                AmmoMelee.Wave(this, round, damage);
        }

        // ------------------------------------------------------------------ action pages: U skills / I consumables / O equipment, 1-0 pick
        public const int PageSkills = 0, PageConsumables = 1, PageEquipment = 2;
        public int Page { get; private set; }
        /// Equipment page: the treasure last picked with 1-0 (details shown on the HUD), or -1.
        public int SelectedEquipment { get; private set; } = -1;
        /// Short HUD message ("冷却中" ...).
        public event System.Action<string> Notice;
        public void Say(string msg) { Notice?.Invoke(msg); }

        /// A press that does nothing (cooldown, not learned, can't cast now, an empty slot): no words on screen (the lead
        /// 12-18) — slot `slot` of the row shakes and the denied sound plays; interrupted = a cast broken off (the block
        /// sound). Travels as a notice (DenyMark, then x for interrupted, then the slot) so a guest's row gets it too.
        internal void Deny(int slot, bool interrupted = false) => Notice?.Invoke(DenyMark + (interrupted ? "x" : "") + slot);
        internal const char DenyMark = '\u0007';

        /// A happening the HUD shows without words (the lead 12-18), sent like a notice so a guest's HUD gets it too:
        /// 'r' + resource = a study pile was picked up (its counter in the backpack bumps); 'h' = 祝圣 (the holy chime).
        internal void Signal(char kind, int value = 0) => Notice?.Invoke(SignalMark.ToString() + kind + value);
        internal const char SignalMark = '\u0006';

        internal static bool ReadSignal(string msg, out char kind, out int value)
        {
            kind = '\0'; value = 0;
            if (string.IsNullOrEmpty(msg) || msg.Length < 2 || msg[0] != SignalMark) return false;
            kind = msg[1];
            int.TryParse(msg.Substring(2), out value);
            return true;
        }

        internal static bool ReadDeny(string msg, out int slot, out bool interrupted)
        {
            slot = -1; interrupted = false;
            if (string.IsNullOrEmpty(msg) || msg[0] != DenyMark) return false;
            interrupted = msg.Length > 1 && msg[1] == 'x';
            int.TryParse(msg.Substring(interrupted ? 2 : 1), out slot);
            return true;
        }

        /// The skills page is a single row (SkillLoadout); only consumables and equipment have pages of their own.
        public void SetPage(int p) { Page = Mathf.Clamp(p, 0, 2); }

        /// Row slot i (0-8; PlayerController.UniversalInput routes the inputs), or 1-0 on the current page.
        public void PressSlot(int i)
        {
            var bar = CampSkillBar;
            if (bar != null)
            {
                if (i >= 0 && i < PracticeSkillBook.Slots)
                {
                    var card=bar.At(i);
                    if (bar.Limited && card?.skill==null) Deny(i);
                    else UseResolvedSkill(card?.skill, i);
                }
                return;
            }
            switch (Page)
            {
                case PageSkills: UseSkill(i); break;
                case PageConsumables: if (!UseReagent(i)) Deny(i); break;
                default:
                    var t = RunState.For(this)?.Treasures;
                    SelectedEquipment = t != null && i < t.Count ? i : -1;
                    if (SelectedEquipment < 0) Deny(i);
                    break;
            }
        }

        LayeredClip activeCast;
        bool stowAfterCast;
        public Skill LastSkill { get; private set; }
        public System.Collections.Generic.IReadOnlyList<Skill> Skills => Kit?.Skills;
        PracticeSkillBook practiceBook;
        CharacterKit practiceBookKit;
        PracticeSkillBook campaignBook;
        CharacterKit campaignBookKit;
        internal PracticeSkillBook CampSkillBar
        {
            get
            {
                var full=PracticeBook;
                if (full!=null) return full;
                if (!Level || Level.Player!=this || !Level.SoloCampaign || Kit==null) return null;
                if(campaignBookKit!=Kit)
                {
                    campaignBookKit=Kit;
                    campaignBook=new PracticeSkillBook(Def.id,Kit,true);
                }
                campaignBook.RefreshCamp();
                return campaignBook;
            }
        }
        internal RunSkillGrowth RunGrowth { get; private set; }
        internal bool UsesRunSkills => RunGrowth != null;

        internal void BindRunSkills(RunSkillGrowth growth)
        {
            if (growth == null || growth.heroId != Def?.id) return;
            RunGrowth = growth;
            growth.bag = LearnBag;
            Kit?.RefreshRunSkills();
            ApplyGrowthBonuses();
        }

        internal int RunSkillLevel(string guideId)
        {
            if (RunGrowth == null) return 1;
            int level = !string.IsNullOrEmpty(guideId) && PracticeSkillBook.TryFind(Def.id, guideId, out int route, out int stage) ?
                RunGrowth.Level(route, stage) : 0;
            return DeveloperSkillAccess.DevCast ? Mathf.Max(1, level) : level;   // the dev panel's cast: learned or not
        }

        internal bool DeveloperSkills => DeveloperSkillAccess.Enabled &&
            (LanSession.Active ? LanSession.IsHost && LanSeat >= 0 : Companion == null);
        internal bool AllGuideSkills => DeveloperSkills || (!LanSession.Active && LanMenu.CampPractice != null && Companion == null);
        internal PracticeSkillBook PracticeBook
        {
            get
            {
                if (Kit == null || !AllGuideSkills) return null;
                if (practiceBookKit != Kit)
                {
                    practiceBookKit = Kit;
                    practiceBook = new PracticeSkillBook(Def.id, Kit);
                }
                return practiceBook;
            }
        }

        /// Skill i of the current character (skills page, keys 1-0). Free, or cancelling a shot's recovery.
        public bool UseSkill(int i)
        {
            var list = Kit?.Skills;
            if (list == null || i < 0 || i >= list.Count) { Deny(i); return false; }
            return UseResolvedSkill(list[i], i);
        }

        public static readonly Color CastBarColor = new Color32(135, 219, 239, 245);

        void CastTick(float dt)
        {
            timer += dt;
            var clip = activeCast;
            showWeapon = clip.HasWeapon;
            int release = clip.castReleaseFrame;
            float r = timer;
            int pose = release > 0
                ? Mathf.Min(clip.FrameCount - 1, release + (int)((clip.FrameCount - release) * r / .3f))
                : r < .12f ? 1 : 2;
            Frame(clip, pose);
            if (r >= 0.3f && State == PlayerState.Cast) State = PlayerState.Free;
        }

        internal float MeterHeight => Skin != null ? 2.9f : Def.id == "giraffe" ? YamiBar + (Kit is YamiKit { Practice: var card } && card ? card.BarLift : 0f) : 1.95f + (Kit is WizardKit { Practice: var spirit } && spirit ? spirit.BarLift : 0f);
        /// Where the bar over the head stands: over the feet, lifted as the hero is (a jump, the 老爷车's cockpit).
        internal Vector3 MeterAnchor => body.GroundPoint + Vector3.up * (body.height + body.seatLift + MeterHeight);

        void OnDisable()
        {
            gesture = null;
            CancelSkillWindup();
            RhinoRapidBuff.Withdraw(this);
            FireSupply.Withdraw(this);
            ComboStance.Withdraw(this);
            CancelRangedInput();
            DamageNumbers.HideActionMeter(MeterSeat);
        }

        // ------------------------------------------------------------------ shield (Buck's 护盾, Zebra's 魔法护盾)
        public float ShieldHp { get; private set; }
        float shieldUntil;
        internal object ShieldSource { get; private set; }
        Color shieldColor = Color.white;
        SpriteRenderer shieldRing;   // the painted hexagon bubble only: no code-drawn fill inside it (主创 12-17)

        public void GiveShield(float hp, float seconds, Color color, object source = null)
        {
            ShieldSource = source;
            ShieldHp = hp; shieldUntil = Time.time + seconds; shieldColor = color;
            FxClip.Play("buff-burst", Center, body.SortingOrder + 9, width: 2.4f, tint: color, seconds: .45f, fade: .1f, share: true);
        }

        internal void RemoveShield(object source)
        {
            if (!ReferenceEquals(ShieldSource, source)) return;
            ShieldSource = null;
            ShieldHp = 0;
            shieldUntil = 0;
        }

        /// Returns the damage left after the shield.
        int Absorb(int damage)
        {
            if (ShieldHp <= 0 || Time.time >= shieldUntil) { ShieldHp = 0; return damage; }
            float taken = Mathf.Min(ShieldHp, damage);
            ShieldHp -= taken;
            var dome = body.FeetPoint + Vector3.up * body.height;   // the shield clips stand on the floor like the bubble
            FxClip.Play("shield-hit", dome, body.SortingOrder + 9, width: 1.9f, tint: shieldColor, seconds: .35f, share: true);
            if (ShieldHp <= 0)
            {
                FxClip.Play("shield-break", dome, body.SortingOrder + 10, width: 2f, tint: shieldColor, share: true);
                GameAudio.Action(GameAudio.Cue.ShieldBreak, body.x);
            }
            else GameAudio.Action(GameAudio.Cue.ShieldAbsorb, body.x);
            return damage - Mathf.RoundToInt(taken);
        }

        float shieldRingBase = 1.95f / 0.32f, auraBase = 1.7f / 0.32f;
        bool auraArt, auraLoop;

        void ShieldFx()
        {
            bool on = ShieldHp > 0 && Time.time < shieldUntil && State != PlayerState.Dead;
            if (!on) { if (shieldRing) shieldRing.enabled = false; if (Time.time >= shieldUntil) ShieldHp = 0; return; }
            if (!shieldRing)
            {
                shieldRing = WorldUtil.Rect(transform.parent, "ShieldRing", Vector3.zero, new Vector2(1.95f, 1.95f), Color.white, 0, SpriteFactory.Kind.Ring);
                LanVisual.Track(shieldRing);
                var art = GameSprites.Get("prop-shield");
                if (FxClip.Loop(shieldRing, "prop-shield-loop")) shieldRingBase = 1.95f / FxClip.Size("prop-shield-loop").x;   // animated hexagon bubble
                else if (art) { shieldRing.sprite = art; shieldRingBase = 1.95f / art.bounds.size.x; }   // drawn hexagon bubble
            }
            shieldRing.enabled = true;
            float t = Time.unscaledTime;
            var pos = body.FeetPoint + Vector3.up * (body.height + 0.85f);
            float left = shieldUntil - Time.time;
            float a = left < 1.2f && Mathf.Repeat(t * 8f, 1f) < 0.5f ? 0.4f : 1f;   // blinks before it runs out
            shieldRing.transform.position = pos;
            shieldRing.transform.localScale = Vector3.one * shieldRingBase * (1f + 0.03f * Mathf.Sin(t * 6f));
            shieldRing.color = new Color(shieldColor.r, shieldColor.g, shieldColor.b, 0.75f * a);
            shieldRing.sortingOrder = body.SortingOrder + 4;
        }

        // ------------------------------------------------------------------ leap (Buck's 跳跃砸)
        /// Raised once each time the character lands from any jump / hop / leap.
        public event System.Action Landed;

        /// A jump carrying forward speed (skills). Same air rules as a jump.
        public bool Leap(float forwardSpeed, float upSpeed)
        {
            if (State != PlayerState.Free) return false;
            ResetAirMelee(false);
            State = PlayerState.Air; vz = upSpeed; hover = 0; AirShotsThisJump = MaxAirShots; timer = 0;   // no air shots during a leap
            airVx = facing * forwardSpeed;
            airFireQueued = false; reloadOnLand = false;
            return true;
        }

        // ------------------------------------------------------------------ getting hit
        /// Can a melee swing from (x, depth) facing `dir` reach the player?
        public bool CanBeHitBy(float x, float depth, float dir, float reach, float depthRange)
        {
            float ahead = (body.x - x) * dir;
            return ahead > -0.2f && ahead < reach && Mathf.Abs(body.depth - depth) <= depthRange && body.height < 0.7f;
        }

        /// Returns true when damage was dealt (false while invulnerable).
        public bool TakeHit(int damage, float fromX, bool heavy, ICombatant attacker = null)
        {
            if (Invulnerable || Dev.God || QuickCheats.Locked(this) || attacker?.Team == Team.Player || (LanSeat >= 0 && !gameObject.activeInHierarchy)) return false;
            if (CatchBlow(ref damage, fromX, attacker, out bool braced)) return false;   // 精准接招: no damage, the counter goes off next frame
            damage = GearIncoming(damage, false);   // the worn pieces first (石像护腕, 白大褂), then a shield
            damage = Absorb(damage);
            if (damage <= 0) return true;   // the shield took all of it: no stagger
            rollMeleeQueued = false;
            var suit = Suit;
            if (!suit || !suit.ArmorTakes(damage)) Hp = Mathf.Max(0, Hp - damage);
            HitsTaken++;
            float dir = body.x >= fromX ? 1f : -1f;
            GameFeel.Shake(0.14f, 0.14f);
            CombatEvents.RaiseHurt(this, attacker, damage);
            if (suit && suit.ArmorSpent) { suit.BreakArmor(); return true; }   // the blow that breaks it does not throw him too
            if (Hp <= 0 && GearRise()) return true;   // 赎罪券 (PlayerController.GearFx.cs)
            if (Hp <= 0)
            {
                shellProgress = -1f;
                Haptics.For(this, Buzz.Down);
                State = PlayerState.Dead; body.height = 0; Armed = false; seqIndex = -1; hover = 0;
                anim.Play(c.death, false, false, true);
                GameFeel.Blur(0.3f);
                return true;
            }
            if (Stats.Has(ActorFlag.SuperArmor) || braced) return true;   // 霸体, or 硬扛 in 接招: takes the damage, keeps acting
            if (RhinoMachines.Braced(this)) { invuln = 1f; return true; }   // 酸液飞弹车: the second after a blow as on foot
            CancelRangedInput();
            hitsSinceDown++;
            smashRecovery = 0f;
            groundReleaseClip = airReleaseClip = null;
            seqIndex = -1; hover = 0;
            if (heavy || hitsSinceDown >= 3 || body.height > 0.05f)
            {   // third hit in a row (or any heavy / mid-air hit) knocks down
                State = PlayerState.Down; phase = 0; vz = 5.2f; vx = dir * 3.2f; hitsSinceDown = 0; Knockdowns++; Armed = false;
                GameFeel.Blur(0.12f);   // knocked down: one of the few moments that blur the edges
            }
            else
            {
                State = PlayerState.Hurt; timer = 0.28f; vx = dir * 2.5f;
                invuln = 1.0f;   // hurt: 1 s of blinking invulnerability
            }
            return true;
        }

        /// Thrown high instead of just off its feet, by the blow that has just knocked it down (王子 起身上挑).
        internal void TossUp(float up) { if (State == PlayerState.Down && phase == 0) vz = Mathf.Max(vz, up); }
        /// And as far (讲解员机甲's throw).
        internal void Fling(float speed) { if (State == PlayerState.Down && phase == 0) vx = speed; }

        /// Eight frames: three thrown through the air, two on its back, three rolling over to lie as the first frame of getup does.
        bool FallsWhole => c.knockdown && c.knockdown.FrameCount == 8 && c.getup && c.getup.FrameCount > 1;

        void DownTick(float dt)
        {
            switch (phase)
            {
                case 0:   // thrown back in an arc
                    vz -= Gravity * dt; body.height += vz * dt;
                    body.x = Mathf.Clamp(body.x + vx * dt, minX, maxX);
                    Frame(c.knockdown, FallsWhole ? vz > 2f ? 0 : vz > -1.6f ? 1 : 2 : 0);
                    if (body.height <= 0) { body.height = 0; phase = 1; timer = 0.55f; GameFeel.Shake(0.08f, 0.1f); }
                    break;
                case 1:
                    Frame(c.knockdown, FallsWhole ? timer > .48f ? 3 : timer > .2f ? 4 : timer > .13f ? 5 : timer > .06f ? 6 : 7 : 1);
                    if ((timer -= dt) <= 0) { phase = 2; timer = 0.4f; }
                    break;
                default:
                    if (FallsWhole) Frame(c.getup, 1 + (int)((1f - Mathf.Clamp01(timer / .4f)) * (c.getup.FrameCount - 1)));
                    int pose = c.knockdown && c.knockdown.FrameCount > 4
                        ? 2 + (int)((1f - Mathf.Clamp01(timer / .4f)) * (c.knockdown.FrameCount - 2))
                        : timer > 0.2f ? 2 : 3;
                    if (!FallsWhole) Frame(c.knockdown, pose);
                    if ((timer -= dt) <= 0) { State = PlayerState.Free; invuln = 0.3f; }   // 0.3 s more after getting up
                    break;
            }
        }

        // ------------------------------------------------------------------ helpers
        void Frame(LayeredClip clip, int f) { if (clip) anim.Hold(clip, f); }

        float WeaponKick(float recoil)
        {
            if (State != PlayerState.Air || !backHopping || hover <= 0 || !view.weapon || !view.clip || !view.clip.near.present) return recoil;
            var hold = view.holds ? view.holds.Find(view.clip.id, view.weapon.id) : null;
            return recoil - view.clip.near.angle[view.frame] - (hold?.angle ?? 0f);
        }

        void ShowNow(float k)
        {
            var s = transform.localScale; s.x = Mathf.Abs(s.x) * facing; transform.localScale = s;
            body.Sync();
            view.showWeapon = true; view.weaponPop = 1f; view.kickNear = view.kickFar = WeaponKick(k);
            view.Apply();
        }

        void Refresh()
        {
            var s = transform.localScale; s.x = Mathf.Abs(s.x) * facing; transform.localScale = s;
            body.Sync();
            view.sortingOrder = CagedPupilRoom.OrderOf(body);
            view.showWeapon = showWeapon || State == PlayerState.Attack;
            view.weaponPop = pop;
            view.kickNear = view.kickFar = WeaponKick(kick);
            float charged = RangedChargeProgress;
            view.SetCharge(ChargeShown, ChargeLook);
            if (charged >= 1f && chargedBefore is >= 0f and < 1f) Haptics.For(this, Buzz.Full);
            chargedBefore = charged;
            view.flash = 0f;   // the hero never turns white, not for a hit nor as a signal (主创 12-20, 12-22): sound and pose tell
            float a = 1f;
            if (State == PlayerState.Dodge && timer < DodgeInvuln) a = 0.6f;
            else if (invuln > 0 && State != PlayerState.Dead && !(Suit is { } steady && steady && steady.SteadyPicture)) a = Mathf.Repeat(Time.unscaledTime * 12f, 1f) < 0.5f ? 0.45f : 1f;
            a *= DoorFade;   // into or out of the dark of a side door (DoorWalk)
            var aura = Forms.Current != null ? Forms.Current.aura : Color.white;
            bool hasAura = aura != Color.white && State != PlayerState.Dead;
            view.tint = hasAura ? new Color(Mathf.Lerp(1f, aura.r, 0.28f), Mathf.Lerp(1f, aura.g, 0.28f), Mathf.Lerp(1f, aura.b, 0.28f), a) : new Color(1, 1, 1, a);
            if (Kit is BuckKit buck && buck.Combat && IsAlive && buck.Combat.Pose(out var pose, out int frame))
            {
                view.clip = pose;
                view.frame = frame;
                view.showWeapon = false;
            }
            view.Apply();
            Aura(hasAura, aura);
            ShieldFx();
            if (Def != null)
            {
                DamageNumbers.ActionMeter(MeterSeat, MeterAnchor, Meter, Def.id);
            }
        }

        /// Form aura (placeholder FX): a pulsing ring around the body and a glow on the floor.
        void Aura(bool on, Color c)
        {
            if (!on) { if (auraRing) auraRing.enabled = auraGlow.enabled = false; return; }
            if (!auraRing)
            {
                auraRing = WorldUtil.Rect(transform.parent, "AuraRing", Vector3.zero, new Vector2(1.6f, 1.6f), c, 0, SpriteFactory.Kind.Ring);
                auraGlow = WorldUtil.Rect(transform.parent, "AuraGlow", Vector3.zero, new Vector2(1.6f, 0.45f), c, 0, SpriteFactory.Kind.Circle);
                var art = GameSprites.Get("prop-aura");
                LanVisual.Track(auraRing); LanVisual.Track(auraGlow);
                if (FxClip.Loop(auraRing, "prop-aura-loop")) { auraBase = 1.9f / FxClip.Size("prop-aura-loop").x; auraArt = auraLoop = true; }   // animated aura standing on the floor
                else if (art) { auraRing.sprite = art; auraBase = 1.9f / art.bounds.size.x; auraArt = true; }   // drawn flame ring at the feet
            }
            auraRing.enabled = auraGlow.enabled = true;
            float t = Time.unscaledTime;
            var g = body.FeetPoint;
            auraRing.transform.position = auraLoop ? g : auraArt ? g + Vector3.up * (auraRing.sprite.bounds.size.y * auraBase * 0.35f) : g + Vector3.up * (body.height + 0.85f);
            auraRing.transform.localScale = new Vector3(1f, auraArt ? 1f + 0.08f * Mathf.Sin(t * 12f) : 1f + 0.06f * Mathf.Sin(t * 9f), 1f) * auraBase;
            auraRing.color = new Color(c.r, c.g, c.b, 0.55f + 0.2f * Mathf.Sin(t * 9f));
            auraRing.sortingOrder = body.SortingOrder - 1;
            auraGlow.transform.position = g;
            auraGlow.color = new Color(c.r, c.g, c.b, 0.35f);
            auraGlow.sortingOrder = body.SortingOrder - 2;
        }

        internal static readonly Key[] SlotKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0 };

        /// The number key that casts row slot `slot` (index into SlotKeys), or -1. On the skill row keys 1-8 are the quick
        /// slots 7-14; the legacy test room's pages use 1-0 for slots 1-10.
        internal int SlotKeyIndex(int slot)
        {
            int key = CampSkillBar != null ? slot - SkillLoadout.Cores : slot;
            int keys = CampSkillBar != null ? NumberKeys : SlotKeys.Length;
            return key >= 0 && key < keys ? key : -1;
        }

        bool SlotKeyHeld(int slot)
        {
            int key = SlotKeyIndex(slot);
            if (key < 0) return false;
            return CampSkillBar != null ? KeyBinds.Held(GameKey.Skill1 + key) : Keyboard.current?[SlotKeys[key]].isPressed == true;
        }

        /// J ranged, K melee, L back-hop (direction + L = dodge), Space jump. On the skill row keys 1-8 cast the quick slots
        /// 7-14 (第 5 阶段) and the six cores answer to universal inputs (PlayerController.UniversalInput); without it
        /// U / I / O pages with 1-0.
        void ReadInput(out Vector2 move, out bool jump, out bool hop, out int slot, out int page)
        {
            move = autoMove; jump = hop = false; slot = page = -1;
            bool row = CampSkillBar != null;
            var kb = keyboardEnabled ? Keyboard.current : null;
            if (kb == null && keyboardEnabled && TouchPad.Live)
            {   // a phone has no keyboard
                move += KeyBinds.Walk();
                hop |= TouchPad.Down(GameKey.Hop);
                jump |= TouchPad.Down(GameKey.Jump);
                if (row && KeyBinds.SkillDown() is var tapped && tapped >= 0) slot = SkillLoadout.Cores + tapped;
            }
            if (kb != null)
            {
                move += KeyBinds.Walk();
                hop |= KeyBinds.Down(GameKey.Hop, pad: false);
                jump |= KeyBinds.Down(GameKey.Jump, pad: false);
                if (!row && kb.uKey.wasPressedThisFrame) page = PageSkills;
                if (!row && kb.iKey.wasPressedThisFrame) page = PageConsumables;
                if (!row && kb.oKey.wasPressedThisFrame) page = PageEquipment;
                // on the skill row keys 1-8 cast the quick slots (第 5 阶段, 策划稿第八十九段; 搓招 still cast them too);
                // the legacy test room keeps its pages and 1-0
                if (row) { if (KeyBinds.SkillDown() is var hit && hit >= 0) slot = SkillLoadout.Cores + hit; }
                else for (int i = 0; i < SlotKeys.Length; i++) if (kb[SlotKeys[i]].wasPressedThisFrame) slot = i;
            }
            var gp = keyboardEnabled ? Gamepad.current : null;
            int stickSlot = row ? padStick.Read(gp) : -1;
            if (stickSlot >= 0) slot = stickSlot;
            if (gp != null)
            {
                if (!padStick.Aiming) move += gp.leftStick.ReadValue();   // the stick held in aims a quick slot: stand still
                hop |= KeyBinds.Down(GameKey.Hop, kb: false);
                jump |= KeyBinds.Down(GameKey.Jump, kb: false);
                if (!row && gp.leftShoulder.wasPressedThisFrame) page = (Page + 1) % 3;   // on the row LB turns J and K into chords
                if (!row)
                {
                    if (gp.dpad.right.wasPressedThisFrame) padSlot = (padSlot + 1) % 10;
                    if (gp.dpad.left.wasPressedThisFrame) padSlot = (padSlot + 9) % 10;
                    if (gp.rightShoulder.wasPressedThisFrame) slot = padSlot;
                }
            }
            move = Vector2.ClampMagnitude(move, 1f);
        }

        /// Gamepad: the slot the D-pad points at (RB uses it, the legacy test room).
        public int padSlot;
        readonly PadStickCast padStick = new PadStickCast();
        /// The quick slot (0-7) the held-in left stick points at, or -1 (the HUD lights it).
        internal int PadPointing => padStick.Pointing;
        internal bool PadAiming => padStick.Aiming;

        /// Test helper.
        public void SetAmmo(int n)
        {
            if (Def.Unlimited) return;
            if (ShellLoading)
            {
                shellProgress = -1f;
                if (Reloading) FinishReload();
            }
            ammo[CharIndex] = Mathf.Clamp(n, 0, Def.ammo);
        }

        internal void ExchangeBuckMagazine(int shells)
        {
            if (Reloading) FinishReload();
            SetAmmo(shells);
        }

        /// Test helper.
        public void Teleport(float x, float depth, float face)
        {
            body.x = x; body.depth = depth; body.height = 0; facing = face; skid = 0f; stride.frame = -1;
            if (State != PlayerState.Dead) State = PlayerState.Free;
            Refresh();
        }

        public void Face(float dir) { if (State == PlayerState.Free && dir != 0) { facing = Mathf.Sign(dir); Refresh(); } }

        public void Heal() { if (IsAlive) Hp = maxHp; }
        /// Up to `share` of max HP; more stays as it is.
        internal void HealUpTo(float share) { if (IsAlive) Hp = Mathf.Max(Hp, Mathf.Min(maxHp, Mathf.CeilToInt(maxHp * share))); }
        /// The HP the hero brought from the last maze room (co-op: LanProgress.Bind); never above this room's maximum.
        public void CarryHealth(int hp) { if (IsAlive) Hp = Mathf.Clamp(hp, 1, maxHp); }

        // 倒地蠕动 (主创 第六十四段): a hero down and waiting for help can still drag itself along in small twitching
        // pushes, to somewhere safe. Two pushes a second, about a third of a unit each; no crawl animation yet (the
        // four heroes' loops are still to be drawn), so it lies in its fall pose and only twitches as it goes.
        public const float CrawlPeak = 1.05f, CrawlPushes = 2f;
        float crawlPhase;
        void Crawl(float dt, Vector2 move)
        {
            if (soloWaiting || body.height > .01f || move.sqrMagnitude < .04f) { StopCrawl(); return; }
            crawlPhase += dt * CrawlPushes;
            float push = Mathf.Max(0f, Mathf.Sin(crawlPhase * Mathf.PI * 2f));
            var dir = move.normalized;
            body.x = Mathf.Clamp(body.x + dir.x * CrawlPeak * push * dt, minX, maxX);
            body.depth = Mathf.Clamp(body.depth + dir.y * CrawlPeak * .6f * push * dt, DepthBody.MinDepth, DepthBody.MaxDepth);
            if (Mathf.Abs(dir.x) > .2f && Mathf.Sign(dir.x) != facing) { facing = Mathf.Sign(dir.x); Refresh(); }
            body.height = 0f;
            transform.localRotation = Quaternion.Euler(0, 0, push * 4f * Mathf.Sin(crawlPhase * 13f));   // the twitch
        }
        void StopCrawl()
        {
            if (crawlPhase == 0f) return;
            crawlPhase = 0f;
            transform.localRotation = Quaternion.identity;
        }
    }
}
