using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 器械 (treasure: kept for the run, always on) or 试剂 (reagent: consumable, keys 1-0).
    public enum ItemKind { Treasure, Reagent }

    /// An item is just a bundle of stat modifiers + flags + triggers (treasures) or one use effect (reagents),
    /// so it works the same on every character and on their summons (SYSTEMS.md).
    public class ItemDef
    {
        public string id, name, desc;
        public ItemKind kind;
        public int price = 50;
        public Color color = Color.white;
        public StatMod[] mods;
        public ActorFlag flags;
        public TriggerDef[] triggers;
        public IEffect[] use;          // reagents
        public int maxCarry = 3;       // reagents: how many fit in one slot

        public string Describe()
        {
            if (!string.IsNullOrEmpty(desc)) return desc;
            var parts = new List<string>();
            if (mods != null) foreach (var m in mods) parts.Add(m.ToString());
            if (triggers != null) foreach (var t in triggers) parts.Add(t.Describe());
            if (use != null) foreach (var u in use) parts.Add(u.Describe());
            return string.Join("；", parts);
        }
    }

    /// First batch of items (placeholders to exercise the systems; names and numbers are open for design).
    public static class ItemCatalog
    {
        public static readonly List<ItemDef> All = new List<ItemDef>
        {
            // ---- 器械
            new ItemDef { id = "tinder", name = "火种", kind = ItemKind.Treasure, color = StatusDef.Burn.color,
                triggers = new[] { new TriggerDef { on = TriggerOn.Hit, chance = 0.35f, effects = new IEffect[] { new ApplyStatusEffect(StatusDef.Burn) } } } },
            new ItemDef { id = "armor-nail", name = "破甲钉", kind = ItemKind.Treasure, color = StatusDef.ArmorBreak.color,
                triggers = new[] { new TriggerDef { on = TriggerOn.Hit, chance = 1f, cooldown = 0.3f, effects = new IEffect[] { new ApplyStatusEffect(StatusDef.ArmorBreak) } } } },
            new ItemDef { id = "brand", name = "烙印", kind = ItemKind.Treasure, color = StatusDef.Brand.color,
                triggers = new[] { new TriggerDef { on = TriggerOn.Hit, chance = 0.5f, effects = new IEffect[] { new ApplyStatusEffect(StatusDef.Brand) } } } },
            new ItemDef { id = "frost-coil", name = "寒霜线圈", kind = ItemKind.Treasure, color = StatusDef.Chill.color,
                triggers = new[] { new TriggerDef { on = TriggerOn.Hit, chance = 0.3f, effects = new IEffect[] { new ApplyStatusEffect(StatusDef.Chill) } } } },
            new ItemDef { id = "storm-cell", name = "磁暴电池", kind = ItemKind.Treasure, color = StatusDef.Shock.color,
                mods = new[] { StatMod.Flat(Stat.CritChance, 0.1f) },
                triggers = new[] { new TriggerDef { on = TriggerOn.Crit, chance = 1f, effects = new IEffect[] { new ApplyStatusEffect(StatusDef.Shock, 2) } } } },
            new ItemDef { id = "overclock", name = "超频齿轮", kind = ItemKind.Treasure, color = new Color32(255, 194, 116, 255),
                mods = new[] { StatMod.Pct(Stat.AttackSpeed, 0.2f), StatMod.Pct(Stat.ReloadSpeed, 0.2f) } },
            new ItemDef { id = "recycler", name = "回收器", kind = ItemKind.Treasure, color = StatusDef.Regen.color,
                triggers = new[] { new TriggerDef { on = TriggerOn.Kill, chance = 1f, effects = new IEffect[] { new HealEffect(4) } } } },
            // ---- 试剂
            new ItemDef { id = "heal-vial", name = "回复试剂", kind = ItemKind.Reagent, color = StatusDef.Regen.color,
                use = new IEffect[] { new HealEffect(35) } },
            new ItemDef { id = "fury-vial", name = "狂暴试剂", kind = ItemKind.Reagent, color = StatusDef.Fury.color,
                use = new IEffect[] { new SelfStatusEffect(StatusDef.Fury) } },
            new ItemDef { id = "frost-vial", name = "冰封试剂", kind = ItemKind.Reagent, color = StatusDef.Chill.color,
                use = new IEffect[] { new FreezeAroundEffect(4f, 2.5f) } },
        };

        public static ItemDef Find(string id) { foreach (var d in All) if (d.id == id) return d; return null; }
    }

    /// Retired: currency used to stay where the player fell. Old saves still carry the field; it is cleared on load.
    [Serializable]
    public class DroppedCurrency
    {
        public int amount;
        public string room;
        public float x, depth;
    }

    /// The run's data. It survives a death (the room reloads) and is only reset by a new run.
    /// Returning to camp (solo defeat, co-op wipe) clears the carried currency; treasures and reagents stay.
    public class RunData
    {
        public static RunData Current { get; private set; }

        public int Currency;
        public readonly List<ItemDef> Treasures = new List<ItemDef>();
        /// Ten fixed slots (keys 1-0). An empty slot has def == null. Items keep their slot when others run out.
        public readonly (ItemDef def, int count)[] Reagents = new (ItemDef, int)[RunState.ReagentSlots];
        public int SelectedReagent;
        public DroppedCurrency Dropped;
        public int Deaths, LostTotal;
        /// Lost for good at the last death (shown on the HUD until the next pickup or death).
        public int LastLost;

        public static RunData Ensure() => Current ??= new RunData();
        public static void NewRun() { Current = new RunData(); }

        /// The run's purse and items as a save kept them (CampaignState.wallet).
        internal static void Load(RunWallet saved)
        {
            var data = new RunData();
            if (saved != null)
            {
                data.Currency = saved.currency; data.Deaths = saved.deaths; data.LostTotal = saved.lostTotal; data.LastLost = saved.lastLost;
                data.SelectedReagent = Mathf.Clamp(saved.selected, 0, RunState.ReagentSlots - 1);
                foreach (var id in saved.treasures) if (ItemCatalog.Find(id) is { } item) data.Treasures.Add(item);
                for (int i = 0; i < data.Reagents.Length && i < saved.reagents.Length && i < saved.counts.Length; i++)
                    if (saved.counts[i] > 0 && ItemCatalog.Find(saved.reagents[i]) is { } item) data.Reagents[i] = (item, saved.counts[i]);
            }
            Current = data;
        }

        // with "enter play mode without domain reload" statics survive between editor play sessions: start clean each time
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() { Current = null; }
    }

    /// The live view of the run for one level load: binds RunData to the player (re-applies treasures after a
    /// death), pays bounties, handles reagents and the death drop.
    public class RunState : IDisposable
    {
        static RunState single;
        public static RunState Current => LanSession.Active ? LanProgress.LocalRun : single;
        public static RunState For(PlayerController player) =>
            LanSession.Active ? LanProgress.RunFor(player) : player && player == single?.Player ? single : null;
        public const int ReagentSlots = 10;

        public RunData Data { get; }
        public int Currency => Data.Currency;
        public List<ItemDef> Treasures => Data.Treasures;
        public (ItemDef def, int count)[] Reagents => Data.Reagents;
        public int SelectedReagent => Data.SelectedReagent;
        public DroppedCurrency Dropped => Data.Dropped;
        public TriggerSet Triggers { get; }
        public event Action Changed;
        public PlayerController Player => player;
        public void NotifyChanged() { Changed?.Invoke(); }

        readonly PlayerController player;
        readonly List<object> tokens = new List<object>();   // one per treasure, so duplicates stack and remove cleanly

        public static RunState Begin(PlayerController p, RunData data = null)
        {
            single?.Dispose();
            single = new RunState(p, data ?? RunData.Ensure());
            return single;
        }

        internal RunState(PlayerController p, RunData data)
        {
            player = p;
            Data = data;
            Triggers = new TriggerSet(p);
            CombatEvents.Killed += OnKill;
            foreach (var t in data.Treasures) Bind(t);   // treasures kept through a death
        }

        public void Dispose()
        {
            Triggers.Dispose();
            CombatEvents.Killed -= OnKill;
            foreach (var t in tokens) player?.Stats.RemoveSource(t);
            if (single == this) single = null;
        }

        void OnKill(HitEvent e)
        {   // In solo the whole party earns one bounty, including kills by a hero's summon.
            if (LanSession.Active || e.owner is not PlayerController hero) return;
            if (hero != player && (!hero.Level || hero.Level.Player != player)) return;
            if (e.target is Enemy en && en.bounty > 0) AddCurrency(en.bounty);
        }

        public void AddCurrency(int n)
        {
            if (n == 0) return;
            Data.Currency = Mathf.Max(0, Data.Currency + n);
            PlayRecorder.Funds(this, n);
            Changed?.Invoke();
        }

        public bool Spend(int n)
        {
            if (n > Data.Currency) return false;
            Data.Currency -= n;
            PlayRecorder.Funds(this, -n);
            Changed?.Invoke();
            return true;
        }

        // ---------------------------------------------------------------- returning to camp
        public int LastLost => Data.LastLost;

        /// Solo defeat or a whole-party wipe: the carried 经费 is gone. Treasures, reagents, resources and levels stay.
        public int ReturnToCamp()
        {
            Data.Deaths++;
            int lost = Data.Currency;
            Data.LastLost = lost;
            Data.LostTotal += lost;
            Data.Currency = 0;
            Data.Dropped = null;
            Changed?.Invoke();
            return lost;
        }

        // ---------------------------------------------------------------- treasures
        void Bind(ItemDef d)
        {
            var token = new object();
            tokens.Add(token);
            player.Stats.Add(d.mods, token);
            if (d.flags != ActorFlag.None) player.Stats.AddFlags(d.flags, token);
            Triggers.Add(d.triggers, token);
        }

        public void AddTreasure(ItemDef d)
        {
            if (d == null || d.kind != ItemKind.Treasure) return;
            Data.Treasures.Add(d);
            Bind(d);
            GameAudio.Pickup(player);
            Changed?.Invoke();
        }

        public void ClearTreasures()
        {
            foreach (var t in tokens) { player.Stats.RemoveSource(t); Triggers.RemoveSource(t); }
            tokens.Clear();
            Data.Treasures.Clear();
            Changed?.Invoke();
        }

        // ---------------------------------------------------------------- reagents (10 fixed slots, keys 1-0)
        /// Adds to the slot already holding this reagent (up to maxCarry), else the first empty slot.
        public bool AddReagent(ItemDef d, int n = 1)
        {
            if (d == null || d.kind != ItemKind.Reagent) return false;
            var slots = Data.Reagents;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].def == d)
                {
                    if (slots[i].count >= d.maxCarry) return false;
                    slots[i] = (d, Mathf.Min(d.maxCarry, slots[i].count + n));
                    if (n > 0) GameAudio.Pickup(player);
                    Changed?.Invoke();
                    return true;
                }
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].def == null)
                {
                    slots[i] = (d, Mathf.Min(d.maxCarry, n));
                    if (n > 0) GameAudio.Pickup(player);
                    if (Data.Reagents[Data.SelectedReagent].def == null) Data.SelectedReagent = i;
                    Changed?.Invoke();
                    return true;
                }
            return false;
        }

        /// Gamepad: move the selection to the next / previous filled slot.
        public void SelectNextReagent(int dir = 1)
        {
            var slots = Data.Reagents;
            for (int k = 1; k <= slots.Length; k++)
            {
                int i = ((Data.SelectedReagent + dir * k) % slots.Length + slots.Length) % slots.Length;
                if (slots[i].def != null) { Data.SelectedReagent = i; Changed?.Invoke(); return; }
            }
        }

        public ItemDef Selected => Data.Reagents[Data.SelectedReagent].def;

        /// Use the reagent in a slot (-1 = the selected slot). Returns false for an empty slot.
        public bool UseReagent(int slot = -1)
        {
            if (slot < 0) slot = Data.SelectedReagent;
            if (slot >= ReagentSlots || player == null || !player.IsAlive) return false;
            var (d, n) = Data.Reagents[slot];
            if (d == null || n <= 0) return false;
            var ctx = new TriggerContext { owner = player, procCoef = 1f };
            if (d.use != null) foreach (var fx in d.use) fx.Run(ctx);
            Data.Reagents[slot] = n <= 1 ? (null, 0) : (d, n - 1);
            CombatEvents.Act(player, ActionKind.UseReagent);
            FxClip.Play("reagent-burst", player.Center, 5000, width: 1.6f, tint: d.color, share: true);
            GameAudio.Action(GameAudio.Cue.Potion, player.X);
            Changed?.Invoke();
            return true;
        }

        public int ReagentTotal { get { int n = 0; foreach (var r in Data.Reagents) n += r.def != null ? r.count : 0; return n; } }

        public int ReagentCount(ItemDef d) { foreach (var r in Data.Reagents) if (r.def == d) return r.count; return 0; }
    }
}
