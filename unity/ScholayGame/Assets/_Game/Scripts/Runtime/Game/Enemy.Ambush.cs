using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class Enemy
    {
        // 绕后偷袭 (主创 2026-12-08: 「四种新出招，按你说的来」; 怪物加难方案「四种新出招」). 拟色伏击机甲 stops a moment and
        // fades into its camouflage: its shadow on the floor, a faint flicker and the crackle of its cloak are all that is
        // left. Cloaked it walks round the hero at AmbushSpec.speed times its pace, wide of them, to AmbushSpec.behind behind
        // their back (in front of them where a wall is in the way), for at most AmbushSpec.circle seconds. There a bell
        // rings, the cloak drops and it winds up AmbushSpec.windup seconds with its lunge marked on the floor. Into the hero's
        // back the lunge does AmbushSpec.backBonus times its damage and knocks them down; from the front it is a plain hit. A
        // hero who keeps turning to face it is never got from behind: when its time runs out it comes out where it is and
        // lunges if the hero is in reach, else it only shows itself. Counter: hit it while it is cloaked (it shows, stunned
        // at least AmbushSpec.exposed seconds), watch its shadow, turn round at the bell and catch or dodge the lunge.
        // Cloaked it can be hit and picked as a target like any enemy. Co-op guests see the fade (the tint in its actor
        // frame), the crackle and the pulse (shared effects) and the lunge (its own warning), and hear the bell (a host
        // action).
        internal sealed class AmbushSpec
        {
            public float cloak = .35f;      // standing, fading into its camouflage
            public float circle = 3f;       // cloaked, on its way round: at most this long
            public float speed = 1.4f;      // times its walking pace while cloaked
            public float behind = 1.3f;     // it comes out this far behind the hero
            public float swing = 1f;        // passing the hero, it keeps this far off their depth line
            public float windup = .5f;      // out, its lunge marked
            public float step = .6f, reach = 1.15f;   // the lunge: a step this long, then its reach (times its size)
            public float recover = .7f;
            public float backBonus = 1.5f;  // into the hero's back: this many times its damage, and a knock-down
            public float exposed = .6f;     // hit while cloaked: stunned at least this long
            public float minDx = 2.5f, maxDx = 4.5f;   // it cloaks with the hero this far away along the floor
        }

        /// Who ambushes (by campaign enemy id) and how; BossAutopilot.Ambush.cs checks each one.
        internal static readonly Dictionary<string, AmbushSpec> Ambushes = new Dictionary<string, AmbushSpec>
        {
            // 第 3 章小怪拟色伏击机甲：图鉴里就是迷彩伏击
            ["camomech"] = new AmbushSpec(),
            // 主创 12-21 整局难度 D：第 2 章清洗工也会隐身绕背
            ["scrubber"] = new AmbushSpec(),
        };

        /// Seconds between one enemy's ambushes (tuning key enemy.ambushCooldown; each wait is ±25 %). 0: nobody ambushes.
        public static float AmbushCooldown = 6f;
        // cloaked it shows at CloakAlpha (± CloakFlicker); in place within AmbushThere of its spot and AmbushOnLine of the
        // hero's line; level with the hero (within AmbushLevel) it turns back onto their line; at the end of its time it
        // lunges at a hero within AmbushLineReach of its line; it goes for the hero's other side once they have kept their
        // back there AmbushTurn seconds
        const float CloakAlpha = .14f, CloakFlicker = .05f, AmbushThere = .25f, AmbushOnLine = .15f, AmbushLevel = .05f,
                    AmbushLineReach = .35f, AmbushTurn = .3f;

        enum AmbushPhase { Cloak, Circle, Out }

        AmbushSpec ambush;
        bool ambushing, ambushBack;
        AmbushPhase ambushPhase;
        float ambushCd, ambushClock, cloakAlpha = 1f, swingSide = 1f, backSide = -1f, turnClock;
        int ambushDamage;
        PlayerController prey;
        FxParticle crackle;

        /// Cloaked: fading out or on its way round the hero (a hit still lands on it, and shows it).
        internal bool Cloaked => ambushing && ambushPhase != AmbushPhase.Out;
        /// Standing, fading into its camouflage.
        internal bool Fading => ambushing && ambushPhase == AmbushPhase.Cloak;
        /// Out at the hero, winding up or lunging (the test bot reads its warning as any other: markedArea and timer).
        internal bool AmbushOut => ambushing && ambushPhase == AmbushPhase.Out && (State == EnemyState.Windup || State == EnemyState.Strike);
        /// Its last lunge went into the hero's back.
        internal bool AmbushedBack => ambushBack;
        internal bool CanAmbush => ambush != null;
        float CloakWidth => Mathf.Max(1.3f, halfWidth * 2.6f);
        /// What a swing or lunge does: an ambush lunge into the hero's back more than a plain swing.
        int StrikeDamage => ambushing ? ambushDamage : attackDamage;

        void InitAmbush()
        {
            ambush = !isBoss && clipPrefix != null && Ambushes.TryGetValue(clipPrefix, out var a) ? a : null;
            ambushCd = NextAmbushWait() * Random.Range(.35f, .7f);   // the first one comes a little sooner
        }

        static float NextAmbushWait() => AmbushCooldown * Random.Range(.75f, 1.25f);

        /// Chase, once a melee swing is out of the question: true when it started to cloak this frame. Cloaking takes no
        /// attack slot; coming out does (SlotFree).
        bool TryAmbush(float dx)
        {
            if (ambush == null || AmbushCooldown <= 0f || ambushCd > 0f) return false;
            float adx = Mathf.Abs(dx);
            if (adx < ambush.minDx || adx > ambush.maxDx) return false;
            StartAmbush();
            return true;
        }

        internal void StartAmbush()
        {
            if (ambush == null || !target) return;
            ambushing = true; ambushPhase = AmbushPhase.Cloak; ambushClock = ambush.cloak; ambushBack = false;
            ambushCd = NextAmbushWait();
            prey = target; vx = 0f;
            backSide = HeroBack(); turnClock = 0f;
            float off = body.depth - prey.Depth;   // it passes the hero on its own side of them, or where there is more room
            swingSide = Mathf.Abs(off) > .1f ? Mathf.Sign(off) : prey.Depth - DepthBody.MinDepth > DepthBody.MaxDepth - prey.Depth ? -1f : 1f;
            if (crackle) Destroy(crackle.gameObject);
            crackle = FxClip.Play("cloak-crackle", Center, body.SortingOrder + 1, width: CloakWidth, loop: true, follow: transform, share: true);
        }

        /// Chase while it ambushes: fade into the camouflage, walk round the hero cloaked, come out at their back.
        void AmbushCircle(float dt)
        {
            if (AiPaused || !prey || !prey.IsAlive || !LanWorld.Available(prey)) { EndAmbush(true); anim.Play(idle); return; }
            target = prey;   // it keeps to its hero (Update picks the nearest one while it chases)
            ambushClock -= dt;
            if (ambushPhase == AmbushPhase.Cloak)
            {
                anim.Play(idle);
                cloakAlpha = Mathf.Lerp(CloakAlpha, 1f, Mathf.Clamp01(ambushClock / ambush.cloak));
                if (ambushClock <= 0f) { ambushPhase = AmbushPhase.Circle; ambushClock += ambush.circle; }
                return;
            }
            cloakAlpha = CloakAlpha + CloakFlicker * Mathf.Sin(Time.time * 9f + walkOrder);
            // its spot: behind the hero (a turn of theirs counts once they have kept it AmbushTurn seconds), in front of them
            // where a wall is in the way; until it is level with them it keeps wide of them, then turns back onto their line
            if (HeroBack() == backSide) turnClock = 0f;
            else if ((turnClock += dt) >= AmbushTurn) { backSide = -backSide; turnClock = 0f; }
            float spot = prey.X + backSide * ambush.behind;
            if (spot < minX + BlinkWallGap || spot > maxX - BlinkWallGap) spot = prey.X - backSide * ambush.behind;
            bool past = (body.x - prey.X) * Mathf.Sign(spot - prey.X) > -AmbushLevel;
            float aimDepth = prey.Depth;
            if (!past)
            {
                aimDepth = prey.Depth + swingSide * ambush.swing;
                if (aimDepth < DepthBody.MinDepth || aimDepth > DepthBody.MaxDepth) { swingSide = -swingSide; aimDepth = prey.Depth + swingSide * ambush.swing; }
                aimDepth = Mathf.Clamp(aimDepth, DepthBody.MinDepth, DepthBody.MaxDepth);
            }
            float pace = Stats.Get(Stat.MoveSpeed) * ambush.speed, x = body.x, depth = body.depth;
            body.x = Mathf.MoveTowards(x, spot, moveSpeed * pace * dt);
            body.depth = Mathf.MoveTowards(depth, aimDepth, depthSpeed * pace * dt);
            if (Mathf.Abs(body.x - x) > .001f) facing = Mathf.Sign(body.x - x);
            anim.Play(Mathf.Abs(body.x - x) + Mathf.Abs(body.depth - depth) > .01f * dt ? move : idle);
            bool there = past && Mathf.Abs(body.x - spot) < AmbushThere && Mathf.Abs(body.depth - prey.Depth) < AmbushOnLine;
            if (there && SlotFree()) { ComeOut(); return; }   // in place: out, unless enough of them are at this hero already
            if (ambushClock > 0f) return;
            // its time is up: it lunges from where it is if the hero is in reach, else it only shows itself
            if (Mathf.Abs(prey.X - body.x) <= ambush.step + ambush.reach * visualScale &&
                Mathf.Abs(prey.Depth - body.depth) <= AmbushLineReach && SlotFree()) ComeOut();
            else { EndAmbush(true); anim.Play(idle); }
        }

        /// Which side of the hero their back is on.
        float HeroBack() => -(prey.Facing != 0f ? Mathf.Sign(prey.Facing) : 1f);

        /// The bell, the cloak drops, the lunge is marked.
        void ComeOut()
        {
            ambushPhase = AmbushPhase.Out; cloakAlpha = 1f;
            DropCloak();
            if (Mathf.Abs(prey.X - body.x) > .05f) facing = Mathf.Sign(prey.X - body.x);
            GameAudio.Action(GameAudio.Cue.AmbushBell, body.x);
            State = EnemyState.Windup; timer = windupTotal = GearWarn(ambush.windup, "绕后偷袭", isElite);
            hitHeroes.Clear(); hitSummons.Clear(); vx = 0f;
            // the claw crescent: its thick arc lies ahead of it, under the hero's back
            WarnForward(ambush.step, .14f, ambush.reach * visualScale, .42f, TeleRed, SpriteFactory.Kind.ThreatCrescent);
            BeginWindup(null, true);   // the bell is its wind-up sound; the flash comes as with any other
        }

        /// The crackle stops in an electric pulse.
        void DropCloak()
        {
            if (crackle) { Destroy(crackle.gameObject); crackle = null; }
            FxClip.Play("cloak-off", Center, body.SortingOrder + 6, width: CloakWidth * 1.4f, share: true);
        }

        /// The end of its wind-up: the lunge goes. Into the hero's back (the hero faces the way it lunges) it hits harder
        /// and knocks them down; the strike itself is the plain swing's (StrikeForward with StrikeDamage).
        void AmbushLunge()
        {
            ambushBack = prey && prey.Facing != 0f && Mathf.Sign(prey.Facing) == facing;
            ambushDamage = ambushBack ? Mathf.RoundToInt(attackDamage * ambush.backBonus) : attackDamage;
            timer = .14f;
            GameAudio.Action(ambushBack ? GameAudio.Cue.SwingHeavy : GameAudio.Cue.EnemySwipe, body.x);
        }

        /// Hit while it was cloaked (TakeHit drops the cloak first): its flinch lasts at least AmbushSpec.exposed seconds,
        /// stars over its head.
        void Exposed()
        {
            if (State != EnemyState.Stun || ambush == null) return;
            timer = Mathf.Max(timer, ambush.exposed);
            FxClip.Play("stun-stars", body.GroundPoint + Vector3.up * bodyHeight * 1.2f, body.SortingOrder + 6, width: 1.1f,
                loop: true, duration: timer + .1f, fade: .2f, follow: transform, share: true);
        }

        /// The ambush is over (its lunge done, a hit, a cancel, given up): back in sight. drop: still cloaked, the cloak goes
        /// with its pulse (else the crackle just stops).
        void EndAmbush(bool drop = false)
        {
            if (!ambushing) return;
            if (drop && Cloaked) DropCloak();
            else if (crackle) { Destroy(crackle.gameObject); crackle = null; }
            ambushing = false; cloakAlpha = 1f;
        }
    }
}
