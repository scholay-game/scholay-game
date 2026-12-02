#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Threading;
using UnityEngine;

namespace ScholayGame
{
    /// Local data service for the desktop developer panel and development smoke tests.
    /// Requests are answered on Unity's main thread: the server thread queues them and DevMode pumps the queue.
    public static class DevServer
    {
        public const int FirstPort = 47800;
        public static string Url { get; private set; }
        public static bool Running => listener != null && listener.IsListening;
        public static int Requests { get; private set; }

        class Job
        {
            public string path;
            public Dictionary<string, string> query;
            public string result;
            public readonly ManualResetEventSlim done = new ManualResetEventSlim(false);
        }

        static HttpListener listener;
        static Thread thread;
        static readonly ConcurrentQueue<Job> jobs = new ConcurrentQueue<Job>();

        public static void Start()
        {
            if (Running) return;
            for (int port = FirstPort; port < FirstPort + 10; port++)
            {
                try
                {
                    var l = new HttpListener();
                    l.Prefixes.Add($"http://127.0.0.1:{port}/");
                    l.Start();
                    listener = l;
                    Url = $"http://127.0.0.1:{port}/";
                    break;
                }
                catch (Exception) { /* port taken: try the next one */ }
            }
            if (listener == null) { Debug.LogWarning("[DevServer] no free port, developer panel window unavailable"); return; }
            thread = new Thread(Loop) { IsBackground = true, Name = "DevServer" };
            thread.Start();
            Debug.Log("[DevServer] developer panel at " + Url);
        }

        public static void Stop()
        {
            try { listener?.Stop(); listener?.Close(); } catch (Exception) { }
            listener = null;
            Url = null;
            while (jobs.TryDequeue(out var j)) { j.result = "{\"error\":\"stopped\"}"; j.done.Set(); }
        }

        static void Loop()
        {
            var l = listener;
            while (l != null && l.IsListening)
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
                string path = ctx.Request.Url.AbsolutePath;
                byte[] body;
                if (path == "/" || path == "/index.html")
                {
                    body = Encoding.UTF8.GetBytes(DevPanelPage.Html);
                    ctx.Response.ContentType = "text/html; charset=utf-8";
                }
                else if (path.StartsWith("/api/"))
                {
                    var q = new Dictionary<string, string>();
                    var nv = ctx.Request.QueryString;
                    foreach (string k in nv.AllKeys) if (k != null) q[k] = nv[k];
                    var job = new Job { path = path, query = q };
                    jobs.Enqueue(job);
                    // the game answers on its main thread (also while paused); give up after 2 s
                    string json = job.done.Wait(2000) ? job.result : "{\"error\":\"game not responding\"}";
                    body = Encoding.UTF8.GetBytes(json ?? "{}");
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                }
                else
                {
                    ctx.Response.StatusCode = 404;
                    body = Encoding.UTF8.GetBytes("not found");
                }
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.ContentLength64 = body.Length;
                ctx.Response.OutputStream.Write(body, 0, body.Length);
                ctx.Response.OutputStream.Close();
            }
            catch (Exception) { /* client went away */ }
        }

        /// Main thread (DevMode.Update): answer queued API calls.
        public static void Pump()
        {
            int n = 0;
            while (n++ < 32 && jobs.TryDequeue(out var j))
            {
                try { j.result = DevApi.Handle(j.path, j.query); }
                catch (Exception e) { j.result = "{\"error\":" + DevApi.Str(e.Message) + "}"; }
                Requests++;
                j.done.Set();
            }
        }
    }
}
#endif
