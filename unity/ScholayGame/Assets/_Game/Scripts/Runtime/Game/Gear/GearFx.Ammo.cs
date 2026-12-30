using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // The worn pieces that work on the bullets' attribute (AmmoLoadout): 纸王冠, 导览旗, and 技艺 25's step. Nothing here writes a
    // word on screen: the lamps over the head, light and sound tell it.

    /// boss.4.讲解员胸牌 导览旗: the attribute triggers faster% sooner, the same for all four (主创 12-21: no piece gives one hero
    /// more than another).
    sealed class GuideFlagFx : GearFx
    {
        internal override float TriggerStep => 1f + N("faster", 50) / 100f;
    }

    /// boss.1.纸王冠: an enemy the hero fells drops a chalk stub chance% of the time (it lies keep s); walked over, the next
    /// trigger comes sooner shots sooner.
    sealed class PaperCrownFx : GearFx
    {
        internal override void Kill(in HitEvent e)
        {
            if (e.owner != (ICombatant)hero || !(e.target is Enemy dead) || Random.value * 100f >= N("chance", 20)) return;
            GearChalk.Drop(hero, this, dead.X, dead.Depth, N("keep", 15));
        }
        internal void Picked() => hero.Rounds.Sooner(Mathf.Max(1, Mathf.RoundToInt(N("sooner", 3))));
    }

    /// 技艺 25: a critical hit brings the next trigger one shot sooner (once a shot: not more often than every quarter second).
    sealed class CritStepFx : GearFx
    {
        internal const int At = 25;
        float nextAt;
        internal override void Hit(in HitEvent e)
        {
            if (!e.crit || !Direct(e) || Time.time < nextAt) return;
            nextAt = Time.time + .25f;
            hero.Rounds.Sooner(1);
        }
    }

}
