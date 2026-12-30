using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// One worn piece's 词条 at work (planning/地牢关卡与装备-2026-12-17.md 装备清单). Made when the piece goes on, dropped
    /// when it comes off; the hero is made afresh in every room, so what must outlast a room (赎罪券 used
    /// up, 架挡's loaded shot) is kept in the run's GearBag (RunNum). The numbers are the piece's gear.json fx, by name (N), so the desk
    /// tunes them. PlayerController.GearFx.cs hands each one the hero's events; Enemy.Gear.cs asks them before an enemy
    /// attacks and when it winds up.
    internal abstract class GearFx
    {
        internal PlayerController hero;
        internal GearItem item;
        /// The piece's quality: a 圣堂 / 堕落 传奇 reads its numbers raised (GearHoly.Scaled).
        internal string quality;
        /// A chapter rule's tier (主创 12-22: 1, 3, 5 pieces of the outfit → 1, 2, 3); its fx are that tier's numbers
        /// (GearEffects.MakeRule). 2 for everything else.
        internal int tier = 2;

        protected float N(string key, float fallback) => GearHoly.Scaled(key, item.Fx(key, fallback), quality);
        protected GearBag Bag => hero ? hero.Gear : null;
        protected static Enemy Foe(in HitEvent e) => e.target as Enemy;
        /// The hero's own blows, shots and skills (and its summons'), not statuses or effects (no chain reactions).
        protected static bool Direct(in HitEvent e) => e.procCoef > 0f;
        /// A melee blow of the hero's: K, a 近战技 or a 体术.
        protected bool Melee(in HitEvent e) => Direct(e) && SchoolGrowth.IsMelee(hero, e.source, e.move);
        /// `share` % of the hero's hardest full shot, grown as its moves are: what a piece deals by itself.
        protected int Blow(float share, bool wholeShot = true) => Mathf.Max(1, Mathf.RoundToInt(
            hero.Def.dmgMax * (wholeShot ? Mathf.Max(1, hero.Def.pellets) : 1) * share / 100f * SchoolGrowth.OfGear(hero)));
        protected Vector3 Above(Enemy e) => e.Center + Vector3.up * (e.bodyHeight * e.visualScale * .6f);

        internal virtual void On() { }
        internal virtual void Off() { if (hero) hero.Stats.RemoveSource(this); }
        internal virtual void RoomStart() { }
        internal virtual void Tick(float dt) { }
        internal virtual void Hit(in HitEvent e) { }
        internal virtual void Kill(in HitEvent e) { }
        /// A blow that got through (`tick`: a burn, poison or liquid ate at the health instead).
        internal virtual void Hurt(int damage, bool tick) { }
        internal virtual void Attacked(DamageSource source) { }
        internal virtual void Acted(ActionKind kind) { }
        /// × max health while worn (the devil's pieces take a share away).
        internal virtual float HealthScale => 1f;
        /// × the damage the hero is about to take (before a shield).
        internal virtual float Incoming(bool tick, bool liquid) => 1f;
        /// 长按 K caught a blow (PlayerController.Catch): `precise` in the first moment of the stance, else stood through.
        internal virtual void Caught(bool precise) { }
        /// What it adds to one of the hero's numbers, by name (PlayerController.GearAdds, where the names are).
        internal virtual float Adds(string key) => 0f;
        /// × the damage of the hero's own melee blows (飞轮 spun up).
        internal virtual float MeleeScale => 1f;
        /// Levels of a bullet attribute (fire, ice, shock) a lit set brings (混调).
        internal virtual int Affix(string id) => 0;
        /// At 0 HP: true to stand up instead of falling.
        internal virtual bool Rise() => false;
        internal virtual float Warning(Enemy e, string move, bool big) => 0f;

        // ---- the bullets' attribute and the shots (GearFx.Ammo.cs)
        /// × the chance a shot triggers the attribute.
        internal virtual float TriggerStep => 1f;
    }

    // ------------------------------------------------------------------ the hero's own numbers

    /// A piece that only moves numbers the hero reads by name (PlayerController.GearAdds): the six of 12-28 (gift.6, gift.7,
    /// devil.3, devil.4, c5.catch, c6.rapid) and rule.3. hp: % of max health, a devil's price; hurt: % more damage taken
    /// while a shot is charging, 蓄力's price.
    class NumbersFx : GearFx
    {
        internal override float Adds(string key) => N(key, 0f);
        internal override float HealthScale => 1f + N("hp", 0f) / 100f;
        internal override float Incoming(bool tick, bool liquid) => hero.IsChargingRanged ? 1f + N("hurt", 0f) / 100f : 1f;
    }

    /// devil.1 能量饮料: 攻速 +20%，移速 +20%；生命上限 −20%.
    sealed class EnergyDrinkFx : GearFx
    {
        internal override void On() => hero.Stats.Add(new[]
        {
            StatMod.Pct(Stat.AttackSpeed, N("aspd", 20) / 100f), StatMod.Pct(Stat.MoveSpeed, N("move", 20) / 100f),
        }, this);
        internal override float HealthScale => 1f + N("hp", -20) / 100f;
    }

    /// devil.6 赎罪券: 倒地时立刻站起（一局一次，站起来有 rise% 生命）；生命上限 −20%.
    sealed class IndulgenceFx : GearFx
    {
        internal override float HealthScale => 1f + N("hp", -20) / 100f;
        internal override bool Rise()
        {
            var bag = Bag;
            if (bag == null || bag.RunNum(item.id) > 0) return false;
            bag.SetRunNum(item.id, 1);
            hero.GearStandUp(N("rise", 30) / 100f);
            return true;
        }
    }

    /// boss.2.庄家马甲: 每房开打掷骰（1–6），这一房攻速 +lo% 到 +hi%（主创 12-21：20 到 40）（1 最少，6 最多），到下一房. Each hero who wears one
    /// rolls their own die, as every die in gear does (Random on the host).
    sealed class DealerVestFx : GearFx
    {
        bool rolled;
        internal int Roll { get; private set; }
        internal override void RoomStart() { rolled = false; Roll = 0; hero.Stats.RemoveSource(this); }
        internal override void Tick(float dt)
        {
            if (rolled) return;
            foreach (var e in Enemy.All) if (e.Alive) { Throw(Random.Range(1, 7)); return; }
        }

        internal void Throw(int roll)
        {
            rolled = true; Roll = roll;
            hero.Stats.RemoveSource(this);
            float lo = N("lo", 20), hi = N("hi", 40);
            hero.Stats.Add(new[] { StatMod.Pct(Stat.AttackSpeed, (lo + (hi - lo) * (roll - 1) / 5f) / 100f) }, this);
            // the die over the head and what it rolled, gold as 攻速
            GearSign.Show(hero.Center + Vector3.up * 1.2f, "gear-c2-dice", Color.white, roll.ToString(), new Color32(255, 224, 74, 255));
        }
    }

    // ------------------------------------------------------------------ taking less

    /// boss.6.石像护腕: 静止时受到的伤害 −25%（站住 still 秒以上，原地出手也算）.
    sealed class StoneGuardFx : GearFx
    {
        internal override float Incoming(bool tick, bool liquid) => hero.GearPlantedFor >= N("still", .3f) ? 1f - N("cut", 25) / 100f : 1f;
    }

    /// gift.2 白大褂: 灼烧、中毒（状态的持续伤害）和液体（吐出来的酸）伤害 −50%.
    sealed class LabCoatFx : GearFx
    {
        internal override float Incoming(bool tick, bool liquid) => tick || liquid ? 1f - N("cut", 50) / 100f : 1f;
    }

    /// boss.1.咒茧斗篷: 生命低于 30% 时结茧，1 秒无敌（每间房一次）.
    sealed class CocoonFx : GearFx
    {
        bool used;
        internal override void RoomStart() => used = false;
        internal override void Hurt(int damage, bool tick)
        {
            if (used || !hero.IsAlive || hero.Hp >= hero.maxHp * N("below", 30) / 100f) return;
            used = true;
            hero.GearInvulnerable(N("seconds", 1));
            // a cocoon of light round the hero for the invulnerable seconds
            FxClip.Play("prop-shield-loop", hero.Center, hero.Body.SortingOrder + 8, width: 1.6f, tint: new Color32(200, 170, 255, 255),
                seconds: N("seconds", 1), share: true);
            GameAudio.At(GameAudio.Cue.ShieldAbsorb, hero.Body.x);
        }
    }

    // ------------------------------------------------------------------ holding enemies back

    /// boss.2.遮光墨镜: 静止 1 秒后，下一次攻击伤害 +30%.
    sealed class ShadesFx : GearFx
    {
        bool armed;
        float spendAt;
        internal override void Tick(float dt)
        {
            if (spendAt > 0f && Time.time >= spendAt) { spendAt = 0f; hero.Stats.RemoveSource(this); }
            if (!armed && spendAt <= 0f && hero.GearIdleFor >= N("still", 1))
            {
                armed = true;
                hero.Stats.Add(new[] { StatMod.Pct(Stat.Damage, N("bonus", 30) / 100f) }, this);
                FxClip.Play("draw-glint", hero.Center + Vector3.up * .5f, hero.Body.SortingOrder + 9, width: .8f);
            }
        }
        internal override void Attacked(DamageSource source)
        {
            if (!armed) return;
            armed = false;
            spendAt = Time.time + .5f;   // the bonus lasts for this attack's hits
        }
    }

    // ------------------------------------------------------------------ warnings

    /// gift.1 听诊器: 精英和领主出大招前，起手多 0.5 秒（精英自己的招、首领有冷却的招）.
    sealed class StethoscopeFx : GearFx
    {
        internal override float Warning(Enemy e, string move, bool big) => big && (e.isElite || e.isBoss) ? N("early", .5f) : 0f;
    }

    // ------------------------------------------------------------------ on hit

    /// gift.5 麻醉针: 命中的敌人昏睡 1 秒（不睡首领；同一个敌人醒后 again 秒内不再睡）.
    sealed class TranquilizerFx : GearFx
    {
        internal override void Hit(in HitEvent e)
        {
            if (Direct(e) && !e.killed) Foe(e)?.GearSleep(N("sleep", 1), N("again", 4));
        }
    }

    /// boss.5.议长法袍: 击倒的敌人 30% 当场认输（每次倒地掷一次；不含首领）. Settled the frame after the hit.
    sealed class SpeakerRobeFx : GearFx
    {
        readonly List<Enemy> downed = new List<Enemy>();
        internal override void Hit(in HitEvent e)
        {
            var foe = Foe(e);
            if (Direct(e) && !e.killed && foe && !foe.isBoss && !downed.Contains(foe)) downed.Add(foe);
        }
        internal override void Tick(float dt)
        {
            if (downed.Count == 0) return;
            foreach (var foe in downed) if (foe) foe.GearSurrender(hero, N("chance", 30) / 100f);
            downed.Clear();
        }
    }

    /// boss.3.鳗皮电容 鳗鳞: 翻滚穿过敌人时，附加 2 层感电（每次翻滚每个敌人一次）.
    sealed class EelScaleFx : GearFx
    {
        readonly HashSet<Enemy> touched = new HashSet<Enemy>();
        internal override void Tick(float dt)
        {
            if (hero.State != PlayerState.Dodge) { touched.Clear(); return; }
            foreach (var e in Enemy.All)
            {
                if (!e.Alive || touched.Contains(e) || !e.Status) continue;
                if (Mathf.Abs(e.X - hero.X) > e.halfWidth * e.visualScale + .3f || Mathf.Abs(e.Depth - hero.Depth) > .45f) continue;
                touched.Add(e);
                e.Status.Apply(StatusDef.Shock, Mathf.Max(1, Mathf.RoundToInt(N("stacks", 2))), hero);
            }
        }
    }

    // ------------------------------------------------------------------ on kill

    /// boss.1.复眼护目镜: 击杀时放出 1 只小虫，追咬附近的敌人（reach 之内最近的一个，咬一口 = 武器伤害的 bite%）.
    /// 小虫还没有画：现在只看到咬中的那一下.
    sealed class CompoundEyesFx : GearFx
    {
        struct Bug { public float x, depth, at; }
        readonly List<Bug> bugs = new List<Bug>();
        internal override void Kill(in HitEvent e)
        {
            if (e.owner == (ICombatant)hero && e.target is Enemy dead) bugs.Add(new Bug { x = dead.X, depth = dead.Depth, at = Time.time + .35f });
        }
        internal override void Tick(float dt)
        {
            for (int i = bugs.Count - 1; i >= 0; i--)
            {
                if (Time.time < bugs[i].at) continue;
                var from = new Vector2(bugs[i].x, bugs[i].depth);
                bugs.RemoveAt(i);
                Enemy best = null; float bestD = N("reach", 6);
                foreach (var e in Enemy.All)
                {
                    if (!e.Alive) continue;
                    float d = Vector2.Distance(new Vector2(e.X, e.Depth), from);
                    if (d < bestD) { best = e; bestD = d; }
                }
                if (!best) continue;
                int bite = Blow(N("bite", 60), wholeShot: false);
                FxClip.Play("hit-crit", best.Center, hero.Body.SortingOrder + 8, width: .7f, tint: new Color(.6f, 1f, .5f));
                DamageSystem.Tick(best, hero, bite, Element.Life, DamageSource.Effect);
            }
        }
    }

    /// c2.fuse 导火索: 带着火、冰、电倒下的敌人，把它传给 reach 之内的敌人 (its stacks, at most `stacks`). An enemy that dies of what
    /// it was handed passes it on in turn.
    sealed class FuseFx : GearFx
    {
        static readonly StatusDef[] Carried = { StatusDef.Burn, StatusDef.Chill, StatusDef.Shock };
        struct Spark { public float x, depth; public StatusDef def; public int stacks; }
        readonly List<Spark> sparks = new List<Spark>();
        internal override void RoomStart() => sparks.Clear();
        internal override void Kill(in HitEvent e)
        {
            if (!(e.target is Enemy dead) || !dead.Status) return;
            foreach (var d in Carried)
            {
                int n = Mathf.Min(dead.Status.Stacks(d), Mathf.RoundToInt(N("stacks", 2)));
                if (n > 0) sparks.Add(new Spark { x = dead.X, depth = dead.Depth, def = d, stacks = n });
            }
        }
        internal override void Tick(float dt)
        {   // the frame after the kill, outside its hit
            if (sparks.Count == 0) return;
            var now = sparks.ToArray();
            sparks.Clear();
            float reach = N("reach", 2.5f);
            foreach (var s in now)
                foreach (var e in Enemy.All.ToArray())
                    if (e && e.Alive && e.Status && Mathf.Abs(e.X - s.x) <= reach + e.halfWidth && Mathf.Abs(e.Depth - s.depth) <= reach * .6f)
                        e.Status.Apply(s.def, s.stacks, hero);
        }
    }

    /// c4.ram 撞锤: 翻滚后的第一下近战伤害 +blow%，hold 秒内有效. One swing through several enemies is one blow.
    sealed class RamFx : GearFx
    {
        float until = -1f;
        int hitFrame = -1;
        internal bool Ready => Time.time < until || Time.frameCount == hitFrame;
        internal override void RoomStart() { until = -1f; hitFrame = -1; }
        internal override void Acted(ActionKind kind) { if (kind == ActionKind.Dodge) until = Time.time + N("hold", 3); }
        internal override float MeleeScale => Ready ? 1f + N("blow", 40) / 100f : 1f;
        internal override void Hit(in HitEvent e)
        {
            if (!Melee(e) || Time.time >= until) return;
            hitFrame = Time.frameCount;
            until = -1f;
        }
    }

    // ------------------------------------------------------------------ the room

    /// devil.2 金怀表: 每间房开头 1 秒子弹时间（第一个敌人出现时，整个画面放慢到 scale）. 代价是 D.B. 柜台押的生命上限（12-18 主创：去掉原来的「饰品格 −1」）
    /// GearBag.trinketCap 的锁只剩旧存档读得到.
    sealed class GoldWatchFx : GearFx
    {
        float left = -1f, clock, slowed;
        bool done;
        internal override void RoomStart() { done = false; clock = 0f; }
        internal override void Tick(float dt)
        {
            if (Time.timeScale <= 0f) return;   // paused: the watch waits too
            if (LanSession.Active) return;      // it slows the whole game (Time.timeScale): not in co-op
            if (left > 0f)
            {
                left -= Time.unscaledDeltaTime;
                if (left <= 0f) Restore();
                return;
            }
            if (done) return;
            clock += Time.unscaledDeltaTime;
            if (clock > 8f) { done = true; return; }   // a room with no fight in it
            bool foes = false;
            foreach (var e in Enemy.All) if (e.Alive) { foes = true; break; }
            if (!foes) return;
            done = true;
            slowed = Dev.BaseTimeScale * Mathf.Clamp(N("scale", .3f), .05f, 1f);
            Time.timeScale = slowed;
            left = N("seconds", 1);
        }
        void Restore()
        {
            left = -1f;
            if (Mathf.Approximately(Time.timeScale, slowed)) Time.timeScale = Dev.BaseTimeScale;
        }
        internal override void Off() { base.Off(); if (left > 0f) Restore(); }
    }
}
