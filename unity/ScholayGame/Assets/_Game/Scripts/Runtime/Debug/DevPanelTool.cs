#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using UnityEngine;

namespace ScholayGame
{
    public sealed class DevPanelTool : MonoBehaviour
    {
        readonly LinkedList<Request> commands = new LinkedList<Request>();
        DevPanelView view;
        Process owner;
        float lastCheck;
        bool titled;
        bool refreshTuning = true;

        sealed class Request
        {
            public string action, value, key;
            public string Path => "/api/do?a=" + Uri.EscapeDataString(action) +
                "&v=" + Uri.EscapeDataString(value ?? "") + "&k=" + Uri.EscapeDataString(key ?? "");
        }

        internal static void Boot()
        {
            if (!DevPanelLaunch.IsTool) return;
            new GameObject("Developer Panel").AddComponent<DevPanelTool>();
        }

        void Awake()
        {
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 20;
            AudioListener.pause = true;
            var camera = gameObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(31, 34, 36, 255);
            camera.cullingMask = 0;
            try { owner = Process.GetProcessById(DevPanelLaunch.ParentId); }
            catch (ArgumentException) { Application.Quit(); return; }
            view = new DevPanelView((action, value, key) =>
            {
                var pending = commands.Last?.Value;
                if (action == "set" && pending?.action == action && pending.key == key) pending.value = value;
                else commands.AddLast(new Request { action = action, value = value, key = key });
            });
            StartCoroutine(Poll());
        }

        void Update()
        {
            if (Time.unscaledTime < lastCheck + .3f) return;
            lastCheck = Time.unscaledTime;
            if (owner == null || owner.HasExited) { Application.Quit(); return; }
            if (!titled) titled = DevPanelLaunch.TitleTool();
        }

        IEnumerator Fetch(string path)
        {
            var pending = Task.Run(() =>
            {
                var request = WebRequest.CreateHttp("http://127.0.0.1:" + DevPanelLaunch.Port + path);
                request.Proxy = null;
                request.Timeout = 3000;
                request.ReadWriteTimeout = 3000;
                using (var response = request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream()))
                    return reader.ReadToEnd();
            });
            while (!pending.IsCompleted) yield return null;
            if (pending.IsFaulted) view.Message = "连接游戏失败：" + pending.Exception.GetBaseException().Message;
            else view.Receive(path, pending.Result);
        }

        IEnumerator Poll()
        {
            while (true)
            {
                while (commands.First != null)
                {
                    var command = commands.First.Value;
                    commands.RemoveFirst();
                    yield return Fetch(command.Path);
                    if (DevPanelView.ChangesTuning(command.action)) refreshTuning = true;
                }
                yield return Fetch("/api/state");
                if (refreshTuning && commands.Count == 0)
                {
                    refreshTuning = false;
                    yield return Fetch("/api/tuning");
                }
                float next = Time.unscaledTime + .3f;
                while (Time.unscaledTime < next && commands.Count == 0) yield return null;
            }
        }

        void OnGUI()
        {
            if (view == null) return;
            GUILayout.BeginArea(new Rect(0f, 0f, Screen.width, Screen.height));
            view.Draw();
            GUILayout.EndArea();
        }
        void OnDestroy() { owner?.Dispose(); }
    }
}
#endif
