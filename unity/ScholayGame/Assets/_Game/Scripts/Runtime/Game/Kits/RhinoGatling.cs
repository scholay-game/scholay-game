using UnityEngine;

namespace ScholayGame
{
    public partial class PlayerController
    {
        internal RhinoGatling rhinoGatling;
    }

    /// 12-21: the straight-bullet rotary gun with its fire / ice / shock rotation is gone. 铁花加特林 is a Ua move of
    /// RhinoRapidBuff now (a FireSupply of 40 shots of lobbed iron sparks). What is left here only keeps the
    /// controller's older calls compiling; nothing adds this component, so none of it ever runs. Once those calls are
    /// gone (PlayerController.cs, .RangedInput.cs, .SkillCasting.cs, LevelHud.PracticeBar.cs) this file can go too.
    internal sealed class RhinoGatling : MonoBehaviour
    {
        internal const string SkillId = RhinoRapidBuff.GatlingId;
        internal static bool Active(PlayerController p) => false;
        internal static bool FireEdge(PlayerController p, bool pressed) => false;
        internal static void Withdraw(PlayerController p) { }
        internal bool IsUsing(Skill action) => false;
        internal bool Tick(float dt, Vector2 movement, bool hop, bool interrupt) => false;
    }
}
