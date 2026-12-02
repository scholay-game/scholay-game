#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    // Screenshots of the main screens for UI review: lobby, camp skill bar, a chapter room with a boss bar.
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
            yield return new WaitForSecondsRealtime(3f);
            yield return Shot("2-camp");
            LanMenu.ShowSkillTreeForShots(gorilla, true);
            yield return new WaitForSecondsRealtime(.6f);
            yield return Shot("2b-skills");
            LanMenu.ShowSkillTreeForShots(gorilla, false);
            yield return new WaitForSecondsRealtime(.3f);
            CampaignState.JumpTo(1, 0);
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            yield return new WaitForSecondsRealtime(3.5f);
            var level = FindFirstObjectByType<LevelDirector>();
            var p = level ? level.Player : null;
            if (level && p) level.SpawnBoss(Mathf.Clamp(p.Body.x + p.Facing * 6f, LevelDirector.PlayerMinX + 1f, LevelDirector.PlayerMaxX - 1f), p.Body.depth);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("3-chapter");
            // P during play opens 技能配置 for the hero in play; P again goes straight back to the game
            LanMenu.PressSkillsKeyForShots();
            yield return new WaitForSecondsRealtime(.6f);
            yield return Shot("3b-p-skills");
            LanMenu.PressSkillsKeyForShots();
            yield return new WaitForSecondsRealtime(.4f);
            yield return Shot("3c-p-closed");
            // the camp trial: every skill, keys 7-9 on the main route picked in 技能配置
            SceneManager.LoadScene(LanMenu.LobbyScene);
            yield return new WaitForSecondsRealtime(2f);
            LanMenu.StartCampTrial(gorilla);
            yield return new WaitForSecondsRealtime(3f);
            yield return Shot("4-camp-trial");
            LanMenu.ShowSkillTreeForShots(gorilla, true);
            yield return new WaitForSecondsRealtime(.6f);
            yield return Shot("4b-trial-skills");
            Application.Quit(0);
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
