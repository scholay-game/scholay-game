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
            LevelDirector.StandAtExit(camp.Player, 1.2f);
            yield return PlaytestReadiness.Room("c1a", camp);
            var level = FindAnyObjectByType<LevelDirector>();
            var growth = level.SoloGrowth;
            if (growth == null) { Fail("release growth missing"); yield break; }
            var kb = InputSystem.AddDevice<Keyboard>();
            var pad = InputSystem.AddDevice<Gamepad>();
            // P opens it during the fight as well (主创 12-25), and P again goes back.
            bool inFight = false;
            for (float until = Time.unscaledTime + 15; !inFight && Time.unscaledTime < until;)
            {   // once the room's opening is over
                if (level.Story.Showing) { level.Story.Skip(); yield return null; continue; }
                if (level.EnemiesAlive > 0) yield return Press(kb, Key.P);
                yield return rendered;
                inFight = StudyPage();
            }
            if (inFight) yield return Press(kb, Key.P);
            if (!inFight || StudyPage())
            { Fail("P opens and closes the study panel during the fight"); yield break; }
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
            // 学招改占用: in the maze the run learns from the gear's attributes (授权's room boost lends them here)
            for (int r = 0; r < StudyResource.Count; r++) growth.Add(r, 3);
            if (growth.Occupies && CampaignState.Current?.RunGear is GearBag lent)
            {
                var plenty = new GearAttrs(); for (int a = 0; a < 3; a++) plenty[a] = 40;
                lent.RoomBoost = plenty; GearBag.Version++; level.Player.TickGearNow();
            }
            yield return Press(kb, Key.P);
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
            // 技能板 (LanMenu.DrawStudy): every move that can be learned is drawn (六条路线都能学: all 24), each branch
            // growing up from the hero
            int main = SkillLoadout.OpenRoute(hero);
            var cards = Enumerable.Range(0, RunSkillGrowth.Stages)
                .Select(stage => panel.transform.Find(PracticeSkillBook.GuideId(hero, main, stage))?.GetComponent<Button>()).ToArray();
            int nodes = Enumerable.Range(0, RunSkillGrowth.Nodes)
                .Count(node => panel.transform.Find(PracticeSkillBook.GuideId(hero, node / RunSkillGrowth.Stages, node % RunSkillGrowth.Stages)));
            int open = Enumerable.Range(0, RunSkillGrowth.Nodes)
                .Count(node => SkillLoadout.Learnable(hero, node / RunSkillGrowth.Stages, node % RunSkillGrowth.Stages));
            if (cards.Any(c => !c) || cards.Any(c => !c.transform.Find("技能图标").GetComponent<Image>().sprite) || nodes != open)
            { Fail($"the {open} open moves with the main branch illustrated expected ({nodes})"); yield break; }
            var tiers = cards.Select(c => ((RectTransform)c.transform).anchoredPosition.y).ToArray();
            if (!(tiers[0] < tiers[1] && tiers[1] == tiers[2] && tiers[2] < tiers[3]))
            { Fail("the main branch grows up: core at the bottom, A and B side by side above it, the ultimate on top"); yield break; }
            if (growth.StudyBlock(hero, main, 3) == null)
            { Fail("the ultimate is blocked before a middle move"); yield break; }
            yield return rendered;
            cards[0].Select();
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.UpArrow));
            yield return rendered;
            bool keyboardMoved = EventSystem.current.currentSelectedGameObject == cards[1].gameObject;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = Vector2.right });
            yield return rendered;
            if (!keyboardMoved || EventSystem.current.currentSelectedGameObject != cards[2].gameObject)
            { Fail("keyboard Up from the core to A and gamepad Right from A to B expected"); yield break; }
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return rendered;
            // 录搓招 (the lead, 2026-12-11: 大招都是搓招，P 面板上可以设置): R records the selected move's 搓招; right goes on to the next branch (issue 435)
            string oldCommand = growth.Motion(main, 2);   // 5e: B's slot's 搓招
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.RightArrow));
            yield return rendered;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return rendered;
            var beside = EventSystem.current.currentSelectedGameObject;
            bool onCommand = beside && beside != cards[2].gameObject && (beside.name.EndsWith(".a") || beside.name == "录搓招");   // the last branch has the button there
            cards[2].Select();
            yield return rendered;
            // R opens the recorder, then up, back, down and K (主创 12-26: 搓招可自行录制)
            foreach (var key in new[] { Key.R, Key.W, Key.A, Key.S, Key.K })
            {
                InputSystem.QueueStateEvent(kb, new KeyboardState(key));
                yield return rendered;
                if (key == Key.S) yield return Capture("00-录搓招");
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return rendered;
            }
            yield return new WaitForSecondsRealtime(.4f);
            string newCommand = level.SoloGrowth.Motion(main, 2);
            if (!onCommand || newCommand != "UBDK" || newCommand == level.SoloGrowth.Motion(main, 1))
            { Fail($"right from B goes on and R records B a 搓招 (went on {onCommand}, {oldCommand} → {newCommand})"); yield break; }
            growth = level.SoloGrowth;
            // 主创 12-21: a middle move waits until every core is learned; this check studies a middle move, so the cores come first
            for (int r = 0; r < RunSkillGrowth.Routes; r++)
                if (SkillLoadout.Learnable(hero, r, 0)) growth.levels[RunSkillGrowth.Node(r, 0)] = Mathf.Max(1, growth.levels[RunSkillGrowth.Node(r, 0)]);
            cards = Enumerable.Range(0, RunSkillGrowth.Stages)
                .Select(s => StudyPage().transform.Find(PracticeSkillBook.GuideId(hero, main, s))?.GetComponent<Button>()).ToArray();
            cards[2].Select();
            yield return rendered;
            int stage = useMouse ? 1 : 2, rank = growth.Level(main, stage);
            string name = cards[stage].name;
            int[] before = Enumerable.Range(0, StudyResource.Count).Select(growth.Held).ToArray();
            var cost = growth.NextRecipe(main, stage);
            yield return Capture("01-研习");
            if (useMouse)
            {   // the first click selects the move (nothing is spent), the second studies it
                var mouse = InputSystem.AddDevice<Mouse>();
                var rect = (RectTransform)cards[stage].transform;
                var point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
                var state = new MouseState { position = point };
                InputSystem.QueueStateEvent(mouse, state);
                yield return rendered;
                for (int click = 0; click < 2; click++)
                {
                    InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
                    yield return rendered;
                    InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, false));
                    yield return rendered;
                    yield return rendered;
                    if (click == 0 && growth.Level(main, stage) != rank)
                    { Fail("one click studied the move: it should only select it"); yield break; }
                }
            }
            else if (useKeyboard) InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Enter));
            else InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.South));
            yield return rendered;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return rendered;
            yield return rendered;
            // under 学招改占用 nothing is spent: the move takes its share of the attributes instead
            bool paid = growth.Occupies ? level.SoloGrowth.order != null && level.SoloGrowth.order.Contains(RunSkillGrowth.Node(main, stage)) :
                Enumerable.Range(0, StudyResource.Count).All(r => growth.Held(r) == before[r] - cost[r]);
            if (level.SoloGrowth.Level(main, stage) != rank + 1 || !paid)
            { Fail("study did not raise the move and charge its recipe (or take its attributes)"); yield break; }
            yield return Capture("02-研习后");
            yield return Press(kb, Key.P);
            if (StudyPage() || LanMenu.BlocksInput || Time.timeScale == 0)
            { Fail("P did not close the panel and resume play"); yield break; }
            yield return Capture("02-恢复战斗");
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.P));
            yield return rendered;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return rendered;
            // P opens the same 研习 (a run has no 技能配置 any more): the core and the move just studied both at Lv.1
            var tree = StudyPage();
            bool bothLearned = tree && new[] { PracticeSkillBook.GuideId(hero, main, 0), name }.All(id =>
                tree.transform.Find(id + "/级")?.GetComponentsInChildren<Image>().Count(pip => pip.name == "亮") == 1);
            if (!bothLearned || GameObject.Find("技能配置") || !LanMenu.SoloPaused)
            { Fail("P in the cleared room did not open 研习 with both learned moves"); yield break; }
            yield return Capture("03-P研习");
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.P));
            yield return rendered;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return rendered;
            if (StudyPage() || LanMenu.BlocksInput || Time.timeScale == 0) { Fail("P did not return to play"); yield break; }
            string input = useMouse ? "mouse" : useKeyboard ? "keyboard" : "gamepad";
            string result = $"PASS {Screen.width}x{Screen.height} first room, two waves, no forced draft, P opened the skill board with only the open moves, growing up from the hero. " +
                $"Keyboard Up / gamepad Right walked the main branch. {input} studied {name} Lv.{rank + 1} and paid its recipe. Input resumed. P opened 研习 with both learned moves and went back to play.";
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
