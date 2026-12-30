using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // The five sets' rules (主创 12-28, outputs/2026-12-28-装备重做/方案.md 七; six until then), each at one, three and five pieces worn. A rule's
    // numbers are gear.json rules[].fx, read through a stand-in GearItem (id rule.N, GearEffects.MakeRule) so N() works the
    // same. Nothing here writes a word on screen: light, sound and the hero itself tell it. The host runs them for every seat;
    // what must outlast a room (架挡's loaded shot) is kept in the seat's GearBag.

    /// rule.1 飞轮: every melee blow that lands (K, 近战技, 体术) makes the next come step% faster, up to cap%; hold s without one and it is
    /// gone. Five pieces: it ebbs decay% a second instead, and while full the hero's melee hits melee% harder. A swing through
    /// several enemies is one blow.
    sealed class FlywheelRuleFx : GearFx
    {
        float pct, hitAt = -99f, given;
        int hitFrame = -1;
        internal float Percent => pct;
        bool Ebbs => tier >= 3 && N("decay", 0) > 0f;
        bool Full => pct >= N("cap", 30) - .01f;

        internal override void RoomStart() { pct = 0f; Give(); }
        internal override void Hit(in HitEvent e)
        {
            if (!Melee(e) || Time.frameCount == hitFrame) return;
            hitFrame = Time.frameCount;
            hitAt = Time.time;
            pct = Mathf.Min(N("cap", 30), pct + N("step", 5));
            Give();
        }
        internal override void Tick(float dt)
        {
            if (pct <= 0f || Time.time <= hitAt + N("hold", 2)) return;
            pct = Ebbs ? Mathf.Max(0f, pct - N("decay", 5) * dt) : 0f;
            Give();
        }
        internal override float MeleeScale => tier >= 3 && Full ? 1f + N("melee", 0) / 100f : 1f;
        void Give()
        {
            float percent = Mathf.Round(pct);
            if (Mathf.Approximately(percent, given)) return;
            given = percent;
            hero.Stats.RemoveSource(this);
            if (percent > 0f) hero.Stats.Add(new[] { StatMod.Pct(Stat.AttackSpeed, percent / 100f) }, this);
        }
    }

    /// rule.2 混调: the set itself puts 火 in the bullets, with three pieces 冰 too (so any three can react). 火 on an enemy that
    /// still carries 冰, or the other way round, bursts: blast% of a shot, at most once every gap s. Five pieces: the burst
    /// also hits the enemies within radius.
    sealed class MixRuleFx : GearFx
    {
        float readyAt;
        Enemy due;
        internal int Count { get; private set; }

        internal override int Affix(string id) => id is "fire" or "ice" ? Mathf.RoundToInt(N(id, 0)) : 0;
        internal override void RoomStart() => due = null;
        internal override void Hit(in HitEvent e)
        {
            if (tier < 2 || due || !Direct(e) || Time.time < readyAt || !(e.target is Enemy foe) || !foe.Status) return;
            bool meets = e.element == Element.Fire ? foe.Status.Has(StatusDef.Chill) || foe.Status.Has(StatusDef.Frozen)
                       : e.element == Element.Ice && foe.Status.Has(StatusDef.Burn);
            if (!meets) return;
            due = foe;   // next frame, outside this hit
            readyAt = Time.time + N("gap", .8f);
        }
        internal override void Tick(float dt)
        {
            if (!due) { due = null; return; }
            var at = due;
            due = null;
            Count++;
            float x = at.X, depth = at.Depth, radius = N("radius", 0);
            int damage = Blow(N("blast", 60));
            FxClip.Play("hazard-blast", Floor.Point(x, depth, .5f), Floor.Order(depth) + 14, width: Mathf.Max(1.4f, radius * 1.8f), seconds: .4f, share: true);
            GameAudio.At(GameAudio.Cue.ReactSteam, x);
            foreach (var e in Enemy.AttackTargets.ToArray())
                if (e && e.Alive && (e == at || radius > 0f && Mathf.Abs(e.X - x) <= radius + e.halfWidth && Mathf.Abs(e.Depth - depth) <= radius * .6f))
                    DamageSystem.Tick(e, hero, damage, Element.Fire, DamageSource.Effect);
        }
    }

    /// rule.3 随从 (主创 12-28, 共生 before): felling a grunt brings a follower of the summon core more often (follow, points of a
    /// percent on PlayerController.PassiveChance); three pieces: `followers` more may be out at once, and a boss, who has no
    /// grunts about, brings one each time it loses boss% of its health. Five pieces: the blast a follower ends with is burst%
    /// wider. Without the core learned nobody comes.
    sealed class FollowerRuleFx : NumbersFx
    {
        readonly Dictionary<Enemy, float> bosses = new Dictionary<Enemy, float>();   // the share of health the next one comes from
        /// For the checks: times a boss's lost health asked for one.
        internal int Asked { get; private set; }

        internal override void RoomStart() => bosses.Clear();
        internal override void Tick(float dt)
        {
            float step = N("boss", 0) / 100f;
            if (step <= 0f) return;
            foreach (var e in Enemy.All)
            {
                if (!e || !e.Alive || !e.isBoss || e.maxHp <= 0) continue;
                float left = Mathf.Clamp01(e.hp / (float)e.maxHp);
                if (!bosses.TryGetValue(e, out float from)) { bosses[e] = left; continue; }
                if (left > from - step + .0001f) continue;
                bosses[e] = from - step;
                Asked++;
                hero.AddFollower(null);
                break;   // one a frame
            }
        }
    }

    /// rule.4 超频: only numbers, always on. move, aspd (% of the stat), def (% less damage taken), hp (% of max health); a
    /// negative one is the set's price.
    sealed class FrameRuleFx : GearFx
    {
        internal override void On() => hero.Stats.Add(new[]
        {
            StatMod.Pct(Stat.MoveSpeed, N("move", 0) / 100f), StatMod.Pct(Stat.AttackSpeed, N("aspd", 0) / 100f),
            StatMod.Pct(Stat.DamageTaken, -N("def", 0) / 100f),
        }, this);
        internal override float HealthScale => 1f + N("hp", 0) / 100f;
    }

    /// rule.5 架挡 (主创 12-28, 铁闸 before): hp% more health. Three pieces: a blow caught by 长按 K (stood through or 精准) loads
    /// one shot; the next J leaves as a fully charged one, without the hold and without the rest after a charged shot. Five
    /// pieces: loaded by a 精准 catch it is sure to be a critical hit. It is told by the full charge's own light, which stays on
    /// the hero until the shot is gone. One at most; kept in the bag (0 none, 1 loaded, 2 loaded by a 精准 one), so a door does not take it.
    sealed class BraceRuleFx : GearFx
    {
        internal const string Key = "rule.5.brace";
        internal override float HealthScale => 1f + N("hp", 0) / 100f;
        internal bool Loaded => tier >= 2 && (Bag?.RunNum(Key) ?? 0f) > 0f;
        internal bool Sure => Loaded && tier >= 3 && Bag.RunNum(Key) > 1f;

        internal override void Caught(bool precise)
        {
            if (tier < 2 || Bag is not { } bag) return;
            bag.SetRunNum(Key, Mathf.Max(bag.RunNum(Key), precise ? 2f : 1f));
            FxClip.Play("draw-glint", hero.Center, hero.Body.SortingOrder + 9, width: .9f, share: true);
            GameAudio.At(GameAudio.Cue.AmmoLoad, hero.Body.x);
        }
        internal void Spend() => Bag?.SetRunNum(Key, 0f);
    }
}
