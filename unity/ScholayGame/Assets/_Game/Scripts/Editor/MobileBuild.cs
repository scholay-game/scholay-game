using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    /// Phone builds. The default is a test build that measures memory and frame rate (Runtime/Debug/MobileProbe.cs).
    /// Batch mode: -buildTarget Android|iOS -executeMethod ScholayGame.EditorTools.MobileBuild.Android|IOS|IOSSimulator
    /// Android writes an .apk; iOS writes an Xcode project (scripts/build-mobile.sh signs it).
    /// SCHOLAY_BUILD_VERSION: X.Y.Z, the same as the desktop players' (co-op needs it); SCHOLAY_BUILD_OUTPUT: where to; SCHOLAY_APPLE_TEAM: the signing team.
    public static class MobileBuild
    {
        const string Id = "com.scholay.game";
        /// SCHOLAY_RELEASE=1: a player for players (TestFlight, the update channel), without the probe and the test driver.
        static bool Release => System.Environment.GetEnvironmentVariable("SCHOLAY_RELEASE") == "1";

        public static void Android()
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, Id);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Minimal);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            EditorUserBuildSettings.buildAppBundle = false;
            Build(BuildTarget.Android, BuildTargetGroup.Android, "ScholayGame.apk");
        }

        /// For the iOS Simulator on an Apple silicon Mac: starts, pages and layout only, its speed says nothing about a phone.
        public static void IOSSimulator()
        {
            PlayerSettings.iOS.simulatorSdkArchitecture = AppleMobileArchitectureSimulator.ARM64;
            IOS(iOSSdkVersion.SimulatorSDK);
        }

        public static void IOS() { IOS(iOSSdkVersion.DeviceSDK); }

        static void IOS(iOSSdkVersion sdk)
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, Id);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.iOS, ManagedStrippingLevel.Minimal);
            PlayerSettings.iOS.sdkVersion = sdk;
            if (Release) PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneOnly;   // no iPad was ever tried, and a device once offered cannot be taken back
            PlayerSettings.iOS.appleEnableAutomaticSigning = true;
            PlayerSettings.iOS.appleDeveloperTeamID = System.Environment.GetEnvironmentVariable("SCHOLAY_APPLE_TEAM") ?? "";
            Build(BuildTarget.iOS, BuildTargetGroup.iOS, "xcode");
        }

        static void Build(BuildTarget target, BuildTargetGroup group, string name)
        {
            string dir = System.Environment.GetEnvironmentVariable("SCHOLAY_BUILD_OUTPUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../builds/mobile-dev"));
            Directory.CreateDirectory(dir);
            // the phones' own build number: 0.4.2 is 4002, three digits each (the test packages up to 0.4.91 were 491)
            if (System.Version.TryParse(System.Environment.GetEnvironmentVariable("SCHOLAY_BUILD_VERSION"), out var v) && v.Build >= 0)
            {
                int code = v.Major * 1000000 + v.Minor * 1000 + v.Build;
                PlayerSettings.Android.bundleVersionCode = code;
                PlayerSettings.iOS.buildNumber = code.ToString();
            }
            var report = BuildGame.Stamped(new BuildPlayerOptions
            {
                scenes = new[] { LanMenu.LobbyPath, LevelBuilder.LevelScene },
                locationPathName = Path.Combine(dir, name),
                target = target,
                targetGroup = group,
                options = (Release ? BuildOptions.None : BuildOptions.Development) | BuildOptions.CompressWithLz4HC,
            });
            var s = report.summary;
            Debug.Log($"[MobileBuild] {target}: {s.result}, {s.totalErrors} errors, {s.totalSize / (1024f * 1024f):0.0} MB, {s.totalTime.TotalSeconds:0} s");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
