using UnityEngine;

namespace ScholayGame
{
    public partial class PlayerController
    {
        // How far a hurt stagger slides per unit of its starting speed: Update moves it by vx and slows vx by 0.002 a
        // second for the .28 s it lasts (TakeHit).
        static readonly float HurtSlide = (1f - Mathf.Pow(.002f, .28f)) / -Mathf.Log(.002f);

        /// 钩人 (Enemy.Hook.cs): a tether's hook has just hurt this hero. It is dragged along the floor to toX: its hurt
        /// stagger slides it there, or a knock-down throws it there. False when the blow did not stagger it (霸体, 硬扛,
        /// a shield that took it all, a precise catch), which leaves it where it is. Co-op guests see it slide (the
        /// position the host sends; a guest's own hero is not walked ahead while it is hurt or down).
        internal bool Yank(float toX)
        {
            toX = Mathf.Clamp(toX, minX, maxX);
            if (State == PlayerState.Hurt) { vx = (toX - body.x) / HurtSlide; return true; }
            if (State == PlayerState.Down && phase == 0 && vz > 0f)
            {   // it flies for as long as it takes to fall back to the floor from where it is
                float air = (vz + Mathf.Sqrt(vz * vz + 2f * Gravity * Mathf.Max(0f, body.height))) / Gravity;
                vx = (toX - body.x) / Mathf.Max(.1f, air);
                return true;
            }
            return false;
        }
    }
}
