namespace ScholayGame
{
    internal static class SkillStudyRules
    {
        // Six chapters yield 18 study points, before the cycle boss and optional rewards.
        internal static int Cost(int stage) => stage switch { 0 => 0, 1 or 2 => 3, 3 => 6, _ => -1 };

        internal static bool CanStudyStage(int stage, bool coreKnown, bool middleAKnown, bool middleBKnown) =>
            stage switch
            {
                0 => true,
                1 or 2 => coreKnown,
                3 => coreKnown && (middleAKnown || middleBKnown),
                _ => false
            };
    }
}
