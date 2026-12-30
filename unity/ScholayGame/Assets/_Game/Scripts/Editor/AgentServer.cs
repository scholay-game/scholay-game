#if UNITY_EDITOR
// Editor-side command server for coding agents: lets the shell drive an editor that stays open (tools/unity <cmd>),
// so a code change is checked in seconds instead of cold-starting Unity in batch mode.
// Listens on 127.0.0.1:47790 (next free port up to 47799) and writes the port to Library/ScholayAgent.json.
// Requests are answered on the editor's main thread (EditorApplication.update pumps the queue).
//   GET /status                      compiling / playing / last compile result, never blocks on play mode
//   GET /compile[?force=1]           refresh assets + recompile scripts; returns {"request":N}, poll /status until compileDone >= N
//   GET /errors                      compiler messages of the last compile (errors and warnings)
//   GET /play?scene=level|lobby|current&campaign=0|1   enter play mode (level = Level01 legacy room by default)
//   GET /stop                        leave play mode
//   GET /check?suite=level|boss|supply|lab&only=...&keep=0|1   run one autopilot (optionally only some of its checks)
//                                    suite=campaign&only=real,hero=0,cycle=2,chapter=1,until=1,deaths=3,boss=cursepupa/difa
//   GET /check-result                {"running","done","timeout","report"}
//   GET /console?since=N&errors=1&n=100   recent console lines (since = sequence number of the last one you saw)
//   GET /api/state | /api/tuning | /api/do?a=...   the in-game developer API (DevApi), while playing
//   GET /exec?method=Namespace.Type.Method   call a public static no-argument method (e.g. a builder)
//   GET /quit                        close the editor (frees the project for the batch playtests)
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using ScholayGame.EditorTools;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    [InitializeOnLoad]
    public static class AgentServer
    {
        public const int FirstPort = 47790;
        static readonly string PortFile = Path.GetFullPath("Library/ScholayAgent.json");

        // SessionState survives domain reloads (not editor restarts)
        const string KRequest = "ScholayAgent.request", KPending = "ScholayAgent.pending", KDone = "ScholayAgent.done";
        const string KErrors = "ScholayAgent.errors", KWarnings = "ScholayAgent.warnings", KCompiledAt = "ScholayAgent.compiledAt";
        const string KLogSeq = "ScholayAgent.logSeq";

        class Job
        {
            public string path;
            public Dictionary<string, string> query;
            public string result;
            public readonly ManualResetEventSlim done = new ManualResetEventSlim(false);
        }

        static HttpListener listener;
        static readonly ConcurrentQueue<Job> jobs = new ConcurrentQueue<Job>();
        static int port;

        static AgentServer()
        {
            if (Application.isBatchMode) return;   // batch playtests keep their own flow
            // a domain reload after a successful compile finishes the pending /compile request
            int pending = SessionState.GetInt(KPending, 0);
            if (pending > SessionState.GetInt(KDone, 0) && !EditorApplication.isCompiling) SessionState.SetInt(KDone, pending);
            logSeq = SessionState.GetInt(KLogSeq, 0);
            Application.logMessageReceivedThreaded += OnLog;
            CompilationPipeline.compilationStarted += _ => { compileErrors.Clear(); compileWarnings.Clear(); };
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompiled;
            CompilationPipeline.compilationFinished += OnCompilationFinished;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            EditorApplication.update += Pump;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            Start();
        }

        // ---------------------------------------------------------------- HTTP
        static void Start()
        {
            for (int p = FirstPort; p < FirstPort + 10; p++)
            {
                try
                {
                    var l = new HttpListener();
                    l.Prefixes.Add($"http://127.0.0.1:{p}/");
                    l.Start();
                    listener = l;
                    port = p;
                    break;
                }
                catch (Exception) { /* taken (another project's editor?): try the next one */ }
            }
            if (listener == null) { Debug.LogWarning("[AgentServer] no free port 47790-47799"); return; }
            try { File.WriteAllText(PortFile, $"{{\"port\":{port},\"pid\":{System.Diagnostics.Process.GetCurrentProcess().Id}}}"); }
            catch (Exception e) { Debug.LogWarning("[AgentServer] cannot write " + PortFile + ": " + e.Message); }
            var l2 = listener;
            new Thread(() => Loop(l2)) { IsBackground = true, Name = "AgentServer" }.Start();
        }

        static void Stop()
        {
            try { listener?.Stop(); listener?.Close(); } catch (Exception) { }
            listener = null;
            while (jobs.TryDequeue(out var j)) { j.result = "{\"error\":\"reloading\"}"; j.done.Set(); }
        }

        static void Loop(HttpListener l)
        {
            while (l.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = l.GetContext(); }
                catch (Exception) { break; }
                ThreadPool.QueueUserWorkItem(_ => Handle(ctx));
            }
        }

        static void Handle(HttpListenerContext ctx)
        {
            try
            {
                var q = new Dictionary<string, string>();
                var nv = ctx.Request.QueryString;
                foreach (string k in nv.AllKeys) if (k != null) q[k] = nv[k];
                var job = new Job { path = ctx.Request.Url.AbsolutePath, query = q };
                jobs.Enqueue(job);
                string json = job.done.Wait(15000) ? job.result : "{\"error\":\"editor busy (main thread did not answer in 15 s)\"}";
                var body = Encoding.UTF8.GetBytes(json ?? "{}");
                ctx.Response.ContentType = "application/json; charset=utf-8";
                ctx.Response.ContentLength64 = body.Length;
                ctx.Response.OutputStream.Write(body, 0, body.Length);
                ctx.Response.OutputStream.Close();
            }
            catch (Exception) { /* client went away */ }
        }

        static void Pump()
        {
            WatchCheck();
            int n = 0;
            while (n++ < 16 && jobs.TryDequeue(out var j))
            {
                try { j.result = Route(j.path, j.query); }
                catch (Exception e) { j.result = "{\"error\":" + DevApi.Str(e.ToString()) + "}"; }
                j.done.Set();
            }
        }

        // ---------------------------------------------------------------- routes
        static string Ok(bool ok, string msg = null) => "{\"ok\":" + B(ok) + (msg != null ? ",\"msg\":" + DevApi.Str(msg) : "") + "}";
        static string B(bool v) => v ? "true" : "false";
        static string Get(Dictionary<string, string> q, string k, string def = "") => q.TryGetValue(k, out var v) && v != null ? v : def;

        static string Route(string path, Dictionary<string, string> q)
        {
            if (path.StartsWith("/api/"))
            {
                if (!EditorApplication.isPlaying) return Ok(false, "not in play mode (tools/unity play)");
                return DevApi.Handle(path, q);
            }
            switch (path)
            {
                case "/status": return Status();
                case "/compile": return Compile(Get(q, "force") == "1");
                case "/errors": return CompileMessages();
                case "/play": return Play(Get(q, "scene", "level"), Get(q, "campaign") == "1");
                case "/stop":
                    if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
                    return Ok(true);
                case "/check": return StartCheck(Get(q, "suite"), Get(q, "only"), Get(q, "keep") == "1", Get(q, "build") == "1");
                case "/check-result": return CheckResult();
                case "/console": return Console(int.TryParse(Get(q, "since", "0"), out var s) ? s : 0, Get(q, "errors") == "1", int.TryParse(Get(q, "n", "100"), out var n) ? n : 100);
                case "/exec": return Exec(Get(q, "method"));
                case "/quit": EditorApplication.delayCall += () => EditorApplication.Exit(0); return Ok(true, "closing the editor");
                default: return Ok(false, "unknown command " + path);
            }
        }

        static string Status()
        {
            var sb = new StringBuilder("{");
            sb.Append("\"port\":").Append(port);
            sb.Append(",\"compiling\":").Append(B(EditorApplication.isCompiling));
            sb.Append(",\"updating\":").Append(B(EditorApplication.isUpdating));
            sb.Append(",\"playing\":").Append(B(EditorApplication.isPlaying));
            sb.Append(",\"changingPlayMode\":").Append(B(EditorApplication.isPlaying != EditorApplication.isPlayingOrWillChangePlaymode));
            bool ready = EditorApplication.isPlaying && EditorApplication.isPlayingOrWillChangePlaymode && Time.frameCount > playStartFrame + 2;
            var lvl = ready ? UnityEngine.Object.FindFirstObjectByType<LevelDirector>() : null;
            sb.Append(",\"playReady\":").Append(B(ready));
            sb.Append(",\"player\":").Append(B(lvl && lvl.Player));
            sb.Append(",\"scene\":").Append(DevApi.Str(SceneManager.GetActiveScene().name));
            sb.Append(",\"compileRequest\":").Append(SessionState.GetInt(KRequest, 0));
            sb.Append(",\"compileDone\":").Append(SessionState.GetInt(KDone, 0));
            sb.Append(",\"compileErrors\":").Append(SessionState.GetString(KErrors, "").Split('\u001e', StringSplitOptions.RemoveEmptyEntries).Length);
            sb.Append(",\"compiledAt\":").Append(DevApi.Str(SessionState.GetString(KCompiledAt, "")));
            sb.Append(",\"check\":").Append(DevApi.Str(checkSuite ?? ""));
            sb.Append(",\"logSeq\":").Append(logSeq);
            return sb.Append('}').ToString();
        }

        // ---------------------------------------------------------------- compile
        static readonly List<string> compileErrors = new List<string>(), compileWarnings = new List<string>();

        static string Compile(bool force)
        {
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();   // script changes while playing are not applied
            int request = SessionState.GetInt(KRequest, 0) + 1;
            SessionState.SetInt(KRequest, request);
            SessionState.SetInt(KPending, request);
            // run outside the request: a successful compile reloads the domain and kills this thread's caller
            EditorApplication.delayCall += () => DoCompile(request, force);
            return "{\"ok\":true,\"request\":" + request + "}";
        }

        static void DoCompile(int request, bool force)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.delayCall += () => DoCompile(request, force); return; }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if (force && !EditorApplication.isCompiling) CompilationPipeline.RequestScriptCompilation();
            // nothing to compile: the request is done now; otherwise compilationFinished / the domain reload finishes it
            if (!force && !EditorApplication.isCompiling) SessionState.SetInt(KDone, Math.Max(SessionState.GetInt(KDone, 0), request));
        }

        static void OnAssemblyCompiled(string assembly, CompilerMessage[] messages)
        {
            foreach (var m in messages)
            {
                string line = m.message;   // already "file(line,col): error CSxxxx: ..."
                (m.type == CompilerMessageType.Error ? compileErrors : compileWarnings).Add(line);
            }
        }

        static void OnCompilationFinished(object _)
        {
            SessionState.SetString(KErrors, string.Join("\u001e", compileErrors));
            SessionState.SetString(KWarnings, string.Join("\u001e", compileWarnings));
            SessionState.SetString(KCompiledAt, DateTime.Now.ToString("HH:mm:ss"));
            // with errors there is no domain reload: the request is done; without, the reload (static ctor) finishes it
            if (compileErrors.Count > 0) SessionState.SetInt(KDone, SessionState.GetInt(KPending, 0));
        }

        static string CompileMessages()
        {
            var errs = SessionState.GetString(KErrors, "").Split('\u001e', StringSplitOptions.RemoveEmptyEntries);
            var warns = SessionState.GetString(KWarnings, "").Split('\u001e', StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder("{\"compiledAt\":").Append(DevApi.Str(SessionState.GetString(KCompiledAt, ""))).Append(",\"errors\":[");
            for (int i = 0; i < errs.Length; i++) { if (i > 0) sb.Append(','); sb.Append(DevApi.Str(errs[i])); }
            sb.Append("],\"warnings\":").Append(warns.Length).Append('}');
            return sb.ToString();
        }

        // ---------------------------------------------------------------- play mode
        static int playStartFrame = int.MaxValue;
        static bool restoreCampaign, campaignWas;

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                playStartFrame = Time.frameCount;
                Application.runInBackground = true;   // keep playing while the terminal has focus
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                playStartFrame = int.MaxValue;
                if (restoreCampaign) { LevelDirector.UseCampaign = campaignWas; restoreCampaign = false; }
            }
        }

        static bool OpenScene(string scene)
        {
            string path = scene switch
            {
                "level" => LevelBuilder.LevelScene,
                "lobby" => LanMenu.LobbyPath,
                _ => null
            };
            if (path == null) return scene == "current";
            if (SceneManager.GetActiveScene().path != path) EditorSceneManager.OpenScene(path);
            return true;
        }

        static void UseLegacyRoom(bool campaign)
        {
            if (!restoreCampaign) { campaignWas = LevelDirector.UseCampaign; restoreCampaign = true; }
            LevelDirector.UseCampaign = campaign;
        }

        static string Play(string scene, bool campaign)
        {
            if (EditorApplication.isPlaying) return Ok(true, "already playing");
            if (EditorApplication.isCompiling) return Ok(false, "still compiling");
            if (!OpenScene(scene)) return Ok(false, "unknown scene " + scene + " (level, lobby, current)");
            UseLegacyRoom(campaign);
            ClearAutopilots();
            EditorApplication.EnterPlaymode();
            return Ok(true, "entering play mode");
        }

        static void ClearAutopilots()
        {
            LabAutopilot.Requested = LevelAutopilot.Requested = BossAutopilot.Requested = SupplyAutopilot.Requested = CampaignAutopilot.Requested = false;
            LevelAutopilot.Only = ""; BossAutopilot.Only = ""; SupplyAutopilot.Only = "";
            CampaignOptions("", out _);
        }

        /// tools/unity check campaign real,hero=0,cycle=2,chapter=1,until=1,deaths=3,boss=cursepupa/difa,reaction=0.5,hold=0.45,shop,
        /// gear=0/3/5 (that many pieces of one set all run long, CampaignGear), gearset=1-6 (whose), route=0-5 (what it studies), rides (牛犀犀 fights from his three vehicles)
        /// (any of them, any order).
        static bool CampaignOptions(string only, out string bad)
        {
            CampaignAutopilot.Hero = CampaignAutopilot.Cycle = CampaignAutopilot.Chapter = -1;
            CampaignAutopilot.UntilChapter = CampaignAutopilot.MaxDeaths = -1;
            CampaignAutopilot.Gear = CampaignAutopilot.GearSet = CampaignAutopilot.Route = -1;
            CampaignAutopilot.RealCombat = CampaignAutopilot.Shop = CampaignAutopilot.Rides = null;
            CampaignAutopilot.Bosses = null;
            CampaignAutopilot.Reaction = CampaignAutopilot.Hold = -1f;
            bad = null;
            foreach (var part in only.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Trim().Split('=');
                if (kv.Length == 1 && kv[0] == "real") { CampaignAutopilot.RealCombat = true; continue; }
                if (kv.Length == 1 && kv[0] == "shop") { CampaignAutopilot.Shop = true; continue; }
                if (kv.Length == 1 && kv[0] == "rides") { CampaignAutopilot.Rides = true; continue; }
                if (kv.Length == 2 && kv[0] == "boss") { CampaignAutopilot.Bosses = kv[1]; continue; }
                if (kv.Length == 2 && kv[0] == "reaction" && float.TryParse(kv[1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float reaction) && reaction > 0f)
                { CampaignAutopilot.Reaction = reaction; continue; }
                if (kv.Length == 2 && kv[0] == "hold" && float.TryParse(kv[1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float hold) && hold > 0f)
                { CampaignAutopilot.Hold = hold; continue; }
                if (kv.Length != 2 || !int.TryParse(kv[1], out int v)) { bad = part; return false; }
                switch (kv[0])
                {
                    case "hero": CampaignAutopilot.Hero = v; break;
                    case "cycle": CampaignAutopilot.Cycle = v; break;
                    case "chapter": CampaignAutopilot.Chapter = v; break;
                    case "until": CampaignAutopilot.UntilChapter = v; break;
                    case "deaths": CampaignAutopilot.MaxDeaths = v; break;
                    case "gear": CampaignAutopilot.Gear = v; break;
                    case "route": CampaignAutopilot.Route = v; break;
                    case "gearset": CampaignAutopilot.GearSet = v; break;
                    default: bad = part; return false;
                }
            }
            return true;
        }

        // ---------------------------------------------------------------- one autopilot
        static string checkSuite, lastReport = "";
        static bool checkKeep, checkTimedOut;
        static double checkStarted, checkLimit;

        static string StartCheck(string suite, string only, bool keep, bool build)
        {
            if (checkSuite != null) return Ok(false, "a check is already running: " + checkSuite);
            if (EditorApplication.isCompiling) return Ok(false, "still compiling");
            if (EditorApplication.isPlaying) return Ok(false, "leave play mode first (tools/unity stop)");
            ClearAutopilots();
            switch (suite)
            {
                case "level":
                    if (build) LevelBuilder.Build();
                    OpenScene("level");
                    LevelAutopilot.Only = only; LevelAutopilot.Done = false; LevelAutopilot.Requested = true;
                    checkLimit = 900; break;
                case "boss":
                    if (build) LevelBuilder.Build();
                    OpenScene("level"); UseLegacyRoom(false);
                    BossAutopilot.Only = only; BossAutopilot.Done = false; BossAutopilot.Requested = true;
                    checkLimit = 1500; break;
                case "supply":
                    if (build) LevelBuilder.Build();
                    OpenScene("level"); UseLegacyRoom(false);
                    SupplyAutopilot.Only = only; SupplyAutopilot.Done = false; SupplyAutopilot.Requested = true;
                    checkLimit = 1500; break;
                case "lab":
                    if (build) LevelBuilder.Build();
                    OpenScene("level"); UseLegacyRoom(false);
                    LabAutopilot.Done = false; LabAutopilot.Requested = true;
                    checkLimit = 120; break;
                case "runskill":
                    OpenScene("lobby"); UseLegacyRoom(true);
                    RunSkillPlaytest.Done = false;
                    RunSkillPlaytest.EditorHeroes = only != "" ? only.Split(',') : new[] { "rhino", "gorilla", "giraffe", "zebra" };
                    checkLimit = 700; break;
                case "campaign":
                    if (!CampaignOptions(only, out var bad)) return Ok(false, "campaign options: " + bad);
                    if (build) LevelBuilder.Build();
                    OpenScene("level"); UseLegacyRoom(true);
                    CampaignAutopilot.Report = ""; CampaignAutopilot.Done = false; CampaignAutopilot.Requested = true;
                    checkLimit = CampaignAutopilot.TimeLimit; break;
                default: return Ok(false, "unknown suite '" + suite + "' (level, boss, supply, lab, runskill, campaign)");
            }
            checkSuite = suite; checkKeep = keep; checkTimedOut = false; lastReport = "";
            checkStarted = EditorApplication.timeSinceStartup;
            EditorApplication.EnterPlaymode();
            return Ok(true, "running " + suite + (only != "" ? " (" + only + ")" : ""));
        }

        static bool CheckDone(out string report)
        {
            switch (checkSuite)
            {
                case "level": report = LevelAutopilot.Done ? LevelAutopilot.Report : LevelAutopilot.Partial; return LevelAutopilot.Done;
                case "boss": report = BossAutopilot.Report; return BossAutopilot.Done;
                case "supply": report = SupplyAutopilot.Report; return SupplyAutopilot.Done;
                case "lab": report = LabAutopilot.Report; return LabAutopilot.Done;
                case "runskill": report = RunSkillPlaytest.Report; return RunSkillPlaytest.Done;
                case "campaign": report = CampaignAutopilot.Done ? CampaignAutopilot.Report : CampaignAutopilot.Partial; return CampaignAutopilot.Done;
            }
            report = ""; return true;
        }

        static void WatchCheck()
        {
            if (checkSuite == null) return;
            bool done = CheckDone(out var report);
            bool timeout = EditorApplication.timeSinceStartup - checkStarted > checkLimit;
            // play mode ended by hand (or a crash) before the autopilot finished
            bool aborted = !done && !EditorApplication.isPlayingOrWillChangePlaymode && EditorApplication.timeSinceStartup - checkStarted > 3;
            if (!done && !timeout && !aborted) return;
            checkTimedOut = !done;
            lastReport = (timeout ? "TIMEOUT\n" : aborted ? "ABORTED (play mode ended)\n" : "") + report;
            Debug.Log($"[AgentServer] check {checkSuite} {(done ? "finished" : "stopped")}\n{lastReport}");
            checkSuite = null;
            ClearAutopilots();
            if (!checkKeep && EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        }

        static string CheckResult()
        {
            bool running = checkSuite != null;
            string report = lastReport;
            if (running) CheckDone(out report);
            return "{\"running\":" + B(running) + ",\"timeout\":" + B(checkTimedOut) + ",\"report\":" + DevApi.Str(report ?? "") + "}";
        }

        // ---------------------------------------------------------------- console
        struct Line { public int seq; public LogType type; public string text; }
        static readonly object logLock = new object();
        static readonly Queue<Line> log = new Queue<Line>();
        static int logSeq;

        static void OnLog(string message, string stack, LogType type)
        {
            lock (logLock)
            {
                string text = message;
                if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
                    text += "\n" + string.Join("\n", (stack ?? "").Split('\n'), 0, Math.Min(6, (stack ?? "").Split('\n').Length)).TrimEnd();
                log.Enqueue(new Line { seq = ++logSeq, type = type, text = text });
                while (log.Count > 1000) log.Dequeue();
            }
        }

        static string Console(int since, bool errorsOnly, int max)
        {
            var picked = new List<Line>();
            int last;
            lock (logLock)
            {
                last = logSeq;
                foreach (var l in log)
                    if (l.seq > since && (!errorsOnly || l.type == LogType.Error || l.type == LogType.Exception || l.type == LogType.Assert)) picked.Add(l);
            }
            SessionState.SetInt(KLogSeq, last);
            if (picked.Count > max) picked.RemoveRange(0, picked.Count - max);
            var sb = new StringBuilder("{\"last\":").Append(last).Append(",\"lines\":[");
            for (int i = 0; i < picked.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"seq\":").Append(picked[i].seq).Append(",\"type\":").Append(DevApi.Str(picked[i].type.ToString()))
                  .Append(",\"text\":").Append(DevApi.Str(picked[i].text)).Append('}');
            }
            return sb.Append("]}").ToString();
        }

        // ---------------------------------------------------------------- exec
        static string Exec(string method)
        {
            int dot = method.LastIndexOf('.');
            if (dot <= 0) return Ok(false, "method=Namespace.Type.Method");
            string typeName = method.Substring(0, dot), name = method.Substring(dot + 1);
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(typeName);
                if (t == null) continue;
                var m = t.GetMethod(name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (m == null) return Ok(false, "no static no-argument method " + name + " on " + typeName);
                var r = m.Invoke(null, null);
                return Ok(true, r?.ToString());
            }
            return Ok(false, "no type " + typeName);
        }
    }
}
#endif
