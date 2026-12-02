using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public enum EnemyState { Chase, Windup, Strike, Recover, Stun, Air, Down, GetUp, Dead }

    /// Melee grunt on the depth floor. The look comes from a clip prefix ("shieldmech", "prince"): idle, move, attack, hurt,
    /// knockdown, death. AI: walk up to the player, line up on the same depth line, wind up, lunge.
    /// A boss (isBoss) is the same body scaled up with its own brain: it is never flinched by single hits (a poise meter
    /// breaks instead and drops it, swaying in its own "weak" clip) and uses its own move list from BossCatalog
    /// (BossMoves.cs): telegraphed charges, slams, leaps, barrages of warned circles, burning lanes, beams, spins,
    /// shockwaves, calling minions. Below half health it is enraged: faster, more of everything, extra moves.
    /// Reactions (ANIMATIONS.md module D): stun + knock-back, launch, juggle with a limit, knock-down, get-up, death.
    [RequireComponent(typeof(LayeredCharacterView), typeof(DepthBody))]
    public partial class Enemy : MonoBehaviour, ICombatant
    {
        public static readonly List<Enemy> All = new List<Enemy>();
        // Manual attacks can also hit the camp's wooden dummies. AI and room progression use All.
        internal static readonly List<Enemy> AttackTargets = new List<Enemy>();
        internal CampTrainingDummy PracticeDummy { get; private set; }
        public static bool AiPaused;
        public const int MaxJuggle = 5;
        /// Tuned defaults for newly spawned grunts (developer panel / Resources/tuning.json).
        public static int TunedHp = 150, TunedAttack = 12, TunedBounty = 10;
        public static float TunedMoveSpeed = 1.6f;
        public float Facing => facing;

        public int maxHp = 150, hp;
        public int CombatLevel { get; internal set; } = 1;
        public float halfWidth = 0.45f, bodyHeight = 0.85f;
        public float moveSpeed = 1.6f, depthSpeed = 1.1f;
        public int attackDamage = 12;
        public int bounty = 10;              // 经费 paid to the player on a kill
        public float minX = -9f, maxX = 37.8f;
        public PlayerController target;
        LevelDirector level;
        public string clipPrefix = "shieldmech", displayName = "持盾机甲";
        /// Drawn size. Grunts and elites get MobScale / EliteScale when spawned; a boss sizes itself from its own art
        /// (BossScale). Hit boxes, melee reach and the attacks centred on the body grow with it.
        public float visualScale = 1f;
        public static float MobScale = 1.5f, EliteScale = 1.6f;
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
        public int poiseMax = 160;
        public int Poise { get; private set; }
        /// Width of the ground shadow (co-op guests draw the same one under the replica).
        public float ShadowWidth { get; private set; }
        public int PoiseBreaks { get; private set; }
        public int BossMoves { get; private set; }
        public string LastBossMove { get; private set; } = "";
        public bool Enraged => isBoss && hp <= maxHp / 2;
        public bool Telegraphing => (tele && tele.enabled) || HasPendingHazard;
        bool HasPendingHazard { get { foreach (var h in Hazard.All) if (h && h.Owner == this && h.Pending) return true; return false; } }
        /// Boss only: its move list (null = looked up from the clip prefix in BossCatalog).
        public BossDef bossDef;
        /// The move being wound up or carried out right now ("" otherwise), for the HUD.
        public string CurrentMoveName => isBoss && bossMove != null && (State == EnemyState.Windup || State == EnemyState.Strike) ? bossMove.name : "";
        internal SpriteRenderer Telegraph => tele;
        public static Enemy Boss { get { foreach (var e in All) if (e.isBoss && e.Alive) return e; return null; } }

        [Header("Stats (read-only)")]
        public int hitsTaken, juggle, attacksLanded;

        public EnemyState State { get; private set; }
        public bool Alive => State != EnemyState.Dead;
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

        public bool ApplyDamage(int damage, HitInfo info, ICombatant attacker)
        {
            if (!Alive || Held) return false;
            info.damage = damage;
            if (CompleteBuckConversion()) return true;
            if (PracticeDummy)
            {
                hitsTaken++;
                PracticeDummy.Receive(info);
                return true;
            }
            if (info.tick)
            {   // status tick / detonation: HP only
                hp -= damage; hitsTaken++; flash = 0.05f; flashStrength = 1f;
                DamageNumbers.Show(Center + Vector3.up * 0.6f, damage, false);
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
        LayeredClip idle, move, attack, hurt, knockdown, death, weak, moveClip;
        GameAssets assetsRef;
        BossMove bossMove;
        float[] moveCd = System.Array.Empty<float>();
        int repeatsLeft;
        bool enrageAnnounced, poofed;
        FxParticle aura;   // an elite's element aura, standing at its feet until it dies
        float windupTotal, strikeTotal, dustClock, spinTick;
        float leapFromX, leapToX, leapFromD, leapToD;
        SpriteRenderer tele;
        int fStrike = 1, fRecover = 2;
        float timer, vx, vz, flash, attackCd, facing = -1f, spin, fade = 1f;
        float flashStrength = 1f;
        bool struck;
        readonly HashSet<PlayerController> hitHeroes = new HashSet<PlayerController>();
        readonly HashSet<Summon> hitSummons = new HashSet<Summon>();

        void OnEnable() { AttackTargets.Add(this); if (!PracticeDummy) All.Add(this); }
        void OnDisable() { AttackTargets.Remove(this); All.Remove(this); }
        void OnDestroy() { if (tele) Destroy(tele.gameObject); }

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

        public void Init(GameAssets assets, PlayerController player, float x, float depth)
        {
            view = GetComponent<LayeredCharacterView>();
            body = GetComponent<DepthBody>();
            view.holds = assets.holds;
            view.SetMaterial(assets.flashMaterial);
            string k = clipPrefix + "-";
            idle = assets.Clip(k + "idle", "shieldmech-idle");
            move = assets.Clip(k + "move") ?? idle;
            attack = assets.Clip(k + "attack") ?? idle;
            hurt = assets.Clip(k + "hurt") ?? idle;
            knockdown = assets.Clip(k + "knockdown") ?? hurt;
            death = assets.Clip(k + "death") ?? knockdown;
            weak = assets.Clip(k + "weak");
            assetsRef = assets;
            if (isBoss)
            {
                bossDef ??= BossCatalog.For(clipPrefix);
                moveCd = new float[bossDef.moves.Length];
                for (int i = 0; i < moveCd.Length; i++) moveCd[i] = bossDef.moves[i].first;
            }
            // attack clips: [wind-up, strike, recover] or [wind-up, wind-up 2, strike, recover]
            int n = attack ? attack.FrameCount : 1;
            fStrike = n >= 4 ? 2 : Mathf.Min(1, n - 1); fRecover = n - 1;
            if (isBoss) visualScale = BossScale(idle);
            halfWidth *= visualScale; bodyHeight *= visualScale;
            transform.localScale = Vector3.one * visualScale;
            Poise = poiseMax;
            anim = new ClipPlayer(view);
            Status = gameObject.AddComponent<StatusHost>();
            Status.Init(this);
            Status.pipHeight = bodyHeight * 0.9f;
            target = player;
            level = player ? player.Level : null;
            body.x = x; body.depth = depth;
            ShadowWidth = Mathf.Max(0.75f * visualScale, halfWidth * 1.6f);
            body.shadow = WorldUtil.Shadow(transform, ShadowWidth);
            hp = maxHp;
            attackCd = Random.Range(0.6f, 1.6f);
            State = EnemyState.Chase;
            anim.Play(idle);
            body.Sync();
            Refresh();
        }

        public void TakeHit(HitInfo info)
        {
            if (!Alive || Held) return;
            hp -= info.damage;
            hitsTaken++;
            bool melee = info.meleeStyle != MeleeStyle.None;
            bool strongContact = info.meleeFinisher || info.critical;
            flash = melee ? (strongContact ? .065f : .045f) : .09f;
            flashStrength = melee ? (strongContact ? .46f : .28f) : 1f;
            if (info.dirX != 0) facing = -Mathf.Sign(info.dirX);
            GameFeel.Shake(info.shake, 0.1f);
            Fx.Impact(info.point, new Vector2(info.dirX, 0), info.big, body.SortingOrder + 5, info.meleeStyle, strongContact, info.chargePower, info.chargeAccent, info.rhinoCell,
                      info.element, info.critical);
            DamageNumbers.Show(Center + Vector3.up * 0.6f, info.damage, info.big, info.critical);

            if (isBoss && State != EnemyState.Down && State != EnemyState.GetUp)
            {   // a boss is not flinched by single hits: damage wears its poise down, a break drops it for a moment
                Poise -= info.damage;
                if (hp <= 0) Die();
                else if (Poise <= 0)
                {
                    Poise = poiseMax; PoiseBreaks++;
                    HideTele();
                    State = EnemyState.Down; timer = 1.6f; vx = info.dirX * 2f;
                    body.height = 0;
                    if (weak) anim.Play(weak, true, false, true); else anim.Hold(knockdown, 1);
                    GameFeel.Blur(0.15f);
                    GameFeel.Shake(0.3f, 0.25f);
                    GameAudio.Action(GameAudio.Cue.BossBreak, body.x);
                    // seeing stars while it is down
                    FxClip.Play("stun-stars", body.GroundPoint + Vector3.up * bodyHeight * 1.35f, body.SortingOrder + 6, width: 1.5f,
                        loop: true, duration: 1.6f, fade: .25f, follow: transform, share: true);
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
            else
            {
                switch (info.type)
                {
                    case HitType.Launch: Launch(7.6f, info.dirX * info.knock * 0.35f); break;
                    case HitType.Down: Launch(3.2f, info.dirX * info.knock * 0.6f); break;
                    case HitType.Heavy: Stun(0.45f, info.dirX * info.knock); break;
                    default: Stun(0.26f, info.dirX * info.knock); break;
                }
                if (hp <= 0 && State != EnemyState.Air) Die();
            }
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
            FxClip.Play("enemy-death", body.GroundPoint + Vector3.up * (bodyHeight * .4f), body.SortingOrder + 6,
                width: Mathf.Max(1.1f, halfWidth * 2.8f), share: true);
        }

        void Stun(float seconds, float knockV) { State = EnemyState.Stun; timer = seconds; vx = knockV; anim.Hold(hurt, 0); }

        void Launch(float up, float side)
        {
            State = EnemyState.Air; vz = up; vx = side; juggle = 0; spin = 0;
            anim.Hold(knockdown, 0);
        }

        /// Story bosses (the liger, the mandrill) are not killed when their health runs out: they go down, stop taking
        /// damage and wait for the story (StandUp, Release). Set before the fight; called once.
        internal System.Action<Enemy> OnHeld;
        internal bool Held { get; private set; }

        void Hold()
        {
            Held = true; hp = 1;
            HideTele();
            State = EnemyState.Down; timer = float.PositiveInfinity; vx = 0; vz = 0; body.height = 0;
            transform.rotation = Quaternion.identity;
            if (weak) anim.Play(weak, true, false, true); else anim.Hold(knockdown, 1);
            GameFeel.Shake(0.4f, 0.4f);
            GameAudio.Action(GameAudio.Cue.BossBreak, body.x);
            var held = OnHeld; OnHeld = null;
            held(this);
        }

        /// The held boss gets back on its feet. It does not fight on: the story keeps everyone still.
        internal void StandUp()
        {
            if (!Held || State != EnemyState.Down) return;
            State = EnemyState.GetUp; timer = 0.36f;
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
            HideTele();
            if (isBoss)
            {
                GameFeel.Blur(0.3f);
                GameFeel.Shake(0.5f, 0.5f);
                FxClip.Play("boss-death", Center, body.SortingOrder + 6, width: 4.2f, light: 2.2f, share: true);
                GameAudio.Action(GameAudio.Cue.BossDeath, body.x);
            }
            else GameAudio.Action(Mechanical(clipPrefix) ? GameAudio.Cue.MetalDeath : GameAudio.Cue.EnemyDeath, body.x);
            anim.Play(death, false, false, true);
        }

        /// The campaign's machines (most of the school's guards) clank when they go down; creatures thud.
        static bool Mechanical(string prefix) => !string.IsNullOrEmpty(prefix) && (prefix.Contains("mech") || prefix.Contains("tether") ||
            prefix is "hopper" or "scrubber" or "indicator" or "rusher" or "armturret" or "netguard" or "courier" or "doorkeeper");

        void Update()
        {
            if (PracticeDummy) return;
            if (level && (State == EnemyState.Chase || !LanWorld.Available(target)))
                target = level.NearestHero(body.x, body.depth);
            flash -= Time.unscaledDeltaTime;   // the flash stays visible during hit-stop
            float dt = Time.deltaTime;
            if (dt <= 0) { Refresh(); return; }
            attackCd -= dt;
            if (isBoss && !AiPaused) for (int i = 0; i < moveCd.Length; i++) moveCd[i] -= dt;   // move cool-downs run all the time, not only while walking
            body.x = Mathf.Clamp(body.x + vx * dt, minX, maxX);
            vx *= Mathf.Pow(0.0025f, dt);
            if (Frozen && (State == EnemyState.Chase || State == EnemyState.Windup || State == EnemyState.Strike || State == EnemyState.Recover))
            {   // frozen solid: no AI, no attack, animation held
                Refresh();
                return;
            }

            switch (State)
            {
                case EnemyState.Chase: Chase(dt); break;
                case EnemyState.Windup:
                    if (isBoss) { BossWindup(dt); break; }
                    anim.Hold(attack, fStrike >= 2 && timer < 0.2f ? 1 : 0);
                    if ((timer -= dt) <= 0)
                    {
                        State = EnemyState.Strike; timer = 0.14f; vx = facing * 4.2f;
                        struck = false; hitSummons.Clear();
                        GameAudio.Action(GameAudio.Cue.EnemySwipe, body.x);
                    }
                    break;
                case EnemyState.Strike:
                    if (isBoss) { BossStrike(dt); break; }
                    anim.Hold(attack, fStrike);
                    if (!struck && target && target.CanBeHitBy(body.x, body.depth, facing, 1.15f * visualScale, 0.42f))
                    {
                        struck = true;
                        var hitEv = DamageSystem.Deal(new DamagePacket
                        {
                            attacker = this, owner = this, source = DamageSource.Enemy, min = attackDamage, max = attackDamage, noCrit = true,
                            reaction = new HitInfo { type = HitType.Light, dirX = facing },
                        }, target);
                        if (hitEv.target != null && hitEv.damage > 0) attacksLanded++;
                    }
                    {   // summons in front of the swing get hit too (they never cost the player anything)
                        foreach (var sm in Summon.All.ToArray())
                            if (sm.CanBeHitBy(body.x, body.depth, facing, 1.15f * visualScale, 0.42f) && !hitSummons.Contains(sm))
                            {
                                hitSummons.Add(sm);
                                DamageSystem.Deal(new DamagePacket
                                {
                                    attacker = this, owner = this, source = DamageSource.Enemy, min = attackDamage, max = attackDamage, noCrit = true,
                                    reaction = new HitInfo { type = HitType.Light, dirX = facing },
                                }, sm);
                            }
                    }
                    if ((timer -= dt) <= 0) { State = EnemyState.Recover; timer = 0.45f; }
                    break;
                case EnemyState.Recover:
                    if (isBoss && moveClip) anim.Hold(moveClip, moveClip.FrameCount - 1); else anim.Hold(attack, fRecover);
                    if ((timer -= dt) <= 0)
                    {
                        State = EnemyState.Chase; anim.Play(idle, true, false, true);
                        attackCd = isBoss ? Random.Range(0.7f, 1.3f) * (Enraged ? 0.6f : 1f) : Random.Range(1.2f, 2.0f);
                    }
                    break;
                case EnemyState.Stun:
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
                        if (hp <= 0) Die();
                        else { State = EnemyState.Down; timer = 0.6f; anim.Hold(knockdown, 1); }
                    }
                    break;
                case EnemyState.Down:
                    if (isBoss && weak) anim.Tick(dt);   // a broken boss sways in its own "weak" loop
                    if ((timer -= dt) <= 0) { State = EnemyState.GetUp; timer = 0.36f; }
                    break;
                case EnemyState.GetUp:
                    if (isBoss && weak) anim.Hold(weak, weak.FrameCount - 1); else anim.Hold(knockdown, timer > 0.18f ? 2 : 3);
                    if ((timer -= dt) <= 0) { State = EnemyState.Chase; attackCd = Mathf.Max(attackCd, 0.5f); anim.Play(idle, true, false, true); }
                    break;
                case EnemyState.Dead:
                    if (body.height > 0) { vz -= 25f * dt; body.height = Mathf.Max(0, body.height + vz * dt); }
                    anim.Tick(dt);
                    timer += dt;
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
            Refresh();
        }

        void Chase(float dt)
        {
            if (isBoss) { BossChase(dt); return; }
            float x0 = body.x, d0 = body.depth;
            anim.Tick(dt);
            if (AiPaused || !target || !target.IsAlive) { anim.Play(idle); return; }
            float dx = target.Body.x - body.x, dd = target.Body.depth - body.depth;
            if (Mathf.Abs(dx) > 0.05f) facing = Mathf.Sign(dx);
            if (attackCd <= 0 && Mathf.Abs(dx) < 1.05f * visualScale && Mathf.Abs(dd) < 0.25f)
            {
                State = EnemyState.Windup; timer = 0.42f;
                return;
            }
            float wantX = target.Body.x - facing * 0.85f * visualScale;
            float ms = Stats.Get(Stat.MoveSpeed);
            float step = Mathf.Clamp(wantX - body.x, -moveSpeed * ms * dt, moveSpeed * ms * dt);
            float dstep = Mathf.Clamp(dd, -depthSpeed * ms * dt, depthSpeed * ms * dt);
            // keep a little distance from the other blobs so they do not stack
            foreach (var o in All)
            {
                if (o == this || !o.Alive) continue;
                float ox = body.x - o.body.x, od = body.depth - o.body.depth;
                if (Mathf.Abs(ox) < 0.7f && Mathf.Abs(od) < 0.3f)
                {
                    step += (ox >= 0 ? 1 : -1) * 0.8f * dt;
                    dstep += (od >= 0 ? 1 : -1) * 0.6f * dt;
                }
            }
            body.x = Mathf.Clamp(body.x + step, minX, maxX);
            body.depth = Mathf.Clamp(body.depth + dstep, DepthBody.MinDepth, DepthBody.MaxDepth);
            anim.Play(Mathf.Abs(body.x - x0) + Mathf.Abs(body.depth - d0) > 0.0005f ? move : idle);
        }

        // ---------------------------------------------------------------- boss brain
        // The move list is data (BossCatalog in BossMoves.cs): of the moves that are off cool-down and in range, the one that
        // has waited longest goes first; a move without a cool-down (the plain bite) is only the fallback. Below half health
        // the boss is enraged: faster, shorter cool-downs, bigger counts, chained charges / leaps and its enraged-only moves.
        void BossChase(float dt)
        {
            anim.Tick(dt);
            if (AiPaused || !target || !target.IsAlive) { anim.Play(idle); return; }
            float dx = target.Body.x - body.x, dd = target.Body.depth - body.depth;
            if (Mathf.Abs(dx) > 0.05f) facing = Mathf.Sign(dx);
            float haste = Enraged ? 0.65f : 1f, adx = Mathf.Abs(dx), add = Mathf.Abs(dd);
            if (Enraged && !enrageAnnounced)
            {
                enrageAnnounced = true;
                FxClip.Play("charge-" + BossCatalog.Theme(clipPrefix), Center, body.SortingOrder + 6, width: halfWidth * 3.6f,
                    seconds: 1.2f, fade: .25f, follow: transform, share: true);
                GameFeel.Shake(0.3f, 0.3f);
                GameAudio.Action(GameAudio.Cue.BossEnrage, body.x);
                if (!string.IsNullOrEmpty(bossDef.enrageLine) && level) level.Announce(bossDef.enrageLine, 2.2f);
            }
            if (attackCd <= 0)
            {
                var moves = bossDef.moves;
                int pick = -1, fallback = -1;
                for (int i = 0; i < moves.Length; i++)
                {
                    var m = moves[i];
                    if (moveCd[i] > 0 || (m.enragedOnly && !Enraged)) continue;
                    // a bigger body stands further off (wantX below) and reaches further: a minimum distance moves out by
                    // the same amount (a move without one stays usable point-blank) and the close moves reach as far as
                    // the body is big. A spin or a leap travels: its range is how far it goes, not how big it is.
                    float far = m.kind == BossMoveKind.Bite || m.kind == BossMoveKind.Slam || m.kind == BossMoveKind.Shockwave ? visualScale : 1f;
                    float near = m.minDx > 0f ? m.minDx + Girth : 0f;
                    if (adx < near || adx > m.maxDx * far || add > m.maxDd) continue;
                    if (m.kind == BossMoveKind.Summon)
                    {
                        int adds = 0; foreach (var o in All) if (!o.isBoss && o.Alive) adds++;
                        if (adds >= 3) continue;
                    }
                    if (m.cooldown <= 0) { if (fallback < 0) fallback = i; continue; }
                    if (pick < 0 || moveCd[i] < moveCd[pick]) pick = i;
                }
                if (pick < 0) pick = fallback;
                if (pick >= 0)
                {
                    var m = moves[pick];
                    moveCd[pick] = m.cooldown * haste;
                    repeatsLeft = m.Repeat(Enraged);
                    StartBoss(m, m.windup * haste);
                    return;
                }
            }
            float wantX = target.Body.x - facing * (1.5f + Girth), ms = Stats.Get(Stat.MoveSpeed) * (Enraged ? 1.3f : 1f);
            float step = Mathf.Clamp(wantX - body.x, -moveSpeed * ms * dt, moveSpeed * ms * dt);
            float dstep = Mathf.Clamp(dd, -depthSpeed * ms * dt, depthSpeed * ms * dt);
            body.x = Mathf.Clamp(body.x + step, minX, maxX);
            body.depth = Mathf.Clamp(body.depth + dstep, DepthBody.MinDepth, DepthBody.MaxDepth);
            anim.Play(Mathf.Abs(step) + Mathf.Abs(dstep) > 0.0005f ? move : idle);
        }

        static readonly Color TeleRed = new Color(1f, 0.3f, 0.25f, 0.6f), TeleOrange = new Color(1f, 0.65f, 0.2f, 0.6f),
                              TeleViolet = new Color(0.8f, 0.45f, 1f, 0.6f), TeleBlue = new Color(0.4f, 0.8f, 1f, 0.6f);
        // three lanes over the floor's depth, one of them safe
        static readonly float[] LaneDepths = { DepthBody.Stretch(0.5f), DepthBody.Stretch(1.5f), DepthBody.Stretch(2.5f) };
        static readonly float LaneHalf = DepthBody.Stretch(0.5f);

        void StartBoss(BossMove m, float windup)
        {
            bossMove = m;
            moveClip = (m.clip != null ? assetsRef.Clip(clipPrefix + "-" + m.clip) : null) ?? attack;
            State = EnemyState.Windup; timer = windupTotal = windup; struck = false; hitSummons.Clear(); hitHeroes.Clear();
            LastBossMove = m.kind.ToString();
            int dmg = attackDamage + m.bonus;
            float tx = target ? target.Body.x : body.x, td = target ? target.Body.depth : body.depth;
            switch (m.kind)
            {
                case BossMoveKind.Charge:
                {   // red lane along the depth line it is about to run down
                    // the run itself plus how far ahead of the centre the (scaled) body hits
                    float len = Mathf.Min(11f + 1.5f * (visualScale - 1f), facing > 0 ? maxX - body.x : body.x - minX);
                    ShowTele("tele-line", body.x + facing * len * 0.5f, body.depth, len, 1.0f, TeleRed);
                    break;
                }
                case BossMoveKind.Slam:
                case BossMoveKind.Spin:
                    ShowTele("tele-circle", body.x, body.depth, Radius(m) * 2f, m.depthHalf * 2f, TeleOrange);
                    break;
                case BossMoveKind.Shockwave:
                    ShowTele("tele-circle", body.x, body.depth, Radius(m) * 2f, m.depthHalf * 2f, TeleViolet);
                    break;
                case BossMoveKind.Leap:
                    leapFromX = body.x; leapFromD = body.depth;
                    leapToX = Mathf.Clamp(tx, minX, maxX); leapToD = Mathf.Clamp(td, DepthBody.MinDepth, DepthBody.MaxDepth);
                    ShowTele("tele-circle", leapToX, leapToD, Radius(m) * 2f, m.depthHalf * 2f, TeleRed);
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
                        Hazard.Circle(this, Mathf.Clamp(hx, minX, maxX), hd, m.radius, m.depthHalf, windup + i * 0.18f, dmg, m.heavy, TeleOrange);
                    }
                    break;
                }
                case BossMoveKind.Lanes:
                {   // every lane but one lights up; the safe one is never the lane the target stands in
                    int mine = 0;
                    for (int i = 1; i < LaneDepths.Length; i++) if (Mathf.Abs(LaneDepths[i] - td) < Mathf.Abs(LaneDepths[mine] - td)) mine = i;
                    int safe = (mine + Random.Range(1, LaneDepths.Length)) % LaneDepths.Length;
                    int waves = Enraged ? 2 : 1;
                    for (int w = 0; w < waves; w++)
                    {
                        int lit = 0;
                        for (int i = 0; i < LaneDepths.Length && lit < Mathf.Max(1, m.count); i++)
                        {
                            int lane = (mine + i) % LaneDepths.Length;   // the target's own lane first
                            if (lane == safe) continue;
                            Hazard.Line(this, body.x, LaneDepths[lane], 14f, LaneHalf, windup + w * 0.9f, dmg, m.heavy, TeleBlue, 0.3f);
                            lit++;
                        }
                        int old = safe; safe = mine; mine = old;   // second wave: the lane that was safe burns, the first one clears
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
                        Hazard.Line(this, body.x + facing * 6.5f, d, 6.5f, 0.45f, windup + i * 0.45f, dmg, m.heavy, TeleRed, 0.5f);
                    }
                    break;
                }
            }
        }

        void ShowTele(string sprite, float x, float depth, float width, float depthSpan, Color color)
        {
            if (!tele)
            {
                tele = WorldUtil.Rect(transform.parent, "BossTelegraph", Vector3.zero, Vector2.one, color, 0, SpriteFactory.Kind.Circle);
            }
            var sp = GameSprites.Get(sprite);
            if (sp) tele.sprite = sp;
            if (!tele.enabled) GameAudio.Action(GameAudio.Cue.BossWarn, x);   // a warning appearing, not one that moves
            var b = tele.sprite.bounds.size;
            tele.transform.position = new Vector3(x, DepthBody.FloorY + depth * DepthBody.DepthToScreen, 0);
            tele.transform.localScale = new Vector3(width / b.x, depthSpan * DepthBody.DepthToScreen / b.y, 1f);
            tele.color = color;
            tele.sortingOrder = 1000 - Mathf.RoundToInt((depth + depthSpan * 0.5f) * 100f) - 8;
            tele.enabled = true;
        }

        void HideTele() { if (tele) tele.enabled = false; }

        void BossWindup(float dt)
        {
            timer -= dt;
            anim.Hold(moveClip, moveClip.FrameCount >= 4 && timer < windupTotal * 0.5f ? 1 : 0);
            if (tele && tele.enabled)
            {   // the warning pulses faster as the move gets close
                var c = tele.color; c.a = 0.35f + 0.3f * Mathf.Abs(Mathf.Sin((windupTotal - timer) * (6f + 10f * (1f - timer / windupTotal)))); tele.color = c;
                if (bossMove.kind == BossMoveKind.Spin) tele.transform.position = new Vector3(body.x, DepthBody.FloorY + body.depth * DepthBody.DepthToScreen, 0);
            }
            if (timer > 0) return;
            HideTele();
            BossMoves++;
            State = EnemyState.Strike; struck = false; hitHeroes.Clear(); hitSummons.Clear();
            int dmg = attackDamage + bossMove.bonus;
            switch (bossMove.kind)
            {
                case BossMoveKind.Bite:
                    timer = 0.16f; vx = facing * 5f;
                    GameAudio.Action(GameAudio.Cue.SwingHeavy, body.x, .87f);
                    break;
                case BossMoveKind.Charge:
                    timer = 0.8f; GameFeel.Shake(0.12f, 0.1f);
                    GameAudio.Action(GameAudio.Cue.SwingHeavy, body.x, .79f);
                    break;
                case BossMoveKind.Slam:
                    timer = 0.25f;
                    GameAudio.Action(GameAudio.Cue.GroundSlam, body.x, .86f);
                    GameFeel.Blur(0.1f);
                    GameFeel.Shake(0.35f, 0.3f);
                    FxClip.Play("boss-slam", body.GroundPoint, body.SortingOrder + 6, width: Radius(bossMove) * 2f, seconds: 1.1f, fade: .2f, share: true);
                    LanVisual.Track(Fx.Spawn(SpriteFactory.Kind.Circle, body.GroundPoint + Vector3.up * 0.4f, Color.white, 0.45f, 1.4f, growTo: 2.6f, order: body.SortingOrder + 5, art: "fx-dust"));
                    BossHitAround(Radius(bossMove), bossMove.depthHalf, dmg, true);
                    break;
                case BossMoveKind.Shockwave:
                    timer = 0.35f;
                    GameAudio.Action(GameAudio.Cue.GroundSlam, body.x, .68f);
                    GameFeel.Blur(0.15f);
                    GameFeel.Shake(0.4f, 0.35f);
                    FxClip.Play("boss-shockwave", body.GroundPoint + Vector3.up * 0.1f, body.SortingOrder + 6, width: Radius(bossMove) * 2.4f, seconds: .7f,
                        tint: BossCatalog.ThemeColour(BossCatalog.Theme(clipPrefix)), share: true);
                    BossHitAround(Radius(bossMove), bossMove.depthHalf, dmg, bossMove.heavy);
                    break;
                case BossMoveKind.Summon:
                    timer = 0.3f;
                    var lvl = level ? level : FindFirstObjectByType<LevelDirector>();
                    if (lvl)
                        for (int i = 0; i < 2; i++)
                            lvl.SpawnMinion(Mathf.Clamp(body.x + (i == 0 ? -2.2f : 2.2f), minX, maxX),
                                            Mathf.Clamp(body.depth + (i == 0 ? 0.6f : -0.6f), DepthBody.MinDepth, DepthBody.MaxDepth));
                    FxClip.Play("charge-" + BossCatalog.Theme(clipPrefix), Center, body.SortingOrder + 6, width: 2.6f, seconds: 1f, fade: .2f, share: true);
                    GameAudio.Action(GameAudio.Cue.BossSummon, body.x);
                    break;
                case BossMoveKind.Leap:
                    timer = strikeTotal = 0.5f;
                    GameAudio.Action(GameAudio.Cue.Jump, body.x, .7f);
                    break;
                case BossMoveKind.Spin:
                    timer = bossMove.Count(Enraged) / 10f; spinTick = 0f;
                    break;
                default:   // Barrage / Lanes / Beam: the areas placed at the wind-up go off by themselves
                    timer = 0.5f;
                    GameAudio.Action(GameAudio.Cue.Magic, body.x, .8f);
                    break;
            }
        }

        void BossStrike(float dt)
        {
            anim.Hold(moveClip, moveClip.FrameCount >= 4 ? 2 : Mathf.Min(1, moveClip.FrameCount - 1));
            timer -= dt;
            int dmg = attackDamage + bossMove.bonus;
            switch (bossMove.kind)
            {
                case BossMoveKind.Bite: BossHitAhead(2.0f * visualScale, 0.5f, dmg, false); break;
                case BossMoveKind.Charge:
                {
                    float nx = Mathf.Clamp(body.x + facing * 11f * (Enraged ? 1.2f : 1f) * dt, minX, maxX);
                    bool wall = Mathf.Approximately(nx, body.x);
                    body.x = nx;
                    BossHitAhead(1.5f * visualScale, 0.55f, dmg, true);
                    if ((dustClock -= dt) <= 0)
                    {
                        dustClock = 0.14f;
                        FxClip.Play("dash-dust", body.GroundPoint + new Vector3(-facing * 0.6f, 0f, 0), body.SortingOrder - 1,
                                    width: 1.7f, flip: facing > 0f, share: true);
                    }
                    if (wall) { timer = 0; GameFeel.Shake(0.3f, 0.2f); }
                    break;
                }
                case BossMoveKind.Leap:
                {   // through the air to the marked spot
                    float t = 1f - Mathf.Clamp01(timer / strikeTotal);
                    body.x = Mathf.Lerp(leapFromX, leapToX, t);
                    body.depth = Mathf.Lerp(leapFromD, leapToD, t);
                    body.height = 4f * 2.4f * t * (1f - t);
                    if (timer <= 0)
                    {
                        body.height = 0;
                        GameAudio.Action(GameAudio.Cue.GroundSlam, body.x, .8f);
                        GameFeel.Blur(0.1f);
                        GameFeel.Shake(0.3f, 0.25f);
                        FxClip.Play("boss-slam", body.GroundPoint, body.SortingOrder + 6, width: Radius(bossMove) * 2f, seconds: 1.1f, fade: .2f, share: true);
                        LanVisual.Track(Fx.Spawn(SpriteFactory.Kind.Circle, body.GroundPoint + Vector3.up * 0.4f, Color.white, 0.45f, 1.2f, growTo: 2.2f, order: body.SortingOrder + 5, art: "fx-dust"));
                        BossHitAround(Radius(bossMove), bossMove.depthHalf, dmg, true);
                    }
                    break;
                }
                case BossMoveKind.Spin:
                {   // drifts after the target, hitting around itself every beat
                    if (target && target.IsAlive)
                    {
                        float sp = 3.4f * (Enraged ? 1.25f : 1f);
                        float sdx = target.Body.x - body.x, sdd = target.Body.depth - body.depth;
                        if (Mathf.Abs(sdx) > 0.3f) body.x = Mathf.Clamp(body.x + Mathf.Sign(sdx) * sp * dt, minX, maxX);
                        body.depth = Mathf.Clamp(body.depth + Mathf.Clamp(sdd, -1.6f * dt, 1.6f * dt), DepthBody.MinDepth, DepthBody.MaxDepth);
                    }
                    facing = Mathf.Repeat(timer, 0.24f) < 0.12f ? 1f : -1f;   // flipping every beat reads as spinning
                    if ((spinTick -= dt) <= 0)
                    {
                        spinTick = 0.35f; hitHeroes.Clear(); hitSummons.Clear();
                        GameAudio.Action(GameAudio.Cue.SwingHeavy, body.x, 1.05f);
                        FxClip.Play("boss-spin", body.GroundPoint + Vector3.up * 0.45f, body.SortingOrder - 1, width: Radius(bossMove) * 2f,
                                    seconds: .4f, squash: .6f, share: true);
                        BossHitAround(Radius(bossMove), bossMove.depthHalf, dmg, false);
                    }
                    break;
                }
            }
            if (timer > 0) return;
            if (repeatsLeft > 0 && (bossMove.kind == BossMoveKind.Charge || bossMove.kind == BossMoveKind.Leap) && target && target.IsAlive)
            {   // chained: turn to the target and go again after a short wind-up
                repeatsLeft--;
                float cdx = target.Body.x - body.x;
                if (Mathf.Abs(cdx) > 0.05f) facing = Mathf.Sign(cdx);
                StartBoss(bossMove, 0.45f * (Enraged ? 0.8f : 1f));
                return;
            }
            float rest = bossMove.kind == BossMoveKind.Charge ? 1.0f : bossMove.kind == BossMoveKind.Leap ? 0.8f : bossMove.kind == BossMoveKind.Spin ? 1.2f
                       : bossMove.kind == BossMoveKind.Shockwave ? 0.9f : 0.6f;
            State = EnemyState.Recover; timer = rest * (Enraged ? 0.75f : 1f);
        }

        void BossHitAhead(float reach, float depthRange, int damage, bool heavy)
        {
            HitHeroes(reach, depthRange, damage, heavy, false);
            foreach (var sm in Summon.All.ToArray())
                if (sm.CanBeHitBy(body.x, body.depth, facing, reach, depthRange) && hitSummons.Add(sm))
                    DamageSystem.Deal(new DamagePacket { attacker = this, owner = this, source = DamageSource.Enemy, min = damage, max = damage, noCrit = true,
                                                         reaction = new HitInfo { type = HitType.Light, dirX = facing } }, sm);
        }

        void BossHitAround(float reach, float depthRange, int damage, bool heavy)
        {
            HitHeroes(reach, depthRange, damage, heavy, true);
            foreach (var sm in Summon.All.ToArray())
                if (Mathf.Abs(sm.X - body.x) <= reach && Mathf.Abs(sm.Depth - body.depth) <= depthRange && hitSummons.Add(sm))
                    DamageSystem.Deal(new DamagePacket { attacker = this, owner = this, source = DamageSource.Enemy, min = damage, max = damage, noCrit = true,
                                                         reaction = new HitInfo { type = HitType.Light, dirX = sm.X >= body.x ? 1f : -1f } }, sm);
        }

        void HitHeroes(float reach, float depthRange, int damage, bool heavy, bool radial)
        {
            if (level)
            {
                foreach (var hero in level.Heroes)
                    if (LanWorld.Available(hero)) HitHero(hero, reach, depthRange, damage, heavy, radial);
            }
            else if (target) HitHero(target, reach, depthRange, damage, heavy, radial);
        }

        /// A warned area of this boss went off (Hazard): every available hero standing in the box (and not in the air) is hit.
        internal void HazardHit(float x, float depth, float halfW, float halfD, int damage, bool heavy, float lineDir)
        {
            void One(PlayerController hero)
            {
                if (!hero || !hero.IsAlive || hero.Body.height >= 0.7f) return;
                if (Mathf.Abs(hero.X - x) > halfW || Mathf.Abs(hero.Depth - depth) > halfD) return;
                float dir = lineDir != 0 ? lineDir : (hero.X >= x ? 1f : -1f);
                var ev = DamageSystem.Deal(new DamagePacket
                {
                    attacker = this, owner = this, source = DamageSource.Enemy, min = damage, max = damage, noCrit = true,
                    reaction = new HitInfo { type = heavy ? HitType.Heavy : HitType.Light, dirX = dir },
                }, hero);
                if (ev.target != null && ev.damage > 0) attacksLanded++;
            }
            if (level) { foreach (var hero in level.Heroes) if (LanWorld.Available(hero)) One(hero); }
            else One(target);
            foreach (var sm in Summon.All.ToArray())
                if (Mathf.Abs(sm.X - x) <= halfW && Mathf.Abs(sm.Depth - depth) <= halfD)
                    DamageSystem.Deal(new DamagePacket { attacker = this, owner = this, source = DamageSource.Enemy, min = damage, max = damage, noCrit = true,
                                                         reaction = new HitInfo { type = HitType.Light, dirX = sm.X >= x ? 1f : -1f } }, sm);
        }

        void HitHero(PlayerController hero, float reach, float depthRange, int damage, bool heavy, bool radial)
        {
            float dir = radial ? (hero.X >= body.x ? 1f : -1f) : facing;
            if (!hero.CanBeHitBy(body.x, body.depth, dir, reach, depthRange) || !hitHeroes.Add(hero)) return;
            var ev = DamageSystem.Deal(new DamagePacket
            {
                attacker = this, owner = this, source = DamageSource.Enemy, min = damage, max = damage, noCrit = true,
                reaction = new HitInfo { type = heavy ? HitType.Heavy : HitType.Light, dirX = dir },
            }, hero);
            if (ev.target != null && ev.damage > 0) attacksLanded++;
        }

        void Refresh()
        {
            var s = transform.localScale; s.x = Mathf.Abs(s.x) * (facing >= 0 ? 1 : -1); transform.localScale = s;
            body.Sync();
            view.sortingOrder = body.SortingOrder;
            if (aura) aura.Order(body.SortingOrder - 1);   // the aura keeps behind the elite as it moves in depth
            view.flash = flash > 0 ? flashStrength : 0f;
            var t = Status ? Status.Tint : Color.white;
            view.tint = new Color(t.r, t.g, t.b, fade);
            view.Apply();
        }

        /// Test helper: put the enemy somewhere and reset it to standing.
        public void Teleport(float x, float depth)
        {
            body.x = x; body.depth = depth; body.height = 0; vx = vz = 0;
            transform.rotation = Quaternion.identity;
            if (Alive) { State = EnemyState.Chase; anim.Play(idle, true, false, true); }
            Refresh();
        }
    }
}
