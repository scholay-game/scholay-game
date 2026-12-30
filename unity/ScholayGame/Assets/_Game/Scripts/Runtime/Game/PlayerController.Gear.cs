using UnityEngine;

namespace ScholayGame
{
    /// The three attributes from gear and what they derive (planning/地牢关卡与装备-2026-12-17.md 「属性模板」, gear.json
    /// derived / half / steps): bonus = max × points ÷ (points + half), the same formula for every hero on top of the
    /// hero's own numbers. 智力: attack speed, cooldowns, status power. 技艺: damage, crit chance, crit damage. 体能: max
    /// health, damage taken, rescue speed, move speed. Steps: 体能 15 a second roll, 30 rolls 25% farther; 技艺 25: a crit brings the bullets' next trigger sooner (CritStepFx).
    public partial class PlayerController
    {
        readonly object gearToken = new object();
        /// The worn pieces' 挂钩, added up when the gear changes (ApplyGearStats).
        readonly System.Collections.Generic.Dictionary<string, float> gearHooks = new();
        internal float GearHook(string k) => gearHooks.TryGetValue(k, out float v) ? v : 0f;
        static readonly string[] HookKeys =
        {
            "fire", "ice", "shock", "trigger", "burnStack", "chillStack", "shockStack", "fireDmg", "iceDmg", "shockDmg",
            "pierce", "home", "bounce", "split", "blast", "fumbo", "ustadi", "tajriba", "melee",
            "aspd", "cdr", "status", "atk", "crit", "critdmg", "hp", "def", "move", "revive", "follow", "evade",
        };

        /// × a hit's damage for its element (fireDmg / iceDmg / shockDmg 挂钩).
        internal float GearElementScale(Element e) => e switch
        {
            Element.Fire => 1f + GearHook("fireDmg") / 100f,
            Element.Ice => 1f + GearHook("iceDmg") / 100f,
            Element.Shock => 1f + GearHook("shockDmg") / 100f,
            _ => 1f,
        };

        /// More stacks of 灼烧 / 冰寒 / 感电 when this hero puts one on (burnStack / chillStack / shockStack 挂钩).
        internal int GearStackBonus(StatusDef s) =>
            s == StatusDef.Burn ? Mathf.RoundToInt(GearHook("burnStack")) : s == StatusDef.Chill ? Mathf.RoundToInt(GearHook("chillStack")) :
            s == StatusDef.Shock ? Mathf.RoundToInt(GearHook("shockStack")) : 0;
        int gearSeen = -1;

        /// The run's gear on this hero: the solo campaign's player in a run (the final too); in co-op, on the host, its seat's bag
        /// (LanProgress.GearForSeat; guests only mirror theirs for the gear page).
        internal GearBag Gear => !Level ? null
            : LanSession.Active ? (LanSession.IsHost && LanSeat >= 0 ? LanProgress.GearForSeat(LanSeat) : null)
            : Level.Player == this && Level.SoloCampaign && LanMenu.CampPractice == null ? CampaignState.Current.RunGear : null;

        internal GearAttrs GearAttributes { get; private set; }
        /// ×max health, ×cooldowns, ×rescue speed, ×roll distance, and extra chained rolls, from the attributes.
        internal float GearHealthScale { get; private set; } = 1f;
        internal float GearCooldownScale { get; private set; } = 1f;
        internal float GearRescueScale { get; private set; } = 1f;
        internal float GearRollScale { get; private set; } = 1f;
        /// 技艺's damage (gear d.atk, 0.5 = +50 %): SchoolGrowth multiplies every hit by 1 + this.
        internal float GearCraftDamage { get; private set; }
        internal int GearExtraRolls { get; private set; }

        bool hpRestored;
        float hookahCarry;

        /// The gear changed outside play (a check, the developer panel): re-read it now rather than next frame.
        internal void TickGearNow() { if (gearSeen != GearBag.Version) ApplyGrowthBonuses(); }

        /// Re-read the attributes when the gear changed (cheap: one int compare a frame); carry HP across maze rooms.
        void TickGear()
        {
            if (gearSeen != GearBag.Version) ApplyGrowthBonuses();
            var bag = Gear;
            if (bag == null) return;
            var s = CampaignState.Current;
            // co-op carries HP per seat itself (LanProgress Member.hp); the finals after the maze start at full in both
            bool solo = !LanSession.Active && s.UsesMaze;
            if (!hpRestored)
            {   // the first frame in a room: HP as the last room left it
                hpRestored = true;
                if (solo && s.runHp >= 0) Hp = Mathf.Clamp(s.runHp, 1, maxHp);
                GearFxRoomStart();
            }
            TickGearFx(Time.deltaTime);   // the worn pieces' 词条 (PlayerController.GearFx.cs)
            if (!IsAlive) return;
            TickHookah(bag);
            if (solo) s.runHp = Hp >= maxHp ? -1 : Hp;   // saved with the next campaign save (every door, every pickup)
        }

