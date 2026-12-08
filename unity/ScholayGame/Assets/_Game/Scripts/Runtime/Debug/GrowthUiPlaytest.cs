#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace ScholayGame
{
    // Exercise the first campaign room from a fresh isolated save, including the production clear,
    // the study panel (B) and return-to-play paths. Only the two enemy waves and dialogue are fast-forwarded.
    internal sealed class GrowthUiPlaytest : MonoBehaviour
    {
        string output;
        string heroId;
        bool useMouse, useKeyboard;
        readonly WaitForEndOfFrame rendered = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-growth-ui-test");
            if (i < 0 || i + 1 >= args.Length || FindAnyObjectByType<GrowthUiPlaytest>()) return;
            if (!args.Contains("-scholayDataPath") || File.Exists(CampaignState.SavePath))
            {
                Debug.LogError("[GrowthUI] Specify an empty -scholayDataPath for the fresh run.");
                Application.Quit(1);
                return;
            }
            var probe = new GameObject("Growth UI playtest").AddComponent<GrowthUiPlaytest>();
            probe.output = Path.GetFullPath(args[i + 1]);
            probe.useMouse = args.Contains("-growth-ui-mouse");
            probe.useKeyboard = args.Contains("-growth-ui-keyboard");
            int character = Array.IndexOf(args, "-growth-ui-hero");
            probe.heroId = character >= 0 && character + 1 < args.Length ? args[character + 1] : "rhino";
            DontDestroyOnLoad(probe.gameObject);
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            yield return new WaitForSecondsRealtime(.3f);
            Screen.SetResolution(960, 540, FullScreenMode.Windowed);
            int index = CharacterDef.Roster.FindIndex(h => h.id == heroId);
            if (index < 0) { Fail("unknown hero"); yield break; }
            LanMenu.StartSolo(index);
            yield return PlaytestReadiness.Room("campa");
            var camp = FindAnyObjectByType<LevelDirector>();
            camp.Player.Teleport(LevelDirector.ExitX, 1.2f, 1);
            yield return PlaytestReadiness.Room("c1a", camp);
            var level = FindAnyObjectByType<LevelDirector>();
            var growth = level.SoloGrowth;
            if (growth == null) { Fail("release growth missing"); yield break; }
            var kb = InputSystem.AddDevice<Keyboard>();
            var pad = InputSystem.AddDevice<Gamepad>();
            // B during the fight is refused: the room still has live enemies.
            yield return Press(kb, Key.B);
            if (StudyPage())
            { Fail("study panel opened while enemies were alive"); yield break; }
            float deadline = Time.unscaledTime + 20;
            while (!level.Cleared && Time.unscaledTime < deadline)
            {
                if (level.Story.Showing) level.Story.Skip();
                else foreach (var enemy in Enemy.All.ToArray())
                    if (enemy.Alive) enemy.ApplyDamage(999999, new HitInfo { damage = 999999, type = HitType.Light }, null);
                yield return null;
            }
            if (!level.Cleared || LanMenu.BlocksInput || level.Wave != 2)
            { Fail("first room did not clear after two waves, or something blocked play"); yield break; }
            // The clear is no longer a forced draft: play continues. Fixture: enough for one middle move of each kind.
            string hero = level.Player.Def.id;
            for (int r = 0; r < StudyResource.Count; r++) growth.Add(r, 3);
            yield return Press(kb, Key.B);
            // The page is drawn as it opens and once more on its first frame (LanMenu.SyncGrowthPanel): take the one that stays.
            GameObject panel = null;
            int settled = 0;
            for (int frame = 0; frame < 60 && settled < 3; frame++)
            {
                var shown = StudyPage();
                settled = shown && shown == panel ? settled + 1 : 0;
                panel = shown;
                yield return rendered;
            }
            if (!panel || !LanMenu.SoloPaused) { Fail("B did not open the study panel in a cleared room"); yield break; }
            if (settled < 3) { Fail("the study panel is redrawn every frame"); yield break; }
            // the whole tree: the main branch's four moves are its column, top to bottom (LanMenu.DrawStudy)
            int main = SkillLoadout.OpenRoute(hero);
            var cards = Enumerable.Range(0, RunSkillGrowth.Stages)
                .Select(stage => panel.transform.Find(PracticeSkillBook.GuideId(hero, main, stage))?.GetComponent<Button>()).ToArray();
            int nodes = Enumerable.Range(0, RunSkillGrowth.Nodes)
                .Count(node => panel.transform.Find(PracticeSkillBook.GuideId(hero, node / RunSkillGrowth.Stages, node % RunSkillGrowth.Stages)));
            if (cards.Any(c => !c) || cards.Any(c => !c.transform.Find("技能图标").GetComponent<Image>().sprite) || nodes != RunSkillGrowth.Nodes)
            { Fail($"the 24-move tree with the main branch illustrated expected ({nodes})"); yield break; }
            if (!cards[0].interactable || !cards[1].interactable || !cards[2].interactable || cards[3].interactable)
            { Fail("core and both middles studyable, ultimate locked before a middle move"); yield break; }
            yield return rendered;
            cards[0].Select();
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.DownArrow));
            yield return rendered;
            bool keyboardMoved = EventSystem.current.currentSelectedGameObject == cards[1].gameObject;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = Vector2.down });
            yield return rendered;
            if (!keyboardMoved || EventSystem.current.currentSelectedGameObject != cards[2].gameObject)
            { Fail("keyboard and gamepad navigation did not walk down the main branch"); yield break; }
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return rendered;
            int stage = useMouse ? 1 : 2, rank = growth.Level(main, stage);
            string name = cards[stage].name;
            int[] before = Enumerable.Range(0, StudyResource.Count).Select(growth.Held).ToArray();
            var cost = growth.NextRecipe(main, stage);
            yield return Capture("01-研习");
            if (useMouse)
            {
                var mouse = InputSystem.AddDevice<Mouse>();
                var rect = (RectTransform)cards[stage].transform;
                var point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
                var state = new MouseState { position = point };
                InputSystem.QueueStateEvent(mouse, state);
                yield return rendered;
                InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
                yield return rendered;
                InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, false));
            }
            else if (useKeyboard) InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Enter));
            else InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.South));
            yield return rendered;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return rendered;
            yield return rendered;
            bool paid = Enumerable.Range(0, StudyResource.Count).All(r => growth.Held(r) == before[r] - cost[r]);
            if (level.SoloGrowth.Level(main, stage) != rank + 1 || !paid)
            { Fail("study did not raise the move and charge its recipe"); yield break; }
            yield return Capture("02-研习后");
            yield return Press(kb, Key.B);
            if (StudyPage() || LanMenu.BlocksInput || Time.timeScale == 0)
            { Fail("B did not close the panel and resume play"); yield break; }
            yield return Capture("02-恢复战斗");
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.P));
            yield return rendered;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return rendered;
            // P opens the same 研习 (a run has no 技能配置 any more): the core and the move just studied both at Lv.1
            var tree = StudyPage();
            bool bothLearned = tree && new[] { PracticeSkillBook.GuideId(hero, main, 0), name }.All(id =>
                tree.transform.Find(id)?.GetComponentsInChildren<Text>().Any(t => t.text.Contains("Lv.1")) == true);
            if (!bothLearned || GameObject.Find("技能配置") || !LanMenu.SoloPaused)
            { Fail("P in the cleared room did not open 研习 with both learned moves"); yield break; }
            yield return Capture("03-P研习");
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.P));
            yield return rendered;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return rendered;
            if (StudyPage() || LanMenu.BlocksInput || Time.timeScale == 0) { Fail("P did not return to play"); yield break; }
            string input = useMouse ? "mouse" : useKeyboard ? "keyboard" : "gamepad";
            string result = $"PASS {Screen.width}x{Screen.height} first room, two waves, no forced draft, B opened the 24-move tree. " +
                $"Keyboard Down / gamepad Down walked the main branch. {input} studied {name} Lv.{rank + 1} and paid its recipe. Input resumed. P opened 研习 with both learned moves and went back to play.";
            Debug.Log("[GrowthUI] " + result);
            File.WriteAllText(Path.Combine(output, "result.txt"), result + "\n");
            Application.Quit(0);
        }

        // The page B opens. The backpack box under the hero panel is named 研习 as well (LevelHud.BuildStudyWidget) and is
        // on screen for the whole run, so GameObject.Find("研习") may return it: the page is the one with the 关闭 button.
        static GameObject StudyPage() =>
            FindObjectsByType<RectTransform>().FirstOrDefault(r => r.name == "研习" && r.Find("关闭"))?.gameObject;

        IEnumerator Press(Keyboard kb, Key key)
        {
            InputSystem.QueueStateEvent(kb, new KeyboardState(key));
            yield return rendered;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return rendered;
        }

        IEnumerator Capture(string name)
        {
            string path = Path.Combine(output, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            for (int i = 0; i < 60 && !File.Exists(path); i++) yield return rendered;
        }

        void Fail(string reason)
        {
            File.WriteAllText(Path.Combine(output, "result.txt"), "FAIL " + reason + "\n");
            Debug.LogError("[GrowthUI] " + reason);
            Application.Quit(1);
        }
    }
}
#endif
