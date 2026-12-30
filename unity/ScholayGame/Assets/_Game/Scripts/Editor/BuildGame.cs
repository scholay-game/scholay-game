// Builds the lobby and campaign for Windows x64 or universal macOS from the Scholay menu or -executeMethod,
// and checks that the player scripts compile with Release settings (CompileReleaseScripts, run by Unity CI).
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Player;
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

        /// Not shipped: what Unity CI builds on the office servers for the co-op whole run (party-N in .github/scripts/unity-ci.sh).
        public static void LinuxDevelopment() { Build(true, BuildTarget.StandaloneLinux64); }

        /// The platforms the game ships on. Unity CI on GitHub's Linux image passes -releaseTargets StandaloneLinux64 instead.
        static readonly BuildTarget[] ReleaseTargets = { BuildTarget.StandaloneOSX, BuildTarget.StandaloneWindows64 };

        /// Compiles the player scripts the way a Release build does (no UNITY_EDITOR, no DEVELOPMENT_BUILD) without building
        /// a player. The editor compile can't see code that only breaks there: Dev's switches are constants in Release, so
        /// `Dev.God = true` in runtime code compiles in the editor and fails here (CS0131).
        /// Batch mode: -executeMethod ScholayGame.EditorTools.BuildGame.CompileReleaseScripts [-releaseTargets StandaloneOSX,StandaloneWindows64]
        /// Prints "[ReleaseScripts]" lines and exits 1 if a target fails. A target this editor has no build support for is skipped.
        public static void CompileReleaseScripts()
        {
            var targets = new List<BuildTarget>();
            string list = CommandLineValue("-releaseTargets");
            if (string.IsNullOrEmpty(list)) targets.AddRange(ReleaseTargets);
            else foreach (string name in list.Split(','))
            {
                if (System.Enum.TryParse(name.Trim(), out BuildTarget target)) { targets.Add(target); continue; }
                Debug.LogError($"[ReleaseScripts] Unknown build target '{name}'.");
                FinishReleaseScripts(false);
                return;
            }
            int failed = 0, skipped = 0;
            foreach (var target in targets)
            {
                bool? ok = CompileReleaseScriptsFor(target);
                if (ok == null) skipped++;
                else if (ok == false) failed++;
            }
            Debug.Log($"[ReleaseScripts] {failed} of {targets.Count - skipped} targets failed" + (skipped > 0 ? $", {skipped} skipped." : "."));
            FinishReleaseScripts(failed == 0);
        }

        /// True if the target's Release player scripts compile, false if not, null if this editor can't build for it.
        static bool? CompileReleaseScriptsFor(BuildTarget target)
        {
            var group = BuildPipeline.GetBuildTargetGroup(target);
            if (!BuildPipeline.IsBuildTargetSupported(group, target))
            {
                Debug.LogWarning($"[ReleaseScripts] SKIP {target}: this editor has no build support for it.");
                return null;
            }
            var errors = new List<string>();
            Application.LogCallback collect = (message, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception) errors.Add(message);
            };
            string output = FileUtil.GetUniqueTempPathInProject();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            ScriptCompilationResult result;
            Application.logMessageReceived += collect;
            try
            {
                result = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings
                {
                    target = target,
                    group = group,
                    subtarget = (int)StandaloneBuildSubtarget.Player,
                    options = ScriptCompilationOptions.None,   // Release: no DevelopmentBuild, no Assertions
                }, output);
            }
            finally
            {
                Application.logMessageReceived -= collect;
                FileUtil.DeleteFileOrDirectory(output);
            }
            int assemblies = result.assemblies?.Count ?? 0;
            bool ok = assemblies > 0 && errors.Count == 0;
            Debug.Log($"[ReleaseScripts] {target}: {(ok ? "OK" : "FAILED")}, {assemblies} assemblies, {errors.Count} errors, " +
                      $"{clock.Elapsed.TotalSeconds:0.0} s");
            return ok;
        }

        static void FinishReleaseScripts(bool ok)
        {
            Debug.Log($"[ReleaseScripts] STATUS {(ok ? "OK" : "FAILED")}");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static string CommandLineValue(string name)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        static void Build(bool development, BuildTarget target)
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            bool mac = target == BuildTarget.StandaloneOSX;
            bool linux = target == BuildTarget.StandaloneLinux64;
            string folder = (mac ? "mac" : linux ? "linux" : "windows") + (development ? "-dev" : "-release");
            string dir = System.Environment.GetEnvironmentVariable("SCHOLAY_BUILD_OUTPUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(repo, "builds", folder);
            Directory.CreateDirectory(dir);

            // This is the setting used by the Mac module's UserBuildSettings.architecture setter.
            // Use the core API so editors installed with only Windows Build Support can compile this file.
            if (mac) EditorUserBuildSettings.SetPlatformSettings(BuildPipeline.GetBuildTargetName(target),
                "Architecture", UnityEditor.Build.OSArchitecture.x64ARM64.ToString());
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "com.scholay.game");

            var options = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = Path.Combine(dir, mac ? "ScholayGame.app" : linux ? "ScholayGame.x86_64" : "ScholayGame.exe"),
                target = target,
                targetGroup = BuildTargetGroup.Standalone,
                // The release is packed with LZ4HC: the pictures are stored uncompressed (pixel art, kept exact) and pack to a
                // fraction of their size; reading them back is a block decompression, far cheaper than the disk time it saves.
                // The development build stays unpacked (it is rebuilt all day); SCHOLAY_BUILD_LZ4HC=1 packs it too, to measure.
                options = development
                    ? BuildOptions.Development | (System.Environment.GetEnvironmentVariable("SCHOLAY_BUILD_LZ4HC") == "1" ? BuildOptions.CompressWithLz4HC : BuildOptions.None)
                    : BuildOptions.CompressWithLz4HC,
            };
            // How a player that has never run opens; after that GraphicsSettings puts a release's window as the player left it.
            var previousMode = PlayerSettings.fullScreenMode;
            BuildReport report;
            try
            {
                PlayerSettings.fullScreenMode = development ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
                report = Stamped(options);
            }
            finally { PlayerSettings.fullScreenMode = previousMode; }
            var s = report.summary;
            Debug.Log($"[BuildGame] {(development ? "development" : "release")} -> {options.locationPathName}: {s.result}, " +
                      $"{s.totalErrors} errors, {s.totalWarnings} warnings, {s.totalSize / (1024f * 1024f):0.0} MB, {s.totalTime.TotalSeconds:0} s");
            if (Application.isBatchMode)
                EditorApplication.Exit(s.result == BuildResult.Succeeded && s.totalErrors == 0 ? 0 : 1);
        }

        /// Builds a player with SCHOLAY_BUILD_VERSION as its version (unset: the project's) and the lobby's stamp. Every platform goes
        /// through here: co-op refuses a player of another version (LanSession.Compatibility).
        internal static BuildReport Stamped(BuildPlayerOptions options)
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            string version = System.Environment.GetEnvironmentVariable("SCHOLAY_BUILD_VERSION");
            string previousVersion = PlayerSettings.bundleVersion;
            try
            {
                if (!string.IsNullOrEmpty(version)) PlayerSettings.bundleVersion = version;
                WriteStamp(repo);
                return BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                PlayerSettings.bundleVersion = previousVersion;
                AssetDatabase.DeleteAsset(BuildInfo.StampAsset);
            }
        }

        /// The lobby's version line (BuildInfo): CI run number or "local", the build day in China time, the commit.
        static void WriteStamp(string repo)
        {
            string number = System.Environment.GetEnvironmentVariable("SCHOLAY_BUILD_NUMBER");
            if (string.IsNullOrEmpty(number)) number = "local";
            string commit = System.Environment.GetEnvironmentVariable("SCHOLAY_BUILD_COMMIT");
            if (string.IsNullOrEmpty(commit)) commit = Git(repo, "rev-parse HEAD");
            string order = System.Environment.GetEnvironmentVariable("SCHOLAY_BUILD_ORDER");   // a container may not be let into the repository
            if (string.IsNullOrEmpty(order)) order = Git(repo, "show -s --format=%ct " + commit);
            if (commit.Length > 8) commit = commit.Substring(0, 8);
            string day = System.DateTimeOffset.UtcNow.ToOffset(System.TimeSpan.FromHours(8)).ToString("MM-dd");
            File.WriteAllText(Path.Combine(repo, "unity/ScholayGame", BuildInfo.StampAsset), $"{number}\n{day}\n{commit}\n{order}\n");
            AssetDatabase.ImportAsset(BuildInfo.StampAsset, ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"[BuildGame] stamp: build {number}, {day}, {commit}, {order}");
        }

        static string Git(string repo, string ask)
        {
            try
            {
                var git = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git", ask)
                    { WorkingDirectory = repo, RedirectStandardOutput = true, UseShellExecute = false });
                string answer = git.StandardOutput.ReadToEnd().Trim();
                git.WaitForExit();
                return git.ExitCode == 0 ? answer : "";
            }
            catch (System.Exception) { return ""; }
        }
    }
}
