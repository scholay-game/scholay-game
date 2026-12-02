#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ScholayGame
{
    // In the host-crash acceptance run, let the ordinary lobby handle a disconnected client.
    // The common playtest driver otherwise quits as soon as its scripted battle is interrupted.
    public sealed class LanCrashWitness : MonoBehaviour
    {
        bool played, disconnected;
        float deadline;
        string status;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-lanCrashWitness") < 0) return;
            var witness = new GameObject("LAN disconnect witness");
            DontDestroyOnLoad(witness);
            witness.AddComponent<LanCrashWitness>();
        }

        void OnEnable() { LanSession.Changed += SessionChanged; }
        void OnDisable() { LanSession.Changed -= SessionChanged; }

        void SessionChanged()
        {
            if (!played || disconnected || LanSession.InGame || LanSession.Active) return;
            var driver = FindFirstObjectByType<LanPlaytest>();
            if (driver) driver.enabled = false;
            disconnected = true;
            status = LanSession.Status;
            deadline = Time.realtimeSinceStartup + 10;
            Debug.Log("[LanCrash] received host disconnect: " + status);
        }

        void Update()
        {
            if (LanSession.InGame && SceneManager.GetActiveScene().name == LanMenu.GameScene) played = true;
            if (!disconnected) return;
            if (SceneManager.GetActiveScene().name == LanMenu.LobbyScene && LanMenu.BlocksInput && LanSession.CanReconnect)
            {
                foreach (var label in FindObjectsByType<Text>(FindObjectsSortMode.None))
                    if (label.isActiveAndEnabled && !string.IsNullOrEmpty(status) && label.text == status)
                    {
                        Debug.Log("[LanCrash] PASS lobby shows disconnect reason and allows reconnect");
                        enabled = false;
                        Application.Quit(0);
                        return;
                    }
            }
            if (Time.realtimeSinceStartup < deadline) return;
            Debug.LogError("[LanCrash] FAIL lobby did not show the disconnect status");
            enabled = false;
            Application.Quit(1);
        }
    }
}
#endif
