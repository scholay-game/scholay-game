#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ScholayGame
{
    [InitializeOnLoad]
    public sealed class DevPanelEditorWindow : EditorWindow
    {
        static readonly Dictionary<string, string> Empty = new Dictionary<string, string>();
        DevPanelView view;
        double nextPoll;
        bool refreshTuning = true;
        readonly Queue<Dictionary<string, string>> pending = new Queue<Dictionary<string, string>>();

        static DevPanelEditorWindow()
        {
            DevPanelLaunch.EditorOpen += Open;
        }

        static void Open()
        {
            if (!EditorApplication.isPlaying) return;
            var window = GetWindow<DevPanelEditorWindow>(true, "Scholay · 开发者面板", true);
            window.minSize = new Vector2(580f, 330f);
            window.Focus();
        }

        void OnEnable()
        {
            view = new DevPanelView((action, v, k) =>
                pending.Enqueue(new Dictionary<string, string> { { "a", action }, { "v", v }, { "k", k } }));
            refreshTuning = true;
            nextPoll = 0;
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += PlayModeChanged;
        }

        void PlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode) Close();
        }

        void Tick()
        {
            if (!EditorApplication.isPlaying || !DevMode.Instance) return;
            if (pending.Count == 0 && EditorApplication.timeSinceStartup < nextPoll) return;
            while (pending.Count > 0)
            {
                var query = pending.Dequeue();
                view.Receive("/api/do", DevApi.Handle("/api/do", query));
                refreshTuning |= DevPanelView.ChangesTuning(query["a"]);
            }
            view.Receive("/api/state", DevApi.Handle("/api/state", Empty));
            if (refreshTuning)
            {
                view.Receive("/api/tuning", DevApi.Handle("/api/tuning", Empty));
                refreshTuning = false;
            }
            nextPoll = EditorApplication.timeSinceStartup + .3d;
            Repaint();
        }

        void OnGUI() => view?.Draw();

        void OnDisable()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= PlayModeChanged;
        }
    }
}
#endif
