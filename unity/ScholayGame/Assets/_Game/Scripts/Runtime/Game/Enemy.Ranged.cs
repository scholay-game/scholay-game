using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class Enemy
    {
        // 远程 (主创 2026-12-08: 「四种新出招，按你说的来，但那个喷射的，可以做成远程」; 怪物加难方案「四种新出招」). A few grunts
        // and elites shoot from a distance. A shooter stands, aims down its own depth line (a thin band on the floor from
        // its muzzle to as far as the shot flies; the arrow band of the charges until the aim-line decal is drawn) and
        // glints at the muzzle just before it fires. The shot (EnemyShot) flies low along that line: step off the line,
        // jump over the shot or roll through it; a precise catch (精准接招) stops it. 双印守卫 stamps instead: a red seal
        // circle under the hero, a blue one where the hero has got to a moment later, both coming down with its stamps
        // (Hazard circles); hitting it out of the wind-up takes the seals away. Co-op guests see the aim line (the enemy's
        // own warning), the shot flying and bursting (shared effects) and the seals (Hazards).
        internal enum ShotKind { Bolt, Seals }

        internal sealed class ShotSpec
        {
            public ShotKind kind;
            public float windup = .55f, recover = .6f;
            public float range, speed;      // a bolt: how far (units) and how fast (units a second) it flies; seals: how far it stamps
            public int count = 1;           // shots in one volley,
            public float gap;               // seconds apart
            public float keep;              // the distance it keeps from the hero
            public bool retreat;            // backs away from a hero closer than that (else it holds where it is)
            public bool stationary;         // never walks (固定机械臂); turns to the hero
            public bool heavy;              // knocks down
            public Vector2 muzzle;          // from its feet, facing right at scale 1 (units; measured on the attack's impact frame)
            public string fly, burst;       // FxLib clips: the shot in flight and where it bursts
            public float flyWidth, burstWidth;
            public bool floorBurst;         // the burst splashes on the floor under it (acid) instead of in the air
            public GameAudio.Cue cue;       // when it fires
            public float pitch = 1f;
        }

        /// Who shoots (by campaign enemy id) and how; BossAutopilot.Ranged.cs checks each one.
        internal static readonly Dictionary<string, ShotSpec> Shots = new Dictionary<string, ShotSpec>
        {
            // 第 2 章精英双罐喷射手：主创的建议，喷射改成远程；一串三团酸液，射程短，不往后退
            ["twintank"] = new ShotSpec { range = 6.5f, speed = 7f, count = 3, gap = .16f, keep = 4f,
                muzzle = new Vector2(1.05f, 1.18f), fly = "shot-acid", burst = "shot-acid-hit", flyWidth = .75f, burstWidth = 1.6f,
                floorBurst = true, cue = GameAudio.Cue.SkillShot, pitch = .85f },
            // 第 4 章小怪固定机械臂：原地不动，英雄走进它那条线就射
            ["armturret"] = new ShotSpec { range = 9f, speed = 10f, stationary = true,
                muzzle = new Vector2(.62f, .9f), fly = "shot-plasma", burst = "shot-plasma-hit", flyWidth = 1.1f, burstWidth = 1.3f,
                cue = GameAudio.Cue.EelCannonA },
            // 第 5 章小怪传讯机甲：离英雄 4–6 格，贴近了就往后退
            ["courier"] = new ShotSpec { range = 8f, speed = 7f, keep = 5f, retreat = true,
                muzzle = new Vector2(.31f, .52f), fly = "shot-lance", burst = "shot-lance-hit", flyWidth = 1.3f, burstWidth = 1.3f,
                cue = GameAudio.Cue.SkillMagic, pitch = 1.1f },
            // 主创 12-21 整局难度 D：第 5 章联网护目镜守卫，护目镜的天线放一道光（借传讯机甲的弹道）
            ["netguard"] = new ShotSpec { range = 7f, speed = 8f, keep = 4f,
                muzzle = new Vector2(.45f, .95f), fly = "shot-lance", burst = "shot-lance-hit", flyWidth = 1.1f, burstWidth = 1.2f,
                cue = GameAudio.Cue.SkillMagic, pitch = .95f },
            // 第 6 章精英双印守卫：红、蓝两个印章圈，和它的印一起落下
            ["twinseal"] = new ShotSpec { kind = ShotKind.Seals, windup = .9f, recover = .8f, range = 7f, keep = 4f, heavy = true },
        };

        /// Seconds between one enemy's shots (tuning key enemy.shotCooldown; each wait is ±25 %). 0: nobody shoots.
        public static float ShotCooldown = 3f;
        // a shot goes with the hero this close to its line (a turret: this close, as it cannot step onto it), from at
        // least ShotMinDx away (and past its own muzzle)
        const float ShotOnLine = .25f, TurretOnLine = .45f, ShotMinDx = 1.5f;
        const float GlintLead = .15f;   // the muzzle glints this long before the shot
        // the seals: size, the blue one's delay after the red, how far across the floor the hero may be
        const float SealRadius = 1f, SealDepth = .5f, SealSecond = .35f, SealAcross = 2.5f;

        ShotSpec shot;
        bool shooting, glinted;
        float shotCd, aimDir, volleyClock, sealLeft;
        int shotsLeft;

        /// Aiming (the wind-up) or firing a volley (the test bot times its dodge from this, AimDirection, MuzzleX and ShotSpeed).
        internal bool Aiming => shooting && shot.kind == ShotKind.Bolt && (State == EnemyState.Windup || State == EnemyState.Strike);
        internal float AimDirection => aimDir;
        internal float ShotSpeed => shot != null ? shot.speed : 0f;
        internal bool CanShoot => shot != null;
        float Perspective => visualScale * DepthBody.Scale(body.depth);
        internal float MuzzleX => body.x + aimDir * shot.muzzle.x * Perspective;
        float MuzzleHeight => body.height + shot.muzzle.y * Perspective;
        Vector3 MuzzlePoint => new Vector3(MuzzleX, DepthBody.ScreenY(body.depth) + MuzzleHeight, 0f);
        /// A turret that holds its ground (melee swings without the step forward).
        bool Rooted => shot != null && shot.stationary && ShotCooldown > 0f;

        void InitShot()
        {
            shot = !isBoss && clipPrefix != null && Shots.TryGetValue(clipPrefix, out var s) ? s : null;
            shotCd = NextShotWait() * Random.Range(.35f, .7f);   // the first one comes a little sooner
            aimDir = facing;
        }

        static float NextShotWait() => ShotCooldown * Random.Range(.75f, 1.25f);

        /// Chase, once a melee swing is out of the question: true when the shooter took over this frame (it aims or
        /// stamps, or it walks to where it shoots from).
        bool TryShoot(float dt, float dx, float dd)
        {
            if (shot == null || ShotCooldown <= 0f) return false;
            float adx = Mathf.Abs(dx), add = Mathf.Abs(dd);
            bool ready = shotCd <= 0f && adx <= shot.range - (shot.kind == ShotKind.Bolt ? .5f : 0f);
            if (shot.kind == ShotKind.Seals) ready &= add <= SealAcross;
            else ready &= add <= (shot.stationary ? TurretOnLine : ShotOnLine) && adx >= Mathf.Max(ShotMinDx, shot.muzzle.x * Perspective + .3f);
            if (ready)
            {
                if (!SlotFree()) shotCd = Random.Range(.3f, .6f);   // enough of them are at this hero already: wait a beat
                else { StartShot(); return true; }
            }
            if (shot.stationary) { anim.Play(idle); return true; }
            // keep its distance; a bolt is fired from the hero's depth line, so it lines up there
            if (adx > shot.keep + .6f || (shot.retreat && adx < shot.keep - .6f)) WalkToTarget(shot.keep, Stats.Get(Stat.MoveSpeed), dt);
            else if (shot.kind == ShotKind.Bolt && add > ShotOnLine) WalkToTarget(0f, Stats.Get(Stat.MoveSpeed), dt, true);
            else anim.Play(idle);
            return true;
        }

        internal void StartShot()
        {
            if (shot == null) return;
            shooting = true; glinted = false;
            shotCd = NextShotWait();
            aimDir = facing;
            State = EnemyState.Windup; timer = windupTotal = GearWarn(shot.windup, shot.kind == ShotKind.Seals ? "双印" : "射击", isElite);
            hitHeroes.Clear(); hitSummons.Clear(); vx = 0f;
            BeginWindup(shot.kind == ShotKind.Seals ? GameAudio.Cue.WindupSeals : GameAudio.Cue.WindupShot, shot.heavy || shot.kind == ShotKind.Seals);
            if (shot.kind == ShotKind.Seals)
            {   // the red seal under the hero now; the blue one follows (RangedTick)
                if (target) Hazard.Circle(this, target.X, target.Depth, SealRadius, SealDepth, windupTotal, attackDamage, shot.heavy, TeleRed);
                sealLeft = SealSecond;
                return;
            }
            ShowTele(AimArea(), TeleRed);
        }

        /// The line its shot will sweep: from the muzzle as far as the shot flies.
        AttackFootprint AimArea()
        {
            float from = MuzzleX, to = Mathf.Clamp(from + aimDir * shot.range, minX, maxX);
            return AttackFootprint.Forward(from, to, aimDir, EnemyShot.HalfWidth, body.depth, EnemyShot.HalfDepth, minX, maxX,
                SpriteFactory.Kind.ThreatAim);
        }

        /// Every frame the enemy acts (not frozen): the blue seal goes down where the hero is now.
        void RangedTick(float dt)
        {
            if (sealLeft <= 0f || (sealLeft -= dt) > 0f) return;
            sealLeft = 0f;
            if (!shooting || State != EnemyState.Windup || !target) return;
            Hazard.Circle(this, target.X, target.Depth, SealRadius, SealDepth, Mathf.Max(.2f, timer), attackDamage, shot.heavy, TeleBlue);
        }

        /// The wind-up: the aim line brightens (the Windup case draws it) and the muzzle glints just before the shot.
        void ShotWindup()
        {
            if (shot.kind != ShotKind.Bolt || glinted || timer > GlintLead) return;
            glinted = true;
            FxClip.Play("draw-glint", MuzzlePoint, body.SortingOrder + 7, width: .9f, share: true);
        }

        /// The wind-up is over: the stamps come down (the seals go off by themselves) or the volley starts.
        void ShotRelease()
        {
            if (shot.kind == ShotKind.Seals) { timer = .2f; return; }
            shotsLeft = shot.count; volleyClock = 0f;
            timer = (shot.count - 1) * shot.gap + .12f;
            FireOne();
        }

        /// The volley: the rest of its shots, gap seconds apart. The aim line stays up until the last one is out.
        void ShotStrike(float dt)
        {
            if (shot.kind != ShotKind.Bolt) return;
            volleyClock += dt;
            while (shotsLeft > 0 && volleyClock >= (shot.count - shotsLeft) * shot.gap) FireOne();
        }

        void FireOne()
        {
            shotsLeft--;
            EnemyShot.Fire(this, MuzzleX, body.depth, MuzzleHeight, aimDir, shot.range, shot.speed, attackDamage, shot.heavy,
                shot.fly, shot.flyWidth, shot.burst, shot.burstWidth, shot.floorBurst);
            FxClip.Play("fx-muzzle", MuzzlePoint, body.SortingOrder + 7, width: .8f, flip: aimDir < 0f, share: true);
            GameAudio.Action(shot.cue, body.x, shot.pitch);
        }
    }
}
