#if UNITY_ANDROID
using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace ScholayGame
{
    /// Android: the checked apk goes to the system's own installer (PackageInstaller), which asks the player and keeps the saves. The new
    /// apk must carry the same signing key as the one installed, or the system refuses it. Editor/AndroidInstallPermission.cs adds the permission.
    internal static partial class GameUpdate
    {
        const string Installer = "android.content.pm.extra.";
        static AndroidJavaObject Activity => new AndroidJavaClass("com.unity3d.player.UnityPlayer").GetStatic<AndroidJavaObject>("currentActivity");

        /// False once the player has been sent to the system page that allows it.
        static bool MayInstall()
        {
            using var activity = Activity; using var packages = activity.Call<AndroidJavaObject>("getPackageManager");
            if (packages.Call<bool>("canRequestPackageInstalls")) return true;
            using var uri = new AndroidJavaClass("android.net.Uri").CallStatic<AndroidJavaObject>("parse", "package:" + Application.identifier);
            using var page = new AndroidJavaObject("android.content.Intent", "android.settings.MANAGE_UNKNOWN_APP_SOURCES", uri);
            activity.Call("startActivity", page);
            return false;
        }

        static void Install(string apk)
        {
            long size = new FileInfo(apk).Length;
            Task.Run(() =>
            {
                AndroidJNI.AttachCurrentThread();
                try
                {
                    using var activity = Activity; using var packages = activity.Call<AndroidJavaObject>("getPackageManager");
                    using var installer = packages.Call<AndroidJavaObject>("getPackageInstaller");
                    using var ask = new AndroidJavaObject("android.content.pm.PackageInstaller$SessionParams", 1);   // MODE_FULL_INSTALL
                    ask.Call("setAppPackageName", Application.identifier); ask.Call("setSize", size);
                    int id = installer.Call<int>("createSession", ask);
                    using var session = installer.Call<AndroidJavaObject>("openSession", id);
                    using (var into = session.Call<AndroidJavaObject>("openWrite", "game", 0L, size))
                    {
                        using var from = File.OpenRead(apk);
                        var buffer = new byte[1 << 20]; int n;
                        while ((n = from.Read(buffer, 0, buffer.Length)) > 0) into.Call("write", (sbyte[])(Array)buffer, 0, n);
                        session.Call("fsync", into); into.Call("close");
                    }
                    // the answer comes back as this activity's new intent (Answered)
                    using var type = activity.Call<AndroidJavaObject>("getClass");
                    using var back = new AndroidJavaObject("android.content.Intent", activity, type);
                    using var pending = new AndroidJavaClass("android.app.PendingIntent").CallStatic<AndroidJavaObject>("getActivity", activity, id, back, 0x02000000 | 0x08000000);   // MUTABLE | UPDATE_CURRENT
                    using var sender = pending.Call<AndroidJavaObject>("getIntentSender");
                    session.Call("commit", sender); session.Call("close");
                }
                catch (Exception e) { OnMain(() => { Say(e.ToString()); To(Stage.Failed, "没能打开安装器。再试一次。"); }); }
                finally { AndroidJNI.DetachCurrentThread(); }
            });
        }

        static float nextAnswer;
        /// What the installer says: it wants the player to confirm (its own page opens), or it refused.
        static void Answered()
        {
            if (Now != Stage.Ready || Time.unscaledTime < nextAnswer) return;
            nextAnswer = Time.unscaledTime + .5f;
            using var activity = Activity; using var intent = activity.Call<AndroidJavaObject>("getIntent");
            int status = intent.Call<int>("getIntExtra", Installer + "STATUS", -99);
            if (status == -99) return;
            using var none = new AndroidJavaObject("android.content.Intent"); 
            if (status == -1)
            {
                using var confirm = intent.Call<AndroidJavaObject>("getParcelableExtra", "android.intent.extra.INTENT");
                activity.Call("setIntent", none); activity.Call("startActivity", confirm);
                return;
            }
            string why = intent.Call<string>("getStringExtra", Installer + "STATUS_MESSAGE");
            activity.Call("setIntent", none);
            Say($"installer: {status} {why}");
            if (status == 3) return;   // the player said no: 安装 stays there
            To(Stage.Failed, status switch { 6 => "手机空间不够，腾出地方再试。", 5 or 7 => "手机不让装在旧版上，告诉做游戏的人。", _ => "没装上。再试一次。" });
        }
    }
}
#endif
