using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// What stands to be struck and counts blows instead of health (Enemy.InitCage).
    internal interface IBlowTarget
    {
        /// A blow of `owner` reached it. True: it counted.
        bool Struck(ICombatant owner, in HitInfo info);
        bool LetsPast { get; }
    }

    /// Transform: a boss with a first look turning into its own (BossDef.firstLook), untouchable until its clip ends.
    public enum EnemyState { Chase, Windup, Strike, Recover, Stun, Air, Down, GetUp, Dead, Transform }

    /// Melee grunt on the depth floor. The look comes from a clip prefix ("shieldmech", "prince"): idle, move, attack, hurt,
    /// knockdown, death. AI: approach on a flank, close to striking distance, wind up, lunge.
    /// A boss (isBoss) is the same body scaled up with its own brain: it is never flinched by single hits (a poise meter
    /// breaks instead and drops it, swaying in its own "weak" clip) and uses its own move list from BossCatalog
    /// (BossMoves.cs): telegraphed charges, slams, leaps, barrages of warned circles, burning lanes, beams, spins,
    /// shockwaves, calling minions. Below half health it is enraged: faster, more of everything, extra moves. A boss with a
    /// first look (BossDef.firstLook, the 讲解员机甲's smile) wears it until then and transforms at that line.
    /// Reactions (ANIMATIONS.md module D): stun + knock-back, launch, juggle with a limit, knock-down, get-up, death.
    [DefaultExecutionOrder(20)] // read this frame's player movement and evasion before resolving contact
    [RequireComponent(typeof(LayeredCharacterView), typeof(DepthBody))]
    public partial class Enemy : MonoBehaviour, ICombatant
    {
        public static readonly List<Enemy> All = new List<Enemy>();
        // Manual attacks can also hit the camp's wooden dummies. AI and room progression use All.
        internal static readonly List<Enemy> AttackTargets = new List<Enemy>();
        internal CampTrainingDummy PracticeDummy { get; private set; }
        /// A thing that takes blows, not damage: 笼中小动物's cage (CagedPupilRoom), an air-drop crate (GearField). Whatever picks a
        /// target by itself (homing rounds, the nearest enemy of a skill) passes it by.
        internal IBlowTarget Blows { get; private set; }
        internal bool Cage => Blows != null;
        /// Nothing stops at it: shots fly on, a lunge does not end short of it.
        internal bool LetsPast => Blows != null && Blows.LetsPast;
        /// Stands to be hit and nothing else: a camp dummy or a cage.
        internal bool Fixture => PracticeDummy || Cage;
        public static bool AiPaused;
        public const int MaxJuggle = 5;
        /// Tuned defaults for newly spawned grunts (developer panel / Resources/tuning.json).
        public static int TunedHp = 225, TunedAttack = 12, TunedBounty = 10;   // TunedHp 150 before 主创 2026-12-08 (the heavy row)
        public static float TunedMoveSpeed = 1.9f;   // 1.6 before 主创 12-21 整局难度 D
        public float Facing => facing;

        public int maxHp = 150, hp;
        public int CombatLevel { get; internal set; } = 1;
        public float halfWidth = 0.45f, bodyHeight = 0.85f;
        public float moveSpeed = 1.9f, depthSpeed = 1.1f;
        public int attackDamage = 12;
        public int bounty = 10;              // 经费 paid to the player on a kill
        public float studyWorth;             // campaign only: how much of a 数据 / 样本 drop a kill is worth
        public float minX = -9f, maxX = 37.8f;
        public PlayerController target;
        LevelDirector level;
        public string clipPrefix = "shieldmech", displayName = "持盾机甲";
        /// Drawn size. Grunts and elites get MobScale / EliteScale when spawned; a boss sizes itself from its own art
        /// (BossScale). Hit boxes, melee reach and the attacks centred on the body grow with it.
        public float visualScale = 1f;
        public static float MobScale = 1.5f, EliteScale = 1.6f;
        /// What keeps a crowd dangerous (主创 2026-12-08; tuning keys enemy.windupArmor, elite.poise, enemy.attackSlots, 0 turns
        /// each off): a light hit in the last WindupArmor seconds of a grunt's wind-up hurts it without stopping the swing; an
        /// elite has a poise meter of ElitePoise times its health and is not flinched until it breaks (it then lies on the
        /// floor for EliteDownSeconds); at most AttackSlots grunts and elites wind up or strike at one hero at a time.
        public static float WindupArmor = 0.2f, ElitePoise = 0.25f;
        /// 主创 12-21 整局难度 D: a grunt's or elite's ordinary swing winds up this long (its red warning as long; 0.42 before),
        /// and waits AttackGapMin–AttackGapMax seconds after recovering before the next (1.2–2.0 before).
        public static float MeleeWindup = .34f, AttackGapMin = .9f, AttackGapMax = 1.6f;
        public static int AttackSlots = 3;
        /// The playthrough it was spawned in (LevelDirector.SpawnCampaignEnemy, before Init). From ExtraMovesFrom on (tuning
        /// key enemy.extraMovesFrom; 0: never) the first two chapters' grunts each have a move of their own: 外骨骼跳跃者
        /// pounces (Enemy.Pounce.cs), 拖索机 hooks (Enemy.Hook.cs), 显色巡检球 spits (Enemy.Spit.cs).
        public int playthrough = 1;
        public static int ExtraMovesFrom = 1;   // 2 before 主创 12-21 整局难度 D: the first playthrough has them too
        bool ExtraMoves => ExtraMovesFrom > 0 && playthrough >= ExtraMovesFrom;
        internal const float EliteDownSeconds = 1.2f, GetUpSeconds = 0.36f;
        // bosses: about this tall on screen (王子 ≈ 1.74×), never wider than BossMaxWidth, and within 1.3–1.9×
        const float BossTargetHeight = 6.2f, BossMaxWidth = 7f, BossMinScale = 1.3f, BossMaxScale = 1.9f;
        static readonly Dictionary<string, float> bossScales = new Dictionary<string, float>();

        /// The scale that brings a boss's first idle frame (its visible, tight-mesh outline) to the target size.
        internal static float BossScale(LayeredClip idle)
        {
            var sprite = idle && idle.body.Length > 0 ? idle.body[0] : null;
            if (!sprite) return 1f;
            if (bossScales.TryGetValue(idle.id, out float cached)) return cached;
            var v = sprite.vertices;
            float y0 = float.MaxValue, y1 = float.MinValue, x0 = float.MaxValue, x1 = float.MinValue;
            foreach (var p in v) { y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y); x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); }
            float h = y1 - y0, w = x1 - x0;
            float k = h <= 0.1f ? 1f : Mathf.Clamp(Mathf.Min(BossTargetHeight / h, w > 0.1f ? BossMaxWidth / w : 99f), BossMinScale, BossMaxScale);
            return bossScales[idle.id] = k;
        }

        /// Boss moves centred on the body (bite, slam, spin, shockwave, a leap's landing) reach as far as the body is big;
        /// aimed areas (barrage, lanes, beam) and the charge lane keep their size.
        bool BodyMove(BossMoveKind kind) => kind == BossMoveKind.Bite || kind == BossMoveKind.Slam || kind == BossMoveKind.Spin ||
                                            kind == BossMoveKind.Shockwave || kind == BossMoveKind.Leap;
        /// How much further the near face is from the centre than at sprite size. Distances measured to the centre
        /// (a boss's stand-off, a hero's melee reach) allow for it, so a bigger body is fought from its edge.
        public float Girth => visualScale > 0f ? halfWidth * (1f - 1f / visualScale) : 0f;
        float Radius(BossMove m) => BodyMove(m.kind) ? m.radius * visualScale : m.radius;
        [Header("Boss")]
        public bool isBoss;
        /// A campaign elite (LevelDirector.SpawnCampaignEnemy). Set before Init: with ElitePoise above 0 it gets a poise meter.
        public bool isElite;
        bool poised;
        public int poiseMax = 160;
        /// The co-op party this enemy's meters were made for (CoopScaling; 0: the one-player game's), and by which tier.
        internal int coopParty;
        internal EnemyTier coopTier;

        /// The meters for a smaller party, as full as they are. What lives stays alive.
        internal void FitParty(int players)
        {
            float health = CoopScaling.Health(coopTier, players) / CoopScaling.Health(coopTier, coopParty);
            float poise = isBoss ? CoopScaling.BossPoise(players) / CoopScaling.BossPoise(coopParty) : health;
            int oldHp = maxHp, oldPoise = poiseMax;
            maxHp = Mathf.Max(1, Mathf.RoundToInt(maxHp * health));
            if (hp > 0) hp = Mathf.Clamp(Mathf.RoundToInt(hp / (float)Mathf.Max(1, oldHp) * maxHp), 1, maxHp);
            poiseMax = Mathf.Max(1, Mathf.RoundToInt(poiseMax * poise));
            if (Poise > 0) Poise = Mathf.Clamp(Mathf.RoundToInt(Poise / (float)Mathf.Max(1, oldPoise) * poiseMax), 1, poiseMax);
            coopParty = players;
        }
        public int Poise { get; private set; }
        /// Width of the ground shadow (co-op guests draw the same one under the replica).
        public float ShadowWidth { get; private set; }
        public int PoiseBreaks { get; private set; }
        public int BossMoves { get; private set; }
        public string LastBossMove { get; private set; } = "";
        /// Share of its health at or below which a boss is enraged (campaign bosses: CycleBalance.EnrageAt).
        public float enrageAt = .5f;
        public bool Enraged => isBoss && hp <= maxHp * enrageAt;
        public bool Telegraphing => (tele && tele.enabled) || HasPendingHazard;
        bool HasPendingHazard { get { foreach (var h in Hazard.All) if (h && h.Owner == this && h.Pending) return true; return false; } }
        /// Boss only: its move list (null = looked up from the clip prefix in BossCatalog).
        public BossDef bossDef;
        /// The move being wound up or carried out right now ("" otherwise), for the HUD.
        public string CurrentMoveName => isBoss && bossMove != null && (State == EnemyState.Windup || State == EnemyState.Strike) ? bossMove.name : "";
        internal SpriteRenderer Telegraph => tele;
        public static Enemy Boss { get { foreach (var e in All) if (e.isBoss && (e.Alive || e.Vanished)) return e; return null; } }

        [Header("Stats (read-only)")]
        public int hitsTaken, juggle, attacksLanded;

        public EnemyState State { get; private set; }
        /// In the fight and in reach: alive and not blinked out (Enemy.Blink.cs). Whatever picks a target or lands a blow asks this.
        public bool Alive => State != EnemyState.Dead && !Vanished;
        /// Still in the fight, though maybe blinked out for a moment: whatever counts the room's enemies asks this.
        public bool Living => State != EnemyState.Dead;
        bool ICombatant.Alive => Living;   // statuses keep (and are not cleared) through a blink; it takes no damage then (ApplyDamage)
        public bool Airborne => State == EnemyState.Air;
        public float X => body.x;
        public float Depth => body.depth;
        public float Height => body.height;
        public DepthBody Body => body;
        public Vector3 Center => body.GroundPoint + Vector3.up * (body.height + bodyHeight * 0.5f);

        // ---------------------------------------------------------------- shared systems (SYSTEMS.md)
        public StatBlock Stats { get; } = new StatBlock();
        public StatusHost Status { get; private set; }
        public Team Team => Team.Enemy;
        public string Name => displayName;
        public bool Frozen => Stats.Has(ActorFlag.Frozen);

        /// Where its head is drawn now, false when it has no picture of its own.
        internal bool Head(out Rect at) { at = default; return view && view.Head(out at); }
        /// What the last blow really took (a boss's guard may cut it down), for the guests' numbers; 0: nothing.
        internal int ShownDamage;

        public bool ApplyDamage(int damage, HitInfo info, ICombatant attacker)
        {
            ShownDamage = 0;
            if (!Alive || Held || Transforming || Cage || Aloft) return false;
            if (shut) { if (!info.tick) Knock(info.point); return false; }   // 虫之蛹 in its shell (Enemy.BugPupa.cs)
            info.damage = damage;
            if (PracticeDummy)
            {
                hitsTaken++;
                ShownDamage = damage;
                PracticeDummy.Receive(info);
                return true;
            }
            BrainHurtBy(attacker, damage);   // 仇恨: it is awake and remembers who (Enemy.Brain.cs)
            if (info.tick)
            {   // status tick / detonation: HP only
                int own = kit != null ? kit.Burn(damage) : damage; if (own < 0) return false;
                hp -= own; hitsTaken++;
                info.damage = own;
                DamageNumbers.Show(this, info, false);
                if (hp <= 0 && State != EnemyState.Air) Die();
                Refresh();
                return true;
            }
            TakeHit(info);
            return true;
        }

        public void Heal(int amount) { if (Alive) hp = Mathf.Min(maxHp, hp + Mathf.Max(0, amount)); }

        LayeredCharacterView view;
        DepthBody body;
        ClipPlayer anim;
        LayeredClip idle, move, attack, hurt, knockdown, death, weak, yieldClip, moveClip;
        LayeredClip enragedIdle;   // a boss's second-phase idle ("<boss>-enraged-idle"; the concierge's smile turns to fangs): it becomes idle once the boss enrages
        LayeredClip turnClip;      // "<boss>-transform": a boss with a first look plays it at the enrage line (BeginTransform)
        string look;
        /// The prefix its clips come from now: a boss's first look (BossDef.firstLook) until it has transformed, else clipPrefix.
        public string Look => look ?? clipPrefix;
        /// Turning from its first look into its own: it takes no damage and does nothing else until the transform clip ends.
        public bool Transforming => State == EnemyState.Transform;
        bool TransformPending => turnClip && look != clipPrefix;
        // "<boss>-angry-idle" / "-angry-move": its own look with an angry face (讲解员机甲, scripts/concierge_faces.py). A hit
        // swaps them in for idle and move for a moment (Anger); bosses without them keep their face.
        LayeredClip angryIdle, angryMove, plainIdle, plainMove;
        float angryLeft;
        const float AngrySeconds = 1f;
        /// Its first idle frame (Relie's passive follower is drawn from it, WizardPractice.AddFollower).
        internal Sprite IdleFrame => idle && idle.body.Length > 0 ? idle.body[0] : null;
        bool yielded;   // a boss that gave up: it stays on the floor in its last "-yield" frame until the room ends
        GameAssets assetsRef;
        BossMove bossMove;
        float[] moveCd = System.Array.Empty<float>();
        int repeatsLeft;
        bool enrageAnnounced, poofed;
        FxParticle aura;   // an elite's element aura, standing at its feet until it dies
        float windupTotal, strikeTotal, dustClock, spinTick;
        float leapFromX, leapToX, leapFromD, leapToD;
        SpriteRenderer tele, contactTele;
        AttackFootprint markedArea;
        Color warningColor;
        float travelEnd, travelSpeed, reach, reachDepth, attackTail;
        SpriteFactory.Kind reachMark = SpriteFactory.Kind.ThreatArrow;   // the floor art of the forward warning (WarnForward)
        const float LeapFlight = .5f, ChargeSeconds = .8f, LaneBurn = .3f;
        float timer, vx, vz, noticeFlash, attackCd, facing = -1f, spin, fade = 1f;
        float recoverTotal, downTotal, landDown = .6f, stunClock;
        int stunPeak;
        readonly HashSet<PlayerController> hitHeroes = new HashSet<PlayerController>();
        readonly HashSet<Summon> hitSummons = new HashSet<Summon>();

        void OnEnable() { AttackTargets.Add(this); if (!Fixture) All.Add(this); }
        void OnDisable() { CancelAttack(); EndPrince(); EndPupa(); EndBug(); kit?.Close(); AttackTargets.Remove(this); All.Remove(this); }
        void OnDestroy() { if (tele) Destroy(tele.gameObject); if (contactTele) Destroy(contactTele.gameObject); }

        internal void InitTrainingTarget(CampTrainingDummy dummy, float x, float depth)
        {
            PracticeDummy = dummy;
            displayName = dummy.Label;
            hp = maxHp;
            bounty = 0;
            bodyHeight = CampTrainingDummy.WorldHeight;
            body = GetComponent<DepthBody>();
            body.x = x; body.depth = depth;
            body.shadow = WorldUtil.Shadow(transform, 0.84f);
            body.Sync();
            GetComponent<LayeredCharacterView>().enabled = false;
            Status = gameObject.AddComponent<StatusHost>();
            Status.Init(this);
        }

        internal void InitCage(IBlowTarget cage, float x, float depth, float halfWidth, float height, string label = "笼子")
        {
            Blows = cage;
            displayName = label;
            hp = maxHp;
            bounty = 0;
            this.halfWidth = halfWidth; bodyHeight = height;
            body = GetComponent<DepthBody>();
            body.x = x; body.depth = depth;
            body.Sync();
            GetComponent<LayeredCharacterView>().enabled = false;
            Status = gameObject.AddComponent<StatusHost>();
            Status.Init(this);
        }

        public void Init(GameAssets assets, PlayerController player, float x, float depth)
        {
            view = GetComponent<LayeredCharacterView>();
            body = GetComponent<DepthBody>();
            view.holds = assets.holds;
            view.SetMaterial(assets.flashMaterial);
            string k = clipPrefix + "-";
            Wear(assets, clipPrefix);
            assetsRef = assets;
            if (isBoss)
            {
                bossDef ??= BossCatalog.For(clipPrefix);
                if (bossDef.prefix == clipPrefix && (kit = KitFor(clipPrefix)) != null) kit.e = this;   // what only this boss does (Enemy.BossKit.cs)
                if (bossDef.yields) yieldClip = assets.Clip(k + "yield");
                enragedIdle = assets.Clip(k + "enraged-idle");
                angryIdle = assets.Clip(k + "angry-idle");
                angryMove = assets.Clip(k + "angry-move");
                moveCd = new float[bossDef.moves.Length];
                for (int i = 0; i < moveCd.Length; i++) moveCd[i] = bossDef.moves[i].first;
            }
            // sized from its own idle, also when it starts in its first look: both looks and the transform between them are
            // drawn at the same pixel size, so it keeps its size when it turns
            if (isBoss) visualScale = BossScale(idle);
            if (isBoss && bossDef.firstLook != null && assets.Clip(bossDef.firstLook + "-idle") && (turnClip = assets.Clip(k + "transform")))
                Wear(assets, bossDef.firstLook);
            halfWidth *= visualScale; bodyHeight *= visualScale;
            transform.localScale = Vector3.one * visualScale;
            poised = isElite && !isBoss && ElitePoise > 0f;
            if (poised) poiseMax = Mathf.Max(1, Mathf.RoundToInt(maxHp * ElitePoise));   // after the co-op health: the same share of it
            Poise = poiseMax;
            InitDash();
            InitShot();
            InitBlink();
            InitAmbush();
            InitPounce();
            InitHook();
            InitSpit();
            anim = new ClipPlayer(view);
            Status = gameObject.AddComponent<StatusHost>();
            Status.Init(this);
            Status.pipHeight = bodyHeight * 0.9f;
            target = player;
            level = player ? player.Level : null;
            body.x = x; body.depth = depth;
            walkOrder = level ? level.NextApproachOrder() : All.IndexOf(this);
            ShadowWidth = Mathf.Max(0.75f * visualScale, halfWidth * 1.6f);
            body.shadow = WorldUtil.Shadow(transform, ShadowWidth);
            hp = maxHp;
            attackCd = Random.Range(0.6f, 1.6f);
            State = EnemyState.Chase;
            anim.Play(idle);
            body.Sync();
            Refresh();
        }

        /// Takes its clips from `prefix`: "<prefix>-idle", "-move", "-attack", "-hurt", "-knockdown", "-death", "-weak".
        void Wear(GameAssets assets, string prefix)
        {
            string k = prefix + "-";
            idle = assets.Clip(k + "idle", "shieldmech-idle");
            move = assets.Clip(k + "move") ?? idle;
            attack = assets.Clip(k + "attack") ?? idle;
            hurt = assets.Clip(k + "hurt") ?? idle;
            knockdown = assets.Clip(k + "knockdown") ?? hurt;
            death = assets.Clip(k + "death") ?? knockdown;
            weak = assets.Clip(k + "weak");
            look = prefix;
        }

        /// A boss in its first look has reached the enrage line (BossDef.firstLook): whatever it was doing stops and it plays
        /// its transform clip, taking no damage, then fights on in its own clips (EndTransform). RageFx and the roar of
        /// the enrage go with the transform. Co-op guests draw the same clip and frame as the host (LanWorldView).
        void BeginTransform()
        {
            CancelAttack();
            repeatsLeft = 0; vx = 0f;
            State = EnemyState.Transform;
            timer = turnClip.FrameStart(turnClip.FrameCount);
            anim.Play(turnClip, false, false, true);
            enrageAnnounced = true;
            RageFx();
            GameAudio.Action(GameAudio.Cue.BossEnrage, body.x);
        }

        /// Hit in its own look: the angry face for a moment (each hit starts the moment again). The clips swap at the same
        /// frame, so its body does not jump.
        void Anger()
        {
            if (!angryIdle || look != clipPrefix || Transforming) return;
            if (angryLeft <= 0f)
            {
                plainIdle = idle; plainMove = move;
                idle = angryIdle; move = angryMove ? angryMove : move;
                Swap(plainIdle, idle); Swap(plainMove, move);
            }
            angryLeft = AngrySeconds;
        }

        void Calm()
        {
            angryLeft = 0f;
            var wasIdle = idle; var wasMove = move;
            idle = plainIdle; move = plainMove;
            Swap(wasIdle, idle); Swap(wasMove, move);
        }

        void Swap(LayeredClip from, LayeredClip to)
        {
            if (from && to && from != to && anim.Clip == from) anim.Play(to, true, false, true, view.frame);
        }

        void EndTransform()
        {
            Wear(assetsRef, clipPrefix);
            if (enragedIdle) idle = enragedIdle;
            State = EnemyState.Chase;
            attackCd = Mathf.Max(attackCd, .5f);
            anim.Play(idle, true, false, true);
            GameFeel.Quake(body.x, 0.3f, 0.3f);
        }


        /// A boss's poise breaks at once (雅美 暗杀 12-21, or worn down by hits): it drops for a moment, seeing stars.
        internal void BreakPoise(float dirX)
        {
            if (!isBoss || hp <= 0 || State == EnemyState.Down || State == EnemyState.GetUp) return;
            if (BossBaseline) { BreakerHit(); return; }   // 主创 12-21: a breaker hurts a boss more instead (Enemy.BossBaseline.cs)
            BreakBossPoise(dirX);
            Refresh();
        }
        internal void BreakBossPoise(float dirX, float seconds = 1.6f)
        {
            Poise = poiseMax; PoiseBreaks++;
            CancelAttack();
            feintPick = -1;
            State = EnemyState.Down; timer = seconds; vx = dirX * 2f;
            body.height = 0;
            if (weak) anim.Play(weak, true, false, true); else anim.Hold(knockdown, 1);
            GameFeel.Blur(0.15f);
            GameFeel.Quake(body.x, 0.3f, 0.25f);
            GameAudio.Action(GameAudio.Cue.BossBreak, body.x);
            // seeing stars while it is down
            FxClip.Play("stun-stars", body.GroundPoint + Vector3.up * bodyHeight * 1.35f, body.SortingOrder + 6, width: 1.5f,
                loop: true, duration: seconds, fade: .25f, follow: transform, share: true);
        }
        public void TakeHit(HitInfo info)
        {
            if (!Alive || Held || Transforming || Cage || Aloft || shut || (kit != null && kit.Untouchable)) return;
            if (kit != null && (info.damage = kit.Hit(info)) < 0) return;   // it rang off (Enemy.BossKit.cs)
            if (IsBug) info.damage = BugHit(info);   // its sacs, its shell (Enemy.BugPupa.cs)
            bool cloaked = Cloaked;
            if (cloaked) EndAmbush(true);   // 绕后偷袭 (Enemy.Ambush.cs): a hit shows it, and its flinch lasts (Exposed)
            bool leaping = pouncing && State == EnemyState.Strike && body.height > .05f;   // 扑击 (Enemy.Pounce.cs): in the air
            hp -= info.damage;
            hitsTaken++;
            bool strongContact = info.meleeFinisher || info.critical;
            // a hit that leaves the attack running (a boss, an elite's poise, the last of a grunt's wind-up) must not turn it round:
            // the warning was laid out along the old facing, and the strike area follows the facing
            bool attacking = State == EnemyState.Windup || State == EnemyState.Strike;
            bool swingGoesOn = attacking && (isBoss || poised || (info.type == HitType.Light && State == EnemyState.Windup && timer <= WindupArmor));
            if (info.dirX != 0 && !swingGoesOn && !IsBug && kit == null) facing = -Mathf.Sign(info.dirX);
            GameFeel.Shake(info.shake, 0.1f);
            bool slam = Fx.Impact(info.point, new Vector2(info.dirX, 0), info.big, body.SortingOrder + 5, info.meleeStyle, strongContact, info.chargePower, info.chargeAccent, info.rhinoCell,
                      info.element, info.critical, boss: isBoss, burst: info.chargeBurst, by: DamageNumbers.By(info.owner));
            DamageNumbers.Show(this, info, slam);
            if (slam && !isBoss) Hitch(.045f * GraphicsSettings.ShakeScale);   // it alone sticks for a moment (主创 12-25 暴击)

            if (isBoss && State != EnemyState.Down && State != EnemyState.GetUp)
            {   // a boss is not flinched by single hits: damage wears its poise down, a break drops it for a moment (before
                // 主创 12-21; since, no poise breaks: Enemy.BossBaseline.cs)
                if (!BossBaseline) Poise -= info.damage;
                if (info.damage > 0) { Anger(); NoteGreed(); }
                if (hp <= 0) Die();
                else if (kit != null) kit.Hurt(info);
                else if (IsBug && sacsBroken >= 3 && !everFlipped) { everFlipped = true; FlipOver(); }
                else if (!BossBaseline && Poise <= 0) BreakBossPoise(info.dirX);
                Refresh();
                return;
            }
            if (poised && State != EnemyState.Air && State != EnemyState.Down && State != EnemyState.GetUp)
            {   // an elite is not flinched either: hits wear its poise down, a break knocks it off its feet for a while
                Poise -= info.damage;
                if (hp <= 0) Die();
                else if (Poise <= 0)
                {
                    Poise = poiseMax; PoiseBreaks++;
                    Launch(3.2f, info.dirX * Mathf.Max(2f, info.knock) * 0.6f, EliteDownSeconds);
                    GameFeel.Shake(0.15f, 0.15f);
                    GameAudio.Action(GameAudio.Cue.ShieldBreak, body.x);
                    FxClip.Play("stun-stars", body.GroundPoint + Vector3.up * bodyHeight * 1.2f, body.SortingOrder + 6, width: 1.1f,
                        loop: true, duration: EliteDownSeconds + .4f, fade: .25f, follow: transform, share: true);
                }
                Refresh();
                return;
            }
            if (State == EnemyState.Air)
            {   // juggle: each extra hit lifts a little less; past the limit it just falls
                juggle++;
                if (juggle <= MaxJuggle) vz = Mathf.Max(vz, 4.6f - juggle * 0.55f);
                vx = info.dirX * info.knock * 0.35f;
            }
            else if (State == EnemyState.Down || State == EnemyState.GetUp)
            {
                vx = info.dirX * info.knock * 0.3f;   // hit on the ground: small slide only
                if (hp <= 0) Die();
            }
            else if (leaping)
            {   // hit in its leap: it drops out of the air and lands on its back
                Launch(info.type == HitType.Launch ? 7.6f : 2f, info.dirX * Mathf.Max(1.5f, info.knock) * 0.35f);
            }
            else if (!isBoss && info.type == HitType.Light && State == EnemyState.Windup && timer <= WindupArmor)
            {
                if (hp <= 0) Die();   // too late in the wind-up: a light hit hurts, but the swing goes on
            }
            else
            {
                switch (info.type)
                {
                    case HitType.Launch: Launch(7.6f, info.dirX * info.knock * 0.35f); break;
                    case HitType.Down: Launch(3.2f, info.dirX * info.knock * 0.6f); break;
                    case HitType.Heavy: Stun(0.45f, info.dirX * info.knock, true); break;
                    default: Stun(0.26f, info.dirX * info.knock, false); break;
                }
                if (hp <= 0 && State != EnemyState.Air) Die();
            }
            if (cloaked) Exposed();
            Refresh();
        }

        /// An elite's aura: a loop of its element at its feet, behind it, until it dies.
        internal void ShowAura(string element)
        {
            if (aura) Destroy(aura.gameObject);
            aura = FxClip.Play("aura-" + element, body.GroundPoint, body.SortingOrder - 1, width: halfWidth * 3.2f, loop: true,
                follow: transform, share: true);
        }

        /// The puff a fallen enemy vanishes in, as it starts to fade.
        void Poof()
        {
            poofed = true;
            if (FxBurst.On)
            {
                FxBurst.Play("vanish", body.GroundPoint + Vector3.up * (bodyHeight * .4f), body.SortingOrder + 6, left: facing > 0f, share: true);
                return;
            }
            FxClip.Play("enemy-death", body.GroundPoint + Vector3.up * (bodyHeight * .4f), body.SortingOrder + 6,
                width: Mathf.Max(1.1f, halfWidth * 2.8f), share: true);
        }

        // Flinching plays the hurt clip from its first recoil frame up to its peak and holds that: frame 2 for a light hit,
        // 3 for a heavy one (a hurt clip's impact_frame moves both). A stun on top of a stun keeps the pose it reached.
        float cryAt;
        void Stun(float seconds, float knockV, bool heavy)
        {
            if (State != EnemyState.Stun) { stunClock = 0f; stunPeak = 0; }
            CancelAttack(); State = EnemyState.Stun; timer = seconds; vx = knockV;
            if (hp > 0 && clipPrefix is ("shepherd" or "twinseal") && Time.time >= cryAt)
            {   // the grunts with a throat (the rest are machines, and 盲鱼群 a tank of fish); not at every blow
                cryAt = Time.time + Random.Range(.7f, 1.3f);
                GameAudio.Action(GameAudio.Cue.BeastHurt, body.x, isElite ? .85f : 1f);
            }
            int light = hurt && hurt.impactFrame >= 0 ? hurt.impactFrame : 2;
            stunPeak = Mathf.Max(stunPeak, Mathf.Clamp(heavy ? light + 1 : light, 0, hurt ? hurt.FrameCount - 1 : 0));
            HurtPose();
        }

        void HurtPose() => anim.Hold(hurt, hurt ? Mathf.Min(stunPeak, 1 + hurt.FrameAt(stunClock)) : 0);

        /// Knocked off its feet; once it lands it lies there for `down` seconds.
        void Launch(float up, float side, float down = .6f)
        {
            CancelAttack();
            State = EnemyState.Air; vz = up; vx = side; juggle = 0; spin = 0; landDown = down;
            anim.Hold(knockdown, knockdown && knockdown.airFrame >= 0 ? knockdown.airFrame : 0);
        }

        // A knock-down clip's key frames (LayeredClip airFrame / downFrame / riseFrame, from the clip json): it flies in the
        // air frame, passes the frames after it quickly on landing, lies in the down frame and gets up from the rise frame
        // to the end. A clip without them (an enemy whose hurt clip stands in) keeps the old picks 0, 1, 2-3.
        void DownPose()
        {
            int down = knockdown ? knockdown.downFrame : -1;
            if (down < 0) { anim.Hold(knockdown, 1); return; }
            int from = Mathf.Min(down, knockdown.airFrame + 1);
            anim.Hold(knockdown, Mathf.Min(down, from + (int)((downTotal - timer) / .06f)));
        }

        void GetUpPose()
        {
            int rise = knockdown ? knockdown.riseFrame : -1, last = knockdown ? knockdown.FrameCount - 1 : 0;
            if (rise < 0) { anim.Hold(knockdown, timer > GetUpSeconds * .5f ? 2 : 3); return; }
            anim.Hold(knockdown, Mathf.Clamp(rise + (int)((1f - timer / GetUpSeconds) * (last - rise + 1)), rise, last));
        }

        // An attack clip with an impact frame (LayeredClip.impactFrame, the clip json's "impact_frame") plays the frames
        // before it through the wind-up, holds it for the strike and plays the rest through the recovery. A clip without
        // one keeps the old picks: [wind-up, strike, recover] or [wind-up, wind-up 2, strike, ..., recover].
        static int StrikeFrame(LayeredClip c) => !c ? 0 : c.impactFrame >= 0 ? c.impactFrame : c.FrameCount >= 4 ? 2 : Mathf.Min(1, c.FrameCount - 1);

        static int WindupFrame(LayeredClip c, float done)
        {
            int strike = StrikeFrame(c);
            if (!c || c.impactFrame < 0) return strike >= 2 && done >= .5f ? 1 : 0;
            return Mathf.Clamp((int)(done * strike), 0, Mathf.Max(0, strike - 1));
        }

        static int RecoverFrame(LayeredClip c, float done)
        {
            if (!c) return 0;
            int first = c.impactFrame + 1, last = c.FrameCount - 1;
            if (c.impactFrame < 0 || first >= last) return last;
            return Mathf.Clamp(first + (int)(done * (last - first + 1)), first, last);
        }

        /// Room for one more swing at this hero: fewer than AttackSlots grunts and elites are winding up or striking at it.
        bool SlotFree()
        {
            if (AttackSlots <= 0) return true;
            int busy = 0;
            foreach (var e in All)
                if (e != this && !e.isBoss && e.target == target && (e.State == EnemyState.Windup || e.State == EnemyState.Strike) && ++busy >= AttackSlots)
                    return false;
            return true;
        }

        /// Story bosses (the liger, the mandrill) are not killed when their health runs out: they go down, stop taking
        /// damage and wait for the story (StandUp, Release). Set before the fight; called once.
        internal System.Action<Enemy> OnHeld;
        internal bool Held { get; private set; }

        void Hold()
        {
            Held = true; hp = 1;
            CancelAttack();
            State = EnemyState.Down; timer = float.PositiveInfinity; vx = 0; vz = 0; body.height = 0;
            transform.rotation = Quaternion.identity;
            if (weak) anim.Play(weak, true, false, true); else anim.Hold(knockdown, 1);
            GameFeel.Quake(body.x, 0.4f, 0.4f);
            GameAudio.Action(GameAudio.Cue.BossBreak, body.x);
            var held = OnHeld; OnHeld = null;
            held(this);
        }

        /// The held boss gets back on its feet. It does not fight on: the story keeps everyone still.
        internal void StandUp()
        {
            if (!Held || State != EnemyState.Down) return;
            State = EnemyState.GetUp; timer = GetUpSeconds;
        }

        /// The held boss is finished off.
        internal void Release()
        {
            if (!Held) return;
            Held = false; hp = 0;
            Die();
        }

        void Die()
        {
            if (OnHeld != null && !Held) { Hold(); return; }
            State = EnemyState.Dead; timer = 0; vx *= 0.3f;
            if (aura) Destroy(aura.gameObject);
            transform.rotation = Quaternion.identity;
            CancelAttack(); EndPrince(); EndPupa(); EndBug(); kit?.Close();
            if (isBoss)
            {
                GameFeel.Blur(0.3f);
                GameFeel.Shake(0.5f, 0.5f);
                Haptics.BossDown();
                FxClip.Play("boss-death", Center, body.SortingOrder + 6, width: 4.2f, light: 2.2f, share: true);
                GameAudio.Action(GameAudio.Cue.BossDeath, body.x);
            }
            else GameAudio.Action(Mechanical(clipPrefix) ? GameAudio.Cue.MetalDeath : GameAudio.Cue.EnemyDeath, body.x);
            yielded = yieldClip;
            anim.Play(yielded ? yieldClip : death, false, false, true);
        }

        /// The campaign's machines (most of the school's guards) clank when they go down; creatures thud.
        static bool Mechanical(string prefix) => !string.IsNullOrEmpty(prefix) && (prefix.Contains("mech") || prefix.Contains("tether") ||
            prefix is "hopper" or "scrubber" or "indicator" or "rusher" or "armturret" or "netguard" or "courier" or "doorkeeper");

        float hitchUntil;
        /// 主创 12-21 (老爷车跳车爆炸「被打中的敌人顿一帧」): this enemy alone holds still for a moment, the whole game runs on
        /// (GameFeel: hits never freeze the game). Only big blasts ask for it.
        internal void Hitch(float seconds) => hitchUntil = Mathf.Max(hitchUntil, Time.time + seconds);

        /// For checks that must go the same way every run (BossAutopilot): called before every enemy's Update.
        internal static System.Action BeforeTick;

        void Update()
        {
            if (Fixture) return;
            BeforeTick?.Invoke();
            if (level && (State == EnemyState.Chase || !LanWorld.Available(target)))
                target = brain != null ? BrainTarget() : level.NearestHero(body.x, body.depth);   // 仇恨 (Enemy.Brain.cs)
            noticeFlash -= Time.unscaledDeltaTime;
            float dt = Time.deltaTime;
            if (dt <= 0 || Time.time < hitchUntil) { Refresh(); return; }
            WindupFlashTick(dt);
            attackCd -= dt; dashCd -= dt; shotCd -= dt; blinkCd -= dt; ambushCd -= dt; pounceCd -= dt; hookCd -= dt; spitCd -= dt;
            if (isBoss && !AiPaused) for (int i = 0; i < moveCd.Length; i++) moveCd[i] -= dt;   // move cool-downs run all the time, not only while walking
            if (isBoss) { TickPrinceLights(dt); TickPupaLights(dt); TickBugLights(dt); if (kit != null && hp > 0) { kit.Tick(dt); kit.ShadeTick(dt); } }
            if (isBoss && !AiPaused) TickBossBaseline(dt);   // pressure phases, openings, breaker windows (Enemy.BossBaseline.cs)
            if (angryLeft > 0f && (angryLeft -= dt) <= 0f) Calm();
            body.x = Mathf.Clamp(body.x + vx * dt, minX, maxX);
            vx *= Mathf.Pow(0.0025f, dt);
            if (Frozen && (State == EnemyState.Chase || State == EnemyState.Windup || State == EnemyState.Strike || State == EnemyState.Recover))
            {   // frozen solid: no AI, no attack, animation held
                ResetApproach();
                Refresh();
                return;
            }
            // a boss in its first look turns at the enrage line: at once from a move (it is cut short), on the ground after
            // a leap, once it is up again after a poise break, never while a story card holds the fight
            if (TransformPending && Enraged && !AiPaused && !Held && body.height <= 0f &&
                State is EnemyState.Chase or EnemyState.Windup or EnemyState.Strike or EnemyState.Recover)
                BeginTransform();

            if (State != EnemyState.Chase) ResetApproach();
            RangedTick(dt);
            switch (State)
            {
                case EnemyState.Chase: Chase(dt); break;
                case EnemyState.Windup:
                    if (isBoss) { BossWindup(dt); break; }
                    if (blinking) { BlinkWindup(dt); break; }   // 闪现 (Enemy.Blink.cs)
                    anim.Hold(attack, WindupFrame(attack, 1f - timer / windupTotal));
                    timer -= dt;
                    if (pouncing) markedArea.Draw(tele, warningColor, PounceFill);   // the circle fills through the crouch and the leap
                    else if (!spitting && (!shooting || shot.kind == ShotKind.Bolt)) markedArea.Draw(tele, warningColor, 1f - Mathf.Clamp01(timer / windupTotal));
                    if (shooting) ShotWindup();
                    if (timer <= 0f)
                    {
                        State = EnemyState.Strike;
                        if (shooting) { ShotRelease(); break; }   // 远程 (Enemy.Ranged.cs)
                        if (pouncing) { PounceTakeoff(); break; }   // 扑击 (Enemy.Pounce.cs)
                        if (hooking) { HookThrow(); break; }   // 钩人 (Enemy.Hook.cs)
                        if (spitting) { SpitRelease(); break; }   // 吐酸 (Enemy.Spit.cs)
                        if (dashing) { timer = dash.distance / dash.speed; dustClock = 0f; GameAudio.Action(GameAudio.Cue.SwingHeavy, body.x, .9f); }
                        else if (ambushing) AmbushLunge();   // 绕后偷袭 (Enemy.Ambush.cs)
                        else { timer = .14f; GameAudio.Action(GameAudio.Cue.EnemySwipe, body.x); }
                        StrikeForward(0f, StrikeDamage, dashing || (ambushing && ambushBack));
                    }
                    break;
                case EnemyState.Strike:
                    if (isBoss) { BossStrike(dt); break; }
                    anim.Hold(attack, StrikeFrame(attack));
                    if (shooting) ShotStrike(dt);
                    else if (dashing) { DashStrike(dt); if (State != EnemyState.Strike) break; }
                    else if (blinking) BlinkStrike();
                    else if (pouncing) PounceStrike(dt);
                    else if (hooking || spitting) { }   // the hook or the glob is out on its own (EnemyShot, EnemyLob)
                    else StrikeForward(Mathf.Min(timer, dt), StrikeDamage, ambushing && ambushBack);
                    if ((timer -= dt) <= 0f)
                    {
                        HideTele(); State = EnemyState.Recover;
                        timer = recoverTotal = shooting ? shot.recover : dashing ? dash.recover : blinking ? blink.recover : ambushing ? ambush.recover
                            : pouncing ? pounce.recover : hooking ? hook.recover : spitting ? spit.recover : .45f;
                    }
                    break;
                case EnemyState.Recover:
                {
                    var clip = isBoss && moveClip ? moveClip : attack;
                    float done = recoverTotal > 0f ? 1f - timer / recoverTotal : 1f;
                    if (IsBug && BugKind(bossMove.kind)) BugRecoverPose(done);
                    else if (kit != null && bossMove != null && bossMove.kind == BossMoveKind.Own) kit.RecoverPose(done);
                    else anim.Hold(clip, isBoss && moveClip && bossMove != null && bossMove.kind == BossMoveKind.Rise ? RiseDown(clip, done) : RecoverFrame(clip, done));
                    if ((timer -= dt) <= 0)
                    {
                        State = EnemyState.Chase; anim.Play(idle, true, false, true);
                        attackCd = isBoss ? Random.Range(0.7f, 1.3f) * (Hasted ? (BossBaseline ? PressureGap : 0.6f) : 1f) * PrinceWait * PupaWait * BugWait * (kit?.Wait ?? 1f) : AfterHook(Random.Range(AttackGapMin, AttackGapMax));
                        dashing = false; shooting = false; EndBlink(); EndAmbush(); EndPounce(); EndHook(); EndSpit();
                    }
                    break;
                }
                case EnemyState.Stun:
                    stunClock += dt;
                    HurtPose();
                    if ((timer -= dt) <= 0) { State = EnemyState.Chase; anim.Play(idle, true, false, true); }
                    break;
                case EnemyState.Air:
                    vz -= (20f + juggle * 5f) * dt;   // falls faster the longer it is juggled
                    body.height += vz * dt;
                    spin += 300f * dt;
                    transform.rotation = Quaternion.Euler(0, 0, Mathf.Sin(spin * Mathf.Deg2Rad) * 14f);
                    if (body.height <= 0)
                    {
                        body.height = 0; transform.rotation = Quaternion.identity;
                        GameFeel.Shake(0.05f, 0.08f);
                        if (kit == null) GameAudio.Action(GameAudio.Cue.BodyLand, body.x, isElite ? .85f : 1f);
                        if (hp <= 0) Die();
                        else { State = EnemyState.Down; timer = downTotal = landDown; DownPose(); }
                    }
                    break;
                case EnemyState.Down:
                    if (kneeling) { KneelTick(dt); break; }   // 王子, out of breath (Enemy.Prince.cs)
                    if (molting) { MoltTick(dt); break; }   // 咒之蛹, fallen (Enemy.Pupa.cs)
                    if (flipped) { FlipTick(dt); break; }   // 虫之蛹, on its back (Enemy.BugPupa.cs)
                    if (kit != null && kit.Fallen && !Held) { kit.FallTick(dt); break; }   // held for the story: it stays down
                    if (isBoss && weak) anim.Tick(dt);   // a broken boss sways in its own "weak" loop
                    else if (!isBoss) DownPose();
                    if ((timer -= dt) <= 0) { State = EnemyState.GetUp; timer = GetUpSeconds; }
                    break;
                case EnemyState.GetUp:
                    if (isBoss && weak) anim.Hold(weak, weak.FrameCount - 1); else GetUpPose();
                    if ((timer -= dt) <= 0) { State = EnemyState.Chase; attackCd = Mathf.Max(attackCd, 0.5f); anim.Play(idle, true, false, true); }
                    break;
                case EnemyState.Transform:
                    anim.Tick(dt);
                    if ((timer -= dt) <= 0f) EndTransform();
                    break;
                case EnemyState.Dead:
                    if (body.height > 0) { vz -= 25f * dt; body.height = Mathf.Max(0, body.height + vz * dt); }
                    anim.Tick(dt);
                    timer += dt;
                    if (yielded) { if (tele) Destroy(tele.gameObject); break; }   // stays where it gave up; no poof, no fade
                    if (timer > 0.9f && !poofed) Poof();
                    if (timer > 0.9f) fade = Mathf.Max(0, 1f - (timer - 0.9f) / 0.4f);
                    if (timer > 1.3f)
                    {
                        if (body.shadow) Destroy(body.shadow.gameObject);
                        if (tele) Destroy(tele.gameObject);
                        Destroy(gameObject);
                        return;
                    }
                    break;
            }
            HoldAtDoor(dt);   // 越狱猩猩's door (Enemy.Door.cs)
            Refresh();
        }

        void Chase(float dt)
        {
            if (isBoss) { BossChase(dt); return; }
            anim.Tick(dt);
            if (Fleeing) { FleeChase(dt); return; }   // 只会逃跑 (Enemy.Flee.cs, 第 5 章奥内齐)
            if (ambushing) { AmbushCircle(dt); return; }   // 绕后偷袭 (Enemy.Ambush.cs): cloaked, on its way round the hero
            if (brain != null) return;   // the behaviour graph walks it (Enemy.Brain.cs)
            if (AiPaused || !target || !target.IsAlive) { ResetApproach(); anim.Play(idle); return; }
            gearDownRolled = false;   // on its feet again: the next knock-down may make it give up (议长法袍)
            float dx = target.Body.x - body.x, dd = target.Body.depth - body.depth;
            if (Mathf.Abs(dx) > 0.05f) facing = Mathf.Sign(dx);
            if (attackCd <= 0 && Mathf.Abs(dx) < 1.05f * visualScale && Mathf.Abs(dd) < 0.25f)
            {
                if (!SlotFree()) attackCd = Random.Range(.2f, .5f);   // enough of them are swinging at this hero already: wait a beat
                else { StartMelee(); return; }   // the wind-up and its warning (Enemy.Brain.cs)
            }
            if (TryShoot(dt, dx, dd)) return;   // 远程 (Enemy.Ranged.cs)
            if (TryDash(dt, dx, dd)) return;   // 突进 (Enemy.Dash.cs)
            if (TryBlink(dx)) return;   // 闪现 (Enemy.Blink.cs)
            if (TryAmbush(dx)) return;   // 绕后偷袭 (Enemy.Ambush.cs)
            if (TryPounce(dx, dd)) return;   // 扑击 (Enemy.Pounce.cs)
            if (TryHook(dt, dx, dd)) return;   // 钩人 (Enemy.Hook.cs)
            if (TrySpit(dx, dd)) return;   // 吐酸 (Enemy.Spit.cs)
            WalkToTarget(.85f * visualScale, Stats.Get(Stat.MoveSpeed), dt);
        }

        // ---------------------------------------------------------------- boss brain
        // The move list is data (BossCatalog in BossMoves.cs): of the moves that are off cool-down and in range, the one that
        // has waited longest goes first; a move without a cool-down (the plain bite) is only the fallback. Below half health
        // the boss is enraged: faster, shorter cool-downs, bigger counts, chained charges / leaps and its enraged-only moves.
        void BossChase(float dt)
        {
            anim.Tick(dt);
            if (AiPaused || !target || !target.IsAlive) { ResetApproach(); anim.Play(idle); return; }
            float dx = target.Body.x - body.x, dd = target.Body.depth - body.depth;
            if (IsBug) BugTurn(dx, dt);
            else if (kit != null) kit.Turn(dx, dt);
            else if (Mathf.Abs(dx) > 0.05f) facing = Mathf.Sign(dx);
            float haste = Hasted ? (BossBaseline ? PressureCooldown : 0.65f) : 1f, adx = Mathf.Abs(dx), add = Mathf.Abs(dd);
            if (Enraged && !enrageAnnounced && !TransformPending)   // one that transforms announces it with the transform
            {
                enrageAnnounced = true;
                if (enragedIdle) idle = enragedIdle;
                RageFx();
                GameFeel.Quake(body.x, 0.3f, 0.3f);
                GameAudio.Action(GameAudio.Cue.BossEnrage, body.x);
            }
            if (attackCd <= 0)
            {
                int pick = PickBossMove(adx, add);   // Enemy.BossBaseline.cs
                if (pick >= 0)
                {
                    var m = bossDef.moves[pick];
                    moveCd[pick] = m.cooldown * haste;
                    BeginBossMove(m);
                    MaybeFeint(pick, m);
                    return;
                }
            }
            if (IsPupa) { PupaDrift(dt); return; }
            if (IsBug) { BugDrift(dt); return; }
            if (kit != null && kit.Drift(dt)) return;
            if (bossDef.stationary) { anim.Play(idle); return; }   // turns to face the target (above), never walks
            WalkToTarget((IsPrince ? 2.4f : 1.5f) + Girth, Stats.Get(Stat.MoveSpeed) * (Hasted ? PressureStep : 1f), dt, ChargeWantsLane(adx));
        }

        // A charge runs along one depth line, so it is picked only when the target is on (almost) the same line. The
        // approach arc would keep the boss off that line until it is too close to charge; while a charge is ready and the
        // target is in its range, the boss holds its distance and steps onto the target's line instead.
        bool ChargeWantsLane(float adx)
        {
            var moves = bossDef.moves;
            for (int i = 0; i < moves.Length; i++)
            {
                var m = moves[i];
                if (m.kind != BossMoveKind.Charge || (IsPrince && adx < 3f) || moveCd[i] > 0 || (m.enragedOnly && !Enraged)) continue;
                if (adx >= m.minDx + Girth && adx <= m.maxDx) return true;
            }
            return false;
        }

        static readonly Color TeleRed = new Color(1f, 0.3f, 0.25f, 0.6f), TeleOrange = new Color(1f, 0.65f, 0.2f, 0.6f),
                              TeleViolet = new Color(0.8f, 0.45f, 1f, 0.6f), TeleBlue = new Color(0.4f, 0.8f, 1f, 0.6f);
        const int LaneCount = 3;
        static float LaneWidth => (DepthBody.MaxDepth - DepthBody.MinDepth) / LaneCount;
        const float LaneMargin = .28f; // inset only internal edges, leaving a traversable seam

        internal void BeginBossMove(BossMove m)
        {
            repeatsLeft = m.Repeat(Hasted);
            if (IsPrince) PrinceBegin(m);
            StartBoss(m, GearWarn(m.windup * (Hasted ? PressureWindup : 1f), m.name, m.cooldown > 0));
        }

        void StartBoss(BossMove m, float windup)
        {
            bossMove = m;
            moveClip = (m.clip != null ? assetsRef.Clip(Look + "-" + m.clip) : null) ?? attack;   // the move's clip in the look it wears now
            if (m.kind == BossMoveKind.Lanes) windup = Mathf.Max(1f, windup);
            State = EnemyState.Windup; timer = windupTotal = windup;
            hitSummons.Clear(); hitHeroes.Clear(); vx = 0f; attackTail = 0f;
            LastBossMove = m.id ?? m.kind.ToString();
            int dmg = attackDamage + m.bonus;
            float tx = target ? target.X : body.x, td = target ? target.Depth : body.depth;
            switch (m.kind)
            {
                case BossMoveKind.Bite:
                    WarnForward(.52f, .16f, 2f * visualScale, .5f, TeleRed);
                    BeginWindup(GameAudio.Cue.WindupHeavy, false);
                    break;
                case BossMoveKind.Charge:
                    WarnForward(11f * (Enraged ? 1.2f : 1f) * ChargeSeconds, ChargeSeconds, 1.5f * visualScale, .55f, TeleRed);
                    BeginWindup(GameAudio.Cue.WindupCharge, true);
                    if (IsPrince) PrinceStart(m, windup);
                    break;
                case BossMoveKind.Mark:
                case BossMoveKind.Stabs:
                case BossMoveKind.Lash:
                case BossMoveKind.Detention:
                case BossMoveKind.Rise:
                    PrinceStart(m, windup);
                    break;
                case BossMoveKind.Ribbon:
                case BossMoveKind.Rain:
                case BossMoveKind.Gaze:
                case BossMoveKind.Net:
                case BossMoveKind.Burst:
                    PupaStart(m, windup, dmg);
                    break;
                case BossMoveKind.Acid:
                case BossMoveKind.Hatch:
                case BossMoveKind.Guard:
                case BossMoveKind.Roll:
                case BossMoveKind.Climb:
                case BossMoveKind.Swarm:
                    BugStart(m, windup, dmg);
                    break;
                case BossMoveKind.Own:
                    kit.Begin(m, windup, dmg);
                    break;
                case BossMoveKind.Slam:
                case BossMoveKind.Spin:
                case BossMoveKind.Shockwave:
                    ShowTele(new AttackFootprint(body.x, body.depth, Radius(m), m.depthHalf, SpriteFactory.Kind.ThreatEllipse),
                        m.kind == BossMoveKind.Shockwave ? TeleViolet : TeleOrange);
                    break;
                case BossMoveKind.Leap:
                    leapFromX = body.x; leapFromD = body.depth;
                    leapToX = Mathf.Clamp(tx, minX, maxX); leapToD = Mathf.Clamp(td, DepthBody.MinDepth, DepthBody.MaxDepth);
                    ShowTele(new AttackFootprint(leapToX, leapToD, Radius(m), m.depthHalf, SpriteFactory.Kind.ThreatEllipse), TeleRed);
                    break;
                case BossMoveKind.Barrage:
                {   // the first circle lands on the target, the rest scatter around it a beat apart
                    int n = m.Count(Enraged);
                    if (n <= 0)
                    {   // a die decides (狄罚): the roll pops up over its head
                        n = Random.Range(1, 7) + (Enraged ? Random.Range(1, 4) : 0);
                        DamageNumbers.Number(Center + Vector3.up * 1.4f, n, true);
                    }
                    for (int i = 0; i < n; i++)
                    {
                        float hx = i == 0 ? tx : tx + Random.Range(-3.4f, 3.4f);
                        float hd = i == 0 ? td : Random.Range(DepthBody.MinDepth + 0.2f, DepthBody.MaxDepth - 0.2f);
                        Hazard.Circle(this, Mathf.Clamp(hx, minX, maxX), hd, m.radius, m.depthHalf, windup, dmg, m.heavy, TeleOrange, startAfter: i * .18f);
                        attackTail = i * .18f;
                    }
                    break;
                }
                case BossMoveKind.Lanes:
                {
                    int mine = Mathf.Clamp(Mathf.FloorToInt((td - DepthBody.MinDepth) / LaneWidth), 0, LaneCount - 1);
                    int safe = mine == 1 ? 2 * Random.Range(0, 2) : 1;
                    int waves = Enraged ? 2 : 1;
                    for (int w = 0; w < waves; w++)
                    {
                        float start = w * (windup + LaneBurn);
                        int lit = 0;
                        for (int i = 0; i < LaneCount && lit < Mathf.Max(1, m.count); i++)
                        {
                            int lane = (mine + i) % LaneCount;
                            if (lane == safe) continue;
                            float low = DepthBody.MinDepth + lane * LaneWidth + (lane > 0 ? LaneMargin : 0f);
                            float high = DepthBody.MinDepth + (lane + 1) * LaneWidth - (lane < LaneCount - 1 ? LaneMargin : 0f);
                            Hazard.Line(this, (minX + maxX) * .5f, (low + high) * .5f, (maxX - minX) * .5f,
                                (high - low) * .5f, windup, dmg, m.heavy, TeleBlue, LaneBurn, start);
                            lit++;
                        }
                        (mine, safe) = (safe, mine);
                        attackTail = start + LaneBurn;
                    }
                    break;
                }
                case BossMoveKind.Beam:
                {
                    int n = Mathf.Max(1, m.Count(Enraged));
                    for (int i = 0; i < n; i++)
                    {   // its own depth line first, then the lines beside it
                        float d = body.depth + (i == 0 ? 0f : i % 2 == 1 ? 0.9f * ((i + 1) / 2) : -0.9f * (i / 2));
                        if (d < DepthBody.MinDepth - 0.3f || d > DepthBody.MaxDepth + 0.3f) continue;
                        float end = Mathf.Clamp(body.x + facing * 13f, minX, maxX);
                        if (Mathf.Approximately(end, body.x)) continue;
                        float beamDepth = Mathf.Clamp(d, DepthBody.MinDepth, DepthBody.MaxDepth);
                        Hazard.Line(this, (body.x + end) * .5f, beamDepth, Mathf.Abs(end - body.x) * .5f, .45f, windup, dmg, m.heavy,
                            TeleRed, .5f, i * .45f, direction: facing);
                        attackTail = i * .45f + .5f;
                    }
                    break;
                }
            }
        }

        void WarnForward(float distance, float duration, float attackReach, float halfDepth, Color tint,
            SpriteFactory.Kind mark = SpriteFactory.Kind.ThreatArrow)
        {
            reachMark = mark;
            travelSpeed = distance / duration;
            travelEnd = Mathf.Clamp(body.x + facing * distance, minX, maxX);
            reach = attackReach; reachDepth = halfDepth;
            ShowTele(ForwardArea(body.x, travelEnd), tint);
        }

        AttackFootprint ForwardArea(float from, float to)
            => AttackFootprint.Forward(from, to, facing, reach, body.depth, reachDepth, minX, maxX, reachMark);

        void ShowTele(AttackFootprint area, Color tint)
        {
            bool unseen = WarningUnseen;   // 起手 (Enemy.Windup.cs): the area stays, only undrawn
            if (isBoss && !unseen && (!tele || !tele.enabled)) GameAudio.Action(GameAudio.Cue.BossWarn, area.X);
            if (!tele) tele = WorldUtil.Rect(transform.parent, "Attack warning", Vector3.zero, Vector2.one, tint, 0);
            markedArea = area; warningColor = tint;
            tele.forceRenderingOff = unseen;
            area.Draw(tele, tint, 0f);
        }

        static void Hide(SpriteRenderer sr)
        {
            if (!sr || !sr.enabled) return;
            LanWorld.EndAttackWarning(sr);
            sr.enabled = false;
        }

        void HideTele() { Hide(tele); Hide(contactTele); }

        void CancelAttack()
        {
            dashing = false; shooting = false; sealLeft = 0f;
            EndBlink(); EndAmbush(); EndPounce(); EndHook(); EndSpit();
            EndWindupFlash();
            HideTele();
            if (isBoss) { EndPrinceMove(); EndPupaMove(); EndBugMove(); kit?.EndMove(); }
            for (int i = Hazard.All.Count - 1; i >= 0; i--)   // a glob already spat still comes down (Hazard.Launched)
                if (Hazard.All[i] && Hazard.All[i].Owner == this && !Hazard.All[i].Launched) Hazard.All[i].Cancel();
        }

        void StrikeForward(float dt, int damage, bool heavy)
        {
            float from = body.x;
            body.x = Mathf.MoveTowards(from, travelEnd, travelSpeed * dt);
            var contact = ForwardArea(from, body.x);
            if (dashing || (isBoss && bossMove.kind == BossMoveKind.Charge))
            {
                // The remaining path stays warned. Only the brighter moving front can hit this frame.
                ForwardArea(body.x, travelEnd).Draw(tele, warningColor, 1f);
                if (!contactTele)
                {
                    contactTele = WorldUtil.Rect(transform.parent, "Charge contact", Vector3.zero, Vector2.one, warningColor, 0);
                    LanVisual.Track(contactTele);
                }
                contactTele.forceRenderingOff = tele.forceRenderingOff;
                contact.Draw(contactTele, warningColor, 1f, true);
                contactTele.sortingOrder++;
            }
            else contact.Draw(tele, warningColor, 1f, true);
            StrikeArea(contact, damage, heavy, facing, hitHeroes, hitSummons);
        }

        void BossWindup(float dt)
        {
            if (PupaKind(bossMove.kind)) { PupaWindup(dt); return; }   // (Enemy.Pupa.cs)
            if (bossMove.kind == BossMoveKind.Own) { kit.WindupTick(dt); return; }   // (Enemy.BossKit.cs)
            if (BugKind(bossMove.kind)) { BugWindup(dt); return; }   // (Enemy.BugPupa.cs)
            if (IsPrince) { if (PrinceWindup(dt)) return; }   // (Enemy.Prince.cs)
            else timer -= dt;
            anim.Hold(moveClip, WindupFrame(moveClip, windupTotal > 0f ? 1f - Mathf.Max(0f, timer) / windupTotal : 1f));
            if (tele && tele.enabled)
            {
                float total = windupTotal + (bossMove.kind == BossMoveKind.Leap ? LeapFlight : 0f);
                markedArea.Draw(tele, warningColor, Mathf.Clamp01((windupTotal - timer) / total));
            }
            if (timer > 0f) return;
            BossMoves++;
            State = EnemyState.Strike;
            int dmg = attackDamage + bossMove.bonus;
            switch (bossMove.kind)
            {
                case BossMoveKind.Bite:
                    timer = .16f; StrikeForward(0f, dmg, false);
                    GameAudio.Action(GameAudio.Cue.SwingHeavy, body.x, .87f);
                    break;
                case BossMoveKind.Charge:
                    timer = ChargeSeconds; StrikeForward(0f, dmg, true); GameFeel.Shake(0.12f, 0.1f);
                    GameAudio.Action(GameAudio.Cue.SwingHeavy, body.x, .79f);
                    break;
                case BossMoveKind.Slam:
                    timer = 0.25f;
                    GameAudio.Action(GameAudio.Cue.GroundSlam, body.x, .86f);
                    GameFeel.Blur(0.1f);
                    GameFeel.Quake(body.x, 0.35f, 0.3f);
                    FxClip.Play("boss-slam", body.GroundPoint, body.SortingOrder + 6, width: Radius(bossMove) * 2f, seconds: 1.1f, fade: .2f, share: true);
                    LanVisual.Track(Fx.Spawn(SpriteFactory.Kind.Circle, body.GroundPoint + Vector3.up * 0.4f, Color.white, 0.45f, 1.4f, growTo: 2.6f, order: body.SortingOrder + 5, art: "fx-dust"));
                    HitMarkedArea(dmg, true);
                    break;
                case BossMoveKind.Shockwave:
                    timer = 0.35f;
                    GameAudio.Action(GameAudio.Cue.GroundSlam, body.x, .68f);
                    GameFeel.Blur(0.15f);
                    GameFeel.Quake(body.x, 0.4f, 0.35f);
                    FxClip.Play("boss-shockwave", body.GroundPoint + Vector3.up * 0.1f, body.SortingOrder + 6, width: Radius(bossMove) * 2.4f, seconds: .7f,
                        tint: BossCatalog.ThemeColour(BossCatalog.Theme(clipPrefix)), share: true);
                    HitMarkedArea(dmg, bossMove.heavy);
                    break;
                case BossMoveKind.Summon:
                    timer = 0.3f;
                    var lvl = level ? level : FindFirstObjectByType<LevelDirector>();
                    if (lvl)
                        for (int i = 0; i < 2; i++)
                            lvl.SpawnMinion(Mathf.Clamp(body.x + (i == 0 ? -2.2f : 2.2f), minX, maxX),
                                            Mathf.Clamp(body.depth + (i == 0 ? 0.6f : -0.6f), DepthBody.MinDepth, DepthBody.MaxDepth));
                    RageFx();
                    GameAudio.Action(GameAudio.Cue.BossSummon, body.x);
                    break;
                case BossMoveKind.Leap:
                    timer = strikeTotal = LeapFlight;
                    GameAudio.Action(GameAudio.Cue.Jump, body.x, .7f);
                    break;
                case BossMoveKind.Spin:
                    timer = bossMove.Count(Enraged) / 10f; spinTick = 0f;
                    break;
                default:   // Barrage / Lanes / Beam: the areas placed at the wind-up go off by themselves
                    timer = Mathf.Max(.5f, attackTail);
                    GameAudio.Action(GameAudio.Cue.Magic, body.x, .8f);
                    break;
            }
        }

        void BossStrike(float dt)
        {
            bool princes = PrinceKind(bossMove.kind), pupas = PupaKind(bossMove.kind), bugs = BugKind(bossMove.kind);
            if (!princes && !pupas && !bugs && bossMove.kind != BossMoveKind.Own) anim.Hold(moveClip, StrikeFrame(moveClip));
            float step = Mathf.Min(timer, dt);
            timer -= dt;
            int dmg = attackDamage + bossMove.bonus;
            if (pupas && PupaStrikeTick(dt, dmg)) return;
            if (bugs && BugStrikeTick(dt, dmg)) return;
            if (bossMove.kind == BossMoveKind.Own && kit.StrikeStep(dt, dmg)) return;
            if (princes) PrinceStrikeTick(dt, dmg);
            else if (IsPrince) PounceTick();
            switch (bossMove.kind)
            {
                case BossMoveKind.Slam:
                case BossMoveKind.Shockwave:
                    HideTele(); // single impact, the remaining animation is recovery
                    break;
                case BossMoveKind.Bite: StrikeForward(step, dmg, false); break;
                case BossMoveKind.Charge:
                {
                    StrikeForward(step, dmg, true);
                    bool wall = Mathf.Approximately(body.x, travelEnd);
                    if (!IsPrince && (dustClock -= dt) <= 0)   // he is in the air (PounceTick)
                    {
                        dustClock = 0.14f;
                        FxClip.Play("dash-dust", body.GroundPoint + new Vector3(-facing * 0.6f, 0f, 0), body.SortingOrder - 1,
                                    width: 1.7f, flip: facing > 0f, share: true);
                    }
                    if (wall && (body.x == minX || body.x == maxX)) { timer = 0; GameFeel.Quake(body.x, 0.3f, 0.2f); }
                    if (IsPrince && timer <= 0f) PounceDust(0f);
                    break;
                }
                case BossMoveKind.Leap:
                {   // through the air to the marked spot
                    float t = 1f - Mathf.Clamp01(timer / strikeTotal);
                    body.x = Mathf.Lerp(leapFromX, leapToX, t);
                    body.depth = Mathf.Lerp(leapFromD, leapToD, t);
                    body.height = 4f * 2.4f * t * (1f - t);
                    markedArea.Draw(tele, warningColor, (windupTotal + t * strikeTotal) / (windupTotal + strikeTotal));
                    if (timer <= 0)
                    {
                        body.height = 0;
                        GameAudio.Action(GameAudio.Cue.GroundSlam, body.x, .8f);
                        GameFeel.Blur(0.1f);
                        GameFeel.Quake(body.x, 0.3f, 0.25f);
                        FxClip.Play("boss-slam", body.GroundPoint, body.SortingOrder + 6, width: Radius(bossMove) * 2f, seconds: 1.1f, fade: .2f, share: true);
                        LanVisual.Track(Fx.Spawn(SpriteFactory.Kind.Circle, body.GroundPoint + Vector3.up * 0.4f, Color.white, 0.45f, 1.2f, growTo: 2.2f, order: body.SortingOrder + 5, art: "fx-dust"));
                        HitMarkedArea(dmg, true);
                    }
                    break;
                }
                case BossMoveKind.Spin:
                {   // drifts after the target, hitting around itself every beat
                    if (target && target.IsAlive)
                    {
                        float sp = 3.4f * (Enraged ? 1.25f : 1f);
                        float sdx = target.Body.x - body.x, sdd = target.Body.depth - body.depth;
                        if (Mathf.Abs(sdx) > 0.3f) body.x = Mathf.Clamp(body.x + Mathf.Sign(sdx) * sp * step, minX, maxX);
                        body.depth = Mathf.Clamp(body.depth + Mathf.Clamp(sdd, -1.6f * step, 1.6f * step), DepthBody.MinDepth, DepthBody.MaxDepth);
                    }
                    facing = Mathf.Repeat(timer, 0.24f) < 0.12f ? 1f : -1f;   // flipping every beat reads as spinning
                    markedArea = new AttackFootprint(body.x, body.depth, Radius(bossMove), bossMove.depthHalf, SpriteFactory.Kind.ThreatEllipse);
                    spinTick -= step;
                    markedArea.Draw(tele, warningColor, 1f - Mathf.Clamp01(spinTick / .35f));
                    if (spinTick <= 0f)
                    {
                        spinTick = 0.35f; hitHeroes.Clear(); hitSummons.Clear();
                        GameAudio.Action(GameAudio.Cue.SwingHeavy, body.x, 1.05f);
                        FxClip.Play("boss-spin", body.GroundPoint + Vector3.up * 0.45f, body.SortingOrder - 1, width: Radius(bossMove) * 2f,
                                    seconds: .4f, squash: .6f, share: true);
                        HitMarkedArea(dmg, false);
                    }
                    break;
                }
            }
            if (timer > 0) return;
            HideTele();
            runsDone++;
            if (repeatsLeft > 0 && (bossMove.kind == BossMoveKind.Charge || bossMove.kind == BossMoveKind.Leap) && target && target.IsAlive)
            {   // chained: turn to the target and go again after a short wind-up
                repeatsLeft--;
                float cdx = target.Body.x - body.x;
                if (Mathf.Abs(cdx) > 0.05f) facing = Mathf.Sign(cdx);
                StartBoss(bossMove, Enraged ? .45f : .55f);
                return;
            }
            float rest = bossMove.kind == BossMoveKind.Charge ? 1.0f : bossMove.kind == BossMoveKind.Leap ? 0.8f : bossMove.kind == BossMoveKind.Spin ? 1.2f
                       : bossMove.kind == BossMoveKind.Shockwave || bossMove.kind == BossMoveKind.Detention ? 0.9f : bossMove.kind == BossMoveKind.Rise ? RiseLower : bossMove.kind == BossMoveKind.Own ? kit.Rest : 0.6f;
            State = EnemyState.Recover; timer = recoverTotal = rest * (Enraged ? 0.75f : 1f);
        }

        /// fist: struck out before him, so the cell door stops it (FistMeetsDoor); true: and is thrown back by it.
        void HitMarkedArea(int damage, bool heavy, bool? fist = null)
        {
            markedArea.Draw(tele, warningColor, 1f, true);
            StrikeArea(markedArea, damage, heavy, 0f, hitHeroes, hitSummons, fist: fist);
        }

        /// Returns how many it was stopped by (an enemy shot bursts on the first, EnemyShot): heroes it hit or that caught it
        /// or stood their ground under it, and summons it hit. A hero rolling through or lying on the floor lets it pass.
        /// shot: something flying, which reaches a hero up in the 扑翼机 as well.
        /// hurt: told of each hero the blow hurt (a hook drags them in, EnemyShot).
        /// from: where it set off, for the door only (MeetsDoor); what it hits is `area` alone.
        internal int StrikeArea(AttackFootprint area, int damage, bool heavy, float direction,
                                HashSet<PlayerController> heroes, HashSet<Summon> summons, System.Action<PlayerController> hurt = null, bool shot = false, float from = float.NaN, bool? fist = null)
        {
            int stopped = (fist is bool throws ? FistMeetsDoor(area, throws, heroes, summons) : MeetsDoor(area, heavy, direction, heroes, summons, out _, from: from)) ? 1 : 0;   // 越狱猩猩's door (Enemy.Door.cs)
            DamagePacket Packet(float x, bool knockDown) => new DamagePacket
            {
                attacker = this, owner = this, source = DamageSource.Enemy, min = damage, max = damage, noCrit = true,
                reaction = new HitInfo { type = knockDown ? HitType.Heavy : HitType.Light,
                    dirX = direction != 0f ? direction : x >= area.X ? 1f : -1f },
            };
            void Hit(PlayerController hero)
            {
                if (!LanWorld.Available(hero) || hero.Body.height >= AttackFootprint.ClearHeight || !shot && RhinoMachines.Aloft(hero) || !area.Contains(hero.X, hero.Depth)) return;
                // Contact consumes this swing/wave even when the player dodges. A later entrant is still at risk.
                if (!heroes.Add(hero)) return;
                int caught = hero.PreciseCatches;
                var before = hero.State;
                var ev = DamageSystem.Deal(Packet(hero.X, heavy), hero);
                if (ev.target != null && ev.damage > 0) { attacksLanded++; hurt?.Invoke(hero); }
                if (dashing && hero.PreciseCatches > caught) dashCaught = true;   // 精准接招 stops a charge (DashStrike)
                if (ev.damage > 0 || hero.PreciseCatches > caught ||
                    (before != PlayerState.Dodge && before != PlayerState.Down && before != PlayerState.Dead)) stopped++;
            }
            if (level) { foreach (var hero in level.Heroes) Hit(hero); }
            else Hit(target);
            if (Summon.All.Count == 0) return stopped;
            foreach (var sm in Summon.All.ToArray())
                if (sm.Alive && LanWorld.Available(sm.Owner) && area.Contains(sm.X, sm.Depth) && summons.Add(sm) &&
                    DamageSystem.Deal(Packet(sm.X, false), sm).damage > 0)
                    stopped++;
            return stopped;
        }

        void Refresh()
        {
            var s = transform.localScale; s.x = Mathf.Abs(s.x) * (facing >= 0 ? 1 : -1); transform.localScale = s;
            body.Sync();
            view.sortingOrder = CagedPupilRoom.OrderOf(body);
            if (aura) aura.Order(body.SortingOrder - 1);   // the aura keeps behind the elite as it moves in depth
            if (crackle) crackle.Order(body.SortingOrder + 1);   // a cloak's crackle keeps in front of it (Enemy.Ambush.cs)
            FlashView();   // a wind-up's flash, the start as it notices a hero, or an enraged boss's glow (Enemy.Windup.cs)
            var t = Status ? Status.Tint : Color.white;
            view.tint = new Color(t.r, t.g, t.b, fade * blinkAlpha * cloakAlpha * (kit is { OffStage: true } ? 0f : 1f));   // a blink's or a cloak's fade (co-op guests read the tint)
            view.cloak = cloakAlpha;
            view.Apply();
            kit?.Seat();
            if (sacs != null) SeatSacs();   // 虫之蛹's sacs ride on the picture shown (Enemy.BugPupa.cs)
        }

        /// Test helper: put the enemy somewhere and reset it to standing (热烈's 经文立柱 also pulls enemies in with it). A boss
        /// in the middle of its transform is only moved: the transform plays on.
        public void Teleport(float x, float depth)
        {
            bool turning = Transforming;
            if (!turning) CancelAttack();
            body.x = x; body.depth = depth; body.height = 0; vx = vz = 0;
            transform.rotation = Quaternion.identity;
            if (Alive && !turning) { State = EnemyState.Chase; anim.Play(idle, true, false, true); }
            Refresh();
        }
    }
}
