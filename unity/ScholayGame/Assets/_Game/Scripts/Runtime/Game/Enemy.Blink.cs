using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class Enemy
    {
        // 闪现 (主创 2026-12-08: 「四种新出招，按你说的来」; 怪物加难方案「四种新出招」). Two campaign enemies blink.
        // 预判机甲 fades out where it stands; a violet landing circle lights up where the hero will be BlinkSpec.lead
        // seconds on and follows the hero for BlinkSpec.track seconds. Then the circle locks (red, it follows no more), the
        // predictor comes out of it and BlinkSpec.strike seconds later slams the whole circle (a knock-down). 自主守门者
        // opens a door behind the hero instead (in front of them where a wall is in the way): a violet band from the door to
        // the hero follows them, locks, and it steps out of the door swinging at their back. Dodge: leave the circle or the
        // band once it locks, roll, or hit the enemy as it comes out (in its last WindupArmor seconds a light hit no longer
        // stops it, and an elite needs its poise broken); afterwards it stands a while. While it is gone it cannot be hit or
        // picked as a target (Alive is false) but the room still counts it (Living). Co-op guests see the flashes and the
        // door (shared effects), the circle (its own warning) and the fade (the tint in its actor frame); a guest does not
        // slide an actor that jumps more than 3 units. An elite's aura stays at its feet while it is gone, under the warning.
        internal enum BlinkKind { Predict, Behind }

        internal sealed class BlinkSpec
        {
            public BlinkKind kind;
            public float vanish = .3f;      // fading out where it stands (a hit that flinches it stops the blink)
            public float track = .45f;      // gone: the warning follows the hero
            public float strike = .45f;     // locked: it is back, winding up
            public float recover = .7f;
            public float minDx = 2f, maxDx = 8f;   // blinks at a hero this far away along the floor
            public float lead = .45f;       // Predict: aims where the hero will be this many seconds on
            public float radius = 1.1f, halfDepth = .5f;   // Predict: the circle
            public float behind = 1.3f;     // Behind: the door this far behind the hero
            public float reach = 1.6f;      // Behind: its swing from the door
        }

        /// Who blinks (by campaign enemy id) and how; BossAutopilot.Blink.cs checks each one.
        internal static readonly Dictionary<string, BlinkSpec> Blinks = new Dictionary<string, BlinkSpec>
        {
            // 第 4 章精英预判机甲：名字就是预判，落点圈落在英雄 0.45 秒后会到的地方
            ["predictor"] = new BlinkSpec { kind = BlinkKind.Predict },
            // 第 6 章小怪自主守门者：钥匙杖开门，门开在英雄身后
            ["doorkeeper"] = new BlinkSpec { kind = BlinkKind.Behind, strike = .4f },
            // 主创 12-21 整局难度 D：第 3 章盲鱼群在水泡里一闪，落到英雄要到的地方
            ["blindfish"] = new BlinkSpec { kind = BlinkKind.Predict },
        };

        /// Seconds between one enemy's blinks (tuning key enemy.blinkCooldown; each wait is ±25 %). 0: nobody blinks.
        public static float BlinkCooldown = 5f;
        const float BlinkWallGap = .3f, BlinkDoorHalfDepth = .45f, HeroTopSpeed = 8f;

        enum BlinkPhase { Vanish, Gone, Locked }

        BlinkSpec blink;
        bool blinking;
        BlinkPhase blinkPhase;
        float blinkCd, blinkClock, blinkAlpha = 1f, blinkDir = 1f;
        Vector2 blinkAim, heroSeen, heroVelocity;
        FxParticle door;

        internal bool PastEnds => kit is { PastEnds: true };
        /// Blinked out: it cannot be hit or targeted (Alive), the room still counts it (Living).
        internal bool Vanished => blinking && blinkPhase == BlinkPhase.Gone || kit is { OffStage: true };
        /// Blinking from its first fade to its strike (the test bot reads its warning as any other: markedArea and timer).
        internal bool Blinking => blinking && (State == EnemyState.Windup || State == EnemyState.Strike);
        /// Back where its warning locked, winding up its strike.
        internal bool BlinkLocked => blinking && blinkPhase == BlinkPhase.Locked && State == EnemyState.Windup;
        internal bool CanBlink => blink != null;
        internal Vector2 BlinkAim => blinkAim;
        float BlinkFlashWidth => Mathf.Max(1.4f, halfWidth * 3f);

        void InitBlink()
        {
            blink = !isBoss && clipPrefix != null && Blinks.TryGetValue(clipPrefix, out var b) ? b : null;
            blinkCd = NextBlinkWait() * Random.Range(.35f, .7f);   // the first one comes a little sooner
        }

        static float NextBlinkWait() => BlinkCooldown * Random.Range(.75f, 1.25f);

        /// Chase, once a melee swing is out of the question: true when it blinked this frame.
        bool TryBlink(float dx)
        {
            if (blink == null || BlinkCooldown <= 0f || blinkCd > 0f) return false;
            float adx = Mathf.Abs(dx);
            if (adx < blink.minDx || adx > blink.maxDx) return false;
            if (!SlotFree()) { blinkCd = Random.Range(.3f, .6f); return false; }   // enough of them are at this hero already
            StartBlink();
            return true;
        }

        internal void StartBlink()
        {
            if (blink == null) return;
            blinking = true; blinkPhase = BlinkPhase.Vanish; blinkClock = blink.vanish;
            blinkCd = NextBlinkWait();
            State = EnemyState.Windup; timer = windupTotal = blink.vanish + blink.track + blink.strike;   // timer: until it strikes
            hitHeroes.Clear(); hitSummons.Clear(); vx = 0f;
            if (target) { heroSeen = new Vector2(target.X, target.Depth); heroVelocity = Vector2.zero; }
            blinkAim = new Vector2(body.x, body.depth);
            FxClip.Play("blink-out", body.GroundPoint, body.SortingOrder + 6, width: BlinkFlashWidth, share: true);
            GameAudio.Action(GameAudio.Cue.EnemySpawn, body.x, 1.35f);
            BeginWindup(null, true);   // its sound comes with the rift
            rifted = false;
        }

        /// The rift opens where it will come out this long before it does, and the spot is fixed from then on.
        internal const float RiftLead = .3f;
        bool rifted;
        /// For checks: where the rift opened (the spot it came out at).
        internal Vector2 RiftAt { get; private set; }
        /// The rift is open: the spot it comes out at is fixed.
        internal bool Rifted => blinking && rifted;

        /// The wind-up: fade out, gone (the warning follows the hero), back (the warning locked).
        void BlinkWindup(float dt)
        {
            timer -= dt; blinkClock -= dt;
            SeeHero(dt);
            switch (blinkPhase)
            {
                case BlinkPhase.Vanish:
                    anim.Hold(attack, 0);
                    blinkAlpha = Mathf.Clamp01(blinkClock / blink.vanish);
                    if (blinkClock > 0f) return;
                    blinkPhase = BlinkPhase.Gone; blinkClock += blink.track; blinkAlpha = 0f;
                    Aim();
                    ShowTele(BlinkArea(), TeleViolet);
                    return;
                case BlinkPhase.Gone:
                    if (blinkClock > RiftLead) Aim();
                    else if (!rifted)
                    {   // 0.3 s before it comes out: a rift opens on the spot, which follows the hero no more
                        rifted = true; RiftAt = blinkAim;
                        var spot = new Vector3(blinkAim.x, DepthBody.ScreenY(blinkAim.y), 0f);
                        if (blink.kind == BlinkKind.Behind)   // the doorkeeper's door opens now and stays through its swing
                            door = FxClip.Play("void-rift", spot + Vector3.up * bodyHeight * visualScale * .5f, body.SortingOrder - 1,
                                width: Mathf.Max(1f, halfWidth * 2.2f), loop: true, duration: blinkClock + blink.strike + .3f, fade: .2f, share: true);
                        else FxClip.Play("void-rift", spot + Vector3.up * .4f, body.SortingOrder - 1, width: blink.radius * 1.6f,
                            loop: true, duration: blinkClock + .15f, fade: .15f, share: true);
                        BeginWindupSound(GameAudio.Cue.WindupBlink);
                    }
                    markedArea = BlinkArea();
                    markedArea.Draw(tele, warningColor, 1f - Mathf.Clamp01(blinkClock / blink.track));
                    if (blinkClock > 0f) return;
                    // locked: it comes out under the warning, facing the hero, and winds up
                    blinkPhase = BlinkPhase.Locked; blinkClock += blink.strike; blinkAlpha = 1f;
                    facing = blink.kind == BlinkKind.Behind ? blinkDir : target && Mathf.Abs(target.X - body.x) > .05f ? Mathf.Sign(target.X - body.x) : facing;
                    ShowTele(BlinkArea(), TeleRed);
                    FxClip.Play("blink-out", body.GroundPoint, body.SortingOrder + 6, width: BlinkFlashWidth, share: true);
                    return;
                default:
                    anim.Hold(attack, WindupFrame(attack, 1f - Mathf.Clamp01(blinkClock / blink.strike)));
                    markedArea.Draw(tele, warningColor, 1f - Mathf.Clamp01(blinkClock / blink.strike));
                    if (timer > 0f) return;
                    State = EnemyState.Strike; timer = .14f;
                    if (blink.kind == BlinkKind.Predict)
                    {
                        GameAudio.Action(GameAudio.Cue.GroundSlam, body.x, .9f);
                        GameFeel.Shake(.12f, .1f);
                        FxClip.Play("boss-shockwave", new Vector3(markedArea.X, DepthBody.ScreenY(markedArea.Depth), 0f), body.SortingOrder - 1,
                            width: blink.radius * 2.4f, tint: TeleViolet, share: true);
                    }
                    else GameAudio.Action(GameAudio.Cue.SwingHeavy, body.x, .95f);
                    BlinkStrike();
                    return;
            }
        }

        /// One frame of the strike: the whole locked warning hits (a knock-down).
        void BlinkStrike()
        {
            markedArea.Draw(tele, warningColor, 1f, true);
            StrikeArea(markedArea, attackDamage, true, blink.kind == BlinkKind.Behind ? blinkDir : 0f, hitHeroes, hitSummons);
        }

        /// Where the hero is heading (smoothed, at most a running hero's speed).
        void SeeHero(float dt)
        {
            if (!target) return;
            var now = new Vector2(target.X, target.Depth);
            var v = Vector2.ClampMagnitude((now - heroSeen) / Mathf.Max(dt, 1e-4f), HeroTopSpeed);
            heroVelocity = Vector2.Lerp(heroVelocity, v, 1f - Mathf.Exp(-dt * 12f));
            heroSeen = now;
        }

        /// Gone: the warning follows the hero, and the enemy waits under it.
        void Aim()
        {
            if (target && LanWorld.Available(target))
            {
                if (blink.kind == BlinkKind.Predict) blinkAim = heroSeen + heroVelocity * blink.lead;
                else
                {   // behind the hero; in front of them where a wall is in the way
                    float back = -(target.Facing != 0f ? Mathf.Sign(target.Facing) : 1f);
                    float x = target.X + back * blink.behind;
                    if (x < minX + BlinkWallGap || x > maxX - BlinkWallGap) x = target.X - back * blink.behind;
                    blinkAim = new Vector2(x, target.Depth);
                    blinkDir = Mathf.Sign(target.X - x);
                }
            }
            blinkAim = new Vector2(Mathf.Clamp(blinkAim.x, minX, maxX), Mathf.Clamp(blinkAim.y, DepthBody.MinDepth, DepthBody.MaxDepth));
            body.x = blinkAim.x; body.depth = blinkAim.y;
        }

        /// The warning: the predictor's circle, or the doorkeeper's swing from the door at the hero.
        AttackFootprint BlinkArea() => blink.kind == BlinkKind.Predict
            ? new AttackFootprint(blinkAim.x, blinkAim.y, blink.radius, blink.halfDepth, SpriteFactory.Kind.ThreatEllipse)
            : AttackFootprint.Forward(blinkAim.x, blinkAim.x, blinkDir, blink.reach, blinkAim.y, BlinkDoorHalfDepth, minX, maxX);

        /// A cancelled blink (hit out of it, put somewhere by a test) or a finished one: back in sight, the door shut.
        void EndBlink()
        {
            if (!blinking) return;
            blinking = false; blinkAlpha = 1f;
            if (door) { Destroy(door.gameObject); door = null; }
        }
    }
}
