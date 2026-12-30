using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The worn pieces' 词条 on this hero (GearFx.cs): one GearFx per piece that has one at work, kept while the piece
    /// stays on, handed the hero's combat events (CombatEvents: hits and kills by the hero or its summons, the hurts it
    /// takes, its attacks, rolls and reloads) and asked by the enemies (Enemy.Gear.cs) and by the damage the hero takes.
    public partial class PlayerController
    {
        /// Set by a floor hazard while it strikes (Hazard.Liquid): 白大褂 halves a splash of liquid.
        internal static bool LiquidHit;

        readonly List<GearFx> gearFx = new List<GearFx>();
        /// The worn pieces' running effects (checks).
        internal IReadOnlyList<GearFx> GearFxNow => gearFx;
        int gearFxHooked = -1;
        bool gearRoomStarted;

        /// Seconds since the hero last moved along the floor or rolled or jumped (attacking in place counts as standing).
        internal float GearPlantedFor { get; private set; }
        /// Seconds since the hero last moved, rolled, jumped or attacked: 静止 for 墨镜.
        internal float GearIdleFor { get; private set; }

        /// Keep one GearFx per worn piece whose 词条 works: new pieces start, pieces taken off stop, the rest keep their state.
        void SyncGearFx(GearBag bag)
        {
            var ids = new List<string>();
            var quality = new Dictionary<string, string>();
            if (bag != null) foreach (var p in bag.worn) if (p != null && !string.IsNullOrEmpty(p.id)) { ids.Add(p.id); quality[p.id] = p.q; }
            // the sets' rules at their tier (1, 3, 5 pieces): a new tier starts the rule again with that tier's numbers
            if (bag != null) foreach (var kv in bag.RuleTiers()) { ids.Add("rule." + kv.Key); quality["rule." + kv.Key] = "t" + kv.Value; }
            if (bag != null && bag.Attrs()["tech"] >= CritStepFx.At) ids.Add(GearEffects.CritStep);
            for (int i = gearFx.Count - 1; i >= 0; i--)
            {
                // kept unless taken off or raised (祝圣 / 堕落: its numbers change, so it starts again)
                if (ids.Contains(gearFx[i].item.id) && (!quality.TryGetValue(gearFx[i].item.id, out var q) || string.IsNullOrEmpty(q) || q == gearFx[i].quality)) continue;
                gearFx[i].Off();
                gearFx.RemoveAt(i);
            }
            foreach (var id in ids)
            {
                bool have = false;
                foreach (var f in gearFx) if (f.item.id == id) { have = true; break; }
                if (have) continue;
                var fx = id == GearEffects.CritStep ? GearEffects.MakeCritStep(this) : id.StartsWith("rule.") ? GearEffects.MakeRule(int.Parse(id.Substring(5)), this, int.Parse(quality[id].Substring(1)))
                                                : GearEffects.Make(DesignData.Current.Item(id), this, quality.TryGetValue(id, out var pq) && !string.IsNullOrEmpty(pq) ? pq : null);
                if (fx == null) continue;
                gearFx.Add(fx);
                fx.On();
                if (gearRoomStarted) fx.RoomStart();
            }
        }

        /// × max health from the worn 词条 (the devil's pieces).
        float GearFxHealth()
        {
            float k = 1f;
            foreach (var f in gearFx) k *= f.HealthScale;
            return Mathf.Max(.1f, k);
        }

        /// Every frame (from TickGear): stillness clocks, events hooked again after a CombatEvents.Clear, each 词条's tick.
        void TickGearFx(float dt)
        {
            bool still = IsAlive && !Moving && body.height <= .01f && State != PlayerState.Dodge && State != PlayerState.Air &&
                         State != PlayerState.Down && State != PlayerState.Hurt;
            GearPlantedFor = still ? GearPlantedFor + dt : 0f;
            GearIdleFor = still && (State == PlayerState.Free || State == PlayerState.Reload) ? GearIdleFor + dt : 0f;
            if (gearFx.Count == 0) return;
            if (gearFxHooked != CombatEvents.Clears)
            {
                gearFxHooked = CombatEvents.Clears;
                CombatEvents.Hit += GearOnHit;
                CombatEvents.Killed += GearOnKill;
                CombatEvents.Hurt += GearOnHurt;
                CombatEvents.Attacked += GearOnAttack;
                CombatEvents.Acted += GearOnAct;
            }
            if (!gearRoomStarted) return;
            foreach (var f in gearFx.ToArray()) f.Tick(dt);
        }

        /// The first frame in a maze room: each 词条's room start (咒茧斗篷's cocoon, 金怀表's slow second).
        void GearFxRoomStart()
        {
            gearRoomStarted = true;
            foreach (var f in gearFx) f.RoomStart();
        }

        void UnhookGearFx()
        {
            CombatEvents.Hit -= GearOnHit;
            CombatEvents.Killed -= GearOnKill;
            CombatEvents.Hurt -= GearOnHurt;
            CombatEvents.Attacked -= GearOnAttack;
            CombatEvents.Acted -= GearOnAct;
            foreach (var f in gearFx) f.Off();
            gearFx.Clear();
        }

        bool GearListening => this && gearFx.Count > 0;

        void GearOnHit(HitEvent e)
        {
            if (!GearListening) return;
            if (e.owner != (ICombatant)this || !(e.target is Enemy)) return;
            foreach (var f in gearFx.ToArray()) f.Hit(e);
        }

        void GearOnKill(HitEvent e)
        {
            if (!GearListening) return;
            if (e.owner != (ICombatant)this || !(e.target is Enemy)) return;
            foreach (var f in gearFx.ToArray()) f.Kill(e);
        }

        void GearOnHurt(HurtEvent e)
        {
            if (!GearListening || e.victim != (ICombatant)this) return;
            foreach (var f in gearFx.ToArray()) f.Hurt(e.damage, e.tick);
        }

        void GearOnAttack(AttackEvent e)
        {
            if (!GearListening || e.attacker != (ICombatant)this) return;
            GearIdleFor = 0f;
            foreach (var f in gearFx.ToArray()) f.Attacked(e.source);
        }

        void GearOnAct(ActionEvent e)
        {
            if (!GearListening || e.actor != (ICombatant)this) return;
            foreach (var f in gearFx.ToArray()) f.Acted(e.kind);
        }

        // ---------------------------------------------------------------- asked by the damage the hero takes

        /// The damage about to be taken, after the worn 词条 (石像护腕 standing, 白大褂 burns and liquid, devil.3 charging).
        int GearIncoming(int damage, bool tick)
        {
            if (gearFx.Count == 0 || damage <= 0) return damage;
            float k = 1f;
            foreach (var f in gearFx) k *= f.Incoming(tick, LiquidHit);
            return Mathf.Approximately(k, 1f) ? damage : Mathf.Max(1, Mathf.RoundToInt(damage * k));
        }

        /// × the hero's melee damage, K and 塔吉巴's moves (the melee 挂钩, 飞轮, 撞锤; SchoolGrowth.IsMelee), and the bullet attribute levels a lit set brings (混调).
        internal float GearMeleeScale { get { float k = 1f + GearHook("melee") / 100f; foreach (var f in gearFx) k *= f.MeleeScale; return k; } }
        /// The numbers gear adds to by name, the worn 挂钩 and 词条 together. follow: points of a percent on the chance a felled
        /// grunt brings a follower; followers: how many more may be out; burst: % on the radius of a follower's last blast; form:
        /// % on the time of forms and vehicles and on 巴克's armours' health; charge: % off the time to a full charge; body: %
        /// on 体术's damage; window: seconds a catch counts as 精准; rapid: % on 速射's shots; evade: % off the wait between 空格+L's.
        internal float GearAdds(string key) { float n = GearHook(key); foreach (var f in gearFx) n += f.Adds(key); return n; }
        internal float GearFormScale => 1f + GearAdds("form") / 100f;
        internal int GearRapid(int shots) => Mathf.RoundToInt(shots * (1f + GearAdds("rapid") / 100f));
        /// Seconds a full charge takes this hero.
        internal float ChargeSeconds => Def.chargeSeconds * Mathf.Max(.2f, 1f - GearAdds("charge") / 100f);

        void GearCaught(bool precise) { foreach (var f in gearFx) f.Caught(precise); }

        /// 架挡: a shot waits, loaded by a caught blow (BraceRuleFx). A form's and an armour's J are not that shot.
        BraceRuleFx LoadedBrace
        {
            get
            {
                foreach (var f in gearFx)
                    if (f is BraceRuleFx { Loaded: true } b)
                        return TimedForm != null || Suit is { } suit && suit && suit.ArmorMax > 0 ? null : b;
                return null;
            }
        }
        internal bool BraceLoaded => IsAlive && LoadedBrace != null;
        float sureCritUntil = float.NegativeInfinity;
        const float SureCritSeconds = 1.2f;   // the longest a charged shot flies; the next one takes as long to charge
        void SpendBrace(BraceRuleFx brace)
        {
            if (brace.Sure) sureCritUntil = Time.time + SureCritSeconds;
            brace.Spend();
            BracedShots++;
        }
        internal int BracedShots { get; private set; }
        /// A hit of the charged shot a 精准 catch loaded: a critical one (DamageSystem).
        internal bool SureCrit(float chargePower) => chargePower > 1f && Time.time <= sureCritUntil;

        /// The elements a lit set puts in the bullets keep their place when the mod slots cut the list (混调 with any three pieces).
        internal bool GearSetAffix(AmmoAffix a) => a == AmmoAffix.Fire && GearFxAffix("fire") > 0 || a == AmmoAffix.Ice && GearFxAffix("ice") > 0;
        internal int GearFxAffix(string id) { int n = 0; foreach (var f in gearFx) n += f.Affix(id); return n; }

        /// At 0 HP: a worn piece may stand the hero up instead (赎罪券).
        bool GearRise()
        {
            foreach (var f in gearFx) if (f.Rise()) return true;
            return false;
        }

        /// Back on its feet at `share` of max health, blinking 1.5 s, under a pillar of light (no name, the lead 12-18).
        internal void GearStandUp(float share)
        {
            Hp = Mathf.Max(1, Mathf.CeilToInt(maxHp * share));
            State = PlayerState.Free;
            body.height = vz = vx = hover = airVx = 0;
            timer = 0; seqIndex = -1; hitsSinceDown = 0; invuln = 1.5f;
            anim.Play(c.idle, true, false, true);
            GameAudio.At(GameAudio.Cue.Revive, body.x);
            FxClip.Play("light-pillar", Center, body.SortingOrder + 8, width: 1.4f, share: true);
        }

        internal void GearInvulnerable(float seconds) => invuln = Mathf.Max(invuln, seconds);

        /// HP taken as a price (补给房, a trap); never below 1.
        internal void GearLoseHp(int amount)
        {
            if (amount <= 0 || !IsAlive) return;
            Hp = Mathf.Max(1, Hp - amount);
        }

        // ---------------------------------------------------------------- asked by the enemies

        /// Seconds the hero's pieces add to an enemy's wind-up (its warning shows that much earlier).
        internal float GearWarning(Enemy e, string move, bool big)
        {
            float s = 0f;
            foreach (var f in gearFx) s += f.Warning(e, move, big);
            return s;
        }

        // ---------------------------------------------------------------- the bullets' attribute and the shots (GearFx.Ammo.cs)

        /// × the chance a shot triggers the attribute (导览旗 for a spread hero).
        internal float GearTriggerStep
        {
            get { float k = 1f + GearHook("trigger") / 100f; foreach (var f in gearFx) k *= f.TriggerStep; return k; }
        }

        /// Test hook: the 词条 at work on this hero, by gear.json id.
        internal T GearFxOf<T>() where T : GearFx { foreach (var f in gearFx) if (f is T t) return t; return null; }
        internal IEnumerable<string> GearFxWorking { get { foreach (var f in gearFx) yield return f.item.id; } }
    }
}
