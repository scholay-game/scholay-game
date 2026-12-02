// Opens Level01 and enters Play mode in one step.
// Menu: Scholay > Play Level 01   (shortcut Cmd+Shift+P)
// CLI (editor stays open): Unity -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.PlayLevel.Run
using UnityEditor;
using UnityEditor.SceneManagement;

namespace ScholayGame.EditorTools
{
    public static class PlayLevel
    {
        const string Scene = ProjectBootstrap.Root + "/Scenes/Level01.unity";

        [MenuItem("Scholay/Play Level 01 %#p")]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            // Enter Play mode on the next editor tick, once the scene has finished loading.
            EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
        }

        /// Open the floating developer window while playing.
        [MenuItem("Scholay/Developer Panel %#d")]
        public static void ToggleDevPanel() { DevMode.OpenPanelWindow(); }

        [MenuItem("Scholay/Developer Panel %#d", true)]
        static bool ToggleDevPanelValid() => EditorApplication.isPlaying;
    }
}
