using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class Enemy
    {
        // 钩人 (主创 2026-12-08: 「小怪加招 可以」; 怪物加难方案第 9 条: 二周目起，前两章小怪各加一招). From the second
        // playthrough on (ExtraMovesFrom) 拖索机 steps onto the hero's depth line a few strides away, raises the hook on its
        // crane with a band marked along the floor, and throws it down the line: the cable lashes out, the hook catches the
        // first hero on the line and drags them back to the front of the truck, where the crowd is. Step off the line, jump
        // over the hook or roll through it; a precise catch (精准接招) stops it. A hero who keeps acting (霸体, 硬扛) is not
        // dragged. The hook is an EnemyShot that does not burst; co-op guests see the band (the enemy's own warning), the
        // cable and the bite (shared effects) and the hero sliding (its position).
        internal sealed class HookSpec
        {
            public float windup = .6f, range = 6.5f, speed = 20f, recover = .8f;
            public float minDx = 2.2f;      // the hero at least this far along the floor
            public float share = .6f;       // of its attack damage the hook does
            public float stop = .9f;        // the dragged hero ends up this far in front of its body
            public Vector2 tip;             // the hook on the crane, from its feet, facing right at scale 1 (units; impact frame)
        }

        /// Who throws a hook (by campaign enemy id); BossAutopilot.ExtraMoves.cs checks each one.
        internal static readonly Dictionary<string, HookSpec> Hooks = new Dictionary<string, HookSpec>
        {
            // 第 1 章小怪拖索机：刺猬坐在履带车里，车顶卷盘牵着一枚重钩
            ["tether"] = new HookSpec { tip = new Vector2(.97f, 1.09f) },
            // 主创 12-21 整局难度 D：第 1 章精英双索机也钩人
            ["twintether"] = new HookSpec { tip = new Vector2(1f, 1.15f) },
        };

        /// Seconds between one enemy's hooks (tuning key enemy.hookCooldown; each wait is ±25 %). 0: nobody hooks.
        public static float HookCooldown = 5f;
        // within HookLineUp of the hero's depth line it first steps onto it (keeping its distance), and throws within HookOnLine
        const float HookLineUp = 1.2f, HookOnLine = .25f;
        const float HookFollowUpWait = .3f;   // after dragging a hero in, it swings this soon (the hero blinks for 1 s first)

        HookSpec hook;
        bool hooking, hookLanded;
        float hookCd;

        /// Raising the hook or throwing it (the test bot times its dodge from this, HookFrom and HookSpeed).
        internal bool Hooking => hooking && (State == EnemyState.Windup || State == EnemyState.Strike);
        internal bool CanHook => hook != null;
        internal float HookSpeed => hook != null ? hook.speed : 0f;
        float HookScale => visualScale * DepthBody.Scale(body.depth);
        /// Where the hook leaves the crane, along the floor.
        internal float HookFrom => body.x + facing * hook.tip.x * HookScale;
        /// The hero it dragged in this throw (for the checks).
        internal bool HookLanded => hookLanded;

        void InitHook()
        {
            hook = ExtraMoves && clipPrefix != null && Hooks.TryGetValue(clipPrefix, out var s) ? s : null;
            hookCd = NextHookWait() * Random.Range(.35f, .7f);   // the first one comes a little sooner
        }

        static float NextHookWait() => HookCooldown * Random.Range(.75f, 1.25f);

        /// Chase, once a melee swing is out of the question: true when the hook took over this frame (it raises the hook,
        /// or it steps onto the hero's depth line first).
        bool TryHook(float dt, float dx, float dd)
        {
            if (hook == null || HookCooldown <= 0f || hookCd > 0f) return false;
            float adx = Mathf.Abs(dx), add = Mathf.Abs(dd);
            if (adx < hook.minDx || adx > hook.range - .5f || add > HookLineUp) return false;
            if (add > HookOnLine) { WalkToTarget(0f, Stats.Get(Stat.MoveSpeed), dt, true); return true; }
            if (!SlotFree()) { hookCd = Random.Range(.3f, .6f); return false; }
            StartHook();
            return true;
        }

        internal void StartHook()
        {
            if (hook == null) return;
            hooking = true; hookLanded = false;
            hookCd = NextHookWait();
            State = EnemyState.Windup; timer = windupTotal = GearWarn(hook.windup, "钩人", isElite);
            hitHeroes.Clear(); hitSummons.Clear(); vx = 0f;
            float from = HookFrom, to = Mathf.Clamp(from + facing * hook.range, minX, maxX);
            ShowTele(AttackFootprint.Forward(from, to, facing, EnemyShot.HalfWidth, body.depth, EnemyShot.HalfDepth, minX, maxX), TeleRed);
            BeginWindup(GameAudio.Cue.WindupHook, false);
        }

        /// The wind-up is over: the hook flies down the line and the cable lashes out after it (as far as the hero stood).
        void HookThrow()
        {
            HideTele();
            float scale = HookScale, from = HookFrom, height = body.height + hook.tip.y * scale;
            EnemyShot.Fire(this, from, body.depth, height, facing, hook.range, hook.speed, Mathf.Max(1, Mathf.RoundToInt(attackDamage * hook.share)),
                false, null, 0f, "hook-bite", 1f, false, true);
            float reach = target ? Mathf.Clamp(Mathf.Abs(target.X - from) + .5f, 2f, hook.range) : hook.range;
            FxClip.Play("hook-lash", new Vector3(from, DepthBody.ScreenY(body.depth) + height, 0f), body.SortingOrder + 2, width: reach,
                flip: facing < 0f, squash: .5f, share: true);
            GameAudio.Action(GameAudio.Cue.SwingHeavy, body.x, 1.25f);
            timer = hook.range / hook.speed + .3f;   // it holds the throw while the hook is out and the hero comes in
        }

        /// The hook has just hurt this hero (EnemyShot): it is dragged in to the front of the truck.
        internal void HookCaught(PlayerController hero)
        {
            if (!hooking || !hero) return;
            float to = Mathf.Clamp(body.x + facing * (halfWidth + hook.stop), minX, maxX);
            if (!hero.Yank(to)) return;
            hookLanded = true;
            GameAudio.Action(GameAudio.Cue.HookBite, hero.X);
        }

        /// The wait before its next swing, once it recovers: soon after dragging a hero in.
        float AfterHook(float wait) => hooking && hookLanded ? HookFollowUpWait : wait;

        void EndHook() { hooking = false; hookLanded = false; }
    }
}
