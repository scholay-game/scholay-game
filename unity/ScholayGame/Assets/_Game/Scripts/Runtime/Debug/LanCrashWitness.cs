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
        string status = "";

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
            if (!played || disconnected || !LanSession.Rejoining) return;   // the game stays, under the sign (12-25)
            var driver = FindFirstObjectByType<LanPlaytest>();
            if (driver) driver.enabled = false;
            disconnected = true;
            deadline = Time.realtimeSinceStartup + 60;
            Debug.Log("[LanCrash] received host disconnect");
        }

        void Update()
        {
            if (LanSession.InGame && SceneManager.GetActiveScene().name == LanMenu.GameScene) played = true;
            if (!disconnected) return;
            if (LanSession.RejoinOver && LanMenu.BlocksInput)
            {
                status = LanSession.RejoinWhy;
                foreach (var label in FindObjectsByType<Text>(FindObjectsSortMode.None))
                    if (label.isActiveAndEnabled && status.Contains("房主") && label.text == status)
                    {
                        Debug.Log("[LanCrash] PASS the sign says the host is gone: " + status);
                        enabled = false;
                        Application.Quit(0);
                        return;
                    }
            }
            if (Time.realtimeSinceStartup < deadline) return;
            Debug.LogError("[LanCrash] FAIL the sign did not say that the host is gone");
            enabled = false;
            Application.Quit(1);
        }
    }
}
#endif
