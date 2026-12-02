// Builds the lobby and campaign for Windows x64 or universal macOS from the Scholay menu or -executeMethod.
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class BuildGame
    {
        static readonly string[] Scenes = { LanMenu.LobbyPath, LevelBuilder.LevelScene };

        [MenuItem("Scholay/Build Mac (Development)")]
        public static void MacDevelopment() { Build(true, BuildTarget.StandaloneOSX); }

        [MenuItem("Scholay/Build Mac (Release)")]
        public static void MacRelease() { Build(false, BuildTarget.StandaloneOSX); }

        [MenuItem("Scholay/Build Windows (Development)")]
        public static void WindowsDevelopment() { Build(true, BuildTarget.StandaloneWindows64); }

        [MenuItem("Scholay/Build Windows (Release)")]
        public static void WindowsRelease() { Build(false, BuildTarget.StandaloneWindows64); }

        static void Build(bool development, BuildTarget target)
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            bool mac = target == BuildTarget.StandaloneOSX;
            string folder = (mac ? "mac" : "windows") + (development ? "-dev" : "-release");
            string dir = System.Environment.GetEnvironmentVariable("SCHOLAY_BUILD_OUTPUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(repo, "builds", folder);
            Directory.CreateDirectory(dir);

            // one universal app: runs natively on Apple silicon and Intel Macs
#if UNITY_STANDALONE_OSX
            if (mac) UnityEditor.OSXStandalone.UserBuildSettings.architecture = UnityEditor.Build.OSArchitecture.x64ARM64;
#endif
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "org.scholay.community.game");

            var options = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = Path.Combine(dir, mac ? "ScholayGame.app" : "ScholayGame.exe"),
                target = target,
                targetGroup = BuildTargetGroup.Standalone,
                options = development ? BuildOptions.Development : BuildOptions.None,
            };
            string version = System.Environment.GetEnvironmentVariable("SCHOLAY_BUILD_VERSION");
            string previousVersion = PlayerSettings.bundleVersion;
            bool overrideVersion = !string.IsNullOrEmpty(version) && version != previousVersion;
            BuildReport report;
            try
            {
                if (overrideVersion) PlayerSettings.bundleVersion = version;
                report = BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                if (overrideVersion) PlayerSettings.bundleVersion = previousVersion;
            }
            var s = report.summary;
            Debug.Log($"[BuildGame] {(development ? "development" : "release")} -> {options.locationPathName}: {s.result}, " +
                      $"{s.totalErrors} errors, {s.totalWarnings} warnings, {s.totalSize / (1024f * 1024f):0.0} MB, {s.totalTime.TotalSeconds:0} s");
            if (Application.isBatchMode)
                EditorApplication.Exit(s.result == BuildResult.Succeeded && s.totalErrors == 0 ? 0 : 1);
        }
    }
}
