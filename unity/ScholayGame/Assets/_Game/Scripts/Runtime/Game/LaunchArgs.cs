using System;

namespace ScholayGame
{
    /// The launch arguments. An iPhone app is not handed its own, so phone test builds there read them from the environment
    /// variable SCHOLAY_ARGS (xcrun devicectl device process launch -e).
    static class LaunchArgs
    {
        public static string[] Get()
        {
#if UNITY_IOS && DEVELOPMENT_BUILD && !UNITY_EDITOR
            string line = Environment.GetEnvironmentVariable("SCHOLAY_ARGS");
            if (!string.IsNullOrEmpty(line)) return ("app " + line).Split(' ', StringSplitOptions.RemoveEmptyEntries);
#endif
            return Environment.GetCommandLineArgs();
        }
    }
}
