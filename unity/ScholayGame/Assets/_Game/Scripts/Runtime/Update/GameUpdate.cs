using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ScholayGame
{
    /// The game's own update from the office server (主创 2026-12-28). At the first page it asks http://<office>/download/update/<channel>.txt:
    /// the first line is a signature, the rest a JSON sheet with the version, each platform's file, its size and SHA-256. The
    /// connection is plain http, so nothing on it is believed: the sheet must carry the signature of the key whose public half is
    /// below (the private one is in the Keychain of the build Mac, scripts/update-channel.py), and the package the sheet's SHA-256.
    /// The address is the package's own (Resources/RecordsServer.txt, the server that also takes the play records); a sheet names files only.
    /// Outside the office nobody answers and nothing is shown.
    ///
    /// Desktop: the package is unpacked beside the game, the game quits, and a small script swaps the two and opens the new one. The old
    /// one stays until the new one has reached its first page; if the new one dies before that, the script puts the old one back.
    /// Launch arguments, for checks: -updateServer host[:port], -updateChannel test (or a file update-channel.txt in the save
    /// directory), -updateNow (does not wait for a click), -updatePage (goes to 有新版 by itself, for pictures). None of them gets past the signature.
    internal static partial class GameUpdate
    {
        internal enum Stage { None, Found, Loading, Checking, Unpacking, Ready, Failed }

        [Serializable] internal sealed class Package { public string name, sha256, version; public long size, unpacked; }
        [Serializable] internal sealed class Sheet
        {
            public string channel, version, date, coopFrom;
            public long build;         // tells two packages of one version apart (BuildInfo.Order); 0: not told
            public int serial;          // goes up with every sheet: an old sheet played back is refused
            public bool back;           // this sheet takes players back to an older version on purpose
            public string[] changes;
            public Package mac, windows, android, ios;
        }

        // RSA 3072, public half (scripts/update-channel.py key)
        const string Modulus = "v1rT1GZKFShvMAPEsaLQXjy1np+z1U1GV9GR0uFszeVO4YagtJ3X/7uYsNej93V7Je4+a/a3czfVVNo0dyDhvc3oMtTU0sx+0fk7D3r0DIdsmGzdhnKvHYyHaMoNzlPK9YlhFnCAsqxfZkQIfgfA9VzkU81M7Kdbefp5C7C6dJUXVFVhS0FlxpioGVVwoY8yGD0+RUuH0C2p948cYxOSqEqdwaA5ssoS8ITRZ4Lk7u1n0TBemTKaY9tEMeok+PknavllNz4gNZATpiTThZM09KM5mK9rhvehGIiQkXmJ+aXTg+nhD4GCZ4d+y3gKGPIVM8zbUqP+AcOcwoFbogx7SeiLN83b+s8BZa4vxYfWB0pHvAenMKqMHPS5T16cytP3X4Dd16w2sikDuPFUDRGLvkYuBQ3pxUTQzZqOTAG4bY/15fgnGp7STu3qu+EWGqBFKPt6cpbFTMbVn6gzj5BtKAxOd9rZMl+ovXMARDTQjPcGsaA8IZcIlWQneyrPBTW5";
        const int SheetLimit = 64 * 1024;
        const float Again = 900f;

        internal static Stage Now { get; private set; }
        internal static Sheet News { get; private set; }
        internal static string Trouble { get; private set; }       // why Failed, for the player
        internal static int Changes { get; private set; }          // goes up when the menu should draw again
        internal static float Progress => News == null || Mine(News) is not { size: > 0 } p ? 0 : Mathf.Clamp01((float)((double)Interlocked.Read(ref got) / p.size));
        internal static bool Busy => Now is Stage.Loading or Stage.Checking or Stage.Unpacking;
        /// The player's other half of the co-op rule: everyone needs the sheet's version.
        internal static bool NeededForCoop => News != null && System.Version.TryParse(News.coopFrom, out var from) && Current < from;
        internal static bool ByTestFlight => Platform == "ios";

        static long got;
        static float next = 2f;
        static string server, folder, dataPath, appRoot;
        static volatile bool asking;
        static CancellationTokenSource stop;
        static readonly Queue<Action> main = new();
        static HttpClient http;

        static System.Version Current => System.Version.TryParse(Application.version, out var v) ? v : new System.Version(0, 0, 0);
        static string Platform => Application.platform switch
        {
            RuntimePlatform.OSXPlayer => "mac", RuntimePlatform.WindowsPlayer => "windows",
            RuntimePlatform.Android => "android", RuntimePlatform.IPhonePlayer => "ios", _ => null
        };
        internal static Package Mine(Sheet s) => Platform switch { "mac" => s.mac, "windows" => s.windows, "android" => s.android, "ios" => s.ios, _ => null };

        /// A check runs behind the other windows; the game stands still there otherwise.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Checked() { if (Named != null) Application.runInBackground = true; }

        internal static bool Shown => Array.IndexOf(LaunchArgs.Get(), "-updatePage") >= 0;

        static string Named => LanProgress.CommandValue("-updateServer");
        static string Channel
        {
            get
            {
                string asked = LanProgress.CommandValue("-updateChannel");
                try { string f = Path.Combine(LanProgress.DataPath, "update-channel.txt"); if (asked == null && File.Exists(f)) asked = File.ReadAllText(f).Trim(); } catch (Exception) { }
                return asked == "test" ? "test" : "stable";
            }
        }
        static bool Allowed => Platform != null && (Named != null || !Application.isEditor && !Application.isBatchMode && !RecordSender.Tested);

        static void Say(string line) => Debug.Log("[Update] " + line);
        static void OnMain(Action act) { lock (main) main.Enqueue(act); }
        static void To(Stage stage, string trouble = null)
        {
            Now = stage; Trouble = trouble; Changes++;
            Say(stage + (trouble == null ? "" : ": " + trouble));
        }

        /// The menu, on every frame of a page outside a run.
        internal static void Tick()
        {
            while (true) { Action act; lock (main) { if (main.Count == 0) break; act = main.Dequeue(); } act(); }
            if (!Allowed) return;
            if (folder == null)
            {
                dataPath = LanProgress.DataPath; folder = Path.Combine(dataPath, "updates");
                // <the bundle> on a Mac, the folder of the exe on Windows
                appRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                if (Platform == "mac") appRoot = appRoot.TrimEnd('/');
                Arrived();
            }
#if UNITY_ANDROID
            if (Platform == "android") Answered();
#endif
            if (asking || Busy || Now is Stage.Ready || Time.unscaledTime < next) return;
            next = Time.unscaledTime + Again;
            string channel = Channel, known = (Resources.Load<TextAsset>("RecordsServer")?.text ?? "").Trim(), named = Named;
            asking = true;
            Task.Run(() =>
            {
                try { Ask(channel, named, known); }
                catch (Exception e) { OnMain(() => Say("nobody answers: " + e.GetType().Name)); }
                finally { asking = false; }
            });
        }

        // ---------------------------------------------------------------- the sheet

        static HttpClient Http => http ??= new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };

        static void Ask(string channel, string named, string known)
        {
            string at = named ?? known, text = null;
            try { text = Fetch(at, channel); }
            catch (Exception) when (named == null)
            {   // the server moved: it answers a call as it does for the play records
                string moved = RecordSender.Find(known);
                if (moved == null) throw;
                at = moved.Split(':')[0]; text = Fetch(at, channel);
            }
            var sheet = Read(text, channel, out string refused);
            OnMain(() =>
            {
                if (refused != null) { Say("sheet refused: " + refused); return; }
                if (!Wanted(sheet, out string why)) { Say($"{sheet.version} ({channel}, sheet {sheet.serial}): {why}"); if (Now == Stage.Found) { News = null; To(Stage.None); } return; }
                server = at;
                if (Now == Stage.Found && News.serial == sheet.serial) return;
                News = sheet; To(Stage.Found);
                if (Array.IndexOf(LaunchArgs.Get(), "-updateNow") >= 0) Take();
            });
        }

        static string Fetch(string at, string channel)
        {
            using var limit = new CancellationTokenSource(4000);
            using var reply = Http.GetAsync($"http://{at}/download/update/{channel}.txt", HttpCompletionOption.ResponseHeadersRead, limit.Token).GetAwaiter().GetResult();
            reply.EnsureSuccessStatusCode();
            using var body = reply.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
            using (limit.Token.Register(body.Dispose))
            {
                var bytes = new byte[SheetLimit + 1]; int n, size = 0;
                while (size < bytes.Length && (n = body.Read(bytes, size, bytes.Length - size)) > 0) size += n;
                if (size > SheetLimit) throw new IOException("too long");
                return Encoding.UTF8.GetString(bytes, 0, size);
            }
        }

        /// The sheet if its signature is ours, else null and why not.
        internal static Sheet Read(string text, string channel, out string refused)
        {
            refused = "not a sheet";
            int cut = text?.IndexOf('\n') ?? -1;
            if (cut <= 0) return null;
            string json = text.Substring(cut + 1);
            try
            {
                using var rsa = new RSACryptoServiceProvider { PersistKeyInCsp = false };
                rsa.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(Modulus), Exponent = new byte[] { 1, 0, 1 } });
                if (!rsa.VerifyData(Encoding.UTF8.GetBytes(json), Convert.FromBase64String(text.Substring(0, cut).Trim()), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                { refused = "wrong signature"; return null; }
                var sheet = JsonUtility.FromJson<Sheet>(json);
                if (sheet == null || sheet.channel != channel) { refused = "a sheet of another channel"; return null; }
                refused = null;
                return sheet;
            }
            catch (Exception e) when (e is FormatException or CryptographicException or ArgumentException) { return null; }
        }

        static bool Wanted(Sheet s, out string why)
        {
            why = null;
            string seenAt = Path.Combine(folder, "seen-" + s.channel);
            int seen = 0;
            try { if (File.Exists(seenAt)) int.TryParse(File.ReadAllText(seenAt), out seen); } catch (Exception) { }
            if (s.serial < seen) { why = $"older than sheet {seen}, refused"; return false; }
            if (s.serial > seen) try { Directory.CreateDirectory(folder); File.WriteAllText(seenAt, s.serial.ToString()); } catch (Exception) { }
            var p = Mine(s);
            if (p == null || string.IsNullOrEmpty(p.version) && string.IsNullOrEmpty(p.name)) { why = "nothing for this platform"; return false; }
            if (!System.Version.TryParse(s.version, out var v)) { why = "no version"; return false; }
            if (v == Current)
            {
                long mine = BuildInfo.Order;
                if (s.build == mine || s.build <= 0 || mine <= 0) { why = "this is it"; return false; }
                if (s.build < mine && !s.back) { why = "an older package of this version"; return false; }
            }
            if (v < Current && !s.back) { why = "older than this one"; return false; }
            if (Platform != "ios" && (p.name != Path.GetFileName(p.name) || p.name.StartsWith(".") || p.size <= 0 || p.sha256?.Length != 64)) { why = "no proper file"; return false; }
            return true;
        }

        // ---------------------------------------------------------------- download, check, unpack

        /// 更新: fetch it all, then the menu says it is Ready. The part already here is kept and gone on with.
        internal static void Take()
        {
            if (News == null || Busy) return;
            if (ByTestFlight) { Application.OpenURL("itms-beta://"); return; }
            var p = Mine(News);
            string cannot = Cannot(p);
            if (cannot != null) { To(Stage.Failed, cannot); return; }
            string version = News.version, url = $"http://{server}/download/{Uri.EscapeDataString(p.name)}";
            stop = new CancellationTokenSource();
            var token = stop.Token;
            To(Stage.Loading);
            Task.Run(() =>
            {
                try
                {
                    string file = Path.Combine(folder, p.name);
                    if (!File.Exists(file) || new FileInfo(file).Length != p.size) { Load(url, file, p, token); }
                    OnMain(() => To(Stage.Checking));
                    if (Hash(file, token) != p.sha256.ToLowerInvariant())
                    {
                        File.Delete(file);   // all of it again next time
                        throw new Bad("下载的文件不对，没有装。再试一次。");
                    }
                    if (Platform is "mac" or "windows") { OnMain(() => To(Stage.Unpacking)); Unpack(file, version); }
                    OnMain(() => { To(Stage.Ready); if (Array.IndexOf(LaunchArgs.Get(), "-updateNow") >= 0) Restart(); });
                }
                catch (OperationCanceledException) { OnMain(() => To(Stage.Found)); }
                catch (Bad e) { OnMain(() => To(Stage.Failed, e.Message)); }
                catch (Exception e)
                {
                    OnMain(() => { Say(e.ToString()); To(Stage.Failed, Full(e) ? "磁盘满了，腾出地方再试。" : "断开了。再点一次，从断的地方接着下。"); });
                }
            });
        }

        internal static void Stop() => stop?.Cancel();
        /// 这次先不更新: a failed one goes back to being offered.
        internal static void Later() { if (Now == Stage.Failed) To(Stage.Found); }

        sealed class Bad : Exception { internal Bad(string say) : base(say) { } }
        static bool Full(Exception e) => e is IOException && ((e.HResult & 0xffff) is 112 or 39 or 28 || e.Message.IndexOf("Disk full", StringComparison.OrdinalIgnoreCase) >= 0);

        static string Cannot(Package p)
        {
            if (Platform == "mac")
            {
                // opened straight from the downloads: macOS runs a copy from a read-only place
                if (appRoot.Contains("/AppTranslocation/") || appRoot.StartsWith("/Volumes/")) return "先退出游戏，把它拖进「应用程序」，再打开更新。";
                if (!appRoot.EndsWith(".app") || !Writable(Path.GetDirectoryName(appRoot))) return "游戏所在的文件夹不让改。把游戏拖到别的文件夹再试。";
            }
            if (Platform == "windows" && !Writable(appRoot)) return "游戏所在的文件夹不让改。把整个文件夹移到桌面或文档里再试。";
#if UNITY_ANDROID
            if (Platform == "android" && !MayInstall()) return "在手机上允许本游戏安装应用，回来再点一次。";
#endif
            try
            {
                Directory.CreateDirectory(folder);
                long here = 0;
                var part = new FileInfo(Path.Combine(folder, p.name + ".part")); if (part.Exists) here = part.Length;
                long need = Math.Max(0, p.size - here) + Math.Max(p.unpacked, p.size) + (200L << 20);
                long free = Free(folder);
                if (free > 0 && free < need) return $"{(Application.isMobilePlatform ? "手机空间" : "磁盘")}不够：要 {need / 1e9:0.0} GB，还剩 {free / 1e9:0.0} GB。";
            }
            catch (Exception e) { Say("free space unknown: " + e.GetType().Name); }
            return null;
        }

        static long Free(string dir)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var disk = new AndroidJavaObject("android.os.StatFs", dir); return disk.Call<long>("getAvailableBytes");   // DriveInfo is not there on Android
#else
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace;
#endif
        }

        static bool Writable(string dir)
        {
            try { string f = Path.Combine(dir, ".scholay-" + Guid.NewGuid().ToString("N")); File.WriteAllText(f, ""); File.Delete(f); return true; }
            catch (Exception) { return false; }
        }

        static void Load(string url, string file, Package p, CancellationToken token)
        {
            string part = file + ".part";
            for (int tries = 0; ; tries++)
            {
                long have = File.Exists(part) ? new FileInfo(part).Length : 0;
                if (have > p.size) { File.Delete(part); have = 0; }
                Interlocked.Exchange(ref got, have);
                if (have == p.size) break;
                try
                {
                    using var ask = new HttpRequestMessage(HttpMethod.Get, url);
                    if (have > 0) ask.Headers.Range = new RangeHeaderValue(have, null);
                    using var quiet = CancellationTokenSource.CreateLinkedTokenSource(token);
                    quiet.CancelAfter(15000);
                    using var reply = Http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, quiet.Token).GetAwaiter().GetResult();
                    if (reply.StatusCode == HttpStatusCode.NotFound) throw new Bad("服务器上没有这个包，告诉做游戏的人。");
                    reply.EnsureSuccessStatusCode();
                    bool on = reply.StatusCode == HttpStatusCode.PartialContent;
                    if (!on) Interlocked.Exchange(ref got, 0);
                    using var from = reply.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                    using var to = new FileStream(part, on ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read);
                    var buffer = new byte[256 * 1024]; int n;
                    using (quiet.Token.Register(from.Dispose))
                        while ((n = from.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            to.Write(buffer, 0, n);
                            if (Interlocked.Add(ref got, n) > p.size) throw new Bad("下载的文件不对，没有装。再试一次。");
                            quiet.CancelAfter(15000);   // fifteen seconds without a byte: cut off
                        }
                }
                catch (Bad) { File.Delete(part); throw; }
                catch (Exception e) when (!token.IsCancellationRequested && !Full(e))
                {
                    if (Interlocked.Read(ref got) > have) tries = 0;
                    if (tries >= 4) throw;
                    token.WaitHandle.WaitOne(2000);
                }
                token.ThrowIfCancellationRequested();
            }
            File.Delete(file);
            File.Move(part, file);
        }

        static string Hash(string file, CancellationToken token)
        {
            using var sha = SHA256.Create();
            using var read = File.OpenRead(file);
            var buffer = new byte[1 << 20]; int n;
            while ((n = read.Read(buffer, 0, buffer.Length)) > 0) { token.ThrowIfCancellationRequested(); sha.TransformBlock(buffer, 0, n, null, 0); }
            sha.TransformFinalBlock(buffer, 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
        }

        // On the game's own disk, so that the swap is a rename.
        static string Beside => Platform == "mac" ? Path.Combine(Path.GetDirectoryName(appRoot), ".scholay-update") : Path.Combine(appRoot, "_update");
        static string NewAt => Path.Combine(Beside, "new");

        static void Unpack(string zip, string version)
        {
            if (Directory.Exists(NewAt)) Directory.Delete(NewAt, true);
            Directory.CreateDirectory(NewAt);
            if (Platform == "mac")
            {   // ditto keeps the signature, the links and the right to run
                Run("/usr/bin/ditto", $"-x -k \"{zip}\" \"{NewAt}\"");
                if (!File.Exists(Path.Combine(NewAt, "ScholayGame.app/Contents/Info.plist"))) throw new Bad("包里没有游戏，没有装。");
                Run("/usr/bin/codesign", $"--verify --deep \"{Path.Combine(NewAt, "ScholayGame.app")}\"");
            }
            else
            {
                ZipFile.ExtractToDirectory(zip, NewAt);
                if (!File.Exists(Path.Combine(NewAt, "ScholayGame.exe"))) throw new Bad("包里没有游戏，没有装。");
            }
        }

        static void Run(string tool, string args)
        {
            using var p = Process.Start(new ProcessStartInfo(tool, args) { UseShellExecute = false, CreateNoWindow = true });
            p.WaitForExit();
            if (p.ExitCode != 0) throw new IOException($"{Path.GetFileName(tool)} says {p.ExitCode}");
        }

        // ---------------------------------------------------------------- swap

        static string Mark(string version, long build) => "to " + version + (build > 0 ? " " + build : "");

        /// The new version's first page: the swap worked, the old one and the package go.
        static void Arrived()
        {
            try
            {
                if (!Directory.Exists(folder)) return;
                string mark = Path.Combine(folder, "swap.txt"), alive = Path.Combine(folder, "alive");
                if (!File.Exists(mark)) return;
                string told = File.ReadAllText(mark).Trim();   // "to 0.4.2" written before the swap, "failed" by the script that put the old one back
                // the game that wrote it may be from before the package numbers, and this one may not know its own
                if (told == Mark(Application.version, 0) || told == Mark(Application.version, BuildInfo.Order) || BuildInfo.Order <= 0 && told.StartsWith(Mark(Application.version, 0) + " "))
                {
                    File.WriteAllText(alive, "");
                    if (Platform == "windows" && Directory.Exists(Beside)) File.WriteAllText(Path.Combine(Beside, "alive"), "");
                    Say("arrived at " + Application.version);
                    string beside = Beside, dir = folder;
                    Task.Run(() =>
                    {
                        Thread.Sleep(4000);   // the script looks for `alive` and lets go
                        try { if (Directory.Exists(beside)) Directory.Delete(beside, true); } catch (Exception) { }
                        foreach (var f in Directory.GetFiles(dir)) if (!Path.GetFileName(f).StartsWith("seen-")) try { File.Delete(f); } catch (Exception) { }
                    });
                    return;
                }
                Say("the swap did not happen: " + told);
                File.Delete(mark);
                NotSwapped = true; Changes++;
            }
            catch (Exception e) { Say(e.GetType().Name); }
        }
        /// The last try to swap came to nothing and this is still the old version.
        internal static bool NotSwapped { get; private set; }

        /// 重新打开: leaves the swap to a script and quits.
        internal static void Restart()
        {
            if (Now != Stage.Ready) return;
            try
            {
                string alive = Path.Combine(folder, "alive"); File.Delete(alive);
                if (Platform == "windows") File.Delete(Path.Combine(Beside, "alive"));
                File.WriteAllText(Path.Combine(folder, "swap.txt"), Mark(News.version, News.build));
#if UNITY_ANDROID
                if (Platform == "android") { Install(Path.Combine(folder, Mine(News).name)); return; }
#endif
                var again = Environment.GetCommandLineArgs().Skip(1).Where(a => a != "-updateNow" && a != "-updatePage").ToArray();
                if (Platform == "mac") MacSwap(alive, again); else WindowsRestart(again);
                Say("quitting for the swap");
                Application.Quit();
            }
            catch (Exception e) { Say(e.ToString()); To(Stage.Failed, "没能换上新版，还是原来的版本。再试一次。"); }
        }

        static string Sh(string s) => "'" + s.Replace("'", "'\\''") + "'";

        static void MacSwap(string alive, string[] again)
        {
            string script = Path.Combine(folder, "swap.sh");
            File.WriteAllText(script, string.Join("\n",
                "#!/bin/sh",
                "exec >" + Sh(Path.Combine(folder, "swap.log")) + " 2>&1",
                "app=" + Sh(appRoot) + "; side=" + Sh(Beside) + "; mark=" + Sh(Path.Combine(folder, "swap.txt")) + "; alive=" + Sh(alive),
                "pid=" + Process.GetCurrentProcess().Id,
                "start() { /usr/bin/open " + (Named != null ? "-g " : "") + "-n \"$app\"" + (again.Length > 0 ? " --args " + string.Join(" ", again.Select(Sh)) : "") + "; }",
                "n=0; while kill -0 $pid 2>/dev/null; do n=$((n+1)); [ $n -gt 120 ] && { echo failed > \"$mark\"; echo still-open; exit 1; }; sleep .5; done",
                "rm -rf \"$side/old.app\"",
                "mv \"$app\" \"$side/old.app\" || { echo failed > \"$mark\"; start; exit 1; }",
                "mv \"$side/new/ScholayGame.app\" \"$app\" || { mv \"$side/old.app\" \"$app\"; echo failed > \"$mark\"; start; exit 1; }",
                "start; echo swapped",
                // two minutes for its first page; a game that is running and only slow is left alone
                "n=0; seen=0; while [ $n -lt 120 ]; do [ -e \"$alive\" ] && { echo alive; exit 0; }",
                "  if ps -axo args= | grep -F \"$app/Contents/MacOS/\" | grep -vq grep; then seen=1; elif [ $seen = 1 ] || [ $n -gt 30 ]; then break; fi",
                "  n=$((n+1)); sleep 1; done",
                "[ $n -ge 120 ] && exit 0",
                "echo died; mv \"$app\" \"$side/bad.app\" && mv \"$side/old.app\" \"$app\"; echo failed > \"$mark\"; start", ""));
            Process.Start(new ProcessStartInfo("/bin/sh", $"-c \"nohup /bin/sh '{script.Replace("'", "'\\''")}' >/dev/null 2>&1 &\"") { UseShellExecute = false, CreateNoWindow = true })?.WaitForExit(3000);
        }

        static void WindowsRestart(string[] again)
        {
            var names = Directory.GetFileSystemEntries(NewAt).Select(Path.GetFileName).ToArray();
            if (!names.All(WindowsSwap.Takes)) throw new IOException("a file name the script cannot take");
            string args = string.Join(" ", again.Where(a => a.All(c => c > 32 && c < 128 && "\"%^&|<>!".IndexOf(c) < 0)));
            File.WriteAllText(Path.Combine(Beside, "swap.cmd"), WindowsSwap.Script(names, Process.GetCurrentProcess().Id, args), Encoding.ASCII);
            Process.Start(new ProcessStartInfo("cmd.exe", "/d /c _update\\swap.cmd") { WorkingDirectory = appRoot, UseShellExecute = false, CreateNoWindow = true });
        }
    }
}
