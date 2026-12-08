#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    // Screenshots of the main screens for UI review: lobby, camp skill bar, a chapter room with a boss bar, P during the
    // fight (refused: 清场后才能研习) and after the clear (研习), and P in the camp trial (技能配置).
    // Only active with `-ui-shots <output dir>` in a development build; add `-campaign-progression` to see the release HUD.
    public sealed class UiShots : MonoBehaviour
    {
        string output;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-ui-shots");
            if (i < 0 || i + 1 >= args.Length || FindAnyObjectByType<UiShots>()) return;
            Application.runInBackground = true;
            var shots = new GameObject("UI shots").AddComponent<UiShots>();
            shots.output = args[i + 1];
            DontDestroyOnLoad(shots.gameObject);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("1-lobby");
            int gorilla = CharacterDef.Roster.FindIndex(d => d.id == "gorilla");
            LanMenu.StartSolo(gorilla);
            yield return PlaytestReadiness.Room("campa");
            yield return Shot("2-camp");
            LanMenu.ShowSkillTreeForShots(gorilla, true);
            yield return new WaitForSecondsRealtime(.6f);
            yield return Shot("2b-skills");
            LanMenu.ShowSkillTreeForShots(gorilla, false);
            yield return new WaitForSecondsRealtime(.3f);
            CampaignState.JumpTo(1, 0);
            var previous = FindFirstObjectByType<LevelDirector>();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            yield return PlaytestReadiness.Room("c1a", previous);
            var level = FindFirstObjectByType<LevelDirector>();
            var p = level ? level.Player : null;
            if (level && p) level.SpawnBoss(Mathf.Clamp(p.Body.x + p.Facing * 6f, LevelDirector.PlayerMinX + 1f, LevelDirector.PlayerMaxX - 1f), p.Body.depth);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("3-chapter");
            // P during the fight opens nothing: the line under the skill bar says 清场后才能研习
            var growth = level ? level.SoloGrowth : null;
            if (growth != null) for (int r = 0; r < StudyResource.Count; r++) growth.Add(r, 3);   // moves to buy after the clear
            yield return SkipStory(level);
            LanMenu.PressSkillsKeyForShots();
            yield return new WaitForSecondsRealtime(.4f);
            yield return Shot("3b-p-fight-refused");
            // the cleared room: P opens 研习, ready to study; P again goes straight back to the game
            float deadline = Time.realtimeSinceStartup + 20f;
            while (level && !level.Cleared && Time.realtimeSinceStartup < deadline)
            {
                if (level.Story && level.Story.Showing) level.Story.Skip();
                else foreach (var enemy in Enemy.All.ToArray())
                    if (enemy.Alive) enemy.ApplyDamage(999999, new HitInfo { damage = 999999, type = HitType.Light }, null);
                yield return null;
            }
            yield return new WaitForSecondsRealtime(.8f);
            yield return SkipStory(level);
            LanMenu.PressSkillsKeyForShots();
            yield return new WaitForSecondsRealtime(.6f);
            yield return Shot("3c-p-study");
            LanMenu.PressSkillsKeyForShots();
            yield return new WaitForSecondsRealtime(3f);   // the dead enemies' delayed Destroy calls finish before the scene goes
            // the camp trial: every skill; P opens 技能配置, which picks the main route for keys 7-9
            SceneManager.LoadScene(LanMenu.LobbyScene);
            yield return new WaitForSecondsRealtime(2f);
            LanMenu.StartCampTrial(gorilla);
            yield return PlaytestReadiness.Room("campa");
            yield return Shot("4-camp-trial");
            LanMenu.PressSkillsKeyForShots();
            yield return new WaitForSecondsRealtime(.6f);
            yield return Shot("4b-trial-skills");
            Application.Quit(0);
        }

        static IEnumerator SkipStory(LevelDirector level)
        {
            for (int i = 0; i < 300 && level && level.Story && level.Story.Showing; i++)
            {
                level.Story.Skip();
                yield return null;
            }
        }

        IEnumerator Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return null;
            yield return null;
        }
    }
}
#endif
