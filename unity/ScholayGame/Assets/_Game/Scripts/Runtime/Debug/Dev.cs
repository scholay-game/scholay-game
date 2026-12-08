namespace ScholayGame
{
    /// Developer-mode switches read by gameplay code.
    /// In the editor and in Development Builds they are live fields the developer panel (DevMode, F1) changes.
    /// In release builds they are constants, so every cheat branch compiles away and players can't turn them on.
    public static class Dev
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public const bool Available = true;
        public static bool God, InfiniteAmmo, NoCooldown, RageLock, Endless, ShowHitboxes, ShowWeaponMounts, ShowInput, Paused;
        /// Game speed chosen in the panel (1 = normal). Hit-stop returns to this instead of 1.
        public static float TimeScale = 1f;

        public static void ResetAll()
        {
            God = InfiniteAmmo = NoCooldown = RageLock = Endless = ShowHitboxes = ShowWeaponMounts = ShowInput = Paused = false;
            TimeScale = 1f;
        }

        /// Automated checks switch God off around a hit they must take. In release builds God is a constant, so this does nothing.
        public static void SetGod(bool on) => God = on;
#else
        public const bool Available = false;
        public const bool God = false, InfiniteAmmo = false, NoCooldown = false, RageLock = false, Endless = false, ShowHitboxes = false, ShowInput = false, Paused = false;
        public const float TimeScale = 1f;
        public static void ResetAll() { }
        public static void SetGod(bool on) { }
#endif
        /// Time scale the game should run at when it isn't frozen by a hit-stop.
        public static float BaseTimeScale => Paused ? 0f : TimeScale;
    }
}
