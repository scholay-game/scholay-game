#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace ScholayGame
{
    // Rhino's four rides in a real level: park, board, drive (and shoot when an enemy is near), screenshot each.
    // Only active with `-ride-playtest <output dir>` in a development build.
    public sealed class RidePlaytest : MonoBehaviour
    {
        string output;
        readonly System.Text.StringBuilder report = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-ride-playtest");
            if (i < 0 || i + 1 >= args.Length || FindAnyObjectByType<RidePlaytest>()) return;
            Application.runInBackground = true;
            var test = new GameObject("Ride playtest").AddComponent<RidePlaytest>();
            test.output = args[i + 1];
            DontDestroyOnLoad(test.gameObject);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == LanMenu.LobbyScene)
            {
                LanMenu.StartSolo(CharacterDef.Roster.FindIndex(d => d.id == "rhino"));
                yield return null;
            }
            yield return new WaitForSecondsRealtime(3f);
            var level = FindFirstObjectByType<LevelDirector>();
            var p = level ? level.Player : null;
            if (!p || p.Def.id != "rhino") { Finish("FAIL: no rhino player"); yield break; }
            p.keyboardEnabled = false;
            Dev.God = true;
            string[] slots = { "core", "a", "b", "ult" };
            for (int k = 0; k < slots.Length; k++)
            {
                string id = "rhino.fumbo.ride." + slots[k];
                bool cast = RhinoMachines.Cast(p, id);
                var kit = p.GetComponent<RhinoMachines>();
                yield return new WaitForSeconds(.5f);
                Shot(k + "-" + slots[k] + "-parked");
                bool boarded = RhinoMachines.TryInteract(p);
                yield return new WaitForSeconds(.6f);
                Shot(k + "-" + slots[k] + "-seated");
                var dm = FindAnyObjectByType<DevMode>();
                if (dm) dm.SpawnAhead(5f);
                p.autoMove = new Vector2(1f, 0f);
                yield return new WaitForSeconds(.55f);
                Shot(k + "-" + slots[k] + "-drive");
                p.autoMove = Vector2.zero;
                yield return new WaitForSeconds(1.1f);
                Shot(k + "-" + slots[k] + "-stop");
                yield return null;   // the capture is written at the end of the frame
                report.AppendLine($"{id}: cast {cast}, boarded {boarded}, driving {kit && kit.Driving}, missiles {(kit ? kit.MissilesFired : 0)}");
                if (kit && kit.Driving) RhinoMachines.TryInteract(p);
                yield return new WaitForSeconds(.5f);
                if (dm) DevMode.KillAll();
                yield return new WaitForSeconds(.3f);
            }
            Finish("STATUS OK");
        }

        void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));

        void Finish(string status)
        {
            report.AppendLine(status);
            File.WriteAllText(Path.Combine(output, "report.txt"), report.ToString());
            Debug.Log("[RidePlaytest]\n" + report);
            Application.Quit(status.StartsWith("STATUS OK") ? 0 : 1);
        }
    }
}
#endif
