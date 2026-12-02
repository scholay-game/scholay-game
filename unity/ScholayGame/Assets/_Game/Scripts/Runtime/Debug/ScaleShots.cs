#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    // Size review: a chapter's three grunts, its elite and its first boss lined up next to the heroes, captured at
    // several enemy scale steps (grunt / elite / boss). Only active with `-scale-shots <output dir> -scholayDataPath <temp dir>` in a development build.
    public sealed class ScaleShots : MonoBehaviour
    {
        // multipliers on top of the in-game sizes (Enemy.MobScale / EliteScale / BossScale); 1 = as the game draws them
        static readonly (float mob, float elite, float boss)[] Steps = { (1f, 1f, 1f) };
        static readonly int[] ChaptersShown = { 1, 2, 3, 4, 5, 6 };
        string output;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-scale-shots");
            if (i < 0 || i + 1 >= args.Length || FindAnyObjectByType<ScaleShots>()) return;
            // it starts a solo run and jumps through the chapters: never on the real save
            if (Array.IndexOf(args, "-scholayDataPath") < 0) { Debug.LogError("[ScaleShots] needs -scholayDataPath <temp dir>; not run"); return; }
            Application.runInBackground = true;
            var shots = new GameObject("Scale shots").AddComponent<ScaleShots>();
            shots.output = args[i + 1];
            DontDestroyOnLoad(shots.gameObject);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            yield return new WaitForSecondsRealtime(1.5f);
            int gorilla = CharacterDef.Roster.FindIndex(d => d.id == "gorilla");
            LanMenu.StartSolo(gorilla);
            yield return new WaitForSecondsRealtime(3f);
            foreach (int chapter in ChaptersShown)
            {
                CampaignState.JumpTo(chapter, 0);
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                yield return new WaitForSecondsRealtime(3.5f);
                var level = FindFirstObjectByType<LevelDirector>();
                if (!level || !level.Player) continue;
                Enemy.AiPaused = true;
                level.Player.Teleport(-6.5f, 1.3f, 1f);
                var c = Campaign.Chapters[chapter - 1];
                foreach (var boss in c.bosses)
                {
                    level.ClearEnemies();
                    yield return null;
                    var lineup = new[] {
                        (level.SpawnCampaignEnemy(c.mobs[0 % c.mobs.Length], -3.2f, 1.6f), 0),
                        (level.SpawnCampaignEnemy(c.mobs[1 % c.mobs.Length], -1.4f, 0.9f), 0),
                        (level.SpawnCampaignEnemy(c.mobs[2 % c.mobs.Length], 0.4f, 1.6f), 0),
                        (level.SpawnCampaignEnemy(c.elite, 2.8f, 1.2f), 1),
                        (level.SpawnCampaignEnemy(boss, 6.8f, 1.2f), 2) };
                    yield return new WaitForSecondsRealtime(1.6f);   // spawn effects fade
                    for (int s = 0; s < Steps.Length; s++)
                    {
                        foreach (var (e, tier) in lineup)
                        {
                            if (!e) continue;
                            float k = tier == 0 ? Steps[s].mob : tier == 1 ? Steps[s].elite : Steps[s].boss;
                            var cur = e.transform.localScale;
                            float size = e.visualScale * k;
                            e.transform.localScale = new Vector3(cur.x < 0 ? -size : size, size, 1f);   // Refresh keeps the facing sign
                        }
                        yield return new WaitForSecondsRealtime(.4f);
                        ScreenCapture.CaptureScreenshot(Path.Combine(output, $"ch{chapter}-{boss.prefix}-x{lineup[4].Item1.visualScale:0.00}.png"));
                        yield return null; yield return null;
                    }
                }
                Enemy.AiPaused = false;
            }
            Application.Quit(0);
        }
    }
}
#endif
