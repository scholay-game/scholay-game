#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace ScholayGame
{
    // Buck summons the recorder monkey, empties his shotgun and gets the spare relayed from behind.
    // Screenshots around the hand-off. Only active with `-relay-shots <output dir>` in a development build.
    public sealed class RelayShots : MonoBehaviour
    {
        string output;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-relay-shots");
            if (i < 0 || i + 1 >= args.Length || FindAnyObjectByType<RelayShots>()) return;
            Application.runInBackground = true;
            var shots = new GameObject("Relay shots").AddComponent<RelayShots>();
            shots.output = args[i + 1];
            DontDestroyOnLoad(shots.gameObject);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            // 竖笛 is 符巫姆 II's middle A since 0.2.0 M3 (勃朗宁小猴 took the core) and off the row: cast it straight
            LanMenu.StartCampTrial(CharacterDef.Roster.FindIndex(d => d.id == "gorilla"));
            yield return new WaitForSecondsRealtime(3f);
            var level = FindFirstObjectByType<LevelDirector>();
            var p = level ? level.Player : null;
            var combat = p ? p.GetComponent<BuckSkillCombat>() : null;
            var log = new System.Text.StringBuilder();
            if (!p || !combat) { File.WriteAllText(Path.Combine(output, "report.txt"), "FAIL: no Buck"); Application.Quit(1); yield break; }
            p.keyboardEnabled = false;
            combat.Cast(1, "recorder");   // 竖笛
            yield return new WaitForSeconds(1.5f);
            yield return Shot("0-summoned");
            for (int dir = 0; dir < 2; dir++)
            {
                if (dir == 1)
                {   // turn round: the monkey has to stay behind Buck on the other side
                    p.autoMove = new Vector2(-1f, 0f);
                    yield return new WaitForSeconds(.35f);
                    p.autoMove = Vector2.zero;
                    yield return new WaitForSeconds(.6f);
                }
                int swaps = combat.RelaySwaps;
                float until = Time.time + 6f;
                while (combat.RelaySwaps == swaps && Time.time < until)
                {
                    p.autoFirePress = true;
                    yield return new WaitForSeconds(Mathf.Max(.15f, p.FireInterval + .02f));
                }
                float swapAt = Time.time;
                foreach (float at in new[] { .04f, .10f, .16f, .30f })
                {
                    while (Time.time - swapAt < at) yield return null;
                    yield return Shot($"{dir + 1}-relay-{Mathf.RoundToInt(at * 1000)}ms");
                }
                var pet = FindAnyObjectByType<BuckFumboCompanion>();
                log.AppendLine($"pass {dir + 1}: swaps {combat.RelaySwaps}, buck x {p.X:0.00} facing {p.Facing}, monkey x {(pet ? pet.X : float.NaN):0.00}, behind {(pet && (pet.X - p.X) * p.Facing < 0f)}");
                yield return new WaitForSeconds(1.2f);
                yield return Shot($"{dir + 1}-loading");
            }
            File.WriteAllText(Path.Combine(output, "report.txt"), log.ToString());
            Application.Quit(0);
        }

        IEnumerator Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return null;
        }
    }
}
#endif