        // 古巴水烟: what it filled is taken back evenly, plus 10%; at 1 HP it stops taking (a false layer of health).
        void TickHookah(GearBag bag)
        {
            if (bag.hookahDebt <= 0f) { hookahCarry = 0; return; }
            hookahCarry += bag.hookahRate * Time.deltaTime;
            int n = Mathf.Min((int)hookahCarry, Mathf.CeilToInt(bag.hookahDebt));
            if (n <= 0) return;
            hookahCarry -= n;
            bag.hookahDebt = Mathf.Max(0f, bag.hookahDebt - n);
            Hp = Mathf.Max(1, Hp - n);
        }

        /// Food: heal a share of max HP (the merchant's 10 / 30 / 50%, or a dropped plate). False at full HP.
        internal bool HealFraction(float share)
        {
            if (!IsAlive || Hp >= maxHp || share <= 0f) return false;
            ((ICombatant)this).Heal(Mathf.CeilToInt(maxHp * share));
            return true;
        }

        /// The hookah: full at once, then the bill (what it filled × (1 + extra)) drains over `seconds`.
        internal bool SmokeHookah(float seconds, float extra)
        {
            var bag = Gear;
            int added = maxHp - Hp;
            if (!IsAlive || added <= 0 || bag == null) return false;
            Hp = maxHp;
            bag.hookahDebt += added * (1f + extra);
            bag.hookahRate = bag.hookahDebt / Mathf.Max(1f, seconds);
            FxClip.Play("heal-plus", Center, body.SortingOrder + 9, width: 1.1f, share: true);
            return true;
        }

        /// 祝圣 landed on `piece` (GearHoly): say so over the hero.
        void GearBlessed(GearPiece piece)
        {
            var it = DesignData.Current.Item(piece.id);
            // the heal light and the holy chime, no line over the head (the lead 12-18, list 4 item 28); the piece's new
            // quality shows on the gear page. The chime reaches a guest through its seat's notice (Signal 'h').
            FxClip.Play("heal-plus", Center, body.SortingOrder + 9, width: 1.4f, share: true);
            Signal('h');
            Debug.Log($"[Gear] 祝圣: {piece.id} is holy now");
            // the bag changed after the room's own save / commit: keep it (solo), send it to every machine (co-op host).
            // The chime reaches a guest through its seat's notice (LanWorld), the light is shared.
            if (LanSession.Active) LanProgress.GearChanged();
            else CampaignState.Current?.Save();
        }

        /// Called from ApplyGrowthBonuses: the gear's stat modifiers on their own token; max health is applied there.
        void ApplyGearStats()
        {
            gearSeen = GearBag.Version;
            Stats.RemoveSource(gearToken);
            var bag = Gear;
            if (!LanSession.Active || LanSession.IsHost)
            {   // 祝圣 due (GearHoly): the 传奇 turns 圣堂 here, where the bag is kept
                var blessed = GearHoly.Settle(bag, Def != null ? Def.id : null);
                if (blessed != null) GearBlessed(blessed);
            }
            SyncGearFx(bag);
            var a = bag != null ? bag.Attrs() : default;
            GearAttributes = a;
            var g = DesignData.Current.gear;
            gearHooks.Clear();
            if (bag != null) foreach (var k in HookKeys) { float v = bag.Hook(k); if (v != 0f) gearHooks[k] = v; }
            // a derived stat from the attributes plus its 挂钩 (d.crit ← crit), the cap over both
            float D(string id)
            {
                double from = GearMath.Derived(g, id, a), cap = double.MaxValue;
                if (g?.derived != null) foreach (var d in g.derived) if (d.id == id) cap = d.max;
                return (float)(System.Math.Min(cap, from + GearHook(id.Substring(2))) / 100.0);
            }
            GearHealthScale = (1f + D("d.hp")) * GearFxHealth() * FunCounter.Kept(bag);   // the devil's pieces and D.B.'s counters take a share away
            GearCooldownScale = 1f - D("d.cdr");
            GearRescueScale = 1f + D("d.revive");
            GearRollScale = GearMath.Step(g, "phys", 30, a) ? 1.25f : 1f;
            GearExtraRolls = GearMath.Step(g, "phys", 15, a) ? 1 : 0;
            GearCraftDamage = D("d.atk");   // 主创 12-28: on every hit (SchoolGrowth)
            if (a.Sum <= 0 && gearHooks.Count == 0) return;
            Stats.Add(new[]
            {
                StatMod.Pct(Stat.AttackSpeed, D("d.aspd")),
                StatMod.Pct(Stat.StatusPower, D("d.status")),
                StatMod.Flat(Stat.CritChance, D("d.crit")),
                StatMod.Flat(Stat.CritDamage, D("d.critdmg")),
                StatMod.Pct(Stat.DamageTaken, -D("d.def")),
                StatMod.Pct(Stat.MoveSpeed, D("d.move")),
            }, gearToken);
        }
    }
}
