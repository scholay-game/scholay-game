using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// What the hero's worn pieces do to enemies (装备词条, PlayerController.GearFx.cs and GearFx.cs). The enemy asks its
    /// target when it winds up (听诊器 warns earlier: the wind-up, and the warning on the floor with it, lasts that much
    /// longer). The pieces' hits put it to sleep (麻醉针) or make it give up (议长法袍); 牛犀犀's storm pulls it in.
    public partial class Enemy
    {
        float gearSleepReady;
        bool gearDownRolled;
        /// The wind-up it is in (or last was in), in seconds: checks read it (GearFxCheck).
        internal float WindupTotal => windupTotal;

        /// Wind-up seconds with the hero's warning pieces: the warning shows that much earlier. `move` names it,
        /// `big` is a boss's move with a cool-down or an elite's own move (听诊器).
        float GearWarn(float seconds, string move, bool big)
        {
            return target ? seconds + target.GearWarning(this, move, big) : seconds;
        }

        /// 麻醉针: asleep (stunned, whatever its poise) for `seconds`, then not again for `again` seconds. Not a boss.
        internal bool GearSleep(float seconds, float again)
        {
            if (isBoss || !Alive || Time.time < gearSleepReady) return false;
            if (State == EnemyState.Air || State == EnemyState.Down || State == EnemyState.GetUp || State == EnemyState.Dead) return false;
            gearSleepReady = Time.time + seconds + again;
            if (Cloaked) EndAmbush(true);
            Stun(seconds, 0f, false);
            SleepBubble.Over(this, seconds);   // the bubble, no 「Zz」 (12-18)
            return true;
        }

        /// 牛犀犀's storm draws it toward `toX` instead of knocking it away (a flinch's slide is turned round; a
        /// poised elite is moved `pull` along the floor). Not a boss; it stops short of the hero.
        internal void GearPull(float toX, float pull)
        {
            if (isBoss || !Alive) return;
            float gap = toX - body.x, dir = Mathf.Sign(gap);
            if (Mathf.Abs(gap) < 1.1f) { if (State == EnemyState.Stun) vx = 0f; return; }
            if (State == EnemyState.Stun && Mathf.Abs(vx) > .01f) vx = Mathf.Abs(vx) * dir;
            else body.x = Mathf.Clamp(body.x + dir * Mathf.Min(pull, Mathf.Abs(gap) - 1.1f), minX, maxX);
        }

        /// 议长法袍: knocked off its feet, it may give up on the spot (once each time it goes down). Not a boss.
        internal bool GearSurrender(ICombatant by, float chance)
        {
            if (isBoss || !Living || gearDownRolled) return false;
            if (State != EnemyState.Air && State != EnemyState.Down) return false;
            gearDownRolled = true;
            if (Random.value >= chance) return false;
            GearSign.Show(Center + Vector3.up * (bodyHeight * visualScale * .6f), "gear-boss-4-guide-flag", Color.white);   // a white flag goes up
            DamageSystem.Tick(this, by, hp * 2 + 50, Element.None, DamageSource.Effect);
            return true;
        }

    }
}
