#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ScholayGame
{
    // The keys that open 研习 in a run (0.2.0 playtest: P went through an outdated 技能配置 page first; the lead,
    // 2026-12-07: 有敌人的时候禁用，清完场才可以打开和加点). From a fresh isolated save, with a simulated keyboard and pad:
    // in the camp P opens 研习 and P goes back; in the first chapter room P, the pad's Select, B and D-pad up open
    // 研习 while enemies are up as well (12-25), and the pause menu's 研习 does; a move is learned there; after the clear P opens 研习,
    // Enter studies, and P / the pad's B / Esc / Select each go back to play; the pause menu's 研习 opens it and Esc
    // returns to that menu. In the camp trial P still opens 技能配置 (the route picker). The HUD's hint row says P 研习
    // while a run's room is clear, names no P key during a fight, and says P 技能配置 in the trial; after the clear the
    // backpack box reads 研习P and the cue under the skill bar 按 P／十字键↑ 研习.
    // Development build: -study-key-test <output dir> -scholayDataPath <empty dir> [-study-key-hero rhino]
    internal sealed class StudyKeyPlaytest : MonoBehaviour
    {
        string output, heroId;
        Keyboard kb;
        Gamepad pad;
        readonly List<string> passed = new();
        readonly WaitForEndOfFrame rendered = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-study-key-test");
            if (i < 0 || i + 1 >= args.Length || FindAnyObjectByType<StudyKeyPlaytest>()) return;
            if (!args.Contains("-scholayDataPath") || File.Exists(CampaignState.SavePath))
            {
                Debug.LogError("[StudyKey] Specify an empty -scholayDataPath for the fresh run.");
                Application.Quit(1);
                return;
            }
            var probe = new GameObject("Study key playtest").AddComponent<StudyKeyPlaytest>();
            probe.output = Path.GetFullPath(args[i + 1]);
            int hero = Array.IndexOf(args, "-study-key-hero");
            probe.heroId = hero >= 0 && hero + 1 < args.Length ? args[hero + 1] : "rhino";
            DontDestroyOnLoad(probe.gameObject);
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            yield return new WaitForSecondsRealtime(.3f);
            Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            int index = CharacterDef.Roster.FindIndex(h => h.id == heroId);
            if (index < 0) { Fail("unknown hero " + heroId); yield break; }
            kb = InputSystem.AddDevice<Keyboard>();
            pad = InputSystem.AddDevice<Gamepad>();

            // The campaign camp: no enemy, so P opens 研习.
            LanMenu.StartSolo(index);
            yield return PlaytestReadiness.Room("campa");
            var camp = FindAnyObjectByType<LevelDirector>();
            if (camp.SoloGrowth == null) { Fail("release growth missing (run with -campaign-progression)"); yield break; }
            yield return HintShows("P 研习");   // the HUD may still have drawn the story card that the readiness wait skipped
            if (!Check(HintRow().Contains("P 研习") && Occurrences(HintRow(), "研习") == 1 && !HintRow().Contains("技能配置"),
                "camp: the hint row names 研习 once, on P: " + HintRow())) yield break;
            yield return Tap(Key.P);
            if (!Check(StudyPage() && !SkillsPage() && LanMenu.SoloPaused, "camp: P opens 研习")) yield break;
            yield return Capture("1-营地-P研习");
            yield return Tap(Key.P);
            if (!Check(InPlay(), "camp: P again goes back to play")) yield break;

            // The first chapter room, enemies up: every study key opens the board there too (12-25).
            LevelDirector.StandAtExit(camp.Player, 1.2f);
            yield return PlaytestReadiness.Room("c1a", camp);
            var level = FindAnyObjectByType<LevelDirector>();
            var growth = level.SoloGrowth;
            float fight = Time.unscaledTime + 10;
            while ((level.EnemiesAlive == 0 || level.Story.Showing) && Time.unscaledTime < fight)
            {
                if (level.Story.Showing) level.Story.Skip();
                yield return null;
            }
            if (!Check(level.EnemiesAlive > 0, "the first wave is up")) yield break;
            Enemy.AiPaused = true;   // the hero stands in the fight while the keys are tried
            for (int r = 0; r < StudyResource.Count; r++) growth.Add(r, 3);   // several moves would be affordable
            var lent = new GearAttrs(); for (int k = 0; k < 3; k++) lent[k] = 30;   // where learning takes the gear's attributes
            CampaignState.Current.RunGear.RoomBoost = lent; GearBag.Version++; level.Player.TickGearNow();
            var keys = new (string name, Func<IEnumerator> press)[]
            {
                ("P", () => Tap(Key.P)), ("Select", () => Push(GamepadButton.Select)),
                ("D-pad up", () => Push(GamepadButton.DpadUp)),
            };
            foreach (var key in keys)
            {
                yield return rendered;
                yield return key.press();
                if (!Check(StudyPage() && LanMenu.SoloPaused && level.EnemiesAlive > 0, $"fight: {key.name} opens 研习 and the game waits")) yield break;
                if (key.name == "P")
                {
                    string own = level.Player.Def.id;
                    int route = SkillLoadout.OpenRoute(own), before = growth.Level(route, 0);
                    var core = StudyPage().transform.Find(PracticeSkillBook.GuideId(own, route, 0))?.GetComponent<Button>();
                    if (!Check(core && core.interactable, "fight: the main core can be raised")) yield break;
                    core.Select();
                    yield return rendered;
                    yield return Tap(Key.Enter);
                    yield return rendered;
                    if (!Check(growth.Level(route, 0) == before + 1 && StudyPage(), $"fight: Enter raises it to Lv.{before + 1}, the board stays")) yield break;
                    yield return Capture("2-战斗中按P-学了一级");
                }
                yield return Tap(Key.Escape);
                if (!Check(InPlay() && level.EnemiesAlive > 0, "fight: Esc goes back to the fight")) yield break;
            }

            // The pause menu during the fight: 研习 in place of 技能配置, and it opens.
            yield return Tap(Key.Escape);
            var open2 = MenuButton("研习");
            if (!Check(open2 && open2.interactable && !MenuButton("技能配置") && MenuButton("回到游戏") && LanMenu.SoloPaused,
                "fight: the pause menu has 研习, no 技能配置")) yield break;
            yield return Capture("2b-战斗中-暂停菜单");
            open2.onClick.Invoke();
            yield return rendered;
            if (!Check(StudyPage(), "fight: 研习 from the pause menu opens")) yield break;
            yield return Tap(Key.Escape);
            yield return Tap(Key.Escape);
            if (!Check(InPlay() && level.EnemiesAlive > 0, "fight: and Esc twice goes back to the fight")) yield break;

            // The cleared room: P opens 研习, Enter studies, and each way out goes back to play.
            Enemy.AiPaused = false;
            float deadline = Time.unscaledTime + 20;
            while (!level.Cleared && Time.unscaledTime < deadline)
            {
                if (level.Story.Showing) level.Story.Skip();
                else foreach (var enemy in Enemy.All.ToArray())
                    if (enemy.Alive) enemy.ApplyDamage(999999, new HitInfo { damage = 999999, type = HitType.Light }, null);
                yield return null;
            }
            float settle = Time.unscaledTime + 5;   // the clear may start a story page
            while (level.Story.Showing && Time.unscaledTime < settle)
            {
                level.Story.Skip();
                yield return null;
            }
            if (!Check(level.Cleared && InPlay(), "the room clears and play goes on")) yield break;
            yield return HintShows("P 研习");
            if (!Check(HintRow().Contains("P 研习") && Occurrences(HintRow(), "研习") == 1 && !HintRow().Contains("技能配置"),
                "cleared: the hint row says P 研习 again: " + HintRow())) yield break;
            // The backpack box names P as well (the lead, 2026-12-07: 改成 P); the old cue line under the skill bar is gone
            // (12-11), the book at the top right carries P instead while the backpack can pay for a move
            static bool BookSaysP() => FindObjectsByType<RectTransform>().FirstOrDefault(r => r.name == "可研习提示") is { } book &&
                book.gameObject.activeInHierarchy && book.GetComponentsInChildren<Text>().Any(t => t.enabled && t.text == "P");
            for (float until = Time.unscaledTime + 5; !BookSaysP() && Time.unscaledTime < until;) yield return null;
            if (!Check(BookSaysP() && !Says("研习B") && !Says("已清场 · 按"),
                "cleared: the book at the top right shows P (no cue line)")) yield break;
            yield return Capture("3a-清场后-背包栏和提示写P");
            string hero = level.Player.Def.id;
            int main = SkillLoadout.OpenRoute(hero);
            int[] open = Enumerable.Range(0, RunSkillGrowth.Stages).Where(s => growth.StudyBlock(hero, main, s) == null).ToArray();
            if (!Check(open.Length > 0, "cleared: the main branch has a move the backpack can pay for")) yield break;
            int stage = open.Any(s => s > 0) ? open.First(s => s > 0) : open[0];   // a middle move if one is open
            yield return Tap(Key.P);
            var page = StudyPage();
            var move = page ? page.transform.Find(PracticeSkillBook.GuideId(hero, main, stage))?.GetComponent<Button>() : null;
            if (!Check(page && move && move.interactable && !SkillsPage() && LanMenu.SoloPaused, "cleared: P opens 研习 ready to study")) yield break;
            yield return Capture("3-清场后按P-研习可学");
            int rank = growth.Level(main, stage);
            move.Select();
            yield return rendered;
            yield return Tap(Key.Enter);
            yield return rendered;
            if (!Check(growth.Level(main, stage) == rank + 1 && StudyPage(), $"cleared: Enter studies {PracticeSkillBook.GuideId(hero, main, stage)} to Lv.{rank + 1}")) yield break;
            yield return Capture("3b-清场后-学完一招");
            yield return Tap(Key.P);
            if (!Check(InPlay(), "cleared: P goes back to play")) yield break;
            var ways = new (string open, Func<IEnumerator> press, string close, Func<IEnumerator> back)[]
            {
                ("Select", () => Push(GamepadButton.Select), "the pad's B", () => Push(GamepadButton.East)),
                ("P", () => Tap(Key.P), "Esc", () => Tap(Key.Escape)),
                ("D-pad up", () => Push(GamepadButton.DpadUp), "Select", () => Push(GamepadButton.Select)),
            };
            foreach (var way in ways)
            {
                yield return way.press();
                if (!Check(StudyPage() && LanMenu.SoloPaused, $"cleared: {way.open} opens 研习")) yield break;
                yield return way.back();
                if (!Check(InPlay(), $"cleared: {way.close} goes back to play")) yield break;
            }

            // The pause menu after the clear: 研习 opens the page, and Esc there returns to the menu.
            yield return Tap(Key.Escape);
            var studyButton = MenuButton("研习");
            if (!Check(studyButton && studyButton.interactable && !MenuButton("技能配置"), "cleared: the pause menu's 研习 is on")) yield break;
            studyButton.onClick.Invoke();
            yield return rendered;
            if (!Check(StudyPage() && LanMenu.SoloPaused, "cleared: the pause menu's 研习 opens it")) yield break;
            yield return Tap(Key.Escape);
            if (!Check(!StudyPage() && MenuButton("回到游戏") && LanMenu.SoloPaused, "cleared: Esc on 研习 goes back to the pause menu")) yield break;

            // 设置 → 键位, as a player changes a key: a cap, Esc (nothing changes, the page stays), the cap again, then U; the pad's the same.
            KeyBinds.Trying = true;   // not written down
            var settings = FindObjectsByType<Button>().FirstOrDefault(b => b.name.Contains("设置"));
            if (!Check(settings, "keys: the pause menu has 设置")) yield break;
            settings.onClick.Invoke();
            yield return rendered;
            MenuButton("键位").onClick.Invoke();
            yield return rendered;
            if (!Check(MenuButton("键 Hop"), "keys: 键位 shows 闪避's cap")) yield break;
            MenuButton("键 Hop").onClick.Invoke();
            yield return rendered;
            yield return Tap(Key.Escape);
            yield return new WaitForSecondsRealtime(.2f);
            if (!Check(MenuButton("键 Hop") && KeyBinds.Name(GameKey.Hop) == "L", "keys: Esc leaves 闪避 on L and stays on the page")) yield break;
            MenuButton("键 Hop").onClick.Invoke();
            yield return rendered;
            yield return Tap(Key.U);
            yield return new WaitForSecondsRealtime(.2f);
            if (!Check(MenuButton("键 Hop") && KeyBinds.Name(GameKey.Hop) == "U", "keys: 闪避 takes U, now " + KeyBinds.Name(GameKey.Hop))) yield break;
            MenuButton("手柄 Fire").onClick.Invoke();
            yield return rendered;
            yield return Push(GamepadButton.RightShoulder);
            yield return new WaitForSecondsRealtime(.2f);
            if (!Check(KeyBinds.Name(GameKey.Fire, true) == "RB", "keys: 射击 on the pad takes RB, now " + KeyBinds.Name(GameKey.Fire, true))) yield break;
            yield return Capture("4-键位-改过");
            KeyBinds.Load("");
            KeyBinds.Trying = false;
            yield return Tap(Key.Escape);
            if (!Check(MenuButton("回到游戏") && LanMenu.SoloPaused, "keys: Esc goes back to the pause menu")) yield break;
            yield return Tap(Key.Escape);
            if (!Check(InPlay(), "cleared: Esc on the pause menu goes back to play")) yield break;

            // The camp trial: P is still 技能配置, the free route picker for keys 7-9.
            yield return new WaitForSecondsRealtime(3f);   // let the dead enemies' delayed Destroy calls finish before the scene goes
            SceneManager.LoadScene(LanMenu.LobbyScene);
            yield return new WaitForSecondsRealtime(2f);
            LanMenu.StartCampTrial(index);
            yield return PlaytestReadiness.Room("campa");
            yield return rendered;
            if (!Check(HintRow().Contains("P 技能配置") && !HintRow().Contains("研习"), "camp trial: the hint row says P 技能配置: " + HintRow())) yield break;
            yield return Tap(Key.P);
            if (!Check(SkillsPage() && !StudyPage() && LanMenu.SoloPaused, "camp trial: P opens 技能配置 with the route picker")) yield break;
            yield return Capture("4-营地试炼-P技能配置");
            yield return Tap(Key.P);
            if (!Check(InPlay(), "camp trial: P goes back to play")) yield break;
            yield return Tap(Key.Escape);
            if (!Check(MenuButton("技能配置") && !MenuButton("研习"), "camp trial: the pause menu keeps 技能配置")) yield break;
            yield return Tap(Key.Escape);

            string result = $"PASS {passed.Count} checks ({heroId}, {Screen.width}x{Screen.height})\n" + string.Join("\n", passed.Select(p => "ok " + p));
            Debug.Log("[StudyKey] " + result);
            File.WriteAllText(Path.Combine(output, "result.txt"), result + "\n");
            Application.Quit(0);
        }

        bool Check(bool condition, string what)
        {
            if (!condition) { Fail(what); return false; }
            passed.Add(what);
            Debug.Log("[StudyKey] ok " + what);
            return true;
        }

        // Up to a second for the HUD's next redraw of the hint row (it follows the room's state a frame behind).
        static IEnumerator HintShows(string part)
        {
            for (float until = Time.unscaledTime + 1; !HintRow().Contains(part) && Time.unscaledTime < until;) yield return null;
        }

        static int Occurrences(string text, string part)
        {
            int n = 0;
            for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal)) n++;
            return n;
        }

        // The 研习 page (the HUD's backpack box is named 研习 too; the page has the 关闭 button).
        static GameObject StudyPage() =>
            FindObjectsByType<RectTransform>().FirstOrDefault(r => r.name == "研习" && r.Find("关闭"))?.gameObject;

        // 技能配置 as the camp trial shows it: the route picker with its 设为主修并返回 button.
        static GameObject SkillsPage() =>
            FindObjectsByType<RectTransform>().FirstOrDefault(r => r.name == "技能配置" && r.Find("设为主修并返回"))?.gameObject;

        static Button MenuButton(string label) => FindObjectsByType<Button>().FirstOrDefault(b => b.name == label);

        static LevelHud Hud => FindAnyObjectByType<LevelHud>();

        static string HintRow() => Hud?.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "Hint")?.text ?? "";

        // The HUD's message line (under the skill bar) or its info line shows the text.
        static bool Says(string text) => Hud && Hud.GetComponentsInChildren<Text>().Any(t => t.text.Contains(text));

        static bool InPlay() => !StudyPage() && !SkillsPage() && !LanMenu.BlocksInput && Time.timeScale > 0;

        // Press and release on separate input updates, then let a frame render.
        IEnumerator Tap(Key key)
        {
            InputSystem.QueueStateEvent(kb, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return null;
            yield return rendered;
        }

        IEnumerator Push(GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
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
            Enemy.AiPaused = false;
            File.WriteAllText(Path.Combine(output, "result.txt"), "FAIL " + reason + "\n" + string.Join("\n", passed.Select(p => "ok " + p)) + "\n");
            Debug.LogError("[StudyKey] FAIL " + reason);
            Application.Quit(1);
        }
    }
}
#endif
