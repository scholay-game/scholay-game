using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public enum MaxStackEffect { None, Freeze, Detonate }

    /// A status / element effect with stacks (SYSTEMS.md: 元素与状态). Pure data; StatusHost runs it.
    public class StatusDef
    {
        public string id, name;
        public Color color = Color.white;
        public Element element;
        public int maxStacks = 5;
        public int pips = 5;                     // at most this many stacks shown over the head
        public float duration = 4f;              // refreshed on every application
        public float tickInterval;               // 0 = no ticks
        public float tickPerStack;               // damage per stack per tick (negative = heal)
        public StatMod[] perStack;               // multiplied by the stack count
        public ActorFlag flags;                  // while active
        public MaxStackEffect onMax;
        public float onMaxValue;                 // freeze seconds, or detonation damage per stack
        public Color tint = Color.white;         // body tint while active (white = none)

        // ---------------------------------------------------------------- first batch
        public static readonly StatusDef Burn = new StatusDef
        {
            id = "burn", name = "灼烧", element = Element.Fire, color = new Color32(255, 120, 60, 255),
            maxStacks = 5, duration = 3f, tickInterval = 0.5f, tickPerStack = 3f,
        };
        public static readonly StatusDef Shock = new StatusDef
        {
            id = "shock", name = "感电", element = Element.Shock, color = new Color32(255, 230, 90, 255),
            maxStacks = 5, duration = 4f, onMax = MaxStackEffect.Detonate, onMaxValue = 12f,
        };
        public static readonly StatusDef Chill = new StatusDef
        {
            id = "chill", name = "冰寒", element = Element.Ice, color = new Color32(140, 210, 255, 255),
            maxStacks = 5, duration = 3f, perStack = new[] { StatMod.Pct(Stat.MoveSpeed, -0.15f) },
            onMax = MaxStackEffect.Freeze, onMaxValue = 1.5f, tint = new Color(0.85f, 0.93f, 1f),
        };
        public static readonly StatusDef Frozen = new StatusDef
        {
            id = "frozen", name = "冻结", element = Element.Ice, color = new Color32(170, 230, 255, 255),
            maxStacks = 1, duration = 1.5f, flags = ActorFlag.Frozen, tint = new Color(0.62f, 0.85f, 1f),
        };
        public static readonly StatusDef ArmorBreak = new StatusDef
        {
            id = "armor-break", name = "破甲", color = new Color32(200, 170, 140, 255),
            maxStacks = 5, duration = 5f, perStack = new[] { StatMod.Pct(Stat.DamageTaken, 0.08f) },
        };
        public static readonly StatusDef Brand = new StatusDef
        {
            id = "brand", name = "烙印", element = Element.Fire, color = new Color32(255, 90, 140, 255),
            maxStacks = 4, duration = 6f, onMax = MaxStackEffect.Detonate, onMaxValue = 18f,
        };
        public static readonly StatusDef Mark = new StatusDef
        {
            id = "mark", name = "标记", color = new Color32(255, 255, 255, 255),
            maxStacks = 1, duration = 6f, perStack = new[] { StatMod.Pct(Stat.DamageTaken, 0.15f) },
        };
        public static readonly StatusDef Regen = new StatusDef
        {
            id = "regen", name = "再生", element = Element.Life, color = new Color32(120, 240, 140, 255),
            maxStacks = 5, duration = 4f, tickInterval = 0.5f, tickPerStack = -1.5f,
        };
        public static readonly StatusDef Fury = new StatusDef
        {   // reagent buff on the player
            id = "fury", name = "狂暴", color = new Color32(255, 80, 60, 255),
            maxStacks = 1, duration = 10f, perStack = new[] { StatMod.Pct(Stat.Damage, 0.25f), StatMod.Pct(Stat.AttackSpeed, 0.15f) },
        };

        public static readonly StatusDef Spore = new StatusDef
        {   // Yami's spreading style: ticks, and jumps to enemies touching an infected one (YamiKit)
            id = "spore", name = "孢子", color = new Color32(170, 230, 90, 255),
            maxStacks = 5, duration = 4f, tickInterval = 0.5f, tickPerStack = 2f,
        };

        public static readonly StatusDef Mash = new StatusDef
        {   // 发酵炮's mash sticks to the legs (RhinoMachines.Crab): half its walk for a while, nothing else
            id = "mash", name = "酒糟", color = new Color32(240, 200, 50, 255),
            maxStacks = 1, duration = 2.5f, perStack = new[] { StatMod.Pct(Stat.MoveSpeed, -0.5f) }, tint = new Color(1f, 0.94f, 0.68f),
        };

        public static readonly StatusDef[] All = { Burn, Shock, Chill, Frozen, ArmorBreak, Brand, Mark, Regen, Fury, Spore, Mash };
    }

    /// Runs the statuses on one combatant: stacks, durations, ticks, stat modifiers, max-stack effects,
    /// and a row of small coloured pips over its head.
    public class StatusHost : MonoBehaviour
    {
        class Inst
        {
            public StatusDef def;
            public int stacks;
            public float left, tick;
            public ICombatant source;
        }

        readonly List<Inst> list = new List<Inst>();
        ICombatant self;
        public float pipHeight = 1.1f;
        /// Counters for tests and the dev panel.
        public int Detonations { get; private set; }
        public int Freezes { get; private set; }

        public void Init(ICombatant owner) { self = owner; }

        public int Stacks(StatusDef d) { foreach (var i in list) if (i.def == d) return i.stacks; return 0; }
        public bool Has(StatusDef d) => Stacks(d) > 0;
        public int Count => list.Count;

        /// What is on this actor now, for the HUD's status strip: the status, its stacks and seconds left of its duration.
        internal IEnumerable<(StatusDef def, int stacks, float left)> Active
        {
            get { foreach (var i in list) yield return (i.def, i.stacks, i.left); }
        }

        public void Apply(StatusDef d, int stacks, ICombatant source)
        {
            if (d == null || stacks <= 0 || self == null || !self.Alive) return;
            if (d.element == Element.Ice && Has(StatusDef.Frozen) && d != StatusDef.Frozen) return;   // no re-freeze while frozen
            Inst inst = null;
            foreach (var i in list) if (i.def == d) inst = i;
            // 主创 12-21 整局难度 C: a boss freezes at most Enemy.BossFreezeCap seconds, once in Enemy.BossControlGap
            bool bossHold = d == StatusDef.Frozen && Enemy.BossBaseline && self is Enemy { isBoss: true };
            if (bossHold && inst == null && !((Enemy)self).TakeControl()) return;
            if (inst == null)
            {
                inst = new Inst { def = d, tick = d.tickInterval }; list.Add(inst);
                // catching fire or charge: a short sound as the status takes hold (rate-limited per cue)
                if (d == StatusDef.Burn) GameAudio.Action(GameAudio.Cue.StatusBurn, self.X);
                else if (d == StatusDef.Shock) GameAudio.Action(GameAudio.Cue.StatusShock, self.X);
            }
            inst.stacks = Mathf.Min(d.maxStacks, inst.stacks + stacks);
            inst.left = bossHold ? Mathf.Min(d.duration, Enemy.BossFreezeCap) : d.duration;
            inst.source = source;
            Recompute(inst);
            if (inst.stacks >= d.maxStacks && d.onMax != MaxStackEffect.None) MaxOut(inst);
        }

        public void Clear(StatusDef d)
        {
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i].def == d) { self.Stats.RemoveSource(list[i]); list.RemoveAt(i); }
        }

        public void ClearAll()
        {
            foreach (var i in list) self?.Stats.RemoveSource(i);
            list.Clear();
        }

        /// Seconds left on a freeze set from outside (e.g. by a reagent).
        public void Freeze(float seconds, ICombatant source)
        {
            Apply(StatusDef.Frozen, 1, source);
            bool boss = Enemy.BossBaseline && self is Enemy { isBoss: true };
            foreach (var i in list) if (i.def == StatusDef.Frozen) i.left = boss ? Mathf.Min(seconds, Enemy.BossFreezeCap) : seconds;
            Freezes++;
        }

        void MaxOut(Inst inst)
        {
            var d = inst.def;
            switch (d.onMax)
            {
                case MaxStackEffect.Freeze:
                    Clear(d);
                    Freeze(d.onMaxValue, inst.source);
                    GameAudio.Action(GameAudio.Cue.StatusFreeze, self.X);
                    if (!FxClip.Play("status-freeze", Floor.Point(self.X, self.Depth), 5000, width: 1.9f, seconds: 1.1f, fade: .25f, share: true))
                        Fx.Spawn(SpriteFactory.Kind.Ring, self.Center, d.color, 0.25f, 0.35f, growTo: 1.6f, order: 5000);
                    break;
                case MaxStackEffect.Detonate:
                    int stacks = inst.stacks;
                    Clear(d);
                    Detonations++;
                    float power = inst.source != null ? inst.source.Stats.Get(Stat.StatusPower) : 1f;
                    // the status going off: its element's burst (the shock web is open in the middle, so the hit shows through)
                    var (burst, width) = d == StatusDef.Burn ? ("status-burn-burst", 2.2f) : d == StatusDef.Shock ? ("status-shock-burst", 1.9f)
                        : d == StatusDef.Spore ? ("status-spore-burst", 1.8f) : ("status-burst", 1.8f);
                    var at = d == StatusDef.Spore ? Floor.Point(self.X, self.Depth) : self.Center;
                    if (d == StatusDef.Shock) GameAudio.Action(GameAudio.Cue.StatusShock, self.X, .78f);
                    else GameAudio.Action(GameAudio.Cue.StatusBurst, self.X, d == StatusDef.Burn ? 1f : 1.12f);
                    if (!FxClip.Play(burst, at, 5000, width: width, seconds: .75f, fade: .15f, share: true))
                        Fx.Spawn(SpriteFactory.Kind.Ring, self.Center, d.color, 0.3f, 0.4f, growTo: 2.2f, order: 5000);
                    DamageSystem.Tick(self, inst.source, Mathf.RoundToInt(d.onMaxValue * stacks * power), d.element, DamageSource.Effect);
                    break;
            }
        }

        void Recompute(Inst inst)
        {
            self.Stats.RemoveSource(inst);
            if (inst.def.perStack != null)
                foreach (var m in inst.def.perStack) self.Stats.Add(m.Scaled(inst.stacks), inst);
            if (inst.def.flags != ActorFlag.None) self.Stats.AddFlags(inst.def.flags, inst);
        }

        public Color Tint
        {
            get
            {
                Color c = Color.white;
                foreach (var i in list) if (i.def.tint != Color.white) c *= i.def.tint;
                return c;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0 || self == null) return;
            if (!self.Alive) { if (list.Count > 0) ClearAll(); return; }
            for (int n = list.Count - 1; n >= 0; n--)
            {
                if (n >= list.Count) continue;   // a tick may have cleared the list (target died)
                var i = list[n];
                if (i.def.tickInterval > 0)
                {
                    i.tick -= dt;
                    while (i.tick <= 0 && self.Alive)
                    {
                        i.tick += i.def.tickInterval;
                        float power = i.source != null ? i.source.Stats.Get(Stat.StatusPower) : 1f;
                        int amount = Mathf.RoundToInt(i.def.tickPerStack * i.stacks * power);
                        if (amount > 0) DamageSystem.Tick(self, i.source, amount, i.def.element);
                        else if (amount < 0) self.Heal(-amount);
                    }
                    if (!self.Alive) return;
                }
                if ((i.left -= dt) <= 0) { self.Stats.RemoveSource(i); list.Remove(i); }
            }
        }

        // ---------------------------------------------------------------- pips over the head
        readonly List<SpriteRenderer> pips = new List<SpriteRenderer>();

        void LateUpdate()
        {
            int used = 0;
            if (self != null && self.Alive && !(self is Enemy e && e.Vanished))   // a vanished enemy's icons go with it
            {
                int row = 0;
                foreach (var i in list)
                {
                    int n = Mathf.Min(i.stacks, i.def.pips);
                    var icon = GameSprites.Get("status-" + i.def.id);
                    if (icon)
                    {   // drawn icon, stacks as small pips beside it
                        float y = self.Center.y + pipHeight + row * 0.3f;
                        float wIcon = 0.28f, w = 0.1f;
                        int pipsShown = i.def.maxStacks > 1 ? n : 0;
                        float x0 = self.X - (wIcon + pipsShown * w) * 0.5f;
                        var r = Pip(used++);
                        r.sprite = icon; r.color = Color.white;
                        r.transform.localScale = Vector3.one * (wIcon / icon.bounds.size.x);
                        r.transform.position = new Vector3(x0 + wIcon * 0.5f, y, 0);
                        for (int k = 0; k < pipsShown; k++)
                        {
                            var q = Pip(used++);
                            q.sprite = SpriteFactory.Get(SpriteFactory.Kind.Circle); q.color = i.def.color;
                            q.transform.localScale = Vector3.one * (0.08f / 0.32f);
                            q.transform.position = new Vector3(x0 + wIcon + w * (k + 0.5f), y, 0);
                        }
                    }
                    else
                    {
                        float w = 0.13f;
                        float x0 = self.X - (n - 1) * w * 0.5f;
                        float y = self.Center.y + pipHeight + row * 0.15f;
                        for (int k = 0; k < n; k++)
                        {
                            var r = Pip(used++);
                            r.sprite = SpriteFactory.Get(SpriteFactory.Kind.Circle);
                            r.transform.localScale = Vector3.one * (0.11f / 0.32f);
                            r.transform.position = new Vector3(x0 + k * w, y, 0);
                            r.color = i.def.color;
                        }
                    }
                    row++;
                }
            }
            for (int k = used; k < pips.Count; k++) if (pips[k].enabled) pips[k].enabled = false;
        }

        SpriteRenderer Pip(int k)
        {
            if (k == pips.Count)
            {
                var go = new GameObject("statusPip");
                go.transform.SetParent(transform.parent, false);
                go.transform.localScale = Vector3.one * (0.11f / 0.32f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = SpriteFactory.Get(SpriteFactory.Kind.Circle);
                sr.material = new Material(sr.sharedMaterial);
                sr.sortingOrder = 3000;
                LanVisual.Track(sr);
                pips.Add(sr);
            }
            pips[k].enabled = true;
            return pips[k];
        }

        void OnDisable()
        {
            foreach (var pip in pips) if (pip) pip.enabled = false;
        }

        void OnDestroy()
        {
            foreach (var p in pips) if (p) Destroy(p.gameObject);
        }
    }
}
