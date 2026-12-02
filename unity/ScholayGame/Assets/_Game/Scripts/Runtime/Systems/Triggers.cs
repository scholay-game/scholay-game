using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public enum TriggerOn { Attack, Hit, Crit, Kill, Hurt, Dodge, Reload }

    public struct TriggerContext
    {
        public ICombatant owner;
        public ICombatant target;      // the enemy that was hit / killed, or the attacker that hurt the owner
        public HitEvent hit;
        public float procCoef;
    }

    /// One thing an item / talent does when its trigger fires.
    public interface IEffect
    {
        void Run(in TriggerContext ctx);
        string Describe();
    }

    /// "When (event), with (chance x proc coefficient), at most every (cooldown) s, do (effects)."
    public class TriggerDef
    {
        public TriggerOn on = TriggerOn.Hit;
        public float chance = 1f;
        public float cooldown;
        public DamageSource[] only;    // null = any attack source
        public IEffect[] effects;

        public string Describe()
        {
            string when = on switch
            {
                TriggerOn.Attack => "每次攻击", TriggerOn.Hit => "命中时", TriggerOn.Crit => "暴击时", TriggerOn.Kill => "击杀时",
                TriggerOn.Hurt => "受伤时", TriggerOn.Dodge => "闪避时", _ => "换弹时",
            };
            string c = chance < 1f ? $" {chance * 100:0}% 概率" : "";
            string cd = cooldown > 0 ? $"（冷却 {cooldown:0.##} 秒）" : "";
            var parts = new List<string>();
            if (effects != null) foreach (var e in effects) parts.Add(e.Describe());
            return $"{when}{c}{string.Join("，", parts)}{cd}";
        }
    }

    // ---------------------------------------------------------------- effects
    public class ApplyStatusEffect : IEffect
    {
        public StatusDef status; public int stacks = 1;
        public ApplyStatusEffect(StatusDef s, int n = 1) { status = s; stacks = n; }
        public void Run(in TriggerContext c) { if (c.target != null && c.target.Alive && c.target.Status) c.target.Status.Apply(status, stacks, c.owner); }
        public string Describe() => $"施加 {stacks} 层{status.name}";
    }

    /// Extra damage equal to a fraction of the triggering hit (never triggers further items).
    public class ExtraDamageEffect : IEffect
    {
        public float fraction; public Element element;
        public ExtraDamageEffect(float f, Element e = Element.None) { fraction = f; element = e; }
        public void Run(in TriggerContext c)
        {
            if (c.target == null || !c.target.Alive) return;
            int amount = Mathf.Max(1, Mathf.RoundToInt(c.hit.damage * fraction));
            DamageSystem.Tick(c.target, c.owner, amount, element, DamageSource.Effect);
        }
        public string Describe() => $"追加 {fraction * 100:0}% 伤害";
    }

    public class HealEffect : IEffect
    {
        public int amount;
        public HealEffect(int a) { amount = a; }
        public void Run(in TriggerContext c) { c.owner?.Heal(amount); }
        public string Describe() => $"回复 {amount} 生命";
    }

    public class SelfStatusEffect : IEffect
    {
        public StatusDef status; public int stacks = 1;
        public SelfStatusEffect(StatusDef s, int n = 1) { status = s; stacks = n; }
        public void Run(in TriggerContext c) { if (c.owner != null && c.owner.Status) c.owner.Status.Apply(status, stacks, c.owner); }
        public string Describe() => $"自身获得 {stacks} 层{status.name}";
    }

    public class CurrencyEffect : IEffect
    {
        public int amount;
        public CurrencyEffect(int a) { amount = a; }
        public void Run(in TriggerContext c) { RunState.For(c.owner as PlayerController)?.AddCurrency(amount); }
        public string Describe() => $"获得 {amount} 经费";
    }

    public class GaugeEffect : IEffect
    {
        public string gauge; public float amount;
        public GaugeEffect(string id, float a) { gauge = id; amount = a; }
        public void Run(in TriggerContext c) { (c.owner as IHasGauges)?.GetGauge(gauge)?.Add(amount); }
        public string Describe() => $"{gauge} +{amount:0.#}";
    }

    /// Freezes every enemy near the owner (reagent).
    public class FreezeAroundEffect : IEffect
    {
        public float radius, seconds;
        public FreezeAroundEffect(float r, float s) { radius = r; seconds = s; }
        public void Run(in TriggerContext c)
        {
            if (c.owner == null) return;
            foreach (var e in Enemy.All)
                if (e.Alive && Mathf.Abs(e.X - c.owner.X) < radius && Mathf.Abs(e.Depth - c.owner.Depth) < 1.2f) e.Status.Freeze(seconds, c.owner);
        }
        public string Describe() => $"冻结周围敌人 {seconds:0.#} 秒";
    }

    /// The live trigger list of one owner (the player's items, later talents). Listens to the event bus and
    /// applies the anti-explosion rules: chance x proc coefficient x ProcRate, per-entry internal cooldown,
    /// zero-coefficient hits (statuses, effects) never trigger anything.
    public class TriggerSet : IDisposable
    {
        class Entry { public TriggerDef def; public object source; public float readyAt; }

        readonly ICombatant owner;
        readonly List<Entry> entries = new List<Entry>();
        readonly System.Random rng;
        public int Fired { get; private set; }

        public TriggerSet(ICombatant owner, int seed = 0)
        {
            this.owner = owner;
            rng = seed != 0 ? new System.Random(seed) : new System.Random();
            CombatEvents.Hit += OnHit;
            CombatEvents.Killed += OnKill;
            CombatEvents.Attacked += OnAttack;
            CombatEvents.Hurt += OnHurt;
            CombatEvents.Acted += OnAct;
        }

        public void Dispose()
        {
            CombatEvents.Hit -= OnHit;
            CombatEvents.Killed -= OnKill;
            CombatEvents.Attacked -= OnAttack;
            CombatEvents.Hurt -= OnHurt;
            CombatEvents.Acted -= OnAct;
        }

        public void Add(TriggerDef d, object source) { if (d != null) entries.Add(new Entry { def = d, source = source }); }
        public void Add(IEnumerable<TriggerDef> list, object source) { if (list != null) foreach (var d in list) Add(d, source); }
        public void RemoveSource(object source) { entries.RemoveAll(e => ReferenceEquals(e.source, source)); }
        public int Count => entries.Count;

        bool SourceOk(TriggerDef d, DamageSource s) => d.only == null || Array.IndexOf(d.only, s) >= 0;

        void OnHit(HitEvent e)
        {
            if (!ReferenceEquals(e.owner, owner) || e.procCoef <= 0f) return;
            var ctx = new TriggerContext { owner = owner, target = e.target, hit = e, procCoef = e.procCoef };
            foreach (var en in entries.ToArray())
                if ((en.def.on == TriggerOn.Hit || (en.def.on == TriggerOn.Crit && e.crit)) && SourceOk(en.def, e.source)) Try(en, ctx);
        }

        void OnKill(HitEvent e)
        {
            if (!ReferenceEquals(e.owner, owner)) return;
            float coef = e.procCoef > 0 ? e.procCoef : 1f;   // a kill by a burn tick still counts as the owner's kill
            var ctx = new TriggerContext { owner = owner, target = e.target, hit = e, procCoef = coef };
            foreach (var en in entries.ToArray()) if (en.def.on == TriggerOn.Kill) Try(en, ctx);
        }

        void OnAttack(AttackEvent e)
        {
            if (!ReferenceEquals(e.owner, owner) || e.procCoef <= 0f) return;
            var ctx = new TriggerContext { owner = owner, procCoef = e.procCoef };
            foreach (var en in entries.ToArray()) if (en.def.on == TriggerOn.Attack && SourceOk(en.def, e.source)) Try(en, ctx);
        }

        void OnHurt(HurtEvent e)
        {
            if (!ReferenceEquals(e.victim, owner)) return;
            var ctx = new TriggerContext { owner = owner, target = e.attacker, procCoef = 1f };
            foreach (var en in entries.ToArray()) if (en.def.on == TriggerOn.Hurt) Try(en, ctx);
        }

        void OnAct(ActionEvent e)
        {
            if (!ReferenceEquals(e.actor, owner)) return;
            var on = e.kind == ActionKind.Dodge ? TriggerOn.Dodge : e.kind == ActionKind.Reload ? TriggerOn.Reload : (TriggerOn)(-1);
            var ctx = new TriggerContext { owner = owner, procCoef = 1f };
            foreach (var en in entries.ToArray()) if (en.def.on == on) Try(en, ctx);
        }

        void Try(Entry en, in TriggerContext ctx)
        {
            if (Time.time < en.readyAt) return;
            float p = en.def.chance * ctx.procCoef * owner.Stats.Get(Stat.ProcRate);
            if (p < 1f && rng.NextDouble() >= p) return;
            en.readyAt = Time.time + en.def.cooldown;
            Fired++;
            if (en.def.effects != null) foreach (var fx in en.def.effects) fx.Run(ctx);
        }
    }
}
